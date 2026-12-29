using System;
using System.Collections.Generic;
using UnityEngine;

namespace FrcRl.Online
{
    /// <summary>
    /// The host's side of a match. The field here is the real one. Each step this hands the other players' commands to
    /// their robots, and every second step it tells their computers how everything stands.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class HostMatch : MonoBehaviour
    {
        /// <summary>Steps between snapshots, so 25 a second.</summary>
        public const int StepsPerSnapshot = 2;
        /// <summary>A player whose commands stop is driven on as before for this long, then stands still.</summary>
        const int CoastSteps = 15;
        /// <summary>After this long the AI drives until the player is heard from again.</summary>
        const float SilenceLimit = 3f;
        const int Memory = 128;

        class Remote
        {
            public int id, spot;
            public Robot robot;
            public readonly RobotCommand[] commands = new RobotCommand[Memory];
            public readonly int[] ticks = new int[Memory];
            public int newest = -1, lowest = int.MaxValue, late;
            public RobotCommand last;
            public float heard;
            public bool away;
        }

        readonly List<Remote> remotes = new List<Remote>();
        readonly Snapshot snapshot = new Snapshot();
        readonly Packet whole = new Packet();
        Session session;
        Field field;
        Robot[] cast;

        /// <summary>The step about to be played.</summary>
        public int Tick { get; private set; }
        /// <summary>The step the clock and the robots start on. Far away until the countdown.</summary>
        public int GoTick { get; private set; } = int.MaxValue;
        public bool Running => Tick >= GoTick;
        /// <summary>A robot lost its driver, and the AI should take it.</summary>
        public event Action<Robot, int> DriverGone;
        /// <summary>A robot's driver is there, and the AI should let go.</summary>
        public event Action<Robot, int> DriverHere;

        /// <summary>Longest snapshot sent, in bytes. For tests.</summary>
        public int LongestSnapshot { get; private set; }

        public static HostMatch Begin(Session session, Field field, Robot[] cast)
        {
            var m = field.gameObject.AddComponent<HostMatch>();
            m.session = session;
            m.field = field;
            m.cast = cast;
            session.PlayerLoaded += m.Loaded;
            session.PlayerLeft += m.Gone;
            session.MatchPacket += m.Read;
            field.CargoScored += m.Scored;
            field.Match.FoulCalled += m.Foul;
            foreach (Robot r in field.Robots)
            {
                r.PickedUp += (robot, ball) => m.Did(Happening.What.PickedUp, robot, ball);
                r.Shot += (robot, ball) => m.Did(Happening.What.Shot, robot, ball);
                r.Ejected += (robot, ball) => m.Did(Happening.What.Ejected, robot, ball);
            }
            field.enabled = false; // until the countdown ends
            field.gameObject.AddComponent<SnapshotTimer>().Match = m;
            for (int spot = 0; spot < cast.Length; spot++)
                if (cast[spot] != null && session.DriverOf(spot) is Player p && p.id != 0) m.Seat(p.id, spot, away: false);
            return m;
        }

        void OnDestroy()
        {
            session.PlayerLoaded -= Loaded;
            session.PlayerLeft -= Gone;
            session.MatchPacket -= Read;
        }

        Remote Seat(int id, int spot, bool away)
        {
            var r = new Remote { id = id, spot = spot, robot = cast[spot], heard = Time.time, away = away };
            Array.Fill(r.ticks, -1);
            r.robot.Climber.SkillChecks = !away;
            remotes.Add(r);
            return r;
        }

        // ---- Players ----

        void Loaded(int id)
        {
            int spot = session.SpotOf(id);
            if (spot < 0 || cast[spot] == null) return;
            Remote r = remotes.Find(o => o.id == id) ?? Seat(id, spot, away: true);
            r.heard = Time.time;
            if (GoTick != int.MaxValue) SendGo(id);
        }

        void Gone(int spot)
        {
            Remote r = remotes.Find(o => o.spot == spot);
            if (r == null) return;
            remotes.Remove(r);
            r.robot.Command = default;
            r.robot.Climber.SkillChecks = false; // the AI climbs without them
            if (!r.away) DriverGone?.Invoke(r.robot, spot);
        }

        /// <summary>Sets when the match starts, some time from now so everyone hears it early enough to count down together.</summary>
        public void Go(float seconds)
        {
            GoTick = Tick + Mathf.RoundToInt(seconds / Time.fixedDeltaTime);
            foreach (Remote r in remotes) if (session.HasLoaded(r.id)) SendGo(r.id);
        }

        void SendGo(int id)
        {
            Packet p = session.MatchMessage(Kind.Go);
            p.Int(GoTick);
            session.Send(id, p, true);
        }

        void Read(int id, Packet p)
        {
            Remote r = remotes.Find(o => o.id == id);
            if (r == null) return;
            int first = p.Int(), count = p.Below(Memory / 2);
            for (int i = 0; i < count; i++)
            {
                int tick = first + i;
                RobotCommand c = Commands.Read(p);
                // The first version heard counts. Nobody can rewrite the past or fill the future.
                if (tick < Tick || tick >= Tick + Memory || r.ticks[tick % Memory] == tick) continue;
                r.ticks[tick % Memory] = tick;
                r.commands[tick % Memory] = c;
            }
            if (count == 0) return;
            r.newest = Mathf.Clamp(first + count - 1, r.newest, Tick + Memory - 1);
            r.heard = Time.time;
            if (!r.away) return;
            r.away = false;
            r.robot.Climber.SkillChecks = true;
            DriverHere?.Invoke(r.robot, r.spot);
        }

        void FixedUpdate()
        {
            Tick++;
            if (Running && !field.enabled) field.enabled = true;
            foreach (Remote r in remotes)
            {
                if (r.newest >= 0) r.lowest = Mathf.Min(r.lowest, r.newest - Tick);
                bool silent = Time.time - r.heard > SilenceLimit;
                if (!r.away && silent && Running)
                {
                    r.away = true;
                    r.robot.Command = default;
                    r.robot.Climber.SkillChecks = false;
                    DriverGone?.Invoke(r.robot, r.spot);
                }
                if (r.away) continue;
                int slot = Tick % Memory;
                if (r.ticks[slot] == Tick) { r.last = r.commands[slot]; r.late = 0; }
                else if (++r.late > CoastSteps) r.last = default;
                r.robot.Command = r.last;
            }
        }

        // ---- Telling the others ----

        /// <summary>Called just before the field moves, once every robot has its command.</summary>
        void Report()
        {
            if (Tick % StepsPerSnapshot != 0 || remotes.Count == 0) return;
            snapshot.Capture(field, Tick);
            whole.Start(Kind.Snapshot).Byte(session.MatchNumber);
            whole.Byte(0); // room for how early this player's commands arrive
            snapshot.Write(whole);
            LongestSnapshot = Mathf.Max(LongestSnapshot, whole.Length);
            foreach (Remote r in remotes)
            {
                if (!session.HasLoaded(r.id)) continue;
                whole.Bytes[2] = (byte)(sbyte)(r.lowest == int.MaxValue ? sbyte.MinValue : Mathf.Clamp(r.lowest, sbyte.MinValue + 1, sbyte.MaxValue));
                session.Send(r.id, whole, false);
                r.lowest = int.MaxValue;
            }
        }

        void Tell(Happening h)
        {
            if (remotes.Count == 0) return;
            h.tick = Tick;
            Packet p = session.MatchMessage(Kind.Happening);
            h.Write(p);
            session.SendToLoaded(p, true);
        }

        void Did(Happening.What what, Robot robot, Cargo ball) => Tell(new Happening { what = what, robot = robot.Index, ball = IndexOf(ball) });
        void Scored(Cargo ball, Goal goal) => Tell(new Happening { what = Happening.What.Scored, ball = IndexOf(ball), robot = (int)ball.Alliance, other = (int)goal, points = ball.Worth });
        void Foul(Alliance receiver, int points, string reason) => Tell(new Happening { what = Happening.What.Foul, robot = (int)receiver, points = points, words = reason });

        /// <summary>A crash worth hearing. The show notices those, so it has to pass them on.</summary>
        public void Hit(Robot robot, Robot other, Vector3 at, float strength) =>
            Tell(new Happening { what = Happening.What.Hit, robot = robot.Index, other = other ? other.Index : -1, at = at, strength = strength });

        int IndexOf(Cargo ball)
        {
            for (int i = 0; i < field.Cargo.Count; i++) if (field.Cargo[i] == ball) return i;
            return 0;
        }

        /// <summary>Runs after every driver has chosen a command and before the field uses them.</summary>
        [DefaultExecutionOrder(-1)]
        class SnapshotTimer : MonoBehaviour
        {
            public HostMatch Match;
            void FixedUpdate() => Match.Report();
        }
    }
}
