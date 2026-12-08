using System;
using System.Collections.Generic;
using KurdiMart.Interaction;
using KurdiMart.Inventory;
using KurdiMart.Localization;
using KurdiMart.Shelves;
using UnityEngine;

namespace KurdiMart.Player
{
    public readonly struct InteractionPrompt
    {
        public readonly PlayerAction Action;
        public readonly string Text;

        public InteractionPrompt(PlayerAction action, string text)
        {
            Action = action;
            Text = text;
        }
    }

    /// <summary>
    /// Looks at what is under the crosshair and performs the player's actions:
    /// pick up / open / put down boxes, place products on shelves and take them back.
    /// </summary>
    public sealed class PlayerInteractor : MonoBehaviour
    {
        [SerializeField] PlayerInputReader m_Input;
        [SerializeField] Camera m_Camera;
        [SerializeField] Transform m_HoldPoint;
        [SerializeField] float m_Reach = 3.2f;
        [SerializeField] LayerMask m_Mask = Physics.DefaultRaycastLayers;
        [SerializeField] float m_RepeatDelay = 0.35f;
        [SerializeField] float m_RepeatInterval = 0.09f;

        RaycastHit m_Hit;
        bool m_HasHit;
        PlayerAction? m_RepeatAction;
        float m_RepeatTimer;

        public ProductBox HeldBox { get; private set; }
        public IInteractable Focused { get; private set; }
        public ShelfSection FocusedSection { get; private set; }
        public Camera ViewCamera => m_Camera;

        /// <summary>Raised with an already-localized message for the HUD toast.</summary>
        public event Action<string> Notified;

        void OnEnable() => m_Input.ActionTriggered += OnAction;

        void OnDisable() => m_Input.ActionTriggered -= OnAction;

        void Update()
        {
            UpdateFocus();
            UpdateRepeat();
        }

        void UpdateFocus()
        {
            Focused = null;
            FocusedSection = null;
            var origin = m_Camera.transform;
            m_HasHit = Physics.Raycast(origin.position, origin.forward, out m_Hit, m_Reach, m_Mask, QueryTriggerInteraction.Collide);
            if (!m_HasHit)
                return;

            FocusedSection = m_Hit.collider.GetComponent<ShelfSection>();
            if (FocusedSection == null)
                Focused = m_Hit.collider.GetComponentInParent<IInteractable>();
        }

        void OnAction(PlayerAction action)
        {
            if (!m_Input.GameplayEnabled || action == PlayerAction.Pause)
                return;

            Perform(action, true);

            if (action == PlayerAction.PlaceProduct || action == PlayerAction.TakeProduct)
            {
                m_RepeatAction = action;
                m_RepeatTimer = m_RepeatDelay;
            }
        }

        // Holding the mouse button keeps placing / taking products.
        void UpdateRepeat()
        {
            if (m_RepeatAction == null)
                return;
            if (!m_Input.GameplayEnabled || !m_Input.IsHeld(m_RepeatAction.Value))
            {
                m_RepeatAction = null;
                return;
            }

            m_RepeatTimer -= Time.deltaTime;
            if (m_RepeatTimer > 0f)
                return;
            m_RepeatTimer = m_RepeatInterval;
            Perform(m_RepeatAction.Value, false);
        }

        public bool CanPerform(PlayerAction action)
        {
            switch (action)
            {
                case PlayerAction.Interact:
                    return Focused != null && Focused.CanInteract(this);
                case PlayerAction.OpenBox:
                case PlayerAction.DropBox:
                    return HeldBox != null;
                case PlayerAction.PlaceProduct:
                    return HeldBox != null && HeldBox.IsOpen && !HeldBox.IsEmpty && FocusedSection != null;
                case PlayerAction.TakeProduct:
                    return HeldBox != null && HeldBox.IsOpen && FocusedSection != null && FocusedSection.Count > 0;
                default:
                    return false;
            }
        }

        /// <summary>Fills the list with every action possible right now, with localized text.</summary>
        public void GetPrompts(List<InteractionPrompt> prompts)
        {
            prompts.Clear();
            if (Focused != null && Focused.CanInteract(this))
                prompts.Add(new InteractionPrompt(PlayerAction.Interact, Focused.GetPrompt(this)));

            if (HeldBox == null)
                return;

            if (FocusedSection != null && HeldBox.IsOpen)
            {
                if (!HeldBox.IsEmpty)
                    prompts.Add(new InteractionPrompt(PlayerAction.PlaceProduct, Loc.Format("prompt.place", HeldBox.Product.DisplayName)));
                if (FocusedSection.Count > 0)
                    prompts.Add(new InteractionPrompt(PlayerAction.TakeProduct, Loc.Format("prompt.take", FocusedSection.Product.DisplayName)));
            }

            prompts.Add(new InteractionPrompt(PlayerAction.OpenBox, Loc.Get(HeldBox.IsOpen ? "prompt.close_box" : "prompt.open_box")));
            prompts.Add(new InteractionPrompt(PlayerAction.DropBox, Loc.Get("prompt.put_down")));
        }

        void Perform(PlayerAction action, bool notify)
        {
            switch (action)
            {
                case PlayerAction.Interact:
                    if (Focused != null && Focused.CanInteract(this))
                        Focused.Interact(this);
                    break;
                case PlayerAction.OpenBox:
                    if (HeldBox != null)
                        HeldBox.SetOpen(!HeldBox.IsOpen);
                    break;
                case PlayerAction.DropBox:
                    if (HeldBox != null)
                        PutDownHeldBox();
                    break;
                case PlayerAction.PlaceProduct:
                    TryPlace(notify);
                    break;
                case PlayerAction.TakeProduct:
                    TryTake(notify);
                    break;
            }
        }

        void TryPlace(bool notify)
        {
            if (HeldBox == null || FocusedSection == null)
                return;
            if (!HeldBox.IsOpen)
            {
                Notify(notify, "msg.open_first");
                return;
            }
            if (HeldBox.IsEmpty)
            {
                Notify(notify, "msg.box_empty");
                return;
            }

            switch (FocusedSection.CanAccept(HeldBox.Product))
            {
                case ShelfAcceptResult.OtherProduct:
                    Notify(notify, "msg.shelf_other");
                    return;
                case ShelfAcceptResult.Full:
                case ShelfAcceptResult.DoesNotFit:
                    Notify(notify, "msg.shelf_full");
                    return;
            }

            if (HeldBox.TryTakeOne(out var product) && !FocusedSection.TryAdd(product))
                HeldBox.TryPutOne(product);
        }

        void TryTake(bool notify)
        {
            if (HeldBox == null || FocusedSection == null || FocusedSection.Count == 0)
                return;
            if (!HeldBox.IsOpen)
            {
                Notify(notify, "msg.open_first");
                return;
            }

            var product = FocusedSection.Product;
            if (HeldBox.Product != product)
            {
                Notify(notify, "msg.box_other");
                return;
            }
            if (HeldBox.IsFull)
            {
                Notify(notify, "msg.box_full");
                return;
            }

            if (FocusedSection.TryRemove(out var removed))
                HeldBox.TryPutOne(removed);
        }

        public void PickUp(ProductBox box)
        {
            if (HeldBox != null || box == null)
                return;
            HeldBox = box;
            box.AttachTo(m_HoldPoint);
        }

        /// <summary>Takes the held box out of the player's hands without placing it (e.g. trash).</summary>
        public ProductBox ReleaseHeldBox()
        {
            var box = HeldBox;
            HeldBox = null;
            return box;
        }

        void PutDownHeldBox()
        {
            var box = HeldBox;
            var yaw = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

            // Looking at a floor or table top within reach: place the box exactly there.
            if (m_HasHit && Focused == null && FocusedSection == null && m_Hit.normal.y > 0.65f)
            {
                var position = m_Hit.point + Vector3.up * 0.005f;
                if (box.IsSpaceFree(position, yaw))
                {
                    HeldBox = null;
                    box.PlaceAt(position, yaw);
                    return;
                }
            }

            // Otherwise drop it from the hands, if it is not inside a wall.
            var dropPosition = m_HoldPoint.position - Vector3.up * (box.OuterSize.y * 0.5f);
            if (!box.IsSpaceFree(dropPosition, yaw))
            {
                Notify(true, "msg.cant_put_down");
                return;
            }

            HeldBox = null;
            box.Drop(dropPosition, yaw, m_Camera.transform.forward * 1.2f);
        }

        public void Notify(string key) => Notify(true, key);

        void Notify(bool show, string key)
        {
            if (show)
                Notified?.Invoke(Loc.Get(key));
        }
    }
}
