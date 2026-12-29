using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FrcRl.Online;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace FrcRl.Tests
{
    /// <summary>
    /// Plays online matches inside one program: a host and another player, each with a whole field, joined by a pretend
    /// network with delay and loss. The other player's robot is driven by a script that only sees that player's copy.
    /// </summary>
    public class OnlineTests
    {
        /// <summary>Keeps the sessions going at the moments the game does.</summary>
        [DefaultExecutionOrder(-100)]
        class Pump : MonoBehaviour
        {
            public readonly List<Session> sessions = new List<Session>();
            void Update() { foreach (Session s in sessions) s.Poll(); }
        }

        const int Spot = 3;

        PracticeLink.Conditions conditions;
        PracticeLink wire;
        Pump pump;
        Session host, guest;
        Field real, copy;
        Robot[] realCast, copyCast;
        HostMatch hosting;
        CopyMatch following;
        Scene second;

        IEnumerator Open(float delay, float jitter, float loss, Setup setup = default, float frame = 1f / 60f)
        {
            Time.captureDeltaTime = frame;
            string path = $"Assets/Generated/{(setup.game == Game.Crescendo ? "Crescendo Match" : "Match")}.unity";
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
            real = Tidy(SceneManager.GetActiveScene());
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Additive, LocalPhysicsMode.Physics3D));
            second = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
            copy = Tidy(second);
            foreach (GameObject o in second.GetRootGameObjects()) foreach (AudioListener a in o.GetComponentsInChildren<AudioListener>()) a.enabled = false;

            conditions = new PracticeLink.Conditions { delay = delay, jitter = jitter, loss = loss, clock = () => Time.time };
            wire = new PracticeLink(conditions);
            pump = new GameObject("Pump").AddComponent<Pump>();
            host = new Session(wire, true, "Host", "1");
            guest = new Session(wire.Join(), false, "Guest", "1");
            pump.sessions.Add(host);
            pump.sessions.Add(guest);
            yield return Seconds(1f);
            host.Change(setup);
            host.StartMatch();
            yield return Seconds(1f);
            realCast = MatchCast.Prepare(real, setup);
            real.Seed(5);
            real.ResetField();
            hosting = HostMatch.Begin(host, real, realCast);
            copyCast = MatchCast.Prepare(copy, setup);
            following = CopyMatch.Begin(guest, copy, copyCast[Spot]);
            yield return Seconds(1f);
        }

        static Field Tidy(Scene scene)
        {
            Field field = null;
            foreach (GameObject o in scene.GetRootGameObjects())
            {
                if (o.name == "Controls") Object.Destroy(o);
                if (o.TryGetComponent(out Field f)) field = f;
            }
            foreach (Robot r in field.Robots) r.Driver.enabled = false;
            return field;
        }

        [UnityTearDown]
        public IEnumerator Close()
        {
            Time.captureDeltaTime = 0f;
            Assert.That(Physics.simulationMode, Is.EqualTo(SimulationMode.FixedUpdate));
            if (second.isLoaded) yield return SceneManager.UnloadSceneAsync(second);
        }

        static IEnumerator Seconds(float s, Action each = null)
        {
            for (float until = Time.time + s; Time.time < until;) { yield return null; each?.Invoke(); }
        }

        void Go()
        {
            hosting.Go(1f);
            for (int i = 0; i < realCast.Length; i++) if (realCast[i] != null && i != Spot) realCast[i].Driver.enabled = true;
            copyCast[Spot].Driver.enabled = true; // the script stands in for a person
        }

        static float Percentile(List<float> all, float share)
        {
            if (all.Count == 0) return 0f;
            all.Sort();
            return all[Mathf.Min(all.Count - 1, (int)(share * all.Count))];
        }

        /// <summary>A whole match over connections from good to poor.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator BothSeeTheSameMatch([Values(10, 50, 100)] int oneWay)
        {
            yield return SameMatch(oneWay, default);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator BothSeeTheSameCrescendoMatch([Values(10, 80)] int oneWay)
        {
            yield return SameMatch(oneWay, new Setup { game = Game.Crescendo });
        }

        IEnumerator SameMatch(int oneWay, Setup setup)
        {
            yield return Open(oneWay / 1000f, oneWay / 5000f, 0.02f, setup);
            Assert.That(following.Ready, Is.True);
            for (int i = 0; i < copy.Robots.Count; i++) Assert.That(Vector3.Distance(copy.Robots[i].Body.position, real.Robots[i].Body.position), Is.LessThan(0.01f), "the starting layout");
            Go();

            List<float> own = new List<float>(), others = new List<float>(), jumps = new List<float>();
            following.Corrected += (robot, by) => (robot == copyCast[Spot] ? own : others).Add(by);
            var counts = new Dictionary<string, int>();
            void Count(string what) => counts[what] = counts.TryGetValue(what, out int n) ? n + 1 : 1;
            foreach (var (field, who) in new[] { (real, "host"), (copy, "guest") })
            {
                field.CargoScored += (ball, _) => { Count(who + " goals"); if (ball.Worth == CrescendoSpec.LoudPoints) Count(who + " loud"); };
                field.Match.FoulCalled += (_, __, ___) => Count(who + " fouls");
                foreach (Robot r in field.Robots)
                {
                    r.Shot += (_, __) => Count(who + " shots");
                    r.PickedUp += (_, __) => Count(who + " pickups");
                }
            }
            Vector3 last = copyCast[Spot].transform.position;
            bool blueKept = false, redKept = false;
            yield return Seconds(145f, () =>
            {
                foreach (Cargo c in copy.Cargo) { blueKept |= c.KeptFor == Alliance.Blue; redKept |= c.KeptFor == Alliance.Red; }
                Vector3 here = copyCast[Spot].transform.position;
                if (copy.enabled) jumps.Add((here - last).magnitude / Time.deltaTime);
                last = here;
            });
            string story = $"{oneWay} ms each way: own robot corrected {Percentile(own, 0.5f) * 1000f:0.0} mm half the time, {Percentile(own, 0.95f) * 1000f:0} mm 95%, {Percentile(own, 0.99f) * 1000f:0} mm 99%; "
                + $"others {Percentile(others, 0.5f) * 1000f:0.0}, {Percentile(others, 0.95f) * 1000f:0}, {Percentile(others, 0.99f) * 1000f:0} mm; fastest seen {Percentile(jumps, 0.999f):0.0} m/s; "
                + $"delay {following.Delay * 1000f:0} ms, replayed at most {following.LongestReplay}, snapshots up to {hosting.LongestSnapshot} bytes, {wire.SentBytes / 1000} KB sent by the host; "
                + $"score {real.Match.Total(Alliance.Blue)}:{real.Match.Total(Alliance.Red)}; " + string.Join(", ", counts.OrderBy(c => c.Key).Select(c => $"{c.Key} {c.Value}"));
            Debug.Log("RESULT online " + story);
            Assert.That(real.Match.Phase, Is.EqualTo(MatchPhase.Finished));
            Assert.That(copy.Match.Phase, Is.EqualTo(MatchPhase.Finished));
            foreach (Alliance a in new[] { Alliance.Blue, Alliance.Red })
            {
                Assert.That(copy.Match.CargoPoints(a), Is.EqualTo(real.Match.CargoPoints(a)));
                Assert.That(copy.Match.HangPoints(a), Is.EqualTo(real.Match.HangPoints(a)));
                Assert.That(copy.Match.FoulPoints(a), Is.EqualTo(real.Match.FoulPoints(a)));
            }
            string Board(Field f) => string.Join(", ", Leaderboard.Of(f).Select(l => $"{l.place} {l.robot.Alliance} {l.robot.Index}: {l.cargo}+{l.hang} -{l.fouls}"));
            Debug.Log("RESULT leaderboard " + Board(real));
            Assert.That(Board(copy), Is.EqualTo(Board(real)));
            Assert.That(real.Robots.Sum(r => r.CargoPoints), Is.InRange(0.9f * (real.Match.CargoPoints(Alliance.Blue) + real.Match.CargoPoints(Alliance.Red)), real.Match.CargoPoints(Alliance.Blue) + real.Match.CargoPoints(Alliance.Red)));
            Assert.That(copy.Cargo.Select(c => c.KeptFor), Is.EqualTo(real.Cargo.Select(c => c.KeptFor)));
            Assert.That((blueKept, redKept), Is.EqualTo(setup.game == Game.Crescendo ? (true, true) : (false, false)), "a guest should see whose notes they are");
            if (setup.game == Game.Crescendo)
            {
                Debug.Log($"RESULT online amplified: host {counts.GetValueOrDefault("host loud")}, guest {counts.GetValueOrDefault("guest loud")}");
                Assert.That(counts.GetValueOrDefault("host loud"), Is.GreaterThan(0), "a speaker should be amplified at some point");
                Assert.That(counts.GetValueOrDefault("guest loud"), Is.EqualTo(counts.GetValueOrDefault("host loud")));
            }
            foreach (string what in new[] { "goals", "shots", "pickups", "fouls" })
                Assert.That(counts.GetValueOrDefault("guest " + what), Is.EqualTo(counts.GetValueOrDefault("host " + what)), what);
            Assert.That(counts["host shots"], Is.GreaterThan(40));
            for (int i = 0; i < copy.Robots.Count; i++) Assert.That(Vector3.Distance(copy.Robots[i].Body.position, real.Robots[i].Body.position), Is.LessThan(0.02f), "the final layout");
            Assert.That(hosting.LongestSnapshot, Is.LessThan(1200), "a snapshot has to fit in one packet");
            Assert.That(Percentile(own, 0.5f), Is.LessThan(0.01f), story);
        }

        /// <summary>How unevenly robots move on a screen: how far their speed is from its average around that moment.</summary>
        class Shake
        {
            const int Around = 7;
            readonly Dictionary<Robot, List<(Vector3 speed, bool near)>> seen = new Dictionary<Robot, List<(Vector3, bool)>>();
            readonly Dictionary<Robot, Vector3> last = new Dictionary<Robot, Vector3>();

            public void Look(Robot r, Robot player)
            {
                Vector3 here = r.transform.position;
                if (!seen.ContainsKey(r)) seen[r] = new List<(Vector3, bool)>();
                else seen[r].Add(((here - last[r]) / Time.deltaTime, Vector3.Distance(here, player.transform.position) < 3f));
                last[r] = here;
            }

            public float Worst(bool near, float share = 0.9f)
            {
                var all = new List<float>();
                foreach (var one in seen.Values)
                    for (int k = Around; k < one.Count - Around; k++)
                    {
                        Vector3 mean = default;
                        for (int j = -Around; j <= Around; j++) mean += one[k + j].speed / (2 * Around + 1);
                        if (one[k].near == near && mean.magnitude > 0.3f) all.Add((one[k].speed - mean).magnitude);
                    }
                return Percentile(all, share);
            }
        }

        /// <summary>Other robots move about as smoothly on a player's screen as on the host's, and never sink into the player's.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator OtherRobotsMoveSmoothly([Values(45, 85)] int oneWay, [Values] bool ramming)
        {
            yield return Open(oneWay / 1000f, 0.012f, 0.01f, frame: 1f / 72f);
            Go();
            yield return Seconds(3f);
            Robot me = copyCast[Spot], prey = null;
            Shake there = new Shake(), here = new Shake();
            var gaps = new List<float>();
            float change = 0f;
            int next = 0;
            me.Driver.enabled = !ramming;
            yield return Seconds(35f, () =>
            {
                foreach (Robot r in copy.Robots) if (r != me) here.Look(r, me);
                foreach (Robot r in real.Robots) if (r != realCast[Spot]) there.Look(r, realCast[Spot]);
                if (!ramming) return;
                if (Time.time > change)
                {
                    Robot[] rivals = copy.Robots.Where(r => r.Alliance != me.Alliance).ToArray();
                    prey = rivals[next++ % rivals.Length];
                    change = Time.time + 6f;
                }
                Vector3 to = prey.transform.position - me.transform.position;
                me.Command = new RobotCommand { velocity = new Vector2(to.x, to.z).normalized * 4f };
                float gap = copy.Robots.Where(r => r != me).Min(r => Vector3.Distance(r.transform.position, me.transform.position));
                if (gap < 1.3f) gaps.Add(gap);
            });
            string story = $"{oneWay} ms each way{(ramming ? ", ramming" : "")}: shake {here.Worst(false):0.00} m/s, {here.Worst(true):0.00} near the player; on the host {there.Worst(false):0.00} and {there.Worst(true):0.00}; "
                + $"delay {following.Delay * 1000f:0} ms; closest {Percentile(gaps, 0.01f):0.00} m in {gaps.Count} frames of contact";
            Debug.Log("RESULT smooth " + story);
            Assert.That(here.Worst(false), Is.LessThan(there.Worst(false) + 0.2f), story);
            Assert.That(here.Worst(true), Is.LessThan(there.Worst(true) + 0.4f), story);
            if (!ramming) yield break;
            Assert.That(gaps.Count, Is.GreaterThan(200), story);
            Assert.That(Percentile(gaps, 0.01f), Is.GreaterThan(0.8f), story);
        }

        void AssertSame(float within, string when)
        {
            for (int i = 0; i < copy.Robots.Count; i++) Assert.That(Vector3.Distance(copy.Robots[i].Body.position, real.Robots[i].Body.position), Is.LessThan(within), when);
            Assert.That(copy.Match.TimeLeft, Is.EqualTo(real.Match.TimeLeft).Within(0.5f), when);
            Assert.That(copy.Match.CargoPoints(Alliance.Blue), Is.EqualTo(real.Match.CargoPoints(Alliance.Blue)).Within(2), when);
        }

        /// <summary>Stops every robot, so both sides can be compared at different times.</summary>
        IEnumerator Settle()
        {
            foreach (Robot r in real.Robots.Concat(copy.Robots)) { r.Driver.enabled = false; r.Command = default; }
            yield return Seconds(2f);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator AOneOnOneWorksToo()
        {
            yield return Open(0.04f, 0.01f, 0.02f, new Setup { blueRobots = 1, redRobots = 1 });
            Assert.That(real.Robots.Count, Is.EqualTo(2));
            Assert.That(copy.Robots.Count, Is.EqualTo(2));
            Go();
            yield return Seconds(25f);
            Assert.That(real.Match.CargoPoints(Alliance.Blue), Is.GreaterThan(0));
            Assert.That(real.Match.CargoPoints(Alliance.Red), Is.GreaterThan(0), "the guest's robot should score");
            yield return Settle();
            AssertSame(0.02f, "after 25 seconds");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator UnevenAlliancesWorkToo()
        {
            yield return Open(0.04f, 0.01f, 0.02f, new Setup { blueRobots = 2, redRobots = 1 });
            foreach (Field f in new[] { real, copy })
            {
                Assert.That(f.Robots.Count(r => r.Alliance == Alliance.Blue), Is.EqualTo(2));
                Assert.That(f.Robots.Count(r => r.Alliance == Alliance.Red), Is.EqualTo(1));
            }
            Go();
            yield return Seconds(25f);
            Assert.That(real.Match.CargoPoints(Alliance.Blue), Is.GreaterThan(0));
            Assert.That(real.Match.CargoPoints(Alliance.Red), Is.GreaterThan(0), "the guest's robot should score");
            yield return Settle();
            AssertSame(0.02f, "after 25 seconds");
        }

        /// <summary>The guest climbs, and hits or misses skill checks that only the guest sees.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator SkillChecksCountTheSameForBoth()
        {
            yield return Open(0.06f, 0.015f, 0.03f);
            hosting.Go(1f);
            yield return Seconds(2f);
            Robot mine = copyCast[Spot], there = realCast[Spot];
            Assert.That(realCast.Count(r => r.Climber.SkillChecks), Is.EqualTo(1), "only a robot somebody drives has skill checks");
            Assert.That(there.Climber.SkillChecks);
            there.Teleport(real.HangarFor(there.Alliance).Point(2.2f, 1.4f), Quaternion.LookRotation(Vector3.left));
            real.Match.SkipTo(30f);
            var seen = new List<SkillCheck.Outcome>();
            var heard = new List<SkillCheck.Outcome>();
            int here = 0, far = 0;
            yield return Seconds(24f, () =>
            {
                SkillCheck c = mine.Climber.Check, d = there.Climber.Check;
                mine.Command = new RobotCommand { climb = ClimbCommand.Up, press = c.showing && here % 3 != 1 && c.needle > c.zone + 0.4f * SkillCheck.GoodZone };
                if (c.count != here) seen.Add(c.outcome);
                if (d.count != far) heard.Add(d.outcome);
                (here, far) = (c.count, d.count);
            });
            Debug.Log($"RESULT skill checks online: {string.Join(", ", heard)}");
            Assert.That(there.Climber.Rung, Is.EqualTo(Rung.Traversal));
            Assert.That(mine.Climber.Rung, Is.EqualTo(Rung.Traversal));
            Assert.That(seen, Is.EqualTo(heard));
            Assert.That(heard.Count, Is.GreaterThanOrEqualTo(3));
            for (int i = 0; i < heard.Count; i++) Assert.That(heard[i], Is.EqualTo(i % 3 == 1 ? SkillCheck.Outcome.Miss : SkillCheck.Outcome.Good), $"check {i + 1}");
        }

        /// <summary>The connection goes dead for a while, then comes back.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator ALongInterruptionHeals()
        {
            yield return Open(0.04f, 0.01f, 0f);
            Robot gone = null, back = null;
            hosting.DriverGone += (r, _) => { gone = r; r.Driver.enabled = true; };
            hosting.DriverHere += (r, _) => { back = r; r.Driver.enabled = false; };
            Go();
            yield return Seconds(10f);
            conditions.loss = 1f;
            float left = copy.Match.TimeLeft;
            yield return Seconds(1f);
            Assert.That(gone, Is.Null, "a second is no reason to take the robot away");
            yield return Seconds(4f);
            Assert.That(gone, Is.EqualTo(realCast[Spot]), "the AI should have taken over");
            Assert.That(copy.Match.TimeLeft, Is.GreaterThan(left - 2f), "without news the copy waits instead of making things up");
            Assert.That(following.Silence, Is.GreaterThan(0f));
            conditions.loss = 0f;
            yield return Seconds(3f);
            Assert.That(back, Is.EqualTo(realCast[Spot]), "the player should have the robot back");
            yield return Settle();
            AssertSame(0.02f, "after the interruption");
        }

        /// <summary>The guest leaves in the middle and comes back with the code.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator LeavingAndComingBack()
        {
            yield return Open(0.04f, 0.01f, 0.02f);
            int left = 0, back = 0;
            hosting.DriverGone += (r, _) => { left++; r.Driver.enabled = true; };
            hosting.DriverHere += (r, _) => { back++; r.Driver.enabled = false; };
            Go();
            yield return Seconds(8f);
            Object.Destroy(following);
            copyCast[Spot].Driver.enabled = false;
            guest.Leave();
            yield return Seconds(3f);
            Assert.That((left, back), Is.EqualTo((1, 0)));

            guest = new Session(wire.Join(), false, "Guest", "1");
            pump.sessions.Add(guest);
            guest.MatchStarting += () => following = CopyMatch.Begin(guest, copy, copyCast[Spot]);
            yield return Seconds(2f);
            Assert.That(guest.Stage, Is.EqualTo(FrcRl.Online.Stage.Match));
            Assert.That((left, back), Is.EqualTo((1, 1)));
            Assert.That(following.GoTick, Is.LessThan(int.MaxValue), "somebody who comes back is told that the match is on");
            copyCast[Spot].Driver.enabled = true;
            yield return Seconds(5f);
            yield return Settle();
            AssertSame(0.02f, "after coming back");
        }

        /// <summary>The guest's game stands still for a second, as it can when Windows is busy.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator AFrozenGameCatchesUp()
        {
            yield return Open(0.04f, 0.01f, 0.02f);
            Go();
            yield return Seconds(6f);
            following.enabled = false;
            yield return Seconds(1f);
            following.enabled = true;
            yield return Seconds(2f);
            var late = new List<float>();
            following.Corrected += (robot, by) => { if (robot == copyCast[Spot]) late.Add(by); };
            yield return Seconds(8f);
            Assert.That(Percentile(late, 0.5f), Is.LessThan(0.01f), "commands should arrive in time again");
            yield return Settle();
            AssertSame(0.02f, "after the freeze");
        }
    }
}
