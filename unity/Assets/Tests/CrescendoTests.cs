using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using C = FrcRl.CrescendoSpec;

namespace FrcRl.Tests
{
    /// <summary>The Crescendo field with one robot per alliance, moved only by the test.</summary>
    public class CrescendoTests : FieldTest
    {
        protected override string Scene => "Crescendo Match";

        Cargo Note(int i) => field.Cargo[i];

        /// <summary>Puts every note out of play, where the sources do not know of them.</summary>
        void ClearNotes()
        {
            field.Goals.Clear();
            foreach (Cargo c in field.Cargo) c.HoldInHub(Vector3.zero);
        }

        /// <summary>From a place in front of a speaker, turned to it. The angle is from straight ahead of it.</summary>
        void Stand(Robot robot, float distance, float angle)
        {
            float a = angle * Mathf.Deg2Rad, way = C.Out(robot.Alliance);
            Vector3 speaker = C.Point(robot.Alliance, C.HoodReach * 0.5f, 0f, C.SpeakerZ);
            Vector3 at = speaker + new Vector3(way * Mathf.Cos(a), 0f, Mathf.Sin(a)) * distance;
            robot.Teleport(at, Facing(speaker - at));
        }

        IEnumerator Shoot(Robot robot, Cargo note, ShooterAction how)
        {
            robot.Load(note);
            yield return Seconds(0.6f);
            robot.Command = new RobotCommand { shooter = how };
            yield return Steps(2);
            robot.Command = default;
        }

        IEnumerator IntoAmp(Robot robot, Cargo note)
        {
            robot.Teleport(C.Point(robot.Alliance, C.AmpFromWall, 0f, FieldSpec.HalfWidth - robot.Spec.HalfWidthWithBumpers - 0.04f), Facing(Vector3.forward));
            yield return Shoot(robot, note, ShooterAction.ShootLower);
            yield return Seconds(1f);
        }

        [UnityTest]
        public IEnumerator TwoNotesInTheAmpTurnTheSpeakerUp()
        {
            ClearNotes();
            foreach (Robot robot in new[] { blue, red })
            {
                Alliance side = robot.Alliance;
                var worth = new List<int>();
                void Note(Cargo c, Goal g) => worth.Add(c.Worth);
                field.CargoScored += Note;
                yield return IntoAmp(robot, this.Note(0));
                Assert.That(field.Speakers.AmplifierOf(side).banked, Is.EqualTo(1));
                Assert.That(field.Speakers.IsLoud(side), Is.False);
                yield return IntoAmp(robot, this.Note(1));
                Assert.That(field.Speakers.IsLoud(side), Is.True, "no button to press");
                for (int i = 2; i < 7; i++)
                {
                    Stand(robot, 1.7f, 0f);
                    yield return Shoot(robot, this.Note(i), ShooterAction.ShootUpper);
                    yield return Seconds(0.5f);
                }
                Assert.That(worth, Is.EqualTo(new[] { 1, 1, 5, 5, 5, 5, 2 }), $"{side}: two in the amp, then four loud notes");
                Assert.That(field.Match.CargoPoints(side), Is.EqualTo(24));
                Assert.That(robot.CargoPoints, Is.EqualTo(24), "the leaderboard counts them too");

                // Without anyone shooting, it goes quiet again by itself.
                yield return IntoAmp(robot, this.Note(7));
                yield return IntoAmp(robot, this.Note(8));
                Assert.That(field.Speakers.IsLoud(side), Is.True);
                yield return Seconds(C.LoudTime);
                Assert.That(field.Speakers.IsLoud(side), Is.False);
                field.CargoScored -= Note;
                field.ResetField();
                ClearNotes();
            }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator ShotsGoInFromWhereTheyShould()
        {
            ClearNotes();
            int goals = 0;
            field.CargoScored += (_, goal) => { if (goal == Goal.Upper) goals++; };
            var report = new List<string>();
            var share = new Dictionary<float, float>();
            foreach (float distance in new[] { 1.4f, 2f, 2.6f, 3.2f, 4.2f, 5.5f })
            {
                field.ResetField(); // or the match would be over before the last shot
                ClearNotes();
                goals = 0;
                int shots = 0;
                foreach (float angle in new[] { -45f, -20f, 0f, 20f, 45f })
                    for (int k = 0; k < 6; k++)
                    {
                        Robot robot = k % 2 == 0 ? blue : red;
                        Stand(robot, distance, angle);
                        yield return Shoot(robot, Note(0), ShooterAction.ShootUpper);
                        yield return Seconds(1f);
                        shots++;
                        field.Goals.Clear();
                        Note(0).HoldInHub(Vector3.zero);
                    }
                share[distance] = goals / (float)shots;
                report.Add($"{distance:0.0} m {100f * goals / shots:0}%");
            }
            Debug.Log("RESULT speaker shots that go in: " + string.Join(", ", report));
            Assert.That(share[1.4f], Is.GreaterThan(0.9f));
            Assert.That(share[2f], Is.GreaterThan(0.9f));
            Assert.That(share[2.6f], Is.GreaterThan(0.75f));
            Assert.That(share[5.5f], Is.LessThan(share[2f] - 0.2f), "distance should matter");
        }

        [UnityTest]
        public IEnumerator ScoredNotesComeOutOfTheSourceForWhoeverWantsThem()
        {
            ClearNotes();
            Stand(blue, 1.7f, 0f);
            yield return Shoot(blue, Note(0), ShooterAction.ShootUpper);
            yield return Seconds(1f);
            Assert.That(Note(0).State, Is.EqualTo(CargoState.InHub));
            Assert.That(field.Match.CargoPoints(Alliance.Blue), Is.EqualTo(2));

            // Blue's source is at red's end. A robot at the chute with its intake running gets the note straight away.
            Vector3 toChute = -C.SourceOut(Alliance.Blue);
            blue.Teleport(C.Source(Alliance.Blue) - toChute * (blue.Spec.HalfWidthWithBumpers + 0.15f), Facing(toChute));
            blue.Command = new RobotCommand { intake = true };
            yield return Seconds(4.5f);
            Assert.That(blue.Held, Has.Count.EqualTo(1));
            Assert.That(Note(0).transform.position.x, Is.GreaterThan(5f));

            // With few notes about, the sources throw them out by themselves, and they come to rest on the floor.
            blue.Command = default;
            for (int i = 1; i < 5; i++) field.Speakers.SendToSource(Note(i), (Alliance)(i % 2), 0f);
            blue.Teleport(Vector3.zero, Quaternion.identity);
            yield return Seconds(9f, CheckBounds);
            Cargo[] loose = field.Cargo.Where(c => c.State == CargoState.Free).ToArray();
            Assert.That(loose, Has.Length.EqualTo(4));
            foreach (Cargo c in loose)
            {
                Assert.That(c.Body.position.y, Is.LessThan(0.05f));
                Assert.That(Vector3.Angle(c.transform.up, Vector3.up), Is.LessThan(2f), "lying flat");
                Assert.That(c.Body.linearVelocity.magnitude, Is.LessThan(0.05f));
            }
        }

        /// <summary>Only the alliance whose source put a note out may pick it up. Once it has, the note is anybody's again.</summary>
        [UnityTest]
        public IEnumerator NotesFromASourceAreKeptForThatAlliance()
        {
            foreach (var (owner, thief) in new[] { (blue, red), (red, blue) })
            {
                field.ResetField();
                ClearNotes();
                owner.Teleport(new Vector3(0f, 0f, 3f), Quaternion.identity);
                thief.Teleport(new Vector3(0f, 0f, 1f), Quaternion.identity);
                field.Speakers.SendToSource(Note(0), owner.Alliance, 0f);
                yield return Seconds(4f);
                Assert.That(Note(0).State, Is.EqualTo(CargoState.Free), "it should be out, with nobody there");
                Assert.That(Note(0).KeptFor, Is.EqualTo(owner.Alliance));

                IEnumerator Fetch(Robot robot)
                {
                    Vector3 note = Note(0).Body.position, way = Vector3.ProjectOnPlane(-note, Vector3.up).normalized;
                    robot.Teleport(note + way * 1.3f - Vector3.up * note.y, Facing(-way));
                    robot.Command = new RobotCommand { intake = true, velocity = new Vector2(-way.x, -way.z) };
                    yield return Seconds(1f);
                    robot.Command = default;
                }
                yield return Fetch(thief);
                Assert.That(thief.Held, Is.Empty, $"{thief.Alliance} may not have it");
                thief.Teleport(new Vector3(0f, 0f, 1f), Quaternion.identity);
                yield return Fetch(owner);
                Assert.That(owner.Held.SingleOrDefault(), Is.EqualTo(Note(0)));
                Assert.That(Note(0).KeptFor, Is.Null);

                owner.Teleport(new Vector3(0f, 0f, 3f), Facing(Vector3.back));
                yield return Seconds(0.2f);
                owner.Command = new RobotCommand { shooter = ShooterAction.Eject };
                yield return Seconds(1f);
                owner.Command = default;
                owner.Teleport(new Vector3(3f, 0f, 3f), Quaternion.identity);
                yield return Fetch(thief);
                Assert.That(thief.Held.SingleOrDefault(), Is.EqualTo(Note(0)), "a dropped note is anybody's");
            }
        }

        /// <summary>Notes only run in a circle within an alliance, so one that keeps losing them has to get some back.</summary>
        [UnityTest]
        public IEnumerator NoAllianceRunsOutOfNotes()
        {
            ClearNotes();
            for (int i = 0; i < 6; i++) field.Speakers.SendToSource(Note(i), i < 5 ? Alliance.Blue : Alliance.Red, 60f);
            Assert.That(field.Speakers.Supplied(Alliance.Blue, field), Is.EqualTo(Alliance.Red));
            Assert.That(field.Speakers.Supplied(Alliance.Red, field), Is.EqualTo(Alliance.Red));
            for (int i = 6; i < 9; i++) field.Speakers.SendToSource(Note(i), Alliance.Red, 60f);
            Assert.That(field.Speakers.Supplied(Alliance.Blue, field), Is.EqualTo(Alliance.Blue));
            field.RemoveRobot(red);
            ClearNotes();
            Assert.That(field.Speakers.Supplied(Alliance.Red, field), Is.EqualTo(Alliance.Blue), "nobody would fetch it there");
            yield return null;
        }

        [UnityTest]
        public IEnumerator ANoteBelongsToWhoeverHasIt()
        {
            ClearNotes();
            foreach (Robot robot in new[] { red, blue })
            {
                robot.Teleport(new Vector3(0f, 0f, -2f), Quaternion.identity);
                Note(0).Release(new Vector3(0f, 0.03f, -1f), Vector3.zero);
                robot.Command = new RobotCommand { intake = true, velocity = new Vector2(0f, 1f) };
                yield return Seconds(1f);
                Assert.That(robot.Held.SingleOrDefault(), Is.EqualTo(Note(0)));
                Assert.That(Note(0).Alliance, Is.EqualTo(robot.Alliance));
                Assert.That(robot.Spec.capacity, Is.EqualTo(1));
                robot.Command = new RobotCommand { shooter = ShooterAction.Eject };
                yield return Seconds(0.8f);
                Assert.That(robot.Held, Is.Empty);
                robot.Command = default;
                robot.Teleport(new Vector3(0f, 0f, 3f), Quaternion.identity);
            }
        }

        /// <summary>Robots are low enough to drive under both stages, between the legs.</summary>
        [UnityTest]
        public IEnumerator RobotsDriveUnderTheStage()
        {
            ClearNotes();
            foreach (Alliance side in new[] { Alliance.Blue, Alliance.Red })
            {
                Vector3 middle = C.Point(side, C.StageFromWall, 0f, 0f);
                Assert.That(field.Map.IsFree(middle), Is.True);
                Vector3 way = new Vector3(C.Out(side) * Mathf.Cos(120f * Mathf.Deg2Rad), 0f, Mathf.Sin(120f * Mathf.Deg2Rad)); // in between two legs, out through the opposite chain
                blue.Teleport(middle + way * 2.6f, Facing(-way));
                blue.Command = Go(-way.x * 3f, -way.z * 3f);
                yield return Seconds(1.2f);
                Assert.That(Vector3.Dot(blue.Body.position - middle, way), Is.LessThan(0.2f), "it should pass under the middle");
                blue.Command = default;
            }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator ThreeRobotsClimbTheThreeChains()
        {
            ClearNotes();
            foreach (Robot first in new[] { blue, red })
            {
                Robot[] team = { first, AddRobot(first.Alliance, new Vector3(0f, 0f, 3f), Vector3.right), AddRobot(first.Alliance, new Vector3(0f, 0f, -3f), Vector3.right) };
                yield return Steps(2);
                ClimbSite stage = first.Climber.Site;
                for (int i = 0; i < 3; i++) team[i].Teleport(stage.Middle + FieldSpec.Direction(70f + 120f * i) * 1.7f, Facing(FieldSpec.Direction(30f * i)));
                foreach (Robot r in team) r.Command = new RobotCommand { climb = ClimbCommand.Up };
                yield return Steps(5);
                Assert.That(team.All(r => r.Climber.State == ClimbState.Idle), "not before the endgame");
                field.Match.SkipTo(29f);
                float worst = 0f;
                yield return Seconds(14f, () => { foreach (Robot r in team) if (r.Climber.State != ClimbState.Hanging) worst = 29f - field.Match.TimeLeft; });
                Debug.Log($"RESULT three chains: all {first.Alliance} robots up after {worst:0.0} s");
                foreach (Robot r in team)
                {
                    Assert.That(r.Climber.Rung, Is.EqualTo(Rung.Chain));
                    Assert.That(r.Body.position.y, Is.EqualTo(C.ChainGrip - stage.HookHeight).Within(0.01f));
                }
                Assert.That(team.Select(r => r.Climber.Lane), Is.Unique);
                for (int i = 0; i < 3; i++)
                    for (int k = i + 1; k < 3; k++)
                        Assert.That(Vector3.Distance(team[i].Body.position, team[k].Body.position), Is.GreaterThan(1.2f), "nobody hangs inside a partner");
                Assert.That(field.Match.HangPoints(first.Alliance), Is.EqualTo(9));
                Assert.That(first.Climber.CanClimb(ClimbCommand.Up), Is.False, "there is nothing higher");
                foreach (Robot r in team.Skip(1)) field.RemoveRobot(r);
                field.ResetField();
                ClearNotes();
            }
        }

        /// <summary>From anywhere around the stage, a robot that holds the button ends up on a chain.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator ClimbingWorksFromAllAround()
        {
            ClearNotes();
            var random = new System.Random(8);
            float worst = 0f;
            for (int k = 0; k < 24; k++)
            {
                field.ResetField();
                ClearNotes();
                field.Match.SkipTo(30f);
                Robot robot = k % 2 == 0 ? blue : red;
                Vector3 at;
                do at = robot.Climber.Site.Middle + FieldSpec.Direction(360f * (float)random.NextDouble()) * Mathf.Lerp(0f, C.StageRadius - 0.05f, (float)random.NextDouble());
                while (!field.Map.IsFree(at));
                robot.Teleport(at, Quaternion.Euler(0f, 360f * (float)random.NextDouble(), 0f));
                robot.Climber.SkillChecks = k % 4 == 3;
                robot.Command = new RobotCommand { climb = ClimbCommand.Up };
                float took = 0f;
                yield return Seconds(12f, () => { if (robot.Climber.State != ClimbState.Hanging) took = 30f - field.Match.TimeLeft; });
                Assert.That(robot.Climber.Rung, Is.EqualTo(Rung.Chain), $"try {k} from {at - robot.Climber.Site.Middle} got stuck at {robot.Body.position}");
                if (k % 4 == 3) Assert.That(robot.Climber.Check.count, Is.GreaterThan(0), "a chain takes long enough for a skill check");
                else worst = Mathf.Max(worst, took);
                robot.Climber.SkillChecks = false;
            }
            Debug.Log($"RESULT chain climbs take at most {worst:0.0} s from beside the stage");
            Assert.That(worst, Is.LessThan(8f));
        }

        [UnityTest]
        public IEnumerator NobodyIsCalledForFouls()
        {
            ClearNotes();
            int calls = 0;
            field.Match.FoulCalled += (_, __, ___) => calls++;
            red.Teleport(C.Point(Alliance.Blue, 3f, 0f, 1.5f), Facing(Vector3.left));
            blue.Teleport(C.Point(Alliance.Blue, 1.9f, 0f, 1.5f), Facing(Vector3.right));
            red.Command = Go(-4f, 0f);
            yield return Seconds(8f);
            Assert.That(calls, Is.Zero);
        }
    }

    /// <summary>Whole Crescendo matches between scripted robots.</summary>
    public class CrescendoMatchTests : ScriptedMatch
    {
        protected override string Scene => "Crescendo Match";

        [UnityTest]
        public IEnumerator RandomStartsAreLegalAndVaried()
        {
            var seen = new HashSet<string>();
            for (int seed = 0; seed < 60; seed++)
            {
                field.Seed(seed);
                field.ResetField();
                seen.Add(string.Join(" ", field.Robots.Select(r => r.Body.position.ToString("0.00"))));
                foreach (Robot r in field.Robots)
                {
                    Assert.That(r.Body.position.x * (r.Alliance == Alliance.Blue ? -1f : 1f), Is.GreaterThan(1.4f), "own half");
                    Assert.That(r.Held.Count, Is.EqualTo(1));
                    foreach (Robot other in field.Robots)
                        if (other != r) Assert.That(Vector3.Distance(r.Body.position, other.Body.position), Is.GreaterThan(1.35f));
                }
                Assert.That(field.Cargo.Count(c => c.State == CargoState.InHub), Is.EqualTo(4), "two in each source");
                foreach (Cargo c in field.Cargo.Where(c => c.State == CargoState.Free))
                    Assert.That(field.Robots.All(r => !r.IsWithin(c.Body.position, 0.1f)), $"seed {seed}: {c.name} starts inside a robot");
            }
            Assert.That(seen, Has.Count.EqualTo(60));
            yield return null;
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator FullMatch([Values(1, 2, 3, 4, 5, 6, 7, 8)] int seed)
        {
            SetRoles(Alliance.Blue, BotRole.Scorer, BotRole.Scorer, BotRole.Scorer);
            SetRoles(Alliance.Red, BotRole.Scorer, BotRole.Scorer, seed % 2 == 0 ? BotRole.Defender : BotRole.Scorer);
            var worth = new Dictionary<int, int> { [1] = 0, [2] = 0, [5] = 0 };
            var shots = new int[2];
            field.CargoScored += (c, _) => worth[c.Worth]++;
            foreach (Robot r in field.Robots) r.Shot += (_, __) => shots[0]++;
            var match = new Report();
            int trips = 0;
            var end = new Dictionary<Robot, float>();
            IEnumerator play = Play(seed, match);
            while (play.MoveNext())
            {
                yield return play.Current;
                foreach (Robot r in field.Robots)
                {
                    float x = r.Body.position.x;
                    if (Mathf.Abs(x) < 1f) continue;
                    if (end.TryGetValue(r, out float before) && before * x < 0f) trips++;
                    end[r] = x;
                }
            }
            Debug.Log($"RESULT crescendo {seed}: blue {match.blue} ({match.blueCargo} notes {match.blueHang} hang) red {match.red} ({match.redCargo} notes {match.redHang} hang), "
                + $"{worth[1]} amp, {worth[2]} speaker, {worth[5]} loud of {shots[0]} shots, {trips / 6f:0.0} times across per robot, longest stall {match.longestStall:0.0} s{match.stalls}");
            Assert.That(trips / 6f, Is.GreaterThan(12f), "robots should run from the source to the speaker and back");
            Assert.That(match.blueCargo, Is.GreaterThan(30));
            Assert.That(match.redCargo, Is.GreaterThan(20));
            Assert.That(match.blueHang + match.redHang, Is.GreaterThanOrEqualTo(12));
            Assert.That(match.longestStall, Is.LessThan(4f), match.stalls);
            Assert.That(match.blueGave + match.redGave, Is.Zero);
            Assert.That(worth[5], Is.GreaterThan(0));
            Assert.That(worth.Values.Sum(), Is.GreaterThan(0.7f * shots[0]), "most shots should go in");
        }

        /// <summary>A person may climb as soon as it is allowed. The scripted robots have to find their way around that robot.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator SomebodyWhoClimbsEarlyIsNotInTheWay([Values(0, 1, 2)] int lane)
        {
            SetRoles(Alliance.Blue, BotRole.Scorer, BotRole.Scorer, BotRole.Scorer);
            SetRoles(Alliance.Red, BotRole.Scorer, BotRole.Scorer, BotRole.Scorer);
            Robot early = Side(Alliance.Blue).First();
            string hangs = "", stalls = "";
            float longest = 0f;
            int points = 0;
            var stage = (ChainStage)early.Climber.Site;
            Vector3 spot = stage.Middle + stage.Way(lane) * 1.5f;
            for (int count = 0, seed = 20; count < 5; count++)
            {
                early.Driver.enabled = false;
                early.Command = default;
                do // until nobody starts where the early robot goes
                {
                    field.Seed(++seed);
                    field.ResetField();
                } while (field.Robots.Any(r => r != early && Vector3.Distance(r.Body.position, spot) < 1.35f));
                var match = new Report();
                IEnumerator play = Play(seed, match);
                bool began = false;
                while (play.MoveNext())
                {
                    if (!began)
                    {
                        began = true;
                        field.Match.SkipTo(36f);
                        early.Teleport(spot, Facing(stage.Way(lane)));
                    }
                    Vector3 back = (spot - early.Body.position) * 4f; // stays there even if somebody bumps into it
                    early.Command = new RobotCommand { climb = ClimbCommand.Up, velocity = new Vector2(back.x, back.z) };
                    yield return play.Current;
                }
                hangs += $" {match.blueHang}+{match.redHang}";
                points += match.blueHang + match.redHang;
                stalls += match.stalls;
                longest = Mathf.Max(longest, match.longestStall);
                Assert.That(early.Climber.Rung, Is.EqualTo(Rung.Chain));
            }
            Debug.Log($"RESULT early climber on chain {lane}: hang points{hangs}, longest stall {longest:0.0} s{stalls}");
            Assert.That(points, Is.GreaterThanOrEqualTo(5 * 18 - 3), "about 1 in 1000 robots gets home too late in the traffic, but not more");
            Assert.That(longest, Is.LessThan(4f), stalls);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator OneRobotAloneScoresAndClimbs()
        {
            Keep(1, 0);
            SetRoles(Alliance.Blue, BotRole.Scorer);
            var notes = new List<int>();
            int hangs = 0;
            for (int seed = 1; seed <= 4; seed++)
            {
                var r = new Report();
                yield return Play(seed, r);
                notes.Add(r.blueCargo);
                if (r.blueHang == 3) hangs++;
                Assert.That(r.longestStall, Is.LessThan(3f), r.stalls);
            }
            Debug.Log($"RESULT one Crescendo robot: {string.Join(" ", notes)} points from notes, {hangs} of 4 climbs");
            Assert.That(notes.Average(), Is.GreaterThan(20));
            Assert.That(hangs, Is.EqualTo(4));
        }
    }
}
