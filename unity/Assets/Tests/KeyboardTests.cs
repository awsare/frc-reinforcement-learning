using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace FrcRl.Tests
{
    /// <summary>Presses virtual keys and checks the whole path from keyboard to scoreboard.</summary>
    public class KeyboardTests : FieldTest
    {
        protected override bool KeepKeyboard => true;
        Keyboard keyboard;
        InputSettings.EditorInputBehaviorInPlayMode editorBehavior;
        InputSettings.BackgroundBehavior background;

        [SetUp]
        public void Plug()
        {
            // The test window never has focus, and Unity normally ignores keys without it.
            editorBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
            background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            keyboard = InputSystem.AddDevice<Keyboard>();
        }

        [TearDown]
        public void Unplug()
        {
            InputSystem.RemoveDevice(keyboard);
            InputSystem.settings.editorInputBehaviorInPlayMode = editorBehavior;
            InputSystem.settings.backgroundBehavior = background;
        }

        void Hold(params Key[] keys)
        {
            keyboard.MakeCurrent();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
        }

        [UnityTest]
        public IEnumerator DrivesPicksUpAndScoresFromTheKeyboard()
        {
            ClearCargo();
            Vector3 away = FieldSpec.Direction(180f);
            blue.Teleport(away * 4f, Facing(away));
            Cargo ball = field.Cargo.First(c => c.Alliance == Alliance.Blue);
            ball.Release(away * 5.3f + Vector3.up * FieldSpec.CargoRadius, Vector3.zero);

            Hold(Key.A, Key.LeftShift);
            yield return Seconds(0.7f);
            Assert.That(blue.Body.position.x, Is.LessThan(-4.3f), "A should drive left");
            Assert.That(blue.Held, Has.Count.EqualTo(1), "Left Shift should pick up the ball");

            Hold(Key.D);
            yield return Seconds(0.8f);
            Hold(Key.H);
            yield return Seconds(1.2f);
            Vector3 toHub = -blue.Body.position;
            Assert.That(Vector3.Angle(blue.Body.rotation * Vector3.forward, toHub), Is.LessThan(2f), "H should face the hub");

            Hold(Key.Space);
            yield return Seconds(2.2f);
            Assert.That(blue.Held, Is.Empty, "Space should shoot");
            Assert.That(field.Match.CargoPoints(Alliance.Blue), Is.EqualTo(2));

            Hold(Key.R);
            yield return Seconds(0.1f);
            Hold();
            yield return Seconds(0.1f);
            Assert.That(field.Match.CargoPoints(Alliance.Blue), Is.Zero, "R should reset");

            Vector3 start = blue.Body.position;
            Hold(Key.W);
            yield return Seconds(0.1f);
            Hold(Key.S);
            yield return Seconds(0.3f);
            Assert.That(blue.Body.position.z, Is.LessThan(start.z), "S should drive toward the camera");
            Hold(Key.E);
            yield return Seconds(0.5f);
            Assert.That(blue.Body.angularVelocity.y, Is.EqualTo(3.5f).Within(0.3f), "E should turn clockwise");
            Hold();
        }

        IEnumerator Tap(Key key)
        {
            Hold(key);
            yield return Seconds(0.1f);
            Hold();
            yield return Seconds(0.1f);
        }

        [UnityTest]
        public IEnumerator FollowViewSwitchingAndHangingFromTheKeyboard()
        {
            ClearCargo();
            var view = Object.FindAnyObjectByType<ViewCamera>();
            var driver = Object.FindAnyObjectByType<KeyboardDriver>();
            yield return Tap(Key.C);
            Assert.That(view.Mode, Is.EqualTo(ViewMode.Top));
            yield return Tap(Key.C);
            Assert.That(view.Mode, Is.EqualTo(ViewMode.Follow));

            // From the far side, W still drives away from the camera, toward the centre.
            blue.Teleport(new Vector3(0f, 0f, 3.5f), Quaternion.identity);
            yield return Seconds(0.5f);
            Hold(Key.W);
            yield return Seconds(0.4f);
            Assert.That(blue.Body.position.z, Is.LessThan(3.2f), "W should drive toward the centre");
            Hold();

            yield return Tap(Key.Tab);
            Assert.That(driver.Robot, Is.EqualTo(red));
            yield return Tap(Key.Tab);
            Assert.That(driver.Robot, Is.EqualTo(blue));

            yield return Tap(Key.T);
            Assert.That(field.Match.IsEndgame, Is.True);
            blue.Teleport(InHangar(Alliance.Blue, 1.7f, 2.4f), Facing(Vector3.forward));
            Hold(Key.G);
            yield return Seconds(7f);
            Assert.That(blue.Climber.Rung, Is.EqualTo(Rung.Mid));
            Hold();
        }

        [UnityTest]
        public IEnumerator TakingOverAndHandingBackFromTheKeyboard()
        {
            var driver = Object.FindAnyObjectByType<KeyboardDriver>();
            Assert.That(driver.Manual, Is.True);
            yield return Tap(Key.M);
            Assert.That(driver.Manual, Is.False, "M should hand the robot back");
            Assert.That(blue.Driver.enabled, Is.True);

            float fastest = 0f;
            for (int i = 0; i < 100; i++)
            {
                yield return new WaitForFixedUpdate();
                fastest = Mathf.Max(fastest, blue.Body.linearVelocity.magnitude);
            }
            Assert.That(fastest, Is.GreaterThan(1f), "the script should drive with no keys held");

            yield return Tap(Key.M);
            Assert.That(driver.Manual, Is.True, "M should take over again");
            Assert.That(blue.Driver.enabled, Is.False);
            yield return Seconds(1.5f);
            Assert.That(blue.Body.linearVelocity.magnitude, Is.LessThan(0.1f), "with no keys held it should stop");

            yield return Tap(Key.Tab);
            Assert.That(driver.Robot, Is.EqualTo(red));
            Assert.That(blue.Driver.enabled, Is.True, "Tab should give the first robot back to its script");
            Assert.That(red.Driver.enabled, Is.False, "and take over the next one");
        }
    }
}
