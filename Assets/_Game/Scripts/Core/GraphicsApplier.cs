using UnityEngine;

namespace KurdiMart.Core
{
    /// <summary>
    /// Maps the Low/Medium/High setting onto the project's quality levels
    /// ("PC" = High, "Mobile" = Medium and Low). Per-camera extras for Low
    /// (no shadows, no post-processing) are applied by CameraQualityApplier.
    /// </summary>
    public static class GraphicsApplier
    {
        const string k_HighLevel = "PC";
        const string k_MobileLevel = "Mobile";

        static bool s_Initialized;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_Initialized = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Initialize()
        {
            if (s_Initialized)
                return;
            s_Initialized = true;
            GameSettings.Changed += Apply;
            Apply();
        }

        public static void Apply()
        {
            var preset = GameSettings.Graphics;
            var level = FindLevel(preset == GraphicsPreset.High ? k_HighLevel : k_MobileLevel, preset == GraphicsPreset.High);
            if (level >= 0 && QualitySettings.GetQualityLevel() != level)
                QualitySettings.SetQualityLevel(level, true);
        }

        static int FindLevel(string levelName, bool preferHighest)
        {
            var names = QualitySettings.names;
            for (var i = 0; i < names.Length; i++)
            {
                if (names[i] == levelName)
                    return i;
            }

            if (names.Length == 0)
                return -1;
            return preferHighest ? names.Length - 1 : 0;
        }
    }
}
