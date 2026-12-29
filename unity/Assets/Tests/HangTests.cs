using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FrcRl.Tests
{
    public class HangTests : FieldTest
    {
        static readonly RobotCommand Up = new RobotCommand { climb = ClimbCommand.Up };
        static readonly RobotCommand Low = new RobotCommand { climb = ClimbCommand.Low };

        [UnityTest]
        public IEnumerator OnlyInYourOwnHangarDuringTheEndgame()
        {
            ClearCargo();
            blue.Teleport(InHangar(Alliance.Blue, 2.2f, 1.4f), Facing(Vector3.right));
            blue.Command = Up;
            yield return Seconds(2f);
            Assert.That(blue.Climber.State, Is.EqualTo(ClimbState.Idle), "before the endgame");

            field.Match.SkipTo(30f);
            blue.Teleport(InHangar(Alliance.Red, 2.2f, 1.4f), Facing(Vector3.right));
            yield return Seconds(1f);
            Assert.That(blue.Climber.State, Is.EqualTo(ClimbState.Idle), "in the red hangar");

            blue.Teleport(new Vector3(-3f, 0f, 1f), Facing(Vector3.right));
            yield return Seconds(1f);
            Assert.That(blue.Climber.State, Is.EqualTo(ClimbState.Idle), "in the open");
        }

        [UnityTest]
        public IEnumerator HoldingClimbsMidHighTraversal()
        {
            ClearCargo();
            field.Match.SkipTo(30f);
            blue.Teleport(InHangar(Alliance.Blue, 2.2f, 1.4f), Facing(Vector3.right));
            blue.Command = Up;
            string times = "";
            Rung last = Rung.None;
            yield return Seconds(17f, () =>
            {
                if (blue.Climber.Rung == last) return;
                last = blue.Climber.Rung;
                times += $" {last} {30f - field.Match.TimeLeft:0.0}s ({field.Match.HangPoints(Alliance.Blue)} pts, y {blue.Body.position.y:0.00})";
            });
            Debug.Log($"RESULT full climb:{times}");
            Assert.That(last, Is.EqualTo(Rung.Traversal));
            Assert.That(field.Match.HangPoints(Alliance.Blue), Is.EqualTo(15));
            Assert.That(blue.Body.position.y, Is.EqualTo(FieldSpec.RungHeight(Rung.Traversal) - Climber.HookHeight).Within(0.01f));

            field.ResetField();
            yield return Seconds(0.2f);
            Assert.That(blue.Climber.State, Is.EqualTo(ClimbState.Idle));
            blue.Command = Go(2f, 0f);
            Vector3 at = blue.Body.position;
            yield return Seconds(0.3f);
            Assert.That(Vector3.Distance(blue.Body.position, at), Is.GreaterThan(0.2f), "drives again after a restart");
            Assert.That(Mathf.Abs(blue.Body.position.y), Is.LessThan(0.01f));
        }

        [UnityTest]
        public IEnumerator LettingGoStopsAtTheCurrentRung()
        {
            ClearCargo();
            field.Match.SkipTo(30f);
            blue.Teleport(InHangar(Alliance.Blue, 2.2f, 1.4f), Facing(Vector3.right));
            blue.Command = Up;
            yield return Seconds(3f); // off the floor, on the way to mid
            blue.Command = Go(4f, 0f);
            yield return Seconds(6f);
            Assert.That(blue.Climber.State, Is.EqualTo(ClimbState.Hanging));
            Assert.That(blue.Climber.Rung, Is.EqualTo(Rung.Mid));
            Assert.That(field.Match.Total(Alliance.Blue), Is.EqualTo(6));
        }

        /// <summary>A whole climb to traversal by a person who answers the skill checks in some way.</summary>
        IEnumerator ClimbWithChecks(System.Func<SkillCheck, bool> press, System.Collections.Generic.List<SkillCheck.Outcome> outcomes, System.Action<float> took)
        {
            field.ResetField();
            ClearCargo();
            field.Match.SkipTo(60f);
            blue.Teleport(InHangar(Alliance.Blue, 2.2f, 1.4f), Facing(Vector3.right));
            field.Match.SkipTo(30f);
            blue.Climber.SkillChecks = press != null;
            float before = 0f, slid = 0f;
            int seen = 0;
            for (int i = 0; i < 1450 && blue.Climber.Rung != Rung.Traversal; i++)
            {
                SkillCheck check = blue.Climber.Check;
                blue.Command = new RobotCommand { climb = ClimbCommand.Up, press = press != null && press(check) };
                yield return new WaitForFixedUpdate();
                check = blue.Climber.Check;
                if (check.count != seen) outcomes?.Add(check.outcome);
                seen = check.count;
                Assert.That(blue.Climber.Progress, Is.InRange(0f, 1f));
                Assert.That(blue.Climber.State == ClimbState.Hanging && check.showing, Is.False, "a check never lasts past the rung");
                if (check.Slipping && blue.Climber.Progress < before) slid += before - blue.Climber.Progress;
                before = blue.Climber.Progress;
            }
            Assert.That(blue.Climber.Rung, Is.EqualTo(Rung.Traversal));
            if (press != null && outcomes.All(o => o != SkillCheck.Outcome.Miss)) Assert.That(slid, Is.Zero);
            took(30f - field.Match.TimeLeft);
        }

        [UnityTest]
        public IEnumerator SkillChecksDecideHowFastAPersonClimbs()
        {
            float plain = 0f, great = 0f, good = 0f, missed = 0f;
            yield return ClimbWithChecks(null, null, t => plain = t);
            var outcomes = new System.Collections.Generic.List<SkillCheck.Outcome>();
            yield return ClimbWithChecks(c => c.showing && c.needle > c.zone, outcomes, t => great = t);
            int checks = outcomes.Count;
            Assert.That(outcomes, Has.All.EqualTo(SkillCheck.Outcome.Great));
            Assert.That(checks, Is.InRange(3, 5));
            Assert.That(plain - great, Is.InRange(0.2f * checks, SkillCheck.BoostGain * checks + 0.1f), "a great hit saves time");

            outcomes.Clear();
            yield return ClimbWithChecks(c => c.showing && c.needle > c.zone + 0.6f * SkillCheck.GoodZone, outcomes, t => good = t);
            Assert.That(outcomes, Has.All.EqualTo(SkillCheck.Outcome.Good));
            Assert.That(good, Is.EqualTo(plain).Within(0.06f), "a good hit changes nothing");

            outcomes.Clear();
            yield return ClimbWithChecks(c => false, outcomes, t => missed = t);
            Assert.That(outcomes, Has.All.EqualTo(SkillCheck.Outcome.Miss));
            Assert.That((missed - plain) / outcomes.Count, Is.InRange(0.8f, 1.6f), "seconds lost by a miss");
            Debug.Log($"RESULT climb to traversal: {plain:0.0} s without checks, {great:0.0} s with {checks} great hits, {good:0.0} s with good hits, {missed:0.0} s with {outcomes.Count} misses");
        }

        [UnityTest]
        public IEnumerator PressingAtTheWrongTimeIsAMiss()
        {
            var outcomes = new System.Collections.Generic.List<SkillCheck.Outcome>();
            yield return ClimbWithChecks(c => c.showing && c.needle > 0.1f, outcomes, _ => { });
            Assert.That(outcomes, Has.All.EqualTo(SkillCheck.Outcome.Miss), "too early");
            outcomes.Clear();
            yield return ClimbWithChecks(c => true, outcomes, _ => { });
            Assert.That(outcomes, Has.All.EqualTo(SkillCheck.Outcome.Miss), "holding the button down");
            outcomes.Clear();
            yield return ClimbWithChecks(c => Time.frameCount % 2 == 0 || Mathf.RoundToInt(Time.fixedTime / Time.fixedDeltaTime) % 4 < 2, outcomes, _ => { });
            Assert.That(outcomes, Has.All.EqualTo(SkillCheck.Outcome.Miss), "hammering the button");
        }

        [UnityTest]
        public IEnumerator LowRungIsQuick()
        {
            ClearCargo();
            field.Match.SkipTo(30f);
            blue.Teleport(InHangar(Alliance.Blue, 2.2f, 1.4f), Facing(Vector3.right));
            blue.Command = Low;
            yield return Seconds(5f);
            Assert.That(blue.Climber.Rung, Is.EqualTo(Rung.Low));
            Assert.That(field.Match.HangPoints(Alliance.Blue), Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator BuzzerCountsTheLastRungReached()
        {
            ClearCargo();
            blue.Teleport(InHangar(Alliance.Blue, 2.2f, 1.4f), Facing(Vector3.right));
            field.Match.SkipTo(7f); // time for mid, not high
            blue.Command = Up;
            yield return Seconds(12f);
            Assert.That(field.Match.Phase, Is.EqualTo(MatchPhase.Finished));
            Assert.That(blue.Climber.Rung, Is.EqualTo(Rung.Mid));
            Assert.That(field.Match.Total(Alliance.Blue), Is.EqualTo(6));
        }

        [UnityTest]
        [Timeout(300000)]
        public IEnumerator LinesUpFromAnywhereInTheHangar([Values(ClimbCommand.Up, ClimbCommand.Low)] ClimbCommand command)
        {
            ClearCargo();
            var random = new System.Random(3);
            float slowest = 0f, total = 0f;
            const int tries = 80;
            for (int i = 0; i < tries; i++)
            {
                field.ResetField();
                ClearCargo();
                field.Match.SkipTo(30f);
                // Between the truss legs, coming in from the front or the side, at any heading.
                bool front = random.Next(2) == 0;
                float fromWall = front ? Mathf.Lerp(2.4f, 3.2f, (float)random.NextDouble()) : Mathf.Lerp(1.0f, 2.1f, (float)random.NextDouble());
                float fromRail = front ? Mathf.Lerp(1.0f, 1.75f, (float)random.NextDouble()) : Mathf.Lerp(0.8f, 2.9f, (float)random.NextDouble());
                Alliance side = i % 2 == 0 ? Alliance.Blue : Alliance.Red;
                Robot robot = side == Alliance.Blue ? blue : red;
                robot.Teleport(InHangar(side, fromWall, fromRail), Quaternion.Euler(0f, 360f * (float)random.NextDouble(), 0f));
                robot.Command = new RobotCommand { climb = command };
                float time = 0f;
                while (!robot.Climber.OffFloor && time < 6f)
                {
                    yield return new WaitForFixedUpdate();
                    time += Time.fixedDeltaTime;
                }
                Assert.That(robot.Climber.OffFloor, $"try {i} from {fromWall:0.00}, {fromRail:0.00} got stuck at {field.HangarFor(side).Measure(robot.Body.position)} yaw {robot.Body.rotation.eulerAngles.y:0}");
                slowest = Mathf.Max(slowest, time);
                total += time;
            }
            Debug.Log($"RESULT lining up for {command}: average {total / tries:0.0} s, slowest {slowest:0.0} s, {tries} of {tries} worked");
        }

        [UnityTest]
        public IEnumerator TwoRobotsClimbSideBySideAndAThirdFindsRoom()
        {
            ClearCargo();
            Robot second = AddRobot(Alliance.Blue, InHangar(Alliance.Blue, 1.6f, 2.0f), Vector3.right);
            Robot third = AddRobot(Alliance.Blue, new Vector3(-3.5f, 0f, 0f), Vector3.left);
            blue.Teleport(InHangar(Alliance.Blue, 1.6f, 0.9f), Facing(Vector3.right));
            field.Match.SkipTo(30f);
            blue.Command = second.Command = Up;
            yield return Seconds(16f);
            Assert.That(blue.Climber.Rung, Is.EqualTo(Rung.Traversal));
            Assert.That(second.Climber.Rung, Is.EqualTo(Rung.Traversal));

            third.Teleport(InHangar(Alliance.Blue, 2.9f, 1.4f), Facing(Vector3.left));
            third.Command = Up;
            yield return Seconds(11f);
            Assert.That(third.Climber.Rung, Is.EqualTo(Rung.Mid), "high is blocked by the robot on traversal");
            Assert.That(third.Climber.CanClimb(ClimbCommand.Up), Is.False);
            Assert.That(field.Match.HangPoints(Alliance.Blue), Is.EqualTo(36));
        }

        [UnityTest]
        public IEnumerator SlowPartnerBlocksItsLane()
        {
            ClearCargo();
            Robot second = AddRobot(Alliance.Blue, new Vector3(-3.5f, 0f, 0f), Vector3.left);
            field.Match.SkipTo(30f);
            blue.Teleport(InHangar(Alliance.Blue, 2.2f, 0.85f), Facing(Vector3.right));
            blue.Command = Up;
            yield return Seconds(2f);
            blue.Command = default; // stops at mid
            second.Teleport(InHangar(Alliance.Blue, 2.2f, 1.95f), Facing(Vector3.right));
            second.Command = Up;
            yield return Seconds(4f);
            Assert.That(second.Climber.Lane, Is.Not.EqualTo(blue.Climber.Lane));
            Assert.That(field.HangarFor(Alliance.Blue).IsFree(blue.Climber.Lane, Rung.Mid, second), Is.False);
            Assert.That(field.HangarFor(Alliance.Blue).IsFree(blue.Climber.Lane, Rung.High, second), Is.False);
            Assert.That(field.HangarFor(Alliance.Blue).IsFree(blue.Climber.Lane, Rung.Low, second), Is.True);
        }
    }
}
