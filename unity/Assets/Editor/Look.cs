using System.Collections.Generic;
using System.IO;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FrcRl.EditorTools
{
    /// <summary>Every material, plus the graphics settings they rely on.</summary>
    [NoAutoStaticsCleanup] // assets are reassigned on every build
    static class Look
    {
        const string Art = "Assets/Art/Textures/", Settings = "Assets/Config/Graphics";

        public static Material Carpet, Aluminum, Punched, Truss, Powder, Steel, Plate, Clear, Smoked, White, Black, Blue, Red, Yellow, Orange, Green, Rubber, Tread,
            BlueTape, RedTape, WhiteTape, BlackTape, BlueCloth, RedCloth, Drape, Floor, Seat, BlueCargo, RedCargo, Board,
            BlueGlow, RedGlow, WhiteGlow, GreenGlow, AmberGlow, Lens, Ribbon, BlueRibbon, RedRibbon, Screen, Goal,
            Spark, BlueTrail, RedTrail, BlueConfetti, RedConfetti, WhiteConfetti,
            Foam, Dark, Lamp, CrescendoRibbon, CrescendoBlueRibbon, CrescendoRedRibbon, CrescendoBanner;
        public static Material[] Numbers, Banners;

        // ---- Graphics settings ----

        /// <summary>Switches the project to the high-end renderer. Settings are only created once, so edits to them are kept.</summary>
        public static void UseHighEndGraphics()
        {
            if (!AssetDatabase.IsValidFolder(Settings)) AssetDatabase.CreateFolder("Assets/Config", "Graphics");
            string path = Settings + "/Renderer.asset";
            var asset = AssetDatabase.LoadAssetAtPath<HDRenderPipelineAsset>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<HDRenderPipelineAsset>();
                AssetDatabase.CreateAsset(asset, path);
            }
            RenderPipelineSettings s = asset.currentPlatformRenderPipelineSettings;
            s.supportedLitShaderMode = RenderPipelineSettings.SupportedLitShaderMode.DeferredOnly;
            s.supportSSR = true;
            s.supportSSGI = true;
            s.supportSSAO = true;
            s.supportVolumetrics = true;
            s.supportMotionVectors = true;
            s.supportSubsurfaceScattering = false;
            s.supportDecals = false;
            s.supportWater = false;
            s.supportDistortion = false;
            s.supportTransparentBackface = false;
            s.supportTransparentDepthPrepass = false;
            s.supportTransparentDepthPostpass = false;
            s.supportCustomPass = false;
            s.supportShadowMask = false;
            s.supportVariableRateShading = false;
            s.supportDataDrivenLensFlare = false;
            s.supportRayTracing = false;
            s.lightProbeSystem = RenderPipelineSettings.LightProbeSystem.LegacyLightProbes;
            s.lightLoopSettings.maxLightsPerClusterCell = 24;
            s.hdShadowInitParams.punctualShadowFilteringQuality = HDShadowFilteringQuality.Medium;
            s.hdShadowInitParams.punctualLightShadowAtlas.shadowAtlasResolution = 4096;
            s.hdShadowInitParams.maxPunctualShadowMapResolution = 2048;
            s.dynamicResolutionSettings.enabled = true;
            s.dynamicResolutionSettings.forceResolution = false; // the quality setting decides
            s.dynamicResolutionSettings.forcedPercentage = 100f;
            s.dynamicResolutionSettings.minPercentage = 50f;
            s.dynamicResolutionSettings.maxPercentage = 100f;
            s.dynamicResolutionSettings.dynResType = DynamicResolutionType.Hardware;
            s.dynamicResolutionSettings.upsampleFilter = DynamicResUpscaleFilter.TAAU;
            asset.currentPlatformRenderPipelineSettings = s;
            EditorUtility.SetDirty(asset);
            GraphicsSettings.defaultRenderPipeline = asset;
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = null;
            }
            QualitySettings.SetQualityLevel(QualitySettings.names.Length - 1, false);
            QualitySettings.vSyncCount = 0;
        }

        /// <summary>Tells Unity how each texture is used. Only changes files that are not set up yet.</summary>
        public static void ImportTextures()
        {
            foreach (string file in Directory.GetFiles(Art))
            {
                if (file.EndsWith(".meta") || !(AssetImporter.GetAtPath(file) is TextureImporter t) || t.userData == "ready") continue;
                bool normal = file.Contains("_Normal"), mask = file.Contains("_Mask"), words = file.Contains("Number") || file.Contains("Ribbon") || file.Contains("Banner");
                t.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                t.sRGBTexture = !normal && !mask;
                t.wrapMode = file.Contains("Number") || file.Contains("Banner") ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                t.anisoLevel = 8;
                t.maxTextureSize = 4096;
                t.filterMode = FilterMode.Trilinear;
                t.textureCompression = TextureImporterCompression.CompressedHQ;
                t.alphaIsTransparency = words;
                t.userData = "ready";
                t.SaveAndReimport();
            }
            const string sky = "Assets/Art/Sky/circus_arena_2k.hdr";
            if (AssetImporter.GetAtPath(sky) is TextureImporter h && h.textureShape != TextureImporterShape.TextureCube)
            {
                h.textureShape = TextureImporterShape.TextureCube;
                h.maxTextureSize = 1024;
                h.SaveAndReimport();
            }
        }

        // ---- Materials ----

        public static void MakeMaterials()
        {
            Color c(float r, float g, float b) => new Color(r, g, b);
            Color blue = c(0.04f, 0.18f, 0.80f), red = c(0.80f, 0.04f, 0.05f);

            Carpet = Lit("Carpet", c(0.64f, 0.65f, 0.67f), "Carpet", 1.5f, 0f, 0.18f, normal: 0.8f);
            Aluminum = Lit("Aluminum", c(0.93f, 0.94f, 0.96f), "Brushed", 3f, 0.35f, 0.75f);
            Punched = Lit("Punched tube", c(0.90f, 0.91f, 0.93f), "Punched", 1f / 0.0254f, 0f, 1f, offset: 0.5f);
            Truss = Lit("Truss", c(0.80f, 0.82f, 0.85f), "Brushed", 2f, 0.3f, 0.62f);
            Powder = Lit("Black powder coat", c(0.10f, 0.105f, 0.115f), "Powder", 4f, 0.25f, 0.6f);
            Steel = Lit("Gray powder coat", c(0.33f, 0.36f, 0.41f), "Powder", 3f, 0.25f, 0.6f);
            Plate = Lit("Tread plate", c(0.62f, 0.64f, 0.68f), "Plate", 2.5f, 0.2f, 0.7f);
            Clear = Lit("Clear plastic", new Color(0.80f, 0.90f, 0.97f, 0.10f), "Clear", 1.1f, 0.55f, 0.97f);
            Smoked = Lit("Smoked plastic", new Color(0.10f, 0.12f, 0.15f, 0.55f), "Clear", 2f, 0.5f, 0.95f);
            White = Lit("White plastic", c(0.86f, 0.87f, 0.88f), "Plastic", 2f, 0.2f, 0.6f);
            Black = Lit("Black plastic", c(0.055f, 0.055f, 0.06f), "Plastic", 3f, 0.2f, 0.65f);
            Blue = Lit("Blue paint", blue, "Powder", 3f, 0.3f, 0.75f);
            Red = Lit("Red paint", red, "Powder", 3f, 0.3f, 0.75f);
            Yellow = Lit("Yellow", c(0.93f, 0.72f, 0.04f), "Plastic", 3f, 0.2f, 0.6f);
            Orange = Lit("Orange rubber", c(0.96f, 0.36f, 0.04f), "Rubber", 8f, 0.1f, 0.5f);
            Green = Lit("Green", c(0.16f, 0.62f, 0.20f), "Plastic", 3f, 0.2f, 0.6f);
            Rubber = Lit("Rubber", c(0.09f, 0.09f, 0.095f), "Rubber", 6f, 0f, 0.4f);
            Tread = Lit("Wheel tread", c(0.13f, 0.35f, 0.62f), "Rubber", 10f, 0.05f, 0.45f);
            BlueTape = Lit("Blue tape", c(0.03f, 0.16f, 0.72f), "Cloth", 8f, 0.1f, 0.4f, normal: 0.5f);
            RedTape = Lit("Red tape", c(0.72f, 0.03f, 0.04f), "Cloth", 8f, 0.1f, 0.4f, normal: 0.5f);
            WhiteTape = Lit("White tape", c(0.90f, 0.90f, 0.90f), "Cloth", 8f, 0.1f, 0.4f, normal: 0.5f);
            BlackTape = Lit("Black tape", c(0.04f, 0.04f, 0.04f), "Cloth", 8f, 0.1f, 0.4f, normal: 0.5f);
            BlueCloth = Lit("Blue bumper cloth", c(0.05f, 0.20f, 0.88f), "Cloth", 5f, 0.05f, 0.45f);
            RedCloth = Lit("Red bumper cloth", c(0.90f, 0.05f, 0.06f), "Cloth", 5f, 0.05f, 0.45f);
            Drape = Lit("Drape", c(0.24f, 0.28f, 0.40f), "Cloth", 2f, 0f, 0.15f);
            Floor = Lit("Arena floor", c(0.40f, 0.42f, 0.46f), "Floor", 0.16f, 0.45f, 0.92f, normal: 0.35f);
            Seat = Lit("Stands", c(0.42f, 0.45f, 0.52f), "Plastic", 1f, 0.1f, 0.4f);
            Board = Lit("Circuit board", c(0.02f, 0.20f, 0.10f), "Plastic", 8f, 0.3f, 0.7f);
            BlueCargo = Cargo("Blue cargo", "Cargo Blue_Color.jpg");
            RedCargo = Cargo("Red cargo", "Cargo Red_Color.jpg");

            BlueGlow = Glow("Blue light", c(0.03f, 0.22f, 1f), 1900f);
            RedGlow = Glow("Red light", c(1f, 0.03f, 0.04f), 1500f);
            WhiteGlow = Glow("White light", c(0.90f, 0.95f, 1f), 900f);
            GreenGlow = Glow("Green light", c(0.05f, 1f, 0.18f), 700f);
            AmberGlow = Glow("Amber light", c(1f, 0.45f, 0.03f), 2200f);
            Lens = Glow("Stage lens", c(1f, 0.98f, 0.94f), 30000f);
            Goal = Glow("Goal light", c(0.10f, 1f, 0.25f), 500f);
            Ribbon = Picture("Ribbon board", "Ribbon.png", c(0.75f, 0.88f, 1f), 700f);
            BlueRibbon = Picture("Blue ribbon board", "Ribbon.png", c(0.12f, 0.35f, 1f), 2200f);
            RedRibbon = Picture("Red ribbon board", "Ribbon.png", c(1f, 0.10f, 0.10f), 1800f);
            Screen = Picture("Big screen", null, Color.white, 900f);
            Spark = Glow("Spark", c(1f, 0.62f, 0.22f), 26000f);
            BlueTrail = Streak("Blue trail", c(0.10f, 0.38f, 1f), 900f);
            RedTrail = Streak("Red trail", c(1f, 0.12f, 0.10f), 900f);
            BlueConfetti = Paper("Blue confetti", c(0.08f, 0.30f, 1f));
            RedConfetti = Paper("Red confetti", c(1f, 0.08f, 0.08f));
            WhiteConfetti = Paper("White confetti", c(0.95f, 0.95f, 0.95f));
            Numbers = new Material[6];
            for (int i = 0; i < 6; i++)
            {
                Numbers[i] = Lit($"Number {i + 1}", new Color(0.95f, 0.95f, 0.95f, 1f), null, 1f, 0f, 0.3f, cutout: true);
                Numbers[i].SetTexture("_BaseColorMap", Texture($"Number {i + 1}.png"));
                HDMaterial.ValidateMaterial(Numbers[i]);
            }
            Banners = new Material[3];
            for (int i = 0; i < 3; i++)
            {
                Banners[i] = Lit($"Banner {i + 1}", Color.white, null, 1f, 0f, 0.25f);
                Banners[i].SetTexture("_BaseColorMap", Texture($"Banner {i + 1}.png"));
            }

            // For Crescendo.
            Foam = Lit("Note foam", c(1f, 0.27f, 0.015f), "Rubber", 5f, 0.05f, 0.35f, normal: 0.6f);
            Dark = Lit("Inside of a speaker", c(0.012f, 0.012f, 0.014f), null, 1f, 0f, 0.1f);
            Lamp = Glow("Speaker light", c(1f, 1f, 1f), 20f); // its color comes from SpeakerLights
            CrescendoRibbon = Picture("Crescendo ribbon board", "Ribbon Crescendo.png", c(0.75f, 0.88f, 1f), 700f);
            CrescendoBlueRibbon = Picture("Crescendo blue ribbon board", "Ribbon Crescendo.png", c(0.12f, 0.35f, 1f), 2200f);
            CrescendoRedRibbon = Picture("Crescendo red ribbon board", "Ribbon Crescendo.png", c(1f, 0.10f, 0.10f), 1800f);
            CrescendoBanner = Lit("Crescendo banner", Color.white, null, 1f, 0f, 0.25f);
            CrescendoBanner.SetTexture("_BaseColorMap", Texture("Banner Crescendo.png"));
        }

        static Texture2D Texture(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>(Art + file);

        /// <summary>
        /// Solid or clear material. Tiling is repeats per metre. Smoothness runs from low to high across the
        /// texture's own range, or sits halfway when there is no texture.
        /// </summary>
        static Material Lit(string name, Color color, string textures, float tiling, float low, float high, float normal = 1f, float offset = 0f, bool cutout = false)
        {
            var m = new Material(Shader.Find("HDRP/Lit")) { name = name, enableInstancing = true };
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", (low + high) * 0.5f);
            if (textures != null)
            {
                m.SetTexture("_BaseColorMap", Texture(textures + "_Color.jpg"));
                m.SetTexture("_NormalMap", Texture(textures + "_Normal.jpg"));
                m.SetTexture("_MaskMap", Texture(textures + "_Mask.png"));
                m.SetFloat("_NormalScale", normal);
                m.SetFloat("_SmoothnessRemapMin", low);
                m.SetFloat("_SmoothnessRemapMax", high);
                m.SetTextureScale("_BaseColorMap", Vector2.one * tiling);
                m.SetTextureOffset("_BaseColorMap", Vector2.one * offset);
            }
            if (cutout)
            {
                m.SetFloat("_AlphaCutoffEnable", 1f);
                m.SetFloat("_AlphaCutoff", 0.5f);
            }
            if (color.a < 1f)
            {
                m.SetFloat("_SurfaceType", 1f);
                m.SetFloat("_BlendMode", 0f);
                m.SetFloat("_EnableBlendModePreserveSpecularLighting", 1f);
                m.SetFloat("_TransparentCullMode", (float)CullMode.Back);
            }
            m.SetFloat("_EnableGeometricSpecularAA", 1f);
            return Save(m);
        }

        static Material Cargo(string name, string picture)
        {
            Material m = Lit(name, Color.white, null, 1f, 0f, 0.3f);
            m.SetTexture("_BaseColorMap", Texture(picture));
            m.SetTexture("_NormalMap", Texture("Cargo_Normal.jpg"));
            m.SetTexture("_MaskMap", Texture("Cargo_Mask.png"));
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        /// <summary>Lit from within. Brightness is in nits: a phone screen is about 500.</summary>
        static Material Glow(string name, Color color, float nits)
        {
            var m = new Material(Shader.Find("HDRP/Lit")) { name = name };
            m.SetColor("_BaseColor", color * 0.4f);
            m.SetFloat("_Smoothness", 0.7f);
            m.SetColor("_EmissiveColor", color.linear * nits);
            m.SetColor("_EmissiveColorHDR", color.linear * nits);
            return Save(m);
        }

        /// <summary>Soft light added over the picture, for trails behind balls.</summary>
        static Material Streak(string name, Color color, float nits)
        {
            var m = new Material(Shader.Find("HDRP/Unlit")) { name = name };
            m.SetFloat("_SurfaceType", 1f);
            m.SetFloat("_BlendMode", 1f);
            m.SetFloat("_DoubleSidedEnable", 1f);
            m.SetColor("_UnlitColor", new Color(0f, 0f, 0f, 0.35f));
            m.SetColor("_EmissiveColor", color.linear * nits * 0.35f);
            m.SetColor("_EmissiveColorHDR", color.linear * nits * 0.35f);
            return Save(m);
        }

        /// <summary>Shiny paper seen from both sides.</summary>
        static Material Paper(string name, Color color)
        {
            Material m = Lit(name, color, null, 1f, 0.4f, 0.7f);
            m.SetFloat("_DoubleSidedEnable", 1f);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        static Material Picture(string name, string picture, Color tint, float nits)
        {
            Material m = Glow(name, tint, nits);
            m.SetColor("_BaseColor", Color.black);
            m.SetFloat("_Smoothness", 0.5f);
            if (picture != null) m.SetTexture("_EmissiveColorMap", Texture(picture));
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        static readonly Dictionary<Material, Material> seeThrough = new Dictionary<Material, Material>();

        /// <summary>The same material made transparent, for walls that fade out in front of the camera.</summary>
        public static Material SeeThrough(Material solid)
        {
            if (seeThrough.TryGetValue(solid, out Material m) && m != null) return m;
            m = new Material(solid) { name = solid.name + " (fading)" };
            m.SetFloat("_SurfaceType", 1f);
            m.SetFloat("_BlendMode", 0f);
            m.SetFloat("_AlphaCutoffEnable", 0f);
            m.SetFloat("_EnableBlendModePreserveSpecularLighting", 0f); // or reflections and lights would stay at full strength
            m.SetFloat("_TransparentCullMode", (float)CullMode.Back);
            return seeThrough[solid] = Save(m);
        }

        static Material Save(Material m)
        {
            HDMaterial.ValidateMaterial(m);
            AssetDatabase.CreateAsset(m, $"{SceneBuilder.Generated}/Materials/{m.name}.mat");
            return m;
        }
    }
}
