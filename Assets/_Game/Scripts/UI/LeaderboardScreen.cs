using System;
using System.Collections.Generic;
using KurdiMart.Economy;
using KurdiMart.Localization;
using KurdiMart.Save;
using UnityEngine.UIElements;

namespace KurdiMart.UI
{
    /// <summary>
    /// Main menu leaderboards: tabs per stat (money, level, customers, items sold, deliveries, best
    /// day, days played), ranking the player's stores against the AI rival stores of the city.
    /// </summary>
    public sealed class LeaderboardScreen
    {
        static readonly LeaderboardStat[] s_Tabs =
        {
            LeaderboardStat.Money, LeaderboardStat.Level, LeaderboardStat.Customers, LeaderboardStat.ItemsSold,
            LeaderboardStat.Deliveries, LeaderboardStat.BestDay, LeaderboardStat.Days
        };

        readonly Action<VisualElement> m_ApplyFonts;
        readonly ScrollView m_List;
        readonly VisualElement m_TabBar;
        readonly Label m_Note;
        readonly List<(Button button, LeaderboardStat stat)> m_TabButtons = new List<(Button, LeaderboardStat)>();
        LeaderboardStat m_Stat = LeaderboardStat.Money;

        public LeaderboardScreen(VisualElement root, Action<VisualElement> applyFonts)
        {
            m_ApplyFonts = applyFonts;
            if (root == null)
                return;
            m_List = root.Q<ScrollView>("boardList");
            m_TabBar = root.Q<VisualElement>("boardTabs");
            m_Note = root.Q<Label>("boardNote");
            foreach (var stat in s_Tabs)
            {
                var tab = stat;
                var button = new Button(() =>
                {
                    m_Stat = tab;
                    Refresh();
                });
                button.AddToClassList("km-button");
                button.AddToClassList("board-tab");
                button.AddToClassList(UIFontSettings.BoldClass);
                m_TabBar?.Add(button);
                m_TabButtons.Add((button, stat));
            }
        }

        public void Open() => Refresh();

        static string Key(LeaderboardStat stat) => "board." + stat.ToString().ToLowerInvariant();

        static string Format(LeaderboardEntry entry, LeaderboardStat stat)
        {
            var value = entry.Value(stat);
            switch (stat)
            {
                case LeaderboardStat.Money:
                case LeaderboardStat.BestDay:
                    return Money.Format(value);
                case LeaderboardStat.Level:
                    return Loc.Format("board.level_value", value);
                default:
                    return Money.Number(value);
            }
        }

        /// <summary>Rebuilds the list (also called after the language changes).</summary>
        public void Refresh()
        {
            if (m_List == null)
                return;
            foreach (var (button, stat) in m_TabButtons)
            {
                button.text = Loc.Get(Key(stat));
                button.EnableInClassList("board-tab--active", stat == m_Stat);
            }
            if (m_Note != null)
                m_Note.text = Loc.Get("board.note");

            m_List.Clear();
            var entries = LocalLeaderboard.Build(m_Stat);
            for (var i = 0; i < entries.Count; i++)
                m_List.Add(Row(i + 1, entries[i]));
            m_ApplyFonts?.Invoke(m_List);
            m_ApplyFonts?.Invoke(m_TabBar);
        }

        VisualElement Row(int rank, LeaderboardEntry entry)
        {
            var row = new VisualElement();
            row.AddToClassList("board-row");
            row.EnableInClassList("board-row--player", entry.IsPlayer);
            if (rank <= 3)
                row.AddToClassList("board-row--top" + rank);

            var rankLabel = new Label(rank.ToString());
            rankLabel.AddToClassList("board-row__rank");
            rankLabel.AddToClassList(UIFontSettings.BoldClass);
            row.Add(rankLabel);

            var logo = new StoreLogoElement(entry.Logo) { pickingMode = PickingMode.Ignore };
            logo.AddToClassList("board-row__logo");
            row.Add(logo);

            var text = new VisualElement();
            text.AddToClassList("board-row__text");
            var name = new Label(entry.StoreName);
            name.AddToClassList("board-row__name");
            name.AddToClassList(UIFontSettings.BoldClass);
            var owner = new Label(entry.IsRival
                ? Loc.Format("board.rival_owner", entry.OwnerName)
                : Loc.Format("board.your_store", entry.OwnerName, entry.Slot));
            owner.AddToClassList("board-row__owner");
            text.Add(name);
            text.Add(owner);
            row.Add(text);

            var value = new Label(Format(entry, m_Stat));
            value.AddToClassList("board-row__value");
            value.AddToClassList(UIFontSettings.BoldClass);
            row.Add(value);
            return row;
        }
    }
}
