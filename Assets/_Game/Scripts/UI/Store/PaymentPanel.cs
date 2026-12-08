using System;
using KurdiMart.Checkout;
using KurdiMart.Economy;
using KurdiMart.Localization;
using UnityEngine.UIElements;

namespace KurdiMart.UI.Store
{
    /// <summary>
    /// Taking the payment at the register. Cash: tap banknotes to count out the change, then
    /// "Give change". Card: type the total on the terminal keypad, then "Charge".
    /// </summary>
    public sealed class PaymentPanel : HudPanel
    {
        const long k_MaxEntry = 9_999_999;

        readonly Label m_Title;
        readonly Label m_Total;
        readonly Label m_Paid;
        readonly Label m_Due;
        readonly Label m_EntryLabel;
        readonly VisualElement m_PaidRow;
        readonly VisualElement m_DueRow;
        readonly VisualElement m_CashButtons;
        readonly VisualElement m_CardButtons;
        readonly Button m_Confirm;

        CashRegister m_Register;
        CheckoutStage m_Mode;
        long m_Entry;

        public PaymentPanel(VisualElement root, Action<VisualElement> applyFonts) : base(root, applyFonts)
        {
            if (root == null)
                return;
            m_Title = Q<Label>("paymentTitle");
            m_Total = Q<Label>("paymentTotal");
            m_Paid = Q<Label>("paymentPaid");
            m_Due = Q<Label>("paymentDue");
            m_EntryLabel = Q<Label>("paymentEntry");
            m_PaidRow = Q<VisualElement>("paymentPaidRow");
            m_DueRow = Q<VisualElement>("paymentDueRow");
            m_CashButtons = Q<VisualElement>("cashButtons");
            m_CardButtons = Q<VisualElement>("cardButtons");
            m_Confirm = Q<Button>("paymentConfirm");
            m_Confirm.clicked += Confirm;
            Q<Button>("paymentClear").clicked += () => SetEntry(0);
            Q<Button>("paymentClose").clicked += Close;

            foreach (var note in Money.Banknotes)
            {
                var value = note;
                var button = new Button(() => SetEntry(m_Entry + value)) { text = Money.Number(value) };
                button.AddToClassList("km-button");
                button.AddToClassList("banknote");
                button.AddToClassList("banknote--" + value);
                button.AddToClassList(UIFontSettings.BoldClass);
                m_CashButtons.Add(button);
            }

            foreach (var key in new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", "000", "0", "⌫" })
            {
                var text = key;
                var button = new Button(() => PressKey(text)) { text = text };
                button.AddToClassList("km-button");
                button.AddToClassList("key");
                button.AddToClassList(UIFontSettings.BoldClass);
                m_CardButtons.Add(button);
            }
            applyFonts?.Invoke(root);
        }

        public void Open(CashRegister register)
        {
            if (Root == null || register == null)
                return;
            m_Register = register;
            m_Mode = register.Stage;
            m_Entry = 0;
            Show();
            RefreshTexts();
        }

        void PressKey(string key)
        {
            if (key == "⌫")
                SetEntry(m_Entry / 10);
            else if (key == "000")
                SetEntry(m_Entry * 1000);
            else
                SetEntry(m_Entry * 10 + (key[0] - '0'));
        }

        void SetEntry(long value)
        {
            m_Entry = Math.Max(0, Math.Min(k_MaxEntry, value));
            RefreshEntry();
        }

        void Confirm()
        {
            if (m_Register == null)
                return;
            if (m_Mode == CheckoutStage.AwaitCash)
                m_Register.RequestGiveChange(m_Entry);
            else if (m_Mode == CheckoutStage.AwaitCard)
                m_Register.RequestChargeCard(m_Entry);
            // The panel closes when the register reports the payment is done; after a mistake it stays open.
            SetEntry(0);
        }

        public override void Tick()
        {
            if (m_Register == null || !m_Register.IsSpawned)
            {
                Close();
                return;
            }
            var stage = m_Register.Stage;
            if (stage != CheckoutStage.AwaitCash && stage != CheckoutStage.AwaitCard)
            {
                Close();
                return;
            }
            if (stage != m_Mode)
            {
                m_Mode = stage;
                RefreshTexts();
            }
        }

        public override void RefreshTexts()
        {
            if (m_Register == null || !IsOpen)
                return;
            var cash = m_Mode == CheckoutStage.AwaitCash;
            m_Title.text = Loc.Get(cash ? "pay.cash_title" : "pay.card_title");
            m_Total.text = Money.Format(m_Register.Total);
            m_Paid.text = Money.Format(m_Register.CashGiven);
            m_Due.text = Money.Format(m_Register.ChangeDue);
            m_PaidRow.EnableInClassList(Hidden, !cash);
            m_DueRow.EnableInClassList(Hidden, !cash);
            m_CashButtons.EnableInClassList(Hidden, !cash);
            m_CardButtons.EnableInClassList(Hidden, cash);
            m_Confirm.text = Loc.Get(cash ? "pay.give_change" : "pay.charge");
            RefreshEntry();
        }

        void RefreshEntry()
        {
            if (m_EntryLabel != null)
                m_EntryLabel.text = Loc.Format(m_Mode == CheckoutStage.AwaitCash ? "pay.giving" : "pay.typed", Money.Format(m_Entry));
        }
    }
}
