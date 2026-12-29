using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>
    /// Measures the frame rate at every quality setting: "Rapid React.exe" -benchmark C:\some\folder
    /// Plays an AI match, writes speed.txt and one picture per setting there, then closes the game.
    /// With -pictures instead, it saves a picture of every screen. With -freezes, it starts two matches and writes down
    /// every frame that took too long, in freezes.txt. Add -game crescendo to do the same in that game.
    /// </summary>
    public class Benchmark : MonoBehaviour
    {
        const float Warmup = 2.5f, Length = 7f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Check()
        {
            string[] args = Environment.GetCommandLineArgs();
            int tour = Array.IndexOf(args, "-pictures"), freezes = Array.IndexOf(args, "-freezes"), i = tour >= 0 ? tour : freezes >= 0 ? freezes : Array.IndexOf(args, "-benchmark");
            if (i < 0 || i + 1 >= args.Length) return;
            var go = new GameObject("Benchmark");
            DontDestroyOnLoad(go);
            var b = go.AddComponent<Benchmark>();
            b.StartCoroutine(tour >= 0 ? b.Tour(args[i + 1]) : freezes >= 0 ? b.Freezes(args[i + 1]) : b.Run(args[i + 1]));
        }

        IEnumerator Tour(string folder)
        {
            Directory.CreateDirectory(folder);
            PlayOptions.ForTrial();
            PlayOptions.Captions = PlayOptions.Map = true;
            yield return new WaitForSeconds(3f);
            PlayGame game = FindAnyObjectByType<PlayGame>();
            game.SetQuality(Quality.High);
            yield return new WaitForSeconds(1f);
            yield return Picture(folder, "1 menu");
            Alliance side = PlayOptions.Side;
            PlayOptions.Side = side == Alliance.Blue ? Alliance.Red : Alliance.Blue;
            game.SendMessage("SetupMenu", MatchKind.Duel);
            yield return new WaitForSeconds(0.8f);
            yield return Picture(folder, "1 menu, other alliance");
            PlayOptions.Side = side;
            foreach (var (page, name, what) in new (string, string, object)[] { ("SetupMenu", "2 setup", MatchKind.Team), ("SettingsMenu", "3 settings", (Action)(() => { })), ("ControlsMenu", "4 controls", null) })
            {
                game.SendMessage(page, what, SendMessageOptions.DontRequireReceiver);
                yield return new WaitForSeconds(0.8f);
                yield return Picture(folder, name);
            }
            PlayGame.StartNow(MatchKind.Team);
            yield return new WaitForSeconds(2f);
            while ((game = FindAnyObjectByType<PlayGame>()) == null || game.Stage != GameStage.Intro) yield return null;
            Match match = FindAnyObjectByType<Field>().Match;
            while (game.Stage != GameStage.Playing)
            {
                yield return null;
                if (GameDisplay.Counting != "2") continue;
                yield return new WaitForSeconds(0.35f);
                yield return Picture(folder, "5 countdown");
            }
            yield return new WaitForSeconds(9f);
            yield return Picture(folder, "6 match");
            yield return new WaitForSeconds(9f);
            yield return Picture(folder, "7 match");
            // The follow camera at a few places, driving back toward the driver stations.
            int shot = 0;
            bool notes = PlayOptions.Game == Game.Crescendo;
            Vector3[] spots = notes
                ? new[] { new Vector3(-2.6f, 0f, 0.4f), new Vector3(-6.2f, 0f, 1.5f), new Vector3(-6.45f, 0f, 3.2f) } // before the stage, the speaker and the amp
                : new[] { new Vector3(-2.2f, 0f, 1.6f), new Vector3(-4.4f, 0f, -1.2f), new Vector3(-7.2f, 0f, 0.6f) };
            foreach (Vector3 spot in spots)
            {
                Rigidbody body = game.Player.Body;
                body.position = new Vector3(spot.x, body.position.y, spot.z);
                for (float t = 0f; t < 0.6f; t += Time.deltaTime)
                {
                    if (!notes && spot.x > -7f) body.linearVelocity = new Vector3(spot.x, 0f, spot.z).normalized * 2.2f;
                    yield return null;
                }
                yield return Picture(folder, $"7 camera {++shot}");
            }
            match.SkipTo(30.5f);
            yield return new WaitForSeconds(1.4f);
            yield return Picture(folder, "8 endgame");
            yield return HangTour(folder, game);
            yield return Picture(folder, "9 last seconds");
            game.SendMessage("Pause");
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Picture(folder, "10 pause");
            game.SendMessage("Resume");
            while (game.Stage != GameStage.Results) yield return null;
            yield return new WaitForSeconds(0.8f);
            yield return Picture(folder, "11 results");
            Application.Quit();
        }

        /// <summary>Hangs the player's robot, with a picture of the first skill check, and circles the hangar or stage.</summary>
        IEnumerator HangTour(string folder, PlayGame game)
        {
            Robot robot = game.Player;
            var driver = FindAnyObjectByType<PlayerDriver>();
            var view = FindAnyObjectByType<PlayCamera>();
            driver.Autopilot = true;
            Vector3 start = robot.Field.Game == Game.Crescendo ? robot.Climber.Site.Middle + Vector3.right * 1.6f : robot.Field.HangarFor(robot.Alliance).Point(1.7f, 2.4f);
            robot.Teleport(start, Quaternion.Euler(0f, 90f, 0f));
            int shot = 0;
            float turned = 0f;
            bool check = false;
            for (float t = 0f; t < 19f; t += Time.deltaTime)
            {
                SkillCheck c = robot.Climber.Check;
                robot.Command = new RobotCommand { climb = ClimbCommand.Up, press = c.showing && c.needle > c.zone + 0.5f * SkillCheck.GreatZone };
                if (c.showing && c.needle > 0.25f && !check)
                {
                    check = true;
                    yield return Picture(folder, "8 skill check");
                }
                bool turn = t > 6f && turned < 0.7f * shot;
                view.Orbit = turn ? 1f : 0f;
                if (turn) turned += Time.deltaTime;
                else if (t > 6f + 2f * shot && shot < 5) yield return Picture(folder, $"8 hang {++shot}");
                yield return null;
            }
            driver.Autopilot = false;
        }

        IEnumerator Freezes(string folder)
        {
            const float TooLong = 0.05f;
            Directory.CreateDirectory(folder);
            PlayOptions.ForTrial();
            yield return new WaitForSeconds(4f);
            var report = new List<string>();
            foreach (string name in new[] { "first match", "second match" })
            {
                PlayGame.StartNow(MatchKind.Team);
                yield return null;
                yield return null;
                PlayGame game = null;
                float playing = 0f, longest = 0f;
                while (playing < 6f)
                {
                    yield return null;
                    if (game == null && (game = FindAnyObjectByType<PlayGame>()) == null) continue;
                    if (game.Stage == GameStage.Playing) playing += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                    if (game.Stage != GameStage.Intro && game.Stage != GameStage.Playing || Time.unscaledDeltaTime < TooLong) continue;
                    longest = Mathf.Max(longest, Time.unscaledDeltaTime);
                    report.Add(FormattableString.Invariant($"{name}: {Time.unscaledDeltaTime * 1000f:0} ms, {game.Stage}, countdown \"{GameDisplay.Counting}\", {playing:0.0} s into the match, at {Time.realtimeSinceStartup:0.00}"));
                }
                report.Add(FormattableString.Invariant($"{name}: longest frame {longest * 1000f:0} ms"));
            }
            File.WriteAllLines(Path.Combine(folder, "freezes.txt"), report);
            Application.Quit();
        }

        IEnumerator Run(string folder)
        {
            Directory.CreateDirectory(folder);
            PlayOptions.ForTrial();
            var report = new List<string> { $"{SystemInfo.graphicsDeviceName}, {SystemInfo.processorType}, {Screen.width}x{Screen.height}, {SystemInfo.graphicsDeviceType}" };
            yield return new WaitForSeconds(3f);
            yield return Picture(folder, "menu");
            PlayGame.StartNow(MatchKind.Watch);
            yield return new WaitForSeconds(2f);
            PlayGame game;
            while ((game = FindAnyObjectByType<PlayGame>()) == null || game.Stage != GameStage.Playing) yield return null;
            yield return new WaitForSeconds(4f);
            foreach (Quality q in Enum.GetValues(typeof(Quality)))
            {
                game.SetQuality(q);
                QualitySettings.vSyncCount = 0;
                yield return new WaitForSeconds(Warmup);
                var frames = new List<float>();
                for (float until = Time.realtimeSinceStartup + Length; Time.realtimeSinceStartup < until;) { yield return null; frames.Add(Time.unscaledDeltaTime); }
                float[] slowest = frames.OrderByDescending(f => f).Take(Mathf.Max(1, frames.Count / 100)).ToArray();
                report.Add($"{q}: {frames.Count / frames.Sum():0} fps, slowest 1% {1f / slowest.Average():0} fps");
                yield return Picture(folder, q.ToString());
            }
            File.WriteAllLines(Path.Combine(folder, "speed.txt"), report);
            Application.Quit();
        }

        static IEnumerator Picture(string folder, string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
            yield return null;
            yield return null;
        }
    }
}
