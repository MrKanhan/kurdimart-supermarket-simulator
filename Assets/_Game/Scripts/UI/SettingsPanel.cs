using System;
using System.Collections.Generic;
using System.Globalization;
using KurdiMart.Core;
using KurdiMart.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace KurdiMart.UI
{
    /// <summary>Logic for SettingsPanel.uxml (used by the main menu and the pause menu).</summary>
    public sealed class SettingsPanel
    {
        const string k_Hidden = "hidden";
        static readonly float[] s_SensitivitySteps = { 0.5f, 0.75f, 1f, 1.25f, 1.5f, 2f, 2.5f, 3f };

        readonly VisualElement m_Root;
        readonly List<OptionSelector> m_Selectors = new List<OptionSelector>();
        readonly Label m_VoiceInfo;

        public event Action Closed;

        public bool IsOpen => m_Root != null && !m_Root.ClassListContains(k_Hidden);

        public SettingsPanel(VisualElement root)
        {
            m_Root = root;
            if (root == null)
            {
                Debug.LogWarning("[SettingsPanel] Settings root element not found.");
                return;
            }

            m_Selectors.Add(new OptionSelector(root.Q("languageSelector"),
                () => Loc.Languages.Length,
                i => Loc.Languages[i].NativeName,
                () => Loc.CurrentLanguageIndex,
                i => Loc.SetLanguage(Loc.Languages[i].Code)));

            m_Selectors.Add(new OptionSelector(root.Q("graphicsSelector"),
                () => 3,
                i => Loc.Get(i == 0 ? "graphics.low" : i == 1 ? "graphics.medium" : "graphics.high"),
                () => (int)GameSettings.Graphics,
                i => GameSettings.Graphics = (GraphicsPreset)i));

            m_Selectors.Add(new OptionSelector(root.Q("roastSelector"),
                () => 3,
                i => Loc.Get(i == 0 ? "roast.off" : i == 1 ? "roast.mild" : "roast.savage"),
                () => (int)GameSettings.Roast,
                i => GameSettings.Roast = (RoastLevel)i));

            m_Selectors.Add(new OptionSelector(root.Q("profanitySelector"),
                () => 2,
                i => Loc.Get(i == 0 ? "common.on" : "common.off"),
                () => GameSettings.ProfanityFilter ? 0 : 1,
                i => GameSettings.ProfanityFilter = i == 0));

            m_Selectors.Add(new OptionSelector(root.Q("voiceSelector"),
                () => 2,
                i => Loc.Get(i == 0 ? "common.on" : "common.off"),
                () => GameSettings.NpcVoices ? 0 : 1,
                i => GameSettings.NpcVoices = i == 0));
            m_VoiceInfo = root.Q<Label>("voiceInfo");

            m_Selectors.Add(new OptionSelector(root.Q("musicSelector"),
                () => 11,
                i => (i * 10).ToString(CultureInfo.InvariantCulture) + "%",
                () => Mathf.RoundToInt(GameSettings.MusicVolume * 10f),
                i => GameSettings.MusicVolume = i / 10f));

            m_Selectors.Add(new OptionSelector(root.Q("soundSelector"),
                () => 11,
                i => (i * 10).ToString(CultureInfo.InvariantCulture) + "%",
                () => Mathf.RoundToInt(GameSettings.SoundVolume * 10f),
                i => GameSettings.SoundVolume = i / 10f));

            m_Selectors.Add(new OptionSelector(root.Q("touchSelector"),
                () => 3,
                i => Loc.Get(i == 0 ? "touch.auto" : i == 1 ? "common.on" : "common.off"),
                () => (int)GameSettings.TouchControls,
                i => GameSettings.TouchControls = (TouchControlsMode)i));

            m_Selectors.Add(new OptionSelector(root.Q("sensitivitySelector"),
                () => s_SensitivitySteps.Length,
                i => s_SensitivitySteps[i].ToString("0.00", CultureInfo.InvariantCulture),
                NearestSensitivityIndex,
                i => GameSettings.LookSensitivity = s_SensitivitySteps[i]));

            var back = root.Q<Button>("settingsBackButton");
            if (back != null)
                back.clicked += () => Closed?.Invoke();
        }

        static int NearestSensitivityIndex()
        {
            var value = GameSettings.LookSensitivity;
            var best = 0;
            for (var i = 1; i < s_SensitivitySteps.Length; i++)
            {
                if (Mathf.Abs(s_SensitivitySteps[i] - value) < Mathf.Abs(s_SensitivitySteps[best] - value))
                    best = i;
            }
            return best;
        }

        public void Refresh()
        {
            foreach (var selector in m_Selectors)
                selector.Refresh();
            if (m_VoiceInfo != null)
                m_VoiceInfo.text = VoiceSummary();
        }

        /// <summary>Which languages this device can read aloud, and how to add a missing voice.</summary>
        static string VoiceSummary()
        {
            var backend = Voice.NpcVoiceDirector.Instance != null ? Voice.NpcVoiceDirector.Instance.Backend : null;
            if (backend == null)
                return Loc.Get("settings.voice_none");
            var lines = new List<string>();
            var missing = false;
            // A direction mark after each name keeps the ":" on the right side in mixed-script lines.
            var mark = Loc.CurrentCode == "en" ? "\u200E" : "\u200F";
            foreach (var option in Loc.Languages)
            {
                var language = new { option.Code, NativeName = option.NativeName + mark };
                if (language.Code == "ckb")
                {
                    lines.Add(Loc.Format("settings.voice_text_only", language.NativeName));
                    continue;
                }
                if (!backend.Supports(language.Code))
                {
                    missing = true;
                    lines.Add(Loc.Format(backend.Ready ? "settings.voice_missing" : "settings.voice_starting", language.NativeName));
                    continue;
                }
                var names = new List<string>();
                foreach (var voice in backend.Voices)
                {
                    if (voice.Language == language.Code && !voice.Broken && !voice.Id.StartsWith("android-"))
                        names.Add(voice.Name.Replace("Microsoft ", string.Empty));
                }
                lines.Add(names.Count > 0
                    ? Loc.Format("settings.voice_ready_names", language.NativeName, string.Join(", ", names))
                    : Loc.Format("settings.voice_ready", language.NativeName));
            }
            if (missing)
                lines.Add(Loc.Get(Application.platform == RuntimePlatform.Android ? "settings.voice_help_android" : "settings.voice_help_windows"));
            return string.Join("\n", lines);
        }

        public void Show()
        {
            if (m_Root == null)
                return;
            m_Root.RemoveFromClassList(k_Hidden);
            Refresh();
        }

        public void Hide() => m_Root?.AddToClassList(k_Hidden);
    }
}
