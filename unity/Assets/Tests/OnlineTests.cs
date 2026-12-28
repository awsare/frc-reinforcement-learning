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

        IEnumerator Open(float delay, float jitter, float loss, bool duel = false, float frame = 1f / 60f)
        {
            Time.captureDeltaTime = frame;
            const string path = "Assets/Generated/Match.unity";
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
            if (duel) host.Change(new Setup { duel = true });
            host.StartMatch();
            yield return Seconds(1f);
            realCast = MatchCast.Prepare(real, duel);
            real.Seed(5);
            real.ResetField();
            hosting = HostMatch.Begin(host, real, realCast);
            copyCast = MatchCast.Prepare(copy, duel);
            following = CopyMatch.Begin(guest, copy, copyCast[Spot]);
            yield return Seconds(1f);
        }

        static Field Tidy(Scene scene)
        {
            Field field = null;
            foreach (GameObject o in scene.GetRootGameObjects())
            {
                if (o.name == "Controls") UnityEngine.Object.Destroy(o);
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
            yield return Open(oneWay / 1000f, oneWay / 5000f, 0.02f);
            Assert.That(following.Ready, Is.True);
            for (int i = 0; i < copy.Robots.Count; i++) Assert.That(Vector3.Distance(copy.Robots[i].Body.position, real.Robots[i].Body.position), Is.LessThan(0.01f), "the starting layout");
            Go();

            List<float> own = new List<float>(), others = new List<float>(), jumps = new List<float>();
            following.Corrected += (robot, by) => (robot == copyCast[Spot] ? own : others).Add(by);
            var counts = new Dictionary<string, int>();
            void Count(string what) => counts[what] = counts.TryGetValue(what, out int n) ? n + 1 : 1;
            foreach (var (field, who) in new[] { (real, "host"), (copy, "guest") })
            {
                field.CargoScored += (_, __) => Count(who + " goals");
                field.Match.FoulCalled += (_, __, ___) => Count(who + " fouls");
                foreach (Robot r in field.Robots)
                {
                    r.Shot += (_, __) => Count(who + " shots");
                    r.PickedUp += (_, __) => Count(who + " pickups");
                }
            }
            Vector3 last = copyCast[Spot].transform.position;
            yield return Seconds(145f, () =>
            {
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
            foreach (string what in new[] { "goals", "shots", "pickups", "fouls" })
                Assert.That(counts.GetValueOrDefault("guest " + what), Is.EqualTo(counts.GetValueOrDefault("host " + what)), what);
            Assert.That(counts["host shots"], Is.GreaterThan(40));
            for (int i = 0; i < copy.Robots.Count; i++) Assert.That(Vector3.Distance(copy.Robots[i].Body.position, real.Robots[i].Body.position), Is.LessThan(0.02f), "the final layout");
            Assert.That(hosting.LongestSnapshot, Is.LessThan(1200), "a snapshot has to fit in one packet");
            Assert.That(Percentile(own, 0.5f), Is.LessThan(0.01f), story);
        }
    }
}
