using System;
using System.Collections.Generic;
using UnityEngine;

namespace FrcRl
{
    /// <summary>
    /// Owns one field and steps everything on it in a fixed order. Positions are relative to this
    /// object, so several fields can run side by side during training.
    /// </summary>
    [RequireComponent(typeof(Match))]
    public class Field : MonoBehaviour
    {
        [SerializeField] Game game;
        [Tooltip("Seed for shot error and hub exits, so runs can be repeated")]
        [SerializeField] int seed = 1;
        [Tooltip("Start each match from a random layout instead of the drawn one")]
        [SerializeField] bool randomStart;

        readonly List<Cargo> cargo = new List<Cargo>();
        readonly List<Robot> robots = new List<Robot>();
        readonly List<Vector3> cargoStarts = new List<Vector3>();
        readonly Hangar[] hangars = { new Hangar(Alliance.Blue), new Hangar(Alliance.Red) };
        ChainStage[] stages;
        Referee referee;
        NavGrid map;
        readonly NavGrid[] mapsAvoiding = new NavGrid[2];
        readonly Dictionary<int, NavGrid> mapsAroundChains = new Dictionary<int, NavGrid>();
        readonly CargoClaims[] claims = new CargoClaims[2];
        System.Random random;
        bool wasReset;

        public Game Game => game;
        public Goals Goals { get; private set; }
        /// <summary>The goals as a Hub in Rapid React, otherwise null.</summary>
        public Hub Hub => Goals as Hub;
        /// <summary>The goals as speakers and amps in Crescendo, otherwise null.</summary>
        public CrescendoGoals Speakers => Goals as CrescendoGoals;
        public Match Match { get; private set; }
        public IReadOnlyList<Cargo> Cargo => cargo;
        public IReadOnlyList<Robot> Robots => robots;
        public Hangar HangarFor(Alliance alliance) => hangars[(int)alliance];
        /// <summary>Where an alliance climbs: its hangar, or its stage in Crescendo.</summary>
        public ClimbSite SiteFor(Alliance alliance) => stages == null ? hangars[(int)alliance] : stages[(int)alliance];
        public Referee Referee => referee;
        public event Action<Cargo, Goal> CargoScored;
        public event Action WasReset;
        public bool RandomStart { get => randomStart; set => randomStart = value; }
        /// <summary>
        /// True if the real match runs on another computer and this one follows it. Then nothing here scores, shoots or
        /// calls fouls, and the field only moves when told to.
        /// </summary>
        public bool IsCopy { get; set; }
        /// <summary>Path finding for scripted robots. Built when first used.</summary>
        public NavGrid Map => map ??= new NavGrid(this);

        /// <summary>For Crescendo: the same, but leading around robots that hang from a chain or line up for one, other than
        /// the robot that asks. They block the way under their stage. It can also lead around the opponents' whole stage.</summary>
        public NavGrid MapAroundClimbers(Robot asking, bool clearOfOpponents = false)
        {
            const int all = (1 << ChainStage.LaneCount) - 1;
            int taken = clearOfOpponents ? all << (asking.Alliance == Alliance.Blue ? ChainStage.LaneCount : 0) : 0; // one bit for each chain
            foreach (Robot r in robots) if (r != asking && r.Climber.State != ClimbState.Idle) taken |= 1 << (int)r.Alliance * ChainStage.LaneCount + r.Climber.Lane;
            if (taken == 0) return Map;
            if (!mapsAroundChains.TryGetValue(taken, out NavGrid around)) mapsAroundChains[taken] = around = new NavGrid(Map, p => IsByTakenChain(p, taken));
            return around;
        }

        bool IsByTakenChain(Vector3 p, int taken)
        {
            const int all = (1 << ChainStage.LaneCount) - 1;
            const float middle = 1.1f, nextTo = 1f; // metres from the middle of the stage, and from a robot that hangs there
            for (int i = 0; i < 2; i++)
            {
                int here = taken >> i * ChainStage.LaneCount & all;
                if (here == 0) continue;
                if (stages[i].Contains(p, middle - CrescendoSpec.StageRadius)) return true;
                for (int lane = 0; lane < ChainStage.LaneCount; lane++) if ((here >> lane & 1) != 0 && stages[i].ToLane(p, lane) < nextTo) return true;
            }
            return false;
        }

        /// <summary>The same, but staying clear of one alliance's hangar.</summary>
        public NavGrid MapAvoiding(Alliance hangar) => mapsAvoiding[(int)hangar] ??= new NavGrid(this, HangarFor(hangar));

        /// <summary>Which robot each loose ball of an alliance is meant for. Worked out when first asked.</summary>
        public CargoClaims ClaimsFor(Alliance alliance) => claims[(int)alliance] ??= new CargoClaims(this, alliance);

        public void Configure(Game kind) => game = kind;

        void Awake()
        {
            random = new System.Random(seed);
            Goals = GetComponentInChildren<Goals>();
            if (game == Game.Crescendo) stages = new[] { new ChainStage(this, Alliance.Blue), new ChainStage(this, Alliance.Red) };
            Match = GetComponent<Match>();
            referee = new Referee(this);
            referee.Blamed += (robot, points) => robot.FoulsGiven += points;
            GetComponentsInChildren(cargo);
            foreach (Cargo c in cargo) cargoStarts.Add(transform.InverseTransformPoint(c.transform.position));
            foreach (Robot r in GetComponentsInChildren<Robot>()) AddRobot(r);
            Match.Begin(this);
        }

        public void AddRobot(Robot robot)
        {
            robots.Add(robot);
            robot.JoinField(this, robots.Count - 1);
        }

        /// <summary>Takes a robot out of play, for matches with fewer than six.</summary>
        public void RemoveRobot(Robot robot)
        {
            robot.Climber.ResetClimber();
            robots.Remove(robot);
            robot.gameObject.SetActive(false);
            for (int i = 0; i < robots.Count; i++) robots[i].SetIndex(i);
        }

        void Start()
        {
            if (game == Game.Crescendo) _ = Map; // robots on their way to a chain need it, and making it takes a moment
            if (randomStart && !wasReset) ResetField();
        }

        public void Seed(int value) => random = new System.Random(value);

        /// <summary>One step of a copy: what robots, balls and the clock would do by themselves.</summary>
        public void StepCopy(float dt)
        {
            Match.Step(dt);
            foreach (Robot r in robots) r.Step(dt);
            Goals.StepCopy(dt);
            foreach (Cargo c in cargo) if (c.State == CargoState.Free) c.Step(dt, transform.position.y);
        }

        /// <summary>For a copy of a match: passes on a goal that is already in the score.</summary>
        public void RepeatScore(Cargo ball, Goal goal, Alliance side, int points)
        {
            ball.SetAlliance(side);
            ball.Worth = points;
            CargoScored?.Invoke(ball, goal);
        }

        void FixedUpdate()
        {
            if (IsCopy) return;
            float dt = Time.fixedDeltaTime;
            Match.Step(dt);
            if (Match.RobotsEnabled) referee.Step(dt); // judges contacts from the physics step just finished
            foreach (Robot r in robots) r.Step(dt);
            Goals.Step(dt, this);

            foreach (Cargo c in cargo)
            {
                if (c.State != CargoState.Free) continue;
                if (Goals.CheckScored(c, out Goal goal, out Alliance side))
                {
                    c.SetAlliance(side);
                    c.Worth = Goals.Tally(goal, side);
                    Match.AddCargo(side, c.Worth, c.ReleasedBy);
                    Goals.Take(c, goal, this);
                    CargoScored?.Invoke(c, goal);
                    continue;
                }
                c.Step(dt, transform.position.y);
            }
        }

        public void ResetField()
        {
            wasReset = true;
            Goals.Clear();
            referee.Clear();
            SiteFor(Alliance.Blue).Clear();
            SiteFor(Alliance.Red).Clear();
            foreach (CargoClaims c in claims) c?.Clear();
            foreach (Robot r in robots) r.ResetRobot();
            for (int i = 0; i < cargo.Count; i++)
                cargo[i].Release(transform.TransformPoint(cargoStarts[i]), Vector3.zero);
            if (randomStart) Scatter();
            Match.Begin(this);
            WasReset?.Invoke();
        }

        /// <summary>
        /// Random "autonomous just ended" layout: robots anywhere on their own half holding up to two of
        /// their cargo, and the rest of the cargo anywhere a robot can reach.
        /// </summary>
        void Scatter()
        {
            if (game == Game.Crescendo) { ScatterNotes(); return; }
            var robotSpots = new List<Vector3>();
            var cargoSpots = new List<Vector3>();
            var loose = new List<Cargo>(cargo);
            foreach (Robot r in robots)
            {
                float side = r.Alliance == Alliance.Blue ? -1f : 1f;
                Vector3 spot = FreeSpot(1.5f, FieldSpec.HalfLength, side, robotSpots, 1.4f, null, 0f);
                robotSpots.Add(spot);
                r.Teleport(transform.TransformPoint(spot), Quaternion.Euler(0f, 360f * Random01(), 0f));
                for (int preload = (int)(Random01() * 2.999f); preload > 0; preload--)
                {
                    Cargo ball = loose.Find(c => c.Alliance == r.Alliance);
                    loose.Remove(ball);
                    r.Load(ball);
                }
            }
            foreach (Cargo c in loose)
            {
                Vector3 spot = FreeSpot(0f, FieldSpec.HalfLength, Random01() < 0.5f ? -1f : 1f, robotSpots, 0.85f, cargoSpots, 0.4f);
                cargoSpots.Add(spot);
                c.Release(transform.TransformPoint(spot + Vector3.up * FieldSpec.CargoRadius), Vector3.zero);
            }
        }

        /// <summary>The same for Crescendo. Every robot starts with a note, and two wait in each source.</summary>
        void ScatterNotes()
        {
            var robotSpots = new List<Vector3>();
            var noteSpots = new List<Vector3>();
            var loose = new List<Cargo>(cargo);
            Cargo Next()
            {
                Cargo note = loose[loose.Count - 1];
                loose.RemoveAt(loose.Count - 1);
                return note;
            }
            foreach (Robot r in robots)
            {
                Vector3 spot = FreeSpot(1.5f, FieldSpec.HalfLength, r.Alliance == Alliance.Blue ? -1f : 1f, robotSpots, 1.4f, null, 0f);
                robotSpots.Add(spot);
                r.Teleport(transform.TransformPoint(spot), Quaternion.Euler(0f, 360f * Random01(), 0f));
                r.Load(Next());
            }
            for (int i = 0; i < 4; i++) Speakers.SendToSource(Next(), Speakers.Supplied((Alliance)(i % 2), this), 0f);
            for (int i = 0; loose.Count > 0; i++)
            {
                Vector3 spot = FreeSpot(0f, FieldSpec.HalfLength, i % 2 == 0 ? -1f : 1f, robotSpots, 0.85f, noteSpots, 0.8f); // as many on either half
                noteSpots.Add(spot);
                Cargo note = Next();
                note.Release(transform.TransformPoint(spot + Vector3.up * note.RestHeight), Vector3.zero);
            }
        }

        Vector3 FreeSpot(float nearX, float farX, float side, List<Vector3> robotSpots, float robotGap, List<Vector3> cargoSpots, float cargoGap)
        {
            Vector3 spot = Vector3.zero;
            for (int attempt = 0; attempt < 1000; attempt++)
            {
                spot = new Vector3(side * Mathf.Lerp(nearX, farX, Random01()), 0f, Mathf.Lerp(-FieldSpec.HalfWidth, FieldSpec.HalfWidth, Random01()));
                if (!Map.IsFree(spot)) continue;
                if (robotSpots.Exists(p => Vector3.Distance(p, spot) < robotGap)) continue;
                if (cargoSpots != null && cargoSpots.Exists(p => Vector3.Distance(p, spot) < cargoGap)) continue;
                break;
            }
            return spot;
        }

        /// <summary>True if no robot or loose ball is within a radius of a point.</summary>
        public bool IsClear(Vector3 point, float radius)
        {
            foreach (Cargo c in cargo)
            {
                float gap = radius + c.Radius;
                if (c.State == CargoState.Free && (c.Body.position - point).sqrMagnitude < gap * gap) return false;
            }
            foreach (Robot r in robots)
                if (r.IsWithin(point, radius)) return false;
            return true;
        }

        public float Random01() => (float)random.NextDouble();

        /// <summary>Random number from a normal distribution with mean 0 and standard deviation 1.</summary>
        public float Gaussian()
        {
            double u = 1.0 - random.NextDouble();
            double v = random.NextDouble();
            return (float)(Math.Sqrt(-2.0 * Math.Log(u)) * Math.Cos(2.0 * Math.PI * v));
        }
    }
}
