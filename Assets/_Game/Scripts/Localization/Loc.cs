using System;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

namespace KurdiMart.Localization
{
    public readonly struct LanguageOption
    {
        public readonly string Code;
        public readonly string NativeName;

        public LanguageOption(string code, string nativeName)
        {
            Code = code;
            NativeName = nativeName;
        }
    }

    /// <summary>
    /// Thin wrapper over the Unity Localization package. The selected language is
    /// always LocalizationSettings.SelectedLocale; this class never keeps its own copy.
    /// </summary>
    public static class Loc
    {
        /// <summary>The String Table Collection that holds all UI text.</summary>
        public const string Table = "UI";

        /// <summary>Must match the PlayerPrefLocaleSelector key in the Localization Settings asset.</summary>
        public const string PlayerPrefKey = "selected-locale";

        public static readonly LanguageOption[] Languages =
        {
            new LanguageOption("en", "English"),
            new LanguageOption("ar", "العربية"),
            new LanguageOption("ckb", "کوردی")
        };

        static event Action s_LanguageChanged;
        static bool s_Hooked;

        // Domain reload is disabled in this project, so static state must be reset on every Play.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_LanguageChanged = null;
            s_Hooked = false;
        }

        static void EnsureHooked()
        {
            if (s_Hooked)
                return;
            s_Hooked = true;
            // Remove a handler left over from a previous Play session before adding it again.
            LocalizationSettings.SelectedLocaleChanged -= OnSelectedLocaleChanged;
            LocalizationSettings.SelectedLocaleChanged += OnSelectedLocaleChanged;
        }

        static void OnSelectedLocaleChanged(Locale locale) => s_LanguageChanged?.Invoke();

        public static void Subscribe(Action handler)
        {
            EnsureHooked();
            s_LanguageChanged += handler;
        }

        public static void Unsubscribe(Action handler) => s_LanguageChanged -= handler;

        public static string CurrentCode
        {
            get
            {
                var locale = LocalizationSettings.SelectedLocale;
                return locale != null ? locale.Identifier.Code : "en";
            }
        }

        public static int CurrentLanguageIndex
        {
            get
            {
                var code = CurrentCode;
                for (var i = 0; i < Languages.Length; i++)
                {
                    if (Languages[i].Code == code)
                        return i;
                }
                return 0;
            }
        }

        /// <summary>Returns the localized UI string for a key in the "UI" table.</summary>
        public static string Get(string key)
        {
            if (string.IsNullOrEmpty(key))
                return string.Empty;
            return LocalizationSettings.StringDatabase.GetLocalizedString(Table, key);
        }

        /// <summary>Localized string with string.Format placeholders ({0}, {1} ...).</summary>
        public static string Format(string key, params object[] args)
        {
            var format = Get(key);
            try
            {
                return string.Format(format, args);
            }
            catch (FormatException)
            {
                return format;
            }
        }

        public static void SetLanguage(string code)
        {
            var locale = LocalizationSettings.AvailableLocales.GetLocale(new LocaleIdentifier(code));
            if (locale == null)
            {
                Debug.LogWarning($"[Loc] Locale '{code}' is not set up in Localization Settings.");
                return;
            }

            LocalizationSettings.SelectedLocale = locale;
            PlayerPrefs.SetString(PlayerPrefKey, code);
            PlayerPrefs.Save();
        }
    }
}
