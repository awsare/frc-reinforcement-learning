using System;
using System.Collections.Generic;
using System.Linq;
using Unity.InferenceEngine;
using Unity.MLAgents;
using Unity.MLAgents.Policies;
using UnityEngine;

namespace FrcRl
{
    /// <summary>How an alliance is played in training.</summary>
    public struct Lineup
    {
        public int robots;
        public bool scripted;
        /// <summary>A saved generation to play with. Without one, the robots learn from the trainer.</summary>
        public ModelAsset model;
    }

    /// <summary>
    /// Plays one field over and over for training: hands out rewards, ends the episode with the match, and
    /// starts the next one. Rewards go to the whole alliance: points gained minus points given up, plus
    /// winning. A pickup bonus and guidance for the robot itself can be switched on to get training started, and
    /// some matches can start late so that hanging gets practised often.
    /// </summary>
    [RequireComponent(typeof(Field))]
    public class TrainingMatch : MonoBehaviour
    {
        const float LatestStart = 7f, EarliestStart = 35f; // seconds left when a practice match starts

        readonly List<RobotAgent> agents = new List<RobotAgent>();
        readonly List<Guidance> guides = new List<Guidance>();
        readonly SimpleMultiAgentGroup[] teams = { new SimpleMultiAgentGroup(), new SimpleMultiAgentGroup() };
        readonly float[] earned = new float[2];
        Field field;
        int lead; // blue minus red, at the last decision
        float pointValue, winValue, pickupBonus, guidance, wildCost, aimLimit, endgamePractice;
        bool finishClimbs;
        bool wasCutShort, practising;

        class Tally { public int learners, pickups, shots, hits; public float miss; }
        readonly Tally[] tallies = { new Tally(), new Tally() };

        public Field Field => field;
        public IReadOnlyList<RobotAgent> Agents => agents;
        public int MatchesPlayed { get; private set; }
        /// <summary>Team reward so far this match.</summary>
        public float Earned(Alliance alliance) => earned[(int)alliance];
        /// <summary>Team reward over the whole of the last match.</summary>
        public float[] LastEarned { get; } = new float[2];
        /// <summary>Share of matches that start shortly before or in the endgame, unless the trainer sets it.</summary>
        public float EndgamePractice { get; set; }
        /// <summary>Raised when a match is over, while its score is still up.</summary>
        public event Action<TrainingMatch> MatchFinished;
        /// <summary>Shots taken and scored by an alliance this match.</summary>
        public (int shots, int hits) Shooting(Alliance side) => (tallies[(int)side].shots, tallies[(int)side].hits);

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
                    else
                    {
                        Tally tally = tallies[(int)side];
                        robots[i].Shot += (_, ball) => tally.shots++;
                        if (!lineup.scripted) Learn(robots[i], lineup.model);
                    }
                }
            }
            field.Seed(seed);
            field.RandomStart = true;
            field.CargoScored += OnScored;
            StartMatch();
            field.Match.SkipTo(firstMatchLength);
            wasCutShort = firstMatchLength < field.Match.Length;
        }

        void Learn(Robot robot, ModelAsset model)
        {
            var agent = robot.GetComponent<RobotAgent>();
            if (model)
            {
                var behavior = robot.GetComponent<BehaviorParameters>();
                behavior.InferenceDevice = InferenceDevice.Burst;
                behavior.Model = model;
                behavior.BehaviorType = BehaviorType.InferenceOnly;
            }
            agent.enabled = true;
            agents.Add(agent);
            var guide = new Guidance(robot);
            guides.Add(guide);
            Tally tally = tallies[(int)robot.Alliance];
            robot.Shot += (_, ball) =>
            {
                tally.miss += guide.Miss(ball);
                if (guidance > 0f) agent.AddReward(guidance * guide.Shot(ball, wildCost));
            };
            // Otherwise collecting pays without ever shooting: eject, and there is room for the next one.
            robot.Ejected += (_, ball) => { if (ball.Alliance == robot.Alliance) agent.AddReward(-pickupBonus); };
            teams[(int)robot.Alliance].RegisterAgent(agent);
            robot.PickedUp += OnPickedUp;
            tallies[(int)robot.Alliance].learners++;
        }

        /// <summary>Read before every decision, because the trainer sends them after the first match has begun.</summary>
        void ReadSettings()
        {
            EnvironmentParameters settings = Academy.Instance.EnvironmentParameters;
            pointValue = settings.GetWithDefault("point_value", 0.02f);
            winValue = settings.GetWithDefault("win_value", 1f);
            pickupBonus = settings.GetWithDefault("pickup_bonus", 0f);
            guidance = settings.GetWithDefault("guidance", 0f);
            wildCost = settings.GetWithDefault("wild_shot_cost", 0f);
            aimLimit = settings.GetWithDefault("aim_limit", 180f);
            finishClimbs = settings.GetWithDefault("finish_climbs", 0f) > 0f;
            endgamePractice = settings.GetWithDefault("endgame_practice", EndgamePractice);
        }

        void StartMatch()
        {
            field.ResetField();
            foreach (Guidance g in guides) g.Forget();
            foreach (Tally t in tallies) { t.pickups = t.shots = t.hits = 0; t.miss = 0f; }
            lead = 0;
            earned[0] = earned[1] = 0f;
            practising = endgamePractice > 0f && field.Random01() < endgamePractice;
            if (!practising) return;
            field.Match.SkipTo(Mathf.Lerp(LatestStart, EarliestStart, field.Random01()));
            foreach (RobotAgent agent in agents) if (field.Random01() < 0.5f) MoveToHangar(agent.Robot);
        }

        /// <summary>For practice: puts a robot in its hangar, where it otherwise rarely is at the right time.</summary>
        void MoveToHangar(Robot robot)
        {
            Hangar hangar = field.HangarFor(robot.Alliance);
            for (int attempt = 0; attempt < 30; attempt++)
            {
                Vector3 spot = hangar.Point(Mathf.Lerp(0.6f, FieldSpec.HangarZoneDepth, field.Random01()), Mathf.Lerp(0.6f, FieldSpec.HangarZoneWidth, field.Random01()));
                if (!field.Map.IsFree(spot) || !field.IsClear(field.transform.TransformPoint(spot), 0.75f)) continue;
                robot.Teleport(field.transform.TransformPoint(spot), Quaternion.Euler(0f, 360f * field.Random01(), 0f));
                return;
            }
        }

        /// <summary>Called just before each decision.</summary>
        public void Tick()
        {
            ReadSettings();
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
            if (!match.RobotsEnabled) return;
            for (int i = 0; i < agents.Count; i++)
            {
                if (guidance > 0f) agents[i].AddReward(guidance * guides[i].Step());
                agents[i].AimLimit = aimLimit;
                agents[i].FinishClimbs = finishClimbs;
                agents[i].RequestDecision();
            }
        }

        void FinishMatch()
        {
            // With nobody to beat, winning means nothing.
            bool contested = field.Robots.Any(r => r.Alliance == Alliance.Blue) && field.Robots.Any(r => r.Alliance == Alliance.Red);
            if (contested && lead != 0) Reward(Mathf.Sign(lead) * winValue);
            earned.CopyTo(LastEarned, 0);
            if (practising) RecordPractice();
            else if (!wasCutShort) Record(contested);
            wasCutShort = false;
            foreach (SimpleMultiAgentGroup team in teams) team.EndGroupEpisode();
            MatchesPlayed++;
            MatchFinished?.Invoke(this);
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

        /// <summary>Kept apart from the results of whole matches.</summary>
        void RecordPractice()
        {
            foreach (Alliance side in new[] { Alliance.Blue, Alliance.Red })
                if (tallies[(int)side].learners > 0) Academy.Instance.StatsRecorder.Add("Practice/Hang points", field.Match.HangPoints(side));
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
                if (tally.shots > 0)
                {
                    stats.Add("Match/Shooting accuracy", tally.hits / (float)tally.shots);
                    stats.Add("Match/Aim error", tally.miss / tally.shots);
                }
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
