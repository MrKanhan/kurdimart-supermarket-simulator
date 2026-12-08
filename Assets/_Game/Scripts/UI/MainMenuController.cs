using System.Collections.Generic;
using System.Text;
using KurdiMart.Core;
using KurdiMart.Localization;
using KurdiMart.Net;
using KurdiMart.Save;
using KurdiMart.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace KurdiMart.UI
{
    /// <summary>
    /// Main menu (MainMenu.uxml): Play → single player (save slots), local network (host a store
    /// or join one found on the Wi-Fi/LAN) or online worlds (Phase 6); Settings; Quit.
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
        VisualElement m_PlayScreen;
        VisualElement m_SlotScreen;
        VisualElement m_LanJoinScreen;
        VisualElement m_WorldScreen;
        VisualElement m_ModeScreen;
        VisualElement m_ProfileScreen;
        VisualElement m_LeaderboardScreen;
        ProfileScreen m_Profile;
        LeaderboardScreen m_Board;
        StoreLogoElement m_ChipLogo;
        Label m_ChipName;
        Label m_ChipInfo;
        VisualElement m_SlotList;
        ScrollView m_LanList;
        Label m_SlotTitle;
        Label m_SlotMessage;
        Label m_LanEmpty;
        Label m_LanMessage;
        Label m_OnlineStatus;
        Label m_MenuNotice;
        TextField m_PlayerNameField;
        TextField m_StoreNameField;
        TextField m_LanIpField;
        Button m_OnlineButton;
        SessionMode m_SlotMode;
        string m_SlotMessageKey;
        string m_LanMessageKey;
        string m_NoticeKey;
        int m_ConfirmNewSlot;
        bool m_Starting;
        Label m_VersionLabel;
        Label m_ModeWorldName;
        Label m_JoinMessage;
        TextField m_InviteField;
        SettingsPanel m_Settings;
        VisualElement m_CurrentScreen;

        readonly List<WorldCard> m_Cards = new List<WorldCard>();
        readonly List<Button> m_LanguagePills = new List<Button>();
        WorldDefinition m_SelectedWorld;
        string m_JoinMessageKey;

        void Start()
        {
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
            m_NoticeKey = GameNetwork.LastEndReasonKey;
            ShowNotice();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            PlayerProfile.Changed += RefreshChip;
            var network = GameNetwork.Instance;
            if (network != null)
            {
                network.ConnectFailed += OnConnectFailed;
                network.Discovery.GamesChanged += RefreshLanList;
            }
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            PlayerProfile.Changed -= RefreshChip;
            var network = GameNetwork.Instance;
            if (network != null)
            {
                network.ConnectFailed -= OnConnectFailed;
                network.Discovery.GamesChanged -= RefreshLanList;
                network.Discovery.StopListening();
            }
        }

        protected override void Bind(VisualElement root)
        {
            m_MainScreen = Require<VisualElement>("mainScreen");
            m_PlayScreen = Require<VisualElement>("playScreen");
            m_SlotScreen = Require<VisualElement>("slotScreen");
            m_LanJoinScreen = Require<VisualElement>("lanJoinScreen");
            m_SlotList = Require<VisualElement>("slotList");
            m_LanList = Require<ScrollView>("lanList");
            m_SlotTitle = Require<Label>("slotTitle");
            m_SlotMessage = Require<Label>("slotMessage");
            m_LanEmpty = Require<Label>("lanEmpty");
            m_LanMessage = Require<Label>("lanMessage");
            m_OnlineStatus = Require<Label>("onlineStatus");
            m_MenuNotice = Require<Label>("menuNotice");
            m_PlayerNameField = Require<TextField>("playerNameField");
            m_StoreNameField = Require<TextField>("storeNameField");
            m_LanIpField = Require<TextField>("lanIpField");
            m_OnlineButton = Require<Button>("onlineButton");
            m_WorldScreen = Require<VisualElement>("worldScreen");
            m_ModeScreen = Require<VisualElement>("modeScreen");
            m_VersionLabel = Require<Label>("versionLabel");
            m_ModeWorldName = Require<Label>("modeWorldName");
            m_JoinMessage = Require<Label>("joinMessage");
            m_InviteField = Require<TextField>("inviteCodeField");
            m_ProfileScreen = Require<VisualElement>("profileScreen");
            m_LeaderboardScreen = Require<VisualElement>("leaderboardScreen");
            m_Profile = new ProfileScreen(m_ProfileScreen, ApplyFonts);
            m_Board = new LeaderboardScreen(m_LeaderboardScreen, ApplyFonts);
            m_ChipLogo = new StoreLogoElement { pickingMode = PickingMode.Ignore };
            Require<VisualElement>("chipLogo")?.Add(m_ChipLogo);
            m_ChipName = Require<Label>("chipName");
            m_ChipInfo = Require<Label>("chipInfo");

            Require<Button>("playButton").clicked += () => ShowScreen(m_PlayScreen);
            Require<Button>("profileButton").clicked += OpenProfile;
            Require<Button>("profileChip").clicked += OpenProfile;
            Require<Button>("leaderboardButton").clicked += OpenLeaderboards;
            Require<Button>("profileBackButton").clicked += () => ShowScreen(m_MainScreen);
            Require<Button>("boardBackButton").clicked += () => ShowScreen(m_MainScreen);
            Require<Button>("playBackButton").clicked += () => ShowScreen(m_MainScreen);
            Require<Button>("soloButton").clicked += () => OpenSlots(SessionMode.Solo);
            Require<Button>("lanHostButton").clicked += () => OpenSlots(SessionMode.LanHost);
            Require<Button>("lanJoinButton").clicked += OpenLanJoin;
            m_OnlineButton.clicked += () => ShowScreen(m_WorldScreen);
            Require<Button>("slotBackButton").clicked += () => ShowScreen(m_PlayScreen);
            Require<Button>("lanBackButton").clicked += () => ShowScreen(m_PlayScreen);
            Require<Button>("lanIpJoinButton").clicked += JoinTypedAddress;

            m_PlayerNameField.maxLength = GameSettings.MaxPlayerNameLength;
            m_PlayerNameField.SetValueWithoutNotify(GameSettings.PlayerName);
            m_PlayerNameField.RegisterCallback<FocusOutEvent>(_ => GameSettings.PlayerName = m_PlayerNameField.value);
            // The store name is part of the player's profile (shared with the Profile screen).
            m_StoreNameField.maxLength = PlayerProfile.MaxStoreNameLength;
            m_StoreNameField.SetValueWithoutNotify(PlayerProfile.StoreName);
            m_StoreNameField.RegisterCallback<FocusOutEvent>(_ => PlayerProfile.Save(m_StoreNameField.value, PlayerProfile.Logo));
            m_LanIpField.maxLength = 21;
            Require<Button>("settingsButton").clicked += OpenSettings;
            Require<Button>("quitButton").clicked += SceneLoader.QuitGame;
            Require<Button>("worldBackButton").clicked += () => ShowScreen(m_PlayScreen);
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
            BuildLanguagePills(Require<VisualElement>("languagePills"));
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

        /// <summary>One pill per language (native name), top right of the main screen.</summary>
        void BuildLanguagePills(VisualElement container)
        {
            m_LanguagePills.Clear();
            if (container == null)
                return;
            container.Clear();
            for (var i = 0; i < Loc.Languages.Length; i++)
            {
                var code = Loc.Languages[i].Code;
                var pill = new Button(() => Loc.SetLanguage(code)) { text = Loc.Languages[i].NativeName };
                pill.AddToClassList("language-pill");
                pill.AddToClassList(UIFontSettings.BoldClass);
                container.Add(pill);
                m_LanguagePills.Add(pill);
            }
        }

        void RefreshLanguagePills()
        {
            var current = Loc.CurrentLanguageIndex;
            for (var i = 0; i < m_LanguagePills.Count; i++)
                m_LanguagePills[i].EnableInClassList("language-pill--active", i == current);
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
            RefreshLanguagePills();
            if (m_VersionLabel != null)
                m_VersionLabel.text = Loc.Format("menu.version", Application.version);
            RefreshChip();
            if (m_CurrentScreen == m_ProfileScreen)
                m_Profile?.RefreshTexts();
            if (m_CurrentScreen == m_LeaderboardScreen)
                m_Board?.Refresh();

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

            if (m_LanIpField != null)
                m_LanIpField.textEdition.placeholder = "192.168.1.20";
            if (m_SlotMessage != null && !string.IsNullOrEmpty(m_SlotMessageKey))
                m_SlotMessage.text = Loc.Get(m_SlotMessageKey);
            if (m_LanMessage != null && !string.IsNullOrEmpty(m_LanMessageKey))
                m_LanMessage.text = Loc.Get(m_LanMessageKey);
            RefreshOnlineStatus();
            RefreshSlots();
            RefreshLanList();
            ShowNotice();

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
            else if (m_CurrentScreen == m_WorldScreen || m_CurrentScreen == m_SlotScreen || m_CurrentScreen == m_LanJoinScreen)
                ShowScreen(m_PlayScreen);
            else if (m_CurrentScreen == m_PlayScreen || m_CurrentScreen == m_ProfileScreen || m_CurrentScreen == m_LeaderboardScreen)
                ShowScreen(m_MainScreen);
        }

        void OpenProfile()
        {
            m_Profile?.Open();
            ShowScreen(m_ProfileScreen);
        }

        void OpenLeaderboards()
        {
            m_Board?.Open();
            ShowScreen(m_LeaderboardScreen);
        }

        /// <summary>Logo, store name and best level on the main screen's profile chip.</summary>
        void RefreshChip()
        {
            if (m_ChipLogo != null)
                m_ChipLogo.Logo = PlayerProfile.Logo;
            if (m_ChipName != null)
                m_ChipName.text = PlayerProfile.StoreName;
            if (m_ChipInfo != null && TextsReady)
            {
                var career = LocalLeaderboard.Career();
                m_ChipInfo.text = Loc.Format("profile.summary", career.HighestLevel > 0 ? career.HighestLevel : 1, career.Stores);
            }
        }

        void ShowScreen(VisualElement screen)
        {
            if (screen == null)
                return;
            Root?.Q("menuRoot")?.EnableInClassList("menu-root--sub", screen != m_MainScreen);
            m_MainScreen?.EnableInClassList(k_Hidden, screen != m_MainScreen);
            m_PlayScreen?.EnableInClassList(k_Hidden, screen != m_PlayScreen);
            m_SlotScreen?.EnableInClassList(k_Hidden, screen != m_SlotScreen);
            m_LanJoinScreen?.EnableInClassList(k_Hidden, screen != m_LanJoinScreen);
            m_WorldScreen?.EnableInClassList(k_Hidden, screen != m_WorldScreen);
            m_ModeScreen?.EnableInClassList(k_Hidden, screen != m_ModeScreen);
            m_ProfileScreen?.EnableInClassList(k_Hidden, screen != m_ProfileScreen);
            m_LeaderboardScreen?.EnableInClassList(k_Hidden, screen != m_LeaderboardScreen);
            if (screen == m_SlotScreen && m_StoreNameField != null)
                m_StoreNameField.SetValueWithoutNotify(PlayerProfile.StoreName);
            if (screen == m_MainScreen)
                RefreshChip();
            if (m_CurrentScreen == m_LanJoinScreen && screen != m_LanJoinScreen)
                GameNetwork.Instance?.Discovery.StopListening();
            if (screen != m_MainScreen && m_NoticeKey != null)
            {
                m_NoticeKey = null;
                ShowNotice();
            }
            if (m_CurrentScreen == m_PlayScreen && m_PlayerNameField != null)
                GameSettings.PlayerName = m_PlayerNameField.value;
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
            // Online worlds need Unity Gaming Services (Phase 6).
            WorldSession.BeginBuild(m_SelectedWorld.Id, 1);
            SetJoinMessage("mode.join_offline", false);
        }

        // ---------- online status (real check arrives with the online services in Phase 6) ----------

        void RefreshOnlineStatus()
        {
            if (m_OnlineStatus == null)
                return;
            m_OnlineButton.SetEnabled(false);
            m_OnlineStatus.text = Loc.Get("play.online_unavailable");
            m_OnlineStatus.EnableInClassList("online-status--online", false);
        }

        void ShowNotice()
        {
            if (m_MenuNotice == null)
                return;
            var show = !string.IsNullOrEmpty(m_NoticeKey) && TextsReady;
            m_MenuNotice.EnableInClassList(k_Hidden, !show);
            if (show)
                m_MenuNotice.text = Loc.Get(m_NoticeKey);
        }

        // ---------- save slots (single player and LAN host) ----------

        void OpenSlots(SessionMode mode)
        {
            m_SlotMode = mode;
            m_ConfirmNewSlot = 0;
            SetSlotMessage(null);
            if (m_PlayerNameField != null)
                GameSettings.PlayerName = m_PlayerNameField.value;
            ShowScreen(m_SlotScreen);
            RefreshSlots();
        }

        void RefreshSlots()
        {
            if (m_SlotList == null || !TextsReady)
                return;
            m_SlotTitle.text = Loc.Get(m_SlotMode == SessionMode.LanHost ? "slots.title_lan" : "slots.title_solo");
            m_SlotList.Clear();
            for (var slot = 1; slot <= LocalSaveStore.SlotCount; slot++)
            {
                var data = LocalSaveStore.Peek(slot);
                var card = new VisualElement();
                card.AddToClassList("km-panel");
                card.AddToClassList("slot-card");

                var title = new Label(Loc.Format("slots.slot", slot));
                title.AddToClassList("slot-card__title");
                title.AddToClassList(UIFontSettings.BoldClass);
                card.Add(title);

                var info = new Label(data != null
                    ? Loc.Format("slots.info", data.StoreName, data.Day, Economy.Money.Format(data.Money), data.Reputation.ToString("0.0"))
                    : Loc.Get("slots.empty"));
                info.AddToClassList("slot-card__info");
                card.Add(info);

                var number = slot;
                if (data != null)
                {
                    var play = new Button(() => StartGame(number, false)) { text = Loc.Get("slots.continue") };
                    play.AddToClassList("km-button");
                    play.AddToClassList("km-button--primary");
                    play.AddToClassList(UIFontSettings.BoldClass);
                    card.Add(play);
                }

                var fresh = new Button(() => OnNewGameClicked(number))
                {
                    text = Loc.Get(data != null ? (m_ConfirmNewSlot == number ? "slots.confirm_new" : "slots.new_over") : "slots.new")
                };
                fresh.AddToClassList("km-button");
                if (data == null)
                {
                    fresh.AddToClassList("km-button--primary");
                    fresh.AddToClassList(UIFontSettings.BoldClass);
                }
                else
                {
                    fresh.AddToClassList("km-button--ghost");
                }
                card.Add(fresh);
                m_SlotList.Add(card);
            }
            ApplyFonts(m_SlotList);
        }

        void OnNewGameClicked(int slot)
        {
            // Starting over on a used slot needs a second click.
            if (LocalSaveStore.Peek(slot) != null && m_ConfirmNewSlot != slot)
            {
                m_ConfirmNewSlot = slot;
                RefreshSlots();
                return;
            }
            StartGame(slot, true);
        }

        void StartGame(int slot, bool newGame)
        {
            var network = GameNetwork.Instance;
            if (network == null || m_Starting)
                return;
            if (m_StoreNameField != null && PlayerProfile.CleanName(m_StoreNameField.value) != PlayerProfile.StoreName)
                PlayerProfile.Save(m_StoreNameField.value, PlayerProfile.Logo);
            var storeName = PlayerProfile.StoreName;
            m_Starting = true;
            var started = m_SlotMode == SessionMode.LanHost
                ? network.StartLanHost(slot, newGame, storeName)
                : network.StartSolo(slot, newGame, storeName);
            if (!started)
                m_Starting = false;
        }

        void SetSlotMessage(string key)
        {
            m_SlotMessageKey = key;
            if (m_SlotMessage == null)
                return;
            m_SlotMessage.EnableInClassList(k_Hidden, string.IsNullOrEmpty(key));
            if (!string.IsNullOrEmpty(key) && TextsReady)
                m_SlotMessage.text = Loc.Get(key);
        }

        // ---------- joining a LAN game ----------

        void OpenLanJoin()
        {
            if (m_PlayerNameField != null)
                GameSettings.PlayerName = m_PlayerNameField.value;
            SetLanMessage(null, false);
            ShowScreen(m_LanJoinScreen);
            GameNetwork.Instance?.Discovery.StartListening();
            RefreshLanList();
        }

        void RefreshLanList()
        {
            var network = GameNetwork.Instance;
            if (m_LanList == null || network == null || !TextsReady)
                return;
            m_LanList.Clear();
            var games = network.Discovery.Games;
            m_LanEmpty.EnableInClassList(k_Hidden, games.Count > 0);
            foreach (var game in games)
            {
                var button = new Button { text = string.Empty };
                button.AddToClassList("lan-game");
                var name = new Label(game.StoreName) { pickingMode = PickingMode.Ignore };
                name.AddToClassList("lan-game__name");
                name.AddToClassList(UIFontSettings.BoldClass);
                var info = new Label(Loc.Format(game.VersionMatches ? "lan.game_info" : "lan.game_other_version", game.Players, game.MaxPlayers, game.Address))
                {
                    pickingMode = PickingMode.Ignore
                };
                info.AddToClassList("lan-game__info");
                button.Add(name);
                button.Add(info);
                var target = game;
                button.clicked += () => JoinLan(target.Address, target.Port, target.IsFull, target.VersionMatches);
                button.SetEnabled(!game.IsFull && game.VersionMatches);
                m_LanList.Add(button);
            }
            ApplyFonts(m_LanList);
        }

        void JoinTypedAddress()
        {
            var text = (m_LanIpField?.value ?? string.Empty).Trim();
            var port = GameSession.DefaultPort;
            var colon = text.LastIndexOf(':');
            if (colon > 0 && ushort.TryParse(text.Substring(colon + 1), out var typedPort))
            {
                port = typedPort;
                text = text.Substring(0, colon);
            }
            if (!System.Net.IPAddress.TryParse(text, out var address) || address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            {
                SetLanMessage("lan.bad_ip", true);
                return;
            }
            JoinLan(address.ToString(), port, false, true);
        }

        void JoinLan(string address, ushort port, bool full, bool versionMatches)
        {
            var network = GameNetwork.Instance;
            if (network == null || m_Starting)
                return;
            if (full)
            {
                SetLanMessage("net.error_full", true);
                return;
            }
            if (!versionMatches)
            {
                SetLanMessage("net.error_version", true);
                return;
            }
            SetLanMessage("lan.connecting", false);
            m_Starting = network.StartLanClient(address, port);
        }

        void OnConnectFailed(string key)
        {
            m_Starting = false;
            if (m_CurrentScreen == m_LanJoinScreen)
            {
                SetLanMessage(key, true);
                GameNetwork.Instance?.Discovery.StartListening();
            }
            else
            {
                SetSlotMessage(key);
            }
        }

        void SetLanMessage(string key, bool isError)
        {
            m_LanMessageKey = key;
            if (m_LanMessage == null)
                return;
            m_LanMessage.EnableInClassList(k_Hidden, string.IsNullOrEmpty(key));
            m_LanMessage.EnableInClassList("join-message--error", isError);
            if (!string.IsNullOrEmpty(key) && TextsReady)
                m_LanMessage.text = Loc.Get(key);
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
