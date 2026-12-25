using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FrcRl.Show
{
    /// <summary>Applies a quality setting while the game runs.</summary>
    public static class GraphicsLevel
    {
        static float scale = 100f;

        /// <summary>Blurs whatever is far behind the robot on the stage.</summary>
        public static bool Portrait;

        public static void Apply(Quality quality, Volume volume)
        {
            QualitySettings.vSyncCount = 1;
            scale = quality == Quality.Fast ? 60f : quality == Quality.Balanced ? 77f : 100f;
            DynamicResolutionHandler.SetDynamicResScaler(() => scale, DynamicResScalePolicyType.ReturnsPercentage);
            if (volume == null) return;
            VolumeProfile look = volume.profile; // a copy, so the saved look is never changed
            int level = quality == Quality.Ultra ? 2 : quality == Quality.High ? 1 : 0;
            if (look.TryGet(out Fog fog))
            {
                fog.enableVolumetricFog.Override(quality != Quality.Fast);
                fog.quality.Override(level);
            }
            if (look.TryGet(out ScreenSpaceReflection mirror))
            {
                mirror.enabled.Override(quality >= Quality.High);
                mirror.quality.Override(level);
            }
            if (look.TryGet(out ScreenSpaceAmbientOcclusion ao))
            {
                ao.intensity.Override(quality == Quality.Fast ? 0f : 1.3f);
                ao.quality.Override(level);
            }
            if (look.TryGet(out MotionBlur blur))
            {
                blur.intensity.Override(quality == Quality.Fast ? 0f : 0.35f);
                blur.quality.Override(level);
            }
            if (look.TryGet(out DepthOfField focus))
            {
                focus.focusMode.Override(Portrait && quality != Quality.Fast ? DepthOfFieldMode.Manual : DepthOfFieldMode.Off);
                focus.quality.Override(Mathf.Min(level, 1));
            }
            if (look.TryGet(out Bloom bloom)) bloom.quality.Override(level);
        }

        public static string About(Quality q) => q switch
        {
            Quality.Fast => "Lowest resolution, no light beams or reflections",
            Quality.Balanced => "Slightly softer picture, light beams on",
            Quality.High => "Full resolution with light beams and reflections",
            _ => "Everything at its best. Needs a strong graphics card",
        };
    }
}
