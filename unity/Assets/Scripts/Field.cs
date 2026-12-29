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
        [Tooltip("Seed for shot error and hub exits, so runs can be repeated")]
        [SerializeField] int seed = 1;
        [Tooltip("Start each match from a random layout instead of the drawn one")]
        [SerializeField] bool randomStart;

        readonly List<Cargo> cargo = new List<Cargo>();
        readonly List<Robot> robots = new List<Robot>();
        readonly List<Vector3> cargoStarts = new List<Vector3>();
        readonly Hangar[] hangars = { new Hangar(Alliance.Blue), new Hangar(Alliance.Red) };
        Referee referee;
        NavGrid map;
        readonly NavGrid[] mapsAvoiding = new NavGrid[2];
        readonly CargoClaims[] claims = new CargoClaims[2];
        System.Random random;
        bool wasReset;

        public Hub Hub { get; private set; }
        public Match Match { get; private set; }
        public IReadOnlyList<Cargo> Cargo => cargo;
        public IReadOnlyList<Robot> Robots => robots;
        public Hangar HangarFor(Alliance alliance) => hangars[(int)alliance];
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
        /// <summary>The same, but staying clear of one alliance's hangar.</summary>
        public NavGrid MapAvoiding(Alliance hangar) => mapsAvoiding[(int)hangar] ??= new NavGrid(this, HangarFor(hangar));

        /// <summary>Which robot each loose ball of an alliance is meant for. Worked out when first asked.</summary>
        public CargoClaims ClaimsFor(Alliance alliance) => claims[(int)alliance] ??= new CargoClaims(this, alliance);

        void Awake()
        {
            random = new System.Random(seed);
            Hub = GetComponentInChildren<Hub>();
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
            if (randomStart && !wasReset) ResetField();
        }

        public void Seed(int value) => random = new System.Random(value);

        /// <summary>One step of a copy: what robots, balls and the clock would do by themselves.</summary>
        public void StepCopy(float dt)
        {
            Match.Step(dt);
            foreach (Robot r in robots) r.Step(dt);
            foreach (Cargo c in cargo) if (c.State == CargoState.Free) c.Step(dt, transform.position.y);
        }

        /// <summary>For a copy of a match: passes on a goal that is already in the score.</summary>
        public void RepeatScore(Cargo ball, Goal goal) => CargoScored?.Invoke(ball, goal);

        void FixedUpdate()
        {
            if (IsCopy) return;
            float dt = Time.fixedDeltaTime;
            Match.Step(dt);
            if (Match.RobotsEnabled) referee.Step(dt); // judges contacts from the physics step just finished
            foreach (Robot r in robots) r.Step(dt);
            Hub.Step(dt, this);

            foreach (Cargo c in cargo)
            {
                if (c.State != CargoState.Free) continue;
                if (Hub.CheckScored(c.PreviousPosition, c.Body.position, out Goal goal))
                {
                    Match.AddCargo(c.Alliance, goal, c.ReleasedBy);
                    Hub.Take(c, goal, this);
                    CargoScored?.Invoke(c, goal);
                    continue;
                }
                c.Step(dt, transform.position.y);
            }
        }

        public void ResetField()
        {
            wasReset = true;
            Hub.Clear();
            referee.Clear();
            foreach (Hangar h in hangars) h.Clear();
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
            float gap = radius + FieldSpec.CargoRadius;
            foreach (Cargo c in cargo)
                if (c.State == CargoState.Free && (c.Body.position - point).sqrMagnitude < gap * gap) return false;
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
