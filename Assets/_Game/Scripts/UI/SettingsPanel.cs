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
