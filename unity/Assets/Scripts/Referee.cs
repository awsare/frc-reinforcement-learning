using System;
using System.Collections.Generic;
using UnityEngine;

namespace FrcRl
{
    /// <summary>
    /// Calls the contact rules: G202 pinning, G207 launch pad protection and G208 hangar protection.
    /// In Crescendo it only keeps count of pins, for scripted robots, and calls nothing.
    /// </summary>
    public class Referee
    {
        const float PinLimit = 5f;          // seconds before the first foul, and between tech fouls after it
        const float PinSeparation = 1.83f;  // 6 ft
        const float RepinWait = 3f;         // pinning again sooner resumes the old count
        const float PinConfirm = 0.5f;      // ignore brief squeezes
        const float PadRearm = 1f;          // seconds apart before a new contact is a new foul
        const float PadRepeat = 5f;         // unbroken contact is called again this often

        class Pair
        {
            public float squeeze, pinTime, sincePin = float.MaxValue;
            public bool pinning;
            public int pinCalls;
            public Vector3 pinnerStart, pinnedStart;
            public float sincePadTouch = float.MaxValue, padTime;
        }

        /// <summary>The robot that broke a rule and how many points that gives its opponents.</summary>
        public event Action<Robot, int> Blamed;

        readonly Field field;
        readonly bool silent;
        readonly Dictionary<int, Pair> pairs = new Dictionary<int, Pair>();

        public Referee(Field field)
        {
            this.field = field;
            silent = field.Game == Game.Crescendo;
        }

        public void Clear() => pairs.Clear();

        /// <summary>Seconds until one robot is next called for pinning another. Infinite if it is not pinning.</summary>
        public float TimeToPinCall(Robot pinner, Robot pinned)
        {
            if (!pairs.TryGetValue(pinner.Index * 64 + pinned.Index, out Pair pair) || !pair.pinning) return float.PositiveInfinity;
            return PinLimit * (pair.pinCalls + 1) - pair.pinTime;
        }

        public void Step(float dt)
        {
            foreach (Robot offender in field.Robots)
                foreach (Robot other in field.Robots)
                {
                    if (offender.Alliance == other.Alliance) continue;
                    int key = offender.Index * 64 + other.Index;
                    if (!pairs.TryGetValue(key, out Pair pair)) pairs[key] = pair = new Pair();
                    bool touching = offender.Touching.Contains(other) || other.Touching.Contains(offender);
                    CheckPin(pair, offender, other, touching, dt);
                    CheckPad(pair, offender, other, touching, dt);
                    if (touching && !silent) CheckHangar(offender, other);
                }
        }

        // ---- G202 ----

        void CheckPin(Pair pair, Robot pinner, Robot pinned, bool touching, float dt)
        {
            pair.sincePin += dt;
            bool squeezed = touching && IsSqueezed(pinned, pinner) && !IsSqueezed(pinner, pinned);
            pair.squeeze = squeezed ? pair.squeeze + dt : 0f;

            if (!pair.pinning)
            {
                if (pair.squeeze < PinConfirm) return;
                pair.pinning = true;
                if (pair.sincePin >= RepinWait)
                {
                    pair.pinTime = pair.squeeze;
                    pair.pinCalls = 0;
                }
                pair.pinnerStart = pinner.Body.position;
                pair.pinnedStart = pinned.Body.position;
            }

            pair.pinTime += dt;
            pair.sincePin = 0f;
            if (pair.pinTime > PinLimit * (pair.pinCalls + 1))
            {
                bool first = pair.pinCalls++ == 0;
                int points = first ? FieldSpec.FoulPoints : FieldSpec.TechFoulPoints;
                if (!silent)
                {
                    field.Match.CallFoul(pinner.Alliance, points, "pinning");
                    Blamed?.Invoke(pinner, points);
                }
            }

            // The count runs until they separate, either robot gets away, or the pinner is pinned itself.
            float gap = Vector3.Distance(pinner.Body.position, pinned.Body.position) - 2f * pinned.Spec.HalfWidthWithBumpers;
            if (gap >= PinSeparation
                || Vector3.Distance(pinner.Body.position, pair.pinnerStart) >= PinSeparation
                || Vector3.Distance(pinned.Body.position, pair.pinnedStart) >= PinSeparation
                || pinned.Climber.OffFloor || pinner.Climber.OffFloor
                || (touching && IsSqueezed(pinner, pinned)))
                pair.pinning = false;
        }

        /// <summary>Stuck between an opponent on one side and the field, or that opponent's partner, on the other.</summary>
        static bool IsSqueezed(Robot robot, Robot by)
        {
            if (robot.Climber.OffFloor || by.Climber.OffFloor || robot.Body.linearVelocity.magnitude > 0.5f) return false;
            Vector3 toPinner = Flat(by.Body.position - robot.Body.position);
            if (Vector3.Dot(robot.FieldContactNormal.normalized, toPinner) > 0.3f) return true;
            foreach (Robot helper in robot.Touching)
                if (helper != by && helper.Alliance == by.Alliance && by.Index < helper.Index // one foul, not one each
                    && Vector3.Dot(Flat(robot.Body.position - helper.Body.position), toPinner) > 0.3f) return true;
            return false;
        }

        // ---- G207 ----

        void CheckPad(Pair pair, Robot offender, Robot shooter, bool touching, float dt)
        {
            if (!touching || !shooter.OnOwnLaunchPad || StartedBy(shooter, offender))
            {
                pair.sincePadTouch += dt;
                return;
            }
            if (pair.sincePadTouch > PadRearm) pair.padTime = PadRepeat; // new contact, call it now
            pair.sincePadTouch = 0f;
            pair.padTime += dt;
            if (pair.padTime < PadRepeat) return;
            pair.padTime = 0f;
            field.Match.CallFoul(offender.Alliance, FieldSpec.FoulPoints, "contact on the launch pad");
            Blamed?.Invoke(offender, FieldSpec.FoulPoints);
        }

        // ---- G208 ----

        void CheckHangar(Robot offender, Robot climber)
        {
            if (climber.Climber.Awarded) return;
            bool onRung = climber.Climber.OffFloor && climber.Climber.Goal >= Rung.Mid;
            if (!onRung)
            {
                if (!field.Match.IsEndgame || !InHangar(climber, climber.Alliance)) return;
                // Being in the opponents' hangar is the offender's problem, whoever moved first.
                if (!InHangar(offender, climber.Alliance) && StartedBy(climber, offender)) return;
            }
            Blamed?.Invoke(offender, FieldSpec.Points(Rung.Traversal) - climber.Climber.Points);
            climber.Climber.Award();
            field.Match.ReportHangarContact(climber);
        }

        bool InHangar(Robot robot, Alliance alliance) => field.HangarFor(alliance).Overlaps(
            field.transform.InverseTransformPoint(robot.Body.position), robot.Body.rotation, robot.Spec.HalfWidthWithBumpers);

        /// <summary>
        /// The rules protect a robot regardless of who starts the contact, but G201 bars forcing a foul on
        /// purpose. So ramming an opponent who is not pushing back earns nothing.
        /// </summary>
        static bool StartedBy(Robot robot, Robot other)
        {
            Vector3 toOther = Flat(other.Body.position - robot.Body.position);
            return Vector3.Dot(robot.DriveRequest, toOther) > 0.5f && Vector3.Dot(other.DriveRequest, -toOther) < 0.2f;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.normalized;
        }
    }
}
