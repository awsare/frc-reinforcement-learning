using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace FrcRl.EditorTools
{
    /// <summary>Builds the game as a program you can double-click.</summary>
    public static class GameBuild
    {
        [MenuItem("FRC/Build Game")]
        public static void Build()
        {
            bool mac = Application.platform == RuntimePlatform.OSXEditor;
            string folder = System.Environment.GetEnvironmentVariable("FRC_GAME_BUILD");
            if (string.IsNullOrEmpty(folder)) folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../../build/game"));
            string path = Path.Combine(folder, mac ? "Rapid React.app" : "Rapid React.exe");
            string name = PlayerSettings.productName;
            FullScreenMode mode = PlayerSettings.fullScreenMode;
            bool splash = PlayerSettings.SplashScreen.show;
            try
            {
                PlayerSettings.productName = "Rapid React";
                PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
                PlayerSettings.defaultIsNativeResolution = true;
                PlayerSettings.resizableWindow = true;
                PlayerSettings.SplashScreen.show = false;
                BuildSummary result = BuildPipeline.BuildPlayer(new[] { SceneBuilder.PlayScenePath, SceneBuilder.CrescendoPlayScenePath }, path, mac ? BuildTarget.StandaloneOSX : BuildTarget.StandaloneWindows64, BuildOptions.None).summary;
                Debug.Log($"Game: {result.result}, {result.totalSize / 1e6:0} MB, {path}");
                if (Application.isBatchMode && result.result != BuildResult.Succeeded) EditorApplication.Exit(1);
            }
            finally
            {
                PlayerSettings.productName = name;
                PlayerSettings.fullScreenMode = mode;
                PlayerSettings.SplashScreen.show = splash;
            }
        }
    }
}
