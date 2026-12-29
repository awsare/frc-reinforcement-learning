using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FrcRl.Show;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace FrcRl.Tests
{
    /// <summary>Plays the game with a pretend controller, from the menu to the results.</summary>
    public class PlayTests
    {
        Gamepad pad;
        PlayGame game;
        Field field;
        InputSettings.EditorInputBehaviorInPlayMode editorBehavior;
        InputSettings.BackgroundBehavior background;

        [UnitySetUp]
        public IEnumerator Open()
        {
            editorBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
            background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            pad = InputSystem.AddDevice<Gamepad>();
            PlayOptions.Remember = false;
            PlayOptions.Game = Game.RapidReact;
            PlayOptions.Side = Alliance.Blue;
            PlayOptions.View = PlayView.Chase;
            PlayOptions.Talk = Talk.KeyMoments;
            PlayOptions.TeammateDefends = PlayOptions.OpponentDefends = false;
            Time.captureDeltaTime = Time.fixedDeltaTime;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Generated/Play.unity", new LoadSceneParameters(LoadSceneMode.Single));
            yield return Find();
        }

        [TearDown]
        public void Close()
        {
            InputSystem.RemoveDevice(pad);
            InputSystem.settings.editorInputBehaviorInPlayMode = editorBehavior;
            InputSystem.settings.backgroundBehavior = background;
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            PlayOptions.Remember = true;
            PlayOptions.Game = Game.RapidReact;
        }

        IEnumerator Find()
        {
            yield return null;
            yield return null;
            game = Object.FindAnyObjectByType<PlayGame>();
            field = Object.FindAnyObjectByType<Field>();
        }

        void Hold(Vector2 left = default, Vector2 right = default, float intake = 0f, float shoot = 0f, params GamepadButton[] buttons)
        {
            var s = new GamepadState { leftStick = left, rightStick = right, leftTrigger = intake, rightTrigger = shoot };
            foreach (GamepadButton b in buttons) s = s.WithButton(b);
            pad.MakeCurrent();
            InputSystem.QueueStateEvent(pad, s);
        }

        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        static IEnumerator Seconds(float s)
        {
            for (float until = Time.time + s; Time.time < until;) yield return null;
        }

        IEnumerator Press(GamepadButton b)
        {
            Hold(buttons: b);
            yield return Frames(3);
            Hold();
            yield return Frames(3);
        }

        /// <summary>From the main menu: picks a row, then starts with the first row of the setup menu.</summary>
        IEnumerator StartMatch(int row)
        {
            for (int i = 0; i < row; i++) yield return Press(GamepadButton.DpadDown);
            Assert.That(game.Menu.Selected, Is.EqualTo(1 + row), "the menu starts below the choice of game");
            yield return Press(GamepadButton.South);
            yield return Press(GamepadButton.South);
            yield return Reach(GameStage.Intro, true);
            for (int i = 0; i < 400 && game.Stage != GameStage.Playing; i++) yield return i % 20 < 3 ? Press(GamepadButton.South) : null; // skips the introductions
            Assert.That(game.Stage, Is.EqualTo(GameStage.Playing), "the countdown should end");
        }

        /// <summary>Waits for a stage. A new match reloads the scene, so everything is looked up again.</summary>
        IEnumerator Reach(GameStage stage, bool reload = false)
        {
            PlayGame old = game;
            for (float limit = Time.realtimeSinceStartup + 30f; Time.realtimeSinceStartup < limit;)
            {
                yield return null;
                if (reload && old != null) continue;
                if (reload && game == null) { yield return Find(); if (game == null) continue; }
                if (game.Menu != null && game.Stage == stage) yield break;
            }
            Assert.Fail($"never reached {stage}");
        }

        /// <summary>Picks the other game in the main menu, which loads its scene.</summary>
        IEnumerator ChangeGame(string title)
        {
            yield return Press(GamepadButton.DpadUp);
            yield return Press(GamepadButton.DpadRight);
            yield return Reach(GameStage.Menu, true);
            Assert.That(game.Menu.Title, Is.EqualTo(title));
            Assert.That(game.Menu.Selected, Is.Zero, "still on the choice of game");
            yield return Press(GamepadButton.DpadDown);
        }

        [UnityTest]
        public IEnumerator CrescendoPlaysFromTheMenuToTheResults()
        {
            yield return ChangeGame("CRESCENDO");
            yield return StartMatch(0);
            Assert.That(field.Game, Is.EqualTo(Game.Crescendo));
            Assert.That(field.Robots, Has.Count.EqualTo(6));
            Robot me = game.Player;
            Assert.That(field.Robots.Count(r => r.Driver.enabled), Is.EqualTo(5), "scripts drive everyone else");
            Assert.That(me.Driver.enabled, Is.False);
            yield return Seconds(12f);
            Assert.That(field.Match.CargoPoints(Alliance.Blue) + field.Match.CargoPoints(Alliance.Red), Is.GreaterThan(0));

            // Holding the climb button at the stage takes the robot up a chain, with a skill check on the way.
            field.Match.SkipTo(29f);
            foreach (Robot r in field.Robots.Where(r => r != me).ToArray()) field.RemoveRobot(r);

            // A note from the other alliance's source stays where it is, and the robot's card says why.
            foreach (Cargo c in field.Cargo) c.HoldInHub(Vector3.zero);
            me.SetHeld(null, null);
            me.Teleport(field.transform.position, Quaternion.identity);
            Cargo note = field.Cargo[0];
            note.Release(me.transform.position + new Vector3(0f, 0.05f, me.Spec.HalfWidthWithBumpers + 0.1f), Vector3.zero);
            note.KeptFor = Alliance.Red;
            bool Says(string words) => Object.FindObjectsByType<UIDocument>().Any(d => d.rootVisualElement.Query<Label>().ToList().Any(l => l.text == words));
            Hold(intake: 1f);
            yield return Seconds(0.5f);
            Assert.That(me.Held, Is.Empty);
            Assert.That(Says("That note is for red"), Is.True);
            note.KeptFor = null;
            yield return Seconds(0.5f);
            Assert.That(me.Held, Has.Count.EqualTo(1));
            Hold();
            me.Teleport(field.transform.TransformPoint(me.Climber.Site.Middle + Vector3.right * 1.5f), Quaternion.Euler(0f, 80f, 0f));
            bool check = false;
            for (float until = Time.time + 14f; Time.time < until && me.Climber.State != ClimbState.Hanging;)
            {
                SkillCheck c = me.Climber.Check;
                check |= c.showing;
                Hold(default, default, 0f, c.showing && c.needle > c.zone + 0.4f * SkillCheck.GoodZone ? 1f : 0f, GamepadButton.East);
                yield return null;
            }
            Hold();
            Assert.That(me.Climber.Rung, Is.EqualTo(Rung.Chain));
            Assert.That(check, Is.True, "people climb with skill checks");
            Assert.That(field.Match.HangPoints(Alliance.Blue), Is.EqualTo(3));
            field.Match.SkipTo(1f);
            yield return Reach(GameStage.Results);
            yield return Frames(30);
            yield return Press(GamepadButton.East);
            yield return Reach(GameStage.Menu, true);
            Assert.That(game.Menu.Title, Is.EqualTo("CRESCENDO"));
            yield return ChangeGame("RAPID REACT");
        }

        [UnityTest]
        public IEnumerator EveryCrescendoAnnouncementHasLines()
        {
            yield return ChangeGame("CRESCENDO");
            AnnouncerLines lines = Object.FindAnyObjectByType<Announcer>().Lines;
            if (!lines.Has("welcome")) Assert.Ignore("The announcer has not been recorded for Crescendo");
            Assert.That(lines.All.Where(l => l.clip == null).Select(l => l.text), Is.Empty);
            foreach (string word in new[] { "hub", "hangar", "rung", "cargo", "Rapid React" }) Assert.That(lines.All.Where(l => l.text.Contains(word)).Select(l => l.text), Is.Empty);
            var missing = new List<string>();
            foreach (string n in field.Robots.Select(r => r.GetComponent<RobotLook>().Nickname))
                foreach (string k in new[] { "score", "loud", "amp", "amplify", "streak", "long", "close", "pressure", "clutch", "points 20", "points 40", "defense", "climb.Chain", "intro" })
                    if (!lines.Has($"{k}.{n}")) missing.Add($"{k}.{n}");
            foreach (string a in new[] { "Blue", "Red" })
                foreach (string k in new[] { "amplified", "lead", "run", "by 10", "by 20", "by 30", "comeback", "win", "win close", "win big" })
                    if (!lines.Has($"{k}.{a}")) missing.Add($"{k}.{a}");
            foreach (string k in new[] { "welcome", "welcome duel", "welcome solo", "countdown", "tied", "minute", "endgame", "ten", "tie", "solo end", "chatter", "chatter close" })
                if (!lines.Has(k)) missing.Add(k);
            Assert.That(missing, Is.Empty);
        }

        [UnityTest]
        public IEnumerator SoloIsOneRobotDrivenOnlyByThePlayer()
        {
            yield return StartMatch(3);
            Assert.That(field.Robots, Has.Count.EqualTo(1));
            Robot me = game.Player;
            Assert.That(field.Robots[0], Is.EqualTo(me));
            Assert.That(me.Driver.enabled || me.PlayedByPolicy, Is.False);

            Vector3 start = me.Body.position;
            yield return Seconds(1f);
            Assert.That(Vector3.Distance(start, me.Body.position), Is.LessThan(0.05f), "nothing should move it but the player");

            // Up on the stick drives away from the camera.
            me.Teleport(new Vector3(-5.5f, 0f, -1.5f), Quaternion.identity);
            yield return Seconds(0.6f);
            Vector3 from = me.Body.position, away = Camera.main.transform.forward;
            Hold(left: Vector2.up);
            yield return Seconds(0.6f);
            Hold();
            Vector3 moved = me.Body.position - from;
            Assert.That(moved.magnitude, Is.GreaterThan(0.6f));
            Assert.That(Vector3.Angle(moved, new Vector3(away.x, 0f, away.z)), Is.LessThan(12f));

            Hold(right: Vector2.right);
            yield return Seconds(0.5f);
            Assert.That(me.Body.angularVelocity.y, Is.GreaterThan(3f), "right on the right stick should turn clockwise");
            Hold();
        }

        [UnityTest]
        public IEnumerator EveryButtonDoesItsJob()
        {
            yield return StartMatch(3);
            Robot me = game.Player;
            foreach (Cargo c in field.Cargo) c.HoldInHub(field.Hub.transform.position);
            field.Hub.Clear();
            me.ResetRobot();
            me.Teleport(new Vector3(-5f, 0f, -1.5f), Quaternion.identity);
            Hold(intake: 1f);
            yield return Seconds(0.2f);
            Assert.That(me.Command.intake, Is.True, "the left trigger puts the intake down");
            Hold();
            yield return Seconds(0.2f);
            Assert.That(me.Command.intake, Is.False);

            // Resuming with A must not start aiming. Pressing A again does, and the right bumper drops cargo.
            me.Teleport(new Vector3(-5f, 0f, -1.5f), Quaternion.Euler(0f, 250f, 0f));
            me.Load(field.Cargo.First(c => c.Alliance == Alliance.Blue));
            yield return Press(GamepadButton.Start);
            Assert.That(game.Stage, Is.EqualTo(GameStage.Paused));
            Hold(buttons: GamepadButton.South);
            yield return Seconds(0.5f);
            Assert.That(game.Stage, Is.EqualTo(GameStage.Playing));
            float Off() => Vector3.Angle(me.Body.rotation * Vector3.forward, me.AimDirection(Goal.Upper));
            Assert.That(Off(), Is.GreaterThan(90f), "choosing Resume should not turn the robot");
            Hold();
            yield return Seconds(0.2f);
            Hold(buttons: GamepadButton.South);
            yield return Seconds(1.6f);
            Assert.That(Off(), Is.LessThan(4f), "A aims at the hub");
            Assert.That(me.Held, Has.Count.EqualTo(1), "aiming alone should not drop or shoot");
            Hold(buttons: GamepadButton.RightShoulder);
            yield return Seconds(0.6f);
            Hold();
            Assert.That(me.Held, Is.Empty, "the right bumper drops cargo");
        }

        [UnityTest]
        public IEnumerator HoldingAimLinesUpAndOnlyThenShoots()
        {
            yield return StartMatch(3);
            Robot me = game.Player;
            foreach (Cargo c in field.Cargo) c.HoldInHub(field.Hub.transform.position);
            field.Hub.Clear();
            me.ResetRobot(); // matches can start with cargo on board
            Vector3 spot = FieldSpec.Direction(200f) * 3f;
            me.Teleport(spot, Quaternion.LookRotation(spot)); // facing away
            Cargo ball = field.Cargo.First(c => c.Alliance == Alliance.Blue);
            me.Load(ball);
            float worst = 0f;
            me.Shot += (r, c) => worst = Vector3.Angle(r.Body.rotation * Vector3.forward, r.AimDirection(Goal.Upper));
            Hold(shoot: 1f, buttons: GamepadButton.South);
            yield return Seconds(0.1f);
            Assert.That(me.Held, Has.Count.EqualTo(1), "it should not shoot while facing away");
            yield return Seconds(1.6f);
            Hold();
            Assert.That(me.Held, Is.Empty, "it should shoot once lined up");
            Assert.That(worst, Is.LessThan(3.5f));
            yield return Seconds(1.5f);
            Assert.That(field.Match.CargoPoints(Alliance.Blue), Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator DuelHasOneOpponentWhoPlays()
        {
            yield return StartMatch(1);
            Assert.That(field.Robots, Has.Count.EqualTo(2));
            Robot rival = field.Robots.First(r => r != game.Player);
            Assert.That(rival.Alliance, Is.EqualTo(Alliance.Red));
            float furthest = 0f;
            Vector3 start = rival.Body.position;
            for (float until = Time.time + 4f; Time.time < until;) { yield return null; furthest = Mathf.Max(furthest, Vector3.Distance(start, rival.Body.position)); }
            Assert.That(furthest, Is.GreaterThan(1f), "the opponent should drive around");
        }

        [UnityTest]
        public IEnumerator TeamMatchRunsFromTheCountdownToTheResults()
        {
            var said = new List<string>();
            yield return StartMatch(0);
            Assert.That(field.Robots, Has.Count.EqualTo(6));
            Object.FindAnyObjectByType<Announcer>().Said += (key, words) => said.Add(key);
            Assert.That(field.Match.TimeLeft, Is.GreaterThan(134f), "the clock should wait for the countdown");
            yield return Seconds(12f);
            Assert.That(field.Robots.Where(r => r != game.Player).All(r => r.Driver.enabled || r.PlayedByPolicy), Is.True);

            // Pausing stops the clock, resuming starts it again.
            yield return Press(GamepadButton.Start);
            Assert.That(game.Stage, Is.EqualTo(GameStage.Paused));
            float left = field.Match.TimeLeft;
            yield return Frames(40);
            Assert.That(field.Match.TimeLeft, Is.EqualTo(left));
            yield return Press(GamepadButton.South);
            Assert.That(game.Stage, Is.EqualTo(GameStage.Playing));

            // Climb in the endgame by holding B in the hangar.
            field.Match.SkipTo(30.2f);
            game.Player.Teleport(field.HangarFor(Alliance.Blue).Point(1.7f, 2.4f), Quaternion.Euler(0f, 90f, 0f));
            Hold(buttons: GamepadButton.East);
            yield return Seconds(8f);
            Hold();
            Assert.That(game.Player.Climber.OffFloor, Is.True);

            // The left stick now circles the hangar, and the view stays where it was left.
            Transform eye = Camera.main.transform;
            Vector3 middle = field.HangarFor(Alliance.Blue).Point(FieldSpec.HangarDepth / 2f, FieldSpec.HangarWidth / 2f);
            float Side() => Mathf.Atan2(eye.position.x - middle.x, eye.position.z - middle.z) * Mathf.Rad2Deg;
            float before = Side(), turned = 0f;
            Hold(left: Vector2.right);
            for (float until = Time.time + 1.5f; Time.time < until;) { yield return null; turned += Mathf.DeltaAngle(before, Side()); before = Side(); }
            Hold();
            Assert.That(turned, Is.InRange(120f, 260f), "holding the stick for 1.5 s should go about half way round");
            yield return Seconds(0.5f);
            float rest = Side();
            yield return Seconds(1f);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(rest, Side())), Is.LessThan(5f), "it should stay there");
            field.Match.SkipTo(1f);
            yield return Reach(GameStage.Results);
            var words = game.Menu.Side.Query<Label>().ToList().Select(l => l.text).ToList();
            Assert.That(words, Has.Some.EqualTo("LEADERBOARD"));
            Assert.That(words, Has.Some.EqualTo("You"));
            foreach (Robot r in field.Robots) Assert.That(words.Count(w => w.StartsWith(r.GetComponent<RobotLook>().Nickname)), Is.EqualTo(1), "every robot is on the leaderboard");
            // The announcer finishes a line it is in the middle of, then calls the result.
            for (float until = Time.time + 7f; Time.time < until && !said.Last().StartsWith("win") && said.Last() != "tie";) yield return null;
            if (Object.FindAnyObjectByType<Announcer>().Lines.Count > 0)
            {
                Assert.That(said, Has.Some.EqualTo("endgame"));
                Assert.That(said.Last(), Does.StartWith("win").Or.EqualTo("tie"));
            }

            // Play again keeps the same kind of match.
            yield return Press(GamepadButton.South);
            yield return Reach(GameStage.Intro, true);
            Assert.That(field.Robots, Has.Count.EqualTo(6));
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator EveryDifficultyLevelPlays()
        {
            var levels = UnityEditor.AssetDatabase.LoadAssetAtPath<AiLevels>("Assets/Config/AiLevels.asset");
            var report = new List<string>();
            for (int i = 0; i < levels.Count; i++)
            {
                PlayOptions.Opponents = i;
                PlayGame.StartNow(MatchKind.Duel);
                yield return Reach(GameStage.Intro, true);
                for (int f = 0; f < 400 && game.Stage != GameStage.Playing; f++) yield return f % 20 < 3 ? Press(GamepadButton.South) : null;
                Robot rival = field.Robots.First(r => r != game.Player);
                Assert.That(rival.PlayedByPolicy, Is.EqualTo(levels[i].Model(true) != null), levels[i].name);
                if (rival.PlayedByPolicy) Assert.That(rival.GetComponent<RobotAgent>().ShareCargo, Is.EqualTo(levels[i].share), levels[i].name);
                game.Player.Teleport(new Vector3(-7.4f, 0f, -1.5f), Quaternion.identity); // out of the way
                float far = 0f;
                Vector3 last = rival.Body.position;
                for (float until = Time.time + 20f; Time.time < until;) { yield return null; far += Vector3.Distance(last, rival.Body.position); last = rival.Body.position; }
                report.Add($"{levels[i].name}: {far:0} m, {field.Match.CargoPoints(Alliance.Red)} points in 20 s");
                Assert.That(far, Is.GreaterThan(5f), $"{levels[i].name} should drive around");
                if (!rival.PlayedByPolicy) continue;
                // Asked again and again about the same moment, a sure robot always answers the same.
                var answers = new HashSet<RobotCommand>();
                for (int k = 0; k < 5; k++)
                {
                    rival.GetComponent<RobotAgent>().RequestDecision();
                    Unity.MLAgents.Academy.Instance.EnvironmentStep();
                    answers.Add(rival.Command);
                }
                Assert.That(answers.Count == 1, Is.EqualTo(levels[i].sure), $"{levels[i].name} gave {answers.Count} answers");
            }
            Debug.Log("RESULT levels: " + string.Join("; ", report));
        }

        [UnityTest]
        public IEnumerator EveryMenuPageOpensAndTheStageStaysOutOfMatches()
        {
            Showroom stage = Object.FindAnyObjectByType<Showroom>();
            Assert.That(stage.Open, Is.True, "your robot should be behind the menu");
            Assert.That(SoundBooth.FieldLevel, Is.LessThan(0.15f), "the robots behind the menu should be quiet");
            Assert.That(stage.GetComponentsInChildren<Collider>(true), Is.Empty);
            Assert.That(stage.GetComponentsInChildren<Rigidbody>(true), Is.Empty);
            Assert.That(stage.GetComponentsInChildren<Robot>(true), Is.Empty);
            string main = game.Menu.Title;
            foreach (int row in new[] { 0, 1, 2, 3, 4, 5, 6 }) // counted from the one it starts on
            {
                for (int i = 0; i < row; i++) yield return Press(GamepadButton.DpadDown);
                yield return Press(GamepadButton.South);
                Assert.That(game.Menu.Title, Is.Not.EqualTo(main), $"row {row} should open a page");
                yield return Press(GamepadButton.East);
                Assert.That(game.Menu.Title, Is.EqualTo(main), $"back should leave the page of row {row}");
            }
            yield return StartMatch(3);
            stage = Object.FindAnyObjectByType<Showroom>();
            Assert.That(stage.Open, Is.False);
            Assert.That(SoundBooth.FieldLevel, Is.EqualTo(1f));
            Assert.That(stage.GetComponentsInChildren<Renderer>(), Is.Empty, "nothing of the stage should show during a match");
        }

        [UnityTest]
        public IEnumerator TheFollowCameraShowsTheFloorBehindTheRobot()
        {
            yield return StartMatch(3);
            Robot me = game.Player;
            Camera view = Camera.main;
            foreach (Vector3 spot in new[] { new Vector3(-3f, 0f, 1f), new Vector3(-5.2f, 0f, -1.5f), new Vector3(-7.4f, 0f, 0.5f), new Vector3(1f, 0f, -3.2f), new Vector3(6f, 0f, 1.5f) })
            {
                me.Body.linearVelocity = me.Body.angularVelocity = Vector3.zero;
                me.Body.position = new Vector3(spot.x, me.Body.position.y, spot.z);
                yield return Frames(60);
                Vector3 robot = me.Body.position, away = new Vector3(robot.x, 0f, robot.z).normalized;
                Vector3 on = view.WorldToViewportPoint(robot);
                Assert.That(on.x, Is.InRange(0.4f, 0.6f), $"robot at {spot}");
                Assert.That(on.y, Is.InRange(0.2f, 0.7f), $"robot at {spot}");
                // Balls up to 1.9 m behind it, or lying against the wall.
                Vector3 ball = robot + away * 1.9f;
                ball = new Vector3(Mathf.Clamp(ball.x, -FieldSpec.HalfLength + 0.12f, FieldSpec.HalfLength - 0.12f), FieldSpec.CargoRadius, Mathf.Clamp(ball.z, -FieldSpec.HalfWidth + 0.12f, FieldSpec.HalfWidth - 0.12f));
                Vector3 low = view.WorldToViewportPoint(ball);
                Assert.That(low.z, Is.GreaterThan(0f));
                Assert.That(low.y, Is.GreaterThan(0.05f), $"ball behind the robot at {spot}");
                Vector3 rim = view.WorldToViewportPoint(field.Hub.transform.position + Vector3.up * FieldSpec.UpperRimHeight);
                Assert.That(rim.y, Is.LessThan(0.88f), $"the hub should stay below the score bar, from {spot}");
            }
        }

        [UnityTest]
        public IEnumerator DefenseRobotsPlayOnlyWhereTheyAreSwitchedOn([Values(false, true)] bool ours, [Values(false, true)] bool theirs)
        {
            AiLevels levels = UnityEditor.AssetDatabase.LoadAssetAtPath<AiLevels>("Assets/Config/AiLevels.asset");
            if (!levels.Defender) Assert.Ignore("no defense robot in config/difficulty.json");
            PlayOptions.TeammateDefends = ours;
            PlayOptions.OpponentDefends = theirs;
            yield return StartMatch(0);
            yield return Frames(3);
            Assert.That(field.Robots.Where(r => r.Defends).Select(r => r.Alliance), Is.EquivalentTo(new[] { (ours, Alliance.Blue), (theirs, Alliance.Red) }.Where(x => x.Item1).Select(x => x.Item2)));
            Assert.That(game.Player.Defends, Is.False);
            foreach (Robot r in field.Robots)
                if (r != game.Player) Assert.That(r.GetComponent<Unity.MLAgents.Policies.BehaviorParameters>().Model == levels.Defender, Is.EqualTo(r.Defends), r.name);
            foreach (Robot r in field.Robots) Assert.That(r.GetComponent<RobotAgent>().AvoidPins, Is.EqualTo(r.Defends), r.name);
        }

        [UnityTest]
        public IEnumerator TheDuelOpponentCanDefend()
        {
            if (!UnityEditor.AssetDatabase.LoadAssetAtPath<AiLevels>("Assets/Config/AiLevels.asset").Defender) Assert.Ignore("no defense robot in config/difficulty.json");
            PlayOptions.OpponentDefends = true;
            yield return StartMatch(1);
            yield return Frames(3);
            Assert.That(field.Robots.Count, Is.EqualTo(2));
            Assert.That(field.Robots.Single(r => r != game.Player).Defends, Is.True);
        }

        [UnityTest]
        public IEnumerator WatchingHasNoPlayer()
        {
            yield return StartMatch(4);
            Assert.That(game.Player, Is.Null);
            Assert.That(field.Robots, Has.Count.EqualTo(6));
            Assert.That(field.Robots.All(r => r.Driver.enabled || r.PlayedByPolicy), Is.True);
        }

        /// <summary>A whole match between the strongest robots, because nothing gives the announcer more to say.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator TheAnnouncerLeavesQuietStretches()
        {
            PlayOptions.Teammates = PlayOptions.Opponents = 3;
            yield return StartMatch(4);
            var announcer = Object.FindAnyObjectByType<Announcer>();
            if (announcer.Lines.Count == 0) Assert.Ignore("The announcer has not been recorded");
            var calls = new List<(string key, float start, float end)>();
            announcer.Said += (key, words) => calls.Add((key, Time.time, Time.time + announcer.Lines.All.First(l => l.text == words).clip.length));
            float from = Time.time;
            while (field.Match.RobotsEnabled) yield return null;
            float length = Time.time - from;
            calls.RemoveAll(c => c.start >= from + length);
            float talking = calls.Sum(c => Mathf.Min(c.end, from + length) - c.start) / length;
            float[] quiet = calls.Zip(calls.Skip(1), (a, b) => b.start - a.end).ToArray();
            string story = $"{calls.Count} lines in {length:0} s, talking {talking:P0} of the time, quiet between lines {quiet.Min():0.0} to {quiet.Max():0.0} s, average {quiet.Average():0.0}: "
                + string.Join(", ", calls.GroupBy(c => c.key.Split('.')[0]).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}"));
            Debug.Log("RESULT announcer: " + story);
            Assert.That(length, Is.GreaterThan(130f));
            Assert.That(talking, Is.InRange(0.1f, 0.42f), story);
            Assert.That(quiet.Count(q => q >= 4f), Is.GreaterThanOrEqualTo(6), story);
            Assert.That(quiet.Average(), Is.GreaterThan(3.5f), story);
        }

        [UnityTest]
        public IEnumerator EveryAnnouncerSituationHasLines()
        {
            AnnouncerLines lines = Object.FindAnyObjectByType<Announcer>().Lines;
            if (lines.Count == 0) Assert.Ignore("The announcer has not been recorded");
            Assert.That(lines.All.Where(l => l.clip == null).Select(l => l.text), Is.Empty);
            var names = field.Robots.Select(r => r.GetComponent<RobotLook>().Nickname).ToArray();
            Assert.That(names.Distinct().Count(), Is.EqualTo(6));
            var missing = new List<string>();
            foreach (string n in names)
                foreach (string k in new[] { "score", "double", "streak", "long", "close", "pressure", "clutch", "points 20", "points 40", "lower", "defense", "climb.Low", "climb.Mid", "climb.High", "climb.Traversal", "intro" })
                    if (!lines.Has($"{k}.{n}")) missing.Add($"{k}.{n}");
            foreach (string a in new[] { "Blue", "Red" })
                foreach (string k in new[] { "lead", "run", "by 10", "by 20", "by 30", "comeback", "foul points", "hangar foul", "win", "win close", "win big" })
                    if (!lines.Has($"{k}.{a}")) missing.Add($"{k}.{a}");
            foreach (string k in new[] { "welcome", "welcome duel", "welcome solo", "countdown", "tied", "minute", "endgame", "ten", "tie", "solo end", "chatter", "chatter close" })
                if (!lines.Has(k)) missing.Add(k);
            Assert.That(missing, Is.Empty);

            // The same wording should not come back soon with only the robot changed.
            var heard = new List<string>();
            for (int i = 0; i < 18; i++) heard.Add(lines.Pick("score." + names[i % 6]).like);
            Assert.That(heard, Has.None.Null.And.None.Empty);
            for (int i = 6; i < heard.Count; i++) Assert.That(heard.Skip(i - 6).Take(6), Has.No.Member(heard[i]), string.Join(", ", heard));
            Assert.That(lines.Pick("countdown").beats, Has.Length.EqualTo(4));
            yield return null;
        }
    }
}
