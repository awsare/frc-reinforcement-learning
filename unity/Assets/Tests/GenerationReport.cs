using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Unity.InferenceEngine;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace FrcRl.Tests
{
    /// <summary>
    /// Not a test: plays every saved generation, and the scripts, through the same matches and writes the
    /// results for training/graph.py. The opponents are scripted, or a saved generation. Started by training/report.py.
    /// </summary>
    [Explicit]
    public class GenerationReport
    {
        [UnityTest]
        [Timeout(1700000)]
        public IEnumerator PlayEveryGeneration()
        {
            string path = Environment.GetEnvironmentVariable("FRC_REPORT");
            string[] shape = (Environment.GetEnvironmentVariable("FRC_REPORT_MATCHES") ?? "1v0x4").Split('v', 'x');
            int blue = int.Parse(shape[0]), red = int.Parse(shape[1]), count = int.Parse(shape[2]);
            string opponent = Environment.GetEnvironmentVariable("FRC_REPORT_OPPONENT");
            string[] players = (Environment.GetEnvironmentVariable("FRC_REPORT_PLAYERS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
            ModelAsset[] all = Resources.LoadAll<ModelAsset>("Generations").OrderBy(m => m.name, StringComparer.Ordinal).ToArray();
            ModelAsset[] models = all.Where(m => players.Length == 0 || players.Contains(m.name)).ToArray();

            Time.captureDeltaTime = 0.3f;
            TrainingArena arena = null;
            void Hold(Scene s, LoadSceneMode m)
            {
                arena = UnityEngine.Object.FindAnyObjectByType<TrainingArena>();
                arena.enabled = false;
            }
            SceneManager.sceneLoaded += Hold;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Generated/Training.unity", new LoadSceneParameters(LoadSceneMode.Single));
            SceneManager.sceneLoaded -= Hold;

            var lines = new List<string> { "player,seed,points,cargo,hang,fouls,shots,hits,opponent" };
            int playing = 0;
            var opponents = new Lineup { robots = red, scripted = string.IsNullOrEmpty(opponent) };
            if (!opponents.scripted) opponents.model = all.First(m => m.name == opponent);
            foreach (ModelAsset model in models.Prepend(null))
                for (int seed = 1; seed <= count; seed++)
                {
                    string player = model ? model.name : "scripted";
                    int start = seed;
                    var lineup = new Lineup { robots = blue, scripted = !model, model = model };
                    bool counted = false;
                    playing++;
                    arena.AddField(lineup, opponents, start, 1000f).MatchFinished += match =>
                    {
                        if (counted) return;
                        counted = true;
                        playing--;
                        Match m = match.Field.Match;
                        (int shots, int hits) = match.Shooting(Alliance.Blue);
                        lines.Add($"{player},{start},{m.Total(Alliance.Blue)},{m.CargoPoints(Alliance.Blue)},{m.HangPoints(Alliance.Blue)},{m.FoulPoints(Alliance.Red)},{shots},{hits},{m.Total(Alliance.Red)}");
                    };
                }
            arena.enabled = true;
            while (playing > 0) yield return new WaitForFixedUpdate();
            Time.captureDeltaTime = 0f;
            if (!string.IsNullOrEmpty(path)) File.WriteAllLines(path, lines);
            foreach (var player in lines.Skip(1).Select(l => l.Split(',')).GroupBy(l => l[0]).OrderBy(g => g.Key, StringComparer.Ordinal))
                Debug.Log($"RESULT {player.Key}: points {player.Average(l => int.Parse(l[2])):0.0}, cargo {player.Average(l => int.Parse(l[3])):0.0}, hang {player.Average(l => int.Parse(l[4])):0.0}, shots {player.Average(l => int.Parse(l[6])):0.0}, hits {player.Average(l => int.Parse(l[7])):0.0}, opponent {player.Average(l => int.Parse(l[8])):0.0}");
        }
    }
}
