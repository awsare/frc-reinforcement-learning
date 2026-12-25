using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace FrcRl.EditorTools
{
    /// <summary>Builds the windowless program that training runs many copies of.</summary>
    public static class TrainingBuild
    {
        [MenuItem("FRC/Build Training Program")]
        public static void Build()
        {
            bool mac = Application.platform == RuntimePlatform.OSXEditor;
            string folder = System.Environment.GetEnvironmentVariable("FRC_BUILD");
            if (string.IsNullOrEmpty(folder)) folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../../build"));
            string path = Path.Combine(folder, mac ? "mac/FrcRl.app" : "windows/FrcRl.exe");
            BuildSummary result = BuildPipeline.BuildPlayer(new[] { SceneBuilder.TrainingScenePath }, path,
                mac ? BuildTarget.StandaloneOSX : BuildTarget.StandaloneWindows64, BuildOptions.None).summary;
            Debug.Log($"Training program: {result.result}, {path}");
            if (Application.isBatchMode && result.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }
    }
}
