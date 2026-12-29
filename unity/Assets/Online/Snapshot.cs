using System.Collections.Generic;
using UnityEngine;

namespace FrcRl.Online
{
    /// <summary>
    /// Everything about a match at one moment: enough for another computer to carry on from there by itself.
    /// Positions are on the field, so it does not matter where either field stands.
    /// </summary>
    public class Snapshot
    {
        const float Room = 12f, Fast = 20f, Spin = 24f, BallSpin = 50f;
        const int NoBall = 255;

        struct Machine
        {
            public Vector3 position, velocity, push;
            public float yaw, spin, twist;
            public RobotCommand command;
            public int first, second;
            public int cargo, fouls; // for the leaderboard
            public Climber.Memory climb;
        }

        enum Ball { Resting, Moving, Stored, InHub }

        struct Sphere
        {
            public Ball state;
            public Vector3 position, velocity, spin;
            public float peak, rise;
            public Alliance? keptFor; // only in Crescendo
        }

        /// <summary>The step this was taken just before.</summary>
        public int Tick { get; private set; }
        public MatchPhase Phase { get; private set; }

        Match.Memory match;
        readonly CrescendoGoals.Amplifier[] amplifiers = new CrescendoGoals.Amplifier[2]; // only used in Crescendo
        bool crescendo;
        readonly List<Machine> robots = new List<Machine>();
        readonly List<Sphere> balls = new List<Sphere>();

        // ---- On the host ----

        public void Capture(Field field, int tick)
        {
            Tick = tick;
            match = field.Match.Save();
            Phase = match.phase;
            crescendo = field.Speakers != null;
            if (crescendo) for (int i = 0; i < 2; i++) amplifiers[i] = field.Speakers.AmplifierOf((Alliance)i);
            robots.Clear();
            balls.Clear();
            Transform ground = field.transform;
            foreach (Robot r in field.Robots)
            {
                var m = new Machine
                {
                    position = ground.InverseTransformPoint(r.Body.position), yaw = r.Body.rotation.eulerAngles.y,
                    command = r.Command, climb = r.Climber.Save(), cargo = r.CargoPoints, fouls = r.FoulsGiven,
                    first = r.Held.Count > 0 ? IndexOf(field, r.Held[0]) : NoBall, second = r.Held.Count > 1 ? IndexOf(field, r.Held[1]) : NoBall,
                };
                if (!r.Climber.OffFloor)
                {
                    m.velocity = r.Body.linearVelocity;
                    m.spin = r.Body.angularVelocity.y;
                    (m.push, m.twist) = r.Leaning;
                }
                robots.Add(m);
            }
            foreach (Cargo c in field.Cargo)
            {
                var b = new Sphere { state = c.State == CargoState.Stored ? Ball.Stored : c.State == CargoState.InHub ? Ball.InHub : c.Body.IsSleeping() ? Ball.Resting : Ball.Moving };
                if (c.State == CargoState.Free)
                {
                    b.position = ground.InverseTransformPoint(c.Body.position);
                    b.keptFor = c.KeptFor;
                    if (b.state == Ball.Moving)
                    {
                        b.velocity = c.Body.linearVelocity;
                        b.spin = c.Body.angularVelocity;
                        (b.peak, b.rise) = c.Bounce;
                    }
                }
                balls.Add(b);
            }
        }

        static int IndexOf(Field field, Cargo ball)
        {
            for (int i = 0; i < field.Cargo.Count; i++) if (field.Cargo[i] == ball) return i;
            return NoBall;
        }

        // ---- On the way ----

        public void Write(Packet p)
        {
            p.Int(Tick);
            p.Byte((int)match.phase);
            p.Float(match.timeLeft);
            p.Float(match.settled);
            p.Short(match.blueCargo); p.Short(match.redCargo); p.Short(match.blueFouls); p.Short(match.redFouls);
            p.Bool(crescendo);
            if (crescendo)
                foreach (CrescendoGoals.Amplifier a in amplifiers)
                {
                    p.Byte(a.banked | a.notesLeft << 4);
                    if (a.notesLeft > 0) p.Float(a.timeLeft);
                }
            p.Byte(robots.Count);
            foreach (Machine m in robots)
            {
                Commands.Write(p, m.command);
                p.Byte(m.first);
                p.Byte(m.second);
                p.Short(m.cargo);
                p.Short(m.fouls);
                p.Vector(m.position, Room);
                p.Angle(m.yaw);
                Climber.Memory c = m.climb;
                p.Byte((int)c.state | (int)c.rung << 2 | (c.awarded ? 32 : 0) | (c.checks ? 64 : 0));
                if (c.state != ClimbState.Idle) p.Byte((int)c.goal | c.lane << 3);
                if (c.state == ClimbState.Climbing)
                {
                    p.Float(c.progress);
                    p.Vector(c.from, Room);
                    p.Angle(c.fromYaw);
                }
                if (OffFloor(c) && c.checks) Write(p, c.check);
                if (OffFloor(c)) continue;
                p.Small(m.velocity.x, Fast);
                p.Small(m.velocity.z, Fast);
                p.Small(m.spin, Spin);
                p.Short(Mathf.FloatToHalf(m.push.x)); p.Short(Mathf.FloatToHalf(m.push.z)); p.Short(Mathf.FloatToHalf(m.twist));
            }
            p.Byte(balls.Count);
            for (int i = 0; i < balls.Count; i += 4)
            {
                int states = 0;
                for (int k = 0; k < 4 && i + k < balls.Count; k++) states |= (int)balls[i + k].state << 2 * k;
                p.Byte(states);
            }
            foreach (Sphere b in balls)
            {
                if (b.state != Ball.Resting && b.state != Ball.Moving) continue;
                p.Vector(b.position, Room);
                if (crescendo) p.Byte(b.keptFor is Alliance side ? 1 + (int)side : 0);
                if (b.state != Ball.Moving) continue;
                p.Vector(b.velocity, Fast);
                p.Tiny(b.spin.x, BallSpin); p.Tiny(b.spin.y, BallSpin); p.Tiny(b.spin.z, BallSpin);
                p.Small(b.peak, Room);
                p.Small(b.rise, Fast);
            }
        }

        static void Write(Packet p, SkillCheck k)
        {
            p.Byte((k.showing ? 1 : 0) | (k.held ? 2 : 0) | (int)k.outcome << 2 | k.count << 4);
            p.Float(k.showing ? k.needle : k.wait);
            if (k.showing) p.Byte(Mathf.RoundToInt(k.zone * 255f));
            else p.Float(k.pull);
        }

        static SkillCheck ReadCheck(Packet p)
        {
            int bits = p.Byte();
            var k = new SkillCheck { showing = (bits & 1) != 0, held = (bits & 2) != 0, outcome = (SkillCheck.Outcome)(bits >> 2 & 3), count = bits >> 4 };
            float time = p.Float();
            if (k.showing) (k.needle, k.zone) = (time, p.Byte() / 255f);
            else (k.wait, k.pull) = (time, p.Float());
            return k;
        }

        static bool OffFloor(Climber.Memory c) => c.state == ClimbState.Climbing || c.state == ClimbState.Hanging;

        public void Read(Packet p)
        {
            Tick = p.Int();
            match.phase = Phase = (MatchPhase)p.Below(3);
            match.timeLeft = p.Float();
            match.settled = p.Float();
            match.blueCargo = p.Short(); match.redCargo = p.Short(); match.blueFouls = p.Short(); match.redFouls = p.Short();
            crescendo = p.Bool();
            if (crescendo)
                for (int i = 0; i < 2; i++)
                {
                    int bits = p.Byte();
                    amplifiers[i] = new CrescendoGoals.Amplifier { banked = bits & 15, notesLeft = bits >> 4 };
                    if (amplifiers[i].notesLeft > 0) amplifiers[i].timeLeft = p.Float();
                }
            robots.Clear();
            for (int left = p.Below(7); left > 0; left--)
            {
                var m = new Machine { command = Commands.Read(p), first = p.Byte(), second = p.Byte(), cargo = p.Short(), fouls = p.Short(), position = p.Vector(Room), yaw = p.Angle() };
                int bits = p.Byte();
                m.climb = new Climber.Memory { state = (ClimbState)(bits & 3), rung = (Rung)(bits >> 2 & 7), awarded = (bits & 32) != 0, checks = (bits & 64) != 0 };
                if (m.climb.state != ClimbState.Idle)
                {
                    bits = p.Byte();
                    m.climb.goal = (Rung)(bits & 7);
                    m.climb.lane = bits >> 3;
                }
                if (m.climb.rung > Rung.Chain || m.climb.goal > Rung.Chain || m.climb.lane >= Mathf.Max(Hangar.LaneCount, ChainStage.LaneCount)) throw new BadPacketException("no such rung");
                if (m.climb.state == ClimbState.Climbing)
                {
                    m.climb.progress = p.Float();
                    m.climb.from = p.Vector(Room);
                    m.climb.fromYaw = p.Angle();
                }
                if (OffFloor(m.climb) && m.climb.checks) m.climb.check = ReadCheck(p);
                if (!OffFloor(m.climb))
                {
                    m.velocity.x = p.Small(Fast);
                    m.velocity.z = p.Small(Fast);
                    m.spin = p.Small(Spin);
                    m.push.x = Mathf.HalfToFloat((ushort)p.Short()); m.push.z = Mathf.HalfToFloat((ushort)p.Short()); m.twist = Mathf.HalfToFloat((ushort)p.Short());
                }
                robots.Add(m);
            }
            balls.Clear();
            int count = p.Below(65);
            for (int i = 0; i < count; i += 4)
            {
                int states = p.Byte();
                for (int k = 0; k < 4 && i + k < count; k++) balls.Add(new Sphere { state = (Ball)(states >> 2 * k & 3) });
            }
            for (int i = 0; i < count; i++)
            {
                Sphere b = balls[i];
                if (b.state == Ball.Resting || b.state == Ball.Moving)
                {
                    b.position = p.Vector(Room);
                    int side = crescendo ? p.Below(3) : 0;
                    if (side > 0) b.keptFor = (Alliance)(side - 1);
                }
                if (b.state == Ball.Moving)
                {
                    b.velocity = p.Vector(Fast);
                    b.spin = new Vector3(p.Tiny(BallSpin), p.Tiny(BallSpin), p.Tiny(BallSpin));
                    b.peak = p.Small(Room);
                    b.rise = p.Small(Fast);
                }
                balls[i] = b;
            }
        }

        // ---- On a player's computer ----

        /// <summary>Puts a copy of the match into this state.</summary>
        public void Apply(Field field)
        {
            if (field.Robots.Count != robots.Count || field.Cargo.Count != balls.Count || crescendo != (field.Speakers != null)) throw new BadPacketException("a different field");
            Transform ground = field.transform;
            field.Match.Restore(match);
            field.SiteFor(Alliance.Blue).Clear();
            field.SiteFor(Alliance.Red).Clear();
            if (crescendo) for (int i = 0; i < 2; i++) field.Speakers.SetAmplifier((Alliance)i, amplifiers[i]);
            for (int i = 0; i < robots.Count; i++)
            {
                Machine m = robots[i];
                Robot r = field.Robots[i];
                r.Climber.Restore(m.climb);
                r.Place(ground.TransformPoint(m.position), Quaternion.Euler(0f, m.yaw, 0f), m.velocity, m.spin);
                r.Leaning = (m.push, m.twist);
                r.Command = m.command;
                (r.CargoPoints, r.FoulsGiven) = (m.cargo, m.fouls);
                Cargo Held(int index) => index == NoBall ? null : index < balls.Count && balls[index].state == Ball.Stored ? field.Cargo[index] : throw new BadPacketException("no such ball");
                r.SetHeld(Held(m.first), Held(m.second));
            }
            for (int i = 0; i < balls.Count; i++)
            {
                Sphere b = balls[i];
                Cargo c = field.Cargo[i];
                if (b.state == Ball.InHub) { if (c.State != CargoState.InHub) c.HoldInHub(field.Goals.transform.position); }
                else if (b.state != Ball.Stored)
                {
                    Vector3 at = ground.TransformPoint(b.position);
                    // Leaving a ball that is already lying there alone saves waking it up.
                    if (b.state != Ball.Resting || c.State != CargoState.Free || !c.Body.IsSleeping() || (c.Body.position - at).sqrMagnitude >= 1e-6f)
                    {
                        c.Restore(at, b.velocity, b.spin, b.state == Ball.Moving ? (b.peak, b.rise) : (at.y, 0f));
                        if (b.state == Ball.Resting) c.Body.Sleep();
                    }
                    c.KeptFor = b.keptFor;
                }
            }
        }
    }
}
