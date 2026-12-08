using System;
using System.Collections.Generic;
using KurdiMart.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KurdiMart.Player
{
    public enum PlayerAction
    {
        Interact,
        PlaceProduct,
        TakeProduct,
        OpenBox,
        DropBox,
        SetPrice,
        Pause,
        /// <summary>Opens or closes the task board (Tab).</summary>
        Tasks,
        /// <summary>Opens the team chat (Enter).</summary>
        Chat
    }

    /// <summary>
    /// Single source of gameplay input. Keyboard, mouse and gamepad come from Input System
    /// actions; the on-screen touch controls (UI Toolkit) write into the Virtual* members.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class PlayerInputReader : MonoBehaviour
    {
        const float k_MouseDegreesPerPixel = 0.08f;
        const float k_StickDegreesPerSecond = 160f;
        const float k_TouchDegreesPerPixel = 0.14f;

        InputAction m_Move;
        InputAction m_Look;
        InputAction m_LookStick;
        InputAction m_Sprint;
        readonly Dictionary<PlayerAction, InputAction> m_Actions = new Dictionary<PlayerAction, InputAction>();
        readonly HashSet<PlayerAction> m_VirtualHeld = new HashSet<PlayerAction>();
        Vector2 m_VirtualLook;

        /// <summary>Raised when a button action is pressed (also raised by touch buttons via Trigger).</summary>
        public event Action<PlayerAction> ActionTriggered;

        /// <summary>False while a menu is open: movement, look and interaction are ignored.</summary>
        public bool GameplayEnabled { get; set; } = true;

        /// <summary>
        /// Mouse look is ignored while the cursor is free. While touch controls are shown,
        /// mouse buttons are ignored too (a click on an on-screen button must not also place a product).
        /// </summary>
        public bool MouseLookEnabled { get; set; } = true;

        /// <summary>True while the on-screen touch controls are shown.</summary>
        public bool TouchControlsActive { get; set; }

        public Vector2 VirtualMove { get; set; }
        public bool VirtualSprint { get; set; }

        public Vector2 Move => Vector2.ClampMagnitude(m_Move.ReadValue<Vector2>() + VirtualMove, 1f);
        public bool Sprint => m_Sprint.IsPressed() || VirtualSprint;

        void Awake()
        {
            m_Move = new InputAction("Move", InputActionType.Value, expectedControlType: "Vector2");
            m_Move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            m_Move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            m_Move.AddBinding("<Gamepad>/leftStick");

            m_Look = new InputAction("Look", InputActionType.PassThrough, "<Mouse>/delta", expectedControlType: "Vector2");
            m_LookStick = new InputAction("LookStick", InputActionType.Value, "<Gamepad>/rightStick", expectedControlType: "Vector2");

            m_Sprint = new InputAction("Sprint", InputActionType.Button, "<Keyboard>/leftShift");
            m_Sprint.AddBinding("<Gamepad>/leftStickPress");

            AddButton(PlayerAction.Interact, "<Keyboard>/e", "<Gamepad>/buttonSouth");
            AddButton(PlayerAction.PlaceProduct, "<Mouse>/leftButton", "<Gamepad>/rightTrigger");
            AddButton(PlayerAction.TakeProduct, "<Mouse>/rightButton", "<Gamepad>/leftTrigger");
            AddButton(PlayerAction.OpenBox, "<Keyboard>/r", "<Gamepad>/buttonWest");
            AddButton(PlayerAction.DropBox, "<Keyboard>/g", "<Keyboard>/q", "<Gamepad>/buttonEast");
            AddButton(PlayerAction.SetPrice, "<Keyboard>/t", "<Gamepad>/buttonNorth");
            AddButton(PlayerAction.Pause, "<Keyboard>/escape", "<Gamepad>/start");
            AddButton(PlayerAction.Tasks, "<Keyboard>/tab", "<Gamepad>/select");
            AddButton(PlayerAction.Chat, "<Keyboard>/enter", "<Keyboard>/numpadEnter");
        }

        void AddButton(PlayerAction action, params string[] bindings)
        {
            var inputAction = new InputAction(action.ToString(), InputActionType.Button);
            foreach (var binding in bindings)
                inputAction.AddBinding(binding);
            m_Actions[action] = inputAction;
        }

        void OnEnable()
        {
            m_Move.Enable();
            m_Look.Enable();
            m_LookStick.Enable();
            m_Sprint.Enable();
            foreach (var action in m_Actions.Values)
                action.Enable();
        }

        void OnDisable()
        {
            m_VirtualHeld.Clear();
            VirtualMove = Vector2.zero;
            VirtualSprint = false;
            m_Move.Disable();
            m_Look.Disable();
            m_LookStick.Disable();
            m_Sprint.Disable();
            foreach (var action in m_Actions.Values)
                action.Disable();
        }

        void OnDestroy()
        {
            m_Move?.Dispose();
            m_Look?.Dispose();
            m_LookStick?.Dispose();
            m_Sprint?.Dispose();
            foreach (var action in m_Actions.Values)
                action.Dispose();
        }

        void Update()
        {
            foreach (var pair in m_Actions)
            {
                if (pair.Value.WasPressedThisFrame() && !IsIgnoredMouseButton(pair.Value))
                    ActionTriggered?.Invoke(pair.Key);
            }
        }

        bool IsIgnoredMouseButton(InputAction action)
        {
            if (!TouchControlsActive)
                return false;
            var control = action.activeControl;
            return control != null && control.device is Mouse;
        }

        /// <summary>Look rotation for this frame in degrees (x = yaw, y = pitch up). Call once per frame.</summary>
        public Vector2 ReadLookDegrees(float deltaTime)
        {
            var sensitivity = GameSettings.LookSensitivity;
            var look = m_LookStick.ReadValue<Vector2>() * (k_StickDegreesPerSecond * sensitivity * deltaTime);
            if (MouseLookEnabled)
                look += m_Look.ReadValue<Vector2>() * (k_MouseDegreesPerPixel * sensitivity);
            look += m_VirtualLook * (k_TouchDegreesPerPixel * sensitivity);
            m_VirtualLook = Vector2.zero;
            return look;
        }

        /// <summary>Touch drag in UI panel pixels (y grows downwards).</summary>
        public void AddVirtualLook(Vector2 panelDelta)
        {
            m_VirtualLook += new Vector2(panelDelta.x, -panelDelta.y);
        }

        /// <summary>Fires an action from an on-screen button.</summary>
        public void Trigger(PlayerAction action) => ActionTriggered?.Invoke(action);

        /// <summary>Marks an action as held by an on-screen button (used for hold-to-repeat).</summary>
        public void SetVirtualHeld(PlayerAction action, bool held)
        {
            if (held)
                m_VirtualHeld.Add(action);
            else
                m_VirtualHeld.Remove(action);
        }

        /// <summary>True while the button for this action (physical or on-screen) is held down.</summary>
        public bool IsHeld(PlayerAction action)
        {
            if (m_VirtualHeld.Contains(action))
                return true;
            if (!m_Actions.TryGetValue(action, out var a) || !a.IsPressed())
                return false;
            return !IsIgnoredMouseButton(a);
        }
    }
}
