using System;
using UnityEngine;

namespace FrcRl
{
    public enum MatchPhase { Playing, Settling, Finished }

    /// <summary>
    /// Clock and scoreboard. Teleop runs 2:15 and its last 30 seconds are the endgame. After the buzzer
    /// robots stop, but cargo already in the air can still score for a few seconds.
    /// </summary>
    public class Match : MonoBehaviour
    {
        [SerializeField] float length = 135f;
        [SerializeField] float endgameLength = 30f;
        [Tooltip("Seconds after the buzzer for cargo in the air to land")]
        [SerializeField] float settleTime = 3f;

        readonly int[] cargoPoints = new int[2];
        readonly int[] foulPoints = new int[2];
        Field field;
        float settled;

        public MatchPhase Phase { get; private set; }
        public float TimeLeft { get; private set; }
        public bool RobotsEnabled => Phase == MatchPhase.Playing;
        public bool IsEndgame => Phase == MatchPhase.Playing && TimeLeft <= endgameLength;
        public float EndgameLength => endgameLength;
        public float Length => length;

        /// <summary>Alliance that receives the points, how many, and why.</summary>
        public event Action<Alliance, int, string> FoulCalled;
        public event Action Finished;

        public int CargoPoints(Alliance alliance) => cargoPoints[(int)alliance];
        /// <summary>Points this alliance received from its opponent's fouls.</summary>
        public int FoulPoints(Alliance alliance) => foulPoints[(int)alliance];

        /// <summary>What the hangar would be worth if the match ended now. Officially added after the buzzer.</summary>
        public int HangPoints(Alliance alliance)
        {
            int total = 0;
            foreach (Robot r in field.Robots) if (r.Alliance == alliance) total += r.Climber.Points;
            return total;
        }

        /// <summary>Everything the match remembers, for copying it to another computer.</summary>
        public struct Memory
        {
            public MatchPhase phase;
            public float timeLeft, settled;
            public int blueCargo, redCargo, blueFouls, redFouls;
        }

        public Memory Save() => new Memory { phase = Phase, timeLeft = TimeLeft, settled = settled, blueCargo = cargoPoints[0], redCargo = cargoPoints[1], blueFouls = foulPoints[0], redFouls = foulPoints[1] };

        public void Restore(Memory m)
        {
            Phase = m.phase;
            TimeLeft = m.timeLeft;
            settled = m.settled;
            (cargoPoints[0], cargoPoints[1], foulPoints[0], foulPoints[1]) = (m.blueCargo, m.redCargo, m.blueFouls, m.redFouls);
        }

        public int Total(Alliance alliance) => CargoPoints(alliance) + FoulPoints(alliance) + HangPoints(alliance);

        public void Begin(Field owner)
        {
            field = owner;
            cargoPoints[0] = cargoPoints[1] = foulPoints[0] = foulPoints[1] = 0;
            TimeLeft = length;
            settled = 0f;
            Phase = MatchPhase.Playing;
        }

        public void Step(float dt)
        {
            if (Phase == MatchPhase.Playing)
            {
                TimeLeft = Mathf.Max(0f, TimeLeft - dt);
                if (TimeLeft <= 0f) Phase = MatchPhase.Settling;
            }
            else if (Phase == MatchPhase.Settling)
            {
                settled += dt;
                if (settled < settleTime || field.IsCopy) return; // a copy waits to hear the final score
                Phase = MatchPhase.Finished;
                Finished?.Invoke();
            }
        }

        /// <summary>Jumps ahead for practice or testing. Never adds time back.</summary>
        public void SkipTo(float timeLeft) => TimeLeft = Mathf.Min(TimeLeft, timeLeft);

        /// <summary>Counts a goal. The robot that sent the ball in gets it on the leaderboard, if it was for its own side.</summary>
        public void AddCargo(Alliance alliance, Goal goal, Robot by = null)
        {
            if (Phase == MatchPhase.Finished) return;
            cargoPoints[(int)alliance] += FieldSpec.Points(goal);
            if (by && by.Alliance == alliance) by.CargoPoints += FieldSpec.Points(goal);
        }

        public void CallFoul(Alliance offender, int points, string reason)
        {
            Alliance receiver = offender == Alliance.Blue ? Alliance.Red : Alliance.Blue;
            foulPoints[(int)receiver] += points;
            FoulCalled?.Invoke(receiver, points, reason);
        }

        /// <summary>For a copy of a match: passes on a foul that is already in the score.</summary>
        public void RepeatFoul(Alliance receiver, int points, string reason) => FoulCalled?.Invoke(receiver, points, reason);

        /// <summary>Reports a hangar contact. The points show up in the protected robot's hang score.</summary>
        public void ReportHangarContact(Robot protectedRobot) =>
            FoulCalled?.Invoke(protectedRobot.Alliance, FieldSpec.Points(Rung.Traversal), "contact in the hangar, robot is awarded a traversal hang");
    }
}
