using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FrcRl.Tests
{
    public class CameraTests : FieldTest
    {
        protected override bool KeepKeyboard => true;

        [UnityTest]
        public IEnumerator FollowViewStaysBehindTheRobotFacingTheCenter()
        {
            ClearCargo();
            var view = Object.FindAnyObjectByType<ViewCamera>();
            var lens = view.GetComponent<Camera>();
            var walls = field.GetComponentsInChildren<CutawayWall>();
            Assert.That(walls, Has.Length.EqualTo(4));
            view.Show(ViewMode.Follow);
            foreach (Vector3 spot in new[] { new Vector3(-4f, 0f, 1f), new Vector3(3f, 0f, -3f), new Vector3(-7.7f, 0f, 0f), new Vector3(0f, 0f, 3.6f), new Vector3(1.4f, 0f, 0.3f), new Vector3(7.6f, 0f, -3.5f) })
            {
                blue.Teleport(spot, Quaternion.Euler(0f, 70f, 0f));
                yield return Seconds(1f);
                Vector3 camera = view.transform.position, toCenter = new Vector3(-camera.x, 0f, -camera.z), look = view.transform.forward;
                Assert.That(Vector3.Angle(new Vector3(look.x, 0f, look.z), toCenter), Is.LessThan(1f), $"should face the centre from {spot}");
                Assert.That(new Vector2(camera.x, camera.z).magnitude, Is.GreaterThan(spot.magnitude + 2f), $"should be behind the robot at {spot}");
                Vector3 onScreen = lens.WorldToViewportPoint(spot + Vector3.up * 0.4f);
                Assert.That(onScreen.x, Is.EqualTo(0.5f).Within(0.05f));
                Assert.That(onScreen.y, Is.InRange(0.15f, 0.6f), $"robot should be in view at {spot}");
                foreach (CutawayWall wall in walls)
                {
                    bool behind = wall.name.Contains("alliance wall") && (wall.name.Contains("Blue") ? camera.x < -FieldSpec.HalfLength : camera.x > FieldSpec.HalfLength);
                    if (wall.name.Contains("alliance wall")) Assert.That(wall.Hidden, Is.EqualTo(behind), $"{wall.name} from {spot}");
                    Assert.That(wall.Shown, Is.EqualTo(wall.Hidden ? CutawayWall.Faint : 1f).Within(0.001f), $"{wall.name} should have finished fading");
                    Assert.That(wall.GetComponentsInChildren<Renderer>().All(r => r.enabled && r.sharedMaterial.name.EndsWith("(fading)") == wall.Hidden), "fading should apply to every part");
                }
            }

            blue.Teleport(new Vector3(-7f, 0f, -2.6f), Quaternion.identity);
            yield return Seconds(1f);
            Assert.That(walls.Single(w => w.name == "Blue terminal").Hidden, Is.True, "behind the terminal");
            view.Show(ViewMode.Angled);
            Assert.That(walls.Any(w => w.Hidden), Is.False, "other views show every wall");
        }
    }
}
