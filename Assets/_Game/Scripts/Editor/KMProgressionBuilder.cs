using System.Collections.Generic;
using KurdiMart.Inventory;
using KurdiMart.Progression;
using UnityEditor;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// Licenses, store upgrades, staff jobs and the daily/weekly task pool (ScriptableObjects under
    /// ScriptableObjects/Progression), plus the ProgressionCatalog that lists them in a fixed order.
    /// Safe to run again: assets keep their GUIDs, values are overwritten from the tables below.
    /// Keep the order of the upgrade and task tables: saves store upgrade ids and task ids, but the
    /// network sends list indices, so both sides must have the same catalog.
    /// </summary>
    internal static class KMProgressionBuilder
    {
        // category, starter, level, price
        static readonly (ProductCategory category, bool starter, int level, long price)[] s_Licenses =
        {
            (ProductCategory.Drinks, true, 1, 0),
            (ProductCategory.Groceries, true, 1, 0),
            (ProductCategory.Snacks, true, 1, 0),
            (ProductCategory.Bakery, true, 1, 0),
            (ProductCategory.Household, false, 2, 30000),
            (ProductCategory.Dairy, false, 3, 45000),
            (ProductCategory.Frozen, false, 4, 70000),
            (ProductCategory.Digital, false, 7, 150000),
            (ProductCategory.Electronics, false, 6, 200000)
        };

        // id, level, price, requires, owned by saves made before upgrades existed
        static readonly (string id, int level, long price, string requires, bool legacy)[] s_Upgrades =
        {
            ("aisle_b", 2, 35000, null, true),
            ("fridges", 3, 50000, null, true),
            ("freezers", 4, 60000, null, true),
            ("home_delivery", 3, 25000, null, false),
            ("back_hall", 5, 150000, null, false),
            ("hall_shelves", 5, 60000, "back_hall", false),
            ("hall_coolers", 6, 110000, "back_hall", false)
        };

        static readonly (StaffRole role, int level, long wage)[] s_Staff =
        {
            (StaffRole.Cleaner, 2, 6000),
            (StaffRole.Cashier, 3, 12000),
            (StaffRole.Restocker, 4, 10000)
        };

        // id, type, period, target, money, xp, min level, required upgrade
        static readonly (string id, TaskType type, TaskPeriod period, long target, long money, int xp, int level, string upgrade)[] s_Tasks =
        {
            ("d_serve_10", TaskType.ServeCustomers, TaskPeriod.Daily, 10, 3000, 40, 1, null),
            ("d_serve_20", TaskType.ServeCustomers, TaskPeriod.Daily, 20, 7000, 80, 3, null),
            ("d_sell_30", TaskType.SellItems, TaskPeriod.Daily, 30, 3000, 40, 1, null),
            ("d_sell_60", TaskType.SellItems, TaskPeriod.Daily, 60, 7000, 80, 3, null),
            ("d_revenue_50k", TaskType.EarnRevenue, TaskPeriod.Daily, 50000, 4000, 50, 1, null),
            ("d_revenue_150k", TaskType.EarnRevenue, TaskPeriod.Daily, 150000, 10000, 100, 4, null),
            ("d_stock_40", TaskType.StockItems, TaskPeriod.Daily, 40, 2500, 40, 1, null),
            ("d_stock_100", TaskType.StockItems, TaskPeriod.Daily, 100, 6000, 70, 3, null),
            ("d_boxes_5", TaskType.ReceiveBoxes, TaskPeriod.Daily, 5, 2000, 30, 1, null),
            ("d_clean_3", TaskType.CleanMesses, TaskPeriod.Daily, 3, 2500, 40, 1, null),
            ("d_clean_6", TaskType.CleanMesses, TaskPeriod.Daily, 6, 5000, 70, 3, null),
            ("d_delivery_1", TaskType.HomeDeliveries, TaskPeriod.Daily, 1, 4000, 60, 1, "home_delivery"),
            ("d_delivery_3", TaskType.HomeDeliveries, TaskPeriod.Daily, 3, 10000, 120, 4, "home_delivery"),
            ("d_happy_8", TaskType.HappyCustomers, TaskPeriod.Daily, 8, 4000, 60, 1, null),
            ("w_serve_100", TaskType.ServeCustomers, TaskPeriod.Weekly, 100, 40000, 400, 1, null),
            ("w_sell_300", TaskType.SellItems, TaskPeriod.Weekly, 300, 40000, 400, 1, null),
            ("w_revenue_500k", TaskType.EarnRevenue, TaskPeriod.Weekly, 500000, 50000, 500, 2, null),
            ("w_days_5", TaskType.FinishDays, TaskPeriod.Weekly, 5, 30000, 300, 1, null),
            ("w_profit_50k", TaskType.ProfitDay, TaskPeriod.Weekly, 50000, 40000, 400, 2, null),
            ("w_clean_20", TaskType.CleanMesses, TaskPeriod.Weekly, 20, 25000, 300, 1, null),
            ("w_deliveries_8", TaskType.HomeDeliveries, TaskPeriod.Weekly, 8, 60000, 600, 1, "home_delivery"),
            ("w_stock_400", TaskType.StockItems, TaskPeriod.Weekly, 400, 35000, 350, 1, null)
        };

        public static ProgressionCatalog Build()
        {
            var root = KMPaths.Progression;
            KMUtil.EnsureFolder(root + "/Licenses");
            KMUtil.EnsureFolder(root + "/Upgrades");
            KMUtil.EnsureFolder(root + "/Staff");
            KMUtil.EnsureFolder(root + "/Tasks");

            var licenses = new List<LicenseDefinition>();
            foreach (var (category, starter, level, price) in s_Licenses)
            {
                var asset = KMUtil.LoadOrCreate<LicenseDefinition>($"{root}/Licenses/License_{category}.asset");
                KMUtil.SetEnum(asset, "m_Category", (int)category);
                KMUtil.Set(asset, "m_Starter", starter);
                KMUtil.Set(asset, "m_RequiredLevel", level);
                KMUtil.Set(asset, "m_Price", price);
                licenses.Add(asset);
            }

            var upgrades = new List<UpgradeDefinition>();
            var byId = new Dictionary<string, UpgradeDefinition>();
            foreach (var (id, level, price, _, legacy) in s_Upgrades)
            {
                var asset = KMUtil.LoadOrCreate<UpgradeDefinition>($"{root}/Upgrades/Upgrade_{id}.asset");
                KMUtil.Set(asset, "m_Id", id);
                KMUtil.Set(asset, "m_RequiredLevel", level);
                KMUtil.Set(asset, "m_Price", price);
                KMUtil.Set(asset, "m_OwnedByOldSaves", legacy);
                upgrades.Add(asset);
                byId[id] = asset;
            }
            foreach (var (id, _, _, requires, _) in s_Upgrades)
                KMUtil.Set(byId[id], "m_Requires", requires != null ? byId[requires] : null);

            var staff = new List<StaffDefinition>();
            foreach (var (role, level, wage) in s_Staff)
            {
                var asset = KMUtil.LoadOrCreate<StaffDefinition>($"{root}/Staff/Staff_{role}.asset");
                KMUtil.SetEnum(asset, "m_Role", (int)role);
                KMUtil.Set(asset, "m_RequiredLevel", level);
                KMUtil.Set(asset, "m_DailyWage", wage);
                staff.Add(asset);
            }

            var tasks = new List<TaskDefinition>();
            foreach (var (id, type, period, target, money, xp, level, upgrade) in s_Tasks)
            {
                var asset = KMUtil.LoadOrCreate<TaskDefinition>($"{root}/Tasks/Task_{id}.asset");
                KMUtil.Set(asset, "m_Id", id);
                KMUtil.SetEnum(asset, "m_Type", (int)type);
                KMUtil.SetEnum(asset, "m_Period", (int)period);
                KMUtil.Set(asset, "m_Target", target);
                KMUtil.Set(asset, "m_RewardMoney", money);
                KMUtil.Set(asset, "m_RewardXp", xp);
                KMUtil.Set(asset, "m_MinLevel", level);
                KMUtil.Set(asset, "m_RequiresUpgrade", upgrade ?? string.Empty);
                tasks.Add(asset);
            }

            var catalog = KMUtil.LoadOrCreate<ProgressionCatalog>(KMPaths.ProgressionCatalogAsset);
            KMUtil.SetArray(catalog, "m_Licenses", licenses);
            KMUtil.SetArray(catalog, "m_Upgrades", upgrades);
            KMUtil.SetArray(catalog, "m_Staff", staff);
            KMUtil.SetArray(catalog, "m_Tasks", tasks);
            AssetDatabase.SaveAssets();
            return catalog;
        }
    }
}
