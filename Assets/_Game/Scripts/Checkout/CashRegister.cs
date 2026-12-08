using KurdiMart.Interaction;
using KurdiMart.Localization;
using KurdiMart.Player;
using UnityEngine;

namespace KurdiMart.Checkout
{
    /// <summary>The checkout register. In Phase 1 there are no customers yet; Phase 2 adds scanning and payment.</summary>
    public sealed class CashRegister : MonoBehaviour, IInteractable
    {
        [Tooltip("Where the cashier stands (behind the counter). Used by staff and the player camera in Phase 2.")]
        [SerializeField] Transform m_CashierPoint;
        [Tooltip("Where the next customer stands in line.")]
        [SerializeField] Transform m_QueueStart;

        public Transform CashierPoint => m_CashierPoint;
        public Transform QueueStart => m_QueueStart;

        public bool CanInteract(PlayerInteractor interactor) => true;

        public string GetPrompt(PlayerInteractor interactor) => Loc.Get("prompt.use_register");

        public void Interact(PlayerInteractor interactor) => interactor.Notify("msg.register_soon");
    }
}
