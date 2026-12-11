using UnityEngine;

namespace RTS
{
    public enum Tier { High, Low }

    /// <summary>
    /// Two graphics tiers set in code so they work on any platform without editing Quality Settings by hand.
    /// High is the default. Low is for older phones: no shadows, simpler meshes sooner (Mesh LOD), fewer
    /// particles and sounds, and on phones the 3D view renders at 70% resolution while the HUD stays native.
    /// The player can pick Auto, High or Low in the menu; Auto picks Low on phones with about 3 GB of memory or less.
    /// </summary>
    public static class QualityTier
    {
        public enum Choice { Auto, High, Low }

        public static Tier Current { get; private set; } = Tier.High;

        public static Choice Setting
        {
            get => (Choice)PlayerPrefs.GetInt("quality_tier", 0);
            set { PlayerPrefs.SetInt("quality_tier", (int)value); PlayerPrefs.Save(); Apply(); }
        }

        /// <summary>Chance that a small effect is shown (explosions always are). Low drops about half of them.</summary>
        public static float EffectKeepChance => Current == Tier.Low ? 0.5f : 1f;

        /// <summary>
        /// Phones reporting under ~3.2 GB are treated as older devices. systemMemorySize excludes memory the OS keeps,
        /// so a 4 GB phone reports about 3.5-3.75 GB and stays on High. GPU memory isn't used: phones share one pool.
        /// </summary>
        public static Tier Detect()
        {
            if (!Application.isMobilePlatform) return Tier.High;
            return SystemInfo.systemMemorySize < 3200 ? Tier.Low : Tier.High;
        }

        static Tier? forced;

        /// <summary>Overrides the tier for this run only (used by automated tests).</summary>
        public static void Force(Tier t) { forced = t; Apply(); }

        static bool logged;

        public static void Apply()
        {
            var choice = Setting;
            Current = forced ?? (choice == Choice.High ? Tier.High : choice == Choice.Low ? Tier.Low : Detect());
            bool low = Current == Tier.Low;
            if (!logged)
            {
                logged = true;
                Debug.Log("RTS quality: " + Current + " (setting " + choice + ", memory " + SystemInfo.systemMemorySize + " MB, graphics memory " +
                          SystemInfo.graphicsMemorySize + " MB, " + SystemInfo.deviceModel + ")");
            }

            // phones: steady 60 fps without vsync stalls. Desktops keep vsync so fast monitors run at their own rate.
            if (Application.isMobilePlatform)
            {
                Application.targetFrameRate = 60;
                QualitySettings.vSyncCount = 0;
            }
            QualitySettings.shadows = low ? ShadowQuality.Disable : ShadowQuality.All;
            QualitySettings.shadowDistance = low ? 0f : 85f;
            QualitySettings.shadowCascades = low || Application.isMobilePlatform ? 1 : 2;
            QualitySettings.shadowResolution = low ? ShadowResolution.Low : Application.isMobilePlatform ? ShadowResolution.Medium : ShadowResolution.High;
            QualitySettings.antiAliasing = low ? 0 : (Application.isMobilePlatform ? 2 : 4);
            // Mesh LOD (generated on import): a higher threshold switches to simpler meshes sooner
            QualitySettings.meshLodThreshold = low ? 2f : 1f;
            QualitySettings.globalTextureMipmapLimit = low ? 1 : 0;
            QualitySettings.skinWeights = low ? SkinWeights.TwoBones : SkinWeights.FourBones;
            QualitySettings.pixelLightCount = low ? 0 : 1;
            ApplyRenderScale();
        }

        /// <summary>World render scale for this tier: 70% on Low phones, otherwise full.</summary>
        public static float RenderScale => Current == Tier.Low && Application.isMobilePlatform ? 0.7f : 1f;

        /// <summary>
        /// Scales only the cameras that allow dynamic resolution (the world camera), so the HUD canvas, text and the
        /// DPI-based touch thresholds stay at native resolution. Works on Metal and Vulkan; elsewhere it's a no-op.
        /// </summary>
        public static void ApplyRenderScale()
        {
            float k = RenderScale;
            ScalableBufferManager.ResizeBuffers(k, k);
        }
    }
}
