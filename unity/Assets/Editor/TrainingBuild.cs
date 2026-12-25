using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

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
            // Training never draws anything, so leave the renderer and its shaders out. This also builds much faster.
            // Remembered by path because the build unloads it.
            string renderer = AssetDatabase.GetAssetPath(GraphicsSettings.defaultRenderPipeline);
            GraphicsSettings.defaultRenderPipeline = null;
            BuildSummary result;
            try
            {
                result = BuildPipeline.BuildPlayer(new[] { SceneBuilder.TrainingScenePath }, path,
                mac ? BuildTarget.StandaloneOSX : BuildTarget.StandaloneWindows64, BuildOptions.None).summary;
            }
            finally
            {
                GraphicsSettings.defaultRenderPipeline = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(renderer);
                EditorUtility.SetDirty(GraphicsSettings.GetGraphicsSettings());
                AssetDatabase.SaveAssets();
            }
            Debug.Log($"Training program: {result.result}, {path}");
            if (Application.isBatchMode && result.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }
    }
}
