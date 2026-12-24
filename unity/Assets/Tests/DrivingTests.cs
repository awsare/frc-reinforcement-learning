using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FrcRl.Tests
{
    public class DrivingTests : FieldTest
    {
        [UnityTest]
        public IEnumerator ReachesTopSpeedInAStraightLineThenStops()
        {
            ClearCargo();
            red.Teleport(new Vector3(0f, 0f, 3f), Quaternion.identity);
            blue.Teleport(new Vector3(-5f, 0f, -2.6f), Facing(Vector3.forward));
            blue.Command = Go(4.5f, 0f);
            float time = 0f, timeTo4 = -1f, drift = 0f;
            yield return Seconds(1.8f, () =>
            {
                time += Time.fixedDeltaTime;
                if (timeTo4 < 0f && blue.Body.linearVelocity.x >= 4f) timeTo4 = time;
                drift = Mathf.Max(drift, Mathf.Abs(blue.Body.position.z + 2.6f));
            });
            float top = blue.Body.linearVelocity.x, from = blue.Body.position.x;
            blue.Command = default;
            yield return Seconds(1f);
            float stopping = blue.Body.position.x - from;
            Debug.Log($"RESULT drive: top {top:0.00} m/s, 0-4 m/s in {timeTo4:0.00} s, stops in {stopping:0.00} m, drift {drift:0.000} m");
            Assert.That(top, Is.InRange(4.3f, 4.55f));
            Assert.That(drift, Is.LessThan(0.02f));
            Assert.That(stopping, Is.InRange(0.5f, 1.3f));
            Assert.That(blue.Body.linearVelocity.magnitude, Is.LessThan(0.02f));
        }

        [UnityTest]
        public IEnumerator TurnsWhileDrivingStraight()
        {
            ClearCargo();
            blue.Teleport(new Vector3(-5f, 0f, -2.6f), Quaternion.identity);
            blue.Command = Go(2.5f, 0f, 5f);
            yield return Seconds(1.5f);
            Debug.Log($"RESULT spin: yaw {blue.Body.angularVelocity.y:0.00} rad/s, speed {blue.Body.linearVelocity.x:0.00}, drift {blue.Body.position.z + 2.6f:0.000}");
            Assert.That(blue.Body.angularVelocity.y, Is.EqualTo(5f).Within(0.3f));
            Assert.That(blue.Body.linearVelocity.x, Is.EqualTo(2.5f).Within(0.2f));
            Assert.That(blue.Body.position.z, Is.EqualTo(-2.6f).Within(0.15f));
        }

        [UnityTest]
        public IEnumerator EqualRobotsStallHeadOn()
        {
            ClearCargo();
            blue.Teleport(new Vector3(-5.5f, 0f, 0f), Facing(Vector3.right));
            red.Teleport(new Vector3(-4.5f, 0f, 0f), Facing(Vector3.left));
            blue.Command = Go(4.5f, 0f);
            red.Command = Go(-4.5f, 0f);
            yield return Seconds(3f);
            float middle = (blue.Body.position.x + red.Body.position.x) / 2f;
            Debug.Log($"RESULT head-on: contact point moved {middle + 5f:0.000} m in 3 s");
            Assert.That(middle, Is.EqualTo(-5f).Within(0.1f));
        }

        [UnityTest]
        public IEnumerator ParkedRobotHoldsItsGround()
        {
            ClearCargo();
            blue.Teleport(new Vector3(-5.5f, 0f, 0f), Facing(Vector3.right));
            red.Teleport(new Vector3(-4.55f, 0f, 0f), Facing(Vector3.left));
            blue.Command = Go(4.5f, 0f);
            yield return Seconds(2f);
            Debug.Log($"RESULT parked: pushed {red.Body.position.x + 4.55f:0.000} m in 2 s");
            Assert.That(red.Body.position.x, Is.EqualTo(-4.55f).Within(0.3f));
        }

        [UnityTest]
        public IEnumerator SidePushMovesARobotThatIsDriving()
        {
            ClearCargo();
            blue.Teleport(new Vector3(-5.6f, 0f, -1.2f), Facing(Vector3.right));
            red.Teleport(new Vector3(-4.65f, 0f, -1.2f), Facing(Vector3.forward));
            blue.Command = Go(3.2f, 3.2f);
            red.Command = Go(0f, 4.5f);
            yield return Seconds(0.6f);
            float shoved = red.Body.position.x + 4.65f;
            Debug.Log($"RESULT side push: shoved {shoved:0.000} m sideways in 0.6 s");
            Assert.That(shoved, Is.GreaterThan(0.1f));
        }

        [UnityTest]
        public IEnumerator HeavierRobotWinsAPushingMatch()
        {
            ClearCargo();
            RobotSpec heavy = Object.Instantiate(blue.Spec);
            heavy.mass = 80f;
            blue.Configure(Alliance.Blue, heavy, new Transform[0], null);
            blue.Body.mass = heavy.mass;
            blue.Teleport(new Vector3(-6f, 0f, 0f), Facing(Vector3.right));
            red.Teleport(new Vector3(-5f, 0f, 0f), Facing(Vector3.left));
            blue.Command = Go(4.5f, 0f);
            red.Command = Go(-4.5f, 0f);
            yield return Seconds(1.5f);
            float moved = (blue.Body.position.x + red.Body.position.x) / 2f + 5.5f;
            Debug.Log($"RESULT 80 kg vs 65 kg: contact point moved {moved:0.000} m in 1.5 s");
            Assert.That(moved, Is.GreaterThan(0.3f));
        }
    }
}
