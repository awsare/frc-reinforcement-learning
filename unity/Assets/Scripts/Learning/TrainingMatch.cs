using System.Collections.Generic;
using System.Linq;
using Unity.MLAgents;
using UnityEngine;

namespace FrcRl
{
    /// <summary>How an alliance is played in training.</summary>
    public struct Lineup
    {
        public int robots;
        public bool scripted;
    }

    /// <summary>
    /// Plays one field over and over for training: hands out rewards, ends the episode with the match, and
    /// starts the next one. Rewards go to the whole alliance: points gained minus points given up, plus
    /// winning. A small pickup bonus for the robot itself can be switched on to get training started.
    /// </summary>
    [RequireComponent(typeof(Field))]
    public class TrainingMatch : MonoBehaviour
    {
        readonly List<RobotAgent> agents = new List<RobotAgent>();
        readonly SimpleMultiAgentGroup[] teams = { new SimpleMultiAgentGroup(), new SimpleMultiAgentGroup() };
        readonly float[] earned = new float[2];
        Field field;
        int lead; // blue minus red, at the last decision
        float pointValue, winValue, pickupBonus;
        bool wasCutShort;

        class Tally { public int learners, pickups, shots, hits; }
        readonly Tally[] tallies = { new Tally(), new Tally() };

        public Field Field => field;
        public IReadOnlyList<RobotAgent> Agents => agents;
        public int MatchesPlayed { get; private set; }
        /// <summary>Team reward so far this match.</summary>
        public float Earned(Alliance alliance) => earned[(int)alliance];
        /// <summary>Team reward over the whole of the last match.</summary>
        public float[] LastEarned { get; } = new float[2];

        /// <summary>Sets who plays. The first match can be cut short so that fields do not all finish together.</summary>
        public void Begin(Lineup blue, Lineup red, int seed, float firstMatchLength)
        {
            field = GetComponent<Field>();
            foreach (Alliance side in new[] { Alliance.Blue, Alliance.Red })
            {
                Lineup lineup = side == Alliance.Blue ? blue : red;
                Robot[] robots = field.Robots.Where(r => r.Alliance == side).ToArray();
                for (int i = 0; i < robots.Length; i++)
                {
                    robots[i].Driver.enabled = lineup.scripted && i < lineup.robots;
                    if (i >= lineup.robots) field.RemoveRobot(robots[i]);
                    else if (!lineup.scripted) Learn(robots[i]);
                }
            }
            field.Seed(seed);
            field.RandomStart = true;
            field.CargoScored += OnScored;
            StartMatch();
            field.Match.SkipTo(firstMatchLength);
            wasCutShort = firstMatchLength < field.Match.Length;
        }

        void Learn(Robot robot)
        {
            var agent = robot.GetComponent<RobotAgent>();
            agent.enabled = true;
            agents.Add(agent);
            teams[(int)robot.Alliance].RegisterAgent(agent);
            robot.PickedUp += OnPickedUp;
            robot.Shot += (_, ball) => tallies[(int)robot.Alliance].shots++;
            tallies[(int)robot.Alliance].learners++;
        }

        void StartMatch()
        {
            EnvironmentParameters settings = Academy.Instance.EnvironmentParameters;
            pointValue = settings.GetWithDefault("point_value", 0.02f);
            winValue = settings.GetWithDefault("win_value", 1f);
            pickupBonus = settings.GetWithDefault("pickup_bonus", 0f);
            field.ResetField();
            foreach (Tally t in tallies) t.pickups = t.shots = t.hits = 0;
            lead = 0;
            earned[0] = earned[1] = 0f;
        }

        /// <summary>Called just before each decision.</summary>
        public void Tick()
        {
            Match match = field.Match;
            int now = match.Total(Alliance.Blue) - match.Total(Alliance.Red);
            if (now != lead) Reward((now - lead) * pointValue);
            lead = now;

            if (match.Phase == MatchPhase.Finished)
            {
                FinishMatch();
                StartMatch();
            }
            // Between the buzzer and the last ball landing there is nothing to decide.
            if (match.RobotsEnabled) foreach (RobotAgent a in agents) a.RequestDecision();
        }

        void FinishMatch()
        {
            // With nobody to beat, winning means nothing.
            bool contested = field.Robots.Any(r => r.Alliance == Alliance.Blue) && field.Robots.Any(r => r.Alliance == Alliance.Red);
            if (contested && lead != 0) Reward(Mathf.Sign(lead) * winValue);
            earned.CopyTo(LastEarned, 0);
            if (!wasCutShort) Record(contested);
            wasCutShort = false;
            foreach (SimpleMultiAgentGroup team in teams) team.EndGroupEpisode();
            MatchesPlayed++;
        }

        /// <summary>One side's gain is always the other's loss.</summary>
        void Reward(float forBlue)
        {
            teams[(int)Alliance.Blue].AddGroupReward(forBlue);
            teams[(int)Alliance.Red].AddGroupReward(-forBlue);
            earned[(int)Alliance.Blue] += forBlue;
            earned[(int)Alliance.Red] -= forBlue;
        }

        /// <summary>Only for cargo that did not just come from an alliance robot, so dropping and re-collecting earns nothing.</summary>
        void OnPickedUp(Robot robot, Cargo ball)
        {
            if (ball.Alliance != robot.Alliance || (ball.ReleasedBy && ball.ReleasedBy.Alliance == robot.Alliance)) return;
            tallies[(int)robot.Alliance].pickups++;
            if (pickupBonus == 0f) return;
            robot.GetComponent<RobotAgent>().AddReward(pickupBonus);
        }

        void OnScored(Cargo ball, Goal goal)
        {
            if (ball.ReleasedBy) tallies[(int)ball.ReleasedBy.Alliance].hits++;
        }

        /// <summary>Match results for the training graphs, averaged over the alliances that are learning.</summary>
        void Record(bool contested)
        {
            StatsRecorder stats = Academy.Instance.StatsRecorder;
            Match match = field.Match;
            foreach (Alliance side in new[] { Alliance.Blue, Alliance.Red })
            {
                Tally tally = tallies[(int)side];
                if (tally.learners == 0) continue;
                Alliance other = side == Alliance.Blue ? Alliance.Red : Alliance.Blue;
                stats.Add("Match/Total points", match.Total(side));
                stats.Add("Match/Cargo points", match.CargoPoints(side));
                stats.Add("Match/Hang points", match.HangPoints(side));
                stats.Add("Match/Cargo collected", tally.pickups);
                stats.Add("Match/Shots", tally.shots);
                if (tally.shots > 0) stats.Add("Match/Shooting accuracy", tally.hits / (float)tally.shots);
                if (!contested) continue;
                stats.Add("Match/Foul points given away", match.FoulPoints(other));
                if (tallies[(int)other].learners > 0) continue;
                // Only means something against a fixed opponent. In self-play somebody always wins.
                stats.Add("Match/Opponent points", match.Total(other));
                stats.Add("Match/Win rate", match.Total(side) > match.Total(other) ? 1f : match.Total(side) == match.Total(other) ? 0.5f : 0f);
            }
        }
    }
}
