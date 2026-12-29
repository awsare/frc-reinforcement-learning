using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FrcRl.Online;
using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>
    /// Plays online without anybody at the controls, to test several copies of the game together:
    ///   "Rapid React.exe" -trial C:\some\folder -as Ann -host internet -players 3
    ///   "Rapid React.exe" -trial C:\some\folder -as Bo -profile bo
    /// The first makes a code (use "network" for an address instead) and leaves it in the folder for the others. A script
    /// drives everyone's robot. Each copy writes a report and pictures, then closes. With -quits, a player leaves during
    /// the match and comes back. With -size 2v1 on the host, the alliances have those sizes. With -quality High, the pictures look better.
    /// With -game crescendo on the host, everyone plays that.
    /// Matches are cut short, except with -full, which also waits longer for the others.
    /// </summary>
    [DefaultExecutionOrder(-3)] // after the scripts choose their commands and before the field uses them
    public class OnlineTrial : MonoBehaviour
    {

        string folder, me;
        readonly List<string> report = new List<string>();
        readonly List<float> own = new List<float>(), others = new List<float>(), frames = new List<float>();
        readonly Dictionary<Robot, List<Vector3>> paths = new Dictionary<Robot, List<Vector3>>();
        PlayGame game;
        bool counting, full;
        int checks;
        float patience = 60f;

        static string Argument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Check()
        {
            if (Argument("-trial") == null) return;
            var go = new GameObject("Online trial");
            DontDestroyOnLoad(go);
            var t = go.AddComponent<OnlineTrial>();
            t.folder = Argument("-trial");
            t.me = Argument("-as") ?? "Nobody";
            t.full = Environment.GetCommandLineArgs().Contains("-full");
            if (t.full) t.patience = 600f;
            t.StartCoroutine(t.Run());
        }

        void Note(string what)
        {
            report.Add(FormattableString.Invariant($"{Time.realtimeSinceStartup:0.0}: {what}"));
            File.WriteAllLines(Path.Combine(folder, me + ".txt"), report);
        }

        IEnumerator Until(Func<bool> done, string what)
        {
            for (float limit = Time.realtimeSinceStartup + patience; !(Find() && done());)
            {
                if (Time.realtimeSinceStartup > limit)
                {
                    Note($"FAILED waiting for {what}. Menu {game?.Menu?.Title}, stage {game?.Stage}, session {game?.Session?.Stage} {game?.Session?.Ending}");
                    yield return Picture("failed");
                    Application.Quit(1);
                    while (true) yield return null;
                }
                yield return null;
            }
            Note(what);
        }

        bool Find() => game != null || (game = FindAnyObjectByType<PlayGame>()) != null;

        IEnumerator Picture(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, $"{me} {name}.png"));
            yield return null;
            yield return null;
        }

        void Update()
        {
            Press();
            if (!counting) return;
            frames.Add(Time.unscaledDeltaTime);
        }

        void FixedUpdate() => Press();

        /// <summary>The scripts know nothing of skill checks, so this answers them: most of them well, every fourth one too late.</summary>
        void Press()
        {
            if (!game || !game.Player || !game.Player.Driver.enabled) return;
            SkillCheck check = game.Player.Climber.Check;
            RobotCommand c = game.Player.Command;
            c.press = check.showing && check.count % 4 != 3 && check.needle > check.zone + 0.5f * SkillCheck.GreatZone;
            game.Player.Command = c;
            if (check.count == checks) return;
            checks = check.count;
            if (check.outcome != SkillCheck.Outcome.None) Note($"skill check: {check.outcome}");
        }

        void LateUpdate()
        {
            if (!counting || !game || !game.Player) return;
            foreach (Robot r in game.Player.Field.Robots)
            {
                if (r == game.Player) continue;
                if (!paths.TryGetValue(r, out List<Vector3> path)) paths[r] = path = new List<Vector3>();
                path.Add(r.transform.position);
            }
        }

        /// <summary>How unevenly the other robots moved on this screen: how far their speed was from its average around then.</summary>
        float Shake()
        {
            const int around = 7;
            var all = new List<float>();
            foreach (List<Vector3> path in paths.Values)
                for (int k = around + 1; k < path.Count - around && k < frames.Count - around; k++)
                {
                    float time = 0f;
                    for (int j = -around; j <= around; j++) time += frames[k + j];
                    Vector3 mean = (path[k + around] - path[k - around - 1]) / time;
                    if (mean.magnitude > 0.3f) all.Add(((path[k] - path[k - 1]) / frames[k] - mean).magnitude);
                }
            return Share(all, 0.9f);
        }

        IEnumerator Run()
        {
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += (text, trace, type) => { if (type == LogType.Exception || type == LogType.Error) Note($"{type}: {text} {trace}"); };
            PlayOptions.ForTrial();
            string host = Argument("-host"), codeFile = Path.Combine(folder, "code.txt");
            yield return new WaitForSeconds(2f);
            yield return Until(() => true, "started");
            PlayOptions.Name = me;
            game.SetQuality(Enum.TryParse(Argument("-quality"), out Quality wanted) ? wanted : Quality.Fast);
            if (host != null)
            {
                PlayOptions.Internet = host == "internet";
                game.SendMessage("OnlineMenu");
                yield return new WaitForSeconds(0.5f);
                yield return Picture("0 online");
                game.SendMessage("Host");
                yield return Until(() => game.Session != null && game.Menu.Title == "LOBBY", "in the lobby");
                File.WriteAllText(codeFile + ".new", game.Session.Code);
                File.Move(codeFile + ".new", codeFile);
                int players = int.Parse(Argument("-players") ?? "2");
                yield return Until(() => game.Session.Players.Count == players, $"{players} players");
                if (Argument("-size") is string size)
                {
                    game.SendMessage("ChooseMatch", 1);
                    Setup setup = game.Session.Setup;
                    (setup.blueRobots, setup.redRobots) = (size[0] - '0', size[2] - '0');
                    game.Session.Change(setup);
                    game.SendMessage("ShowLobby");
                }
            }
            else
            {
                yield return Until(() => File.Exists(codeFile), "a code");
                yield return Join(File.ReadAllText(codeFile));
            }
            yield return new WaitForSeconds(1.5f);
            yield return Picture("1 lobby");
            if (host != null) game.Session.StartMatch();
            yield return Match(1, true);
            if (host != null) game.Session.StartMatch();
            yield return Until(() => game.Stage != GameStage.Results, "leaving the results");
            yield return Match(2, false);
            if (host != null)
            {
                game.Session.ReturnToLobby();
                yield return Until(() => game.Stage == GameStage.Menu && game.Menu.Title == "LOBBY", "back in the lobby");
                yield return new WaitForSeconds(2f);
                Online.Online.Leave();
            }
            else yield return Until(() => game.Stage == GameStage.Menu && game.Session == null, "hearing that the host left");
            yield return new WaitForSeconds(1f);
            yield return Picture("6 end");
            Note("done");
            Application.Quit();
        }

        IEnumerator Join(string code)
        {
            game.SendMessage("Join", code);
            yield return Until(() => game.Session != null && game.Session.Stage != Stage.Connecting, "let in");
        }

        IEnumerator Match(int number, bool pictures)
        {
            yield return Until(() => game.Stage == GameStage.Intro || game.Stage == GameStage.Playing, $"match {number} loading");
            yield return Until(() => game.Stage == GameStage.Playing, $"match {number} starting");
            Field field = Drive();
            if (pictures) yield return Picture("2 start");
            own.Clear(); others.Clear(); frames.Clear(); paths.Clear();
            counting = true;
            yield return new WaitForSeconds(8f);
            if (pictures) yield return Picture("3 match");
            if (pictures && Environment.GetCommandLineArgs().Contains("-quits"))
            {
                counting = false;
                string code = game.Session.Code;
                Online.Online.Leave();
                yield return Until(() => game.Stage == GameStage.Menu && game.Session == null, "out of the match");
                yield return new WaitForSeconds(3f);
                yield return Join(code);
                yield return Until(() => game.Stage == GameStage.Playing, "back in the match");
                field = Drive();
                frames.Clear(); paths.Clear();
                counting = true;
            }
            yield return new WaitForSeconds(9f);
            if (pictures) yield return Picture("4 match");
            game.SendMessage("Pause");
            yield return new WaitForSeconds(1f);
            if (pictures) yield return Picture("4 pause");
            game.SendMessage("Resume");
            if (game.Hosting && !full) field.Match.SkipTo(number == 1 ? 22f : 2f);
            yield return Until(() => game.Stage == GameStage.Results, "results");
            counting = false;
            Match m = field.Match;
            Note($"match {number}: blue {m.Total(Alliance.Blue)} ({m.CargoPoints(Alliance.Blue)} cargo, {m.HangPoints(Alliance.Blue)} hang, {m.FoulPoints(Alliance.Blue)} fouls), red {m.Total(Alliance.Red)} ({m.CargoPoints(Alliance.Red)} cargo, {m.HangPoints(Alliance.Red)} hang, {m.FoulPoints(Alliance.Red)} fouls)");
            Note(FormattableString.Invariant($"{frames.Count / frames.Sum():0} fps, longest frame {frames.Max() * 1000f:0} ms, other robots shake {Shake():0.00} m/s"));
            if (game.Following) Note(FormattableString.Invariant($"delay {game.Following.Delay * 1000f:0} ms, at most {game.Following.LongestReplay} steps played again, own robot corrected {Share(own, 0.5f):0.0} mm half the time, {Share(own, 0.95f):0} mm 95%, others {Share(others, 0.5f):0.0} and {Share(others, 0.95f):0} mm"));
            yield return new WaitForSeconds(1f);
            if (pictures) yield return Picture("5 results");
            yield return new WaitForSeconds(1.5f);
        }

        /// <summary>Hands this player's robot to the script. It sees and does only what a person here could.</summary>
        Field Drive()
        {
            FindAnyObjectByType<PlayerDriver>().Autopilot = true;
            game.Player.Driver.enabled = true;
            if (game.Following) game.Following.Corrected += (robot, by) => (robot == game.Player ? own : others).Add(by * 1000f);
            return game.Player.Field;
        }

        static float Share(List<float> all, float share) => all.Count == 0 ? 0f : all.OrderBy(x => x).ElementAt((int)(share * (all.Count - 1)));
    }
}
