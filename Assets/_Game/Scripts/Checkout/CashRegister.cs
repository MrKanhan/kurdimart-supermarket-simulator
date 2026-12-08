using System;
using System.Collections.Generic;
using KurdiMart.Audio;
using KurdiMart.Customers;
using KurdiMart.Economy;
using KurdiMart.Interaction;
using KurdiMart.Inventory;
using KurdiMart.Localization;
using KurdiMart.Net;
using KurdiMart.Player;
using Unity.Netcode;
using UnityEngine;

namespace KurdiMart.Checkout
{
    public enum CheckoutStage : byte
    {
        Idle,
        /// <summary>The customer's items are on the counter; a player scans them one by one.</summary>
        Scanning,
        /// <summary>The customer paid cash; a player gives the change at the register.</summary>
        AwaitCash,
        /// <summary>The customer pays by card; a player types the total on the card terminal.</summary>
        AwaitCard
    }

    public struct CheckoutItem : INetworkSerializeByMemcpy, IEquatable<CheckoutItem>
    {
        public int ProductIndex;
        public long Price;
        public bool Scanned;

        public bool Equals(CheckoutItem other) =>
            ProductIndex == other.ProductIndex && Price == other.Price && Scanned == other.Scanned;

        public override bool Equals(object obj) => obj is CheckoutItem other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(ProductIndex, Price, Scanned);
    }

    /// <summary>
    /// The checkout: customers queue, put their items on the counter, a player scans each item
    /// and takes the payment (counting change for cash, typing the amount for card).
    /// The host runs the queue and checks the money; every device shows the items and stage.
    /// </summary>
    public sealed class CashRegister : NetworkBehaviour, IInteractable
    {
        const float k_MaxUseDistance = 3f;
        const float k_ItemGap = 0.03f;

        [Tooltip("Where the cashier stands (behind the counter).")]
        [SerializeField] Transform m_CashierPoint;
        [Tooltip("Where the customer being served stands; the queue continues along the counter's +z.")]
        [SerializeField] Transform m_QueueStart;
        [Tooltip("Counter top in front of the customer; items are laid out along its +z.")]
        [SerializeField] Transform m_ItemArea;
        [SerializeField] float m_QueueSpacing = 0.85f;
        [SerializeField] int m_MaxQueue = 6;
        [SerializeField] float m_ItemAreaLength = 0.75f;

        static readonly List<CashRegister> s_All = new List<CashRegister>();

        readonly NetworkVariable<CheckoutStage> m_Stage = new NetworkVariable<CheckoutStage>();
        readonly NetworkVariable<long> m_Total = new NetworkVariable<long>();
        readonly NetworkVariable<long> m_CashGiven = new NetworkVariable<long>();
        NetworkList<CheckoutItem> m_Items;

        readonly List<Customer> m_Queue = new List<Customer>();
        readonly List<GameObject> m_ItemVisuals = new List<GameObject>();
        readonly System.Random m_Random = new System.Random();
        Customer m_Serving;

        public static IReadOnlyList<CashRegister> All => s_All;

        /// <summary>Raised on the device of a player who used the register while a payment is waiting.</summary>
        public static event Action<CashRegister> PaymentPanelRequested;

        public Transform CashierPoint => m_CashierPoint;
        public Transform QueueStart => m_QueueStart;
        public CheckoutStage Stage => m_Stage.Value;
        public long Total => m_Total.Value;
        public long CashGiven => m_CashGiven.Value;
        public long ChangeDue => Math.Max(0, m_CashGiven.Value - m_Total.Value);
        public int ItemCount => m_Items != null ? m_Items.Count : 0;
        public int QueueLength => m_Queue.Count;

        public int ScannedCount
        {
            get
            {
                var count = 0;
                if (m_Items == null)
                    return 0;
                foreach (var item in m_Items)
                {
                    if (item.Scanned)
                        count++;
                }
                return count;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_All.Clear();
            PaymentPanelRequested = null;
        }

        void Awake() => m_Items = new NetworkList<CheckoutItem>();

        public override void OnNetworkSpawn()
        {
            s_All.Add(this);
            m_Items.OnListChanged += OnItemsChanged;
            RebuildItemVisuals();
        }

        public override void OnNetworkDespawn()
        {
            s_All.Remove(this);
            m_Items.OnListChanged -= OnItemsChanged;
        }

        public override void OnDestroy()
        {
            s_All.Remove(this);
            base.OnDestroy();
        }

        public bool IsPlayerNear(Transform player) =>
            player != null && Vector3.Distance(player.position, m_CashierPoint.position) <= k_MaxUseDistance;

        // ---------- IInteractable (the register / card terminal) ----------

        public bool CanInteract(PlayerInteractor interactor) =>
            interactor.HeldBox == null && (m_Stage.Value == CheckoutStage.AwaitCash || m_Stage.Value == CheckoutStage.AwaitCard);

        public string GetPrompt(PlayerInteractor interactor) =>
            Loc.Get(m_Stage.Value == CheckoutStage.AwaitCard ? "prompt.card_payment" : "prompt.give_change");

        public void Interact(PlayerInteractor interactor) => PaymentPanelRequested?.Invoke(this);

        /// <summary>Status line for the HUD while looking at the counter.</summary>
        public string GetStatusText()
        {
            switch (m_Stage.Value)
            {
                case CheckoutStage.Scanning:
                    return Loc.Format("register.scanning", ScannedCount, ItemCount, Money.Format(m_Total.Value));
                case CheckoutStage.AwaitCash:
                    return Loc.Format("register.cash", Money.Format(m_Total.Value), Money.Format(m_CashGiven.Value));
                case CheckoutStage.AwaitCard:
                    return Loc.Format("register.card", Money.Format(m_Total.Value));
                default:
                    return m_Queue.Count > 0 ? Loc.Get("register.waiting") : string.Empty;
            }
        }

        // ---------- player requests ----------

        public void RequestScan(int itemIndex) => ScanRpc(itemIndex);

        public void RequestGiveChange(long change) => GiveChangeRpc(change);

        public void RequestChargeCard(long amount) => ChargeCardRpc(amount);

        [Rpc(SendTo.Server)]
        void ScanRpc(int itemIndex, RpcParams rpcParams = default)
        {
            if (SenderIsNear(rpcParams))
                ServerScan(itemIndex);
        }

        /// <summary>
        /// Host: one step of work for a hired cashier: scan the next item, or take the payment
        /// (always the exact change and the exact card amount). False when there is nothing to do.
        /// </summary>
        public bool ServerStaffStep()
        {
            if (!IsServer)
                return false;
            switch (m_Stage.Value)
            {
                case CheckoutStage.Scanning:
                    for (var i = 0; i < m_Items.Count; i++)
                    {
                        if (!m_Items[i].Scanned)
                        {
                            ServerScan(i);
                            return true;
                        }
                    }
                    return false;
                case CheckoutStage.AwaitCash:
                case CheckoutStage.AwaitCard:
                    Complete(CheckoutResult.Correct);
                    return true;
                default:
                    return false;
            }
        }

        void ServerScan(int itemIndex)
        {
            if (m_Stage.Value != CheckoutStage.Scanning || itemIndex < 0 || itemIndex >= m_Items.Count)
                return;
            var item = m_Items[itemIndex];
            if (item.Scanned)
                return;
            item.Scanned = true;
            m_Items[itemIndex] = item;
            m_Total.Value += item.Price;
            BeepRpc();

            if (ScannedCount < m_Items.Count)
                return;

            // Everything scanned: the customer chooses how to pay (big bills are mostly paid by card).
            var cashChance = m_Total.Value >= 250000 ? 0.2 : m_Total.Value >= 50000 ? 0.4 : 0.6;
            if (m_Random.NextDouble() < cashChance)
            {
                m_CashGiven.Value = Money.CashPaidFor(m_Total.Value, m_Random);
                m_Stage.Value = CheckoutStage.AwaitCash;
                m_Serving?.ServerSay("bubble.pay_cash", null, m_CashGiven.Value, CustomerEmotion.Neutral);
            }
            else
            {
                m_CashGiven.Value = 0;
                m_Stage.Value = CheckoutStage.AwaitCard;
                m_Serving?.ServerSay("bubble.pay_card", null, m_Total.Value, CustomerEmotion.Neutral);
            }
        }

        [Rpc(SendTo.Server)]
        void GiveChangeRpc(long change, RpcParams rpcParams = default)
        {
            if (m_Stage.Value != CheckoutStage.AwaitCash || !SenderIsNear(rpcParams) || change < 0)
                return;
            var expected = m_CashGiven.Value - m_Total.Value;
            if (change < expected)
            {
                // Short change: the customer notices and complains; the player can try again.
                StoreState.Instance?.ServerAddReputation(-0.05f);
                StoreState.Instance?.ServerPlaySound(SoundId.Error, transform.position);
                m_Serving?.ServerChangeMistake(expected - change);
                return;
            }
            if (change > expected)
                StoreState.Instance?.ServerAddChangeLoss(change - expected);
            Complete(change > expected ? CheckoutResult.TooMuchChange : CheckoutResult.Correct);
        }

        [Rpc(SendTo.Server)]
        void ChargeCardRpc(long amount, RpcParams rpcParams = default)
        {
            if (m_Stage.Value != CheckoutStage.AwaitCard || !SenderIsNear(rpcParams))
                return;
            if (amount != m_Total.Value)
            {
                StoreState.Instance?.ServerAddReputation(-0.01f);
                StoreState.Instance?.ServerPlaySound(SoundId.Error, transform.position);
                m_Serving?.ServerSay(amount > m_Total.Value ? "bubble.card_too_much" : "bubble.card_wrong", null, amount, CustomerEmotion.Angry);
                return;
            }
            Complete(CheckoutResult.Correct);
        }

        [Rpc(SendTo.Everyone)]
        void BeepRpc()
        {
            GameAudio.Play(SoundId.ScannerBeep, transform.position);
            Scanned?.Invoke(this);
        }

        /// <summary>Raised on every device when an item is scanned (for the beep sound).</summary>
        public static event Action<CashRegister> Scanned;

        bool SenderIsNear(RpcParams rpcParams)
        {
            var player = NetworkPlayer.Find(rpcParams.Receive.SenderClientId);
            return player != null && IsPlayerNear(player.transform);
        }

        // ---------- queue (host) ----------

        public static CashRegister ServerPickShortestQueue()
        {
            CashRegister best = null;
            foreach (var register in s_All)
            {
                if (register == null || register.m_Queue.Count >= register.m_MaxQueue)
                    continue;
                if (best == null || register.m_Queue.Count < best.m_Queue.Count)
                    best = register;
            }
            return best;
        }

        public void ServerJoinQueue(Customer customer)
        {
            if (!m_Queue.Contains(customer))
                m_Queue.Add(customer);
        }

        public void ServerLeaveQueue(Customer customer)
        {
            if (m_Serving == customer)
                ServerCancelCheckout();
            m_Queue.Remove(customer);
        }

        public int QueueIndexOf(Customer customer) => m_Queue.IndexOf(customer);

        public Vector3 QueuePosition(int index) =>
            m_QueueStart.position + transform.forward * (m_QueueSpacing * Mathf.Max(0, index));

        public Quaternion QueueRotation => m_QueueStart.rotation;

        /// <summary>
        /// Which way a customer at this place in the line faces: the first one faces the counter,
        /// everyone behind faces the back of the person in front of them.
        /// </summary>
        public Quaternion QueueFacing(int index) =>
            index <= 0 ? m_QueueStart.rotation : Quaternion.LookRotation(-transform.forward, Vector3.up);

        /// <summary>True when this customer is first in line and the counter is free.</summary>
        public bool IsTurnOf(Customer customer) =>
            m_Queue.Count > 0 && m_Queue[0] == customer && (m_Serving == null || m_Serving == customer);

        public void ServerBeginCheckout(Customer customer, IReadOnlyList<(ProductDefinition product, long price)> basket)
        {
            if (!IsServer || m_Serving != null)
                return;
            m_Serving = customer;
            m_Items.Clear();
            foreach (var (product, price) in basket)
                m_Items.Add(new CheckoutItem { ProductIndex = product.CatalogIndex, Price = price });
            m_Total.Value = 0;
            m_CashGiven.Value = 0;
            m_Stage.Value = CheckoutStage.Scanning;
        }

        public void ServerCancelCheckout()
        {
            m_Serving = null;
            m_Items.Clear();
            m_Total.Value = 0;
            m_CashGiven.Value = 0;
            m_Stage.Value = CheckoutStage.Idle;
        }

        void Complete(CheckoutResult result)
        {
            var customer = m_Serving;
            var items = m_Items.Count;
            var store = StoreState.Instance;
            if (store != null)
            {
                var cash = m_Stage.Value == CheckoutStage.AwaitCash;
                store.ServerPlaySound(cash ? SoundId.RegisterKaching : SoundId.CardApproved, transform.position);
                store.ServerPlaySound(cash ? SoundId.Coins : SoundId.ReceiptPrinter, transform.position + Vector3.up * 0.1f);
            }
            StoreState.Instance?.ServerAddSale(m_Total.Value, items);
            m_Queue.Remove(customer);
            ServerCancelCheckout();
            if (customer != null)
                customer.ServerCheckoutDone(result);
        }

        // ---------- item visuals on the counter ----------

        void OnItemsChanged(NetworkListEvent<CheckoutItem> change) => RebuildItemVisuals();

        void RebuildItemVisuals()
        {
            foreach (var visual in m_ItemVisuals)
            {
                if (visual != null)
                    Destroy(visual);
            }
            m_ItemVisuals.Clear();
            if (m_ItemArea == null || m_Items == null)
                return;

            var z = 0f;
            var x = 0f;
            var lane = 0;
            for (var i = 0; i < m_Items.Count; i++)
            {
                var item = m_Items[i];
                var product = ProductCatalog.Get(item.ProductIndex);
                if (item.Scanned || product == null || product.Prefab == null)
                    continue;

                var size = product.Size;
                if (z + size.z > m_ItemAreaLength && lane == 0)
                {
                    lane = 1;
                    z = 0f;
                    x = -0.22f;
                }

                var holder = new GameObject($"CheckoutItem_{i}");
                holder.transform.SetParent(m_ItemArea, false);
                holder.transform.localPosition = new Vector3(x, 0f, z + size.z * 0.5f);
                holder.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                var visual = Instantiate(product.Prefab, holder.transform);
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = Quaternion.identity;

                var trigger = holder.AddComponent<BoxCollider>();
                trigger.isTrigger = true;
                trigger.size = size + new Vector3(0.03f, 0.03f, 0.03f);
                trigger.center = new Vector3(0f, size.y * 0.5f, 0f);
                var scan = holder.AddComponent<CheckoutItemVisual>();
                scan.Setup(this, i, product, item.Price);

                m_ItemVisuals.Add(holder);
                z += Mathf.Max(size.x, size.z) + k_ItemGap;
            }
        }
    }

    public enum CheckoutResult
    {
        Correct,
        TooMuchChange
    }
}
