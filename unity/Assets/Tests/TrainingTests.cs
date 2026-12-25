using System.Collections;
using System.Linq;
using NUnit.Framework;
using Unity.MLAgents;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace FrcRl.Tests
{
    /// <summary>The loop that training runs: many fields, rewards and new matches.</summary>
    public class TrainingTests
    {
        TrainingArena arena;

        static Lineup Scripts(int robots) => new Lineup { robots = robots, scripted = true };
        static Lineup Learners(int robots) => new Lineup { robots = robots };

        [UnitySetUp]
        public IEnumerator Load()
        {
            Time.captureDeltaTime = 0.3f;
            void Hold(Scene s, LoadSceneMode m)
            {
                arena = Object.FindAnyObjectByType<TrainingArena>();
                arena.enabled = false; // the test chooses who plays
            }
            SceneManager.sceneLoaded += Hold;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Generated/Training.unity", new LoadSceneParameters(LoadSceneMode.Single));
            SceneManager.sceneLoaded -= Hold;
        }

        [TearDown]
        public void RestoreClock() => Time.captureDeltaTime = 0f;

        void Begin(int fields, Lineup blue, Lineup red)
        {
            arena.Begin(fields, blue, red, 7);
            arena.enabled = true;
        }

        [UnityTest]
        [Timeout(200000)]
        public IEnumerator RewardsFollowTheScoreAndTheNextMatchStarts()
        {
            Begin(1, Scripts(3), Learners(3)); // the learners stand still, so blue wins
            TrainingMatch match = arena.Matches[0];
            Assert.That(match.Agents, Has.Count.EqualTo(3));
            int blue = 0, red = 0;
            float before = 0f;
            for (int i = 0; i < 8000 && match.MatchesPlayed == 0; i++)
            {
                if (match.Field.Match.Phase != MatchPhase.Finished)
                {
                    blue = match.Field.Match.Total(Alliance.Blue);
                    red = match.Field.Match.Total(Alliance.Red);
                    before = match.Earned(Alliance.Blue);
                }
                yield return new WaitForFixedUpdate();
            }
            Assert.That(match.MatchesPlayed, Is.EqualTo(1));
            Assert.That(blue, Is.GreaterThan(red));
            Assert.That(before, Is.GreaterThan(0f), "points should be rewarded as they are scored");
            Assert.That(match.LastEarned[0], Is.EqualTo((blue - red) * 0.02f + 1f).Within(0.001f), "points plus the win");
            Assert.That(match.LastEarned[1], Is.EqualTo(-match.LastEarned[0]).Within(0.001f));
            Assert.That(match.Agents.Select(a => a.CompletedEpisodes), Is.All.EqualTo(1));
            Assert.That(match.Field.Match.TimeLeft, Is.GreaterThan(130f), "a new match should have started");
            Assert.That(match.Earned(Alliance.Blue), Is.EqualTo(0f).Within(0.2f));
        }

        [UnityTest]
        [Timeout(200000)]
        public IEnumerator FieldsRunSideBySideWithoutMixing()
        {
            Begin(4, Scripts(3), Scripts(3));
            float[] clocks = arena.Matches.Select(m => m.Field.Match.TimeLeft).ToArray();
            for (int i = 0; i < clocks.Length; i++)
                for (int j = 0; j < i; j++) Assert.That(Mathf.Abs(clocks[i] - clocks[j]), Is.GreaterThan(1f), "matches should be at different times");

            var scored = new int[4];
            for (int i = 0; i < 4000; i++)
            {
                yield return new WaitForFixedUpdate();
                for (int f = 0; f < 4; f++)
                {
                    Field field = arena.Matches[f].Field;
                    scored[f] = Mathf.Max(scored[f], field.Match.CargoPoints(Alliance.Blue) + field.Match.CargoPoints(Alliance.Red));
                    foreach (Robot r in field.Robots) CheckInside(field, r.Body.position, r.name);
                    foreach (Cargo c in field.Cargo) if (c.State == CargoState.Free) CheckInside(field, c.Body.position, c.name);
                }
            }
            Debug.Log($"RESULT side by side: best cargo points so far {string.Join(" ", scored)}, matches finished {string.Join(" ", arena.Matches.Select(m => m.MatchesPlayed))}");
            Assert.That(scored, Is.All.GreaterThan(60));
        }

        static void CheckInside(Field field, Vector3 world, string name)
        {
            Vector3 p = field.transform.InverseTransformPoint(world);
            if (!(Mathf.Abs(p.x) < FieldSpec.HalfLength + 0.25f && Mathf.Abs(p.z) < FieldSpec.HalfWidth + 0.25f && p.y > -0.25f && p.y < 8f))
                Assert.Fail($"{name} on {field.name} is outside it at {p}");
        }

        [UnityTest]
        [Timeout(200000)]
        public IEnumerator WhatRobotsSeeStaysInRange()
        {
            Begin(2, Scripts(3), Scripts(3));
            var self = new float[RobotView.SelfSize];
            var other = new float[RobotView.OtherSize];
            var ball = new float[RobotView.CargoSize];
            float largest = 0f;
            void Check(float[] values, string what)
            {
                for (int i = 0; i < values.Length; i++)
                {
                    if (!(Mathf.Abs(values[i]) < 4f)) Assert.Fail($"{what}, value {i} is {values[i]}");
                    largest = Mathf.Max(largest, Mathf.Abs(values[i]));
                }
            }
            for (int step = 0; step < 1500; step++)
            {
                for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
                foreach (TrainingMatch m in arena.Matches)
                    foreach (Robot r in m.Field.Robots)
                    {
                        RobotView.Self(r, self);
                        Check(self, "itself");
                        foreach (Robot o in m.Field.Robots) if (o != r) { RobotView.Other(r, o, other); Check(other, "another robot"); }
                        foreach (Cargo c in m.Field.Cargo) if (c.State == CargoState.Free) { RobotView.Ball(r, c, ball); Check(ball, "cargo"); }
                    }
            }
            Debug.Log($"RESULT largest value seen {largest:0.00}");
        }

        [UnityTest]
        [Timeout(200000)]
        public IEnumerator SomeMatchesCanStartNearTheEnd([Values(0f, 0.5f, 1f)] float share)
        {
            Begin(16, Learners(1), Learners(0));
            foreach (TrainingMatch m in arena.Matches)
            {
                m.EndgamePractice = share;
                m.Field.Match.SkipTo(1f);
            }
            for (int i = 0; i < 1000 && arena.Matches.Any(m => m.MatchesPlayed == 0); i++) yield return new WaitForFixedUpdate();
            Assert.That(arena.Matches.Select(m => m.MatchesPlayed), Is.All.EqualTo(1));
            float[] left = arena.Matches.Select(m => m.Field.Match.TimeLeft).ToArray();
            int late = left.Count(t => t < 100f);
            Debug.Log($"RESULT practice share {share}: {late} of 16 started late, seconds left {string.Join(" ", left.Select(t => t.ToString("0")))}");
            Assert.That(left.Where(t => t < 100f), Is.All.InRange(7f, 41f));
            int inHangar = arena.Matches.Count(m => m.Field.HangarFor(Alliance.Blue).Contains(m.Field.transform.InverseTransformPoint(m.Field.Robots[0].Body.position), 1.3f));
            if (share == 0f) Assert.That(late, Is.EqualTo(0));
            else if (share == 1f)
            {
                Assert.That(late, Is.EqualTo(16));
                Assert.That(inHangar, Is.InRange(4, 15), "about half should start at the hangar");
            }
            else Assert.That(late, Is.InRange(3, 13));
        }

        [UnityTest]
        public IEnumerator OneRobotCanTrainAlone()
        {
            Begin(2, Learners(1), Learners(0));
            for (int i = 0; i < 200; i++) yield return new WaitForFixedUpdate();
            foreach (TrainingMatch m in arena.Matches)
            {
                Assert.That(m.Field.Robots, Has.Count.EqualTo(1));
                Assert.That(m.Agents, Has.Count.EqualTo(1));
                Assert.That(m.Agents[0].StepCount, Is.EqualTo(40).Within(2), "ten decisions a second");
            }
            Assert.That(Academy.Instance.AutomaticSteppingEnabled, Is.False);
        }
    }
}
