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
                if (r.Climber.OffFloor) continue;
                if (Mathf.Abs(p.y) > 0.01f || Vector3.Angle(r.Body.rotation * Vector3.up, Vector3.up) > 0.5f)
                    Assert.Fail($"{r.name} is not level on the floor: {p}, {r.Body.rotation.eulerAngles}");
            }
        }

        string Perched() => string.Join("; ", field.Cargo
            .Where(c => c.State == CargoState.Free && c.Body.position.y > 0.22f)
            .Select(c => $"{c.name} at {c.Body.position.ToString("0.00")} moving {c.Body.linearVelocity.magnitude:0.00}"));

        [UnityTest]
        [Timeout(300000)]
        public IEnumerator RandomThreeOnThreeMatchKeepsEverythingInPlay([Values(1, 2, 3, 4)] int seed)
        {
            random = new System.Random(seed);
            for (int i = 0; i < 2; i++)
            {
                AddRobot(Alliance.Blue, new Vector3(-6f, 0f, 1f - 2f * i), Vector3.right);
                AddRobot(Alliance.Red, new Vector3(6f, 0f, 1f - 2f * i), Vector3.left);
            }
            int scored = 0, fouls = 0, climbs = 0, balls;
            field.CargoScored += (ball, goal) => scored++;
            field.Match.FoulCalled += (to, points, why) => fouls++;
            var plans = field.Robots.Select(r => (RobotCommand)default).ToArray();
            while (field.Match.Phase != MatchPhase.Finished)
            {
                for (int i = 0; i < plans.Length; i++)
                {
                    Robot r = field.Robots[i];
                    Vector3 here = r.Body.position;
                    RobotCommand c = Go(Range(-5f, 5f), Range(-5f, 5f), Range(-6f, 6f));
                    c.intake = random.NextDouble() < 0.8;
                    if (r.Held.Count > 0 && random.NextDouble() < 0.5) // some aimed shots, so the hub gets used
                    {
                        r.Teleport(here, Facing(-here));
                        c = new RobotCommand { shooter = random.Next(3) == 0 ? ShooterAction.ShootLower : ShooterAction.ShootUpper };
                    }
                    else if (random.NextDouble() < 0.1) c.shooter = ShooterAction.Eject;
                    if (field.Match.IsEndgame && random.NextDouble() < 0.7)
                    {
                        Vector3 toHangar = InHangar(r.Alliance, 1.6f, 2f) - here;
                        c = Go(toHangar.x * 3f, toHangar.z * 3f);
                        c.climb = random.Next(4) == 0 ? ClimbCommand.Low : ClimbCommand.Up;
                    }
                    if (!r.Climber.OffFloor) r.Command = c;
                }
                yield return Seconds(0.5f, CheckBounds);
            }
            climbs = field.Robots.Count(r => r.Climber.Rung != Rung.None);
            yield return Seconds(25f, CheckBounds);
            balls = field.Cargo.Count(c => c.State == CargoState.Free) + field.Robots.Sum(r => r.Held.Count);
            Debug.Log($"RESULT 3v3 seed {seed}: blue {field.Match.Total(Alliance.Blue)} red {field.Match.Total(Alliance.Red)}, {scored} goals, {fouls} fouls, {climbs} hanging, deepest hit {deepest:0.00} m, stuck '{Perched()}'");
            Assert.That(balls, Is.EqualTo(22), "every ball is loose or held");
            Assert.That(field.Hub.Count, Is.Zero);
            Assert.That(scored, Is.GreaterThan(5), "the hub should have been used");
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
