using System;
using UnityEngine;

namespace KurdiMart.Core
{
    /// <summary>
    /// Player preferences stored in PlayerPrefs. The UI language is not here:
    /// it is owned by the Localization package (see KurdiMart.Localization.Loc).
    /// </summary>
    public static class GameSettings
    {
        const string k_Graphics = "km.graphics";
        const string k_Roast = "km.roast";
        const string k_Profanity = "km.profanityFilter";
        const string k_Touch = "km.touchControls";
        const string k_Sensitivity = "km.lookSensitivity";

        public const float MinSensitivity = 0.25f;
        public const float MaxSensitivity = 3f;

        /// <summary>Raised after any setting changes.</summary>
        public static event Action Changed;

        // Domain reload is disabled in this project, so static state must be reset on every Play.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Changed = null;

        public static GraphicsPreset DefaultGraphics =>
            Application.isMobilePlatform ? GraphicsPreset.Medium : GraphicsPreset.High;

        public static GraphicsPreset Graphics
        {
            get => (GraphicsPreset)PlayerPrefs.GetInt(k_Graphics, (int)DefaultGraphics);
            set => SetInt(k_Graphics, (int)value);
        }

        public static RoastLevel Roast
        {
            get => (RoastLevel)PlayerPrefs.GetInt(k_Roast, (int)RoastLevel.Mild);
            set => SetInt(k_Roast, (int)value);
        }

        public static bool ProfanityFilter
        {
            get => PlayerPrefs.GetInt(k_Profanity, 1) == 1;
            set => SetInt(k_Profanity, value ? 1 : 0);
        }

        public static TouchControlsMode TouchControls
        {
            get => (TouchControlsMode)PlayerPrefs.GetInt(k_Touch, (int)TouchControlsMode.Auto);
            set => SetInt(k_Touch, (int)value);
        }

        public static float LookSensitivity
        {
            get => Mathf.Clamp(PlayerPrefs.GetFloat(k_Sensitivity, 1f), MinSensitivity, MaxSensitivity);
            set
            {
                PlayerPrefs.SetFloat(k_Sensitivity, Mathf.Clamp(value, MinSensitivity, MaxSensitivity));
                SaveAndNotify();
            }
        }

        static void SetInt(string key, int value)
        {
            if (PlayerPrefs.HasKey(key) && PlayerPrefs.GetInt(key) == value)
                return;
            PlayerPrefs.SetInt(key, value);
            SaveAndNotify();
        }

        static void SaveAndNotify()
        {
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }
}
