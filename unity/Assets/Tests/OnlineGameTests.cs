using System;
using System.Collections;
using System.Linq;
using FrcRl.Online;
using FrcRl.Show;
using NUnit.Framework;
using Unity.Networking.Transport;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using Stage = FrcRl.Online.Stage;

namespace FrcRl.Tests
{
    /// <summary>
    /// Goes through the real menus with a pretend controller and keyboard, and plays with somebody else over real network
    /// sockets on this computer.
    /// </summary>
    public class OnlineGameTests
    {
        [DefaultExecutionOrder(-100)]
        class Pump : MonoBehaviour
        {
            public Session session;
            void Update() => session?.Poll();
            void LateUpdate() => session?.Flush();
        }

        /// <summary>Moves a field that is not in the main physics scene.</summary>
        [DefaultExecutionOrder(1000)]
        class Stepper : MonoBehaviour
        {
            void FixedUpdate() => gameObject.scene.GetPhysicsScene().Simulate(Time.fixedDeltaTime);
        }

        Gamepad pad;
        Keyboard keys;
        PlayGame game;
        Pump pump;
        Session other;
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
            keys = InputSystem.AddDevice<Keyboard>();
            keys.MakeCurrent();
            PlayOptions.Remember = false;
            PlayOptions.Game = Game.RapidReact;
            PlayOptions.Name = "";
            PlayOptions.Internet = false;
            PlayOptions.TeammateDefends = PlayOptions.OpponentDefends = false;
            Time.captureDeltaTime = Time.fixedDeltaTime;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Generated/Play.unity", new LoadSceneParameters(LoadSceneMode.Single));
            pump = new GameObject("Pump").AddComponent<Pump>();
            Object.DontDestroyOnLoad(pump.gameObject);
            yield return Frames(3);
            game = Object.FindAnyObjectByType<PlayGame>();
        }

        [UnityTearDown]
        public IEnumerator Close()
        {
            other?.Leave();
            Online.Online.Leave();
            Object.Destroy(pump.gameObject);
            InputSystem.RemoveDevice(pad);
            InputSystem.RemoveDevice(keys);
            InputSystem.settings.editorInputBehaviorInPlayMode = editorBehavior;
            InputSystem.settings.backgroundBehavior = background;
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
            PlayOptions.Remember = true;
            PlayOptions.Name = "";
            PlayOptions.Game = Game.RapidReact;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Generated/Play.unity", new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(Physics.simulationMode, Is.EqualTo(SimulationMode.FixedUpdate));
        }

        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        static IEnumerator Seconds(float s)
        {
            for (float until = Time.time + s; Time.time < until;) yield return null;
        }

        IEnumerator Until(Func<bool> done, string what, float patience = 40f)
        {
            for (float limit = Time.realtimeSinceStartup + patience; !done();)
            {
                if (Time.realtimeSinceStartup > limit) Assert.Fail($"never happened: {what}. The menu says {game?.Menu?.Title}, the stage is {game?.Stage}, {game?.Session?.Stage} {game?.Session?.Ending}");
                yield return null;
                if (game == null) game = Object.FindAnyObjectByType<PlayGame>(); // a new scene
            }
        }

        void Hold(Vector2 left = default, params GamepadButton[] buttons)
        {
            var s = new GamepadState { leftStick = left };
            foreach (GamepadButton b in buttons) s = s.WithButton(b);
            pad.MakeCurrent();
            InputSystem.QueueStateEvent(pad, s);
        }

        IEnumerator Press(GamepadButton b)
        {
            Hold(default, b);
            yield return Frames(3);
            Hold();
            yield return Frames(3);
        }

        IEnumerator Pick(int row)
        {
            while (game.Menu.Selected < row) yield return Press(GamepadButton.DpadDown);
            while (game.Menu.Selected > row) yield return Press(GamepadButton.DpadUp);
            yield return Press(GamepadButton.South);
        }

        /// <summary>Writes in a row, over what is there.</summary>
        IEnumerator Write(int row, string words)
        {
            yield return Pick(row);
            Assert.That(game.Menu.Writing, Is.True);
            foreach (char c in new string('\b', 20) + words) InputSystem.QueueTextEvent(keys, c);
            yield return Frames(3);
            InputSystem.QueueStateEvent(keys, new KeyboardState(Key.Enter));
            yield return Frames(3);
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            yield return Frames(3);
            Assert.That(game.Menu.Writing, Is.False);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator HostingThroughTheMenus()
        {
            yield return Pick(3);
            Assert.That(game.Menu.Title, Is.EqualTo("ONLINE"));
            Assert.That(PlayOptions.Name, Does.StartWith("Player "));
            yield return Write(2, "W<asd> qe"); // these keys move the menu when nobody is writing
            Assert.That(PlayOptions.Name, Is.EqualTo("Wasd qe"));
            yield return Pick(0);
            yield return Until(() => game.Menu.Title == "LOBBY", "the lobby");
            string code = game.Session.Code;
            Assert.That(code, Does.Contain("."), "a code for the same network is an address");

            string[] parts = code.Split(':');
            other = pump.session = new Session(TransportLink.Join(NetworkEndpoint.LoopbackIpv4.WithPort(parts.Length > 1 ? ushort.Parse(parts[1]) : Online.Online.Port)), false, "Guest", Application.version);
            other.MatchStarting += other.ReportLoaded;
            yield return Until(() => other.Stage == Stage.Lobby && game.Session.Players.Count == 2, "a guest joining");
            Assert.That(other.Players.Select(p => p.name), Is.EqualTo(new[] { "Wasd qe", "Guest" }));
            Assert.That(other.Mine.spot, Is.EqualTo(3));

            yield return Pick(0);
            yield return Until(() => game != null && game.Stage == GameStage.Intro && game.Hosting != null, "the match loading");
            Field field = game.Hosting.GetComponent<Field>();
            Robot theirs = field.Robots.First(r => r.Alliance == Alliance.Red);
            Assert.That(field.enabled, Is.False, "nobody moves before the start");
            for (int i = 0; i < 100 && game.Stage != GameStage.Playing; i++) yield return Press(GamepadButton.South); // skips the introductions
            yield return Until(() => game.Stage == GameStage.Playing, "the start");
            Assert.That(field.enabled, Is.True);
            Assert.That(game.TagOver(theirs), Is.EqualTo("Guest"));
            Assert.That(field.Robots.Count(r => game.TagOver(r) != null), Is.EqualTo(1), "no name on AI robots, nor on your own");
            Assert.That(game.Player.PlayedByPolicy || game.Player.Driver.enabled, Is.False);
            Assert.That(field.Robots.Count(r => r != theirs && (r.PlayedByPolicy || r.Driver.enabled)), Is.EqualTo(4));

            // This guest never sends a command, so the AI has to take over.
            yield return Until(() => theirs.PlayedByPolicy || theirs.Driver.enabled, "the AI taking over from a silent player");
            Assert.That(game.TagOver(theirs), Is.EqualTo("Guest"));

            yield return Press(GamepadButton.Start);
            Assert.That(game.Stage, Is.EqualTo(GameStage.Paused));
            float clock = field.Match.TimeLeft;
            yield return Seconds(1f);
            Assert.That(field.Match.TimeLeft, Is.LessThan(clock - 0.8f), "the match goes on while the menu is open");
            yield return Press(GamepadButton.East);
            Assert.That(game.Stage, Is.EqualTo(GameStage.Playing));

            other.Leave();
            yield return Until(() => game.Session.Players.Count == 1, "the guest leaving");
            Assert.That(game.TagOver(theirs), Is.Null);
            Assert.That(theirs.PlayedByPolicy || theirs.Driver.enabled, Is.True);

            field.Match.SkipTo(1f);
            yield return Until(() => game.Stage == GameStage.Results, "the results");
            yield return Frames(30);
            yield return Pick(1);
            yield return Until(() => game != null && game.Stage == GameStage.Menu && game.Menu.Title == "LOBBY", "going back to the lobby");
            Assert.That(game.Session.Code, Is.EqualTo(code));
            yield return Press(GamepadButton.East);
            yield return Pick(1);
            Assert.That(game.Menu.Title, Is.EqualTo("ONLINE"));
            Assert.That(Online.Online.Session, Is.Null);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator ACustomMatchThroughTheMenus()
        {
            yield return Pick(3);
            yield return Pick(0);
            yield return Until(() => game.Menu.Title == "LOBBY", "the lobby");
            int usual = game.Menu.Rows;
            yield return Pick(3);
            Assert.That(game.Session.Setup.Size, Is.EqualTo("2v1"));
            Assert.That(game.Menu.Rows, Is.EqualTo(usual + 2), "rows for the two sizes");
            Assert.That(game.Menu.Selected, Is.EqualTo(3), "still on the same row");
            yield return Pick(4);
            Assert.That(game.Session.Setup.Size, Is.EqualTo("3v1"));
            yield return Pick(5);
            Assert.That(game.Session.Setup.Size, Is.EqualTo("3v2"));
            yield return Pick(3);
            Assert.That(game.Session.Setup.Size, Is.EqualTo("1v1"));
            Assert.That(game.Menu.Rows, Is.EqualTo(usual));
            yield return Pick(3);
            Assert.That(game.Session.Setup.Size, Is.EqualTo("3v3"));
            yield return Pick(3);
            yield return Pick(0);
            yield return Until(() => game != null && game.Stage == GameStage.Intro && game.Hosting != null, "the match loading");
            for (int i = 0; i < 100 && game.Stage != GameStage.Playing; i++) yield return Press(GamepadButton.South);
            yield return Until(() => game.Stage == GameStage.Playing, "the start");
            Field field = game.Hosting.GetComponent<Field>();
            Assert.That(field.Robots.Select(r => r.Alliance), Is.EquivalentTo(new[] { Alliance.Blue, Alliance.Blue, Alliance.Red }));
            Assert.That(field.Robots.Where(r => r != game.Player).All(r => r.PlayedByPolicy || r.Driver.enabled), "the AI has the rest");
            yield return Seconds(20f);
            Assert.That(field.Match.CargoPoints(Alliance.Blue) + field.Match.CargoPoints(Alliance.Red), Is.GreaterThan(0));
            game.Session.ReturnToLobby();
            yield return Until(() => game != null && game.Stage == GameStage.Menu && game.Menu.Title == "LOBBY", "going back to the lobby");
            Assert.That(game.Session.Setup.Size, Is.EqualTo("2v1"));
            Assert.That(game.Menu.Rows, Is.EqualTo(usual + 2), "the sizes can still be changed");
        }

        /// <summary>The host picks Crescendo. Everyone's lobby moves to the other scene, and the match is that game.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator CrescendoFromTheLobby()
        {
            yield return Pick(3);
            yield return Pick(0);
            yield return Until(() => game.Menu.Title == "LOBBY", "the lobby");
            PlayGame old = game;
            string code = game.Session.Code;
            yield return Pick(2);
            yield return Until(() => old == null && game != null && game.Menu != null && game.Menu.Title == "LOBBY", "the lobby of the other game");
            Assert.That(game.Session.Code, Is.EqualTo(code));
            Assert.That(game.Session.Setup.game, Is.EqualTo(Game.Crescendo));
            Assert.That(game.Menu.Selected, Is.EqualTo(2), "still on the same row");
            yield return Pick(0);
            yield return Until(() => game != null && game.Stage == GameStage.Intro && game.Hosting != null, "the match loading");
            Field field = game.Hosting.GetComponent<Field>();
            Assert.That(field.Game, Is.EqualTo(Game.Crescendo));
            for (int i = 0; i < 100 && game.Stage != GameStage.Playing; i++) yield return Press(GamepadButton.South);
            yield return Until(() => game.Stage == GameStage.Playing, "the start");
            Assert.That(field.Robots.Count(r => r.Driver.enabled), Is.EqualTo(5), "scripts drive the rest");
            yield return Seconds(15f);
            Assert.That(field.Match.CargoPoints(Alliance.Blue) + field.Match.CargoPoints(Alliance.Red), Is.GreaterThan(0));
        }

        /// <summary>A guest's game may be set to the other one. It goes where the host is, also when the host changes it.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator GuestsFollowTheHostToTheOtherGame()
        {
            TransportLink link = TransportLink.Host(0);
            other = pump.session = new Session(link, true, "Captain", Application.version);
            other.Change(new Setup { game = Game.Crescendo });
            yield return Pick(3);
            yield return Pick(1);
            yield return Write(0, $"127.0.0.1:{link.Port}");
            yield return Pick(1);
            IEnumerator Lobby(string title, string what) => Until(() => game != null && game.Menu != null && game.Menu.Title == "LOBBY" && game.Session != null && game.Session.Players.Count == 2 && SceneManager.GetActiveScene().name == title, what);
            yield return Lobby("Crescendo Play", "getting into the Crescendo lobby");
            yield return Seconds(1f);
            other.Change(new Setup { game = Game.RapidReact });
            yield return Lobby("Play", "following the host to Rapid React");
            yield return Seconds(1f);
            other.Change(new Setup { game = Game.Crescendo });
            other.StartMatch(); // at once, while the guest is still changing scenes
            yield return Until(() => game != null && game.Following != null, "the match loading");
            Assert.That(game.Following.GetComponent<Field>().Game, Is.EqualTo(Game.Crescendo));
            other.Leave();
            yield return Until(() => game != null && game.Session == null && game.Stage == GameStage.Menu && game.Menu.Title == "ONLINE", "hearing that the host left");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator JoiningThroughTheMenus()
        {
            TransportLink link = TransportLink.Host(0);
            other = pump.session = new Session(link, true, "Captain", Application.version);
            yield return Pick(3);
            yield return Pick(1);
            Assert.That(game.Menu.Title, Is.EqualTo("JOIN"));
            yield return Write(0, $"127.0.0.1:{link.Port}");
            yield return Pick(1);
            yield return Until(() => game.Menu.Title == "LOBBY" && game.Session.Players.Count == 2, "getting into the lobby");
            Assert.That(game.Session.Mine.spot, Is.EqualTo(3));

            other.StartMatch();
            yield return Until(() => game != null && game.Following != null, "the match loading");
            Field copy = game.Following.GetComponent<Field>();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Generated/Match.unity", new LoadSceneParameters(LoadSceneMode.Additive, LocalPhysicsMode.Physics3D));
            Scene second = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
            Field real = null;
            foreach (GameObject o in second.GetRootGameObjects())
            {
                if (o.name == "Controls") Object.Destroy(o);
                foreach (AudioListener a in o.GetComponentsInChildren<AudioListener>()) a.enabled = false;
                foreach (Camera c in o.GetComponentsInChildren<Camera>()) c.enabled = false;
                if (o.TryGetComponent(out Field f)) real = f;
            }
            foreach (Robot r in real.Robots) r.Driver.enabled = false;
            Robot[] cast = MatchCast.Prepare(real, other.Setup);
            real.ResetField();
            HostMatch hosting = HostMatch.Begin(other, real, cast);
            real.gameObject.AddComponent<Stepper>();
            yield return Until(() => game.Following.Ready && other.EveryoneLoaded, "the first picture of the match");
            hosting.Go(4f);
            yield return Until(() => game.Stage == GameStage.Playing, "the start");
            Assert.That(copy.IsCopy, Is.True);
            Assert.That(Mathf.Abs(copy.Match.TimeLeft - real.Match.TimeLeft), Is.LessThan(0.5f));
            Assert.That(game.Player.Alliance, Is.EqualTo(Alliance.Red));
            Assert.That(game.TagOver(copy.Robots.First(r => r.Alliance == Alliance.Blue)), Is.EqualTo("Captain"));
            Assert.That(copy.Robots.Count(r => game.TagOver(r) != null), Is.EqualTo(1));

            // The stick moves this robot at once, and the host agrees where it went.
            Vector3 from = game.Player.transform.position;
            Hold(new Vector2(0f, 1f));
            yield return Seconds(0.12f);
            Assert.That(Vector3.Distance(game.Player.transform.position, from), Is.GreaterThan(0.005f), "your own robot should not wait for the host");
            yield return Seconds(0.5f);
            Hold();
            yield return Seconds(2f);
            Assert.That(Vector3.Distance(game.Player.transform.position, from), Is.GreaterThan(0.3f));
            Assert.That(Vector3.Distance(cast[3].Body.position, game.Player.Body.position), Is.LessThan(0.03f), "both computers have the robot in the same place");

            other.Leave();
            yield return Until(() => game != null && game.Session == null && game.Stage == GameStage.Menu && game.Menu.Title == "ONLINE", "hearing that the host left");
            Assert.That(game.Menu.Rows, Is.EqualTo(1), "a page that says why");
            yield return Press(GamepadButton.South);
            Assert.That(game.Menu.Rows, Is.GreaterThan(3));
        }

        [UnityTest]
        public IEnumerator WrongCodesAreExplained()
        {
            yield return Pick(3);
            foreach (string code in new[] { "", "12", "127.0.0.1:1" })
            {
                yield return Pick(1);
                if (code.Length > 0) yield return Write(0, code);
                yield return Pick(1);
                yield return Until(() => game.Menu.Title == "ONLINE" && game.Menu.Rows == 1 && game.Session == null, $"an explanation for '{code}'");
                yield return Press(GamepadButton.South);
                Assert.That(game.Menu.Rows, Is.GreaterThan(3));
            }
        }
    }
}
