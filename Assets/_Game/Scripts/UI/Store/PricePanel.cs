using System;
using KurdiMart.Economy;
using KurdiMart.Inventory;
using KurdiMart.Localization;
using UnityEngine.UIElements;

namespace KurdiMart.UI.Store
{
    /// <summary>
    /// Sets the selling price of one product, with cost and market price shown. The +/- steps grow
    /// with the product's value (250 IQD for a can of cola, 25,000 IQD for a phone).
    /// </summary>
    public sealed class PricePanel : HudPanel
    {
        readonly Label m_Product;
        readonly Label m_Cost;
        readonly Label m_Market;
        readonly Label m_Profit;
        readonly Label m_Value;
        readonly Label m_Advice;
        readonly Button m_MinusBig;
        readonly Button m_Minus;
        readonly Button m_Plus;
        readonly Button m_PlusBig;

        ProductDefinition m_Current;
        long m_Price;

        public PricePanel(VisualElement root, Action<VisualElement> applyFonts) : base(root, applyFonts)
        {
            if (root == null)
                return;
            m_Product = Q<Label>("priceProduct");
            m_Cost = Q<Label>("priceCost");
            m_Market = Q<Label>("priceMarket");
            m_Profit = Q<Label>("priceProfit");
            m_Value = Q<Label>("priceValue");
            m_Advice = Q<Label>("priceAdvice");
            m_MinusBig = Q<Button>("priceMinus1000");
            m_Minus = Q<Button>("priceMinus");
            m_Plus = Q<Button>("pricePlus");
            m_PlusBig = Q<Button>("pricePlus1000");
            m_MinusBig.clicked += () => Change(-BigStep);
            m_Minus.clicked += () => Change(-SmallStep);
            m_Plus.clicked += () => Change(SmallStep);
            m_PlusBig.clicked += () => Change(BigStep);
            Q<Button>("priceMarketButton").clicked += () => SetPrice(m_Current != null ? m_Current.MarketPrice : m_Price);
            Q<Button>("priceCancel").clicked += Close;
            Q<Button>("priceSave").clicked += Save;
        }

        public void Open(ProductDefinition product)
        {
            if (Root == null || product == null)
                return;
            m_Current = product;
            var state = StoreState.Instance;
            m_Price = state != null ? state.GetPrice(product) : product.MarketPrice;
            Show();
            RefreshTexts();
        }

        long Market => m_Current != null ? m_Current.MarketPrice : 0;

        long SmallStep => Market >= 500000 ? 25000 : Market >= 100000 ? 5000 : Market >= 20000 ? 1000 : Money.Step;

        long BigStep => Market >= 500000 ? 100000 : Market >= 100000 ? 25000 : Market >= 20000 ? 5000 : 1000;

        void Change(long delta)
        {
            // Snap to the step grid so a price never ends on an odd amount.
            var step = SmallStep;
            var next = m_Price + delta;
            next = delta > 0 ? next / step * step : (next + step - 1) / step * step;
            SetPrice(next);
        }

        void SetPrice(long price)
        {
            m_Price = Math.Max(Money.Step, Math.Min(price, m_Current != null ? m_Current.MarketPrice * 5 : price));
            RefreshTexts();
        }

        void Save()
        {
            StoreState.Instance?.RequestSetPrice(m_Current, m_Price);
            Close();
        }

        public override void RefreshTexts()
        {
            if (m_Current == null || !IsOpen)
                return;
            m_Product.text = $"{m_Current.DisplayName}  ·  {m_Current.Brand}";
            m_Cost.text = Money.Format(m_Current.UnitCost);
            m_Market.text = Money.Format(m_Current.MarketPrice);
            var profit = m_Price - m_Current.UnitCost;
            m_Profit.text = Money.Format(profit);
            m_Value.text = Money.Format(m_Price);
            m_MinusBig.text = "-" + Money.Number(BigStep);
            m_Minus.text = "-" + Money.Number(SmallStep);
            m_Plus.text = "+" + Money.Number(SmallStep);
            m_PlusBig.text = "+" + Money.Number(BigStep);

            var ratio = (float)m_Price / Math.Max(1, m_Current.MarketPrice);
            m_Advice.text = Loc.Get(ratio > 1.5f ? "price.advice_rip_off" :
                ratio > 1.05f ? "price.advice_high" :
                ratio < 0.85f ? "price.advice_cheap" :
                profit <= 0 ? "price.advice_loss" : "price.advice_fair");
        }
    }
}
