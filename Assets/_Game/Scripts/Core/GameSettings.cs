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
        const string k_NpcVoices = "km.npcVoices";
        const string k_MusicVolume = "km.musicVolume";
        const string k_SoundVolume = "km.soundVolume";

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

        /// <summary>NPCs read their lines aloud where the device has a voice for the language.</summary>
        public static bool NpcVoices
        {
            get => PlayerPrefs.GetInt(k_NpcVoices, 1) == 1;
            set => SetInt(k_NpcVoices, value ? 1 : 0);
        }

        /// <summary>Background music volume, 0..1.</summary>
        public static float MusicVolume
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(k_MusicVolume, 0.5f));
            set
            {
                PlayerPrefs.SetFloat(k_MusicVolume, Mathf.Clamp01(value));
                SaveAndNotify();
            }
        }

        /// <summary>Sound effects and ambience volume, 0..1.</summary>
        public static float SoundVolume
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(k_SoundVolume, 0.8f));
            set
            {
                PlayerPrefs.SetFloat(k_SoundVolume, Mathf.Clamp01(value));
                SaveAndNotify();
            }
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

        const string k_PlayerName = "km.playerName";
        public const int MaxPlayerNameLength = 16;

        /// <summary>Name shown to other players. A random "Player 1234" until the player sets one.</summary>
        public static string PlayerName
        {
            get
            {
                var name = PlayerPrefs.GetString(k_PlayerName, string.Empty);
                if (string.IsNullOrWhiteSpace(name))
                {
                    name = "Player " + UnityEngine.Random.Range(1000, 10000);
                    PlayerPrefs.SetString(k_PlayerName, name);
                    PlayerPrefs.Save();
                }
                return name;
            }
            set
            {
                var clean = (value ?? string.Empty).Trim();
                if (clean.Length > MaxPlayerNameLength)
                    clean = clean.Substring(0, MaxPlayerNameLength);
                if (clean.Length == 0 || clean == PlayerPrefs.GetString(k_PlayerName, string.Empty))
                    return;
                PlayerPrefs.SetString(k_PlayerName, clean);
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
