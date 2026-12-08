using System.Collections.Generic;
using KurdiMart.Core;
using KurdiMart.Localization;
using KurdiMart.Player;
using KurdiMart.UI.Touch;
using KurdiMart.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace KurdiMart.UI
{
    /// <summary>
    /// In-game HUD (StoreHUD.uxml): crosshair, action prompts, held box, messages, world labels,
    /// pause menu with settings, and the touch controls for phones.
    /// </summary>
    public sealed class StoreHUD : UIScreen
    {
        const string k_Hidden = "hidden";
        const int k_MaxPrompts = 5;

        [SerializeField] PlayerInputReader m_Input;
        [SerializeField] PlayerInteractor m_Interactor;
        [SerializeField] CitySceneController m_City;
        [SerializeField] float m_ToastSeconds = 2.2f;

        sealed class PromptRow
        {
            public VisualElement Row;
            public Label Key;
            public Label Text;
        }

        VisualElement m_Crosshair;
        VisualElement m_PromptList;
        VisualElement m_HeldPanel;
        VisualElement m_TouchControls;
        VisualElement m_PauseOverlay;
        Label m_WorldInfo;
        Label m_Hint;
        Label m_Toast;
        Label m_HeldName;
        Label m_HeldCount;
        SettingsPanel m_Settings;
        VirtualJoystick m_Joystick;
        TouchButton m_RunButton;
        WorldLabelOverlay m_WorldLabels;

        readonly List<PromptRow> m_Rows = new List<PromptRow>();
        readonly List<InteractionPrompt> m_Prompts = new List<InteractionPrompt>();
        readonly Dictionary<PlayerAction, TouchButton> m_ActionButtons = new Dictionary<PlayerAction, TouchButton>();

        (Object focused, Object section, Object box, bool open, int boxCount, int sectionCount, int language) m_LastState;
        int m_LanguageVersion;
        float m_ToastTimer;
        bool m_Paused;
        bool m_TouchVisible;
        bool m_RunToggled;
        bool m_CursorWasLocked;

        protected override void OnEnable()
        {
            base.OnEnable();
            if (m_Input != null)
                m_Input.ActionTriggered += OnAction;
            if (m_Interactor != null)
                m_Interactor.Notified += ShowToast;
            GameSettings.Changed += ApplyTouchMode;
            ApplyTouchMode();
            SetPaused(false);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (m_Input != null)
                m_Input.ActionTriggered -= OnAction;
            if (m_Interactor != null)
                m_Interactor.Notified -= ShowToast;
            GameSettings.Changed -= ApplyTouchMode;
            SetCursorLocked(false);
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

            for (var i = 0; i < k_MaxPrompts; i++)
                m_Rows.Add(CreatePromptRow());

            BuildTouchControls();

            m_WorldLabels = new WorldLabelOverlay(Require<VisualElement>("worldLabels"), ApplyFonts);

            m_Settings = new SettingsPanel(root.Q("settingsOverlay"));
            m_Settings.Closed += CloseSettings;
            m_Settings.Hide();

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
            lookArea.Dragged += delta => m_Input.AddVirtualLook(delta);
            m_TouchControls.Insert(0, lookArea);

            m_Joystick = new VirtualJoystick();
            Require<VisualElement>("joystickSlot").Add(m_Joystick);

            var buttons = Require<VisualElement>("actionButtons");
            AddActionButton(buttons, PlayerAction.Interact, "#btn.interact", "touch-button--interact", false);
            AddActionButton(buttons, PlayerAction.PlaceProduct, "#btn.place", "touch-button--place", true);
            AddActionButton(buttons, PlayerAction.TakeProduct, "#btn.take", "touch-button--take", true);
            AddActionButton(buttons, PlayerAction.OpenBox, "#btn.open", "touch-button--open", false);
            AddActionButton(buttons, PlayerAction.DropBox, "#btn.drop", "touch-button--drop", false);

            m_RunButton = new TouchButton("#btn.run", "touch-button--run");
            m_RunButton.Pressed += () =>
            {
                m_RunToggled = !m_RunToggled;
                m_RunButton.Toggled = m_RunToggled;
            };
            buttons.Add(m_RunButton);

            Require<Button>("pauseButton").clicked += () => SetPaused(!m_Paused);
        }

        void AddActionButton(VisualElement parent, PlayerAction action, string text, string modifierClass, bool holdToRepeat)
        {
            var button = new TouchButton(text, modifierClass);
            button.Pressed += () =>
            {
                if (!button.Interactable || m_Paused)
                    return;
                if (holdToRepeat)
                    m_Input.SetVirtualHeld(action, true);
                m_Input.Trigger(action);
            };
            if (holdToRepeat)
                button.Released += () => m_Input.SetVirtualHeld(action, false);
            parent.Add(button);
            m_ActionButtons[action] = button;
        }

        protected override void RefreshTexts()
        {
            m_LanguageVersion++;
            if (m_WorldInfo != null)
                m_WorldInfo.text = m_City != null ? m_City.GetWorldInfoText() : string.Empty;
            m_Settings?.Refresh();
            m_WorldLabels?.RefreshTexts();
        }

        void Update()
        {
            if (m_Input == null || m_Interactor == null)
                return;

            UpdateTouchInput();
            UpdateCursor();
            if (TextsReady)
                UpdateContext();
            UpdateToast();
        }

        void LateUpdate()
        {
            m_WorldLabels?.Update(m_Interactor != null ? m_Interactor.ViewCamera : null);
        }

        // ---------- prompts, held box, crosshair, touch button states ----------

        void UpdateContext()
        {
            var box = m_Interactor.HeldBox;
            var section = m_Interactor.FocusedSection;
            var state = (
                m_Interactor.Focused as Object,
                (Object)section,
                (Object)box,
                box != null && box.IsOpen,
                box != null ? box.Count : -1,
                section != null ? section.Count : -1,
                m_LanguageVersion);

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

        static string KeyLabel(PlayerAction action)
        {
            switch (action)
            {
                case PlayerAction.Interact: return "E";
                case PlayerAction.PlaceProduct: return Loc.Get("key.lmb");
                case PlayerAction.TakeProduct: return Loc.Get("key.rmb");
                case PlayerAction.OpenBox: return "R";
                case PlayerAction.DropBox: return "G";
                default: return string.Empty;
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
            var active = m_TouchVisible && !m_Paused;
            m_Input.VirtualMove = active && m_Joystick != null ? m_Joystick.Value : Vector2.zero;
            m_Input.VirtualSprint = active && m_RunToggled;
        }

        // ---------- pause, settings, cursor ----------

        void OnAction(PlayerAction action)
        {
            if (action != PlayerAction.Pause)
                return;
            if (m_Settings != null && m_Settings.IsOpen)
            {
                CloseSettings();
                return;
            }
            SetPaused(!m_Paused);
        }

        void SetPaused(bool paused)
        {
            m_Paused = paused;
            m_PauseOverlay?.EnableInClassList(k_Hidden, !paused);
            if (!paused)
                m_Settings?.Hide();
            if (m_Input != null)
                m_Input.GameplayEnabled = !paused;
            UpdateCursor();
        }

        void OpenSettings()
        {
            m_PauseOverlay.AddToClassList(k_Hidden);
            m_Settings.Show();
        }

        void CloseSettings()
        {
            m_Settings.Hide();
            m_PauseOverlay.EnableInClassList(k_Hidden, !m_Paused);
        }

        void GoToMainMenu()
        {
            SetCursorLocked(false);
            SceneLoader.Load(SceneNames.MainMenu);
        }

        void UpdateCursor()
        {
            var wantLocked = !m_TouchVisible && !m_Paused;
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
