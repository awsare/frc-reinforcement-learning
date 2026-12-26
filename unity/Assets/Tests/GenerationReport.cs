using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Unity.InferenceEngine;
using Unity.MLAgents.Policies;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace FrcRl.Tests
{
    /// <summary>
    /// Not a test: plays every saved generation, and the scripts, through the same matches and writes the
    /// results for training/graph.py. The opponents are scripted, or a saved generation. Started by training/report.py.
    /// </summary>
    [Explicit]
    public class GenerationReport
    {
        [UnityTest]
        [Timeout(1700000)]
        public IEnumerator PlayEveryGeneration()
        {
            string path = Environment.GetEnvironmentVariable("FRC_REPORT");
            string[] shape = (Environment.GetEnvironmentVariable("FRC_REPORT_MATCHES") ?? "1v0x4").Split('v', 'x');
            int blue = int.Parse(shape[0]), red = int.Parse(shape[1]), count = int.Parse(shape[2]);
            string opponent = Environment.GetEnvironmentVariable("FRC_REPORT_OPPONENT");
            bool best = Environment.GetEnvironmentVariable("FRC_REPORT_BEST") == "1"; // always the likeliest action, no chance
            string sharing = Environment.GetEnvironmentVariable("FRC_REPORT_SHARE"); // partners leave each other's cargo alone: 1 for blue, both as in the game
            bool share = sharing == "1" || sharing == "both";
            bool hangInTime = Environment.GetEnvironmentVariable("FRC_REPORT_HANG") == "1"; // the scripted climb takes over in time
            float.TryParse(Environment.GetEnvironmentVariable("FRC_REPORT_SHOT_CHECK"), NumberStyles.Float, CultureInfo.InvariantCulture, out float shotCheck);
            // A generation that plays the last blue robot as a defender, and the same for red.
            string defender = Environment.GetEnvironmentVariable("FRC_REPORT_DEFENDER"), redDefender = Environment.GetEnvironmentVariable("FRC_REPORT_RED_DEFENDER");
            string[] players = (Environment.GetEnvironmentVariable("FRC_REPORT_PLAYERS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
            ModelAsset[] all = Resources.LoadAll<ModelAsset>("Generations").OrderBy(m => m.name, StringComparer.Ordinal).ToArray();
            ModelAsset[] models = all.Where(m => players.Length == 0 || players.Contains(m.name)).ToArray();

            // Matches used to pick a generation flatter it, so the final scores come from other seeds.
            int first = int.TryParse(Environment.GetEnvironmentVariable("FRC_REPORT_SEED"), out int given) ? given : 1;

            Time.captureDeltaTime = 0.3f;
            TrainingArena arena = null;
            void Hold(Scene s, LoadSceneMode m)
            {
                arena = UnityEngine.Object.FindAnyObjectByType<TrainingArena>();
                arena.enabled = false;
            }
            SceneManager.sceneLoaded += Hold;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Generated/Training.unity", new LoadSceneParameters(LoadSceneMode.Single));
            SceneManager.sceneLoaded -= Hold;
            // Before any field is copied, because robots with the same model share the setting of the first one.
            foreach (var behavior in UnityEngine.Object.FindObjectsByType<BehaviorParameters>(FindObjectsInactive.Include))
                behavior.DeterministicInference = best;

            var lines = new List<string> { "player,seed,points,cargo,hang,fouls,shots,hits,opponent,own_shots,own_hits," + Watch.Columns };
            var shots = new List<string> { Shots.Columns };
            var watching = new List<Watch>();
            var opponents = new Lineup { robots = red, scripted = string.IsNullOrEmpty(opponent) };
            if (!opponents.scripted) opponents.model = all.First(m => m.name == opponent);
            void Defend(ref Lineup lineup, string name)
            {
                if (string.IsNullOrEmpty(name)) return;
                lineup.defends = true;
                lineup.defender = all.First(m => m.name == name);
            }
            Defend(ref opponents, redDefender);
            bool skipScripts = Environment.GetEnvironmentVariable("FRC_REPORT_SKIP_SCRIPTS") == "1";
            foreach (ModelAsset model in skipScripts ? models : models.Prepend(null))
                for (int seed = first; seed < first + count; seed++)
                {
                    string player = model ? model.name : "scripted";
                    int start = seed;
                    var lineup = new Lineup { robots = blue, scripted = !model, model = model };
                    Defend(ref lineup, defender);
                    bool counted = false;
                    TrainingMatch field = arena.AddField(lineup, opponents, start, 1000f);
                    foreach (RobotAgent agent in field.Agents) {
                        agent.ShareCargo = share && (sharing == "both" || agent.Robot.Alliance == Alliance.Blue);
                        agent.HangInTime = hangInTime && agent.Robot.Alliance == Alliance.Blue;
                        if (agent.Robot.Alliance == Alliance.Blue) agent.ShotCheck = shotCheck;
                    }
                    // The teacher for a defense robot: the generation, with the scripted defense taking over near loaded opponents.
                    if (float.TryParse(Environment.GetEnvironmentVariable("FRC_REPORT_TEACHER"), NumberStyles.Float, CultureInfo.InvariantCulture, out float reach) && reach > 0f)
                    {
                        Robot last = field.Field.Robots.Last(r => r.Alliance == Alliance.Blue);
                        last.Defends = true;
                        last.GetComponent<RobotAgent>().DefendWithin = reach;
                        string examples = Environment.GetEnvironmentVariable("FRC_REPORT_EXAMPLES"); // a folder to record them in
                        if (!string.IsNullOrEmpty(examples))
                        {
                            var file = new BinaryWriter(File.Create(Path.Combine(examples, $"{blue}v{red}_{(opponents.scripted ? "scripts" : "trained")}_{start}.bin")));
                            last.GetComponent<RobotAgent>().Recorder = file;
                            field.MatchFinished += _ => { last.GetComponent<RobotAgent>().Recorder = null; file.Dispose(); };
                        }
                    }
                    if (Environment.GetEnvironmentVariable("FRC_REPORT_AVOID_PINS") == "1")
                        foreach (Robot r in field.Field.Robots) if (r.Defends) r.GetComponent<RobotAgent>().AvoidPins = true;
                    var watch = new Watch(field.Field);
                    var fired = new Shots(field.Field);
                    watching.Add(watch);
                    field.MatchFinished += match =>
                    {
                        if (counted) return;
                        counted = true;
                        watching.Remove(watch);
                        Match m = match.Field.Match;
                        shots.AddRange(fired.Lines($"{player},{start}"));
                        (int taken, int hits) = match.Shooting(Alliance.Blue);
                        (int own, int ownHits) = match.OwnShooting(Alliance.Blue);
                        lines.Add($"{player},{start},{m.Total(Alliance.Blue)},{m.CargoPoints(Alliance.Blue)},{m.HangPoints(Alliance.Blue)},{m.FoulPoints(Alliance.Red)},{taken},{hits},{m.Total(Alliance.Red)},{own},{ownHits},{watch}");
                    };
                }
            arena.enabled = true;
            while (watching.Count > 0)
            {
                yield return new WaitForFixedUpdate();
                foreach (Watch w in watching) w.Step(Time.fixedDeltaTime);
            }
            Time.captureDeltaTime = 0f;
            if (!string.IsNullOrEmpty(path)) File.WriteAllLines(path, lines);
            if (!string.IsNullOrEmpty(path)) File.WriteAllLines(Path.ChangeExtension(path, null) + "_shots.csv", shots);
            foreach (var player in lines.Skip(1).Select(l => l.Split(',')).GroupBy(l => l[0]).OrderBy(g => g.Key, StringComparer.Ordinal))
                Debug.Log($"RESULT {player.Key}: points {player.Average(l => int.Parse(l[2])):0.0}, cargo {player.Average(l => int.Parse(l[3])):0.0}, hang {player.Average(l => int.Parse(l[4])):0.0}, shots {player.Average(l => int.Parse(l[6])):0.0}, hits {player.Average(l => int.Parse(l[7])):0.0}, opponent {player.Average(l => int.Parse(l[8])):0.0}");
        }

        /// <summary>Every shot of the blue robots in one match, to see why they miss.</summary>
        class Shots
        {
            /// <summary>Meters to the hub, degrees off the right way to face, m/s, m/s across that way, degrees per second
            /// turning, meters to the nearest opponent, 1 for the upper goal, 1 for the robot's own color, how many meters
            /// beside the middle of the hub the ball was heading, how many meters from the middle of the goal it should have come
            /// down, and the points it made.</summary>
            public const string Columns = "player,seed,left,distance,aim,speed,across,turning,near,upper,own,wide,land,points";

            readonly List<string> taken = new List<string>();
            readonly List<int> points = new List<int>();
            readonly Dictionary<Cargo, int> flying = new Dictionary<Cargo, int>();

            public Shots(Field field)
            {
                foreach (Robot r in field.Robots) if (r.Alliance == Alliance.Blue) r.Shot += (robot, ball) => Add(field, robot, ball);
                field.CargoScored += (ball, goal) =>
                {
                    if (flying.TryGetValue(ball, out int shot) && ball.ReleasedBy && ball.ReleasedBy.Alliance == Alliance.Blue) points[shot] = FieldSpec.Points(goal);
                    flying.Remove(ball);
                };
            }

            static Vector3 Level(Vector3 v) => new Vector3(v.x, 0f, v.z);

            void Add(Field field, Robot robot, Cargo ball)
            {
                bool upper = robot.Command.shooter == ShooterAction.ShootUpper;
                Vector3 way = Level(field.Hub.transform.position - robot.Body.position), aim = robot.AimDirection(upper ? Goal.Upper : Goal.Lower);
                Vector3 velocity = Level(robot.Body.linearVelocity), heading = Level(ball.Body.linearVelocity).normalized;
                float off = Vector3.Angle(robot.Body.rotation * Vector3.forward, aim), across = Vector3.Cross(way.normalized, velocity).magnitude;
                float wide = (heading * way.magnitude - way).magnitude, near = 99f;
                foreach (Robot r in field.Robots) if (r.Alliance == Alliance.Red) near = Mathf.Min(near, Level(r.Body.position - robot.Body.position).magnitude);
                FormattableString line = $"{field.Match.TimeLeft:0.0},{way.magnitude:0.00},{off:0.0},{velocity.magnitude:0.00},{across:0.00},{Mathf.Abs(robot.Body.angularVelocity.y) * Mathf.Rad2Deg:0},{near:0.00},{(upper ? 1 : 0)},{(ball.Alliance == Alliance.Blue ? 1 : 0)},{wide:0.00},{robot.ExpectedMiss(upper ? Goal.Upper : Goal.Lower):0.00}";
                flying[ball] = taken.Count;
                taken.Add(FormattableString.Invariant(line));
                points.Add(0);
            }

            public IEnumerable<string> Lines(string start) => taken.Select((line, i) => $"{start},{line},{points[i]}");
        }

        /// <summary>Counts what the blue robots do in one match, to see how they play and not only how well.</summary>
        class Watch
        {
            /// <summary>Robots on each rung, hangs awarded by the referee, robot-seconds touching opponents, in their
            /// half and holding their cargo, their cargo picked up and scored for them, and foul points by reason. Then what
            /// the robots were doing at each contact in the opponents' hangar: driving at a loose ball of their own, driving
            /// at the opponent, or neither. Then robot-seconds in that hangar during the endgame. Last, how far each robot
            /// without a rung got: never in its hangar, never lined up, gave up, or ran out of time while climbing; and how
            /// many lined up and left the floor, with the seconds left at those moments added up. And teamwork:
            /// robot-seconds touching a partner, seconds in which two robots drive at the same ball, robot-seconds stuck
            /// against a partner, and the average distance between partners.</summary>
            public const string Columns = "low,mid,high,traversal,awarded,contact,away,holding,taken,gifted,pins,pads,hangar,chasing,pushing,passing,lurking,elsewhere,idle,gaveup,unfinished,linedup,linedup_left,climbed,climbed_left,partner,same,stuck,apart,last_contact,last_away,last_shots";

            readonly Field field;
            class Endgame
            {
                public bool entered;
                public float linedUp = -1f, climbed = -1f; // seconds left
            }

            readonly Dictionary<Robot, Endgame> endgames = new Dictionary<Robot, Endgame>();
            readonly Robot[] blue;
            readonly float[] stuckFor;
            float lastContact, lastAway; // of the last robot, the defender if there is one
            int lastShots;
            float partner, same, stuck, apart, apartTime;
            Robot lastBlamed;
            float contact, away, holding, lurking;
            int taken, gifted, pins, pads, hangar, chasing, pushing, passing;

            public Watch(Field field)
            {
                this.field = field;
                blue = field.Robots.Where(r => r.Alliance == Alliance.Blue).ToArray();
                stuckFor = new float[blue.Length];
                blue[blue.Length - 1].Shot += (robot, ball) => lastShots++;
                foreach (Robot r in Blue) endgames[r] = new Endgame();
                foreach (Robot r in Blue) r.PickedUp += (robot, ball) => { if (ball.Alliance == Alliance.Red) taken++; };
                field.CargoScored += (ball, goal) => { if (ball.Alliance == Alliance.Red && ball.ReleasedBy && ball.ReleasedBy.Alliance == Alliance.Blue) gifted++; };
                field.Referee.Blamed += (robot, points) => lastBlamed = robot;
                field.Match.FoulCalled += (receiver, points, reason) =>
                {
                    if (receiver == Alliance.Blue) return;
                    if (reason == "pinning") pins += points;
                    else if (reason.Contains("launch pad")) pads += points;
                    else
                    {
                        hangar += points;
                        Sort(lastBlamed); // for the hangar, the robot is named just before the call
                    }
                };
            }

            void Sort(Robot robot)
            {
                Vector3 here = robot.Body.position;
                bool Towards(Vector3 spot) => robot.DriveRequest.magnitude > 0.5f
                    && Vector3.Angle(robot.DriveRequest, new Vector3(spot.x - here.x, 0f, spot.z - here.z)) < 40f;
                if (robot.Held.Count < 2 && field.Cargo.Any(c => c.Alliance == Alliance.Blue && c.State == CargoState.Free
                    && Vector3.Distance(c.Body.position, here) < 3f && Towards(c.Body.position))) chasing++;
                else if (field.Robots.Any(r => r.Alliance == Alliance.Red && (robot.Touching.Contains(r) || r.Touching.Contains(robot)) && Towards(r.Body.position))) pushing++;
                else passing++;
            }

            IEnumerable<Robot> Blue => blue;

            static bool Chasing(Robot r, Cargo c)
            {
                Vector3 way = c.Body.position - r.Body.position;
                way.y = 0f;
                return r.DriveRequest.magnitude > 0.5f && way.magnitude < 3f && Vector3.Angle(r.DriveRequest, way) < 40f;
            }

            void WatchTeamwork(float dt)
            {
                for (int i = 0; i < blue.Length; i++)
                {
                    Robot r = blue[i];
                    bool touching = r.Touching.Any(o => o.Alliance == Alliance.Blue);
                    if (touching) partner += dt;
                    Vector3 v = r.Body.linearVelocity;
                    bool held = touching && !r.Climber.OffFloor && r.DriveRequest.magnitude > 0.5f && new Vector2(v.x, v.z).magnitude < 0.15f;
                    float was = stuckFor[i];
                    stuckFor[i] = held ? was + dt : 0f;
                    if (stuckFor[i] > 1f) stuck += was > 1f ? dt : stuckFor[i]; // only when it lasts more than a second
                    for (int j = 0; j < i; j++)
                    {
                        if (r.Climber.OffFloor || blue[j].Climber.OffFloor) continue;
                        apart += Vector3.Distance(r.Body.position, blue[j].Body.position) * dt;
                        apartTime += dt;
                    }
                }
                if (field.Cargo.Any(c => c.Alliance == Alliance.Blue && c.State == CargoState.Free
                    && blue.Count(r => !r.Climber.OffFloor && r.Held.Count < r.Spec.capacity && Chasing(r, c)) > 1)) same += dt;
            }

            public void Step(float dt)
            {
                if (!field.Match.RobotsEnabled) return;
                WatchTeamwork(dt);
                Robot last = blue[blue.Length - 1];
                if (last.Touching.Any(o => o.Alliance == Alliance.Red)) lastContact += dt;
                if (field.transform.InverseTransformPoint(last.Body.position).x > 0f) lastAway += dt;
                foreach (Robot r in Blue)
                {
                    if (r.Touching.Any(o => o.Alliance == Alliance.Red)) contact += dt;
                    if (field.transform.InverseTransformPoint(r.Body.position).x > 0f) away += dt;
                    if (r.Held.Any(c => c.Alliance == Alliance.Red)) holding += dt;
                    if (field.Match.IsEndgame)
                    {
                        Endgame e = endgames[r];
                        if (field.HangarFor(Alliance.Blue).Overlaps(field.transform.InverseTransformPoint(r.Body.position), r.Body.rotation, r.Spec.HalfWidthWithBumpers)) e.entered = true;
                        if (e.linedUp < 0f && (r.Climber.State == ClimbState.Aligning || r.Climber.OffFloor)) e.linedUp = field.Match.TimeLeft;
                        if (e.climbed < 0f && r.Climber.OffFloor) e.climbed = field.Match.TimeLeft;
                    }
                    if (field.Match.IsEndgame && field.HangarFor(Alliance.Red).Overlaps(field.transform.InverseTransformPoint(r.Body.position), r.Body.rotation, r.Spec.HalfWidthWithBumpers)) lurking += dt;
                }
            }

            public override string ToString()
            {
                int On(Rung rung) => Blue.Count(r => r.Climber.Rung == rung && !r.Climber.Awarded);
                Endgame[] none = Blue.Where(r => r.Climber.Rung == Rung.None && !r.Climber.Awarded).Select(r => endgames[r]).ToArray();
                Endgame[] all = Blue.Where(r => !r.Climber.Awarded).Select(r => endgames[r]).ToArray();
                int elsewhere = none.Count(e => !e.entered && e.linedUp < 0f), idle = none.Count(e => e.entered && e.linedUp < 0f);
                int gaveUp = none.Count(e => e.linedUp >= 0f && e.climbed < 0f), unfinished = none.Count(e => e.climbed >= 0f);
                FormattableString line = $"{On(Rung.Low)},{On(Rung.Mid)},{On(Rung.High)},{On(Rung.Traversal)},{Blue.Count(r => r.Climber.Awarded)},{contact:0.0},{away:0.0},{holding:0.0},{taken},{gifted},{pins},{pads},{hangar},{chasing},{pushing},{passing},{lurking:0.0},{elsewhere},{idle},{gaveUp},{unfinished},{all.Count(e => e.linedUp >= 0f)},{all.Sum(e => Mathf.Max(0f, e.linedUp)):0.0},{all.Count(e => e.climbed >= 0f)},{all.Sum(e => Mathf.Max(0f, e.climbed)):0.0},{partner:0.0},{same:0.0},{stuck:0.0},{(apartTime > 0f ? apart / apartTime : 0f):0.00},{lastContact:0.0},{lastAway:0.0},{lastShots}";
                return FormattableString.Invariant(line);
            }
        }
    }
}
