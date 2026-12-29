using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FrcRl.Tests
{
    /// <summary>Plays matches between scripted robots and gathers what happened.</summary>
    public abstract class ScriptedMatch : FieldTest
    {
        protected override bool KeepScripts => true;

        protected IEnumerable<Robot> Side(Alliance a) => field.Robots.Where(r => r.Alliance == a);

        protected void Keep(int blues, int reds)
        {
            foreach (Robot r in Side(Alliance.Blue).Skip(blues).Concat(Side(Alliance.Red).Skip(reds)).ToArray()) field.RemoveRobot(r);
        }

        protected void SetRoles(Alliance side, params BotRole[] roles)
        {
            int i = 0;
            foreach (Robot r in Side(side)) r.Driver.Role = roles[i++];
        }

        /// <summary>Plays one match and gathers what happened.</summary>
        protected class Report
        {
            public int blue, red, blueCargo, redCargo, blueHang, redHang, blueGave, redGave;
            public float longestStall;
            public string rungs = "", stalls = "", fouls = "";
        }

        protected IEnumerator Play(int seed, Report report)
        {
            field.Seed(seed);
            field.ResetField();
            System.Action<Alliance, int, string> note = (to, points, why) => report.fouls += $" {to}+{points} {why} at {field.Match.TimeLeft:0};";
            field.Match.FoulCalled += note;
            var from = field.Robots.ToDictionary(r => r, r => r.Body.position);
            var since = field.Robots.ToDictionary(r => r, r => 0f);
            var worst = field.Robots.ToDictionary(r => r, r => 0f);
            var where = new Dictionary<Robot, string>();
            while (field.Match.Phase != MatchPhase.Finished)
            {
                yield return new WaitForFixedUpdate();
                CheckBounds();
                foreach (Robot r in field.Robots)
                {
                    // A stall is wanting to drive but going nowhere, other than while shoving an opponent.
                    bool stalled = r.DriveRequest.magnitude > 1f && !r.Touching.Any(o => o.Alliance != r.Alliance)
                        && Vector3.Distance(r.Body.position, from[r]) < 0.3f;
                    if (!stalled) { from[r] = r.Body.position; since[r] = 0f; }
                    else since[r] += Time.fixedDeltaTime;
                    if (since[r] <= worst[r]) continue;
                    worst[r] = since[r];
                    if (since[r] > 2f) where[r] = $" {r.name} {since[r]:0.0}s {r.Driver.Activity} at {r.Body.position.x:0.0},{r.Body.position.z:0.0} wanting {r.DriveRequest.x:0.0},{r.DriveRequest.z:0.0} heading {r.Body.rotation.eulerAngles.y:0} touching [{string.Join("+", r.Touching.Select(o => o.name))}] t{field.Match.TimeLeft:0}";
                }
            }
            field.Match.FoulCalled -= note;
            Match m = field.Match;
            report.blue = m.Total(Alliance.Blue); report.red = m.Total(Alliance.Red);
            report.blueCargo = m.CargoPoints(Alliance.Blue); report.redCargo = m.CargoPoints(Alliance.Red);
            report.blueHang = m.HangPoints(Alliance.Blue); report.redHang = m.HangPoints(Alliance.Red);
            report.redGave = m.FoulPoints(Alliance.Blue); report.blueGave = m.FoulPoints(Alliance.Red);
            report.longestStall = worst.Values.Max();
            report.stalls = string.Concat(where.Values);
            foreach (Robot r in field.Robots) report.rungs += r.Climber.Rung == Rung.None ? "-" : r.Climber.Rung.ToString().Substring(0, 1);
            int balls = field.Cargo.Count(c => c.State == CargoState.Free) + field.Robots.Sum(r => r.Held.Count) + (field.Hub ? field.Hub.Count : field.Cargo.Count(c => c.State == CargoState.InHub));
            Assert.That(balls, Is.EqualTo(field.Cargo.Count));
        }
    }

    /// <summary>Random starts, path finding, and what one or two scripted robots can do.</summary>
    public class ScriptedTests : ScriptedMatch
    {
        string Layout() => string.Join(" ", field.Robots.Select(r => r.Body.position.ToString("0.00") + r.Held.Count))
            + string.Join(" ", field.Cargo.Select(c => c.transform.position.ToString("0.00")));

        [UnityTest]
        public IEnumerator RandomStartsAreLegalVariedAndRepeatable()
        {
            var seen = new HashSet<string>();
            for (int seed = 0; seed < 60; seed++)
            {
                field.Seed(seed);
                field.ResetField();
                seen.Add(Layout());
                foreach (Robot r in field.Robots)
                {
                    Assert.That(r.Body.position.x * (r.Alliance == Alliance.Blue ? -1f : 1f), Is.GreaterThan(1.4f), "own half");
                    Assert.That(r.Held.All(c => c.Alliance == r.Alliance) && r.Held.Count <= 2);
                    foreach (Robot other in field.Robots)
                        if (other != r) Assert.That(Vector3.Distance(r.Body.position, other.Body.position), Is.GreaterThan(1.35f));
                }
                var loose = field.Cargo.Where(c => c.State == CargoState.Free).ToList();
                Assert.That(loose.Count + field.Robots.Sum(r => r.Held.Count), Is.EqualTo(22));
                foreach (Cargo c in loose)
                    Assert.That(field.Robots.All(r => !r.IsWithin(c.Body.position, 0.1f)), $"seed {seed}: {c.name} starts inside a robot");
            }
            Assert.That(seen, Has.Count.EqualTo(60));
            field.Seed(5);
            field.ResetField();
            Assert.That(seen.Contains(Layout()), "the same seed should give the same layout");
            yield return null;
        }

        [UnityTest]
        public IEnumerator PathsReachEveryCorner()
        {
            NavGrid map = field.Map;
            Assert.That(map.IsFree(Vector3.zero), Is.False, "hub");
            Assert.That(map.IsFree(InHangar(Alliance.Blue, FieldSpec.HangarDepth - 0.15f, 0.15f)), Is.False, "truss leg");
            Assert.That(map.IsFree(InHangar(Alliance.Red, 1.5f, FieldSpec.HangarWidth * 0.5f)), Is.True, "inside a hangar");
            var random = new System.Random(4);
            var free = new List<Vector3>();
            while (free.Count < 150)
            {
                var p = new Vector3(Mathf.Lerp(-8.1f, 8.1f, (float)random.NextDouble()), 0f, Mathf.Lerp(-4f, 4f, (float)random.NextDouble()));
                if (map.IsFree(p)) free.Add(p);
            }
            float worst = 0f;
            for (int i = 1; i < free.Count; i++)
            {
                Vector3 at = free[i - 1], goal = free[i];
                float planned = map.Distance(at, goal), walked = 0f;
                for (int hop = 0; hop < 60 && at != goal; hop++)
                {
                    Vector3 next = map.Next(at, goal);
                    Assert.That(map.IsClear(at, next), $"from {at} to {next}");
                    walked += Vector3.Distance(at, next);
                    at = next;
                }
                Assert.That(at, Is.EqualTo(goal), "should arrive");
                worst = Mathf.Max(worst, walked / planned);
            }
            Assert.That(worst, Is.LessThan(1.35f));

            Vector3 inTheirs = InHangar(Alliance.Red, 1.5f, FieldSpec.HangarWidth * 0.5f);
            Assert.That(field.MapAvoiding(Alliance.Red).IsFree(inTheirs), Is.False, "off limits near the end");
            Assert.That(field.MapAvoiding(Alliance.Blue).IsFree(inTheirs), Is.True);
            yield return null;
        }

        [UnityTest]
        [Timeout(300000)]
        public IEnumerator OneScorerCyclesAndHangs()
        {
            Keep(1, 0);
            var cargo = new List<int>();
            string rungs = "";
            for (int seed = 1; seed <= 6; seed++)
            {
                var r = new Report();
                yield return Play(seed, r);
                cargo.Add(r.blueCargo);
                rungs += r.rungs;
                Assert.That(r.longestStall, Is.LessThan(3f), r.stalls);
                Assert.That(r.redCargo, Is.Zero, "should never score for the other side");
            }
            Debug.Log($"RESULT one scorer: cargo points {string.Join(" ", cargo)}, rungs {rungs}");
            Assert.That(cargo.Average(), Is.GreaterThan(30));
            Assert.That(rungs, Is.EqualTo("TTTTTT"));
        }

        [UnityTest]
        [Timeout(300000)]
        public IEnumerator DefenseCostsTheOpponentPoints()
        {
            Keep(1, 1);
            float free = 0f, defended = 0f, fouls = 0f;
            const int matches = 6;
            for (int i = 0; i < 2 * matches; i++)
            {
                bool defend = i % 2 == 1;
                SetRoles(Alliance.Red, defend ? BotRole.Defender : BotRole.Scorer);
                var r = new Report();
                yield return Play(100 + i / 2, r);
                if (defend) { defended += r.blueCargo; fouls += r.redGave; }
                else free += r.blueCargo;
            }
            Debug.Log($"RESULT defense: a lone scorer averages {free / matches:0.0} cargo points beside another scorer, {defended / matches:0.0} against a defender who gives away {fouls / matches:0.0} in fouls");
            Assert.That(defended, Is.LessThan(free * 0.85f));
            Assert.That(fouls / matches, Is.LessThan(4f));
        }
    }

    /// <summary>Full three-on-three matches.</summary>
    public class ScriptedMatchTests : ScriptedMatch
    {
        [UnityTest]
        [Timeout(300000)]
        public IEnumerator FullMatch([Values(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12)] int seed)
        {
            // Blue has three scorers. Red has two scorers and a defender.
            var r = new Report();
            yield return Play(seed, r);
            Debug.Log($"RESULT match {seed}: blue {r.blue} ({r.blueCargo} cargo {r.blueHang} hang) red {r.red} ({r.redCargo} cargo {r.redHang} hang) rungs {r.rungs}, longest stall {r.longestStall:0.0} s{r.stalls}, fouls{r.fouls}");
            Assert.That(r.blueCargo, Is.GreaterThan(20));
            Assert.That(r.redCargo, Is.GreaterThan(20));
            Assert.That(r.longestStall, Is.LessThan(4f), r.stalls);
            Assert.That(r.blueGave + r.redGave, Is.LessThanOrEqualTo(12), r.fouls);
        }
    }
}
