using System;
using System.Collections;
using System.Linq;
using FrcRl.Online;
using UnityEngine;
using UnityEngine.UIElements;

namespace FrcRl.Show
{
    /// <summary>
    /// The online half of the game: finding each other, the lobby, and matches with other people. The match itself runs
    /// on the host's computer. See HostMatch and CopyMatch for how the others follow it.
    /// </summary>
    public partial class PlayGame
    {
        const float LoadPatience = 20f; // seconds the host waits for slow computers before starting without them

        /// <summary>Something to tell the player once the menu is back.</summary>
        static string notice;
        /// <summary>The host is choosing the size of each alliance.</summary>
        static bool custom;

        Session session;
        HostMatch hosting;
        CopyMatch following;
        Robot[] cast;
        NameTags tags;
        VisualElement lobbySide;
        readonly string[] drivers = new string[Session.Spots];
        int attempt;
        float nextWarning;

        public Session Session => session;
        public CopyMatch Following => following;
        public HostMatch Hosting => hosting;
        /// <summary>The name shown above a robot, or null.</summary>
        public string TagOver(Robot robot) => tags?.Over(robot);

        // ---- Being in a session ----

        /// <summary>Picks up the session this copy of the game is in, if any. True if a match is waiting.</summary>
        bool JoinSession()
        {
            session = Online.Online.Session;
            if (session == null) return false;
            session.Changed += SessionChanged;
            session.MatchStarting += ReloadForSession;
            session.BackToLobby += ReloadForSession;
            session.Closed += SessionClosed;
            return session.Stage == FrcRl.Online.Stage.Match;
        }

        void LeaveSession()
        {
            attempt++;
            if (session == null) return;
            session.Changed -= SessionChanged;
            session.MatchStarting -= ReloadForSession;
            session.BackToLobby -= ReloadForSession;
            session.Closed -= SessionClosed;
            session = null;
        }

        void ReloadForSession() => Leave(false);

        void SessionClosed()
        {
            string why = session.Ending;
            bool inMatch = Stage != GameStage.Menu;
            LeaveSession();
            notice = why.Length > 0 ? why : null;
            if (inMatch) Leave(false);
            else if (notice != null) ShowNotice();
            else OnlineMenu();
        }

        void SessionChanged()
        {
            if (cast == null && session.Stage == FrcRl.Online.Stage.Lobby && session.Setup.game != field.Game)
            {
                // The host picked the other game. Its lobby is in the other scene.
                Leave(false);
                return;
            }
            if (cast != null) NoteDrivers();
            else if (lobbySide != null && session.Stage == FrcRl.Online.Stage.Lobby) FillLobby();
            else if (Stage == GameStage.Menu) ShowLobby();
        }

        // ---- Menus ----

        static bool InName(char c) => c != '<' && c != '>' && c != '\\' && !char.IsSurrogate(c);
        static bool InCode(char c) => c < 128 && (char.IsLetterOrDigit(c) || c == '.' || c == ':');

        void OnlineMenu()
        {
            lobbySide = null;
            attempt++; // gives up on anything still connecting
            if (PlayOptions.Name.Length == 0) PlayOptions.Name = "Player " + UnityEngine.Random.Range(10, 100);
            menu.Begin("ONLINE", "Play with friends", MainMenu)
                .Button("Host a game", "You get a code to send to your friends. Your computer runs the match, so the fastest one should host.", Host)
                .Button("Join a game", "With the code from whoever is hosting.", () => JoinMenu(""))
                .Words("Your name", "Shown above your robot on everyone else's screen.", Session.LongestName, InName, () => PlayOptions.Name, words => PlayOptions.Name = words)
                .Choice("Host for", () => PlayOptions.Internet ? "Friends anywhere. Goes through Unity's relay servers." : "Computers on the same network as this one.", () => PlayOptions.Internet ? "Internet" : "Same network", _ => PlayOptions.Internet = !PlayOptions.Internet)
                .Button("Back", "", MainMenu);
            ShowRobotName();
        }

        void JoinMenu(string code)
        {
            menu.Begin("JOIN", "Ask the host for the code", OnlineMenu)
                .Words("Code", "Press to type. Ctrl+V pastes.", 21, InCode, () => code, words => code = words.ToUpperInvariant())
                .Button("Join", "", () => Join(code))
                .Button("Back", "", OnlineMenu);
            ShowRobotName();
        }

        void ShowConnecting(string what)
        {
            lobbySide = null;
            menu.Begin("ONLINE", what, CancelConnecting).Button("Cancel", "", CancelConnecting);
        }

        void CancelConnecting()
        {
            OnlineMenu();
            Online.Online.Leave();
        }

        void ShowNotice()
        {
            string words = notice;
            notice = null;
            menu.Begin("ONLINE", "The game has ended", OnlineMenu).Button("OK", words, OnlineMenu);
        }

        void Host()
        {
            ShowConnecting("Getting a code");
            Connect(() => Online.Online.Host(PlayOptions.Name, PlayOptions.Internet));
        }

        void Join(string code)
        {
            ShowConnecting("Connecting");
            Connect(() => Online.Online.Join(PlayOptions.Name, code));
        }

        /// <summary>Runs something that ends in a session, unless the player has given up by then.</summary>
        async void Connect(Func<System.Threading.Tasks.Task<Session>> how)
        {
            PlayOptions.Save();
            int mine = ++attempt;
            string problem;
            try
            {
                Session made = await how();
                if (this == null || mine != attempt) { made.Leave(); return; }
                JoinSession();
                if (session != null && session.IsHost)
                {
                    custom = false;
                    session.Change(new Setup { game = field.Game, blueLevel = PlayOptions.Teammates, redLevel = PlayOptions.Opponents, blueDefends = PlayOptions.TeammateDefends && CanDefend, redDefends = PlayOptions.OpponentDefends && CanDefend });
                    ShowLobby();
                }
                return; // a player waits for the first news of the lobby
            }
            catch (OnlineException e) { problem = e.Message; }
            catch (Exception e)
            {
                Debug.LogException(e);
                problem = "Something went wrong with the connection.";
            }
            if (this == null || mine != attempt) return;
            notice = problem;
            menu.Begin("ONLINE", "That did not work", OnlineMenu).Button("OK", problem, OnlineMenu);
            notice = null;
        }

        // ---- Lobby ----

        /// <summary>Whether AI robots can be told to play defense: with the trained model, or in Crescendo by script.</summary>
        bool CanDefend => levels.Defender || field.Game == Game.Crescendo;

        /// <summary>What to call an AI robot of one side.</summary>
        string NameOfAi(Alliance side) => field.Game == Game.Crescendo ? "AI" : $"AI, {LevelOf(side).name}";

        void ShowLobby()
        {
            if (session.Stage == FrcRl.Online.Stage.Connecting) { ShowConnecting("Connecting"); return; }
            menu.Begin("LOBBY", "Code " + session.Code, AskToLeave);
            int gameRow = 0;
            if (session.IsHost) menu.Button("Start match", () => session.Waiting ?? "Starts for everyone. AI robots take the empty spots.", () => { if (session.Waiting == null) session.StartMatch(); });
            menu.Choice("Your robot", () => session.Mine.spot < 0 ? $"There is no room for you in a {session.Setup.Size}." : "Left and right move you to a free spot.", () => session.Mine.spot < 0 ? "None" : LookOf(session.Mine.spot).Nickname, way => session.WantSpot(session.NextSpot(session.Mine.spot, way)));
            if (session.IsHost)
            {
                void Choose(string name, Func<string> hint, Func<string> read, Func<Setup, int, Setup> change) => menu.Choice(name, hint, read, way => session.Change(change(session.Setup, way)));
                gameRow = menu.Rows;
                Choose("Game", () => words.about, () => words.name, (s, _) => { s.game = s.game == Game.Crescendo ? Game.RapidReact : Game.Crescendo; changedGame = true; return s; });
                int matchRow = menu.Rows;
                menu.Choice("Match", () => custom ? "Choose how many robots each alliance has." : session.Setup.Duel ? "Two robots, for two players or one and the AI." : "Six robots.", () => custom ? $"Custom {session.Setup.Size}" : session.Setup.Size, way =>
                {
                    ChooseMatch(way);
                    ShowLobby();
                    menu.Return(matchRow);
                });
                if (custom)
                {
                    const string sizes = "One to three. AI robots take the spots nobody picks.";
                    int Size(int now, int way) => (now - 1 + way + Session.PerSide) % Session.PerSide + 1;
                    Choose("Blue team size", () => sizes, () => session.Setup.Robots(Alliance.Blue).ToString(), (s, way) => { s.blueRobots = Size(s.Robots(Alliance.Blue), way); return s; });
                    Choose("Red team size", () => sizes, () => session.Setup.Robots(Alliance.Red).ToString(), (s, way) => { s.redRobots = Size(s.Robots(Alliance.Red), way); return s; });
                }
                bool scripted = field.Game == Game.Crescendo;
                if (!scripted) Choose("Blue AI robots", () => LevelOf(Alliance.Blue).about, () => LevelOf(Alliance.Blue).name, (s, way) => { s.blueLevel = Next(s.blueLevel, way); return s; });
                if (!scripted) Choose("Red AI robots", () => LevelOf(Alliance.Red).about, () => LevelOf(Alliance.Red).name, (s, way) => { s.redLevel = Next(s.redLevel, way); return s; });
                if (CanDefend)
                {
                    string about = scripted ? "One AI robot gets in the other alliance's way, and hardly scores." : "One AI robot is trained to hold the other alliance back, and scores less.";
                    Choose("Blue defense robot", () => about, () => session.Setup.blueDefends ? "On" : "Off", (s, _) => { s.blueDefends = !s.blueDefends; return s; });
                    Choose("Red defense robot", () => about, () => session.Setup.redDefends ? "On" : "Off", (s, _) => { s.redDefends = !s.redDefends; return s; });
                }
                menu.Button("Copy code", "Puts the code on the clipboard, to paste into a message.", () => GUIUtility.systemCopyBuffer = session.Code);
            }
            menu.Button("Settings", "Graphics, sound, announcer and camera.", () => { lobbySide = null; SettingsMenu(ShowLobby); });
            menu.Button("Leave", session.IsHost ? "Ends the game for everyone." : "", AskToLeave);
            if (changedGame && gameRow > 0) menu.Return(gameRow);
            changedGame = false;
            lobbySide = Ui.Box(menu.Side);
            FillLobby();
        }

        /// <summary>Goes through 3v3, custom and 1v1. Custom starts as a 2v1, or larger if more people are already on a side.</summary>
        void ChooseMatch(int way)
        {
            int kind = ((custom ? 1 : session.Setup.Duel ? 2 : 0) + way + 3) % 3;
            int People(Alliance side) => session.Players.Count(p => p.spot >= 0 && Session.SideOf(p.spot) == side);
            custom = kind == 1;
            Setup s = session.Setup;
            (s.blueRobots, s.redRobots) = kind switch { 0 => (3, 3), 1 => (Mathf.Max(2, People(Alliance.Blue)), Mathf.Max(1, People(Alliance.Red))), _ => (1, 1) };
            session.Change(s);
        }

        void AskToLeave()
        {
            lobbySide = null;
            menu.Begin("LEAVE?", session.IsHost ? "This ends the game for everyone" : "You can come back with the code", ShowLobby)
                .Button("Stay", "", ShowLobby)
                .Button("Leave", "", () => { Online.Online.Leave(); });
        }

        AiLevels.Level LevelOf(Alliance side) => levels[Mathf.Clamp(session.Setup.Level(side), 0, levels.Count - 1)];

        RobotLook LookOf(int spot) => field.GetComponentsInChildren<Robot>(true).Where(r => r.Alliance == Session.SideOf(spot)).ElementAt(spot % 3).GetComponent<RobotLook>();

        /// <summary>Who drives what, on the right side of the lobby.</summary>
        void FillLobby()
        {
            menu.Refresh();
            lobbySide.Clear();
            if (session.Mine == null) return;
            if (session.Mine.spot >= 0) PlayOptions.Side = Session.SideOf(session.Mine.spot); // the robot on the stage
            lobbySide.style.alignSelf = Align.FlexEnd;
            lobbySide.style.width = 720f;
            Ui.Text(lobbySide, $"{words.name.ToUpperInvariant()}   {session.Setup.Size}", 44f, Color.white).Use(Ui.Face.BlackItalic).Shadow(10f).style.marginBottom = 10f;
            string news = session.Playing ? session.SpotOf(session.Me) < 0 ? "A match is being played. You are in the next one." : "Starting the match" : session.IsHost ? "Send your friends this code. Start whenever you like." : "Waiting for the host to start.";
            foreach (Alliance side in new[] { Alliance.Blue, Alliance.Red })
            {
                Color c = Ui.Of(side);
                var box = new Plate { Corner = 16f }.Paint(new Color(0.07f, 0.10f, 0.22f, 0.92f), new Color(0.03f, 0.05f, 0.12f, 0.94f), Color.Lerp(c, Color.white, 0.35f), new Color(c.r, c.g, c.b, 0.35f)).Pad(34f, 16f);
                box.style.marginBottom = 18f;
                lobbySide.Add(box);
                for (int i = 0; i < 3; i++)
                {
                    int spot = (int)side * 3 + i;
                    if (!session.IsOpen(spot)) continue;
                    Player who = session.Players.FirstOrDefault(p => p.spot == spot);
                    RobotLook look = LookOf(spot);
                    VisualElement row = Ui.Box(box, true);
                    row.style.alignItems = Align.Center;
                    row.style.height = 62f;
                    var chip = new Plate { Corner = 6f, Slant = 9f }.Paint(Color.Lerp(c, Color.white, 0.2f), Color.Lerp(c, Color.black, 0.25f)).Pad(18f, 2f);
                    chip.style.width = 210f;
                    row.Add(chip);
                    Ui.Text(chip, $"{look.Nickname}  {look.Number}", 25f, Color.white, false, TextAnchor.MiddleCenter).Use(Ui.Face.BoldItalic);
                    bool defends = session.Setup.Defends(side) && spot == LastAiSpot(side);
                    Label name = Ui.Text(row, who != null ? who.name : defends ? "AI, defense" : NameOfAi(side), who != null ? 36f : 28f, who != null ? Color.white : Ui.Dim).Use(who != null ? Ui.Face.BlackItalic : Ui.Face.SemiBold);
                    name.style.marginLeft = 26f;
                    name.style.flexGrow = 1f;
                    if (who != null && (who.id == 0 || who.id == session.Me)) Ui.Text(row, who.id == session.Me ? "YOU" : "HOST", 22f, Ui.Amber, true);
                }
            }
            string[] out_ = session.Players.Where(p => p.spot < 0).Select(p => p.name).ToArray();
            if (out_.Length > 0) news = $"No room for {string.Join(" and ", out_)} in a {session.Setup.Size}.";
            var foot = new Plate { Corner = 16f }.Paint(new Color(0.07f, 0.10f, 0.22f, 0.92f), new Color(0.03f, 0.05f, 0.12f, 0.94f)).Pad(34f, 12f);
            lobbySide.Add(foot);
            if (session.IsHost) Ui.Text(foot, session.Code, session.Code.Length > 8 ? 52f : 76f, Ui.Amber, false, TextAnchor.MiddleCenter).Use(Ui.Face.BlackItalic);
            Ui.Text(foot, news, 27f, Ui.Ink, false, TextAnchor.MiddleCenter).Use(Ui.Face.SemiBold);
        }

        /// <summary>The robot that plays defense when a side has that switched on. It has to be an AI robot.</summary>
        int LastAiSpot(Alliance side)
        {
            for (int i = 2; i >= 0; i--)
            {
                int spot = (int)side * 3 + i;
                bool taken = session.Playing ? session.DriverOf(spot) != null : session.Players.Any(p => p.spot == spot);
                if (session.IsOpen(spot) && !taken) return spot;
            }
            return -1;
        }

        // ---- Match ----

        IEnumerator BeginOnline()
        {
            Stage = GameStage.Intro;
            Setup setup = session.Setup;
            PlayOptions.Kind = setup.Duel ? MatchKind.Duel : MatchKind.Team;
            foreach (Robot r in field.Robots) ai.Release(r);
            cast = MatchCast.Prepare(field, setup);
            int spot = session.SpotOf(session.Me);
            Robot mine = spot < 0 ? null : cast[spot];
            if (mine) PlayOptions.Side = mine.Alliance;
            tags = new NameTags(display.Root.parent, display.Root);
            Board(mine);
            announcer.Solo = false;
            Ui.Show(display.Root, false);
            view.Target = null;

            if (session.IsHost)
            {
                field.ResetField();
                hosting = HostMatch.Begin(session, field, cast);
                hosting.DriverGone += (robot, at) => Hire(robot, at);
                hosting.DriverHere += (robot, at) => ai.Release(robot);
                foreach (Robot r in field.Robots) r.GetComponent<RobotSound>().Hit += hosting.Hit;
                NoteDrivers();
                StartCoroutine(HireAll());
                for (float until = Time.realtimeSinceStartup + LoadPatience; !session.EveryoneLoaded && Time.realtimeSinceStartup < until;) yield return null;
            }
            else
            {
                following = CopyMatch.Begin(session, field, mine);
                following.HitHeard += (robot, other, at, strength) => robot.GetComponent<RobotSound>().Repeat(other, at, strength);
                NoteDrivers();
                while (!following.Ready) yield return null;
            }

            // The host's introductions decide when it starts. Everyone else stops theirs in time.
            if (!Called) yield return Speak(Welcome(PlayOptions.Kind), 1.5f, () => Called, line => field.Robots.Count == Session.Spots || !line.text.Contains("Six robots"));
            view.Target = watched;
            Ui.Show(display.Root, true);
            if (!Called) yield return Speak("intro." + watched.GetComponent<RobotLook>().Nickname, 0.5f, () => Called);
            if (hosting) hosting.Go(CountdownLength + 0.4f);
            while (!Called) yield return null;
            yield return CountDown(SecondsToGo);
            if (hosting)
                for (int i = 0; i < cast.Length; i++) if (cast[i] && session.DriverOf(i) == null && !cast[i].PlayedByPolicy) ai.Script(cast[i], HiredToDefend(cast[i], i));
            if (SecondsToGo() > -1f) Play();
            else
            {
                // Came back in the middle of a match.
                driver.Active = true;
                Stage = GameStage.Playing;
            }
        }

        /// <summary>True once the start has been set.</summary>
        bool Called => (hosting ? hosting.GoTick : following.GoTick) != int.MaxValue;

        float SecondsToGo() => (hosting ? hosting.GoTick - hosting.Tick : following.StepsToGo) * Time.fixedDeltaTime;

        IEnumerator HireAll()
        {
            for (int i = 0; i < cast.Length; i++)
            {
                if (cast[i] == null || session.DriverOf(i) != null) continue;
                Hire(cast[i], i);
                yield return null; // one per frame, so the game does not freeze
            }
            if (!hosting.Running) ai.WarmUp();
        }

        /// <summary>Gives a robot nobody drives to the AI the host chose for that side.</summary>
        void Hire(Robot robot, int spot)
        {
            AiLevels.Level level = LevelOf(robot.Alliance);
            bool defends = HiredToDefend(robot, spot);
            if (field.Game == Game.Crescendo) { if (hosting.Running) ai.Script(robot, defends); }
            else if (defends) ai.Defend(robot, levels.Defender);
            else if (level.Model(session.Setup.Duel)) ai.Play(robot, level, session.Setup.Duel);
            else if (hosting.Running) ai.Script(robot); // otherwise it starts with the match
        }

        bool HiredToDefend(Robot robot, int spot)
        {
            bool taken = field.Robots.Any(r => r != robot && r.Alliance == robot.Alliance && r.Defends);
            return CanDefend && !taken && session.Setup.Defends(robot.Alliance) && (hosting.Running || spot == LastAiSpot(robot.Alliance));
        }

        /// <summary>Puts names on the robots people drive, and says who came and went.</summary>
        void NoteDrivers()
        {
            for (int i = 0; i < cast.Length; i++)
            {
                if (cast[i] == null) continue;
                Player who = session.DriverOf(i);
                string name = who?.name;
                if (Stage == GameStage.Playing && name != drivers[i])
                    display.Message(name != null ? $"{name} is back" : $"{drivers[i]} left, the AI takes over", Ui.Of(cast[i].Alliance));
                drivers[i] = name;
                tags.Set(cast[i], name, i == session.SpotOf(session.Me));
            }
            display.NameRobots(cast.Zip(drivers, (robot, name) => (robot, name)).Where(d => d.robot && d.name != null).ToDictionary(d => d.robot, d => d.name));
        }

        void UpdateOnline()
        {
            if (cast == null) return;
            if (Stage == GameStage.Paused)
            {
                driver.LetGo();
                Match m = field.Match;
                if (m.Phase == MatchPhase.Finished) finishedFor += Time.deltaTime;
                if (finishedFor > 1.5f) { lobbySide = null; Results(); }
            }
            if (following && following.Ready && following.Silence > 1.5f && Time.unscaledTime > nextWarning && Stage == GameStage.Playing)
            {
                nextWarning = Time.unscaledTime + 1f;
                display.Message("Waiting for the host", Ui.Amber, 1.2f);
            }
        }

        void LateUpdate()
        {
            // After the camera has moved, or names would lag behind their robots.
            if (tags != null) tags.Update(Camera.main, view.Target != null && Stage != GameStage.Results && Stage != GameStage.Paused);
        }

        void PauseOnline()
        {
            Stage = GameStage.Paused;
            Ui.Show(display.Root, false);
            PauseOnlineMenu();
        }

        void PauseOnlineMenu()
        {
            menu.Begin("MENU", following ? $"The match goes on   {following.Delay * 1000f:0} ms to the host and back" : "The match goes on", Resume)
                .Button("Resume", "", Resume)
                .Button("Settings", "Graphics, sound, announcer and camera.", () => SettingsMenu(PauseOnlineMenu));
            if (session.IsHost) menu.Button("Back to the lobby", "Ends this match for everyone.", session.ReturnToLobby);
            menu.Button("Leave", session.IsHost ? "Ends the game for everyone." : "The AI takes your robot. You can come back with the code.", LeaveOnline);
            ShowControls();
        }

        void LeaveOnline() => Online.Online.Leave(); // closing the session goes back to the menu

        void OnlineResults(string heading)
        {
            string score = $"Blue {field.Match.Total(Alliance.Blue)}, red {field.Match.Total(Alliance.Red)}";
            if (session.IsHost)
                menu.Begin(heading, score, null)
                    .Button("Play again", () => session.Waiting ?? "Same robots and settings, new layout.", session.StartMatch)
                    .Button("Back to the lobby", "Everyone can choose another robot.", session.ReturnToLobby)
                    .Button("Leave", "Ends the game for everyone.", LeaveOnline);
            else menu.Begin(heading, score, null).Button("Leave", "Stay here to play again. The host starts the next match.", LeaveOnline);
        }
    }
}
