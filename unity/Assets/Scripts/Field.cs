using System;
using System.Collections.Generic;
using UnityEngine;

namespace FrcRl
{
    /// <summary>
    /// Owns one field and steps everything on it in a fixed order. Positions are relative to this
    /// object, so several fields can run side by side during training.
    /// </summary>
    public class Field : MonoBehaviour
    {
        [Tooltip("Seed for shot error, so runs can be repeated")]
        [SerializeField] int seed = 1;

        readonly List<Cargo> cargo = new List<Cargo>();
        readonly List<Robot> robots = new List<Robot>();
        readonly List<Vector3> cargoStarts = new List<Vector3>();
        readonly int[] scores = new int[2];
        System.Random random;

        public Hub Hub { get; private set; }
        public IReadOnlyList<Cargo> Cargo => cargo;
        public IReadOnlyList<Robot> Robots => robots;
        public int Score(Alliance alliance) => scores[(int)alliance];
        public event Action<Cargo, Goal> CargoScored;

        void Awake()
        {
            random = new System.Random(seed);
            Hub = GetComponentInChildren<Hub>();
            GetComponentsInChildren(cargo);
            foreach (Cargo c in cargo) cargoStarts.Add(transform.InverseTransformPoint(c.transform.position));
            foreach (Robot r in GetComponentsInChildren<Robot>()) AddRobot(r);
        }

        public void AddRobot(Robot robot)
        {
            robots.Add(robot);
            robot.JoinField(this);
        }

        public void Seed(int value) => random = new System.Random(value);

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            foreach (Robot r in robots) r.Step(dt);

            foreach (Cargo c in cargo)
            {
                if (c.State != CargoState.Free) continue;
                if (Hub.CheckScored(c.PreviousPosition, c.Body.position, out Goal goal))
                {
                    // Milestone 1 keeps scored balls in the hub. Milestone 2 sends them back out of the exits.
                    scores[(int)c.Alliance] += FieldSpec.Points(goal);
                    c.HoldInHub(Hub.transform.position);
                    CargoScored?.Invoke(c, goal);
                    continue;
                }
                c.Step(dt, transform.position.y);
            }
        }

        public void ResetField()
        {
            scores[0] = scores[1] = 0;
            foreach (Robot r in robots) r.ResetRobot();
            for (int i = 0; i < cargo.Count; i++)
                cargo[i].Release(transform.TransformPoint(cargoStarts[i]), Vector3.zero);
        }

        /// <summary>Random number from a normal distribution with mean 0 and standard deviation 1.</summary>
        public float Gaussian()
        {
            double u = 1.0 - random.NextDouble();
            double v = random.NextDouble();
            return (float)(Math.Sqrt(-2.0 * Math.Log(u)) * Math.Cos(2.0 * Math.PI * v));
        }
    }
}
