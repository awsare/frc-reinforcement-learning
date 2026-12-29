using System.IO;
using System.Linq;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FrcRl.EditorTools
{
    /// <summary>Renders still images of the scene without opening the editor window.</summary>
    public static class Snapshots
    {
        /// <summary>Builds the scenes and saves pictures to the folder in the FRC_SNAPSHOTS environment variable.</summary>
        public static void BuildAndCapture()
        {
            SceneBuilder.BuildAll();
            Capture();
        }

        /// <summary>Saves the same pictures of the scenes as they are.</summary>
        public static void Capture()
        {
            string folder = System.Environment.GetEnvironmentVariable("FRC_SNAPSHOTS");
            if (string.IsNullOrEmpty(folder)) return;
            Directory.CreateDirectory(folder);
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath);
            Shot(folder, "angled", ViewCamera.AngledPosition, ViewCamera.AngledRotation, ViewCamera.FieldView);
            Shot(folder, "top", ViewCamera.TopPosition, ViewCamera.TopRotation, ViewCamera.FieldView);
            LookAt(folder, "hub", new Vector3(-3.4f, 2.6f, -4.6f), new Vector3(0f, 1.2f, 0f), 42f);
            LookAt(folder, "hangar", new Vector3(-2.2f, 2.6f, -1.2f), new Vector3(-6.8f, 0.8f, 2.6f), 55f);
            LookAt(folder, "robot", new Vector3(-2.2f, 1.3f, -3.6f), new Vector3(-0.7f, 0.4f, -1.8f), 36f);
            LookAt(folder, "terminal", new Vector3(-4.2f, 1.9f, -0.6f), new Vector3(-7.4f, 0.4f, -3.1f), 50f);

            EditorSceneManager.OpenScene(SceneBuilder.CrescendoScenePath);
            Shot(folder, "crescendo angled", ViewCamera.AngledPosition, ViewCamera.AngledRotation, ViewCamera.FieldView);
            Shot(folder, "crescendo top", ViewCamera.TopPosition, ViewCamera.TopRotation, ViewCamera.FieldView);
            LookAt(folder, "crescendo speaker", new Vector3(-3.6f, 2.2f, 1.6f), new Vector3(-8.2f, 1.2f, 1.9f), 58f);
            LookAt(folder, "crescendo amp", new Vector3(-4.4f, 1.6f, 1.4f), new Vector3(-6.4f, 0.8f, 4.1f), 50f);
            LookAt(folder, "crescendo stage", new Vector3(-0.2f, 2.2f, -3.6f), new Vector3(-3.4f, 0.9f, 0f), 50f);
            LookAt(folder, "crescendo source", new Vector3(4.6f, 1.9f, -0.8f), new Vector3(7.3f, 0.7f, -3.6f), 52f);
            Transform robot = Object.FindObjectsByType<Robot>().OrderBy(r => r.name).First().transform;
            LookAt(folder, "crescendo robot", robot.TransformPoint(new Vector3(1.1f, 0.95f, 1.5f)), robot.TransformPoint(new Vector3(0f, 0.28f, 0f)), 36f);
            LookAt(folder, "crescendo robot back", robot.TransformPoint(new Vector3(-1.4f, 0.8f, -1.2f)), robot.TransformPoint(new Vector3(0f, 0.28f, 0f)), 36f);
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
