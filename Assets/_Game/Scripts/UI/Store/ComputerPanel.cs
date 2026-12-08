using System;
using System.Collections.Generic;
using KurdiMart.Delivery;
using KurdiMart.Economy;
using KurdiMart.Inventory;
using KurdiMart.Localization;
using KurdiMart.Net;
using KurdiMart.Progression;
using UnityEngine;
using UnityEngine.UIElements;

namespace KurdiMart.UI.Store
{
    /// <summary>
    /// The office computer. Tabs: order stock (category tabs, boxes per product, total, buy),
    /// product licenses, store upgrades, staff and online (home delivery) orders.
    /// </summary>
    public sealed class ComputerPanel : HudPanel
    {
        enum Page
        {
            Stock,
            Licenses,
            Upgrades,
            Staff,
            Deliveries
        }

        sealed class Row
        {
            public ProductDefinition Product;
            public VisualElement Element;
            public Label Name;
            public Label Details;
            public Label Quantity;
            public int Boxes;
        }

        /// <summary>A card on the licenses, upgrades, staff or deliveries page.</summary>
        sealed class ShopRow
        {
            public VisualElement Element;
            public Label Name;
            public Label Details;
            public Label Status;
            public Button Action;
            public Action Refresh;
        }

        readonly ScrollView m_List;
        readonly ScrollView m_ShopList;
        readonly VisualElement m_Tabs;
        readonly VisualElement m_PageTabs;
        readonly List<(Button button, ProductCategory? category)> m_TabButtons = new List<(Button, ProductCategory?)>();
        readonly List<(Button button, Page page)> m_PageButtons = new List<(Button, Page)>();
        ProductCategory? m_Filter;
        readonly Label m_Money;
        readonly Label m_Total;
        readonly Button m_Buy;
        readonly List<Row> m_Rows = new List<Row>();
        readonly List<ShopRow> m_ShopRows = new List<ShopRow>();
        Page m_Page = Page.Stock;
        int m_LastLevel = -1;
        int m_LastUpgradesVersion = -1;
        int m_ShopSignature = int.MinValue;
        int m_LanguageVersion;

        public ComputerPanel(VisualElement root, Action<VisualElement> applyFonts) : base(root, applyFonts)
        {
            if (root == null)
                return;
            m_List = Q<ScrollView>("orderList");
            m_ShopList = Q<ScrollView>("shopList");
            m_Tabs = Q<VisualElement>("orderTabs");
            m_PageTabs = Q<VisualElement>("computerTabs");
            m_Money = Q<Label>("orderMoney");
            m_Total = Q<Label>("orderTotal");
            m_Buy = Q<Button>("orderBuy");
            m_Buy.clicked += Buy;
            Q<Button>("orderClose").clicked += Close;
            BuildPageTabs();
        }

        public void Open()
        {
            if (Root == null)
                return;
            BuildRows();
            Show();
            ShowPage(m_Page);
            RefreshTexts();
        }

        // ---------- page tabs ----------

        void BuildPageTabs()
        {
            if (m_PageTabs == null)
                return;
            foreach (Page page in Enum.GetValues(typeof(Page)))
            {
                var target = page;
                var button = new Button(() => ShowPage(target));
                button.AddToClassList("km-button");
                button.AddToClassList("computer-tab");
                button.AddToClassList(UIFontSettings.BoldClass);
                m_PageTabs.Add(button);
                m_PageButtons.Add((button, page));
            }
        }

        static string PageKey(Page page) => "computer.tab_" + page.ToString().ToLowerInvariant();

        void ShowPage(Page page)
        {
            m_Page = page;
            foreach (var (button, p) in m_PageButtons)
                button.EnableInClassList("computer-tab--active", p == page);
            var stock = page == Page.Stock;
            m_Tabs?.EnableInClassList(Hidden, !stock);
            m_List?.EnableInClassList(Hidden, !stock);
            m_ShopList?.EnableInClassList(Hidden, stock);
            m_Buy?.EnableInClassList(Hidden, !stock);
            m_ShopSignature = int.MinValue;
            if (!stock)
                RefreshShop();
            RefreshTotal();
        }

        // ---------- stock ordering ----------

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
            if (state == null || !state.IsProductUnlocked(row.Product))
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
            var upgrades = StoreUpgrades.Instance;
            var upgradesVersion = upgrades != null ? upgrades.Version : 0;
            if (state != null && (state.Level != m_LastLevel || upgradesVersion != m_LastUpgradesVersion))
                RefreshTexts();
            if (m_Page != Page.Stock)
                RefreshShop();
            RefreshTotal();
        }

        void RefreshTotal()
        {
            var state = StoreState.Instance;
            if (state == null || m_Total == null)
                return;
            m_Money.text = Money.Format(state.Money);
            switch (m_Page)
            {
                case Page.Stock:
                    var total = Total;
                    m_Total.text = Loc.Format("order.total", Money.Format(total));
                    m_Buy.SetEnabled(total > 0 && total <= state.Money);
                    break;
                case Page.Staff:
                    var wages = StoreUpgrades.Instance != null ? StoreUpgrades.Instance.DailyWages : 0;
                    m_Total.text = Loc.Format("staff.total_wages", Money.Format(wages));
                    break;
                default:
                    m_Total.text = Loc.Format("hud.level", state.Level, state.Xp, state.XpForNextLevel);
                    break;
            }
        }

        public override void RefreshTexts()
        {
            var state = StoreState.Instance;
            if (state == null || !IsOpen)
                return;
            m_LanguageVersion++;
            m_LastLevel = state.Level;
            m_LastUpgradesVersion = StoreUpgrades.Instance != null ? StoreUpgrades.Instance.Version : 0;
            foreach (var (button, page) in m_PageButtons)
                button.text = Loc.Get(PageKey(page));
            ApplyFonts?.Invoke(m_PageTabs);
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
                var locked = !state.IsProductUnlocked(product);
                row.Element.EnableInClassList("order-row--locked", locked);
                row.Name.text = $"{product.DisplayName}  ·  {product.Brand}";
                row.Details.text = locked
                    ? LockedText(state, product)
                    : Loc.Format("order.details", product.UnitsPerBox, Money.Format(product.BoxCost), Money.Format(product.UnitCost),
                        Money.Format(product.MarketPrice), Loc.Get("fixture." + product.Fixture.ToString().ToLowerInvariant()));
                if (locked && row.Boxes > 0)
                {
                    row.Boxes = 0;
                    row.Quantity.text = "0";
                }
            }
            m_ShopSignature = int.MinValue;
            RefreshTotal();
        }

        static string LockedText(StoreState state, ProductDefinition product)
        {
            if (product.RequiredLevel > state.Level)
                return Loc.Format("order.locked", product.RequiredLevel);
            return Loc.Format("order.needs_license", Loc.Get("category." + product.Category.ToString().ToLowerInvariant()));
        }

        // ---------- licenses, upgrades, staff, online orders ----------

        /// <summary>Rebuilds the cards when what they show changes; otherwise only refreshes their state.</summary>
        void RefreshShop()
        {
            if (m_ShopList == null)
                return;
            var upgrades = StoreUpgrades.Instance;
            var deliveries = HomeDeliveryService.Instance;
            var signature = HashCode.Combine(m_Page, upgrades != null ? upgrades.Version : 0,
                m_Page == Page.Deliveries && deliveries != null ? deliveries.Version : 0, m_LanguageVersion);
            if (signature != m_ShopSignature)
            {
                m_ShopSignature = signature;
                BuildShop();
            }
            foreach (var row in m_ShopRows)
                row.Refresh?.Invoke();
        }

        void BuildShop()
        {
            m_ShopList.Clear();
            m_ShopRows.Clear();
            var upgrades = StoreUpgrades.Instance;
            var catalog = upgrades != null ? upgrades.Catalog : ProgressionCatalog.Current;
            if (catalog == null || upgrades == null)
                return;
            switch (m_Page)
            {
                case Page.Licenses:
                    BuildLicenses(catalog, upgrades);
                    break;
                case Page.Upgrades:
                    BuildUpgrades(catalog, upgrades);
                    break;
                case Page.Staff:
                    BuildStaff(catalog, upgrades);
                    break;
                case Page.Deliveries:
                    BuildDeliveries();
                    break;
            }
            ApplyFonts?.Invoke(m_ShopList);
        }

        ShopRow AddShopRow(string name, string details)
        {
            var row = new ShopRow { Element = new VisualElement() };
            row.Element.AddToClassList("order-row");
            row.Element.AddToClassList("shop-row");
            var text = new VisualElement();
            text.AddToClassList("order-row__text");
            row.Name = new Label(name);
            row.Name.AddToClassList("order-row__name");
            row.Name.AddToClassList(UIFontSettings.BoldClass);
            row.Details = new Label(details);
            row.Details.AddToClassList("order-row__details");
            text.Add(row.Name);
            text.Add(row.Details);
            row.Element.Add(text);
            row.Status = new Label();
            row.Status.AddToClassList("shop-row__status");
            row.Status.AddToClassList(UIFontSettings.BoldClass);
            row.Element.Add(row.Status);
            m_ShopList.Add(row.Element);
            m_ShopRows.Add(row);
            return row;
        }

        static Button AddAction(ShopRow row, Action onClick)
        {
            var button = new Button(onClick);
            button.AddToClassList("km-button");
            button.AddToClassList("km-button--primary");
            button.AddToClassList("shop-row__action");
            button.AddToClassList(UIFontSettings.BoldClass);
            row.Element.Add(button);
            row.Action = button;
            return button;
        }

        static void SetState(ShopRow row, string status, string action, bool enabled, bool owned, bool locked)
        {
            row.Status.text = status;
            row.Element.EnableInClassList("shop-row--owned", owned);
            row.Element.EnableInClassList("order-row--locked", locked);
            if (row.Action == null)
                return;
            row.Action.text = action;
            row.Action.EnableInClassList(Hidden, string.IsNullOrEmpty(action));
            row.Action.SetEnabled(enabled);
        }

        void BuildLicenses(ProgressionCatalog catalog, StoreUpgrades upgrades)
        {
            foreach (var license in catalog.Licenses)
            {
                if (license == null)
                    continue;
                var products = 0;
                var productCatalog = ProductCatalog.Current;
                if (productCatalog != null)
                {
                    foreach (var product in productCatalog.Products)
                    {
                        if (product != null && product.Category == license.Category)
                            products++;
                    }
                }
                var row = AddShopRow(license.DisplayName, Loc.Format("license.details", products));
                AddAction(row, () => upgrades.RequestBuyLicense(license.Category));
                row.Refresh = () =>
                {
                    var state = StoreState.Instance;
                    if (state == null)
                        return;
                    if (upgrades.HasLicense(license.Category))
                        SetState(row, Loc.Get(license.Starter ? "shop.starter" : "shop.owned"), null, false, true, false);
                    else if (state.Level < license.RequiredLevel)
                        SetState(row, Loc.Format("shop.needs_level", license.RequiredLevel), Money.Format(license.Price), false, false, true);
                    else
                        SetState(row, Money.Format(license.Price), Loc.Get("shop.buy"), state.Money >= license.Price, false, false);
                };
            }
        }

        void BuildUpgrades(ProgressionCatalog catalog, StoreUpgrades upgrades)
        {
            foreach (var upgrade in catalog.Upgrades)
            {
                if (upgrade == null)
                    continue;
                var row = AddShopRow(upgrade.DisplayName, upgrade.Description);
                AddAction(row, () => upgrades.RequestBuyUpgrade(upgrade));
                row.Refresh = () =>
                {
                    var state = StoreState.Instance;
                    if (state == null)
                        return;
                    if (upgrades.HasUpgrade(upgrade))
                        SetState(row, Loc.Get("shop.built"), null, false, true, false);
                    else if (state.Level < upgrade.RequiredLevel)
                        SetState(row, Loc.Format("shop.needs_level", upgrade.RequiredLevel), Money.Format(upgrade.Price), false, false, true);
                    else if (upgrade.Requires != null && !upgrades.HasUpgrade(upgrade.Requires))
                        SetState(row, Loc.Format("shop.needs_first", upgrade.Requires.DisplayName), Money.Format(upgrade.Price), false, false, true);
                    else
                        SetState(row, Money.Format(upgrade.Price), Loc.Get("shop.buy"), state.Money >= upgrade.Price, false, false);
                };
            }
        }

        void BuildStaff(ProgressionCatalog catalog, StoreUpgrades upgrades)
        {
            foreach (var staff in catalog.Staff)
            {
                if (staff == null)
                    continue;
                var row = AddShopRow(staff.DisplayName,
                    staff.Description + "\n" + Loc.Format("staff.wage", Money.Format(staff.DailyWage)));
                AddAction(row, () => upgrades.RequestSetHired(staff.Role, !upgrades.IsHired(staff.Role)));
                row.Refresh = () =>
                {
                    var state = StoreState.Instance;
                    if (state == null)
                        return;
                    if (upgrades.IsHired(staff.Role))
                        SetState(row, Loc.Get("staff.working"), Loc.Get("staff.dismiss"), true, true, false);
                    else if (state.Level < staff.RequiredLevel)
                        SetState(row, Loc.Format("shop.needs_level", staff.RequiredLevel), Loc.Get("staff.hire"), false, false, true);
                    else
                        SetState(row, string.Empty, Loc.Get("staff.hire"), true, false, false);
                };
            }
        }

        void BuildDeliveries()
        {
            var service = HomeDeliveryService.Instance;
            if (service == null || !service.Unlocked)
            {
                var upgrade = ProgressionCatalog.Current != null
                    ? ProgressionCatalog.Current.GetUpgrade(ProgressionCatalog.Current.IndexOfUpgrade(service != null ? service.RequiredUpgrade : "home_delivery"))
                    : null;
                var info = AddShopRow(Loc.Get("delivery.locked_title"),
                    Loc.Format("delivery.locked", upgrade != null ? upgrade.DisplayName : string.Empty));
                info.Refresh = () => SetState(info, string.Empty, null, false, false, false);
                return;
            }

            var any = false;
            for (var i = 0; i < service.Count; i++)
            {
                var job = service.Get(i);
                var product = ProductCatalog.Get(job.Product);
                if (product == null)
                    continue;
                any = true;
                var house = DeliveryHouse.Find(job.House);
                var meters = house != null && StoreState.Instance != null
                    ? Mathf.RoundToInt(Vector3.Distance(StoreState.Instance.transform.position, house.transform.position))
                    : 0;
                var row = AddShopRow(Loc.Format("delivery.order_title", job.Quantity, product.DisplayName, job.House),
                    Loc.Format("delivery.order_details", Money.Format(job.Payment), meters));
                var jobId = job.Id;
                if (!job.Accepted)
                    AddAction(row, () => service.RequestAccept(jobId));
                var captured = job;
                row.Refresh = () =>
                {
                    var left = FormatTime(service.SecondsLeft(captured));
                    if (captured.Accepted)
                    {
                        var mine = NetworkPlayer.Local != null && captured.Courier == NetworkPlayer.Local.OwnerClientId;
                        SetState(row, Loc.Format(mine ? "delivery.yours" : "delivery.on_the_way", left), null, false, true, false);
                    }
                    else
                    {
                        var busy = service.TryGetLocalJob(out _);
                        SetState(row, Loc.Format("delivery.expires", left), Loc.Get("delivery.accept"), !busy, false, false);
                    }
                };
            }

            if (!any)
            {
                var empty = AddShopRow(Loc.Get("delivery.none_title"), Loc.Get("delivery.none"));
                empty.Refresh = () => SetState(empty, string.Empty, null, false, false, false);
            }
        }

        public static string FormatTime(float seconds)
        {
            var total = Mathf.CeilToInt(Mathf.Max(0f, seconds));
            return $"{total / 60}:{total % 60:00}";
        }
    }
}
