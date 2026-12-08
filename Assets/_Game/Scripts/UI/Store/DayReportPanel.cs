using System;
using KurdiMart.Economy;
using KurdiMart.Localization;
using UnityEngine.UIElements;

namespace KurdiMart.UI.Store
{
    /// <summary>End-of-day report: income, costs, bills, customers, reputation and profit.</summary>
    public sealed class DayReportPanel : HudPanel
    {
        readonly Label m_Title;
        readonly VisualElement m_Rows;
        readonly Label m_Profit;

        public event Action MainMenuRequested;

        public DayReportPanel(VisualElement root, Action<VisualElement> applyFonts) : base(root, applyFonts)
        {
            if (root == null)
                return;
            m_Title = Q<Label>("reportTitle");
            m_Rows = Q<VisualElement>("reportRows");
            m_Profit = Q<Label>("reportProfit");
            Q<Button>("reportNextDay").clicked += () => StoreState.Instance?.RequestNextDay();
            Q<Button>("reportMenu").clicked += () => MainMenuRequested?.Invoke();
        }

        public void Open()
        {
            if (Root == null)
                return;
            Show();
            RefreshTexts();
        }

        public override void RefreshTexts()
        {
            var state = StoreState.Instance;
            if (state == null || !IsOpen)
                return;
            var stats = state.Today;
            m_Title.text = Loc.Format("report.title", state.Day);
            m_Rows.Clear();
            AddRow("report.revenue", Money.Format(stats.Revenue));
            if (stats.DeliveryIncome > 0)
                AddRow("report.deliveries", $"{Money.Format(stats.DeliveryIncome)} ({stats.Deliveries})");
            if (stats.Rewards > 0)
                AddRow("report.rewards", Money.Format(stats.Rewards));
            AddRow("report.stock", Cost(stats.StockCost));
            AddRow("report.bills", Cost(stats.Bills));
            if (stats.Wages > 0)
                AddRow("report.wages", Cost(stats.Wages));
            if (stats.Investments > 0)
                AddRow("report.investments", Cost(stats.Investments));
            if (stats.ChangeLost > 0)
                AddRow("report.change_lost", Cost(stats.ChangeLost));
            AddRow("report.customers", stats.Customers.ToString());
            AddRow("report.lost_customers", stats.LostCustomers.ToString());
            AddRow("report.items", stats.ItemsSold.ToString());
            var delta = state.Reputation - stats.ReputationStart;
            AddRow("report.rating", $"{state.Reputation:0.0} ★ ({(delta >= 0 ? "+" : "")}{delta:0.00})");
            AddRow("report.money", Money.Format(state.Money));
            ApplyFonts?.Invoke(m_Rows);

            var profit = stats.Profit;
            m_Profit.text = Loc.Format(profit >= 0 ? "report.profit" : "report.loss", Money.Format(Math.Abs(profit)));
            m_Profit.EnableInClassList("report-profit--loss", profit < 0);
        }

        void AddRow(string key, string value)
        {
            var row = new VisualElement();
            row.AddToClassList("info-row");
            var name = new Label(Loc.Get(key));
            name.AddToClassList("info-row__key");
            var number = new Label(value);
            number.AddToClassList("info-row__value");
            number.AddToClassList(UIFontSettings.BoldClass);
            row.Add(name);
            row.Add(number);
            m_Rows.Add(row);
        }

        /// <summary>An expense: "−5,000 IQD", or "0 IQD" when there was none.</summary>
        static string Cost(long amount) => amount > 0 ? "−" + Money.Format(amount) : Money.Format(0);
    }
}
