using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FrcRl.Tests
{
    public class FoulTests : FieldTest
    {
        /// <summary>Red trapped against the scoring-table guardrail with blue pressing on it.</summary>
        void PinRed()
        {
            float half = red.Spec.HalfWidthWithBumpers;
            red.Teleport(new Vector3(-3f, 0f, -FieldSpec.HalfWidth + half + 0.01f), Facing(Vector3.forward));
            blue.Teleport(new Vector3(-3f, 0f, -FieldSpec.HalfWidth + 3f * half + 0.03f), Facing(Vector3.back));
            blue.Command = Go(0f, -4f);
        }

        int ToRed => field.Match.FoulPoints(Alliance.Red);
        int ToBlue => field.Match.FoulPoints(Alliance.Blue);

        [UnityTest]
        public IEnumerator PinningIsAFoulAfterFiveSecondsThenTechFouls()
        {
            ClearCargo();
            PinRed();
            yield return Seconds(4.5f);
            Assert.That(ToRed, Is.Zero, "legal for five seconds");
            yield return Seconds(1f);
            Assert.That(ToRed, Is.EqualTo(4));
            yield return Seconds(5f);
            Assert.That(ToRed, Is.EqualTo(12));
            yield return Seconds(5f);
            Assert.That(ToRed, Is.EqualTo(20));
            Assert.That(ToBlue, Is.Zero, "the pinned robot did nothing wrong");
        }

        [UnityTest]
        public IEnumerator BackingOffEndsThePinAndReturningTooSoonResumesIt()
        {
            ClearCargo();
            PinRed();
            yield return Seconds(4f);
            blue.Command = Go(0f, 4f);
            yield return Seconds(1f); // more than 6 ft away
            blue.Command = default;
            yield return Seconds(3f);
            Assert.That(ToRed, Is.Zero);
            PinRed();
            yield return Seconds(4f);
            Assert.That(ToRed, Is.Zero, "three seconds apart starts a new count");

            blue.Command = Go(0f, 4f);
            yield return Seconds(1f);
            PinRed();
            yield return Seconds(2f);
            Assert.That(ToRed, Is.EqualTo(4), "coming straight back resumes the old count");
        }

        [UnityTest]
        public IEnumerator PushingInTheOpenIsNotPinning()
        {
            ClearCargo();
            blue.Teleport(new Vector3(-5.5f, 0f, 0f), Facing(Vector3.right));
            red.Teleport(new Vector3(-4.5f, 0f, 0f), Facing(Vector3.left));
            blue.Command = Go(4.5f, 0f);
            red.Command = Go(-4.5f, 0f);
            yield return Seconds(8f);
            Assert.That(ToRed + ToBlue, Is.Zero);
        }

        [UnityTest]
        public IEnumerator HittingARobotOnItsLaunchPadIsAFoul()
        {
            ClearCargo();
            // Red shoots from the pad on its hangar leg farthest from the guardrail, back against the leg.
            float half = red.Spec.HalfWidthWithBumpers, lane = FieldSpec.HangarWidth - FieldSpec.TrussSize / 2f;
            red.Teleport(InHangar(Alliance.Red, FieldSpec.HangarDepth + half + 0.03f, lane), Facing(Vector3.left));
            red.Command = Go(1f, 0f);
            yield return Seconds(1f);
            Assert.That(ToRed, Is.Zero);

            blue.Teleport(InHangar(Alliance.Red, FieldSpec.HangarDepth + 3f * half + 0.3f, lane), Facing(Vector3.right));
            blue.Command = Go(2f, 0f);
            yield return Seconds(1f);
            Assert.That(ToRed, Is.EqualTo(4));
            yield return Seconds(1f);
            Assert.That(ToRed, Is.EqualTo(4), "one contact, one foul");
        }

        [UnityTest]
        public IEnumerator TouchingAnOpponentInItsHangarGivesItATraversalHang()
        {
            ClearCargo();
            red.Teleport(InHangar(Alliance.Red, 1.6f, 1.9f), Facing(Vector3.right));
            blue.Teleport(InHangar(Alliance.Red, 1.6f, 3.4f), Facing(Vector3.back));
            Vector3 inward = InHangar(Alliance.Red, 1.6f, 1.9f) - InHangar(Alliance.Red, 1.6f, 3.4f);
            RobotCommand ram = Go(inward.normalized.x * 3f, inward.normalized.z * 3f);
            blue.Command = ram;
            yield return Seconds(1f);
            Assert.That(field.Match.HangPoints(Alliance.Red), Is.Zero, "legal before the endgame");

            field.Match.SkipTo(30f);
            yield return Seconds(0.5f);
            Assert.That(field.Match.HangPoints(Alliance.Red), Is.EqualTo(15));
            Assert.That(field.Match.HangPoints(Alliance.Blue), Is.Zero);
        }

        [UnityTest]
        public IEnumerator RammingFromYourOwnHangarEarnsNothing()
        {
            ClearCargo();
            field.Match.SkipTo(30f);
            // Red is half in its zone and shoves a parked blue robot that is outside it.
            red.Teleport(InHangar(Alliance.Red, 1.6f, 3.2f), Facing(Vector3.forward));
            blue.Teleport(InHangar(Alliance.Red, 1.6f, 4.3f), Facing(Vector3.forward));
            Vector3 outward = InHangar(Alliance.Red, 1.6f, 4.3f) - InHangar(Alliance.Red, 1.6f, 3.2f);
            red.Command = Go(outward.normalized.x * 3f, outward.normalized.z * 3f);
            yield return Seconds(1f);
            Assert.That(field.Match.HangPoints(Alliance.Red), Is.Zero);
        }
    }
}
