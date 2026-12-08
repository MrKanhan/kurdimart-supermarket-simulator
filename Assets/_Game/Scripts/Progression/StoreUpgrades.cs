using System;
using KurdiMart.Customers;
using KurdiMart.Economy;
using KurdiMart.Inventory;
using KurdiMart.Save;
using Unity.Netcode;
using UnityEngine;

namespace KurdiMart.Progression
{
    /// <summary>
    /// What the owner has bought on the office computer: product licenses, store upgrades (new
    /// fixtures, the back hall, home delivery) and hired staff. Host-owned; every device shows the
    /// bought fixtures (Buildable) and the computer's shop pages from these lists.
    /// </summary>
    public sealed class StoreUpgrades : NetworkBehaviour
    {
        [SerializeField] ProgressionCatalog m_Catalog;
        [Tooltip("Rebuilds the customers' NavMesh after new fixtures or rooms appear.")]
        [SerializeField] CustomerSpawner m_CustomerSpawner;

        NetworkList<int> m_Licenses;
        NetworkList<int> m_Upgrades;
        NetworkList<int> m_Staff;
        bool m_NavMeshDirty;

        public static StoreUpgrades Instance { get; private set; }

        /// <summary>Raised on every device when a license, upgrade or hire changes.</summary>
        public static event Action Changed;

        /// <summary>Grows on every change (UI pages rebuild when it moves).</summary>
        public int Version { get; private set; }

        public ProgressionCatalog Catalog => m_Catalog;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
            Changed = null;
        }

        void Awake()
        {
            ProgressionCatalog.Register(m_Catalog);
            m_Licenses = new NetworkList<int>();
            m_Upgrades = new NetworkList<int>();
            m_Staff = new NetworkList<int>();
        }

        public override void OnNetworkSpawn()
        {
            Instance = this;
            m_Licenses.OnListChanged += OnLicensesChanged;
            m_Upgrades.OnListChanged += OnUpgradesChanged;
            m_Staff.OnListChanged += OnStaffChanged;
            ApplyBuildables();
            Version++;
            Changed?.Invoke();
        }

        public override void OnNetworkDespawn()
        {
            m_Licenses.OnListChanged -= OnLicensesChanged;
            m_Upgrades.OnListChanged -= OnUpgradesChanged;
            m_Staff.OnListChanged -= OnStaffChanged;
            if (Instance == this)
                Instance = null;
        }

        void OnLicensesChanged(NetworkListEvent<int> change) => RaiseChanged();

        void OnUpgradesChanged(NetworkListEvent<int> change)
        {
            ApplyBuildables();
            if (IsServer)
                m_NavMeshDirty = true;
            RaiseChanged();
        }

        void OnStaffChanged(NetworkListEvent<int> change)
        {
            if (IsServer && TryGetComponent<Staff.StaffManager>(out var staff))
                staff.ServerSync();
            RaiseChanged();
        }

        void RaiseChanged()
        {
            Version++;
            Changed?.Invoke();
        }

        void LateUpdate()
        {
            if (!m_NavMeshDirty || !IsServer)
                return;
            m_NavMeshDirty = false;
            if (m_CustomerSpawner != null)
                m_CustomerSpawner.ServerRebuildNavMesh();
        }

        void ApplyBuildables() => Buildable.ApplyAll(HasUpgrade);

        // ---------- queries (every device) ----------

        public bool HasLicense(ProductCategory category)
        {
            var license = m_Catalog != null ? m_Catalog.LicenseFor(category) : null;
            if (license == null || license.Starter)
                return true;
            return m_Licenses.Contains((int)category);
        }

        public bool HasUpgrade(string id)
        {
            if (string.IsNullOrEmpty(id) || m_Catalog == null)
                return true;
            var index = m_Catalog.IndexOfUpgrade(id);
            return index >= 0 && m_Upgrades.Contains(index);
        }

        public bool HasUpgrade(UpgradeDefinition upgrade) => upgrade == null || HasUpgrade(upgrade.Id);

        public bool IsHired(StaffRole role) => m_Staff.Contains((int)role);

        /// <summary>Sum of the wages of everyone hired, paid at the end of the day.</summary>
        public long DailyWages
        {
            get
            {
                long total = 0;
                foreach (var role in m_Staff)
                {
                    var staff = m_Catalog != null ? m_Catalog.StaffFor((StaffRole)role) : null;
                    if (staff != null)
                        total += staff.DailyWage;
                }
                return total;
            }
        }

        // ---------- requests from the office computer ----------

        public void RequestBuyLicense(ProductCategory category) => BuyLicenseRpc((int)category);

        public void RequestBuyUpgrade(UpgradeDefinition upgrade)
        {
            if (upgrade != null && m_Catalog != null)
                BuyUpgradeRpc(m_Catalog.IndexOfUpgrade(upgrade.Id));
        }

        public void RequestSetHired(StaffRole role, bool hired) => SetHiredRpc((int)role, hired);

        [Rpc(SendTo.Server)]
        void BuyLicenseRpc(int category, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            var store = StoreState.Instance;
            var license = m_Catalog != null ? m_Catalog.LicenseFor((ProductCategory)category) : null;
            if (store == null || license == null || HasLicense(license.Category))
                return;
            if (store.Level < license.RequiredLevel)
            {
                store.ServerNotify(sender, "msg.need_level_short", license.RequiredLevel);
                return;
            }
            if (!store.ServerTrySpend(license.Price))
            {
                store.ServerNotify(sender, "msg.not_enough_money", 0);
                return;
            }
            m_Licenses.Add(category);
            store.ServerAddXp(20);
            store.ServerBroadcastName("msg.license_bought", license.NameKey);
            store.SaveNow();
        }

        [Rpc(SendTo.Server)]
        void BuyUpgradeRpc(int index, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            var store = StoreState.Instance;
            var upgrade = m_Catalog != null ? m_Catalog.GetUpgrade(index) : null;
            if (store == null || upgrade == null || m_Upgrades.Contains(index))
                return;
            if (store.Level < upgrade.RequiredLevel)
            {
                store.ServerNotify(sender, "msg.need_level_short", upgrade.RequiredLevel);
                return;
            }
            if (upgrade.Requires != null && !HasUpgrade(upgrade.Requires))
            {
                store.ServerNotifyName(sender, "msg.needs_upgrade", upgrade.Requires.NameKey);
                return;
            }
            if (!store.ServerTrySpend(upgrade.Price))
            {
                store.ServerNotify(sender, "msg.not_enough_money", 0);
                return;
            }
            m_Upgrades.Add(index);
            store.ServerAddXp(30);
            store.ServerBroadcastName("msg.upgrade_bought", upgrade.NameKey);
            store.SaveNow();
        }

        [Rpc(SendTo.Server)]
        void SetHiredRpc(int role, bool hired, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            var store = StoreState.Instance;
            var staff = m_Catalog != null ? m_Catalog.StaffFor((StaffRole)role) : null;
            if (store == null || staff == null || hired == m_Staff.Contains(role))
                return;
            if (hired && store.Level < staff.RequiredLevel)
            {
                store.ServerNotify(sender, "msg.need_level_short", staff.RequiredLevel);
                return;
            }
            if (hired)
            {
                m_Staff.Add(role);
                store.ServerBroadcastName("msg.staff_hired", staff.NameKey);
            }
            else
            {
                m_Staff.Remove(role);
                store.ServerBroadcastName("msg.staff_fired", staff.NameKey);
            }
            store.SaveNow();
        }

        // ---------- save / load (host) ----------

        public void ServerResetForNewStore()
        {
            if (!IsServer)
                return;
            m_Licenses.Clear();
            m_Upgrades.Clear();
            m_Staff.Clear();
        }

        /// <summary>
        /// Loads the lists. Saves from before Phase 5 (version 1) keep everything they had: every
        /// license up to their level and the original store fixtures.
        /// </summary>
        public void ServerRead(StoreSaveData data)
        {
            if (!IsServer || m_Catalog == null)
                return;
            ServerResetForNewStore();
            var legacy = data.Version < 2;
            foreach (var license in m_Catalog.Licenses)
            {
                if (license == null || license.Starter)
                    continue;
                var owned = legacy
                    ? license.RequiredLevel <= data.Level
                    : data.Licenses.Contains(license.Category.ToString());
                if (owned)
                    m_Licenses.Add((int)license.Category);
            }
            for (var i = 0; i < m_Catalog.Upgrades.Count; i++)
            {
                var upgrade = m_Catalog.Upgrades[i];
                if (upgrade == null)
                    continue;
                if (legacy ? upgrade.OwnedByOldSaves : data.Upgrades.Contains(upgrade.Id))
                    m_Upgrades.Add(i);
            }
            foreach (var name in data.Staff)
            {
                if (Enum.TryParse<StaffRole>(name, out var role) && !m_Staff.Contains((int)role))
                    m_Staff.Add((int)role);
            }
            // The lists changed during loading: show the fixtures now so the shelves can be filled.
            ApplyBuildables();
        }

        public void ServerWrite(StoreSaveData data)
        {
            data.Licenses.Clear();
            foreach (var category in m_Licenses)
                data.Licenses.Add(((ProductCategory)category).ToString());
            data.Upgrades.Clear();
            foreach (var index in m_Upgrades)
            {
                var upgrade = m_Catalog != null ? m_Catalog.GetUpgrade(index) : null;
                if (upgrade != null)
                    data.Upgrades.Add(upgrade.Id);
            }
            data.Staff.Clear();
            foreach (var role in m_Staff)
                data.Staff.Add(((StaffRole)role).ToString());
        }
    }
}
