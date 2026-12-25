using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FrcRl.Tests
{
    /// <summary>Watching saved generations play. Skipped until a training run has saved some.</summary>
    public class GenerationTests : FieldTest
    {
        protected override bool KeepKeyboard => true;
        protected override bool KeepScripts => true;

        [UnityTest]
        [Timeout(200000)]
        public IEnumerator AlliancesCanBePlayedByDifferentGenerations()
        {
            var picker = Object.FindAnyObjectByType<GenerationPicker>();
            var keyboard = Object.FindAnyObjectByType<KeyboardDriver>();
            if (picker.Count == 0) Assert.Ignore("no generations saved yet");
            keyboard.SetManual(false);
            Robot[] blues = field.Robots.Where(r => r.Alliance == Alliance.Blue).ToArray(), reds = field.Robots.Where(r => r.Alliance == Alliance.Red).ToArray();

            picker.Choose(Alliance.Blue, 0);
            picker.Choose(Alliance.Red, picker.Count - 1);
            Assert.That(field.Robots.Select(r => r.Driver.enabled), Is.All.False, "scripts should be off");
            Assert.That(field.Robots.Select(r => r.GetComponent<RobotAgent>().ShareCargo), Is.All.True, "partners share the cargo");
            Vector3[] from = field.Robots.Select(r => r.Body.position).ToArray();
            yield return Seconds(4f);
            Assert.That(field.Robots.Count(r => Vector3.Distance(r.Body.position, from[r.Index]) > 0.1f), Is.GreaterThan(3), "the policies should drive");

            // Taking over a trained robot and handing it back returns it to the policy, not the script.
            keyboard.SetManual(true);
            yield return Seconds(1.5f);
            Assert.That(keyboard.Robot.Body.linearVelocity.magnitude, Is.LessThan(1f), "nobody is pressing a key");
            keyboard.SetManual(false);
            Assert.That(keyboard.Robot.Driver.enabled, Is.False);

            field.ResetField();
            yield return Seconds(1f);
            for (int i = 0; i < picker.Count; i++)
            {
                picker.Choose(Alliance.Blue, i);
                yield return Seconds(0.5f);
            }
            picker.Choose(Alliance.Blue, -1);
            Assert.That(blues.Select(r => r.Driver.enabled), Is.All.True, "blue is scripted again");
            Assert.That(reds.Select(r => r.Driver.enabled), Is.All.False);
        }
    }
}
