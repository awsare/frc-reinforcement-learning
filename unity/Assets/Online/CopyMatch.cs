using System;
using System.Collections.Generic;
using UnityEngine;

namespace FrcRl.Online
{
    /// <summary>
    /// A player's side of a match that runs on the host. The robots and balls here are a copy, kept slightly ahead of the
    /// host: far enough that this player's commands reach the host just in time for the step they were meant for. That is
    /// what makes the player's own robot react at once.
    ///
    /// Snapshots describe the past. For each one, the copy goes back to that moment, takes the host's word for everything,
    /// and plays forward again to where it was with the commands given since. If the result differs, what is on the screen
    /// glides over to it.
    ///
    /// Other drivers' next moves are a guess, and many wrong guesses a second look like stutter. So their robots are drawn
    /// as they were at about the last snapshot, except close to this player's robot, where they catch up with the copy.
    /// Otherwise robots would seem to sink into each other when they push.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public class CopyMatch : MonoBehaviour
    {
        const int Memory = 256;
        const int Repeats = 8;              // every command is sent this many times in case packets get lost
        const int MostAhead = 45;           // steps past the last snapshot, after which the copy waits
        const float SpareSteps = 1f;        // how early the commands should arrive, at worst
        const float Glide = 0.09f, OtherGlide = 0.1f; // seconds for a correction to mostly fade
        // Other robots this near, in metres, are drawn at the copy's moment, and far away at the last snapshot's. The more
        // there is to catch up, the farther out it begins.
        const float Near = 1.1f, RoomPerStep = 0.09f;
        const float CatchUp = 0.45f;        // how much faster or slower they may seem to move meanwhile
        const float CatchUpEase = 0.12f;    // seconds to get to that speed, because a sudden change looks like stutter too
        const float JumpDistance = 1.5f, JumpAngle = 100f;
        const int MarginSamples = 40;       // about the last second and a half

        struct Pose
        {
            public Vector3 position;
            public Quaternion rotation;
            public static Pose Between(Pose a, Pose b, float t) => new Pose { position = Vector3.LerpUnclamped(a.position, b.position, t), rotation = Quaternion.Slerp(a.rotation, b.rotation, t) };
        }

        class Body
        {
            public Rigidbody rigid;
            public Transform at;
            public Cargo ball;
            public Pose before, now;        // the last two steps of the copy
            public Pose drawn;              // where it was on the screen before a correction
            public Vector3 slip;            // where it is drawn, compared with where it is
            public Quaternion turn = Quaternion.identity;
            public bool shown, moved;       // in play when last drawn, and drawn away from where it is
            // Only for other players' robots:
            public Pose[] trail;            // where it was at each step, or is expected to be
            public int trailStart;          // the first step the trail knows
            public float lag, lagSpeed;     // steps between the moment it is drawn at and the copy's moment
            public Vector3 slipSpeed, turnLeft, turnSpeed; // the turn is in degrees around each axis
            public bool Loose => ball == null || ball.State == CargoState.Free;
        }

        readonly List<Body> bodies = new List<Body>();
        readonly RobotCommand[] history = new RobotCommand[Memory];
        readonly float[] gainAt = new float[Memory];
        readonly Queue<float> margins = new Queue<float>();
        readonly Queue<Happening> happenings = new Queue<Happening>();
        Snapshot pending = new Snapshot(), spare = new Snapshot();
        Session session;
        Field field;
        Robot mine;
        PhysicsScene physics;
        SimulationMode modeBefore;
        bool hasPending, ownsPhysics;
        int applied = -1, sentTo, oldest;
        float part, gain, heard;

        /// <summary>The next step to play. The copy shows the moment before it.</summary>
        public int Tick { get; private set; }
        public int GoTick { get; private set; } = int.MaxValue;
        /// <summary>Steps until the start, counting parts of a step.</summary>
        public float StepsToGo => GoTick == int.MaxValue ? float.PositiveInfinity : GoTick - Tick + 1f - part;
        /// <summary>True once the first snapshot is on the field.</summary>
        public bool Ready => applied >= 0;
        /// <summary>Seconds since the host was last heard from.</summary>
        public float Silence => Time.unscaledTime - heard;
        /// <summary>Seconds between giving a command and seeing what the host made of it.</summary>
        public float Delay { get; private set; }

        // For tests: how far corrections move things.
        public event Action<Robot, float> Corrected;
        public int LongestReplay { get; private set; }

        public static CopyMatch Begin(Session session, Field field, Robot mine)
        {
            var m = field.gameObject.AddComponent<CopyMatch>();
            m.session = session;
            m.field = field;
            m.mine = mine;
            m.heard = Time.unscaledTime;
            field.IsCopy = true;
            field.enabled = false;
            foreach (Robot r in field.Robots) m.Add(r.Body, null, r != mine);
            foreach (Cargo c in field.Cargo) m.Add(c.Body, c);
            m.physics = field.gameObject.scene.GetPhysicsScene();
            m.ownsPhysics = m.physics == Physics.defaultPhysicsScene;
            if (m.ownsPhysics)
            {
                m.modeBefore = Physics.simulationMode;
                Physics.simulationMode = SimulationMode.Script; // steps are taken here, sometimes several at once
            }
            session.MatchPacket += m.Read;
            session.ReportLoaded();
            return m;
        }

        void Add(Rigidbody body, Cargo ball, bool other = false)
        {
            body.interpolation = RigidbodyInterpolation.None;
            var b = new Body { rigid = body, at = body.transform, ball = ball, trail = other ? new Pose[Memory] : null };
            b.before = b.now = Where(b);
            bodies.Add(b);
        }

        void OnDestroy()
        {
            session.MatchPacket -= Read;
            if (ownsPhysics) Physics.simulationMode = modeBefore;
        }

        // ---- Hearing from the host ----

        void Read(int from, Packet p)
        {
            var kind = (Kind)p.Bytes[0];
            if (kind == Kind.Go) GoTick = p.Int();
            else if (kind == Kind.Happening) happenings.Enqueue(Happening.Read(p));
            else if (kind == Kind.Snapshot)
            {
                int margin = (sbyte)p.Byte();
                spare.Read(p);
                heard = Time.unscaledTime;
                if (margin != sbyte.MinValue) NoteMargin(spare.Tick, margin);
                if (spare.Tick <= applied || hasPending && spare.Tick <= pending.Tick) return; // overtaken by a newer one
                (pending, spare) = (spare, pending);
                hasPending = true;
            }
        }

        /// <summary>
        /// Remembers how early commands arrived. The copy's clock has moved since then, so this is noted as if it had not,
        /// and the change is added back when it is used.
        /// </summary>
        void NoteMargin(int tick, int margin)
        {
            int newest = tick + margin;
            float then = newest > Tick - Memory && newest < Tick && newest >= 0 ? gainAt[newest % Memory] : gain;
            margins.Enqueue(margin - then);
            while (margins.Count > MarginSamples) margins.Dequeue();
        }

        /// <summary>Steps this copy runs further ahead than it needs to. Negative is too late.</summary>
        float TooEarly()
        {
            if (margins.Count == 0) return 0f;
            float least = float.MaxValue;
            foreach (float m in margins) least = Mathf.Min(least, m);
            return least + gain - SpareSteps;
        }

        void Update()
        {
            float step = Time.fixedDeltaTime;
            RobotCommand wanted = mine ? Commands.Squeeze(mine.Command) : default;
            if (hasPending) Correct();
            if (!Ready) return;

            // Run a little faster or slower to stay just early enough.
            float early = TooEarly(), pace = 1f - Mathf.Clamp(early * 0.04f, -0.10f, 0.06f);
            float steps = Mathf.Min(Time.deltaTime / step, 25f);
            part += steps * pace;
            gain += steps * (pace - 1f);
            while (part >= 1f)
            {
                if (Tick - applied >= MostAhead) { part = 1f; break; } // nothing heard for a while, so wait
                part -= 1f;
                history[Tick % Memory] = wanted;
                gainAt[Tick % Memory] = gain;
                foreach (Body b in bodies) b.before = b.now;
                Play(Tick);
                Tick++;
                foreach (Body b in bodies) { b.now = Where(b); Remember(b, Tick); }
            }
            if (mine) mine.Command = wanted;
            field.enabled = Tick > GoTick;
            SendCommands();
            Draw(Time.deltaTime);
            while (happenings.Count > 0 && happenings.Peek().tick <= applied) Repeat(happenings.Dequeue());
        }

        void SendCommands()
        {
            if (mine == null || Tick == sentTo) return;
            int first = Mathf.Max(Mathf.Max(sentTo - Repeats + 1, Tick - 40), oldest);
            sentTo = Tick;
            Packet p = session.MatchMessage(Kind.Commands);
            p.Int(first);
            p.Byte(Tick - first);
            for (int t = first; t < Tick; t++) Commands.Write(p, history[t % Memory]);
            session.Send(0, p, false);
        }

        // ---- Playing ----

        static Pose Where(Body b) => new Pose { position = b.rigid.position, rotation = b.rigid.rotation };

        /// <summary>Plays one step from the current state.</summary>
        void Play(int tick)
        {
            // Things are drawn a little away from where they are. The physics needs them where they are.
            foreach (Body b in bodies)
            {
                if (!b.moved) continue;
                b.moved = false;
                if (!b.Loose) continue;
                b.at.SetPositionAndRotation(b.now.position, b.now.rotation);
                b.rigid.position = b.now.position; // Unity may have moved it to where it was drawn
                b.rigid.rotation = b.now.rotation;
            }
            if (mine) mine.Command = history[tick % Memory];
            if (tick >= GoTick) field.StepCopy(Time.fixedDeltaTime);
            physics.Simulate(Time.fixedDeltaTime);
        }

        /// <summary>Goes back to the snapshot and plays forward again.</summary>
        void Correct()
        {
            hasPending = false;
            foreach (Body b in bodies)
            {
                b.shown = b.ball == null || b.ball.State != CargoState.InHub;
                b.drawn = new Pose { position = b.at.position, rotation = b.at.rotation };
                if (b.trail == null) continue;
                (Vector3 along, Vector3 around) = Speed(b);
                b.slipSpeed += along; // for now, the whole speed on the screen
                b.turnSpeed += around;
            }

            bool first = !Ready;
            int target = Tick;
            float early = TooEarly();
            if (first) { target = pending.Tick + 8; oldest = sentTo = target; }
            else if (margins.Count >= 3 && Mathf.Abs(early) > 12f || target < pending.Tick)
            {
                // Far off, for example after a freeze. Move the clock at once instead of slowly.
                int jump = target < pending.Tick ? pending.Tick + 8 - target : -Mathf.RoundToInt(early);
                target = Mathf.Max(target + jump, pending.Tick);
                gain += target - Tick;
                for (int t = Tick; t < target; t++) { history[t % Memory] = default; gainAt[t % Memory] = gain; }
                if (jump < 0) sentTo = Mathf.Min(sentTo, target);
                if (Tick < pending.Tick) oldest = pending.Tick;
            }
            target = Mathf.Min(target, pending.Tick + MostAhead);

            try { pending.Apply(field); }
            catch (BadPacketException e) { Debug.LogWarning("Ignored a snapshot: " + e.Message); return; }
            applied = pending.Tick;
            foreach (Body b in bodies)
            {
                b.moved = false;
                b.before = b.now = Where(b);
                if (first || applied > Tick) b.trailStart = applied;
                Remember(b, applied);
            }
            for (int t = applied; t < target; t++)
            {
                if (t == target - 1) foreach (Body b in bodies) b.before = Where(b);
                Play(t);
                foreach (Body b in bodies) Remember(b, t + 1);
            }
            LongestReplay = Mathf.Max(LongestReplay, target - applied);
            Tick = target;
            Delay = Mathf.Lerp(Delay, (Tick - applied) * Time.fixedDeltaTime, first ? 1f : 0.1f);

            for (int i = 0; i < bodies.Count; i++)
            {
                Body b = bodies[i];
                b.now = Where(b);
                Pose at = Expected(b);
                b.slip = b.drawn.position - at.position;
                b.turn = b.drawn.rotation * Quaternion.Inverse(at.rotation);
                bool far = first || !b.shown || b.slip.magnitude > JumpDistance || b.ball == null && Quaternion.Angle(b.turn, Quaternion.identity) > JumpAngle;
                if (b.ball == null && !first) Corrected?.Invoke(field.Robots[i], b.slip.magnitude);
                if (far || !b.Loose) b.slip = Vector3.zero;
                if (far || b.ball != null) b.turn = Quaternion.identity; // nobody can tell which way a ball is turned
                if (b.trail == null) continue;
                b.turnLeft = Turns(b.turn);
                (Vector3 along, Vector3 around) = Speed(b);
                (b.slipSpeed, b.turnSpeed) = far ? (Vector3.zero, Vector3.zero) : (b.slipSpeed - along, b.turnSpeed - around);
            }
        }

        void Draw(float dt)
        {
            float keep = Mathf.Exp(-dt / Glide);
            foreach (Body b in bodies)
            {
                if (!b.Loose) continue;
                if (b.trail != null) { DrawOther(b, dt); continue; }
                b.slip *= keep;
                b.turn = Quaternion.Slerp(Quaternion.identity, b.turn, keep);
                if (b.slip.sqrMagnitude < 1e-8f) b.slip = Vector3.zero;
                if (b.slip == Vector3.zero && b.rigid.IsSleeping() && !b.moved) continue; // lying still
                Pose p = Pose.Between(b.before, b.now, part);
                b.at.SetPositionAndRotation(p.position + b.slip, b.turn * p.rotation);
                b.moved = true;
            }
        }

        // ---- Other players' robots ----

        static void Remember(Body b, int tick)
        {
            if (b.trail != null) b.trail[tick % Memory] = Where(b);
        }

        /// <summary>Where a body belongs on the screen, before any gliding.</summary>
        Pose Expected(Body b)
        {
            if (b.trail == null) return Pose.Between(b.before, b.now, part);
            (int tick, float share) = Moment(b);
            return share < 0f ? b.trail[tick % Memory] : Pose.Between(b.trail[tick % Memory], b.trail[(tick + 1) % Memory], share);
        }

        /// <summary>The step a robot is drawn at and the share of the way to the next, or -1 to stay on that step.</summary>
        (int tick, float share) Moment(Body b)
        {
            float back = 1f - part + b.lag;
            int tick = Tick - Mathf.CeilToInt(back);
            return tick < b.trailStart || tick >= Tick ? (Mathf.Clamp(tick, b.trailStart, Tick), -1f) : (tick, Mathf.Clamp01(Mathf.CeilToInt(back) - back));
        }

        /// <summary>How fast a robot moves and turns at the moment it is drawn at, before any gliding.</summary>
        (Vector3 along, Vector3 around) Speed(Body b)
        {
            (int tick, float share) = Moment(b);
            if (share < 0f) return default;
            Pose from = b.trail[tick % Memory], to = b.trail[(tick + 1) % Memory];
            return ((to.position - from.position) / Time.fixedDeltaTime, Turns(to.rotation * Quaternion.Inverse(from.rotation)) / Time.fixedDeltaTime);
        }

        static Vector3 Turns(Quaternion q)
        {
            q.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f) angle -= 360f;
            return Mathf.Abs(angle) < 1e-3f ? Vector3.zero : axis * angle;
        }

        void DrawOther(Body b, float dt)
        {
            float most = Delay / Time.fixedDeltaTime;
            float apart = mine ? Vector3.Distance(mine.Body.position, b.now.position) : float.MaxValue;
            float goal = Mathf.Clamp((apart - Near) / RoomPerStep, 0f, most);
            b.lag = Mathf.SmoothDamp(b.lag, goal, ref b.lagSpeed, CatchUpEase, CatchUp / Time.fixedDeltaTime, dt);
            Settle(ref b.slip, ref b.slipSpeed, dt);
            Settle(ref b.turnLeft, ref b.turnSpeed, dt);
            Pose p = Expected(b);
            b.at.SetPositionAndRotation(p.position + b.slip, Quaternion.AngleAxis(b.turnLeft.magnitude, b.turnLeft) * p.rotation);
            b.moved = true;
        }

        /// <summary>Moves what is left of a correction towards nothing, without any sudden change of speed.</summary>
        static void Settle(ref Vector3 left, ref Vector3 speed, float dt)
        {
            float rate = 1f / OtherGlide, keep = Mathf.Exp(-rate * dt);
            Vector3 pull = (speed + rate * left) * dt;
            left = (left + pull) * keep;
            speed = (speed - rate * pull) * keep;
        }

        void Repeat(Happening h)
        {
            Robot Machine(int i) => i >= 0 && i < field.Robots.Count ? field.Robots[i] : null;
            Robot robot = Machine(h.robot);
            Cargo ball = h.ball < field.Cargo.Count ? field.Cargo[h.ball] : null;
            switch (h.what)
            {
                case Happening.What.Scored: if (ball) field.RepeatScore(ball, (Goal)h.other, (Alliance)h.robot, h.points); break;
                case Happening.What.Foul: field.Match.RepeatFoul((Alliance)h.robot, h.points, h.words); break;
                case Happening.What.Hit: if (robot) HitHeard?.Invoke(robot, Machine(h.other), h.at, h.strength); break;
                default: if (robot && ball) robot.Repeat((Robot.Moment)h.what, ball); break;
            }
        }

        /// <summary>A crash on the host, for whoever makes the noise.</summary>
        public event Action<Robot, Robot, Vector3, float> HitHeard;
    }
}
