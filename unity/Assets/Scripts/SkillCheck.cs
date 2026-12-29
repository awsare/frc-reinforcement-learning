using UnityEngine;

namespace FrcRl
{
    /// <summary>
    /// The skill checks a person gets while climbing. Now and then a needle sweeps once around a ring, and the driver has
    /// to press a button while it is inside the marked zone. Hitting the small first part of the zone speeds the climb up
    /// for a moment. A miss makes the robot slip back down. AI robots climb without checks.
    /// Everything here is in the snapshots of an online match, so both computers play a check the same way.
    /// </summary>
    public struct SkillCheck
    {
        public enum Outcome { None, Miss, Good, Great }

        /// <summary>Sizes of the zones as shares of a full turn. The great zone is the start of the good one.</summary>
        public const float GoodZone = 0.16f, GreatZone = 0.045f;
        /// <summary>Seconds a check shows before the needle moves, and the seconds a full turn takes.</summary>
        public const float Lead = 0.3f, Sweep = 1.15f;
        /// <summary>A slip lasts this long and undoes this many seconds of climbing.</summary>
        public const float SlipTime = 0.4f, SlipLoss = 1.1f;
        /// <summary>After a great hit the climb is faster for this long, which saves this many seconds.</summary>
        public const float BoostTime = 0.6f, BoostGain = 0.5f;
        /// <summary>The number of finished checks starts over here.</summary>
        public const int Rounds = 16;

        const float ZoneFrom = 0.35f, ZoneTo = 0.80f;

        /// <summary>True while there is a ring to look at.</summary>
        public bool showing;
        /// <summary>How far around the needle is, from 0 to 1. Below 0 it has not started yet.</summary>
        public float needle;
        /// <summary>Where the zone starts, as a share of a turn.</summary>
        public float zone;
        /// <summary>Seconds until the next check.</summary>
        public float wait;
        /// <summary>Seconds of faster climbing left, or of slipping if it is below 0.</summary>
        public float pull;
        /// <summary>The button was already down in the last step.</summary>
        public bool held;
        /// <summary>How the last check went.</summary>
        public Outcome outcome;
        /// <summary>Goes up by one with every finished check.</summary>
        public int count;

        public bool Slipping => pull < 0f;

        /// <summary>Gets ready for a climb of so many seconds. Luck runs from 0 to 1.</summary>
        public void Begin(float seconds, float luck)
        {
            showing = false;
            pull = 0f;
            wait = Mathf.Lerp(0.4f, Mathf.Clamp(seconds - Lead - Sweep - 0.1f, 0.4f, 2.2f), luck);
        }

        /// <summary>
        /// Moves on by one step. "Left" is how many seconds of climbing remain, so a check never starts too late to finish.
        /// Returns how many seconds of climbing this step is worth, which is less than none while slipping.
        /// </summary>
        public float Step(float dt, bool press, float left, float luck)
        {
            bool pressed = press && !held;
            held = press;
            if (showing)
            {
                needle += dt / Sweep;
                if (needle > zone + GoodZone) Finish(Outcome.Miss, luck);
                else if (pressed && needle >= 0f) Finish(needle < zone ? Outcome.Miss : needle < zone + GreatZone ? Outcome.Great : Outcome.Good, luck);
            }
            else if (pull == 0f && (wait -= dt) <= 0f && left > Lead + Sweep)
            {
                showing = true;
                needle = -Lead / Sweep;
                zone = Mathf.Round(Mathf.Lerp(ZoneFrom, ZoneTo, luck) * 255f) / 255f; // it travels as one byte
            }

            float worth = dt;
            if (pull > 0f)
            {
                worth += BoostGain * dt / BoostTime;
                pull = Mathf.Max(0f, pull - dt);
            }
            else if (pull < 0f)
            {
                worth = -SlipLoss * dt / SlipTime;
                pull = Mathf.Min(0f, pull + dt);
            }
            return worth;
        }

        void Finish(Outcome how, float luck)
        {
            showing = false;
            outcome = how;
            count = (count + 1) % Rounds;
            pull = how == Outcome.Great ? BoostTime : how == Outcome.Miss ? -SlipTime : 0f;
            wait = Mathf.Lerp(1f, 2.4f, luck);
        }
    }
}
