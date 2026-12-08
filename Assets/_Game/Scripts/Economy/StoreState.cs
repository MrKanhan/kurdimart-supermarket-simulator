using System;
using System.Collections;
using System.Collections.Generic;
using KurdiMart.Core;
using KurdiMart.Customers;
using KurdiMart.Inventory;
using KurdiMart.Localization;
using KurdiMart.Net;
using KurdiMart.Save;
using KurdiMart.Shelves;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace KurdiMart.Economy
{
    public enum StorePhase : byte
    {
        /// <summary>Morning: the clock waits at opening time until someone flips the sign to Open.</summary>
        Closed,
        Open,
        /// <summary>Closing time passed (or closed early): no new customers, the ones inside finish.</summary>
        Closing,
        /// <summary>Everyone left: the end-of-day report is shown.</summary>
        DayOver
    }

    /// <summary>Numbers for the end-of-day report.</summary>
    public struct DayStats : INetworkSerializeByMemcpy
    {
        public long Revenue;
        public long StockCost;
        public long Bills;
        public long ChangeLost;
        public int Customers;
        public int LostCustomers;
        public int ItemsSold;
        public float ReputationStart;

        public long Profit => Revenue - StockCost - Bills - ChangeLost;
    }

    /// <summary>
    /// The shared state of the supermarket, owned by the host: money, reputation, prices, the
    /// day clock, XP/level, orders and saving. Every device reads it; changes go through RPCs.
    /// </summary>
    public sealed class StoreState : NetworkBehaviour
    {
        public const int OpenMinute = 8 * 60;
        public const int CloseMinute = 22 * 60;

        [SerializeField] ProductCatalog m_Catalog;
        [SerializeField] DeliveryService m_Delivery;
        [Tooltip("Game minutes per real second while the store is open (1 = a 14-minute day).")]
        [SerializeField] float m_MinutesPerSecond = 1f;
        [SerializeField] long m_StartMoney = 200000;
        [Tooltip("Rent, electricity and generator subscription, paid at the end of every day.")]
        [SerializeField] long m_DailyBills = 15000;
        [SerializeField] int m_MaxBoxesPerOrder = 10;
        [Tooltip("Product ids delivered for free when a new store starts.")]
        [SerializeField] string[] m_StarterProducts = { "water_500", "cola_330", "tea_black", "rice_1kg" };

        readonly NetworkVariable<long> m_Money = new NetworkVariable<long>();
        readonly NetworkVariable<float> m_Reputation = new NetworkVariable<float>(3f);
        readonly NetworkVariable<int> m_Day = new NetworkVariable<int>(1);
        readonly NetworkVariable<int> m_Minute = new NetworkVariable<int>(OpenMinute);
        readonly NetworkVariable<StorePhase> m_Phase = new NetworkVariable<StorePhase>(StorePhase.Closed);
        readonly NetworkVariable<DayStats> m_Today = new NetworkVariable<DayStats>();
        readonly NetworkVariable<int> m_Xp = new NetworkVariable<int>();
        readonly NetworkVariable<int> m_Level = new NetworkVariable<int>(1);
        readonly NetworkVariable<FixedString64Bytes> m_StoreName = new NetworkVariable<FixedString64Bytes>();
        readonly NetworkVariable<int> m_Logo = new NetworkVariable<int>(StoreLogo.Default.Pack());
        NetworkList<long> m_Prices;

        readonly ISaveStore m_SaveStore = new LocalSaveStore();
        float m_MinuteAccumulator;
        long m_LifetimeRevenue;
        int m_LifetimeCustomers;
        long m_LifetimeProfit;
        int m_LifetimeItemsSold;
        int m_LifetimeBoxesReceived;
        int m_HomeDeliveries;
        long m_BestDayProfit;
        int m_DaysCompleted;
        bool m_Loaded;

        public static StoreState Instance { get; private set; }

        /// <summary>Raised on every device when any price changes.</summary>
        public static event Action PricesChanged;

        /// <summary>Raised on every device with an already-localized message for the HUD.</summary>
        public static event Action<string> Notified;

        public long Money => m_Money.Value;
        public float Reputation => m_Reputation.Value;
        public int Day => m_Day.Value;
        public int Minute => m_Minute.Value;
        public StorePhase Phase => m_Phase.Value;
        public DayStats Today => m_Today.Value;
        public int Xp => m_Xp.Value;
        public int Level => m_Level.Value;
        public int XpForNextLevel => XpNeeded(m_Level.Value);
        public string StoreName => m_StoreName.Value.ToString();
        public StoreLogo Logo => StoreLogo.Unpack(m_Logo.Value);
        public bool IsOpen => m_Phase.Value == StorePhase.Open;
        public long DailyBills => m_DailyBills;
        public int MaxBoxesPerOrder => m_MaxBoxesPerOrder;

        /// <summary>"14:35" style clock text.</summary>
        public string ClockText => $"{m_Minute.Value / 60:00}:{m_Minute.Value % 60:00}";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
            PricesChanged = null;
            Notified = null;
        }

        static int XpNeeded(int level) => 400 + level * 300;

        void Awake()
        {
            ProductCatalog.Register(m_Catalog);
            m_Prices = new NetworkList<long>();
        }

        public override void OnNetworkSpawn()
        {
            Instance = this;
            m_Prices.OnListChanged += OnPricesChanged;
            if (IsServer)
            {
                if (GameNetwork.Instance != null)
                    GameNetwork.Instance.Leaving += SaveNow;
                StartCoroutine(LoadNextFrame());
            }
            PricesChanged?.Invoke();
        }

        public override void OnNetworkDespawn()
        {
            m_Prices.OnListChanged -= OnPricesChanged;
            if (GameNetwork.Instance != null)
                GameNetwork.Instance.Leaving -= SaveNow;
            if (Instance == this)
                Instance = null;
        }

        void OnPricesChanged(NetworkListEvent<long> change) => PricesChanged?.Invoke();

        // ---------- prices ----------

        public long GetPrice(ProductDefinition product)
        {
            if (product == null)
                return 0;
            var index = product.CatalogIndex;
            if (index >= 0 && m_Prices != null && index < m_Prices.Count)
                return m_Prices[index];
            return product.MarketPrice;
        }

        public void RequestSetPrice(ProductDefinition product, long price)
        {
            if (product != null)
                SetPriceRpc(product.CatalogIndex, price);
        }

        [Rpc(SendTo.Server)]
        void SetPriceRpc(int productIndex, long price)
        {
            var product = ProductCatalog.Get(productIndex);
            if (product == null || productIndex >= m_Prices.Count)
                return;
            var max = Math.Max(global::KurdiMart.Economy.Money.Step, product.MarketPrice * 5);
            price = Math.Max(global::KurdiMart.Economy.Money.Step, Math.Min(max, global::KurdiMart.Economy.Money.RoundToStep(price)));
            if (m_Prices[productIndex] != price)
                m_Prices[productIndex] = price;
        }

        // ---------- open / close / next day ----------

        public void RequestToggleOpen() => ToggleOpenRpc();

        [Rpc(SendTo.Server)]
        void ToggleOpenRpc()
        {
            switch (m_Phase.Value)
            {
                case StorePhase.Closed:
                    m_Phase.Value = StorePhase.Open;
                    BroadcastRpc("msg.store_opened", 0);
                    break;
                case StorePhase.Open:
                    m_Phase.Value = StorePhase.Closing;
                    BroadcastRpc("msg.store_closing", 0);
                    break;
                case StorePhase.Closing when m_Minute.Value < CloseMinute:
                    m_Phase.Value = StorePhase.Open;
                    BroadcastRpc("msg.store_opened", 0);
                    break;
            }
        }

        public void RequestNextDay() => NextDayRpc();

        [Rpc(SendTo.Server)]
        void NextDayRpc()
        {
            if (m_Phase.Value != StorePhase.DayOver)
                return;
            m_Day.Value++;
            m_Minute.Value = OpenMinute;
            m_MinuteAccumulator = 0f;
            m_Phase.Value = StorePhase.Closed;
            m_Today.Value = new DayStats { ReputationStart = m_Reputation.Value };
            SaveNow();
        }

        void Update()
        {
            if (!IsServer || !m_Loaded)
                return;
            var phase = m_Phase.Value;
            if (phase == StorePhase.Open || (phase == StorePhase.Closing && m_Minute.Value < 24 * 60 - 1))
            {
                m_MinuteAccumulator += Time.deltaTime * m_MinutesPerSecond;
                if (m_MinuteAccumulator >= 1f)
                {
                    var minutes = Mathf.FloorToInt(m_MinuteAccumulator);
                    m_MinuteAccumulator -= minutes;
                    m_Minute.Value = Mathf.Min(24 * 60 - 1, m_Minute.Value + minutes);
                }
            }

            if (phase == StorePhase.Open && m_Minute.Value >= CloseMinute)
            {
                m_Phase.Value = StorePhase.Closing;
                BroadcastRpc("msg.closing_time", 0);
            }
            else if (phase == StorePhase.Closing && Customer.ActiveCount == 0)
            {
                EndDay();
            }
        }

        void EndDay()
        {
            var stats = m_Today.Value;
            stats.Bills = m_DailyBills;
            m_Today.Value = stats;
            m_Money.Value -= m_DailyBills;
            m_Phase.Value = StorePhase.DayOver;
            m_DaysCompleted++;
            m_LifetimeProfit += stats.Profit;
            if (m_DaysCompleted == 1 || stats.Profit > m_BestDayProfit)
                m_BestDayProfit = stats.Profit;
            SaveNow();
        }

        // ---------- money, reputation, XP (host) ----------

        public void ServerAddSale(long amount, int items)
        {
            if (!IsServer)
                return;
            m_Money.Value += amount;
            m_LifetimeRevenue += amount;
            m_LifetimeCustomers++;
            m_LifetimeItemsSold += items;
            var stats = m_Today.Value;
            stats.Revenue += amount;
            stats.Customers++;
            stats.ItemsSold += items;
            m_Today.Value = stats;
            ServerAddXp(5 + items * 2);
        }

        /// <summary>Too much change given: the store loses the difference.</summary>
        public void ServerAddChangeLoss(long amount)
        {
            if (!IsServer || amount <= 0)
                return;
            m_Money.Value -= amount;
            var stats = m_Today.Value;
            stats.ChangeLost += amount;
            m_Today.Value = stats;
        }

        /// <summary>Host: a happy customer left a tip (counted as income).</summary>
        public void ServerAddTip(long amount)
        {
            if (!IsServer || amount <= 0)
                return;
            m_Money.Value += amount;
            m_LifetimeRevenue += amount;
            var stats = m_Today.Value;
            stats.Revenue += amount;
            m_Today.Value = stats;
        }

        /// <summary>Host: the police fined the store (a customer was pushed or robbed). Counted as a bill.</summary>
        public void ServerAddFine(long amount)
        {
            if (!IsServer || amount <= 0)
                return;
            m_Money.Value -= amount;
            var stats = m_Today.Value;
            stats.Bills += amount;
            m_Today.Value = stats;
        }

        /// <summary>Host: a stock delivery arrived (for the profile stats and leaderboards).</summary>
        public void ServerAddBoxesReceived(int boxes)
        {
            if (IsServer && boxes > 0)
                m_LifetimeBoxesReceived += boxes;
        }

        /// <summary>Host: a home delivery to a customer's house was completed (Phase 5 missions).</summary>
        public void ServerAddHomeDelivery()
        {
            if (IsServer)
                m_HomeDeliveries++;
        }

        public void ServerCustomerLost()
        {
            if (!IsServer)
                return;
            var stats = m_Today.Value;
            stats.LostCustomers++;
            m_Today.Value = stats;
        }

        public void ServerAddReputation(float delta)
        {
            if (IsServer)
                m_Reputation.Value = Mathf.Clamp(m_Reputation.Value + delta, 0f, 5f);
        }

        public void ServerAddXp(int amount)
        {
            if (!IsServer || amount <= 0)
                return;
            var xp = m_Xp.Value + amount;
            var level = m_Level.Value;
            while (xp >= XpNeeded(level))
            {
                xp -= XpNeeded(level);
                level++;
                BroadcastRpc("msg.level_up", level);
            }
            m_Xp.Value = xp;
            m_Level.Value = level;
        }

        // ---------- ordering stock ----------

        public void RequestOrder(ProductDefinition product, int boxes)
        {
            if (product != null && boxes > 0)
                OrderRpc(product.CatalogIndex, boxes);
        }

        [Rpc(SendTo.Server)]
        void OrderRpc(int productIndex, int boxes, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            var product = ProductCatalog.Get(productIndex);
            if (product == null || product.BoxPrefab == null)
                return;
            if (product.RequiredLevel > m_Level.Value)
            {
                NotifyClientRpc("msg.need_level", product.RequiredLevel, RpcTarget.Single(sender, RpcTargetUse.Temp));
                return;
            }
            boxes = Mathf.Clamp(boxes, 1, m_MaxBoxesPerOrder);
            var cost = product.BoxCost * boxes;
            if (cost > m_Money.Value)
            {
                NotifyClientRpc("msg.not_enough_money", 0, RpcTarget.Single(sender, RpcTargetUse.Temp));
                return;
            }

            m_Money.Value -= cost;
            var stats = m_Today.Value;
            stats.StockCost += cost;
            m_Today.Value = stats;
            m_Delivery.ServerSchedule(product, boxes);
            NotifyClientRpc("msg.order_placed", boxes, RpcTarget.Single(sender, RpcTargetUse.Temp));
        }

        // ---------- messages ----------

        /// <summary>Host: shows a localized message ({0} = number) to every player.</summary>
        public void ServerBroadcast(string key, int number) => BroadcastRpc(key, number);

        [Rpc(SendTo.Everyone)]
        void BroadcastRpc(FixedString64Bytes key, int number) => RaiseNotified(key.ToString(), number);

        [Rpc(SendTo.SpecifiedInParams)]
        void NotifyClientRpc(FixedString64Bytes key, int number, RpcParams rpcParams) => RaiseNotified(key.ToString(), number);

        static void RaiseNotified(string key, int number) =>
            Notified?.Invoke(number != 0 ? Loc.Format(key, number) : Loc.Get(key));

        // ---------- save / load (host) ----------

        IEnumerator LoadNextFrame()
        {
            // Wait until every in-scene object (shelves, register) has spawned.
            yield return null;
            yield return null;

            var data = GameSession.IsLocalSave && !GameSession.NewGame ? m_SaveStore.Load(GameSession.SaveSlot) : null;
            if (data != null)
                ApplySave(data);
            else
                StartNewStore();
            m_Loaded = true;
        }

        void StartNewStore()
        {
            ApplyBrand();
            m_Money.Value = m_StartMoney;
            m_Reputation.Value = 3f;
            m_Day.Value = 1;
            m_Minute.Value = OpenMinute;
            m_Phase.Value = StorePhase.Closed;
            m_Xp.Value = 0;
            m_Level.Value = 1;
            m_Today.Value = new DayStats { ReputationStart = 3f };

            m_Prices.Clear();
            foreach (var product in m_Catalog.Products)
                m_Prices.Add(product != null ? product.MarketPrice : 0);

            foreach (var id in m_StarterProducts)
            {
                var product = ProductCatalog.Find(id);
                if (product != null)
                    m_Delivery.ServerSpawnNow(product, 1);
            }
            if (GameSession.IsLocalSave)
                SaveNow();
        }

        void ApplySave(StoreSaveData data)
        {
            ApplyBrand();
            m_Money.Value = data.Money;
            m_Reputation.Value = Mathf.Clamp(data.Reputation, 0f, 5f);
            m_Day.Value = Mathf.Max(1, data.Day);
            m_Minute.Value = OpenMinute;
            m_Phase.Value = StorePhase.Closed;
            m_Xp.Value = data.Xp;
            m_Level.Value = Mathf.Max(1, data.Level);
            m_Today.Value = new DayStats { ReputationStart = m_Reputation.Value };
            m_LifetimeRevenue = data.LifetimeRevenue;
            m_LifetimeCustomers = data.LifetimeCustomers;
            m_LifetimeProfit = data.LifetimeProfit;
            m_LifetimeItemsSold = data.LifetimeItemsSold;
            m_LifetimeBoxesReceived = data.LifetimeBoxesReceived;
            m_HomeDeliveries = data.HomeDeliveries;
            m_BestDayProfit = data.BestDayProfit;
            m_DaysCompleted = data.DaysCompleted;

            m_Prices.Clear();
            foreach (var product in m_Catalog.Products)
                m_Prices.Add(product != null ? product.MarketPrice : 0);
            foreach (var entry in data.Prices)
            {
                var product = ProductCatalog.Find(entry.ProductId);
                if (product != null)
                    m_Prices[product.CatalogIndex] = Math.Max(global::KurdiMart.Economy.Money.Step, entry.Price);
            }

            var sections = new Dictionary<string, ShelfSection>();
            foreach (var section in ShelfSection.All)
                sections[section.SaveKey] = section;
            foreach (var entry in data.Shelves)
            {
                if (sections.TryGetValue(entry.Key, out var section))
                    section.ServerSetContents(ProductCatalog.Find(entry.ProductId), entry.Count);
            }

            foreach (var entry in data.Boxes)
            {
                var product = ProductCatalog.Find(entry.ProductId);
                if (product != null)
                    m_Delivery.ServerSpawnBox(product, entry.Position, entry.Rotation, entry.Count, entry.Open);
            }
        }

        /// <summary>Host: writes the store to its save slot (Solo and LAN host; online stores use Cloud Save in Phase 5).</summary>
        public void SaveNow()
        {
            if (!IsServer || !m_Loaded || !GameSession.IsLocalSave)
                return;
            var data = new StoreSaveData
            {
                StoreName = StoreName,
                // A finished day is saved as the start of the next one, so loading never replays it.
                Day = m_Phase.Value == StorePhase.DayOver ? m_Day.Value + 1 : m_Day.Value,
                Money = m_Money.Value,
                Reputation = m_Reputation.Value,
                Xp = m_Xp.Value,
                Level = m_Level.Value,
                LifetimeRevenue = m_LifetimeRevenue,
                LifetimeCustomers = m_LifetimeCustomers,
                Logo = m_Logo.Value,
                OwnerName = GameSettings.PlayerName,
                LifetimeProfit = m_LifetimeProfit,
                LifetimeItemsSold = m_LifetimeItemsSold,
                LifetimeBoxesReceived = m_LifetimeBoxesReceived,
                HomeDeliveries = m_HomeDeliveries,
                BestDayProfit = m_BestDayProfit,
                DaysCompleted = m_DaysCompleted
            };

            for (var i = 0; i < m_Prices.Count; i++)
            {
                var product = ProductCatalog.Get(i);
                if (product != null)
                    data.Prices.Add(new StoreSaveData.PriceEntry { ProductId = product.ProductId, Price = m_Prices[i] });
            }

            foreach (var section in ShelfSection.All)
            {
                if (section.Product != null && section.Count > 0)
                    data.Shelves.Add(new StoreSaveData.ShelfEntry { Key = section.SaveKey, ProductId = section.Product.ProductId, Count = section.Count });
            }

            foreach (var box in ProductBox.All)
            {
                if (box == null || box.Product == null || !box.IsSpawned)
                    continue;
                var rotation = box.IsHeld ? Quaternion.Euler(0f, box.transform.eulerAngles.y, 0f) : box.transform.rotation;
                var position = box.transform.position;
                if (box.IsHeld)
                    position.y = transform.position.y + 0.1f;
                data.Boxes.Add(new StoreSaveData.BoxEntry
                {
                    ProductId = box.Product.ProductId,
                    Count = box.Count,
                    Open = box.IsOpen,
                    Position = position,
                    Rotation = rotation
                });
            }

            m_SaveStore.Save(GameSession.SaveSlot, data);
        }

        /// <summary>The host's profile is the store's brand: its name and logo (sign, HUD, leaderboards).</summary>
        void ApplyBrand()
        {
            m_StoreName.Value = new FixedString64Bytes(Truncate(PlayerProfile.StoreName, 60));
            m_Logo.Value = PlayerProfile.Logo.Pack();
        }

        static string Truncate(string text, int max) =>
            string.IsNullOrEmpty(text) ? "KurdiMart" : text.Length <= max ? text : text.Substring(0, max);
    }
}
