using System;
using System.Collections.Generic;
using KurdiMart.Economy;
using KurdiMart.Inventory;
using KurdiMart.Net;
using KurdiMart.Progression;
using KurdiMart.Shelves;
using Unity.Netcode;
using UnityEngine;

namespace KurdiMart.Delivery
{
    /// <summary>An online order: offered on the computer, then carried to a house by one player.</summary>
    public struct DeliveryJob : INetworkSerializeByMemcpy, IEquatable<DeliveryJob>
    {
        public const ulong NoCourier = ulong.MaxValue;

        public int Id;
        public int House;
        public int Product;
        public int Quantity;
        public long Payment;
        /// <summary>Server time (seconds) when the offer or the delivery runs out.</summary>
        public double ExpiresAt;
        /// <summary>Seconds the courier had in total (for the speed tip).</summary>
        public float TimeLimit;
        public ulong Courier;

        public bool Accepted => Courier != NoCourier;

        public bool Equals(DeliveryJob other) =>
            Id == other.Id && House == other.House && Product == other.Product && Quantity == other.Quantity &&
            Payment == other.Payment && ExpiresAt.Equals(other.ExpiresAt) && Courier == other.Courier;

        public override bool Equals(object obj) => obj is DeliveryJob other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Id, House, Courier);
    }

    /// <summary>
    /// Home delivery (an upgrade): while the store is open, customers order online. A player accepts
    /// an order on the office computer, the items are taken off the shelves, and the player carries
    /// the parcel to the house before the time runs out. Pays the goods plus a delivery fee, and a
    /// tip for fast delivery. The host owns the orders; every device sees them.
    /// </summary>
    public sealed class HomeDeliveryService : NetworkBehaviour
    {
        [SerializeField] string m_RequiredUpgrade = "home_delivery";
        [SerializeField] int m_MaxOffers = 3;
        [Tooltip("Real seconds between new online orders while the store is open (random in this range).")]
        [SerializeField] Vector2 m_OfferInterval = new Vector2(35f, 75f);
        [Tooltip("Seconds an order waits on the computer before the customer cancels it.")]
        [SerializeField] float m_OfferLifetime = 240f;
        [Tooltip("Delivery time: this many seconds plus the walk at a slow pace.")]
        [SerializeField] float m_BaseSeconds = 90f;
        [SerializeField] float m_WalkSpeed = 2.5f;
        [SerializeField] long m_BaseFee = 2000;
        [SerializeField] float m_FeePerMeter = 25f;
        [SerializeField] float m_MaxHandoverDistance = 5f;

        NetworkList<DeliveryJob> m_Jobs;
        float m_OfferTimer = 20f;
        int m_NextId = 1;
        System.Random m_Random;

        public static HomeDeliveryService Instance { get; private set; }

        /// <summary>Raised on every device when the orders change.</summary>
        public static event Action Changed;

        public int Version { get; private set; }
        public int Count => m_Jobs != null ? m_Jobs.Count : 0;
        public DeliveryJob Get(int index) => m_Jobs[index];

        public bool Unlocked => StoreUpgrades.Instance != null && StoreUpgrades.Instance.HasUpgrade(m_RequiredUpgrade);
        public string RequiredUpgrade => m_RequiredUpgrade;

        double Now => NetworkManager != null ? NetworkManager.ServerTime.Time : 0d;

        /// <summary>Seconds left on an order or delivery (0 when it ran out).</summary>
        public float SecondsLeft(DeliveryJob job) => Mathf.Max(0f, (float)(job.ExpiresAt - Now));

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
            Changed = null;
        }

        void Awake() => m_Jobs = new NetworkList<DeliveryJob>();

        public override void OnNetworkSpawn()
        {
            Instance = this;
            m_Jobs.OnListChanged += OnJobsChanged;
            if (IsServer)
                m_Random = new System.Random();
            RaiseChanged();
        }

        public override void OnNetworkDespawn()
        {
            m_Jobs.OnListChanged -= OnJobsChanged;
            if (Instance == this)
                Instance = null;
        }

        void OnJobsChanged(NetworkListEvent<DeliveryJob> change) => RaiseChanged();

        void RaiseChanged()
        {
            Version++;
            Changed?.Invoke();
        }

        /// <summary>The parcel this device's player is carrying, if any.</summary>
        public bool TryGetLocalJob(out DeliveryJob job)
        {
            job = default;
            if (m_Jobs == null || NetworkManager == null)
                return false;
            var local = NetworkManager.LocalClientId;
            foreach (var candidate in m_Jobs)
            {
                if (candidate.Courier == local)
                {
                    job = candidate;
                    return true;
                }
            }
            return false;
        }

        // ---------- host: new orders, expiry ----------

        void Update()
        {
            if (!IsServer || m_Random == null)
                return;
            ExpireJobs();

            var store = StoreState.Instance;
            if (store == null || store.Phase != StorePhase.Open || !Unlocked)
                return;
            m_OfferTimer -= Time.deltaTime;
            if (m_OfferTimer > 0f)
                return;
            m_OfferTimer = Mathf.Lerp(m_OfferInterval.x, m_OfferInterval.y, (float)m_Random.NextDouble());
            if (OfferCount() < m_MaxOffers)
                TryCreateOffer(store);
        }

        int OfferCount()
        {
            var count = 0;
            foreach (var job in m_Jobs)
            {
                if (!job.Accepted)
                    count++;
            }
            return count;
        }

        void ExpireJobs()
        {
            var now = Now;
            for (var i = m_Jobs.Count - 1; i >= 0; i--)
            {
                var job = m_Jobs[i];
                var courierGone = job.Accepted && NetworkPlayer.Find(job.Courier) == null;
                if (now < job.ExpiresAt && !courierGone)
                    continue;
                m_Jobs.RemoveAt(i);
                if (job.Accepted && !courierGone)
                {
                    // The customer waited for nothing: the goods are lost and the store's rating drops.
                    StoreState.Instance?.ServerAddReputation(-0.1f);
                    StoreState.Instance?.ServerNotify(job.Courier, "msg.delivery_late", job.House);
                }
            }
        }

        void TryCreateOffer(StoreState store)
        {
            var houses = DeliveryHouse.All;
            if (houses.Count == 0)
                return;

            // Customers order what the store has on its shelves.
            var stock = StockOnShelves();
            if (stock.Count == 0)
                return;
            var products = new List<ProductDefinition>(stock.Keys);
            var product = products[m_Random.Next(products.Count)];
            var quantity = Mathf.Clamp(1 + m_Random.Next(product.MarketPrice >= 20000 ? 1 : 5), 1, stock[product]);
            var house = houses[m_Random.Next(houses.Count)];
            var distance = Vector3.Distance(transform.position, house.transform.position);

            // Online customers pay the shelf price, but not more than 30 % over the market price.
            var unitPrice = Math.Min(store.GetPrice(product), product.MarketPrice * 13 / 10);
            var fee = Money.RoundToStep(m_BaseFee + (long)(distance * m_FeePerMeter));
            m_Jobs.Add(new DeliveryJob
            {
                Id = m_NextId++,
                House = house.Number,
                Product = product.CatalogIndex,
                Quantity = quantity,
                Payment = unitPrice * quantity + fee,
                ExpiresAt = Now + m_OfferLifetime,
                TimeLimit = m_BaseSeconds + distance / m_WalkSpeed,
                Courier = DeliveryJob.NoCourier
            });
            store.ServerBroadcast("msg.delivery_new_order", 0);
        }

        static Dictionary<ProductDefinition, int> StockOnShelves()
        {
            var stock = new Dictionary<ProductDefinition, int>();
            foreach (var section in ShelfSection.All)
            {
                var product = section.Product;
                if (product == null || section.Count <= 0)
                    continue;
                stock.TryGetValue(product, out var count);
                stock[product] = count + section.Count;
            }
            return stock;
        }

        // ---------- requests ----------

        public void RequestAccept(int jobId) => AcceptRpc(jobId);

        public void RequestDeliver(int house) => DeliverRpc(house);

        [Rpc(SendTo.Server)]
        void AcceptRpc(int jobId, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            var store = StoreState.Instance;
            if (store == null)
                return;
            var index = IndexOf(jobId);
            if (index < 0 || m_Jobs[index].Accepted)
                return;
            foreach (var other in m_Jobs)
            {
                if (other.Courier == sender)
                {
                    store.ServerNotify(sender, "msg.delivery_one_at_a_time", 0);
                    return;
                }
            }

            var job = m_Jobs[index];
            var product = ProductCatalog.Get(job.Product);
            if (product == null || !TakeFromShelves(product, job.Quantity))
            {
                store.ServerNotify(sender, "msg.delivery_no_stock", 0);
                return;
            }
            job.Courier = sender;
            job.ExpiresAt = Now + job.TimeLimit;
            m_Jobs[index] = job;
            store.ServerNotify(sender, "msg.delivery_accepted", job.House);
        }

        static bool TakeFromShelves(ProductDefinition product, int quantity)
        {
            var available = 0;
            foreach (var section in ShelfSection.All)
            {
                if (section.Product == product)
                    available += section.Count;
            }
            if (available < quantity)
                return false;
            var left = quantity;
            foreach (var section in ShelfSection.All)
            {
                while (left > 0 && section.Product == product && section.Count > 0 && section.ServerTryRemove(out _))
                    left--;
                if (left == 0)
                    break;
            }
            return left == 0;
        }

        [Rpc(SendTo.Server)]
        void DeliverRpc(int house, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            var store = StoreState.Instance;
            var player = NetworkPlayer.Find(sender);
            var target = DeliveryHouse.Find(house);
            if (store == null || player == null || target == null)
                return;
            if (Vector3.Distance(player.transform.position, target.transform.position) > m_MaxHandoverDistance)
                return;

            for (var i = 0; i < m_Jobs.Count; i++)
            {
                var job = m_Jobs[i];
                if (job.Courier != sender || job.House != house)
                    continue;
                m_Jobs.RemoveAt(i);
                // Fast delivery (more than 40 % of the time left): the customer tips 10 %.
                var fast = SecondsLeft(job) > job.TimeLimit * 0.4f;
                var tip = fast ? Money.RoundToStep(job.Payment / 10) : 0;
                store.ServerAddHomeDelivery(job.Payment + tip);
                store.ServerAddXp(fast ? 30 : 20);
                store.ServerAddReputation(fast ? 0.06f : 0.03f);
                store.ServerNotifyMoney(sender, fast ? "msg.delivery_done_fast" : "msg.delivery_done", job.Payment + tip);
                return;
            }
        }

        int IndexOf(int jobId)
        {
            for (var i = 0; i < m_Jobs.Count; i++)
            {
                if (m_Jobs[i].Id == jobId)
                    return i;
            }
            return -1;
        }
    }
}
