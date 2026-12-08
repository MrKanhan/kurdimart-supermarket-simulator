using System;
using System.Collections.Generic;
using KurdiMart.Core;
using KurdiMart.Economy;
using KurdiMart.Localization;
using KurdiMart.Save;
using UnityEngine.UIElements;

namespace KurdiMart.UI
{
    /// <summary>
    /// Main menu Profile screen: the market's name and logo (emblem, badge shape, two colors) with a
    /// live preview, plus career stats over all of the player's stores.
    /// </summary>
    public sealed class ProfileScreen
    {
        readonly Action<VisualElement> m_ApplyFonts;
        readonly StoreLogoElement m_Preview;
        readonly Label m_StoreName;
        readonly Label m_Owner;
        readonly Label m_Summary;
        readonly TextField m_NameField;
        readonly VisualElement m_Emblems;
        readonly VisualElement m_Shapes;
        readonly VisualElement m_Backgrounds;
        readonly VisualElement m_Foregrounds;
        readonly VisualElement m_Stats;
        readonly Label m_Saved;
        readonly List<(Button button, StoreLogoElement logo, int index)> m_EmblemButtons = new List<(Button, StoreLogoElement, int)>();
        readonly List<(Button button, StoreLogoElement logo, int index)> m_ShapeButtons = new List<(Button, StoreLogoElement, int)>();
        readonly List<(Button button, int index)> m_BackgroundButtons = new List<(Button, int)>();
        readonly List<(Button button, int index)> m_ForegroundButtons = new List<(Button, int)>();

        StoreLogo m_Logo;

        public ProfileScreen(VisualElement root, Action<VisualElement> applyFonts)
        {
            m_ApplyFonts = applyFonts;
            if (root == null)
                return;
            var previewHost = root.Q<VisualElement>("profileLogo");
            m_Preview = new StoreLogoElement();
            m_Preview.AddToClassList("profile-logo__image");
            previewHost?.Add(m_Preview);
            m_StoreName = root.Q<Label>("profileStoreName");
            m_Owner = root.Q<Label>("profileOwner");
            m_Summary = root.Q<Label>("profileSummary");
            m_NameField = root.Q<TextField>("profileNameField");
            m_Emblems = root.Q<VisualElement>("profileEmblems");
            m_Shapes = root.Q<VisualElement>("profileShapes");
            m_Backgrounds = root.Q<VisualElement>("profileBackgrounds");
            m_Foregrounds = root.Q<VisualElement>("profileForegrounds");
            m_Stats = root.Q<VisualElement>("profileStats");
            m_Saved = root.Q<Label>("profileSaved");
            root.Q<Button>("profileSaveButton").clicked += Save;
            if (m_NameField != null)
            {
                m_NameField.maxLength = PlayerProfile.MaxStoreNameLength;
                m_NameField.RegisterValueChangedCallback(_ => RefreshPreview());
            }
            BuildPickers();
        }

        public void Open()
        {
            m_Logo = PlayerProfile.Logo;
            m_NameField?.SetValueWithoutNotify(PlayerProfile.StoreName);
            m_Saved?.AddToClassList("hidden");
            RefreshPreview();
            RefreshTexts();
        }

        void BuildPickers()
        {
            for (var i = 0; i < StoreLogo.EmblemCount; i++)
            {
                var index = i;
                var (button, logo) = LogoButton(() => { m_Logo.Emblem = index; RefreshPreview(); });
                m_Emblems?.Add(button);
                m_EmblemButtons.Add((button, logo, index));
            }
            for (var i = 0; i < StoreLogo.ShapeCount; i++)
            {
                var index = i;
                var (button, logo) = LogoButton(() => { m_Logo.Shape = index; RefreshPreview(); });
                m_Shapes?.Add(button);
                m_ShapeButtons.Add((button, logo, index));
            }
            for (var i = 0; i < StoreLogo.Palette.Length; i++)
            {
                var index = i;
                var background = Swatch(index, () => { m_Logo.Background = index; RefreshPreview(); });
                m_Backgrounds?.Add(background);
                m_BackgroundButtons.Add((background, index));
                var foreground = Swatch(index, () => { m_Logo.Foreground = index; RefreshPreview(); });
                m_Foregrounds?.Add(foreground);
                m_ForegroundButtons.Add((foreground, index));
            }
        }

        static (Button, StoreLogoElement) LogoButton(Action onClick)
        {
            var button = new Button(onClick);
            button.AddToClassList("logo-choice");
            var logo = new StoreLogoElement { pickingMode = PickingMode.Ignore };
            logo.AddToClassList("logo-choice__image");
            button.Add(logo);
            return (button, logo);
        }

        static Button Swatch(int index, Action onClick)
        {
            var button = new Button(onClick);
            button.AddToClassList("color-choice");
            button.style.backgroundColor = StoreLogo.ColorAt(index);
            return button;
        }

        void RefreshPreview()
        {
            if (m_Preview == null)
                return;
            m_Preview.Logo = m_Logo;
            if (m_StoreName != null)
                m_StoreName.text = PlayerProfile.CleanName(m_NameField != null ? m_NameField.value : PlayerProfile.StoreName);

            foreach (var (button, logo, index) in m_EmblemButtons)
            {
                logo.Logo = new StoreLogo { Emblem = index, Shape = m_Logo.Shape, Background = m_Logo.Background, Foreground = m_Logo.Foreground };
                button.EnableInClassList("logo-choice--selected", index == m_Logo.Emblem);
            }
            foreach (var (button, logo, index) in m_ShapeButtons)
            {
                logo.Logo = new StoreLogo { Emblem = m_Logo.Emblem, Shape = index, Background = m_Logo.Background, Foreground = m_Logo.Foreground };
                button.EnableInClassList("logo-choice--selected", index == m_Logo.Shape);
            }
            foreach (var (button, index) in m_BackgroundButtons)
                button.EnableInClassList("color-choice--selected", index == m_Logo.Background);
            foreach (var (button, index) in m_ForegroundButtons)
                button.EnableInClassList("color-choice--selected", index == m_Logo.Foreground);
        }

        void Save()
        {
            PlayerProfile.Save(m_NameField != null ? m_NameField.value : PlayerProfile.StoreName, m_Logo);
            m_NameField?.SetValueWithoutNotify(PlayerProfile.StoreName);
            RefreshPreview();
            m_Saved?.RemoveFromClassList("hidden");
        }

        /// <summary>Called after the language changes and when the screen opens.</summary>
        public void RefreshTexts()
        {
            if (m_Owner != null)
                m_Owner.text = Loc.Format("profile.owner", GameSettings.PlayerName);
            for (var i = 0; i < m_EmblemButtons.Count; i++)
                m_EmblemButtons[i].button.tooltip = Loc.Get(StoreLogo.EmblemKeys[i]);

            var career = LocalLeaderboard.Career();
            if (m_Summary != null)
                m_Summary.text = Loc.Format("profile.summary", career.HighestLevel > 0 ? career.HighestLevel : 1, career.Stores);
            if (m_Stats == null)
                return;
            m_Stats.Clear();
            AddStat("profile.stat_revenue", Money.Format(career.Revenue));
            AddStat("profile.stat_profit", Money.Format(career.Profit));
            AddStat("profile.stat_best_day", Money.Format(career.BestDay));
            AddStat("profile.stat_customers", Money.Number(career.Customers));
            AddStat("profile.stat_items", Money.Number(career.ItemsSold));
            AddStat("profile.stat_deliveries", Money.Number(career.Deliveries));
            AddStat("profile.stat_days", Money.Number(career.Days));
            m_ApplyFonts?.Invoke(m_Stats);
        }

        void AddStat(string key, string value)
        {
            var row = new VisualElement();
            row.AddToClassList("stat-row");
            var name = new Label(Loc.Get(key));
            name.AddToClassList("stat-row__name");
            var number = new Label(value);
            number.AddToClassList("stat-row__value");
            number.AddToClassList(UIFontSettings.BoldClass);
            row.Add(name);
            row.Add(number);
            m_Stats.Add(row);
        }
    }
}
