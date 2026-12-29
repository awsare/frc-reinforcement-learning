using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace FrcRl.Show
{
    public enum GameStage { Menu, Intro, Playing, Paused, Results }

    /// <summary>Runs the game around the match: menu, introductions, countdown, pause and results.</summary>
    [DefaultExecutionOrder(50)]
    [RequireComponent(typeof(UIDocument))]
    public partial class PlayGame : MonoBehaviour
    {
        [SerializeField] Field field;
        [SerializeField] PlayCamera view;
        [SerializeField] AiDriver ai;
        [SerializeField] PlayerDriver driver;
        [SerializeField] ShowDirector show;
        [SerializeField] Announcer announcer;
        [SerializeField] AiLevels levels;
        [SerializeField] Volume volume;
        [SerializeField] Showroom stage;

        const int GameRow = 0, FirstRow = 1; // in the main menu

        static bool startAtOnce;
        /// <summary>The player just picked the other game, and the menu should come back where it was.</summary>
        static bool changedGame;

        readonly Controls controls = new Controls();
        readonly HashSet<Cargo> playerShots = new HashSet<Cargo>();
        readonly float[] defaultBeats = { 0f, 0.9f, 1.8f, 2.7f };
        GameDisplay display;
        GameMenu menu;
        Robot watched;
        GameWords words;
        readonly bool[] wasLoud = new bool[2];
        bool wasEndgame, leaving;
        float finishedFor;

        public GameStage Stage { get; private set; }
        public Robot Player => driver.Robot;
        public GameMenu Menu => menu;
        public Controls Controls => controls;

        public void Configure(Field target, PlayCamera eye, AiDriver robots, PlayerDriver person, ShowDirector director, Announcer voice, AiLevels difficulty, Volume lighting, Showroom showroom)
        {
            field = target; view = eye; ai = robots; driver = person; show = director; announcer = voice; levels = difficulty; volume = lighting; stage = showroom;
        }

        void Start()
        {
            PlayOptions.Load(levels.Count);
            PlayOptions.ApplySound();
            if (Online.Online.Session != null) PlayOptions.Game = Online.Online.Session.Setup.game;
            if (PlayOptions.Game != field.Game)
            {
                // The other game was picked last time.
                enabled = false;
                SceneManager.LoadScene(GameWords.Of(PlayOptions.Game).scene);
                return;
            }
            words = GameWords.Of(field.Game);
            bool online = JoinSession();
            ShowStage(!startAtOnce && !online);
            Time.timeScale = 1f;
            AudioListener.pause = false;
            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            Ui.Prepare(root);
            display = new GameDisplay(root, field);
            menu = new GameMenu(root, show.Booth);
            field.Seed(Environment.TickCount);
            field.CargoScored += Scored;
            field.Match.FoulCalled += Foul;
            StartCoroutine(FadeIn());
            if (online) StartCoroutine(BeginOnline());
            else if (startAtOnce) StartCoroutine(BeginMatch());
            else ShowMain();
            startAtOnce = false;
        }

        /// <summary>Starts a match without the menu.</summary>
        public static void StartNow(MatchKind kind)
        {
            PlayOptions.Kind = kind;
            startAtOnce = true;
            SceneManager.LoadScene(GameWords.Of(PlayOptions.Game).scene);
        }

        /// <summary>The robot on its stage, with the audience behind it out of focus.</summary>
        void ShowStage(bool on)
        {
            stage.SetOpen(on);
            GraphicsLevel.Portrait = on;
            GraphicsLevel.Apply(PlayOptions.Quality, volume);
            view.Cut();
        }

        public void SetQuality(Quality quality)
        {
            PlayOptions.Quality = quality;
            GraphicsLevel.Apply(quality, volume);
        }

        void OnDestroy()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            LeaveSession();
        }

        IEnumerator FadeIn()
        {
            for (float t = 1f; t > 0f; t -= Time.unscaledDeltaTime * 2.2f) { display.Fade(t); yield return null; }
            display.Fade(0f);
        }

        // ---- Menus ----

        void ShowMain()
        {
            Stage = GameStage.Menu;
            show.Loud = announcer.Live = false;
            view.Target = null;
            Ui.Show(display.Root, false);
            // The best robots play behind the menu.
            field.ResetField();
            foreach (Robot r in field.Robots) ai.Play(r, levels[levels.Count - 1], false);
            if (session != null) ShowLobby();
            else if (notice != null) ShowNotice();
            else MainMenu();
        }

        void MainMenu()
        {
            menu.Begin(words.name.ToUpperInvariant(), "Championship finals", null)
                .Choice("Game", words.about, () => words.name, _ => ChangeGame())
                .Button("Play 3v3", "You and two AI teammates against three AI robots.", () => SetupMenu(MatchKind.Team))
                .Button("Play 1v1", "Just you and one AI robot.", () => SetupMenu(MatchKind.Duel))
                .Button("Play online", "Up to six friends on either alliance. AI robots fill the empty spots.", OnlineMenu)
                .Button("Solo practice", words.solo, () => SetupMenu(MatchKind.Solo))
                .Button("Watch the AI", "Sit back and watch six AI robots play.", () => SetupMenu(MatchKind.Watch))
                .Button("Controls", "What every button does.", ControlsMenu)
                .Button("Settings", "Graphics, sound, announcer and camera.", () => SettingsMenu(MainMenu))
                .Button("Quit", "Close the game.", Quit)
                .From(FirstRow);
            if (changedGame) menu.Return(GameRow);
            changedGame = false;
            ShowRobotName();
        }

        /// <summary>Each game has a scene of its own.</summary>
        void ChangeGame()
        {
            PlayOptions.Game = PlayOptions.Game == Game.Crescendo ? Game.RapidReact : Game.Crescendo;
            changedGame = true;
            Leave(false);
        }

        void ControlsMenu()
        {
            menu.Begin("CONTROLS", "Keyboard and controller", MainMenu)
                .Button("Back", "Both work at any time. Just start using one.", MainMenu);
            ShowControls();
        }

        /// <summary>Name plate under the robot on the stage.</summary>
        void ShowRobotName()
        {
            VisualElement low = Ui.Box(menu.Side);
            low.style.flexGrow = 1f;
            low.style.justifyContent = Justify.FlexEnd;
            low.style.alignItems = Align.FlexEnd;
            Robot mine = field.Robots.First(r => r.Alliance == PlayOptions.Side);
            var look = mine.GetComponent<RobotLook>();
            Color c = Ui.Of(PlayOptions.Side);
            Ui.Text(low, look.Nickname.ToUpperInvariant(), 104f, Color.white).Use(Ui.Face.BlackItalic).Shadow(16f).style.height = 112f;
            var tag = new Plate { Corner = 5f, Slant = 10f }.Paint(Color.Lerp(c, Color.white, 0.2f), Color.Lerp(c, Color.black, 0.25f), default, new Color(c.r, c.g, c.b, 0.6f)).Pad(24f, 2f);
            low.Add(tag);
            Ui.Text(tag, $"{look.Number}   YOUR ROBOT", 26f, Color.white).Use(Ui.Face.BoldItalic);
        }

        void SetupMenu(MatchKind kind)
        {
            PlayOptions.Kind = kind;
            string heading = kind switch { MatchKind.Team => "3V3", MatchKind.Duel => "1V1", MatchKind.Solo => "SOLO", _ => "WATCH" };
            menu.Begin(heading, kind == MatchKind.Solo ? "Practice match" : "Match setup", MainMenu);
            menu.Button(kind == MatchKind.Watch ? "Start" : "Start match", words.clock, () => Leave(true));
            if (kind != MatchKind.Watch) menu.Choice("Your alliance", "Blue starts on the left of the map, red on the right.", () => PlayOptions.Side.ToString(), _ => { PlayOptions.Side = PlayOptions.Side == Alliance.Blue ? Alliance.Red : Alliance.Blue; menu.Side.Clear(); ShowRobotName(); });
            bool scripted = field.Game == Game.Crescendo, defender = scripted || levels.Defender;
            string holdsBack = scripted ? "One robot gets in the other alliance's way, and hardly scores." : "One robot is trained to hold the other alliance back, and scores less.";
            if (kind != MatchKind.Solo && !scripted) menu.Choice(kind == MatchKind.Watch ? "Red robots" : "Opponents", () => levels[PlayOptions.Opponents].about, () => levels[PlayOptions.Opponents].name, way => PlayOptions.Opponents = Next(PlayOptions.Opponents, way));
            if (kind != MatchKind.Solo && defender) menu.Choice(kind == MatchKind.Watch ? "Red defense robot" : kind == MatchKind.Duel ? "Opponent plays defense" : "Opponents' defense robot", kind != MatchKind.Duel ? holdsBack : scripted ? "It gets in your way instead of scoring." : "A robot trained to stop you from scoring. It replaces the opponent above.", () => PlayOptions.OpponentDefends ? "On" : "Off", _ => PlayOptions.OpponentDefends = !PlayOptions.OpponentDefends);
            if ((kind == MatchKind.Team || kind == MatchKind.Watch) && !scripted) menu.Choice(kind == MatchKind.Watch ? "Blue robots" : "Teammates", () => levels[PlayOptions.Teammates].about, () => levels[PlayOptions.Teammates].name, way => PlayOptions.Teammates = Next(PlayOptions.Teammates, way));
            if ((kind == MatchKind.Team || kind == MatchKind.Watch) && defender) menu.Choice(kind == MatchKind.Watch ? "Blue defense robot" : "Your defense robot", kind == MatchKind.Watch ? holdsBack : scripted ? "One of your teammates gets in the opponents' way, and hardly scores." : "One of your teammates is trained to hold the opponents back, and scores less.", () => PlayOptions.TeammateDefends ? "On" : "Off", _ => PlayOptions.TeammateDefends = !PlayOptions.TeammateDefends);
            if (kind != MatchKind.Watch) ShowRobotName();
        }

        int Next(int i, int way) => (i + way + levels.Count) % levels.Count;

        void SettingsMenu(Action back)
        {
            static T Turn<T>(T now, int way, int count) where T : Enum => (T)Enum.ToObject(typeof(T), (Convert.ToInt32(now) + way + count) % count);
            void Sound(Action change) { change(); PlayOptions.ApplySound(); }
            menu.Begin("SETTINGS", "Saved automatically", () => { PlayOptions.Save(); back(); })
                .Choice("Graphics", "High is meant for cards like the RTX 2070 Super. Lower it if the game stutters.", () => PlayOptions.Quality.ToString(), way => { PlayOptions.Quality = Turn(PlayOptions.Quality, way, 4); GraphicsLevel.Apply(PlayOptions.Quality, volume); })
                .Choice("Full screen", "Switch between full screen and a window.", () => Screen.fullScreen ? "On" : "Off", _ => Screen.fullScreenMode = Screen.fullScreen ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow)
                .Choice("Camera", "Behind the robot, behind your alliance wall, or from the side like on TV.", () => PlayOptions.View switch { PlayView.Chase => "Behind robot", PlayView.DriverStation => "Driver station", _ => "Broadcast" }, way => PlayOptions.View = Turn(PlayOptions.View, way, 3))
                .Choice("Volume", "Everything you hear.", () => PlayOptions.Volume.ToString(), way => Sound(() => PlayOptions.Volume = Mathf.Clamp(PlayOptions.Volume + way, 0, 10)))
                .Choice("Announcer", "How much the announcer talks.", () => PlayOptions.Talk switch { Talk.Off => "Off", Talk.StartAndEnd => "Start and end", Talk.KeyMoments => "Key moments", _ => "Talkative" }, way => Sound(() => PlayOptions.Talk = Turn(PlayOptions.Talk, way, 4)))
                .Choice("Announcer volume", "Compared with everything else.", () => PlayOptions.Voice.ToString(), way => Sound(() => PlayOptions.Voice = Mathf.Clamp(PlayOptions.Voice + way, 0, 10)))
                .Choice("Captions", "Show what the announcer says.", () => PlayOptions.Captions ? "On" : "Off", _ => PlayOptions.Captions = !PlayOptions.Captions)
                .Choice("Map", "Small overhead map in the corner.", () => PlayOptions.Map ? "On" : "Off", _ => PlayOptions.Map = !PlayOptions.Map)
                .Choice("Vibration", "Controller shakes on hits and shots.", () => PlayOptions.Rumble ? "On" : "Off", _ => PlayOptions.Rumble = !PlayOptions.Rumble)
                .Button("Back", "", () => { PlayOptions.Save(); back(); });
        }

        void ShowControls()
        {
            Plate box = SidePlate(900f);
            const float key = 215f;
            VisualElement Row(float gap)
            {
                VisualElement row = Ui.Box(box, true);
                row.style.marginBottom = gap;
                row.style.alignItems = Align.Center;
                return row;
            }
            VisualElement head = Row(14f);
            Ui.Text(head, "", 28f).style.flexGrow = 1f;
            foreach (string device in new[] { "KEYBOARD", "CONTROLLER" }) Ui.Text(head, device, 28f, Ui.Amber).Use(Ui.Face.BoldItalic).style.width = key;
            string[] keys = controls.AllNames(false), buttons = controls.AllNames(true);
            for (int i = 0; i < words.controls.Length; i++)
            {
                if (words.controls[i] == null) continue;
                VisualElement row = Row(10f);
                Ui.Text(row, words.controls[i], 26f, Ui.Ink).Use(Ui.Face.SemiBold).style.flexGrow = 1f;
                foreach (string name in new[] { keys[i], buttons[i] })
                {
                    VisualElement holder = Ui.Box(row, true);
                    holder.style.width = key;
                    Plate cap = Ui.Cap(holder, name);
                    cap.style.alignSelf = Align.FlexStart;
                }
            }
        }

        /// <summary>A panel on the right side of the menu.</summary>
        Plate SidePlate(float width)
        {
            var plate = new Plate { Corner = 18f, Slant = 0f }.Paint(new Color(0.09f, 0.13f, 0.28f, 0.90f), new Color(0.03f, 0.05f, 0.12f, 0.92f), new Color(0.55f, 0.78f, 1f, 0.45f), new Color(0.2f, 0.5f, 1f, 0.25f)).Pad(44f, 26f);
            plate.style.alignSelf = Align.FlexEnd;
            plate.style.width = width;
            menu.Side.Add(plate);
            return plate;
        }

        void Pause()
        {
            if (session != null) { PauseOnline(); return; }
            Stage = GameStage.Paused;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            Ui.Show(display.Root, false);
            PauseMenu();
        }

        void PauseMenu()
        {
            menu.Begin("PAUSED", Ui.Clock(field.Match.TimeLeft) + " left", Resume)
                .Button("Resume", "", Resume)
                .Button("Restart match", "Same settings, new layout.", () => Leave(true))
                .Button("Settings", "Graphics, sound, announcer and camera.", () => SettingsMenu(PauseMenu))
                .Button("Main menu", "Leave this match.", () => Leave(false));
            ShowControls();
        }

        void Resume()
        {
            menu.Close();
            Stage = GameStage.Playing;
            Ui.Show(display.Root, true);
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }

        void Results()
        {
            Stage = GameStage.Results;
            Ui.Show(display.Root, false);
            Match m = field.Match;
            int blue = m.Total(Alliance.Blue), red = m.Total(Alliance.Red);
            bool solo = PlayOptions.Kind == MatchKind.Solo;
            Alliance side = PlayOptions.Side;
            string heading = solo ? $"{m.Total(side)} POINTS" : blue == red ? "TIE" : Player == null ? blue > red ? "BLUE WINS" : "RED WINS" : (blue > red) == (side == Alliance.Blue) ? "YOU WIN" : "YOU LOSE";
            if (session != null) OnlineResults(heading);
            else menu.Begin(heading, solo ? "Solo practice" : $"Blue {blue}, red {red}", () => Leave(false))
                .Button(Player == null ? "Watch another" : "Play again", "Same settings, new layout.", () => Leave(true))
                .Button("Change setup", "", () => SetupMenu(PlayOptions.Kind))
                .Button("Main menu", "", () => Leave(false));

            // Big scores on top, then where the points came from.
            VisualElement all = Ui.Box(menu.Side);
            all.style.alignSelf = Align.FlexEnd;
            all.style.width = 860f;
            VisualElement pods = Ui.Box(all, true);
            pods.style.justifyContent = Justify.Center;
            foreach (Alliance a in new[] { Alliance.Blue, Alliance.Red })
            {
                Color c = Ui.Of(a);
                bool won = a == Alliance.Blue ? blue > red : red > blue;
                var pod = new Plate { Corner = 18f, Slant = 34f }.Paint(Color.Lerp(c, Color.white, 0.18f), Color.Lerp(c, Color.black, 0.45f), Color.Lerp(c, Color.white, won ? 0.8f : 0.4f), new Color(c.r, c.g, c.b, won ? 1f : 0.3f));
                pod.style.width = 370f;
                pod.style.height = 214f;
                pod.style.alignItems = Align.Center;
                pod.style.marginLeft = pod.style.marginRight = -4f;
                pods.Add(pod);
                Ui.Text(pod, won ? $"{a.ToString().ToUpperInvariant()} WINS" : a.ToString().ToUpperInvariant(), 32f, new Color(1f, 1f, 1f, 0.92f)).Use(Ui.Face.BoldItalic).style.marginTop = 12f;
                Ui.Text(pod, m.Total(a).ToString(), 138f, Color.white, false, TextAnchor.MiddleCenter).Use(Ui.Face.BlackItalic).Shadow(12f).style.height = 142f;
            }
            Plate box = SidePlate(700f);
            all.Add(box);
            box.style.alignSelf = Align.Center;
            box.style.marginTop = 20f;
            void Line(string name, int b, int r)
            {
                VisualElement row = Ui.Box(box, true);
                row.style.height = 58f;
                row.style.alignItems = Align.Center;
                Label l = Ui.Text(row, b.ToString(), 44f, Color.Lerp(Ui.Blue, Color.white, 0.55f)).Use(Ui.Face.BlackItalic);
                l.style.width = 90f;
                VisualElement half = Ui.Box(row, true);
                half.style.flexGrow = 1f;
                half.style.justifyContent = Justify.FlexEnd;
                float most = Mathf.Max(1f, Mathf.Max(b, r));
                void Bar(VisualElement parent, float share, Color c)
                {
                    if (share <= 0f) return;
                    var bar = new Plate { Corner = 4f, Slant = 6f }.Paint(Color.Lerp(c, Color.white, 0.2f), Color.Lerp(c, Color.black, 0.2f));
                    bar.style.height = 18f;
                    bar.style.width = Mathf.Max(12f, 150f * share);
                    parent.Add(bar);
                }
                Bar(half, b / most, Ui.Blue);
                Ui.Text(row, name, 29f, Ui.Ink, false, TextAnchor.MiddleCenter).Use(Ui.Face.BoldItalic).style.width = 150f;
                half = Ui.Box(row, true);
                half.style.flexGrow = 1f;
                Bar(half, r / most, Ui.Red);
                l = Ui.Text(row, r.ToString(), 44f, Color.Lerp(Ui.Red, Color.white, 0.55f), false, TextAnchor.MiddleRight).Use(Ui.Face.BlackItalic);
                l.style.width = 90f;
            }
            Line(words.pieces, m.CargoPoints(Alliance.Blue), m.CargoPoints(Alliance.Red));
            Line("HANGING", m.HangPoints(Alliance.Blue), m.HangPoints(Alliance.Red));
            if (field.Game == Game.RapidReact) Line("FOULS", m.FoulPoints(Alliance.Blue), m.FoulPoints(Alliance.Red));
            if (field.Robots.Count > 1) ShowLeaderboard(all);
        }

        /// <summary>Every robot's own score, best first.</summary>
        void ShowLeaderboard(VisualElement parent)
        {
            Plate box = SidePlate(860f).Pad(30f, 14f);
            parent.Add(box);
            box.style.marginTop = 20f;
            const float place = 46f, robot = 196f, number = 84f; // leaves room for "AI, Championship"
            Label Cell(VisualElement row, string words, float size, Color color, float width, TextAnchor align = TextAnchor.MiddleRight)
            {
                Label l = Ui.Text(row, words, size, color, false, align).Use(Ui.Face.BoldItalic);
                l.enableRichText = false;
                if (width > 0f) l.style.width = width;
                else { l.style.flexGrow = 1f; l.style.flexBasis = 0f; l.style.overflow = Overflow.Hidden; }
                return l;
            }
            VisualElement head = Ui.Box(box, true);
            head.style.height = 32f;
            head.style.paddingRight = 10f;
            Cell(head, "LEADERBOARD", 24f, Ui.Amber, 0f, TextAnchor.MiddleLeft);
            bool fouls = field.Game == Game.RapidReact;
            foreach (string name in fouls ? new[] { words.pieces, "HANG", "FOULS", "SCORE" } : new[] { words.pieces, "HANG", "SCORE" }) Cell(head, name, 22f, Ui.Dim, number);
            foreach (Leaderboard.Line line in Leaderboard.Of(field))
            {
                Color c = Ui.Of(line.robot.Alliance);
                bool mine = line.robot == Player;
                var row = new Plate { Corner = 6f };
                if (mine) row.Paint(new Color(1f, 1f, 1f, 0.16f), new Color(1f, 1f, 1f, 0.16f));
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.height = 44f;
                row.style.paddingRight = 10f;
                box.Add(row);
                Cell(row, line.place.ToString(), 30f, line.place == 1 ? Ui.Amber : Ui.Dim, place, TextAnchor.MiddleCenter);
                var look = line.robot.GetComponent<RobotLook>();
                var chip = new Plate { Corner = 6f, Slant = 9f }.Paint(Color.Lerp(c, Color.white, 0.2f), Color.Lerp(c, Color.black, 0.25f));
                chip.style.width = robot;
                row.Add(chip);
                Ui.Text(chip, $"{look.Nickname}  {look.Number}", 24f, Color.white, false, TextAnchor.MiddleCenter).Use(Ui.Face.BoldItalic);
                Cell(row, DriverOf(line.robot), 26f, mine ? Color.white : Ui.Ink, 0f, TextAnchor.MiddleLeft).style.marginLeft = 20f;
                Cell(row, line.cargo.ToString(), 28f, Ui.Ink, number);
                Cell(row, line.hang.ToString(), 28f, Ui.Ink, number);
                if (fouls) Cell(row, line.fouls.ToString(), 28f, line.fouls > 0 ? Ui.Dim : new Color(1f, 1f, 1f, 0.25f), number);
                Cell(row, line.Total.ToString(), 34f, Color.white, number);
            }
        }

        /// <summary>Who drove a robot: a person's name, or what kind of AI.</summary>
        string DriverOf(Robot robot)
        {
            if (cast != null)
            {
                int spot = Array.IndexOf(cast, robot);
                if (spot >= 0 && drivers[spot] != null) return drivers[spot];
                bool defends = spot >= 0 && session != null && session.Setup.Defends(robot.Alliance) && spot == LastAiSpot(robot.Alliance);
                return defends ? "AI, defense" : session != null ? NameOfAi(robot.Alliance) : "AI";
            }
            if (robot == Player) return "You";
            bool ours = robot.Alliance == (Player ? Player.Alliance : Alliance.Blue);
            return robot.Defends ? "AI, defense" : field.Game == Game.Crescendo ? "AI" : $"AI, {levels[ours ? PlayOptions.Teammates : PlayOptions.Opponents].name}";
        }

        void Leave(bool start)
        {
            if (leaving) return;
            leaving = true;
            startAtOnce = start;
            PlayOptions.Save();
            StartCoroutine(Reload());
        }

        IEnumerator Reload()
        {
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime * 4f) { display.Fade(t); yield return null; }
            display.Fade(1f);
            yield return null;
            Time.timeScale = 1f;
            SceneManager.LoadScene(GameWords.Of(Online.Online.Session?.Setup.game ?? PlayOptions.Game).scene);
        }

        void Quit()
        {
            PlayOptions.Save();
            Application.Quit();
        }

        // ---- Match ----

        IEnumerator BeginMatch()
        {
            Stage = GameStage.Intro;
            menu.Close();
            MatchKind kind = PlayOptions.Kind;
            Robot mine = kind == MatchKind.Watch ? null : field.Robots.First(r => r.Alliance == PlayOptions.Side);
            Robot rival = field.Robots.First(r => r.Alliance != PlayOptions.Side);
            foreach (Robot r in field.Robots.ToArray())
            {
                ai.Release(r);
                if (kind == MatchKind.Solo && r != mine || kind == MatchKind.Duel && r != mine && r != rival) field.RemoveRobot(r);
            }
            field.ResetField();
            field.enabled = false; // the clock and the robots wait for the countdown
            Board(mine);
            announcer.Solo = kind == MatchKind.Solo;

            Ui.Show(display.Root, false);
            view.Target = null;
            StartCoroutine(PrepareRobots(mine, kind == MatchKind.Duel));
            yield return Speak(Welcome(kind), 1.5f);
            view.Target = watched;
            Ui.Show(display.Root, true);
            if (kind == MatchKind.Team || kind == MatchKind.Duel) yield return Speak("intro." + watched.GetComponent<RobotLook>().Nickname, 0.5f);
            float go = Time.time + CountdownLength;
            yield return CountDown(() => go - Time.time);
            field.enabled = true;
            foreach (Robot r in field.Robots) if (r != mine && !r.PlayedByPolicy) ai.Script(r, ToldToDefend(r));
            Play();
        }

        static string Welcome(MatchKind kind) => kind switch { MatchKind.Duel => "welcome duel", MatchKind.Solo => "welcome solo", _ => "welcome" };

        /// <summary>Puts the player in a robot, or in the stands, before a match.</summary>
        void Board(Robot mine)
        {
            driver.Take(mine);
            watched = mine ? mine : field.Robots[0];
            show.Loud = announcer.Live = true;
            if (mine)
            {
                mine.Climber.SkillChecks = true;
                mine.Shot += PlayerShot;
                mine.PickedUp += (_, __) => driver.Shake(0.1f, 0.35f);
                mine.GetComponent<RobotSound>().Hit += (_, __, ___, strength) => { driver.Shake(strength * 0.9f, strength * 0.5f); view.Shake(strength); };
            }
        }

        AnnouncerLines.Line Countdown => announcer.Lines != null && announcer.Lines.Has("countdown") && Announcer.Amount != Talk.Off ? announcer.Lines.All.First(l => l.key == "countdown") : default;
        float[] Beats => Countdown.beats is { Length: 4 } beats ? beats : defaultBeats;
        /// <summary>Seconds from the first word of the countdown to the start.</summary>
        float CountdownLength => Beats[3];

        /// <summary>3, 2, 1, so that it ends when there are no seconds left. Anyone who is late joins in where it is.</summary>
        IEnumerator CountDown(Func<float> left)
        {
            float[] beats = Beats;
            while (left() > beats[3]) yield return null;
            if (left() > beats[3] - 0.3f) announcer.SayNow("countdown");
            for (int i = 0; i < 4; i++)
            {
                while (left() > beats[3] - beats[i]) yield return null;
                if (i == 3) break;
                if (left() < beats[3] - beats[i + 1]) continue;
                display.Count((3 - i).ToString());
                if (Countdown.clip == null) show.Booth.Count();
            }
        }

        /// <summary>The start itself.</summary>
        void Play()
        {
            driver.Active = true;
            show.Booth.StartHorn();
            display.Count("GO!", "", 0.8f);
            Stage = GameStage.Playing;
        }

        /// <summary>Whether the player asked for this AI robot to play defense. It is the last one of its alliance.</summary>
        bool ToldToDefend(Robot r)
        {
            bool ours = r.Alliance == (Player ? Player.Alliance : Alliance.Blue);
            return (levels.Defender || field.Game == Game.Crescendo) && (ours ? PlayOptions.TeammateDefends : PlayOptions.OpponentDefends) && r == field.Robots.Last(o => o.Alliance == r.Alliance);
        }

        /// <summary>Gives the AI robots their models during the introductions, one per frame, so the game does not freeze at the start.</summary>
        IEnumerator PrepareRobots(Robot mine, bool duel)
        {
            foreach (Robot r in field.Robots.ToArray())
            {
                if (r == mine || field.Game == Game.Crescendo) continue;
                bool ours = r.Alliance == (mine ? mine.Alliance : Alliance.Blue);
                AiLevels.Level level = levels[ours ? PlayOptions.Teammates : PlayOptions.Opponents];
                if (ToldToDefend(r)) ai.Defend(r, levels.Defender);
                else if (level.Model(duel)) ai.Play(r, level, duel);
                else continue; // scripted robots start with the match
                yield return null;
            }
            ai.WarmUp();
        }

        /// <summary>Says a line and waits for it, or until the player skips.</summary>
        IEnumerator Speak(string key, float otherwise, Func<bool> enough = null, Func<AnnouncerLines.Line, bool> fits = null)
        {
            AnnouncerLines.Line line = announcer.SayNow(key, fits);
            float until = Time.time + (line.clip ? line.clip.length + 0.2f : otherwise);
            yield return null;
            // In an online match only the host can skip, because that starts it for everyone.
            while (Time.time < until && !(controls.Skip && following == null) && !(enough != null && enough())) yield return null;
        }

        void PlayerShot(Robot robot, Cargo ball)
        {
            playerShots.Add(ball);
            driver.Shake(0.45f, 0.25f);
        }

        void Scored(Cargo ball, Goal goal)
        {
            if (!playerShots.Remove(ball) || Stage != GameStage.Playing) return;
            bool own = ball.Alliance == PlayOptions.Side;
            display.Pop($"+{ball.Worth}{(own ? "" : " " + ball.Alliance.ToString().ToLower())}", own ? Ui.Green : Ui.Dim);
            driver.Shake(0.1f, 0.5f);
        }

        void FollowChecks()
        {
            CheckDial.News news = display.FollowChecks(Stage == GameStage.Playing ? Player : null, controls);
            if (news == CheckDial.News.Started)
            {
                show.Booth.Check();
                driver.Shake(0.1f, 0.4f);
            }
            if (news != CheckDial.News.Finished) return;
            SkillCheck.Outcome how = Player.Climber.Check.outcome;
            show.Booth.CheckDone(how);
            if (how == SkillCheck.Outcome.Great) display.Pop("GREAT!", Ui.Amber);
            else if (how == SkillCheck.Outcome.Miss)
            {
                display.Pop("SLIPPED!", Ui.Red);
                driver.Shake(0.8f, 0.3f);
            }
        }

        /// <summary>Says when an alliance's speaker is turned up.</summary>
        void WatchSpeakers()
        {
            if (field.Speakers == null) return;
            foreach (Alliance side in new[] { Alliance.Blue, Alliance.Red })
            {
                bool loud = field.Speakers.IsLoud(side);
                if (loud && !wasLoud[(int)side]) display.Message($"{side} speaker amplified: 5 points a note", Ui.Of(side), 2.6f);
                wasLoud[(int)side] = loud;
            }
        }

        void Foul(Alliance receiver, int points, string reason)
        {
            if (Stage == GameStage.Playing) display.Message($"+{points} {receiver.ToString().ToLower()}: {reason}", Ui.Of(receiver));
        }

        void Update()
        {
            if (Stage != GameStage.Playing) controls.IgnoreMenuButtons();
            controls.Typing = menu.Writing;
            controls.Read();
            view.Orbit = Stage == GameStage.Playing && Player != null ? controls.Move.x : 0f;
            if (leaving) return;
            menu.Update(controls);
            Match m = field.Match;
            switch (Stage)
            {
                case GameStage.Menu:
                    if (m.Phase != MatchPhase.Finished) { finishedFor = 0f; break; }
                    finishedFor += Time.deltaTime;
                    if (finishedFor > 7f) field.ResetField();
                    break;
                case GameStage.Intro:
                    driver.Drive(controls);
                    break;
                case GameStage.Playing:
                    driver.Drive(controls);
                    if (controls.View) PlayOptions.View = (PlayView)(((int)PlayOptions.View + 1) % 3);
                    if (Player == null) Watch();
                    view.Target = watched;
                    if (m.IsEndgame && !wasEndgame) display.Message(words.endgame, Ui.Amber, 4f);
                    WatchSpeakers();
                    wasEndgame = m.IsEndgame;
                    if (m.Phase == MatchPhase.Finished) finishedFor += Time.deltaTime;
                    if (m.Phase == MatchPhase.Finished && finishedFor > 1.5f) { Results(); break; }
                    if (controls.Pause) Pause();
                    break;
            }
            if (session != null) UpdateOnline();
            if (Stage != GameStage.Menu) display.Update(watched, Stage == GameStage.Playing && Player != null, controls, announcer);
            FollowChecks();
            if (Stage == GameStage.Results || Stage == GameStage.Playing && Player != null && !m.RobotsEnabled) display.Hints();
            driver.UpdateShake(controls);
        }

        void Watch()
        {
            display.Hints(controls.OnGamepad ? "Left / Right" : "A / D", "change robot", controls.ViewName, "change camera", controls.PauseName, "pause");
            if (controls.Change == 0) return;
            int i = field.Robots.ToList().IndexOf(watched);
            watched = field.Robots[(i + controls.Change + field.Robots.Count) % field.Robots.Count];
        }
    }
}
