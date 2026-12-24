using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FrcRl.Tests
{
    /// <summary>Random play, looking for cargo or robots that escape, get stuck or misbehave.</summary>
    public class StressTests : FieldTest
    {
        System.Random random;
        readonly int[] stepsOutside = new int[22];
        float deepest;

        float Range(float low, float high) => Mathf.Lerp(low, high, (float)random.NextDouble());

        void CheckBounds()
        {
            for (int i = 0; i < field.Cargo.Count; i++)
            {
                Cargo c = field.Cargo[i];
                Vector3 p = c.Body.position;
                float outside = Mathf.Max(Mathf.Abs(p.x) - FieldSpec.HalfLength, Mathf.Abs(p.z) - FieldSpec.HalfWidth, -p.y, p.y - 8f);
                bool isOut = c.State == CargoState.Free && !(outside <= 0f); // written this way so NaN counts as out
                stepsOutside[i] = isOut ? stepsOutside[i] + 1 : 0;
                deepest = Mathf.Max(deepest, isOut ? outside : 0f);
                // A hard hit can press the centre just past a surface, but it must come straight back.
                if (stepsOutside[i] > 3 || (isOut && !(outside < 0.2f))) Assert.Fail($"{c.name} left the field at {p}");
            }
            foreach (Robot r in field.Robots)
            {
                Vector3 p = r.Body.position;
                if (Mathf.Abs(p.x) > FieldSpec.HalfLength || Mathf.Abs(p.z) > FieldSpec.HalfWidth || new Vector2(p.x, p.z).magnitude < 1.2f)
                    Assert.Fail($"{r.name} is somewhere impossible: {p}");
                if (Mathf.Abs(p.y) > 0.01f || Vector3.Angle(r.Body.rotation * Vector3.up, Vector3.up) > 0.5f)
                    Assert.Fail($"{r.name} is not level on the floor: {p}, {r.Body.rotation.eulerAngles}");
            }
        }

        string Perched() => string.Join("; ", field.Cargo
            .Where(c => c.State == CargoState.Free && c.Body.position.y > 0.22f)
            .Select(c => $"{c.name} at {c.Body.position.ToString("0.00")} moving {c.Body.linearVelocity.magnitude:0.00}"));

        [UnityTest]
        [Timeout(300000)]
        public IEnumerator RandomDrivingKeepsEverythingInPlay([Values(1, 2, 3, 4)] int seed)
        {
            random = new System.Random(seed);
            int scored = 0;
            field.CargoScored += (ball, goal) => scored++;
            for (int i = 0; i < 240; i++) // two simulated minutes
            {
                foreach (Robot r in field.Robots)
                {
                    RobotCommand c = Go(Range(-5f, 5f), Range(-5f, 5f), Range(-6f, 6f));
                    c.intake = random.NextDouble() < 0.8;
                    c.shooter = (ShooterAction)(random.NextDouble() < 0.7 ? 0 : random.Next(1, 4));
                    r.Command = c;
                }
                yield return Seconds(0.5f, CheckBounds);
                foreach (Cargo c in field.Cargo) // stand-in for the hub exits, which arrive in Milestone 2
                    if (c.State == CargoState.InHub) c.Release(new Vector3(Range(-1f, 1f), 0.3f, random.Next(2) == 0 ? 3f : -3f), Vector3.zero);
            }
            foreach (Robot r in field.Robots) r.Command = default;
            yield return Seconds(20f, CheckBounds);
            Debug.Log($"RESULT random driving seed {seed}: {scored} lucky goals, deepest wall or floor hit {deepest:0.00} m, cargo perched: '{Perched()}'");
            Assert.That(field.Cargo.Count, Is.EqualTo(22));
            Assert.That(Perched(), Is.Empty);
        }

        [UnityTest]
        [Timeout(300000)]
        public IEnumerator CargoNeverComesToRestOffTheFloor()
        {
            random = new System.Random(7);
            string stuck = "";
            for (int round = 0; round < 25; round++)
            {
                foreach (Cargo c in field.Cargo)
                {
                    Vector3 p;
                    do p = new Vector3(Range(-8f, 8f), Range(3.2f, 5f), Range(-3.9f, 3.9f));
                    while (Mathf.Abs(p.x) / 1.93f + Mathf.Abs(p.z) / 2.115f > 5.9f && p.x * p.z > 0f); // outside the terminal corners
                    c.Release(p, new Vector3(Range(-3f, 3f), 0f, Range(-3f, 3f)));
                }
                yield return Seconds(25f, CheckBounds); // bouncing alone takes about 12 s to die down
                if (Perched() != "") stuck += $"[round {round}: {Perched()}] ";
            }
            Debug.Log($"RESULT rain: 550 drops, stuck: '{stuck}'");
            Assert.That(stuck, Is.Empty);
        }
    }
}
