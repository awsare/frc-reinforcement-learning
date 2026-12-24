using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FrcRl.Tests
{
    public class ShootingTests : FieldTest
    {
        const int Shots = 80;
        int made;

        /// <summary>Shoots from a distance (robot centre to hub centre), driving away from the hub at the given speed.</summary>
        IEnumerator Shoot(ShooterAction action, float angle, float distance, float speed)
        {
            made = 0;
            Vector3 outward = FieldSpec.Direction(angle);
            Cargo ball = field.Cargo[0];
            for (int i = 0; i < Shots; i++)
            {
                field.Match.Begin(field); // more shots than fit in one match
                blue.Teleport(outward * distance, Facing(-outward));
                blue.Body.linearVelocity = outward * speed;
                RobotCommand command = Go(outward.x * speed, outward.z * speed);
                command.shooter = action;
                blue.Command = command;
                Assert.That(blue.Load(ball), "robot should have room");
                int before = field.Match.CargoPoints(ball.Alliance);
                for (int s = 0; s < 150; s++)
                {
                    yield return new WaitForFixedUpdate();
                    if (ball.State == CargoState.Free) blue.Command = default;
                    if (ball.State == CargoState.InHub) break;
                    if (ball.State == CargoState.Free && ball.Body.position.y < 0.3f) break;
                }
                if (field.Match.CargoPoints(ball.Alliance) - before == (action == ShooterAction.ShootUpper ? 2 : 1)) made++;
                Assert.That(blue.Held, Is.Empty, "the shot should have left the robot");
            }
            Debug.Log($"RESULT {action} from {distance:0.0} m at {speed:0} m/s: {100f * made / Shots:0}%");
        }

        void Prepare()
        {
            field.Match.Begin(field);
            ClearCargo();
            red.Teleport(new Vector3(6f, 0f, 1f), Quaternion.identity);
        }

        [UnityTest]
        public IEnumerator UpperGoalAccuracyFallsWithDistance()
        {
            Prepare();
            yield return Shoot(ShooterAction.ShootUpper, 159f, 1.35f, 0f);
            Assert.That(made, Is.GreaterThanOrEqualTo(Shots * 0.95f), "against the fender");
            yield return Shoot(ShooterAction.ShootUpper, 180f, 2.5f, 0f);
            Assert.That(made, Is.GreaterThanOrEqualTo(Shots * 0.9f), "2.5 m");
            yield return Shoot(ShooterAction.ShootUpper, 180f, 4f, 0f);
            Assert.That(made, Is.GreaterThanOrEqualTo(Shots * 0.75f), "4 m");
            yield return Shoot(ShooterAction.ShootUpper, 180f, 6f, 0f);
            Assert.That(made, Is.InRange(Shots * 0.4f, Shots * 0.95f), "6 m should be possible but unreliable");
        }

        [UnityTest]
        public IEnumerator LowerGoalWorksUpClose()
        {
            Prepare();
            yield return Shoot(ShooterAction.ShootLower, 159f, 1.35f, 0f);
            Assert.That(made, Is.GreaterThanOrEqualTo(Shots * 0.95f), "against the fender");
            yield return Shoot(ShooterAction.ShootLower, 180f, 2.5f, 0f);
            Assert.That(made, Is.GreaterThanOrEqualTo(Shots * 0.8f), "2.5 m");
        }

        [UnityTest]
        public IEnumerator FastBallsCannotPassThroughTheGoalWall()
        {
            Prepare();
            Cargo ball = field.Cargo[0];
            foreach (float speed in new[] { 8f, 12f })
                for (int i = 0; i < 100; i++)
                {
                    Vector3 outward = FieldSpec.Direction(i * 3.6f);
                    ball.Release(outward * (1.6f + 0.003f * i) + Vector3.up * 2.42f, -outward * speed);
                    yield return Seconds(0.3f, () =>
                    {
                        Vector3 p = ball.Body.position;
                        bool inside = p.y > 2.15f && p.y < 2.6f && new Vector2(p.x, p.z).magnitude < 0.33f;
                        Assert.That(inside || field.Match.CargoPoints(ball.Alliance) > 0, Is.False, $"passed through at {speed} m/s, shot {i}");
                    });
                    if (ball.State == CargoState.InHub) Assert.Fail("scored through the wall");
                }
        }

        [UnityTest]
        public IEnumerator ShotsAllowForDrivingAway()
        {
            Prepare();
            yield return Shoot(ShooterAction.ShootUpper, 180f, 3f, 2f);
            Assert.That(made, Is.GreaterThanOrEqualTo(Shots * 0.7f));
        }
    }
}
