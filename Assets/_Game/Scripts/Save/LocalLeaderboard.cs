using System;
using System.Collections.Generic;
using KurdiMart.Core;
using UnityEngine;

namespace KurdiMart.Save
{
    /// <summary>What a leaderboard ranks stores by.</summary>
    public enum LeaderboardStat
    {
        Money,
        Level,
        Customers,
        ItemsSold,
        Deliveries,
        BestDay,
        Days
    }

    /// <summary>One store on a leaderboard (one of the player's saves, or an AI rival).</summary>
    public sealed class LeaderboardEntry
    {
        public string StoreName;
        public string OwnerName;
        public StoreLogo Logo;
        public bool IsPlayer;
        public bool IsRival;
        public int Slot;
        public long Money;
        public int Level;
        public int Customers;
        public int ItemsSold;
        public int Deliveries;
        public long BestDay;
        public int Days;

        public long Value(LeaderboardStat stat)
        {
            switch (stat)
            {
                case LeaderboardStat.Money: return Money;
                case LeaderboardStat.Level: return Level;
                case LeaderboardStat.Customers: return Customers;
                case LeaderboardStat.ItemsSold: return ItemsSold;
                case LeaderboardStat.Deliveries: return Deliveries;
                case LeaderboardStat.BestDay: return BestDay;
                default: return Days;
            }
        }
    }

    /// <summary>Totals over all of the player's stores, for the Profile screen.</summary>
    public struct CareerStats
    {
        public int Stores;
        public long Revenue;
        public long Profit;
        public int Customers;
        public int ItemsSold;
        public int Deliveries;
        public long BestDay;
        public int HighestLevel;
        public int Days;
    }

    /// <summary>
    /// Leaderboards on this device: the player's stores (save slots) against the AI rival
    /// supermarkets of their world. Rivals grow with the player's own progress, so there is always
    /// someone to beat. Online leaderboards (Unity Gaming Services) are added with online play.
    /// </summary>
    public static class LocalLeaderboard
    {
        sealed class Rival
        {
            public string Store;
            public string Owner;
            public float Skill;
            public int DayOffset;
            public int Seed;
            public StoreLogo Logo;
        }

        static StoreLogo L(int emblem, int shape, int background, int foreground) =>
            new StoreLogo { Emblem = emblem, Shape = shape, Background = background, Foreground = foreground };

        // Fictional stores and owners of the city, each with its own logo
        // (emblem, shape, background, foreground: see StoreLogo.EmblemKeys and StoreLogo.Palette).
        static readonly Rival[] s_Rivals =
        {
            new Rival { Store = "سوپەرمارکێتی زاگرۆس", Owner = "Karwan", Skill = 1.35f, DayOffset = 6, Seed = 11, Logo = L(1, 1, 8, 9) },
            new Rival { Store = "Azadi Market", Owner = "Shilan", Skill = 1.15f, DayOffset = 3, Seed = 23, Logo = L(2, 0, 2, 1) },
            new Rival { Store = "أسواق الربيع", Owner = "Ahmed", Skill = 1.05f, DayOffset = 1, Seed = 37, Logo = L(3, 2, 6, 9) },
            new Rival { Store = "Sarchinar Fresh", Owner = "Dilan", Skill = 0.95f, DayOffset = 4, Seed = 41, Logo = L(8, 3, 3, 9) },
            new Rival { Store = "مارکێتی گۆیژە", Owner = "Rebwar", Skill = 0.88f, DayOffset = 0, Seed = 53, Logo = L(4, 1, 5, 1) },
            new Rival { Store = "Nali Mart", Owner = "Huda", Skill = 0.8f, DayOffset = 2, Seed = 67, Logo = L(6, 2, 4, 9) },
            new Rival { Store = "أسواق النخيل", Owner = "Sherko", Skill = 0.72f, DayOffset = -1, Seed = 71, Logo = L(5, 0, 11, 1) },
            new Rival { Store = "Bawan Market", Owner = "Avin", Skill = 0.64f, DayOffset = 1, Seed = 83, Logo = L(9, 3, 7, 9) },
            new Rival { Store = "مارکێتی ڕاسان", Owner = "Bestun", Skill = 0.55f, DayOffset = -2, Seed = 97, Logo = L(7, 0, 10, 1) }
        };

        public static List<LeaderboardEntry> Build(LeaderboardStat stat)
        {
            var entries = new List<LeaderboardEntry>();
            var bestDay = 1;
            for (var slot = 1; slot <= LocalSaveStore.SlotCount; slot++)
            {
                var data = LocalSaveStore.Peek(slot);
                if (data == null)
                    continue;
                bestDay = Mathf.Max(bestDay, data.Day);
                entries.Add(FromSave(data, slot));
            }

            foreach (var rival in s_Rivals)
                entries.Add(FromRival(rival, bestDay));

            entries.Sort((a, b) =>
            {
                var compare = b.Value(stat).CompareTo(a.Value(stat));
                if (compare != 0)
                    return compare;
                // Ties: the player first, then by money.
                if (a.IsPlayer != b.IsPlayer)
                    return a.IsPlayer ? -1 : 1;
                return b.Money.CompareTo(a.Money);
            });
            return entries;
        }

        public static CareerStats Career()
        {
            var career = new CareerStats();
            for (var slot = 1; slot <= LocalSaveStore.SlotCount; slot++)
            {
                var data = LocalSaveStore.Peek(slot);
                if (data == null)
                    continue;
                career.Stores++;
                career.Revenue += data.LifetimeRevenue;
                career.Profit += data.LifetimeProfit;
                career.Customers += data.LifetimeCustomers;
                career.ItemsSold += data.LifetimeItemsSold;
                career.Deliveries += Deliveries(data);
                career.BestDay = Math.Max(career.BestDay, data.BestDayProfit);
                career.HighestLevel = Mathf.Max(career.HighestLevel, data.Level);
                career.Days += Mathf.Max(0, data.DaysCompleted);
            }
            return career;
        }

        /// <summary>Stock deliveries received plus home deliveries made.</summary>
        static int Deliveries(StoreSaveData data) => data.LifetimeBoxesReceived + data.HomeDeliveries;

        static LeaderboardEntry FromSave(StoreSaveData data, int slot) => new LeaderboardEntry
        {
            StoreName = string.IsNullOrEmpty(data.StoreName) ? "KurdiMart" : data.StoreName,
            OwnerName = string.IsNullOrEmpty(data.OwnerName) ? GameSettings.PlayerName : data.OwnerName,
            Logo = data.Logo != 0 ? StoreLogo.Unpack(data.Logo) : PlayerProfile.Logo,
            IsPlayer = true,
            Slot = slot,
            Money = data.Money,
            Level = Mathf.Max(1, data.Level),
            Customers = data.LifetimeCustomers,
            ItemsSold = data.LifetimeItemsSold,
            Deliveries = Deliveries(data),
            BestDay = data.BestDayProfit,
            Days = Mathf.Max(0, data.DaysCompleted)
        };

        static LeaderboardEntry FromRival(Rival rival, int playerDay)
        {
            var random = new System.Random(rival.Seed * 7919 + playerDay);
            var days = Mathf.Max(1, playerDay + rival.DayOffset);
            var skill = rival.Skill * (0.95f + (float)random.NextDouble() * 0.1f);
            var customersPerDay = 26f * skill + days * 0.6f;
            var customers = Mathf.RoundToInt(customersPerDay * days);
            var bestDay = (long)(Mathf.Round(38000f * skill * (1f + days * 0.04f) / 250f) * 250f);
            return new LeaderboardEntry
            {
                StoreName = rival.Store,
                OwnerName = rival.Owner,
                Logo = rival.Logo,
                IsRival = true,
                Money = (long)(Mathf.Round((150000f + bestDay * 0.55f * days) / 250f) * 250f),
                Level = 1 + Mathf.FloorToInt(Mathf.Sqrt(days * 2.2f * skill)),
                Customers = customers,
                ItemsSold = Mathf.RoundToInt(customers * (2.2f + skill * 0.5f)),
                Deliveries = Mathf.RoundToInt(days * (2.5f + 2f * skill)),
                BestDay = bestDay,
                Days = days
            };
        }
    }
}
