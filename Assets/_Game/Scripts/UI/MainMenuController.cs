using System.Collections.Generic;
using System.Text;
using KurdiMart.Core;
using KurdiMart.Localization;
using KurdiMart.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace KurdiMart.UI
{
    /// <summary>
    /// Main menu (MainMenu.uxml): Play → choose a world → build a supermarket or join one with
    /// an invite code; Settings; Quit.
    /// </summary>
    public sealed class MainMenuController : UIScreen
    {
        const string k_Hidden = "hidden";

        [SerializeField] WorldCatalog m_Worlds;

        sealed class WorldCard
        {
            public WorldDefinition World;
            public Label Number;
            public Label Name;
            public Label Slots;
        }

        VisualElement m_MainScreen;
        VisualElement m_WorldScreen;
        VisualElement m_ModeScreen;
        Label m_VersionLabel;
        Label m_ModeWorldName;
        Label m_JoinMessage;
        TextField m_InviteField;
        SettingsPanel m_Settings;
        VisualElement m_CurrentScreen;

        readonly List<WorldCard> m_Cards = new List<WorldCard>();
        WorldDefinition m_SelectedWorld;
        string m_JoinMessageKey;

        void Start()
        {
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
        }

        protected override void Bind(VisualElement root)
        {
            m_MainScreen = Require<VisualElement>("mainScreen");
            m_WorldScreen = Require<VisualElement>("worldScreen");
            m_ModeScreen = Require<VisualElement>("modeScreen");
            m_VersionLabel = Require<Label>("versionLabel");
            m_ModeWorldName = Require<Label>("modeWorldName");
            m_JoinMessage = Require<Label>("joinMessage");
            m_InviteField = Require<TextField>("inviteCodeField");

            Require<Button>("playButton").clicked += () => ShowScreen(m_WorldScreen);
            Require<Button>("settingsButton").clicked += OpenSettings;
            Require<Button>("quitButton").clicked += SceneLoader.QuitGame;
            Require<Button>("worldBackButton").clicked += () => ShowScreen(m_MainScreen);
            Require<Button>("modeBackButton").clicked += () => ShowScreen(m_WorldScreen);
            Require<Button>("buildButton").clicked += OnBuildClicked;
            Require<Button>("joinButton").clicked += OnJoinClicked;

            if (m_InviteField != null)
            {
                m_InviteField.maxLength = 6;
                m_InviteField.RegisterValueChangedCallback(OnInviteChanged);
            }

            m_Settings = new SettingsPanel(root.Q("settingsOverlay"));
            m_Settings.Closed += m_Settings.Hide;
            m_Settings.Hide();

            BuildWorldCards(Require<ScrollView>("worldGrid"));
            SetJoinMessage(null, false);
            ShowScreen(m_MainScreen);
        }

        void BuildWorldCards(ScrollView grid)
        {
            m_Cards.Clear();
            if (grid == null)
                return;
            grid.Clear();
            if (m_Worlds == null)
            {
                Debug.LogError("[MainMenu] World Catalog is not assigned.", this);
                return;
            }

            foreach (var world in m_Worlds.Worlds)
            {
                var card = new WorldCard { World = world };
                var button = new Button { text = string.Empty };
                button.AddToClassList("world-card");

                var accent = new VisualElement { pickingMode = PickingMode.Ignore };
                accent.AddToClassList("world-card__accent");
                accent.style.backgroundColor = world.Accent;
                button.Add(accent);

                card.Number = AddCardLabel(button, "world-card__number", true);
                card.Name = AddCardLabel(button, "world-card__name", true);
                card.Slots = AddCardLabel(button, "world-card__slots", false);

                var selected = world;
                button.clicked += () => OpenModeScreen(selected);
                grid.Add(button);
                m_Cards.Add(card);
            }
        }

        static Label AddCardLabel(VisualElement parent, string className, bool bold)
        {
            var label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            if (bold)
                label.AddToClassList(UIFontSettings.BoldClass);
            parent.Add(label);
            return label;
        }

        protected override void RefreshTexts()
        {
            if (m_VersionLabel != null)
                m_VersionLabel.text = Loc.Format("menu.version", Application.version);

            var plots = m_Worlds != null ? m_Worlds.SupermarketsPerWorld : 10;
            foreach (var card in m_Cards)
            {
                card.Number.text = card.World.Id.ToString("00");
                card.Name.text = Loc.Get(card.World.NameKey);
                card.Slots.text = Loc.Format("worlds.slots", plots);
            }

            if (m_ModeWorldName != null && m_SelectedWorld != null)
                m_ModeWorldName.text = Loc.Get(m_SelectedWorld.NameKey);

            if (m_InviteField != null)
                m_InviteField.textEdition.placeholder = Loc.Get("mode.code_placeholder");

            if (m_JoinMessage != null && !string.IsNullOrEmpty(m_JoinMessageKey))
                m_JoinMessage.text = Loc.Get(m_JoinMessageKey);

            m_Settings?.Refresh();
        }

        void Update()
        {
            // Esc on PC, Back on Android, B / Circle on a gamepad.
            var back = (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                       || (Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame);
            if (back)
                GoBack();
        }

        void GoBack()
        {
            if (m_Settings != null && m_Settings.IsOpen)
                m_Settings.Hide();
            else if (m_CurrentScreen == m_ModeScreen)
                ShowScreen(m_WorldScreen);
            else if (m_CurrentScreen == m_WorldScreen)
                ShowScreen(m_MainScreen);
        }

        void ShowScreen(VisualElement screen)
        {
            if (screen == null)
                return;
            m_MainScreen?.EnableInClassList(k_Hidden, screen != m_MainScreen);
            m_WorldScreen?.EnableInClassList(k_Hidden, screen != m_WorldScreen);
            m_ModeScreen?.EnableInClassList(k_Hidden, screen != m_ModeScreen);
            m_CurrentScreen = screen;
        }

        void OpenSettings()
        {
            m_Settings.Show();
        }

        void OpenModeScreen(WorldDefinition world)
        {
            m_SelectedWorld = world;
            if (TextsReady && m_ModeWorldName != null)
                m_ModeWorldName.text = Loc.Get(world.NameKey);
            if (m_InviteField != null)
                m_InviteField.SetValueWithoutNotify(string.Empty);
            SetJoinMessage(null, false);
            ShowScreen(m_ModeScreen);
        }

        void OnBuildClicked()
        {
            if (m_SelectedWorld == null)
                return;
            // Phase 1 is offline: the player's store is always plot 1. Phase 6 claims a free plot online.
            WorldSession.BeginBuild(m_SelectedWorld.Id, 1);
            SceneLoader.Load(SceneNames.City);
        }

        void OnJoinClicked()
        {
            if (m_SelectedWorld == null || m_InviteField == null)
                return;
            var code = Sanitize(m_InviteField.value);
            if (!WorldSession.IsValidInviteCode(code))
            {
                SetJoinMessage("mode.code_invalid", true);
                return;
            }

            // Joining needs the online services (Phase 6). Remember the choice and explain.
            WorldSession.BeginJoin(m_SelectedWorld.Id, code);
            SetJoinMessage("mode.join_offline", false);
        }

        void OnInviteChanged(ChangeEvent<string> evt)
        {
            var clean = Sanitize(evt.newValue);
            if (clean != evt.newValue)
                m_InviteField.SetValueWithoutNotify(clean);
            SetJoinMessage(null, false);
        }

        /// <summary>Upper-case letters and digits only, at most 6 characters.</summary>
        static string Sanitize(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;
            var builder = new StringBuilder(6);
            foreach (var c in value.ToUpperInvariant())
            {
                if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                    builder.Append(c);
                if (builder.Length == 6)
                    break;
            }
            return builder.ToString();
        }

        void SetJoinMessage(string key, bool isError)
        {
            m_JoinMessageKey = key;
            if (m_JoinMessage == null)
                return;
            var show = !string.IsNullOrEmpty(key);
            m_JoinMessage.EnableInClassList(k_Hidden, !show);
            m_JoinMessage.EnableInClassList("join-message--error", isError);
            if (show && TextsReady)
                m_JoinMessage.text = Loc.Get(key);
        }
    }
}
