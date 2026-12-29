using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FrcRl.Tests
{
    public class MatchTests : FieldTest
    {
        [UnityTest]
        public IEnumerator ClockRunsThroughEndgameToTheBuzzer()
        {
            int finished = 0;
            field.Match.Finished += () => finished++;
            field.ResetField();
            Assert.That(field.Match.TimeLeft, Is.EqualTo(135f));
            yield return Seconds(104f);
            Assert.That(field.Match.IsEndgame, Is.False);
            yield return Seconds(1.5f);
            Assert.That(field.Match.IsEndgame, Is.True);
            yield return Seconds(29f);
            Assert.That(field.Match.RobotsEnabled, Is.True);
            yield return Seconds(1f);
            Assert.That(field.Match.Phase, Is.EqualTo(MatchPhase.Settling));
            yield return Seconds(3.5f);
            Assert.That(field.Match.Phase, Is.EqualTo(MatchPhase.Finished));
            Assert.That(finished, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator RobotsStopAtTheBuzzerButCargoInTheAirStillScores()
        {
            ClearCargo();
            Vector3 away = FieldSpec.Direction(180f);
            blue.Teleport(away * 4f, Facing(-away));
            Cargo ball = field.Cargo.First(c => c.Alliance == Alliance.Blue);
            blue.Load(ball);
            field.Match.SkipTo(0.3f);
            blue.Command = new RobotCommand { shooter = ShooterAction.ShootUpper };
            yield return Seconds(0.4f);
            Assert.That(ball.State, Is.EqualTo(CargoState.Free), "should be in the air at the buzzer");
            blue.Command = Go(4f, 0f);
            Vector3 at = blue.Body.position;
            yield return Seconds(2f);
            Assert.That(Vector3.Distance(blue.Body.position, at), Is.LessThan(0.02f), "robots are disabled");
            Assert.That(field.Match.CargoPoints(Alliance.Blue), Is.EqualTo(2));

            yield return Seconds(2f);
            field.Cargo.Last().Release(new Vector3(0.1f, 3.3f, 0f), Vector3.zero);
            yield return Seconds(1f);
            Assert.That(field.Match.CargoPoints(Alliance.Red), Is.Zero, "too late to count");
        }

        [UnityTest]
        public IEnumerator TheLeaderboardCountsWhatEachRobotDid()
        {
            ClearCargo();
            Robot partner = AddRobot(Alliance.Blue, new Vector3(-7f, 0f, -2f), Vector3.right), rival = AddRobot(Alliance.Red, new Vector3(5f, 0f, 3f), Vector3.left);
            red.Teleport(new Vector3(7f, 0f, 2f), Facing(Vector3.left));
            Vector3 away = FieldSpec.Direction(180f);
            foreach (var (shooter, side, action) in new[] { (blue, Alliance.Blue, ShooterAction.ShootUpper), (partner, Alliance.Blue, ShooterAction.ShootLower), (blue, Alliance.Red, ShooterAction.ShootUpper) })
            {
                Vector3 home = shooter.Body.position;
                Cargo ball = field.Cargo.First(c => c.Alliance == side && c.State == CargoState.InHub);
                shooter.Teleport(away * 2f, Facing(-away));
                shooter.Load(ball);
                shooter.Command = new RobotCommand { shooter = action };
                yield return Seconds(0.1f);
                shooter.Command = default;
                yield return Seconds(2f);
                Assert.That(ball.State, Is.EqualTo(CargoState.InHub), "every one of these shots should go in");
                shooter.Teleport(home + Vector3.left * 0.01f, Facing(Vector3.right));
            }
            Assert.That((field.Match.CargoPoints(Alliance.Blue), field.Match.CargoPoints(Alliance.Red)), Is.EqualTo((3, 2)));
            Assert.That((blue.CargoPoints, partner.CargoPoints, red.CargoPoints), Is.EqualTo((2, 1, 0)), "scoring for the opponents earns nothing");

            // A foul on a robot in its hangar gives that robot a hang, and shows next to whoever did it.
            field.Match.SkipTo(20f);
            rival.Teleport(InHangar(Alliance.Red, 1.7f, 1.4f), Facing(Vector3.left));
            partner.Teleport(InHangar(Alliance.Red, 1.7f, 2.45f), Facing(Vector3.left));
            partner.Command = Go(0f, field.HangarFor(Alliance.Red).Point(0f, 0f).z > field.HangarFor(Alliance.Red).Point(0f, 1f).z ? 1.5f : -1.5f);
            yield return Seconds(1f);
            partner.Command = default;
            Assert.That(partner.FoulsGiven, Is.EqualTo(15));

            var lines = Leaderboard.Of(field);
            Assert.That(lines.Select(l => l.robot), Is.EqualTo(new[] { rival, blue, partner, red }));
            Assert.That(lines.Select(l => l.place), Is.EqualTo(new[] { 1, 2, 3, 4 }));
            Assert.That(lines.Select(l => l.Total), Is.EqualTo(new[] { 15, 2, 1, 0 }), "fouls are shown but not subtracted");
            Assert.That(lines.Select(l => l.fouls), Is.EqualTo(new[] { 0, 0, 15, 0 }));
            red.CargoPoints = 1;
            Assert.That(Leaderboard.Of(field).Select(l => l.place), Is.EqualTo(new[] { 1, 2, 3, 3 }), "the same score is the same place");
            field.ResetField();
            Assert.That(field.Robots.Sum(r => r.CargoPoints + r.FoulsGiven), Is.Zero);
        }

        [UnityTest]
        public IEnumerator HubReturnsCargoThroughEveryExit([Values(Goal.Upper, Goal.Lower)] Goal goal)
        {
            ClearCargo();
            blue.Teleport(new Vector3(-7f, 0f, 0f), Quaternion.identity);
            red.Teleport(new Vector3(7f, 0f, 0f), Quaternion.identity);
            var waits = new List<float>();
            var exits = new HashSet<int>();
            Cargo ball = field.Cargo[0];
            Vector3 above = goal == Goal.Upper ? new Vector3(0.1f, 2.9f, 0f) : FieldSpec.Direction(159f) * 0.5f + Vector3.up * 1.35f;
            for (int i = 0; i < 30; i++)
            {
                ball.Release(above, Vector3.zero);
                float waited = 0f;
                yield return Seconds(0.6f);
                Assert.That(ball.State, Is.EqualTo(CargoState.InHub));
                while (ball.State == CargoState.InHub && waited < 12f)
                {
                    yield return new WaitForFixedUpdate();
                    waited += Time.fixedDeltaTime;
                }
                waits.Add(waited);
                yield return Seconds(1.5f);
                Vector3 p = field.Hub.transform.InverseTransformPoint(ball.Body.position);
                Assert.That(new Vector2(p.x, p.z).magnitude, Is.GreaterThan(1.4f), "should have left the hub");
                exits.Add((p.x > 0f ? 1 : 0) + (p.z > 0f ? 2 : 0));
            }
            Debug.Log($"RESULT {goal} hub returns cargo after {waits.Average():0.0} s on average ({waits.Min():0.0}-{waits.Max():0.0}), exits used {exits.Count}");
            Assert.That(waits.Average(), Is.EqualTo(goal == Goal.Upper ? 6.7f : 4.7f).Within(0.6f));
            Assert.That(exits, Has.Count.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator BlockedExitsSendCargoElsewhere()
        {
            ClearCargo();
            red.Teleport(new Vector3(7f, 0f, 0f), Quaternion.identity);
            Vector3 blockedExit = field.Hub.transform.rotation * Quaternion.Euler(0f, 45f, 0f) * Vector3.forward;
            blue.Teleport(blockedExit * 1.95f, Facing(blockedExit));
            for (int i = 0; i < 8; i++) field.Hub.Take(field.Cargo[i], Goal.Lower, field);
            yield return Seconds(9f);
            Assert.That(field.Hub.Count, Is.Zero, "every ball should find a clear exit");
            Assert.That(blue.Body.position.magnitude, Is.EqualTo(1.95f).Within(0.1f), "the robot should not be shoved");
        }
    }
}
