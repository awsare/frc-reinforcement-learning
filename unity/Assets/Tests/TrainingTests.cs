using System.Collections;
using System.Collections.Generic;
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
        public IEnumerator AccuracyLeavesOutCargoThatIsThrownAway()
        {
            Begin(1, Learners(1), Learners(0));
            TrainingMatch match = arena.Matches[0];
            Robot robot = match.Agents[0].Robot;
            arena.enabled = false;
            foreach (Alliance color in new[] { Alliance.Blue, Alliance.Red })
            {
                robot.ResetRobot();
                robot.Load(match.Field.Cargo.First(c => c.Alliance == color && c.State == CargoState.Free));
                robot.Command = new RobotCommand { shooter = ShooterAction.ShootUpper };
                for (int i = 0; i < 100 && robot.Held.Count > 0; i++) yield return new WaitForFixedUpdate();
                Assert.That(robot.Held.Count, Is.EqualTo(0), "it should have shot");
            }
            Assert.That(match.Shooting(Alliance.Blue).shots, Is.EqualTo(2));
            Assert.That(match.OwnShooting(Alliance.Blue).shots, Is.EqualTo(1), "only its own color");
        }

        [UnityTest]
        [Timeout(200000)]
        public IEnumerator TheScriptedClimbCanTakeOverInTime()
        {
            Begin(4, Learners(3), Learners(0));
            var hang = new Dictionary<TrainingMatch, int>();
            foreach (TrainingMatch m in arena.Matches)
            {
                bool on = m.Field.name is "Field 1" or "Field 3";
                foreach (RobotAgent a in m.Agents)
                {
                    Assert.That(a.HangInTime || a.ShareCargo, Is.False, "off unless asked for");
                    a.HangInTime = on;
                }
                m.MatchFinished += done => hang.TryAdd(done, done.Field.Match.HangPoints(Alliance.Blue));
                m.Field.Match.SkipTo(32f);
            }
            for (int i = 0; i < 3000 && hang.Count < 4; i++) yield return new WaitForFixedUpdate();
            Debug.Log($"RESULT hang points {string.Join(", ", hang.Select(h => $"{h.Key.Field.name}: {h.Value}"))}");
            foreach ((TrainingMatch m, int points) in hang.Select(h => (h.Key, h.Value)))
                if (m.Agents[0].HangInTime) Assert.That(points, Is.GreaterThanOrEqualTo(15), "robots that would stand still hang anyway");
                else Assert.That(points, Is.EqualTo(0), "without it they stay on the floor");
        }

        [UnityTest]
        public IEnumerator SomeFieldsCanPlayOneAgainstOne()
        {
            arena.Begin(8, Learners(3), Scripts(3), 7, 2);
            arena.enabled = true;
            for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
            Assert.That(arena.Matches.Count(m => m.Field.Robots.Count == 6 && m.Agents.Count == 3 && m.StatsName == "Match"), Is.EqualTo(6));
            Assert.That(arena.Matches.Count(m => m.Field.Robots.Count == 2 && m.Agents.Count == 1 && m.StatsName == "Duel"), Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator SelfPlayCanKeepSomeScriptedOpponents()
        {
            arena.Begin(32, Learners(3), Learners(3), 7, 6, 10);
            arena.enabled = true;
            for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();
            int Fields(string name, int agents) => arena.Matches.Count(m => m.StatsName == name && m.Agents.Count == agents);
            Debug.Log("RESULT fields: " + string.Join(", ", arena.Matches.GroupBy(m => $"{m.StatsName} with {m.Agents.Count} learning").Select(g => $"{g.Count()} {g.Key}")));
            Assert.That(Fields("Match", 6) + Fields("Duel", 2), Is.EqualTo(22));
            Assert.That(Fields("Match against scripts", 3) + Fields("Duel against scripts", 1), Is.EqualTo(10));
            Assert.That(Fields("Duel", 2) + Fields("Duel against scripts", 1), Is.EqualTo(6));
            TrainingMatch[] scripted = arena.Matches.Where(m => m.StatsName.EndsWith("scripts")).ToArray();
            Assert.That(scripted.Count(m => m.Agents[0].Robot.Alliance == Alliance.Blue), Is.EqualTo(5), "the scripts take turns on both sides");
        }

        [UnityTest]
        public IEnumerator EveryRobotIsCreditedForItsOwnPointsAndFouls()
        {
            arena.OneByOne = true;
            arena.Begin(1, Learners(2), Learners(1), 7);
            TrainingMatch match = arena.Matches[0]; // the arena stays off, so the test drives
            Field field = match.Field;
            Robot shooter = match.Agents[0].Robot, partner = match.Agents[1].Robot, red = match.Agents[2].Robot;
            foreach (Robot r in field.Robots) r.ResetRobot();
            foreach (Cargo c in field.Cargo) c.HoldInHub(field.Hub.transform.position);
            Vector3 At(Vector3 spot) => field.transform.TransformPoint(spot);

            foreach (Cargo c in field.Cargo.Where(c => c.Alliance == Alliance.Blue).Take(2).ToArray()) shooter.Load(c);
            shooter.Teleport(At(new Vector3(-2.5f, 0f, 0f)), Quaternion.Euler(0f, 90f, 0f));
            partner.Teleport(At(new Vector3(-6f, 0f, -3f)), Quaternion.identity);
            red.Teleport(At(new Vector3(6f, 0f, 3f)), Quaternion.identity);
            shooter.Command = new RobotCommand { shooter = ShooterAction.ShootUpper };
            for (int i = 0; i < 200; i++) yield return new WaitForFixedUpdate();
            Assert.That(field.Match.CargoPoints(Alliance.Blue), Is.GreaterThan(0));
            Assert.That(match.Own(0), Is.EqualTo(field.Match.CargoPoints(Alliance.Blue)));
            Assert.That(match.Own(1), Is.Zero, "the partner did nothing");

            // Red drives into the partner in the blue hangar during the endgame.
            field.Match.SkipTo(20f);
            Hangar hangar = field.HangarFor(Alliance.Blue);
            partner.Teleport(At(hangar.Point(2.6f, 1.4f)), Quaternion.Euler(0f, 90f, 0f));
            red.Teleport(At(hangar.Point(4.2f, 1.4f)), Quaternion.Euler(0f, 90f, 0f));
            red.Command = new RobotCommand { velocity = new Vector2(-2f, 0f) };
            for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
            Assert.That(field.Match.HangPoints(Alliance.Blue), Is.EqualTo(15), "blue is awarded a hang");
            Assert.That(match.Own(2), Is.EqualTo(-15f), "and red is to blame");
            Assert.That(match.Own(1), Is.Zero, "the partner did not earn it");

            // Everything keeps running with the rewards handed out one by one.
            arena.enabled = true;
            field.Match.SkipTo(1f);
            for (int i = 0; i < 400 && match.MatchesPlayed == 0; i++) yield return new WaitForFixedUpdate();
            Assert.That(match.MatchesPlayed, Is.EqualTo(1));
            Assert.That(match.Agents.Select(a => a.CompletedEpisodes), Is.All.EqualTo(1));
            Assert.That(match.Own(0), Is.Zero, "a new match starts from nothing");
        }

        [UnityTest]
        [Timeout(200000)]
        public IEnumerator OneRobotPerFieldCanLearnToDefend()
        {
            arena.BeginDefense(16, 5, 4);
            arena.enabled = true;
            foreach (TrainingMatch m in arena.Matches)
            {
                Robot[] defenders = m.Field.Robots.Where(r => r.Defends).ToArray();
                Assert.That(defenders.Length, Is.EqualTo(m.StatsName.StartsWith("Two") ? 2 : 1), m.StatsName);
                foreach (RobotAgent a in m.Agents)
                {
                    var behavior = a.GetComponent<Unity.MLAgents.Policies.BehaviorParameters>();
                    bool learns = behavior.BehaviorType != Unity.MLAgents.Policies.BehaviorType.InferenceOnly;
                    Assert.That(learns, Is.EqualTo(a.Robot.Defends), "only the defender learns");
                    if (learns) Assert.That(behavior.TeamId, Is.EqualTo(0));
                    Assert.That(a.ShareCargo, Is.True);
                    Assert.That(a.AvoidPins, Is.EqualTo(a.Robot.Defends));
                }
            }
            Assert.That(arena.Matches.Count(m => m.Field.Robots.Count == 2), Is.EqualTo(4), "as many duels as asked for");
            for (int i = 0; i < 1500; i++) yield return new WaitForFixedUpdate();
            Assert.That(arena.Matches.Sum(m => m.Field.Match.Total(Alliance.Blue) + m.Field.Match.Total(Alliance.Red)), Is.GreaterThan(100), "the others should be scoring");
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
