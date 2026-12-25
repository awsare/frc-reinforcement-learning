using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.MLAgents.Actuators;
using UnityEngine;
using UnityEngine.TestTools;

namespace FrcRl.Tests
{
    /// <summary>What a policy sees and what its choices do.</summary>
    public class ViewTests : FieldTest
    {
        protected override bool KeepScripts => true;

        [SetUp]
        public void StopScripts()
        {
            foreach (Robot r in field.Robots) r.Driver.enabled = false;
        }

        static float[] Self(Robot r)
        {
            var into = new float[RobotView.SelfSize];
            RobotView.Self(r, into);
            return into;
        }

        static float[] Other(Robot r, Robot o)
        {
            var into = new float[RobotView.OtherSize];
            RobotView.Other(r, o, into);
            return into;
        }

        static float[] Ball(Robot r, Cargo c)
        {
            var into = new float[RobotView.CargoSize];
            RobotView.Ball(r, c, into);
            return into;
        }

        static void Same(float[] a, float[] b, string what)
        {
            for (int i = 0; i < a.Length; i++) Assert.That(a[i], Is.EqualTo(b[i]).Within(0.002f), $"{what}, value {i}");
        }

        [UnityTest]
        public IEnumerator PartnersShareOutLooseCargo()
        {
            Robot[] blues = field.Robots.Where(r => r.Alliance == Alliance.Blue).ToArray();
            Cargo[] ours = field.Cargo.Where(c => c.Alliance == Alliance.Blue).ToArray();
            Cargo theirs = field.Cargo.First(c => c.Alliance == Alliance.Red);
            foreach (Robot r in field.Robots) r.ResetRobot();
            foreach (Cargo c in field.Cargo) c.HoldInHub(Vector3.zero);
            CargoClaims claims = field.ClaimsFor(Alliance.Blue);
            void Put(Robot r, float x, float z) => r.Teleport(new Vector3(x, 0f, z), Quaternion.identity);
            void Drop(Cargo c, float x, float z) => c.Release(new Vector3(x, FieldSpec.CargoRadius, z), Vector3.zero);

            // Two robots with room for two each, and a full one right beside the balls.
            Put(blues[0], -6f, -3f);
            Put(blues[1], -6f, 2f);
            Put(blues[2], -4f, 0.8f);
            blues[2].Load(ours[9]);
            blues[2].Load(ours[10]);
            Drop(ours[0], -5f, -3f);
            Drop(ours[1], -5f, -2f);
            Drop(ours[2], -5f, 0f);
            Drop(theirs, -5f, 2f);
            yield return new WaitForFixedUpdate();
            Assert.That(new[] { claims.Owner(ours[0]), claims.Owner(ours[1]) }, Is.All.EqualTo(blues[0]), "the nearest two");
            Assert.That(claims.Owner(ours[2]), Is.EqualTo(blues[1]), "the other robot gets what is left, the full one nothing");
            Assert.That(claims.Owner(theirs), Is.Null, "opponents' cargo is not shared out");

            // A little closer is not enough to take over a claim, much closer is.
            Put(blues[0], -6f, -8f);
            Put(blues[1], -5f, 1.6f);
            Drop(ours[0], -7f, 3.4f);
            Drop(ours[1], -7f, 3.2f);
            yield return new WaitForFixedUpdate();
            Robot[] kept = { claims.Owner(ours[0]), claims.Owner(ours[1]), claims.Owner(ours[2]) };
            Assert.That(kept.Count(r => r == blues[1]), Is.EqualTo(2), "no more than it has room for");

            foreach (Cargo c in ours.Take(2)) c.HoldInHub(Vector3.zero);
            Put(blues[0], -5f, -1.9f);
            Put(blues[1], -5f, 2f);
            field.ClaimsFor(Alliance.Blue).Clear();
            yield return new WaitForFixedUpdate();
            Assert.That(claims.Owner(ours[2]), Is.EqualTo(blues[0]), "closer");
            Put(blues[1], -5f, 1.7f);
            yield return new WaitForFixedUpdate();
            Assert.That(claims.Owner(ours[2]), Is.EqualTo(blues[0]), "keeps its claim");
            Put(blues[1], -5f, 1.2f);
            yield return new WaitForFixedUpdate();
            Assert.That(claims.Owner(ours[2]), Is.EqualTo(blues[1]), "clearly closer now");
            Assert.That(field.GetComponentsInChildren<RobotAgent>(true).Any(a => a.ShareCargo), Is.False, "off unless asked for");
        }

        [Test]
        public void BothAlliancesSeeTheSameThingInMirroredPositions([Values(1, 2, 3)] int seed)
        {
            field.Seed(seed);
            field.ResetField();
            Robot[] blues = field.Robots.Where(r => r.Alliance == Alliance.Blue).ToArray(), reds = field.Robots.Where(r => r.Alliance == Alliance.Red).ToArray();
            foreach (Robot r in field.Robots) while (r.Held.Count > 0) { r.ResetRobot(); }
            var random = new System.Random(seed);
            Vector3 Somewhere(float height) => new Vector3((float)random.NextDouble() * 12f - 6f, height, (float)random.NextDouble() * 6f - 3f);
            Vector3 Turned(Vector3 v) => new Vector3(-v.x, v.y, -v.z);

            for (int i = 0; i < 3; i++)
            {
                Vector3 at = Somewhere(0f), moving = Somewhere(0f) * 0.3f;
                Quaternion facing = Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f);
                blues[i].Teleport(at, facing);
                reds[i].Teleport(Turned(at), Quaternion.Euler(0f, 180f, 0f) * facing);
                blues[i].Body.linearVelocity = moving;
                reds[i].Body.linearVelocity = Turned(moving);
            }
            Cargo[] blueCargo = field.Cargo.Where(c => c.Alliance == Alliance.Blue).ToArray(), redCargo = field.Cargo.Where(c => c.Alliance == Alliance.Red).ToArray();
            for (int i = 0; i < blueCargo.Length; i++)
            {
                Vector3 at = Somewhere(0.5f), moving = Somewhere(1f);
                blueCargo[i].Release(at, moving);
                redCargo[i].Release(Turned(at), Turned(moving));
            }
            blues[0].Load(blueCargo[0]);
            blues[0].Load(redCargo[1]);
            reds[0].Load(redCargo[0]);
            reds[0].Load(blueCargo[1]);
            blueCargo[2].HoldInHub(Vector3.zero);
            redCargo[2].HoldInHub(Vector3.zero);

            for (int i = 0; i < 3; i++)
            {
                Same(Self(blues[i]), Self(reds[i]), $"robot {i} itself");
                for (int j = 0; j < 3; j++)
                {
                    if (i != j) Same(Other(blues[i], blues[j]), Other(reds[i], reds[j]), $"robot {i} seeing partner {j}");
                    Same(Other(blues[i], reds[j]), Other(reds[i], blues[j]), $"robot {i} seeing opponent {j}");
                }
                for (int j = 3; j < 11; j++)
                {
                    Same(Ball(blues[i], blueCargo[j]), Ball(reds[i], redCargo[j]), $"robot {i} seeing its own cargo {j}");
                    Same(Ball(blues[i], redCargo[j]), Ball(reds[i], blueCargo[j]), $"robot {i} seeing opposing cargo {j}");
                }
            }
        }

        class Mask : IDiscreteActionMask
        {
            public readonly Dictionary<(int, int), bool> allowed = new Dictionary<(int, int), bool>();
            public void SetActionEnabled(int branch, int action, bool isEnabled) => allowed[(branch, action)] = isEnabled;
        }

        static Mask MaskFor(Robot r)
        {
            var mask = new Mask();
            r.GetComponent<RobotAgent>().WriteDiscreteActionMask(mask);
            return mask;
        }

        [Test]
        public void ChoicesThatWouldDoNothingAreRuledOut()
        {
            Robot robot = field.Robots[0];
            robot.ResetRobot();
            robot.Teleport(InHangar(Alliance.Blue, 1.7f, 1.4f), Facing(Vector3.right));
            Mask empty = MaskFor(robot);
            Assert.That(empty.allowed[(0, 1)], Is.True, "an empty robot can intake");
            Assert.That(empty.allowed[(1, 1)], Is.False, "but has nothing to shoot");
            Assert.That(empty.allowed[(2, 2)], Is.False, "and cannot hang before the endgame");

            foreach (Cargo c in field.Cargo.Where(c => c.State == CargoState.Free).Take(2)) robot.Load(c);
            field.Match.SkipTo(20f);
            Mask full = MaskFor(robot);
            Assert.That(full.allowed[(0, 1)], Is.False, "a full robot cannot intake");
            Assert.That(full.allowed[(1, 1)] && full.allowed[(1, 2)] && full.allowed[(1, 3)], Is.True);
            Assert.That(full.allowed[(2, 1)] && full.allowed[(2, 2)], Is.True, "in its hangar in the endgame it can hang");

            var agent = robot.GetComponent<RobotAgent>();
            agent.AimLimit = 15f;
            Vector3 here = robot.Body.position;
            foreach (float off in new[] { 10f, 20f, 180f })
            {
                robot.Teleport(new Vector3(here.x, 0f, here.z), Quaternion.LookRotation(new Vector3(-here.x, 0f, -here.z)) * Quaternion.Euler(0f, off, 0f));
                Assert.That(MaskFor(robot).allowed[(1, 1)], Is.EqualTo(off < 15f), $"{off} degrees off, with a 15 degree limit");
                Assert.That(MaskFor(robot).allowed[(1, 3)], Is.True, "it can always eject");
            }
            agent.AimLimit = 180f;
            Assert.That(MaskFor(robot).allowed[(1, 1)], Is.True, "no limit once training is under way");
        }

        [Test]
        public void AShotCheckHoldsShotsThatWouldMiss()
        {
            Robot robot = field.Robots[0];
            var agent = robot.GetComponent<RobotAgent>();
            foreach (Robot r in field.Robots.ToArray()) if (r != robot) field.RemoveRobot(r);
            ClearCargo();
            robot.ResetRobot();
            robot.Load(field.Cargo.First(c => c.Alliance == robot.Alliance));
            bool CanShoot() => MaskFor(robot).allowed[(1, 1)];
            void Aim(float off) => robot.Teleport(new Vector3(-3f, 0f, 0f), Quaternion.Euler(0f, 90f + off, 0f));

            Aim(20f);
            Assert.That(agent.ShotCheck, Is.EqualTo(0f), "off unless asked for");
            Assert.That(CanShoot(), Is.True, "no check");
            Assert.That(robot.ExpectedMiss(Goal.Upper), Is.EqualTo(2f * 3f * Mathf.Sin(10f * Mathf.Deg2Rad)).Within(0.02f));
            agent.ShotCheck = 0.4f;
            Assert.That(CanShoot(), Is.False, "would come down a metre off");
            Aim(5f);
            Assert.That(CanShoot(), Is.True, "close enough");
            robot.Body.linearVelocity = new Vector3(0f, 0f, 2f);
            Assert.That(CanShoot(), Is.False, "driving sideways carries the ball past the hub");

            robot.ResetRobot();
            robot.Load(field.Cargo.First(c => c.Alliance != robot.Alliance));
            Aim(180f);
            Assert.That(CanShoot(), Is.True, "opponents' cargo may go anywhere");
        }

        [UnityTest]
        public IEnumerator EarlyInTrainingAStartedClimbCannotBeCalledOff([Values(ClimbCommand.Low, ClimbCommand.Up)] ClimbCommand climb)
        {
            Robot robot = field.Robots[0];
            var agent = robot.GetComponent<RobotAgent>();
            foreach (Robot r in field.Robots.ToArray()) if (r != robot) field.RemoveRobot(r);
            ClearCargo();
            field.Match.SkipTo(20f);
            robot.Teleport(InHangar(Alliance.Blue, 1.7f, 1.4f), Facing(Vector3.right));
            agent.FinishClimbs = true;
            Assert.That(MaskFor(robot).allowed[(2, 0)], Is.True, "nobody has to start climbing");

            robot.Command = new RobotCommand { climb = climb };
            yield return Steps(2);
            Mask lining = MaskFor(robot);
            Assert.That(robot.Climber.State, Is.EqualTo(ClimbState.Aligning));
            Assert.That(lining.allowed[(2, 0)], Is.False, "once lining up it has to go on");
            Assert.That(lining.allowed[(2, (int)climb)], Is.True);
            Assert.That(lining.allowed[(2, 3 - (int)climb)], Is.False, "to the rung it chose");

            agent.FinishClimbs = false;
            Mask later = MaskFor(robot);
            Assert.That(later.allowed[(2, 0)] && later.allowed[(2, 1)] && later.allowed[(2, 2)], Is.True, "a trained robot is free to choose");

            agent.FinishClimbs = true;
            yield return Seconds(5f, () => { if (robot.Climber.OffFloor) Assert.That(MaskFor(robot).allowed[(2, 0)], Is.True, "off the floor it can stop"); });
            Assert.That(robot.Climber.OffFloor, Is.True);
        }

        /// <summary>
        /// A few lines standing in for a policy, given only what a policy gets. If this can play, the view
        /// and the choices carry enough to learn from.
        /// </summary>
        static void PlayFromView(Robot robot, Field field)
        {
            float[] self = Self(robot), best = null;
            foreach (Cargo c in field.Cargo)
            {
                if (c.State != CargoState.Free) continue;
                float[] ball = Ball(robot, c);
                if (ball[8] > 0.5f && ball[4] < 0.1f && (best == null || ball[2] < best[2])) best = ball;
            }
            bool loaded = self[11] > 0.5f, wrong = self[12] > 0.5f, inRange = self[9] < 3.2f / 8f;
            float aimX = self[7], aimZ = self[8];
            var move = new float[3];
            var choice = new int[3];
            if (wrong) // spit it out, backing off in case there is no room in front
            {
                choice[1] = 3;
                move[1] = -0.3f;
                move[2] = 0.2f;
            }
            else if (loaded)
            {
                if (!inRange) { move[0] = aimX; move[1] = aimZ; }
                else if (self[9] < 2f / 8f) { move[0] = -aimX; move[1] = -aimZ; }
                move[2] = Mathf.Clamp(Mathf.Atan2(aimX, aimZ) * 1.2f, -1f, 1f);
                if (inRange && aimZ > 0.995f && Mathf.Abs(self[4]) + Mathf.Abs(self[5]) < 0.1f) choice[1] = 1;
            }
            else if (best != null)
            {
                float angle = Mathf.Atan2(best[0], best[1]);
                float speed = Mathf.Abs(angle) < 0.4f ? 0.7f : 0f;
                Vector2 way = new Vector2(best[0], best[1]), hub = new Vector2(aimX, aimZ), past = new Vector2(-aimZ, aimX);
                if (self[9] < 2.4f / 8f && best[2] > self[9] && Vector2.Dot(way, hub) > 0.4f) // go around the hub
                {
                    way = past * (Vector2.Dot(way, past) < 0f ? -1f : 1f) - hub * 0.2f;
                    speed = 0.7f;
                }
                move[0] = way.x * speed;
                move[1] = way.y * speed;
                move[2] = Mathf.Clamp(angle * 1.2f, -1f, 1f);
                choice[0] = 1;
            }
            robot.GetComponent<RobotAgent>().OnActionReceived(new ActionBuffers(move, choice));
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator WhatItSeesAndCanDoIsEnoughToScore([Values(Alliance.Blue, Alliance.Red)] Alliance side)
        {
            Robot robot = field.Robots.First(r => r.Alliance == side);
            foreach (Robot r in field.Robots.ToArray()) if (r != robot) field.RemoveRobot(r);
            field.Seed(4);
            field.ResetField();
            string trace = "";
            for (int i = 0; i < 1000; i++)
            {
                PlayFromView(robot, field);
                if (i % 50 == 0) trace += $"{i / 10}s {robot.Body.position.x:0.0},{robot.Body.position.z:0.0} held {robot.Held.Count} pts {field.Match.CargoPoints(side)}; ";
                yield return Steps(5);
            }
            Debug.Log($"RESULT tiny policy: {side} scored {field.Match.CargoPoints(side)} in 100 s. {trace}");
            Assert.That(field.Match.CargoPoints(side), Is.GreaterThan(20));
            Assert.That(field.Match.CargoPoints(side == Alliance.Blue ? Alliance.Red : Alliance.Blue), Is.Zero);
        }

        [Test]
        public void GuidanceRewardsProgressAndTakesItBack()
        {
            Robot robot = field.Robots[0];
            foreach (Robot r in field.Robots.ToArray()) if (r != robot) field.RemoveRobot(r);
            robot.ResetRobot();
            ClearCargo();
            Cargo ball = field.Cargo.First(c => c.Alliance == Alliance.Blue);
            field.Cargo.First(c => c.Alliance == Alliance.Red).Release(new Vector3(-5f, 0.12f, 0f), Vector3.zero);
            ball.Release(new Vector3(-7f, 0.12f, 0f), Vector3.zero);
            var guidance = new Guidance(robot);
            float At(float x, float yaw)
            {
                robot.Teleport(new Vector3(x, 0f, 0f), Quaternion.Euler(0f, yaw, 0f));
                return guidance.Step();
            }

            Assert.That(At(-3f, 90f), Is.Zero, "nothing to compare with yet");
            Assert.That(At(-4f, 90f), Is.EqualTo(0.02f).Within(0.001f), "a metre closer to its own ball, ignoring the red one");
            Assert.That(At(-4f, 270f), Is.Zero.Within(0.0001f), "nothing for turning toward cargo");
            Assert.That(At(-3f, 90f), Is.EqualTo(-0.02f).Within(0.001f), "moving away gives it back");

            robot.Load(ball);
            Assert.That(At(-7f, 270f), Is.Zero, "a new goal starts fresh");
            Assert.That(At(-5f, 90f), Is.EqualTo(0.14f).Within(0.001f), "closer to the hub and facing it");
            Assert.That(At(-4f, 90f), Is.EqualTo(0.02f).Within(0.001f));
            Assert.That(At(-2f, 90f), Is.Zero.Within(0.0001f), "no pull inside four metres");

            float ShotHeading(float yaw, float wildCost = 0f)
            {
                ball.Release(new Vector3(-3f, 1f, 0f), Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, 5f, 3f));
                return guidance.Shot(ball, wildCost);
            }
            Assert.That(ShotHeading(90f), Is.EqualTo(0.15f).Within(0.001f), "straight at the hub");
            Assert.That(ShotHeading(105f), Is.InRange(0.05f, 0.1f), "a near miss still earns something");
            Assert.That(ShotHeading(270f), Is.Zero, "straight away from it");
            Assert.That(ShotHeading(270f, 0.2f), Is.EqualTo(-0.03f).Within(0.001f), "unless wild shots cost something");
        }
    }
}
