using System.Collections.Generic;
using UnityEngine;
using C = FrcRl.CrescendoSpec;

namespace FrcRl
{
    /// <summary>
    /// The speakers, amps and sources of Crescendo. Two notes in an alliance's amp make its speaker worth more for a while,
    /// without anyone having to ask for it. Scored notes come back out of that alliance's source, at the far end. Its
    /// opponents may not pick those up, or they would never have to leave their own end.
    /// </summary>
    public class CrescendoGoals : Goals
    {
        [Tooltip("Seconds until a scored note is ready at the source")] [SerializeField] float returnDelay = 4f;
        [Tooltip("Seconds between two notes out of one source")] [SerializeField] float sourceInterval = 0.9f;

        const float AmpReach = 0.22f;       // a note this close to the wall is in the amp. Its rim touches the wall at 0.18
        const float NearAmp = 1.5f;         // from the amp to the middle of a robot
        const float SeesRobot = 2.4f;       // the source gives a note to a robot this close
        const float HandsOver = 0.85f;      // or straight into its intake from here, measured to the robot's middle
        const int LaidOut = 2;              // a source keeps this many of its notes ready on the floor in front of it
        const float StuckAfter = 2.5f;      // seconds a note may lie on top of something

        /// <summary>One alliance's amplifier.</summary>
        public struct Amplifier
        {
            /// <summary>Notes in the amp towards the next time.</summary>
            public int banked;
            /// <summary>Seconds and speaker notes left while the speaker is amplified.</summary>
            public float timeLeft;
            public int notesLeft;
        }

        struct Waiting { public Cargo note; public Alliance side; public float left; }

        readonly Amplifier[] amplifiers = new Amplifier[2];
        readonly float[] sourceRests = new float[2];
        readonly List<Waiting> waiting = new List<Waiting>();
        readonly Dictionary<Cargo, float> perched = new Dictionary<Cargo, float>();

        public Amplifier AmplifierOf(Alliance side) => amplifiers[(int)side];
        public void SetAmplifier(Alliance side, Amplifier to) => amplifiers[(int)side] = to;
        public bool IsLoud(Alliance side) => amplifiers[(int)side].timeLeft > 0f;

        /// <summary>Notes an alliance can fetch from its source now or very soon.</summary>
        public int Stock(Alliance side, float within = 1.5f)
        {
            int n = 0;
            foreach (Waiting w in waiting) if (w.side == side && w.left <= within) n++;
            return n;
        }

        // ---- Scoring ----

        public override bool CheckScored(Cargo ball, out Goal goal, out Alliance side)
        {
            Vector3 a = transform.InverseTransformPoint(ball.PreviousPosition), b = transform.InverseTransformPoint(ball.Body.position);
            side = b.x < 0f ? Alliance.Blue : Alliance.Red;
            a.x = C.FromWall(side, a.x);
            b.x = C.FromWall(side, b.x);
            goal = Goal.Upper;
            if (ThroughOpening(a, b)) return true;
            goal = Goal.Lower;
            return IntoAmp(a, b);
        }

        /// <summary>From below through the gap between the wall and the hood. Here X is the distance from the wall.</summary>
        static bool ThroughOpening(Vector3 a, Vector3 b)
        {
            static float Above(Vector3 p) => p.y - Mathf.Lerp(C.OpeningLow, C.OpeningHigh, p.x / C.HoodReach);
            float from = Above(a), to = Above(b);
            if (from >= 0f || to < 0f) return false;
            Vector3 p = Vector3.Lerp(a, b, from / (from - to));
            return p.x <= C.HoodReach && Mathf.Abs(p.z - C.SpeakerZ) < C.OpeningWidth * 0.5f;
        }

        static bool IntoAmp(Vector3 a, Vector3 b)
        {
            const float plane = FieldSpec.HalfWidth - AmpReach;
            if (a.z >= plane || b.z < plane) return false;
            Vector3 p = Vector3.Lerp(a, b, (plane - a.z) / (b.z - a.z));
            return Mathf.Abs(p.x - C.AmpFromWall) < C.AmpWidth * 0.5f && p.y > C.AmpLow && p.y < C.AmpHigh;
        }

        public override int Tally(Goal goal, Alliance side)
        {
            ref Amplifier a = ref amplifiers[(int)side];
            if (goal == Goal.Lower)
            {
                // Notes that arrive while the speaker is loud do not count towards the next time.
                if (a.timeLeft <= 0f && ++a.banked >= C.NotesToAmplify) a = new Amplifier { timeLeft = C.LoudTime, notesLeft = C.LoudNotes };
                return C.AmpPoints;
            }
            if (a.timeLeft <= 0f) return C.SpeakerPoints;
            if (--a.notesLeft <= 0) a = default;
            return C.LoudPoints;
        }

        public override void Take(Cargo note, Goal goal, Field field) => SendToSource(note, Supplied(note.Alliance, field), returnDelay);

        /// <summary>
        /// The alliance to give a note to: usually the one it is meant for. An alliance without robots needs none, and one
        /// that has no more than a spare note left gets it instead.
        /// </summary>
        public Alliance Supplied(Alliance side, Field field)
        {
            Alliance other = side == Alliance.Blue ? Alliance.Red : Alliance.Blue;
            (int notes, int robots) = Share(side, field);
            (int otherNotes, int otherRobots) = Share(other, field);
            return robots == 0 || otherRobots > 0 && otherNotes <= otherRobots + 1 && notes > robots + 1 ? other : side;
        }

        /// <summary>How many notes only this alliance can use now, and how many robots it has.</summary>
        (int notes, int robots) Share(Alliance side, Field field)
        {
            int notes = 0, robots = 0;
            foreach (Waiting w in waiting) if (w.side == side) notes++;
            foreach (Cargo c in field.Cargo) if (c.State == CargoState.Free && c.KeptFor == side) notes++;
            foreach (Robot r in field.Robots)
            {
                if (r.Alliance != side) continue;
                robots++;
                notes += r.Held.Count;
            }
            return (notes, robots);
        }

        /// <summary>Puts a note in an alliance's source, to come out after some time.</summary>
        public void SendToSource(Cargo note, Alliance side, float delay)
        {
            waiting.RemoveAll(w => w.note == note);
            perched.Remove(note);
            note.HoldInHub(transform.TransformPoint(C.Source(side)));
            waiting.Add(new Waiting { note = note, side = side, left = delay });
        }

        // ---- Sources ----

        public override void Step(float dt, Field field)
        {
            StepCopy(dt);
            foreach (Cargo c in field.Cargo) if (c.State == CargoState.Free) FreeIfPerched(c, dt, field);
            for (int i = waiting.Count - 1; i >= 0; i--)
            {
                Waiting w = waiting[i];
                // A note moved elsewhere by a reset or a test is no longer the source's to give.
                if (w.note.State != CargoState.InHub) { waiting.RemoveAt(i); continue; }
                w.left -= dt;
                waiting[i] = w;
            }
            foreach (Alliance side in new[] { Alliance.Blue, Alliance.Red })
            {
                if ((sourceRests[(int)side] -= dt) > 0f) continue;
                int next = waiting.FindIndex(w => w.side == side && w.left <= 0f);
                if (next < 0 || !Give(waiting[next].note, side, field)) continue;
                waiting.RemoveAt(next);
                sourceRests[(int)side] = sourceInterval;
            }
        }

        public override void StepCopy(float dt)
        {
            for (int i = 0; i < 2; i++)
            {
                if (amplifiers[i].timeLeft <= 0f) continue;
                amplifiers[i].timeLeft -= dt;
                if (amplifiers[i].timeLeft <= 0f) amplifiers[i] = default;
            }
        }

        /// <summary>
        /// Hands a note to a robot that is waiting with its intake running, or slides one out in front of a robot that is
        /// close. While nobody is there, it only puts out a few. Returns false if the note stays in.
        /// </summary>
        bool Give(Cargo note, Alliance side, Field field)
        {
            Vector3 face = C.Source(side), outward = C.SourceOut(side), along = Vector3.Cross(Vector3.up, outward);
            bool wanted = false;
            foreach (Robot r in field.Robots)
            {
                if (r.Alliance != side || r.Climber.OffFloor || r.Held.Count >= r.Spec.capacity) continue;
                Vector3 at = field.transform.InverseTransformPoint(r.Body.position) - face;
                float away = Vector3.Dot(at, outward), aside = Mathf.Abs(Vector3.Dot(at, along));
                if (away > SeesRobot || aside > SeesRobot) continue;
                bool facing = Vector3.Dot(r.Body.rotation * Vector3.forward, field.transform.rotation * -outward) > 0.7f;
                if (away < HandsOver && aside < C.ChuteWidth * 0.5f && facing)
                {
                    if (r.Command.intake && field.Match.RobotsEnabled) { r.Receive(note); return true; }
                    continue; // it only has to switch its intake on
                }
                wanted = true;
            }
            if (!wanted)
            {
                int ready = 0;
                foreach (Cargo c in field.Cargo) if (c.State == CargoState.Free && c.KeptFor == side) ready++;
                if (ready >= LaidOut) return false;
            }
            Vector3 from = field.transform.TransformPoint(face + outward * 0.25f + along * (C.ChuteWidth * 0.5f - 0.3f) * (2f * field.Random01() - 1f) + Vector3.up * C.ChuteHeight);
            if (!field.IsClear(from, C.NoteRadius) || IsNoteAt(face + outward * 0.9f, 0.7f, field)) return false;
            float speed = wanted ? 1.3f : 3.5f; // farther out when nobody is there to take it
            note.Release(from, field.transform.rotation * (outward * speed + Vector3.down * 0.4f));
            note.KeptFor = side;
            return true;
        }

        static bool IsNoteAt(Vector3 point, float radius, Field field)
        {
            foreach (Cargo c in field.Cargo)
                if (c.State == CargoState.Free && (field.transform.InverseTransformPoint(c.Body.position) - point).sqrMagnitude < radius * radius) return true;
            return false;
        }

        /// <summary>A note that came to rest on top of something goes back to the source it is from, or the one at that end.</summary>
        void FreeIfPerched(Cargo c, float dt, Field field)
        {
            if (c.Body.position.y - transform.position.y < c.RestHeight + 0.08f || c.Body.linearVelocity.sqrMagnitude > 0.04f) { perched.Remove(c); return; }
            perched.TryGetValue(c, out float time);
            if ((perched[c] = time + dt) < StuckAfter) return;
            Alliance end = transform.InverseTransformPoint(c.Body.position).x > 0f ? Alliance.Blue : Alliance.Red;
            SendToSource(c, Supplied(c.KeptFor ?? end, field), returnDelay);
        }

        public override void Clear()
        {
            waiting.Clear();
            perched.Clear();
            System.Array.Clear(amplifiers, 0, 2);
            System.Array.Clear(sourceRests, 0, 2);
        }

        // ---- Aiming ----

        /// <summary>True for a robot close enough to its own amp to mean that one, not the speaker.</summary>
        public bool IsAtAmp(Robot robot)
        {
            Vector3 way = Target(Goal.Lower, robot.Alliance) - robot.transform.position;
            return new Vector2(way.x, way.z).magnitude < NearAmp;
        }

        public override Vector3 Target(Goal goal, Alliance side) => transform.TransformPoint(goal == Goal.Upper
            ? C.Point(side, C.HoodReach * 0.5f, (C.OpeningLow + C.OpeningHigh) * 0.5f, C.SpeakerZ)
            : C.Point(side, C.AmpFromWall, (C.AmpLow + C.AmpHigh) * 0.5f, FieldSpec.HalfWidth - AmpReach));

        /// <summary>Robots stand right against the amp. A point well behind it keeps them nearly square to it.</summary>
        public override Vector3 AimPoint(Goal goal, Alliance side) =>
            Target(goal, side) + (goal == Goal.Lower ? transform.forward * 1.2f : Vector3.zero);

        public override float Flight(Vector3 from, Goal goal, Alliance side, RobotSpec spec, out float distance, out float up)
        {
            Vector3 way = Target(goal, side) - from;
            distance = Mathf.Max(0.05f, new Vector2(way.x, way.z).magnitude);
            float g = -Physics.gravity.y, time;
            if (goal == Goal.Lower)
            {
                // A soft toss that only reaches the amp from close by.
                distance = Mathf.Min(distance, spec.tossReach);
                up = Mathf.Sqrt(2f * g * (Mathf.Max(0f, way.y) + 0.12f));
                time = (up + Mathf.Sqrt(Mathf.Max(0f, up * up - 2f * g * way.y))) / g;
                return time;
            }
            // Always the same launch speed. Of the two ways to get there, take the flat one.
            float s = spec.launchSpeed * spec.launchSpeed - g * way.y, reach = distance * distance + way.y * way.y;
            float t2 = 2f * (s - Mathf.Sqrt(Mathf.Max(0f, s * s - g * g * reach))) / (g * g);
            time = Mathf.Sqrt(Mathf.Max(t2, 1e-4f));
            up = way.y / time + 0.5f * g * time;
            return time;
        }
    }
}
