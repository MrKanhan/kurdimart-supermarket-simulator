using System.Collections.Generic;
using KurdiMart.Checkout;
using KurdiMart.Core;
using KurdiMart.Customers;
using KurdiMart.Delivery;
using KurdiMart.Dialogue;
using KurdiMart.Economy;
using KurdiMart.Inventory;
using KurdiMart.Localization;
using KurdiMart.Net;
using KurdiMart.Player;
using KurdiMart.Progression;
using KurdiMart.Shelves;
using KurdiMart.Store;
using KurdiMart.UI.Store;
using KurdiMart.UI.Touch;
using KurdiMart.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace KurdiMart.UI
{
    /// <summary>
    /// In-game HUD (StoreHUD.uxml): stats bar, crosshair, action prompts, held box, messages,
    /// world labels (price tags, names, speech bubbles), the store panels (price, order, payment,
    /// day report), pause menu with settings, and the touch controls for phones.
    /// It binds to this device's own player once the network spawns it.
    /// </summary>
    public sealed class StoreHUD : UIScreen
    {
        const string k_Hidden = "hidden";
        const int k_MaxPrompts = 6;
        const float k_RegisterStatusDistance = 4.5f;

        [SerializeField] CitySceneController m_City;
        [SerializeField] float m_ToastSeconds = 2.6f;

        sealed class PromptRow
        {
            public VisualElement Row;
            public Label Key;
            public Label Text;
        }

        PlayerInputReader m_Input;
        PlayerInteractor m_Interactor;

        VisualElement m_Crosshair;
        VisualElement m_PromptList;
        VisualElement m_HeldPanel;
        VisualElement m_TouchControls;
        VisualElement m_PauseOverlay;
        VisualElement m_LoadingOverlay;
        Label m_WorldInfo;
        Label m_Hint;
        Label m_Toast;
        Label m_HeldName;
        Label m_HeldCount;
        Label m_Money;
        Label m_Clock;
        Label m_Rating;
        Label m_Level;
        Label m_Phase;
        Label m_RegisterStatus;
        Label m_PauseSession;
        Label m_PauseInvite;
        Label m_PausePlayers;
        TeamChatPanel m_TeamChat;
        Label m_BrandName;
        StoreLogoElement m_BrandLogo;
        (string name, int logo) m_LastBrand;
        SettingsPanel m_Settings;
        PricePanel m_PricePanel;
        ComputerPanel m_ComputerPanel;
        TaskPanel m_TaskPanel;
        PaymentPanel m_PaymentPanel;
        DayReportPanel m_ReportPanel;
        NpcChatPanel m_ChatPanel;
        VisualElement m_ChatFeed;
        VisualElement m_TaskTracker;
        VisualElement m_TaskTrackerList;
        Label m_TaskTrackerTitle;
        Label m_DeliveryTracker;
        int m_TrackerSignature = int.MinValue;
        float m_TrackerTimer;
        readonly List<(Label label, float time)> m_FeedLines = new List<(Label, float)>();
        HudPanel[] m_Panels;
        VirtualJoystick m_Joystick;
        TouchButton m_RunButton;
        WorldLabelOverlay m_WorldLabels;

        readonly List<PromptRow> m_Rows = new List<PromptRow>();
        readonly List<InteractionPrompt> m_Prompts = new List<InteractionPrompt>();
        readonly Dictionary<PlayerAction, TouchButton> m_ActionButtons = new Dictionary<PlayerAction, TouchButton>();

        (Object focused, Object section, Object box, bool open, int boxCount, int sectionCount, int language, CheckoutStage stage) m_LastState;
        (long money, int minute, int rating, int level, int xp, StorePhase phase, int language) m_LastStats;
        int m_LanguageVersion;
        float m_ToastTimer;
        bool m_Paused;
        bool m_TouchVisible;
        bool m_RunToggled;
        bool m_CursorWasLocked;

        bool AnyPanelOpen
        {
            get
            {
                if (m_Panels == null)
                    return false;
                foreach (var panel in m_Panels)
                {
                    if (panel.IsOpen)
                        return true;
                }
                return false;
            }
        }

        bool Blocked => m_Paused || AnyPanelOpen;

        protected override void OnEnable()
        {
            base.OnEnable();
            NetworkPlayer.LocalChanged += BindPlayer;
            StoreState.Notified += ShowToast;
            PlayerInteractor.PriceEditRequested += OpenPricePanel;
            StoreComputer.Opened += OpenComputerPanel;
            CashRegister.PaymentPanelRequested += OpenPaymentPanel;
            Customer.ChatRequested += OpenChatPanel;
            NpcChatLog.LineAdded += AddFeedLine;
            NetworkPlayer.ChatReceived += AddTeamLine;
            GameSettings.Changed += ApplyTouchMode;
            BindPlayer(NetworkPlayer.Local);
            ApplyTouchMode();
            SetPaused(false);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            NetworkPlayer.LocalChanged -= BindPlayer;
            StoreState.Notified -= ShowToast;
            PlayerInteractor.PriceEditRequested -= OpenPricePanel;
            StoreComputer.Opened -= OpenComputerPanel;
            CashRegister.PaymentPanelRequested -= OpenPaymentPanel;
            Customer.ChatRequested -= OpenChatPanel;
            NpcChatLog.LineAdded -= AddFeedLine;
            NetworkPlayer.ChatReceived -= AddTeamLine;
            GameSettings.Changed -= ApplyTouchMode;
            m_ChatPanel?.Dispose();
            m_ChatPanel = null;
            BindPlayer(null);
            SetCursorLocked(false);
        }

        void BindPlayer(NetworkPlayer player)
        {
            if (m_Input != null)
                m_Input.ActionTriggered -= OnAction;
            if (m_Interactor != null)
                m_Interactor.Notified -= ShowToast;

            m_Input = player != null ? player.Input : null;
            m_Interactor = player != null ? player.Interactor : null;

            if (m_Input != null)
                m_Input.ActionTriggered += OnAction;
            if (m_Interactor != null)
                m_Interactor.Notified += ShowToast;

            m_LoadingOverlay?.EnableInClassList(k_Hidden, player != null);
            m_LastState = default;
            ApplyTouchMode();
            ApplyGameplayEnabled();
        }

        protected override void Bind(VisualElement root)
        {
            m_Crosshair = Require<VisualElement>("crosshair");
            m_PromptList = Require<VisualElement>("promptList");
            m_HeldPanel = Require<VisualElement>("heldPanel");
            m_HeldName = Require<Label>("heldName");
            m_HeldCount = Require<Label>("heldCount");
            m_WorldInfo = Require<Label>("worldInfo");
            m_Hint = Require<Label>("hintLabel");
            m_Toast = Require<Label>("toast");
            m_TouchControls = Require<VisualElement>("touchControls");
            m_PauseOverlay = Require<VisualElement>("pauseOverlay");
            m_LoadingOverlay = Require<VisualElement>("loadingOverlay");
            m_Money = Require<Label>("moneyLabel");
            m_Clock = Require<Label>("clockLabel");
            m_Rating = Require<Label>("ratingLabel");
            m_Level = Require<Label>("levelLabel");
            m_Phase = Require<Label>("phaseLabel");
            m_RegisterStatus = Require<Label>("registerStatus");
            m_PauseSession = Require<Label>("pauseSession");
            m_PauseInvite = Require<Label>("pauseInvite");
            m_PausePlayers = Require<Label>("pausePlayers");
            m_BrandName = Require<Label>("brandName");
            m_BrandLogo = new StoreLogoElement { pickingMode = PickingMode.Ignore };
            m_BrandLogo.style.flexGrow = 1f;
            Require<VisualElement>("brandLogo").Add(m_BrandLogo);

            m_Rows.Clear();
            for (var i = 0; i < k_MaxPrompts; i++)
                m_Rows.Add(CreatePromptRow());

            BuildTouchControls();

            m_WorldLabels = new WorldLabelOverlay(Require<VisualElement>("worldLabels"), ApplyFonts);

            m_Settings = new SettingsPanel(root.Q("settingsOverlay"));
            m_Settings.Closed += CloseSettings;
            m_Settings.Hide();

            m_PricePanel = new PricePanel(root.Q("priceOverlay"), ApplyFonts);
            m_ComputerPanel = new ComputerPanel(root.Q("orderOverlay"), ApplyFonts);
            m_TaskPanel = new TaskPanel(root.Q("tasksOverlay"), ApplyFonts);
            m_PaymentPanel = new PaymentPanel(root.Q("paymentOverlay"), ApplyFonts);
            m_ReportPanel = new DayReportPanel(root.Q("reportOverlay"), ApplyFonts);
            m_ReportPanel.MainMenuRequested += GoToMainMenu;
            m_ChatPanel?.Dispose();
            m_ChatPanel = new NpcChatPanel(root.Q("chatOverlay"), ApplyFonts, () => m_Interactor != null ? m_Interactor.transform : null);
            m_ChatFeed = Require<VisualElement>("chatFeed");
            m_FeedLines.Clear();
            m_TaskTracker = Require<VisualElement>("taskTracker");
            m_TaskTrackerTitle = Require<Label>("taskTrackerTitle");
            m_TaskTrackerList = Require<VisualElement>("taskTrackerList");
            m_DeliveryTracker = Require<Label>("deliveryTracker");
            m_TrackerSignature = int.MinValue;
            m_TeamChat = new TeamChatPanel(root.Q("teamChatOverlay"), ApplyFonts);
            m_Panels = new HudPanel[] { m_PricePanel, m_ComputerPanel, m_TaskPanel, m_PaymentPanel, m_ReportPanel, m_ChatPanel, m_TeamChat };
            foreach (var panel in m_Panels)
                panel.Closed += ApplyGameplayEnabled;

            Require<Button>("resumeButton").clicked += () => SetPaused(false);
            Require<Button>("pauseSettingsButton").clicked += OpenSettings;
            Require<Button>("mainMenuButton").clicked += GoToMainMenu;
        }

        PromptRow CreatePromptRow()
        {
            var row = new PromptRow
            {
                Row = new VisualElement { pickingMode = PickingMode.Ignore },
                Key = new Label { pickingMode = PickingMode.Ignore },
                Text = new Label { pickingMode = PickingMode.Ignore }
            };
            row.Row.AddToClassList("prompt-row");
            row.Row.AddToClassList(k_Hidden);
            row.Key.AddToClassList("prompt-row__key");
            row.Key.AddToClassList(UIFontSettings.BoldClass);
            row.Text.AddToClassList("prompt-row__text");
            row.Row.Add(row.Key);
            row.Row.Add(row.Text);
            m_PromptList.Add(row.Row);
            return row;
        }

        void BuildTouchControls()
        {
            var lookArea = new TouchLookArea();
            lookArea.Dragged += delta => m_Input?.AddVirtualLook(delta);
            m_TouchControls.Insert(0, lookArea);

            m_Joystick = new VirtualJoystick();
            Require<VisualElement>("joystickSlot").Add(m_Joystick);

            var buttons = Require<VisualElement>("actionButtons");
            AddActionButton(buttons, PlayerAction.Interact, "#btn.interact", "touch-button--interact", false);
            AddActionButton(buttons, PlayerAction.PlaceProduct, "#btn.place", "touch-button--place", true);
            AddActionButton(buttons, PlayerAction.TakeProduct, "#btn.take", "touch-button--take", true);
            AddActionButton(buttons, PlayerAction.OpenBox, "#btn.open", "touch-button--open", false);
            AddActionButton(buttons, PlayerAction.DropBox, "#btn.drop", "touch-button--drop", false);
            AddActionButton(buttons, PlayerAction.SetPrice, "#btn.price", "touch-button--price", false);

            m_RunButton = new TouchButton("#btn.run", "touch-button--run");
            m_RunButton.Pressed += () =>
            {
                m_RunToggled = !m_RunToggled;
                m_RunButton.Toggled = m_RunToggled;
            };
            buttons.Add(m_RunButton);

            Require<Button>("pauseButton").clicked += () => SetPaused(!m_Paused);
            Require<Button>("tasksButton").clicked += ToggleTasks;
            Require<Button>("teamChatButton").clicked += OpenTeamChat;
        }

        void AddActionButton(VisualElement parent, PlayerAction action, string text, string modifierClass, bool holdToRepeat)
        {
            var button = new TouchButton(text, modifierClass);
            button.Pressed += () =>
            {
                if (!button.Interactable || Blocked || m_Input == null)
                    return;
                if (holdToRepeat)
                    m_Input.SetVirtualHeld(action, true);
                m_Input.Trigger(action);
            };
            if (holdToRepeat)
                button.Released += () => m_Input?.SetVirtualHeld(action, false);
            parent.Add(button);
            m_ActionButtons[action] = button;
        }

        protected override void RefreshTexts()
        {
            m_LanguageVersion++;
            if (m_WorldInfo != null)
                m_WorldInfo.text = m_City != null ? m_City.GetWorldInfoText() : string.Empty;
            if (m_PauseSession != null)
                m_PauseSession.text = Loc.Get(SessionKey(GameSession.Mode));
            RefreshPauseInfo();
            m_Settings?.Refresh();
            m_WorldLabels?.RefreshTexts();
            ShelfSection.RefreshAllPriceTags();
            m_TrackerSignature = int.MinValue;
            if (m_Panels != null)
            {
                foreach (var panel in m_Panels)
                    panel.RefreshTexts();
            }
        }

        static string SessionKey(SessionMode mode)
        {
            switch (mode)
            {
                case SessionMode.LanHost: return "session.lan_host";
                case SessionMode.LanClient: return "session.lan_client";
                case SessionMode.OnlineHost: return "session.online_host";
                case SessionMode.OnlineClient: return "session.online_client";
                default: return "session.solo";
            }
        }

        void Update()
        {
            UpdateTouchInput();
            UpdateCursor();
            if (TextsReady)
            {
                UpdateStats();
                UpdateDayReport();
                if (m_Interactor != null)
                {
                    UpdateContext();
                    UpdateRegisterStatus();
                }
                if (m_Panels != null)
                {
                    foreach (var panel in m_Panels)
                    {
                        if (panel.IsOpen)
                            panel.Tick();
                    }
                }
            }
            UpdateToast();
            UpdateFeed();
            if (TextsReady)
                UpdateTracker();
        }

        void LateUpdate()
        {
            m_WorldLabels?.Update(m_Interactor != null ? m_Interactor.ViewCamera : Camera.main);
        }

        // ---------- stats bar ----------

        void UpdateStats()
        {
            var state = StoreState.Instance;
            if (state == null)
                return;
            UpdateBrand(state);
            var stats = (state.Money, state.Minute, Mathf.RoundToInt(state.Reputation * 10f), state.Level, state.Xp, state.Phase, m_LanguageVersion);
            if (stats.Equals(m_LastStats))
                return;
            m_LastStats = stats;

            m_Money.text = Money.Format(state.Money);
            m_Clock.text = Loc.Format("hud.day_clock", state.Day, state.ClockText);
            m_Rating.text = Stars(state.Reputation);
            m_Level.text = Loc.Format("hud.level", state.Level, state.Xp, state.XpForNextLevel);
            m_Phase.text = Loc.Get(PhaseKey(state.Phase));
            m_Phase.EnableInClassList("stat-chip--open", state.Phase == StorePhase.Open);
        }

        /// <summary>The store's name and logo (the host's profile), next to the world info.</summary>
        void UpdateBrand(StoreState state)
        {
            var brand = (state.StoreName, state.Logo.Pack());
            if (brand.Equals(m_LastBrand))
                return;
            m_LastBrand = brand;
            m_BrandName.text = string.IsNullOrWhiteSpace(brand.Item1) ? "KurdiMart" : brand.Item1;
            m_BrandLogo.Logo = state.Logo;
            ApplyFonts(m_BrandName);
        }

        static string PhaseKey(StorePhase phase)
        {
            switch (phase)
            {
                case StorePhase.Open: return "hud.open";
                case StorePhase.Closing: return "hud.closing";
                case StorePhase.DayOver: return "hud.day_over";
                default: return "hud.closed";
            }
        }

        static string Stars(float reputation)
        {
            var full = Mathf.Clamp(Mathf.RoundToInt(reputation), 0, 5);
            return new string('★', full) + new string('☆', 5 - full) + $" {reputation:0.0}";
        }

        void UpdateDayReport()
        {
            var state = StoreState.Instance;
            var dayOver = state != null && state.Phase == StorePhase.DayOver;
            if (dayOver && !m_ReportPanel.IsOpen)
            {
                CloseAllPanels();
                m_ReportPanel.Open();
                ApplyGameplayEnabled();
            }
            else if (!dayOver && m_ReportPanel.IsOpen)
            {
                m_ReportPanel.Close();
            }
        }

        // ---------- prompts, held box, crosshair, touch button states ----------

        void UpdateContext()
        {
            var box = m_Interactor.HeldBox;
            var section = m_Interactor.FocusedSection;
            var register = m_Interactor.Focused as CashRegister;
            var state = (
                m_Interactor.Focused as Object,
                (Object)section,
                (Object)box,
                box != null && box.IsOpen,
                box != null ? box.Count : -1,
                section != null ? section.Count : -1,
                m_LanguageVersion,
                register != null ? register.Stage : CheckoutStage.Idle);

            if (state.Equals(m_LastState))
                return;
            m_LastState = state;

            m_Interactor.GetPrompts(m_Prompts);
            for (var i = 0; i < m_Rows.Count; i++)
            {
                var row = m_Rows[i];
                var show = i < m_Prompts.Count;
                row.Row.EnableInClassList(k_Hidden, !show);
                if (!show)
                    continue;
                row.Key.text = KeyLabel(m_Prompts[i].Action);
                row.Text.text = m_Prompts[i].Text;
            }

            m_Crosshair.EnableInClassList("crosshair--active", m_Prompts.Count > 0 && (m_Interactor.Focused != null || section != null));

            m_HeldPanel.EnableInClassList(k_Hidden, box == null);
            if (box != null && box.Product != null)
            {
                m_HeldName.text = box.Product.DisplayName;
                m_HeldCount.text = $"{box.Count} / {box.Capacity}";
            }

            foreach (var pair in m_ActionButtons)
                pair.Value.Interactable = m_Interactor.CanPerform(pair.Key);
        }

        void UpdateRegisterStatus()
        {
            string text = null;
            var position = m_Interactor.transform.position;
            foreach (var register in CashRegister.All)
            {
                if (register == null || register.Stage == CheckoutStage.Idle)
                    continue;
                if (Vector3.Distance(position, register.CashierPoint.position) <= k_RegisterStatusDistance)
                {
                    text = register.GetStatusText();
                    break;
                }
            }
            var show = !string.IsNullOrEmpty(text) && !Blocked;
            m_RegisterStatus.EnableInClassList(k_Hidden, !show);
            if (show && m_RegisterStatus.text != text)
                m_RegisterStatus.text = text;
        }

        static string KeyLabel(PlayerAction action)
        {
            switch (action)
            {
                case PlayerAction.Interact: return "E";
                case PlayerAction.PlaceProduct: return Loc.Get("key.lmb");
                case PlayerAction.TakeProduct: return Loc.Get("key.rmb");
                case PlayerAction.OpenBox: return "R";
                case PlayerAction.DropBox: return "G";
                case PlayerAction.SetPrice: return "T";
                default: return string.Empty;
            }
        }

        // ---------- task tracker: today's tasks and the delivery on the way ----------

        void UpdateTracker()
        {
            if (m_TaskTracker == null)
                return;
            // The delivery line counts down, so refresh it a few times a second.
            m_TrackerTimer -= Time.unscaledDeltaTime;
            var board = TaskBoard.Instance;
            var deliveries = HomeDeliveryService.Instance;
            var hasJob = false;
            DeliveryJob job = default;
            if (deliveries != null)
                hasJob = deliveries.TryGetLocalJob(out job);

            var signature = System.HashCode.Combine(board != null ? board.Version : -1, m_LanguageVersion, hasJob, Blocked, NetworkPlayer.All.Count);
            var hide = Blocked || (board == null && !hasJob);
            m_TaskTracker.EnableInClassList(k_Hidden, hide);
            if (hide)
            {
                m_TrackerSignature = signature;
                return;
            }

            if (signature != m_TrackerSignature)
            {
                m_TrackerSignature = signature;
                m_TaskTrackerTitle.text = Loc.Get("tasks.tracker_title");
                m_TaskTrackerList.Clear();
                if (board != null)
                {
                    for (var i = 0; i < board.Count; i++)
                    {
                        var state = board.Get(i);
                        var task = board.Definition(state.Task);
                        if (task == null || task.Period != TaskPeriod.Daily)
                            continue;
                        var assignee = TaskPanel.AssigneeName(state);
                        var mine = state.Assigned && NetworkPlayer.Local != null && state.Assignee == NetworkPlayer.Local.OwnerClientId;
                        var text = state.Done
                            ? "✓ " + task.Title
                            : $"{task.Title}  {task.FormatAmount(state.Progress)}/{task.FormatAmount(task.Target)}";
                        if (!state.Done && !string.IsNullOrEmpty(assignee))
                            text += "  → " + (mine ? Loc.Get("tasks.you") : assignee);
                        var line = new Label(text) { pickingMode = PickingMode.Ignore };
                        line.AddToClassList("task-tracker__line");
                        line.EnableInClassList("task-tracker__line--done", state.Done);
                        line.EnableInClassList("task-tracker__line--mine", mine && !state.Done);
                        m_TaskTrackerList.Add(line);
                    }
                }
                ApplyFonts(m_TaskTracker);
                m_TrackerTimer = 0f;
            }

            m_DeliveryTracker.EnableInClassList(k_Hidden, !hasJob);
            if (hasJob && m_TrackerTimer <= 0f)
            {
                m_TrackerTimer = 0.25f;
                var house = DeliveryHouse.Find(job.House);
                var meters = house != null && m_Interactor != null
                    ? Mathf.RoundToInt(Vector3.Distance(m_Interactor.transform.position, house.transform.position))
                    : 0;
                m_DeliveryTracker.text = Loc.Format("delivery.tracker", job.House, meters, ComputerPanel.FormatTime(deliveries.SecondsLeft(job)));
            }
        }

        // ---------- messages ----------

        void ShowToast(string message)
        {
            if (m_Toast == null || string.IsNullOrEmpty(message))
                return;
            m_Toast.text = message;
            m_Toast.AddToClassList("toast--visible");
            m_ToastTimer = m_ToastSeconds;
        }

        void UpdateToast()
        {
            if (m_ToastTimer <= 0f)
                return;
            m_ToastTimer -= Time.unscaledDeltaTime;
            if (m_ToastTimer <= 0f)
                m_Toast.RemoveFromClassList("toast--visible");
        }

        // ---------- panels ----------

        void OpenPricePanel(ProductDefinition product)
        {
            if (Blocked || m_PricePanel == null)
                return;
            m_PricePanel.Open(product);
            ApplyGameplayEnabled();
        }

        void OpenComputerPanel(StoreComputer computer)
        {
            if (Blocked || m_ComputerPanel == null)
                return;
            m_ComputerPanel.Open();
            ApplyGameplayEnabled();
        }

        void OpenPaymentPanel(CashRegister register)
        {
            if (Blocked || m_PaymentPanel == null)
                return;
            m_PaymentPanel.Open(register);
            ApplyGameplayEnabled();
        }

        void OpenChatPanel(Customer customer)
        {
            if (Blocked || m_ChatPanel == null)
                return;
            m_ChatPanel.Open(customer);
            ApplyGameplayEnabled();
        }

        // ---------- chat feed: the latest conversation lines in the store ----------

        const int k_FeedLines = 5;
        const float k_FeedSeconds = 14f;

        void AddFeedLine(ChatLine line) =>
            AddFeedText(line.Speaker, line.Text, line.FromNpc ? "chat-feed__line--npc" : "chat-feed__line--player");

        /// <summary>A team chat line or emote from a player in this store.</summary>
        void AddTeamLine(NetworkPlayer player, string text)
        {
            if (player == null)
                return;
            AddFeedText(player.DisplayName, text, player == NetworkPlayer.Local ? "chat-feed__line--player" : "chat-feed__line--team");
        }

        void AddFeedText(string speaker, string text, string modifierClass)
        {
            if (m_ChatFeed == null)
                return;
            var label = new Label(speaker + ": " + text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("chat-feed__line");
            label.AddToClassList(modifierClass);
            m_ChatFeed.Add(label);
            ApplyFonts(label);
            m_FeedLines.Add((label, Time.unscaledTime));
            while (m_FeedLines.Count > k_FeedLines)
            {
                m_FeedLines[0].label.RemoveFromHierarchy();
                m_FeedLines.RemoveAt(0);
            }
        }

        void UpdateFeed()
        {
            if (m_ChatFeed == null)
                return;
            // The open chat panel already shows the conversation.
            m_ChatFeed.EnableInClassList(k_Hidden, m_ChatPanel != null && m_ChatPanel.IsOpen);
            while (m_FeedLines.Count > 0 && Time.unscaledTime - m_FeedLines[0].time > k_FeedSeconds)
            {
                m_FeedLines[0].label.RemoveFromHierarchy();
                m_FeedLines.RemoveAt(0);
            }
        }

        void CloseAllPanels()
        {
            if (m_Panels == null)
                return;
            foreach (var panel in m_Panels)
                panel.Close();
        }

        void ApplyGameplayEnabled()
        {
            if (m_Input != null)
                m_Input.GameplayEnabled = !Blocked;
            UpdateCursor();
        }

        // ---------- touch controls ----------

        void ApplyTouchMode()
        {
            var mode = GameSettings.TouchControls;
            m_TouchVisible = mode == TouchControlsMode.On || (mode == TouchControlsMode.Auto && Application.isMobilePlatform);

            m_TouchControls?.EnableInClassList(k_Hidden, !m_TouchVisible);
            m_Hint?.EnableInClassList(k_Hidden, m_TouchVisible);
            m_PromptList?.EnableInClassList("prompt-list--touch", m_TouchVisible);
            if (m_Input != null)
                m_Input.TouchControlsActive = m_TouchVisible;

            if (!m_TouchVisible)
            {
                m_Joystick?.Release();
                m_RunToggled = false;
                if (m_RunButton != null)
                    m_RunButton.Toggled = false;
            }
            UpdateCursor();
        }

        void UpdateTouchInput()
        {
            if (m_Input == null)
                return;
            var active = m_TouchVisible && !Blocked;
            m_Input.VirtualMove = active && m_Joystick != null ? m_Joystick.Value : Vector2.zero;
            m_Input.VirtualSprint = active && m_RunToggled;
        }

        // ---------- pause, settings, cursor ----------

        void OnAction(PlayerAction action)
        {
            if (action == PlayerAction.Tasks)
            {
                ToggleTasks();
                return;
            }
            if (action == PlayerAction.Chat)
            {
                // The Enter that sent a line must not open the chat again.
                if (m_TeamChat != null && Time.unscaledTime - m_TeamChat.ClosedTime > 0.25f)
                    OpenTeamChat();
                return;
            }
            if (action != PlayerAction.Pause)
                return;
            if (m_Settings != null && m_Settings.IsOpen)
            {
                CloseSettings();
                return;
            }
            // Escape closes an open panel first (the day report stays until the next day starts).
            if (m_PricePanel.IsOpen || m_ComputerPanel.IsOpen || m_TaskPanel.IsOpen || m_PaymentPanel.IsOpen || m_ChatPanel.IsOpen || m_TeamChat.IsOpen)
            {
                m_TeamChat.Close();
                m_ChatPanel.Close();
                m_PricePanel.Close();
                m_ComputerPanel.Close();
                m_TaskPanel.Close();
                m_PaymentPanel.Close();
                return;
            }
            SetPaused(!m_Paused);
        }

        /// <summary>Tab / the touch "Tasks" button: opens the task board, or closes it when it is open.</summary>
        void ToggleTasks()
        {
            if (m_TaskPanel == null)
                return;
            if (m_TaskPanel.IsOpen)
            {
                m_TaskPanel.Close();
                return;
            }
            if (Blocked || (m_Settings != null && m_Settings.IsOpen))
                return;
            m_TaskPanel.Open();
            ApplyGameplayEnabled();
        }

        /// <summary>Enter / the touch "Chat" button: a line or an emote for the other players.</summary>
        void OpenTeamChat()
        {
            if (m_TeamChat == null || m_TeamChat.IsOpen || Blocked || (m_Settings != null && m_Settings.IsOpen))
                return;
            m_TeamChat.Open();
            ApplyGameplayEnabled();
        }

        /// <summary>Pause menu: the online invite code and who is in the store.</summary>
        void RefreshPauseInfo()
        {
            if (m_PauseInvite == null || !TextsReady)
                return;
            var code = GameNetwork.InviteCode;
            m_PauseInvite.EnableInClassList(k_Hidden, string.IsNullOrEmpty(code));
            if (!string.IsNullOrEmpty(code))
                m_PauseInvite.text = Loc.Format("pause.invite", code);

            var names = new List<string>();
            foreach (var player in NetworkPlayer.All)
            {
                if (player != null && player.IsSpawned)
                    names.Add(player.DisplayName);
            }
            var show = GameSession.Mode != SessionMode.Solo && names.Count > 0;
            m_PausePlayers.EnableInClassList(k_Hidden, !show);
            if (show)
                m_PausePlayers.text = Loc.Format("pause.players", names.Count, GameSession.MaxPlayers, string.Join(" · ", names));
            ApplyFonts(m_PauseInvite.parent);
        }

        void SetPaused(bool paused)
        {
            m_Paused = paused;
            if (paused)
                RefreshPauseInfo();
            m_PauseOverlay?.EnableInClassList(k_Hidden, !paused);
            if (!paused)
                m_Settings?.Hide();
            ApplyGameplayEnabled();
        }

        void OpenSettings()
        {
            m_PauseOverlay.AddToClassList(k_Hidden);
            m_Settings.Show();
        }

        void CloseSettings()
        {
            m_Settings.Hide();
            if (m_Paused)
                m_PauseOverlay.RemoveFromClassList(k_Hidden);
        }

        void GoToMainMenu()
        {
            SetCursorLocked(false);
            if (GameNetwork.Instance != null && GameNetwork.Instance.IsRunning)
                GameNetwork.Instance.Leave();
            else
                SceneLoader.Load(SceneNames.MainMenu);
        }

        void UpdateCursor()
        {
            var wantLocked = !m_TouchVisible && !Blocked && m_Input != null;
            if (!wantLocked)
            {
                SetCursorLocked(false);
            }
            else if (UnityEngine.Cursor.lockState != CursorLockMode.Locked)
            {
                // Lock when entering gameplay, and again after a click if the OS/editor freed the mouse.
                var mouse = Mouse.current;
                if (!m_CursorWasLocked || (mouse != null && mouse.leftButton.wasPressedThisFrame))
                    SetCursorLocked(true);
            }

            if (m_Input != null)
                m_Input.MouseLookEnabled = !m_TouchVisible && UnityEngine.Cursor.lockState == CursorLockMode.Locked;
        }

        void SetCursorLocked(bool locked)
        {
            m_CursorWasLocked = locked;
            var lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            if (UnityEngine.Cursor.lockState != lockState)
                UnityEngine.Cursor.lockState = lockState;
            if (UnityEngine.Cursor.visible == locked)
                UnityEngine.Cursor.visible = !locked;
        }
    }
}
