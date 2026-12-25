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
            PlayOptions.Side = Alliance.Blue;
            PlayOptions.View = PlayView.Chase;
            PlayOptions.Talk = Talk.Nonstop;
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
        }

        IEnumerator Find()
        {
            yield return null;
            yield return null;
            game = Object.FindAnyObjectByType<PlayGame>();
            field = Object.FindAnyObjectByType<Field>();
        }

        void Hold(Vector2 left = default, Vector2 right = default, float aim = 0f, float shoot = 0f, params GamepadButton[] buttons)
        {
            var s = new GamepadState { leftStick = left, rightStick = right, leftTrigger = aim, rightTrigger = shoot };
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
            Assert.That(game.Menu.Selected, Is.EqualTo(row));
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

        [UnityTest]
        public IEnumerator SoloIsOneRobotDrivenOnlyByThePlayer()
        {
            yield return StartMatch(2);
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
        public IEnumerator HoldingAimLinesUpAndOnlyThenShoots()
        {
            yield return StartMatch(2);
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
            Hold(aim: 1f, shoot: 1f);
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

            // Climb in the endgame by holding A in the hangar.
            field.Match.SkipTo(30.2f);
            game.Player.Teleport(field.HangarFor(Alliance.Blue).Point(1.7f, 2.4f), Quaternion.Euler(0f, 90f, 0f));
            Hold(buttons: GamepadButton.South);
            yield return Seconds(8f);
            Hold();
            Assert.That(game.Player.Climber.OffFloor, Is.True);
            field.Match.SkipTo(1f);
            yield return Reach(GameStage.Results);
            yield return Seconds(1f);
            if (Object.FindAnyObjectByType<Announcer>().Lines.Count > 0)
            {
                Assert.That(said, Has.Some.EqualTo("endgame"));
                Assert.That(said.Count, Is.GreaterThan(5), "it should hardly stop talking");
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
            Assert.That(stage.GetComponentsInChildren<Collider>(true), Is.Empty);
            Assert.That(stage.GetComponentsInChildren<Rigidbody>(true), Is.Empty);
            Assert.That(stage.GetComponentsInChildren<Robot>(true), Is.Empty);
            string main = game.Menu.Title;
            foreach (int row in new[] { 0, 1, 2, 3, 4, 5 })
            {
                for (int i = 0; i < row; i++) yield return Press(GamepadButton.DpadDown);
                yield return Press(GamepadButton.South);
                Assert.That(game.Menu.Title, Is.Not.EqualTo(main), $"row {row} should open a page");
                yield return Press(GamepadButton.East);
                Assert.That(game.Menu.Title, Is.EqualTo(main), $"back should leave the page of row {row}");
            }
            yield return StartMatch(2);
            stage = Object.FindAnyObjectByType<Showroom>();
            Assert.That(stage.Open, Is.False);
            Assert.That(stage.GetComponentsInChildren<Renderer>(), Is.Empty, "nothing of the stage should show during a match");
        }

        [UnityTest]
        public IEnumerator WatchingHasNoPlayer()
        {
            yield return StartMatch(3);
            Assert.That(game.Player, Is.Null);
            Assert.That(field.Robots, Has.Count.EqualTo(6));
            Assert.That(field.Robots.All(r => r.Driver.enabled || r.PlayedByPolicy), Is.True);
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
                foreach (string k in new[] { "score", "double", "streak", "long", "low", "miss", "pickup", "full", "hit", "defense", "hangar", "climb.Low", "climb.Mid", "climb.High", "climb.Traversal", "intro" })
                    if (!lines.Has($"{k}.{n}")) missing.Add($"{k}.{n}");
            foreach (string a in new[] { "Blue", "Red" })
                foreach (string k in new[] { "lead", "ahead", "rout", "comeback", "foul", "hangar foul", "win", "win close", "win big" })
                    if (!lines.Has($"{k}.{a}")) missing.Add($"{k}.{a}");
            foreach (string k in new[] { "welcome", "welcome duel", "welcome solo", "countdown", "tied", "minute", "endgame", "ten", "tie", "solo end", "chatter", "chatter close" })
                if (!lines.Has(k)) missing.Add(k);
            Assert.That(missing, Is.Empty);
            Assert.That(lines.Pick("countdown").beats, Has.Length.EqualTo(4));
            yield return null;
        }
    }
}
