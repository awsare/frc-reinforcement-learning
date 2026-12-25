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
    /// </summary>
    public class Benchmark : MonoBehaviour
    {
        const float Warmup = 2.5f, Length = 7f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Check()
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-benchmark");
            if (i < 0 || i + 1 >= args.Length) return;
            var go = new GameObject("Benchmark");
            DontDestroyOnLoad(go);
            go.AddComponent<Benchmark>().StartCoroutine(go.GetComponent<Benchmark>().Run(args[i + 1]));
        }

        IEnumerator Run(string folder)
        {
            Directory.CreateDirectory(folder);
            PlayOptions.Remember = false;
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
