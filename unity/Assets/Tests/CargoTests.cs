using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FrcRl.Tests
{
    public class CargoTests : FieldTest
    {
        [UnityTest]
        public IEnumerator BounceMatchesTheManualDropTest()
        {
            // The manual gives 0.64-0.76 m from a 0.914 m drop. Single bounces vary with where the floor
            // falls between physics steps, so average drops from slightly different heights.
            ClearCargo();
            Cargo ball = field.Cargo[0];
            const int drops = 16;
            float total = 0f, low = 9f, high = 0f;
            for (int i = 0; i < drops; i++)
            {
                float height = 0.88f + 0.07f * i / drops, rebound = 0f;
                bool bounced = false;
                ball.Release(new Vector3(-4.5f, height + FieldSpec.CargoRadius, 0f), Vector3.zero);
                yield return Seconds(1.1f, () =>
                {
                    if (ball.Body.linearVelocity.y > 0.5f) bounced = true;
                    if (bounced) rebound = Mathf.Max(rebound, ball.Body.position.y - FieldSpec.CargoRadius);
                });
                float scaled = rebound / height * 0.914f;
                total += scaled;
                low = Mathf.Min(low, scaled);
                high = Mathf.Max(high, scaled);
            }
            Debug.Log($"RESULT bounce: average {total / drops:0.000} m from 0.914 m, range {low:0.000}-{high:0.000}");
            Assert.That(total / drops, Is.InRange(0.64f, 0.76f));
            Assert.That(low, Is.GreaterThan(0.58f));
            Assert.That(high, Is.LessThan(0.82f));
        }

        [UnityTest]
        public IEnumerator BouncesDieOut([Values(0.3f, 1.5f, 3.2f)] float height)
        {
            ClearCargo();
            Cargo ball = field.Cargo[0];
            ball.Release(new Vector3(-4.5f, height + FieldSpec.CargoRadius, 0f), new Vector3(0.6f, 0f, 0.2f));
            float time = 0f, lastBounce = 0f, peak = 0f, lastPeak = height;
            int bounces = 0;
            bool rising = false, grew = false;
            string peaks = "";
            yield return Seconds(12f, () =>
            {
                time += Time.fixedDeltaTime;
                float h = ball.Body.position.y - FieldSpec.CargoRadius, v = ball.Body.linearVelocity.y;
                if (Mathf.Abs(v) > 0.05f) lastBounce = time;
                if (v > 0.05f && !rising) { rising = true; bounces++; peak = 0f; }
                if (rising) peak = Mathf.Max(peak, h);
                if (v < -0.05f && rising)
                {
                    rising = false;
                    peaks += $" {peak:0.000}";
                    if (peak > lastPeak + 0.002f) grew = true;
                    lastPeak = peak;
                }
            });
            Debug.Log($"RESULT dropped from {height} m: {bounces} bounces, still after {lastBounce:0.0} s, peaks{(peaks.Length > 160 ? peaks.Substring(0, 160) : peaks)}");
            Assert.That(lastBounce, Is.LessThan(10f), "should be still by now");
            Assert.That(grew, Is.False, "no bounce should be higher than the one before");
        }

        [UnityTest]
        public IEnumerator StartsWithElevenOfEachColorAtRest()
        {
            var before = field.Cargo.Select(c => c.Body.position).ToArray();
            yield return Seconds(3f);
            Assert.That(field.Cargo.Count(c => c.Alliance == Alliance.Blue), Is.EqualTo(11));
            Assert.That(field.Cargo.Count(c => c.Alliance == Alliance.Red), Is.EqualTo(11));
            for (int i = 0; i < before.Length; i++)
                Assert.That(Vector3.Distance(before[i], field.Cargo[i].Body.position), Is.LessThan(0.05f), field.Cargo[i].name);
        }

        [UnityTest]
        public IEnumerator PicksUpTwoAndLeavesTheThird()
        {
            ClearCargo();
            Cargo first = field.Cargo.First(c => c.Alliance == Alliance.Blue), second = field.Cargo.First(c => c.Alliance == Alliance.Red);
            Cargo third = field.Cargo.Last();
            float x = -6.5f;
            foreach (Cargo c in new[] { first, second, third }) c.Release(new Vector3(x += 0.9f, FieldSpec.CargoRadius, 0f), Vector3.zero);
            blue.Teleport(new Vector3(-6.6f, 0f, 0f), Facing(Vector3.right));

            RobotCommand forward = Go(1.5f, 0f);
            blue.Command = forward;
            yield return Seconds(0.4f);
            Assert.That(blue.Held, Is.Empty, "picked up with the intake off");

            blue.Teleport(new Vector3(-6.6f, 0f, 0f), Facing(Vector3.right));
            first.Release(new Vector3(-5.6f, FieldSpec.CargoRadius, 0f), Vector3.zero);
            forward.intake = true;
            blue.Command = forward;
            yield return Seconds(2f);
            Assert.That(blue.Held, Is.EqualTo(new[] { first, second }));
            Assert.That(third.State, Is.EqualTo(CargoState.Free));

            third.HoldInHub(field.Hub.transform.position); // the robot cannot eject while a ball blocks the way
            blue.Command = new RobotCommand { shooter = ShooterAction.Eject };
            yield return Steps(3);
            Assert.That(blue.Held, Is.EqualTo(new[] { second }), "eject releases the first ball");
            Assert.That(first.State, Is.EqualTo(CargoState.Free));
        }

        [UnityTest]
        public IEnumerator GoalsScoreForTheBallsColor()
        {
            ClearCargo();
            Cargo redBall = field.Cargo.First(c => c.Alliance == Alliance.Red), blueBall = field.Cargo.First(c => c.Alliance == Alliance.Blue);
            redBall.Release(new Vector3(0.1f, 3.3f, 0f), Vector3.zero);
            blueBall.Release(FieldSpec.Direction(159f) * 0.5f + Vector3.up * 1.35f, Vector3.zero);
            yield return Seconds(1.5f);
            Assert.That(field.Match.CargoPoints(Alliance.Red), Is.EqualTo(2), "upper goal");
            Assert.That(field.Match.CargoPoints(Alliance.Blue), Is.EqualTo(1), "lower goal");
            Assert.That(redBall.State, Is.EqualTo(CargoState.InHub));

            // A near miss outside the upper rim must not count as an upper goal.
            field.ResetField();
            ClearCargo();
            redBall.Release(FieldSpec.Direction(180f) * 0.85f + Vector3.up * 3.3f, Vector3.zero);
            yield return Seconds(1f);
            Assert.That(field.Match.CargoPoints(Alliance.Red), Is.Not.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator ResetPutsEverythingBack()
        {
            var cargoAt = field.Cargo.Select(c => c.Body.position).ToArray();
            Vector3 blueAt = blue.Body.position;
            blue.Load(field.Cargo[0]);
            field.Cargo[12].Release(new Vector3(0f, 3.3f, 0f), Vector3.zero);
            blue.Command = Go(-3f, 0f);
            yield return Seconds(1.5f);
            Assert.That(field.Match.CargoPoints(Alliance.Blue) + field.Match.CargoPoints(Alliance.Red), Is.EqualTo(2));

            field.ResetField();
            yield return Seconds(0.5f);
            Assert.That(field.Match.CargoPoints(Alliance.Blue) + field.Match.CargoPoints(Alliance.Red), Is.Zero);
            Assert.That(blue.Held, Is.Empty);
            Assert.That(Vector3.Distance(blue.Body.position, blueAt), Is.LessThan(0.01f));
            for (int i = 0; i < cargoAt.Length; i++)
            {
                Assert.That(field.Cargo[i].State, Is.EqualTo(CargoState.Free));
                Assert.That(Vector3.Distance(field.Cargo[i].Body.position, cargoAt[i]), Is.LessThan(0.03f), field.Cargo[i].name);
            }
        }
    }
}
