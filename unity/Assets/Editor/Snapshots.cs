using System.IO;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FrcRl.EditorTools
{
    /// <summary>Renders still images of the scene without opening the editor window.</summary>
    public static class Snapshots
    {
        /// <summary>Builds the scene and saves pictures to the folder in the FRC_SNAPSHOTS environment variable.</summary>
        public static void BuildAndCapture()
        {
            SceneBuilder.BuildAll();
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath);
            string folder = System.Environment.GetEnvironmentVariable("FRC_SNAPSHOTS");
            if (string.IsNullOrEmpty(folder)) return;
            Shot(folder, "angled", ViewCamera.AngledPosition, ViewCamera.AngledRotation, ViewCamera.FieldView);
            Shot(folder, "top", ViewCamera.TopPosition, ViewCamera.TopRotation, ViewCamera.FieldView);
            LookAt(folder, "hub", new Vector3(-3.4f, 2.6f, -4.6f), new Vector3(0f, 1.2f, 0f), 42f);
            LookAt(folder, "hangar", new Vector3(-2.2f, 2.6f, -1.2f), new Vector3(-6.8f, 0.8f, 2.6f), 55f);
            LookAt(folder, "robot", new Vector3(-2.2f, 1.3f, -3.6f), new Vector3(-0.7f, 0.4f, -1.8f), 36f);
            LookAt(folder, "terminal", new Vector3(-4.2f, 1.9f, -0.6f), new Vector3(-7.4f, 0.4f, -3.1f), 50f);
        }

        static void LookAt(string folder, string name, Vector3 from, Vector3 to, float view) =>
            Shot(folder, name, from, Quaternion.LookRotation(to - from), view);

        static void Shot(string folder, string name, Vector3 position, Quaternion rotation, float view)
        {
            Camera cam = Camera.main;
            cam.transform.SetPositionAndRotation(position, rotation);
            cam.fieldOfView = view;
            var target = new RenderTexture(1600, 900, 24) { antiAliasing = 8 };
            cam.targetTexture = target;
            cam.Render();
            RenderTexture.active = target;
            var image = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
            cam.targetTexture = null;
            RenderTexture.active = null;
        }
    }
}
