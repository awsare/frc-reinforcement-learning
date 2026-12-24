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

        readonly List<Cargo> cargo = new List<Cargo>();
        readonly List<Robot> robots = new List<Robot>();
        readonly List<Vector3> cargoStarts = new List<Vector3>();
        readonly Hangar[] hangars = { new Hangar(Alliance.Blue), new Hangar(Alliance.Red) };
        Referee referee;
        System.Random random;

        public Hub Hub { get; private set; }
        public Match Match { get; private set; }
        public IReadOnlyList<Cargo> Cargo => cargo;
        public IReadOnlyList<Robot> Robots => robots;
        public Hangar HangarFor(Alliance alliance) => hangars[(int)alliance];
        public event Action<Cargo, Goal> CargoScored;

        void Awake()
        {
            random = new System.Random(seed);
            Hub = GetComponentInChildren<Hub>();
            Match = GetComponent<Match>();
            referee = new Referee(this);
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

        public void Seed(int value) => random = new System.Random(value);

        void FixedUpdate()
        {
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
                    Match.AddCargo(c.Alliance, goal);
                    Hub.Take(c, goal, this);
                    CargoScored?.Invoke(c, goal);
                    continue;
                }
                c.Step(dt, transform.position.y);
            }
        }

        public void ResetField()
        {
            Hub.Clear();
            referee.Clear();
            foreach (Hangar h in hangars) h.Clear();
            foreach (Robot r in robots) r.ResetRobot();
            for (int i = 0; i < cargo.Count; i++)
                cargo[i].Release(transform.TransformPoint(cargoStarts[i]), Vector3.zero);
            Match.Begin(this);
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
