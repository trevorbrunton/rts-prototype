using UnityEngine;

namespace RTS
{
    public enum Tier { High, Low }

    /// <summary>
    /// Two graphics tiers set in code so they work on any platform without editing Quality Settings by hand.
    /// High is the default. Low is for older phones: no shadows, a smaller render resolution on phones,
    /// fewer particles, earlier model LODs and fewer simultaneous sounds.
    /// The player can pick Auto, High or Low in the menu; Auto picks Low on phones with little memory.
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

        /// <summary>Particle count multiplier for effects.</summary>
        public static float ParticleScale => Current == Tier.Low ? 0.5f : 1f;

        public static Tier Detect()
        {
            if (!Application.isMobilePlatform) return Tier.High;
            // phones with under about 4 GB of memory, or a small GPU budget, are treated as older devices
            return SystemInfo.systemMemorySize < 3800 || SystemInfo.graphicsMemorySize < 1024 ? Tier.Low : Tier.High;
        }

        static Tier? forced;

        /// <summary>Overrides the tier for this run only (used by automated tests).</summary>
        public static void Force(Tier t) { forced = t; Apply(); }

        static Vector2Int nativeSize;

        public static void Apply()
        {
            var choice = Setting;
            Current = forced ?? (choice == Choice.High ? Tier.High : choice == Choice.Low ? Tier.Low : Detect());
            bool low = Current == Tier.Low;

            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;
            QualitySettings.shadows = low ? ShadowQuality.Disable : ShadowQuality.HardOnly;
            QualitySettings.shadowDistance = low ? 0f : 60f;
            QualitySettings.shadowCascades = 1;
            QualitySettings.shadowResolution = low ? ShadowResolution.Low : ShadowResolution.Medium;
            QualitySettings.antiAliasing = low ? 0 : (Application.isMobilePlatform ? 2 : 4);
            QualitySettings.lodBias = low ? 0.6f : 1.2f;
            // Mesh LOD (generated on import): a higher threshold switches to simpler meshes sooner
            QualitySettings.meshLodThreshold = low ? 2f : 1f;
            QualitySettings.globalTextureMipmapLimit = low ? 1 : 0;
            QualitySettings.skinWeights = low ? SkinWeights.TwoBones : SkinWeights.FourBones;
            QualitySettings.pixelLightCount = low ? 0 : 1;

            // phones: render at a lower resolution on the low tier (UI stays sharp because it scales with the canvas)
            if (Application.isMobilePlatform)
            {
                if (nativeSize == Vector2Int.zero) nativeSize = new Vector2Int(Screen.width, Screen.height);
                float k = low ? 0.7f : 1f;
                Screen.SetResolution(Mathf.RoundToInt(nativeSize.x * k), Mathf.RoundToInt(nativeSize.y * k), true);
            }
        }
    }
}
