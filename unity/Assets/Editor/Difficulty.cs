using System;
using System.IO;
using System.Linq;
using FrcRl.Show;
using Unity.InferenceEngine;
using UnityEditor;
using UnityEngine;

namespace FrcRl.EditorTools
{
    /// <summary>
    /// Fills the game's difficulty settings from config/difficulty.json. Each level names a saved training
    /// generation, such as "solo/Robot-2249958", which is copied from the results folder into the project.
    /// </summary>
    public static class Difficulty
    {
        const string Folder = "Assets/Config/Models";

        [Serializable] class Entry { public string name, about, team, duel; }
        [Serializable] class Ladder { public Entry[] levels; }

        [MenuItem("FRC/Update Difficulty Levels")]
        public static void Fill()
        {
            string home = Environment.GetEnvironmentVariable("FRC_HOME");
            if (string.IsNullOrEmpty(home)) home = Path.GetFullPath(Path.Combine(Application.dataPath, "../.."));
            var ladder = JsonUtility.FromJson<Ladder>(File.ReadAllText(Path.Combine(home, "config/difficulty.json")));
            Directory.CreateDirectory(Folder);
            string[] wanted = ladder.levels.SelectMany(l => new[] { l.team, l.duel }).Where(m => !string.IsNullOrEmpty(m)).Distinct().ToArray();
            foreach (string model in wanted)
            {
                string from = Path.Combine(home, "results", Path.GetDirectoryName(model), "Robot", Path.GetFileName(model) + ".onnx");
                if (File.Exists(from)) File.Copy(from, PathOf(model), true);
                else if (!File.Exists(PathOf(model))) throw new FileNotFoundException($"No generation {from}");
            }
            foreach (string old in Directory.GetFiles(Folder, "*.onnx").Select(f => f.Replace('\\', '/')))
                if (!wanted.Select(PathOf).Contains(old)) AssetDatabase.DeleteAsset(old);
            AssetDatabase.Refresh();

            AiLevels levels = SceneBuilder.Levels();
            levels.Fill(ladder.levels.Select(l => new AiLevels.Level { name = l.name, about = l.about, team = Load(l.team), duel = Load(l.duel) }).ToArray());
            EditorUtility.SetDirty(levels);
            AssetDatabase.SaveAssets();
            Debug.Log($"Difficulty: {levels.Count} levels, {wanted.Length} generations");
        }

        static string PathOf(string model) => $"{Folder}/{model.Replace('/', ' ')}.onnx";

        static ModelAsset Load(string model)
        {
            if (string.IsNullOrEmpty(model)) return null;
            var asset = AssetDatabase.LoadAssetAtPath<ModelAsset>(PathOf(model));
            if (asset == null) throw new Exception($"{PathOf(model)} is not a model");
            return asset;
        }
    }
}
