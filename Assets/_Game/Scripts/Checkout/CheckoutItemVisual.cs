using KurdiMart.Economy;
using KurdiMart.Interaction;
using KurdiMart.Inventory;
using KurdiMart.Localization;
using KurdiMart.Player;
using UnityEngine;

namespace KurdiMart.Checkout
{
    /// <summary>A product lying on the checkout counter: look at it and press E (or tap Use) to scan it.</summary>
    public sealed class CheckoutItemVisual : MonoBehaviour, IInteractable
    {
        CashRegister m_Register;
        int m_Index;
        ProductDefinition m_Product;
        long m_Price;

        public void Setup(CashRegister register, int index, ProductDefinition product, long price)
        {
            m_Register = register;
            m_Index = index;
            m_Product = product;
            m_Price = price;
        }

        public bool CanInteract(PlayerInteractor interactor) =>
            m_Register != null && m_Register.Stage == CheckoutStage.Scanning && interactor.HeldBox == null;

        public string GetPrompt(PlayerInteractor interactor)
        {
            if (!m_Register.IsPlayerNear(interactor.transform))
                return Loc.Get("prompt.go_behind_counter");
            return Loc.Format("prompt.scan", m_Product != null ? m_Product.DisplayName : "?", Money.Format(m_Price));
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (!m_Register.IsPlayerNear(interactor.transform))
            {
                interactor.Notify("prompt.go_behind_counter");
                return;
            }
            m_Register.RequestScan(m_Index);
        }
    }
}
