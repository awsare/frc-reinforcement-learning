using System;
using System.IO;
using System.Linq;
using FrcRl.Show;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.UIElements;

namespace FrcRl.EditorTools
{
    /// <summary>Everything that reacts to a match: big screens, sound, effects and the announcer.</summary>
    static class ShowBuilder
    {
        public static readonly string[] Names = { "Comet", "Badger", "Glacier", "Viper", "Rhino", "Ember" };

        const string Sounds = "Assets/Art/Sounds/", Voice = "Assets/Art/Announcer/", Ui = SceneBuilder.Generated + "/UI";

        [Serializable] class Script { public Entry[] lines; }
        [Serializable] class Entry { public string file, key, text, like; public float[] beats; }

        static PanelSettings screenPanel, overlayPanel;
        static AnnouncerLines announcerLines;

        /// <summary>Makes the shared files the show needs. Runs once per build, after the materials.</summary>
        public static void MakeAssets()
        {
            AssetDatabase.CreateFolder(SceneBuilder.Generated, "UI");
            var picture = new RenderTexture(BigScreen.Width, BigScreen.Height, 0, GraphicsFormat.R8G8B8A8_SRGB) { name = "Big screen picture", useMipMap = true, autoGenerateMips = true, anisoLevel = 4 };
            AssetDatabase.CreateAsset(picture, Ui + "/Big screen picture.renderTexture");
            Look.Screen.SetTexture("_EmissiveColorMap", picture);
            UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(Look.Screen);

            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>("Assets/Art/UI/Theme.tss");
            screenPanel = ScriptableObject.CreateInstance<PanelSettings>();
            screenPanel.themeStyleSheet = theme;
            screenPanel.targetTexture = picture;
            screenPanel.scaleMode = PanelScaleMode.ConstantPixelSize;
            screenPanel.clearColor = true;
            AssetDatabase.CreateAsset(screenPanel, Ui + "/Big screen panel.asset");

            overlayPanel = ScriptableObject.CreateInstance<PanelSettings>();
            overlayPanel.themeStyleSheet = theme;
            overlayPanel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            overlayPanel.referenceResolution = new Vector2Int(1920, 1080);
            overlayPanel.match = 1f; // keep the size by height, so wide windows show more instead of bigger
            overlayPanel.sortingOrder = 10;
            AssetDatabase.CreateAsset(overlayPanel, Ui + "/Overlay panel.asset");

            announcerLines = ScriptableObject.CreateInstance<AnnouncerLines>();
            if (File.Exists(Voice + "lines.json"))
                announcerLines.Fill(JsonUtility.FromJson<Script>(File.ReadAllText(Voice + "lines.json")).lines.Select(l => new AnnouncerLines.Line
                {
                    key = l.key, text = l.text, like = l.like, beats = l.beats,
                    clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Voice + l.file + ".ogg"),
                }).ToArray());
            AssetDatabase.CreateAsset(announcerLines, Ui + "/Announcer lines.asset");
            Debug.Log($"ShowBuilder: {announcerLines.Count} announcer lines, {announcerLines.All.Count(l => l.clip == null)} without sound");
        }

        public static PanelSettings OverlayPanel => overlayPanel;

        public static ShowDirector Build(GameObject arena, Field field)
        {
            var root = new GameObject("Show");
            Crowd crowd = arena.GetComponentInChildren<Crowd>();

            var screen = new GameObject("Big screen");
            screen.transform.SetParent(root.transform);
            screen.AddComponent<UIDocument>().panelSettings = screenPanel;
            screen.AddComponent<BigScreen>().Configure(field);

            var booth = Child<SoundBooth>(root, "Sound booth");
            AudioClip[] Clips(params string[] names) => names.Select(n => AssetDatabase.LoadAssetAtPath<AudioClip>($"{Sounds}{n}.ogg") ?? AssetDatabase.LoadAssetAtPath<AudioClip>($"{Sounds}{n}.wav")).ToArray();
            booth.Configure(crowd, Clips("Crowd", "Applause"), Clips("Menu move", "Menu select", "Menu back", "Points", "Foul"),
                Clips("Shoot", "Ball", "Latch"), Clips("Bumper", "Clunk"), Clips("Hit heavy", "Hit metal", "Hit frame"));

            var effects = Child<Effects>(root, "Effects");
            effects.Configure(Look.Spark, Look.BlueTrail, Look.RedTrail, Look.BlueConfetti, Look.RedConfetti, Look.WhiteConfetti);

            Child<Announcer>(root, "Announcer").Configure(field, announcerLines, booth);

            Renderer[] Ring(string name) => field.GetComponentsInChildren<Transform>().Where(t => t.name == name).SelectMany(t => t.GetComponentsInChildren<Renderer>()).Distinct().ToArray();
            var director = root.AddComponent<ShowDirector>();
            director.Configure(field, crowd, arena.GetComponentInChildren<LightShow>(), booth, effects, Ring("Upper lights"), Ring("Lower lights"));
            return director;
        }

        static T Child<T>(GameObject root, string name) where T : Component
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform);
            return go.AddComponent<T>();
        }
    }
}
