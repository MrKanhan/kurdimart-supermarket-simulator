using System;
using System.Collections.Generic;
using KurdiMart.Economy;
using KurdiMart.Inventory;
using KurdiMart.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace KurdiMart.UI.Store
{
    /// <summary>
    /// The computer's stock ordering screen: pick a category tab, choose boxes per product, see the total, buy.
    /// </summary>
    public sealed class OrderPanel : HudPanel
    {
        sealed class Row
        {
            public ProductDefinition Product;
            public VisualElement Element;
            public Label Name;
            public Label Details;
            public Label Quantity;
            public int Boxes;
        }

        readonly ScrollView m_List;
        readonly VisualElement m_Tabs;
        readonly List<(Button button, ProductCategory? category)> m_TabButtons = new List<(Button, ProductCategory?)>();
        ProductCategory? m_Filter;
        readonly Label m_Money;
        readonly Label m_Total;
        readonly Button m_Buy;
        readonly List<Row> m_Rows = new List<Row>();
        int m_LastLevel = -1;

        public OrderPanel(VisualElement root, Action<VisualElement> applyFonts) : base(root, applyFonts)
        {
            if (root == null)
                return;
            m_List = Q<ScrollView>("orderList");
            m_Tabs = Q<VisualElement>("orderTabs");
            m_Money = Q<Label>("orderMoney");
            m_Total = Q<Label>("orderTotal");
            m_Buy = Q<Button>("orderBuy");
            m_Buy.clicked += Buy;
            Q<Button>("orderClose").clicked += Close;
        }

        public void Open()
        {
            if (Root == null)
                return;
            BuildRows();
            Show();
            RefreshTexts();
        }

        void BuildRows()
        {
            var catalog = ProductCatalog.Current;
            if (catalog == null || m_Rows.Count == catalog.Count)
                return;
            m_List.Clear();
            m_Rows.Clear();
            BuildTabs(catalog);
            foreach (var product in catalog.Products)
            {
                if (product == null)
                    continue;
                var row = new Row { Product = product, Element = new VisualElement() };
                row.Element.AddToClassList("order-row");

                var swatch = new VisualElement();
                swatch.AddToClassList("order-row__swatch");
                swatch.style.backgroundColor = product.LabelColor;
                row.Element.Add(swatch);

                var text = new VisualElement();
                text.AddToClassList("order-row__text");
                row.Name = new Label();
                row.Name.AddToClassList("order-row__name");
                row.Name.AddToClassList(UIFontSettings.BoldClass);
                row.Details = new Label();
                row.Details.AddToClassList("order-row__details");
                text.Add(row.Name);
                text.Add(row.Details);
                row.Element.Add(text);

                var minus = new Button(() => ChangeBoxes(row, -1)) { text = "−" };
                minus.AddToClassList("km-button");
                minus.AddToClassList("order-row__button");
                row.Quantity = new Label("0");
                row.Quantity.AddToClassList("order-row__qty");
                row.Quantity.AddToClassList(UIFontSettings.BoldClass);
                var plus = new Button(() => ChangeBoxes(row, 1)) { text = "+" };
                plus.AddToClassList("km-button");
                plus.AddToClassList("order-row__button");
                row.Element.Add(minus);
                row.Element.Add(row.Quantity);
                row.Element.Add(plus);

                m_List.Add(row.Element);
                m_Rows.Add(row);
            }
            ApplyFonts?.Invoke(m_List);
            ApplyFilter();
        }

        void BuildTabs(ProductCatalog catalog)
        {
            if (m_Tabs == null)
                return;
            m_Tabs.Clear();
            m_TabButtons.Clear();
            var used = new HashSet<ProductCategory>();
            foreach (var product in catalog.Products)
            {
                if (product != null)
                    used.Add(product.Category);
            }
            AddTab(null);
            foreach (ProductCategory category in Enum.GetValues(typeof(ProductCategory)))
            {
                if (used.Contains(category))
                    AddTab(category);
            }
            ApplyFonts?.Invoke(m_Tabs);
        }

        void AddTab(ProductCategory? category)
        {
            var button = new Button(() =>
            {
                m_Filter = category;
                ApplyFilter();
            });
            button.AddToClassList("km-button");
            button.AddToClassList("order-tab");
            button.AddToClassList(UIFontSettings.BoldClass);
            m_Tabs.Add(button);
            m_TabButtons.Add((button, category));
        }

        static string TabKey(ProductCategory? category) =>
            category.HasValue ? "category." + category.Value.ToString().ToLowerInvariant() : "category.all";

        void ApplyFilter()
        {
            foreach (var (button, category) in m_TabButtons)
                button.EnableInClassList("order-tab--active", category == m_Filter);
            foreach (var row in m_Rows)
                row.Element.EnableInClassList("order-row--hidden", m_Filter.HasValue && row.Product.Category != m_Filter.Value);
            m_List.scrollOffset = Vector2.zero;
        }

        void ChangeBoxes(Row row, int delta)
        {
            var state = StoreState.Instance;
            if (state == null || row.Product.RequiredLevel > state.Level)
                return;
            row.Boxes = Mathf.Clamp(row.Boxes + delta, 0, state.MaxBoxesPerOrder);
            row.Quantity.text = row.Boxes.ToString();
            RefreshTotal();
        }

        long Total
        {
            get
            {
                long total = 0;
                foreach (var row in m_Rows)
                    total += row.Product.BoxCost * row.Boxes;
                return total;
            }
        }

        void Buy()
        {
            var state = StoreState.Instance;
            if (state == null)
                return;
            foreach (var row in m_Rows)
            {
                if (row.Boxes > 0)
                    state.RequestOrder(row.Product, row.Boxes);
                row.Boxes = 0;
                row.Quantity.text = "0";
            }
            Close();
        }

        public override void Tick()
        {
            var state = StoreState.Instance;
            if (state != null && state.Level != m_LastLevel)
                RefreshTexts();
            RefreshTotal();
        }

        void RefreshTotal()
        {
            var state = StoreState.Instance;
            if (state == null || m_Total == null)
                return;
            var total = Total;
            m_Money.text = Money.Format(state.Money);
            m_Total.text = Loc.Format("order.total", Money.Format(total));
            m_Buy.SetEnabled(total > 0 && total <= state.Money);
        }

        public override void RefreshTexts()
        {
            var state = StoreState.Instance;
            if (state == null || !IsOpen)
                return;
            m_LastLevel = state.Level;
            foreach (var (button, category) in m_TabButtons)
            {
                var count = 0;
                foreach (var row in m_Rows)
                {
                    if (!category.HasValue || row.Product.Category == category.Value)
                        count++;
                }
                button.text = $"{Loc.Get(TabKey(category))} ({count})";
            }
            foreach (var row in m_Rows)
            {
                var product = row.Product;
                var locked = product.RequiredLevel > state.Level;
                row.Element.EnableInClassList("order-row--locked", locked);
                row.Name.text = $"{product.DisplayName}  ·  {product.Brand}";
                row.Details.text = locked
                    ? Loc.Format("order.locked", product.RequiredLevel)
                    : Loc.Format("order.details", product.UnitsPerBox, Money.Format(product.BoxCost), Money.Format(product.UnitCost),
                        Money.Format(product.MarketPrice), Loc.Get("fixture." + product.Fixture.ToString().ToLowerInvariant()));
                if (locked && row.Boxes > 0)
                {
                    row.Boxes = 0;
                    row.Quantity.text = "0";
                }
            }
            RefreshTotal();
        }
    }
}
