using UnityEngine;

namespace KurdiMart.Core
{
    /// <summary>
    /// Maps the Low/Medium/High setting onto the project's quality levels of the same names
    /// (each with its own URP asset: see KurdiMart > Setup Quality Levels). Per-camera extras
    /// (anti-aliasing, post-processing on Low) are applied by CameraQualityApplier.
    /// </summary>
    public static class GraphicsApplier
    {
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
            var level = preset switch
            {
                GraphicsPreset.Low => FindLevel("Low", "Mobile", false),
                GraphicsPreset.Medium => FindLevel("Medium", "Mobile", false),
                _ => FindLevel("High", "PC", true)
            };
            if (level >= 0 && QualitySettings.GetQualityLevel() != level)
                QualitySettings.SetQualityLevel(level, true);
        }

        static int FindLevel(string levelName, string oldName, bool preferHighest)
        {
            var names = QualitySettings.names;
            for (var i = 0; i < names.Length; i++)
            {
                if (names[i] == levelName)
                    return i;
            }
            for (var i = 0; i < names.Length; i++)
            {
                if (names[i] == oldName)
                    return i;
            }

            if (names.Length == 0)
                return -1;
            return preferHighest ? names.Length - 1 : 0;
        }
    }
}
