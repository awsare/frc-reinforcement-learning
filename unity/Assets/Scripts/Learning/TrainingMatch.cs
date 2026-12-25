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
        /// <summary>The last robot is a defense robot: it learns, or plays the defender model if there is one.</summary>
        public bool defends;
        public ModelAsset defender;
    }

    /// <summary>
    /// Plays one field over and over for training: hands out rewards, ends the episode with the match, and
    /// starts the next one. Rewards go to the whole alliance: points gained minus points given up, plus
    /// winning. Robots can also be rewarded one by one, for the points they made themselves, because in a team it
    /// is hard to tell whose doing a point was. The team's share of that reward then grows. A pickup bonus and guidance for the robot itself can be switched on to get training started, and
    /// some matches can start late so that hanging gets practised often.
    /// </summary>
    [RequireComponent(typeof(Field))]
    public class TrainingMatch : MonoBehaviour
    {
        readonly List<RobotAgent> agents = new List<RobotAgent>();
        readonly List<Guidance> guides = new List<Guidance>();
        readonly List<int> hung = new List<int>(); // points each robot has hung for, at the last decision
        readonly SimpleMultiAgentGroup[] teams = { new SimpleMultiAgentGroup(), new SimpleMultiAgentGroup() };
        readonly List<SimpleMultiAgentGroup> singles = new List<SimpleMultiAgentGroup>(); // used when robots are rewarded one by one
        readonly List<float> own = new List<float>(); // points each robot made or gave away since the last decision
        readonly float[] earned = new float[2];
        readonly List<bool> defends = new List<bool>(); // learning to defend, with rewards of its own
        readonly List<float> threat = new List<float>(), made = new List<float>(); // opponents' cargo on board, and own points this match
        float defenseValue, defenderPoints, threatValue;
        int[] totals = new int[2]; // points at the last decision
        Field field;
        int lead; // blue minus red, at the last decision
        float pointValue, winValue, pickupBonus, guidance, wildCost, aimLimit, endgamePractice, hangBonus, teamShare;
        float shotCheck;
        float practiceShortest, practiceLongest, practiceInHangar; // seconds left at the start, and the share of robots put in their hangar
        bool finishClimbs;
        bool wasCutShort, practising;

        class Tally { public int learners, pickups, shots, hits, ownShots, ownHits; public float miss; }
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
        /// <summary>Rewards every robot for its own points as well, by the trainer's team_share. Set before Begin.</summary>
        public bool OneByOne { get; set; }
        /// <summary>Points a robot made or gave away itself since the last decision.</summary>
        public float Own(int agent) => own[agent];
        /// <summary>Raised when a match is over, while its score is still up.</summary>
        public event Action<TrainingMatch> MatchFinished;
        /// <summary>The heading for this field's results in the training graphs.</summary>
        public string StatsName { get; set; } = "Match";
        /// <summary>Shots taken and scored by an alliance this match.</summary>
        public (int shots, int hits) Shooting(Alliance side) => (tallies[(int)side].shots, tallies[(int)side].hits);
        /// <summary>The same for balls of its own color only. The others are shots that throw opponents' cargo away.</summary>
        public (int shots, int hits) OwnShooting(Alliance side) => (tallies[(int)side].ownShots, tallies[(int)side].ownHits);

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
                    bool defender = lineup.defends && i == lineup.robots - 1;
                    robots[i].Defends = defender;
                    robots[i].Driver.enabled = lineup.scripted && !defender && i < lineup.robots;
                    if (i >= lineup.robots) field.RemoveRobot(robots[i]);
                    else
                    {
                        Tally tally = tallies[(int)side];
                        robots[i].Shot += (robot, ball) =>
                        {
                            tally.shots++;
                            if (ball.Alliance == robot.Alliance) tally.ownShots++;
                        };
                        if (defender) Learn(robots[i], lineup.defender, true);
                        else if (!lineup.scripted) Learn(robots[i], lineup.model, false);
                    }
                }
            }
            field.Seed(seed);
            field.RandomStart = true;
            field.CargoScored += OnScored;
            field.Referee.Blamed += (robot, points) => Credit(robot, -points);
            StartMatch();
            field.Match.SkipTo(firstMatchLength);
            wasCutShort = firstMatchLength < field.Match.Length;
        }

        void Learn(Robot robot, ModelAsset model, bool defender)
        {
            var agent = robot.GetComponent<RobotAgent>();
            // Both alliances' defenders are one learner. Teams are for self-play, and without it the trainer would split them.
            if (defender && !model) robot.GetComponent<BehaviorParameters>().TeamId = 0;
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
            hung.Add(0);
            own.Add(0f);
            defends.Add(defender && !model);
            threat.Add(0f);
            made.Add(0f);
            Tally tally = tallies[(int)robot.Alliance];
            robot.Shot += (_, ball) =>
            {
                tally.miss += guide.Miss(ball);
                if (guidance > 0f) agent.AddReward(guidance * guide.Shot(ball, wildCost));
            };
            // Otherwise collecting pays without ever shooting: eject, and there is room for the next one.
            robot.Ejected += (_, ball) => { if (ball.Alliance == robot.Alliance) agent.AddReward(-pickupBonus); };
            // The trainer adds up the rewards within a group, so robots rewarded one by one need their own.
            SimpleMultiAgentGroup group = teams[(int)robot.Alliance];
            if (OneByOne) singles.Add(group = new SimpleMultiAgentGroup());
            group.RegisterAgent(agent);
            robot.PickedUp += OnPickedUp;
            if (!model) tallies[(int)robot.Alliance].learners++;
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
            shotCheck = settings.GetWithDefault("shot_check", -1f);
            teamShare = settings.GetWithDefault("team_share", 1f);
            hangBonus = settings.GetWithDefault("hang_bonus", 0f);
            finishClimbs = settings.GetWithDefault("finish_climbs", 0f) > 0f;
            endgamePractice = settings.GetWithDefault("endgame_practice", EndgamePractice);
            practiceShortest = settings.GetWithDefault("practice_shortest", 7f);
            practiceLongest = settings.GetWithDefault("practice_longest", 35f);
            practiceInHangar = settings.GetWithDefault("practice_in_hangar", 0.5f);
            defenseValue = settings.GetWithDefault("defense_value", 1f);
            defenderPoints = settings.GetWithDefault("defender_points", 0.25f);
            threatValue = settings.GetWithDefault("threat_value", 1f);
        }

        void StartMatch()
        {
            field.ResetField();
            foreach (Guidance g in guides) g.Forget();
            for (int i = 0; i < agents.Count; i++) { hung[i] = 0; own[i] = threat[i] = made[i] = 0f; }
            foreach (Tally t in tallies) { t.pickups = t.shots = t.hits = t.ownShots = t.ownHits = 0; t.miss = 0f; }
            lead = 0;
            totals[0] = totals[1] = 0;
            earned[0] = earned[1] = 0f;
            practising = endgamePractice > 0f && field.Random01() < endgamePractice;
            if (!practising) return;
            field.Match.SkipTo(Mathf.Lerp(practiceShortest, practiceLongest, field.Random01()));
            foreach (RobotAgent agent in agents) if (field.Random01() < practiceInHangar) MoveToHangar(agent.Robot);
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
            for (int i = 0; i < agents.Count; i++)
            {
                int points = FieldSpec.Points(agents[i].Robot.Climber.Rung), gained = points - hung[i];
                hung[i] = points;
                if (gained == 0) continue;
                own[i] += gained;
                if (hangBonus > 0f) agents[i].AddReward(hangBonus * pointValue * gained); // on top of the real points, fades out
            }
            int now = match.Total(Alliance.Blue) - match.Total(Alliance.Red);
            if (now != lead) Reward((now - lead) * pointValue);
            lead = now;
            for (int i = 0; i < agents.Count; i++) if (defends[i]) RewardDefense(i);
            totals[0] = match.Total(Alliance.Blue);
            totals[1] = match.Total(Alliance.Red);
            if (OneByOne)
                for (int i = 0; i < agents.Count; i++)
                {
                    if (own[i] != 0f && !defends[i]) singles[i].AddGroupReward((1f - teamShare) * pointValue * own[i]);
                    own[i] = 0f;
                }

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
                if (shotCheck >= 0f) agents[i].ShotCheck = shotCheck; // left alone unless the trainer sets it
                agents[i].FinishClimbs = finishClimbs;
                agents[i].RequestDecision();
            }
        }

        void FinishMatch()
        {
            // With nobody to beat, winning means nothing.
            bool contested = field.Robots.Any(r => r.Alliance == Alliance.Blue) && field.Robots.Any(r => r.Alliance == Alliance.Red);
            if (contested && lead != 0) Reward(Mathf.Sign(lead) * winValue, false);
            earned.CopyTo(LastEarned, 0);
            if (practising) RecordPractice();
            else if (!wasCutShort) Record(contested);
            wasCutShort = false;
            foreach (SimpleMultiAgentGroup team in teams) team.EndGroupEpisode();
            foreach (SimpleMultiAgentGroup single in singles) single.EndGroupEpisode();
            MatchesPlayed++;
            MatchFinished?.Invoke(this);
        }

        /// <summary>
        /// A defense robot loses what its opponents gain, fouls included, and gets a smaller part of the points it makes itself.
        /// How it holds them back is up to it. Opponents' cargo on board counts as points on the way: one when it is
        /// picked up and up to two close to the hub. That comes back when they score, miss or lose it, or are held away from
        /// the hub, so it adds up to nothing over a match, but says sooner what helped.
        /// </summary>
        void RewardDefense(int i)
        {
            Alliance opponents = agents[i].Robot.Alliance == Alliance.Blue ? Alliance.Red : Alliance.Blue;
            float carried = 0f;
            if (field.Match.Phase != MatchPhase.Finished)
                foreach (Robot r in field.Robots)
                    if (r.Alliance == opponents)
                        foreach (Cargo c in r.Held) if (c.Alliance == opponents) carried += 1f + Mathf.InverseLerp(8f, 2.5f, HubDistance(r));
            float reward = -defenseValue * (field.Match.Total(opponents) - totals[(int)opponents]) + defenderPoints * own[i] - defenseValue * threatValue * (carried - threat[i]);
            threat[i] = carried;
            made[i] += own[i];
            if (reward != 0f) singles[i].AddGroupReward(pointValue * reward);
        }

        float HubDistance(Robot r)
        {
            Vector3 way = r.Body.position - field.Hub.transform.position;
            return new Vector2(way.x, way.z).magnitude;
        }

        /// <summary>One side's gain is always the other's loss.</summary>
        void Reward(float forBlue, bool shared = true)
        {
            teams[(int)Alliance.Blue].AddGroupReward(forBlue);
            teams[(int)Alliance.Red].AddGroupReward(-forBlue);
            for (int i = 0; i < singles.Count; i++)
                if (!defends[i]) singles[i].AddGroupReward((shared ? teamShare : 1f) * (agents[i].Robot.Alliance == Alliance.Blue ? forBlue : -forBlue));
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
            if (!ball.ReleasedBy) return;
            tallies[(int)ball.ReleasedBy.Alliance].hits++;
            if (ball.Alliance == ball.ReleasedBy.Alliance) tallies[(int)ball.Alliance].ownHits++;
            Credit(ball.ReleasedBy, ball.Alliance == ball.ReleasedBy.Alliance ? FieldSpec.Points(goal) : -FieldSpec.Points(goal));
        }

        void Credit(Robot robot, int points)
        {
            for (int i = 0; i < agents.Count; i++) if (agents[i].Robot == robot) own[i] += points;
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
                stats.Add(StatsName + "/Total points", match.Total(side));
                for (int i = 0; i < agents.Count; i++) if (defends[i] && agents[i].Robot.Alliance == side) stats.Add(StatsName + "/Defender's own points", made[i]);
                stats.Add(StatsName + "/Cargo points", match.CargoPoints(side));
                stats.Add(StatsName + "/Hang points", match.HangPoints(side));
                stats.Add(StatsName + "/Cargo collected", tally.pickups);
                stats.Add(StatsName + "/Shots", tally.shots);
                stats.Add(StatsName + "/Opponents' cargo thrown away", tally.shots - tally.ownShots);
                if (tally.ownShots > 0) stats.Add(StatsName + "/Accuracy with own cargo", tally.ownHits / (float)tally.ownShots);
                if (tally.shots > 0)
                {
                    stats.Add(StatsName + "/Shooting accuracy", tally.hits / (float)tally.shots);
                    stats.Add(StatsName + "/Aim error", tally.miss / tally.shots);
                }
                if (!contested) continue;
                stats.Add(StatsName + "/Foul points given away", match.FoulPoints(other));
                if (tallies[(int)other].learners > 0) continue;
                // Only means something against a fixed opponent. In self-play somebody always wins.
                stats.Add(StatsName + "/Opponent points", match.Total(other));
                stats.Add(StatsName + "/Win rate", match.Total(side) > match.Total(other) ? 1f : match.Total(side) == match.Total(other) ? 0.5f : 0f);
            }
        }
    }
}
