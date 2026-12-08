using System.Collections;
using System.Collections.Generic;
using KurdiMart.Checkout;
using KurdiMart.Economy;
using KurdiMart.Interaction;
using KurdiMart.Inventory;
using KurdiMart.Localization;
using KurdiMart.Player;
using KurdiMart.Shelves;
using KurdiMart.World;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace KurdiMart.Customers
{
    public enum CustomerEmotion : byte
    {
        Neutral,
        Happy,
        Angry,
        Confused,
        Laughing
    }

    /// <summary>
    /// A shopper. The host runs the brain (NavMesh walking, shopping list, price checks, queueing,
    /// paying); other devices see the synced position, a speech bubble and the emotion.
    /// Phase 3 replaces the pre-written bubble lines with AI dialogue.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public sealed class Customer : NetworkBehaviour, IInteractable
    {
        const float k_BubbleSeconds = 4f;
        const float k_WalkTimeout = 40f;

        [SerializeField] WorldLabel m_Bubble;
        [SerializeField] CustomerLook m_Look;
        [SerializeField] Vector2 m_PatienceSeconds = new Vector2(70f, 150f);

        static readonly List<Customer> s_All = new List<Customer>();

        readonly NetworkVariable<int> m_AppearanceSeed = new NetworkVariable<int>();
        readonly NetworkVariable<CustomerEmotion> m_Emotion = new NetworkVariable<CustomerEmotion>();
        readonly NetworkVariable<FixedString32Bytes> m_BubbleKey = new NetworkVariable<FixedString32Bytes>();
        readonly NetworkVariable<int> m_BubbleProduct = new NetworkVariable<int>(-1);
        readonly NetworkVariable<long> m_BubbleAmount = new NetworkVariable<long>();
        readonly NetworkVariable<int> m_BubbleSerial = new NetworkVariable<int>();

        NavMeshAgent m_Agent;
        CustomerSpawner m_Spawner;
        CashRegister m_Register;
        readonly List<ProductDefinition> m_ShoppingList = new List<ProductDefinition>();
        readonly List<(ProductDefinition product, long price)> m_Basket = new List<(ProductDefinition, long)>();
        System.Random m_Random;
        float m_Patience;
        float m_BubbleTimer;
        int m_ChangeMistakes;
        bool m_CheckoutDone;
        bool m_GaveUp;
        float m_Satisfaction;

        public static int ActiveCount => s_All.Count;
        public static IReadOnlyList<Customer> All => s_All;

        public CustomerEmotion Emotion => m_Emotion.Value;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_All.Clear();

        void Awake()
        {
            m_Agent = GetComponent<NavMeshAgent>();
            m_Agent.enabled = false;
        }

        public override void OnNetworkSpawn()
        {
            s_All.Add(this);
            m_BubbleSerial.OnValueChanged += OnBubbleChanged;
            m_Emotion.OnValueChanged += OnEmotionChanged;
            if (m_Look != null)
                m_Look.Apply(m_AppearanceSeed.Value);
            OnEmotionChanged(default, m_Emotion.Value);
            if (m_BubbleSerial.Value > 0)
                ShowBubble();
        }

        public override void OnNetworkDespawn()
        {
            s_All.Remove(this);
            m_BubbleSerial.OnValueChanged -= OnBubbleChanged;
            m_Emotion.OnValueChanged -= OnEmotionChanged;
            if (IsServer && m_Register != null)
                m_Register.ServerLeaveQueue(this);
        }

        public override void OnDestroy()
        {
            s_All.Remove(this);
            base.OnDestroy();
        }

        /// <summary>Host: called right after spawning.</summary>
        public void ServerStart(CustomerSpawner spawner, int seed)
        {
            m_Spawner = spawner;
            m_Random = new System.Random(seed);
            m_AppearanceSeed.Value = seed;
            if (m_Look != null)
                m_Look.Apply(seed);
            m_Patience = Mathf.Lerp(m_PatienceSeconds.x, m_PatienceSeconds.y, (float)m_Random.NextDouble());
            m_Satisfaction = 0f;
            m_Agent.enabled = true;
            m_Agent.Warp(transform.position);
            StartCoroutine(Run());
        }

        void Update()
        {
            if (m_BubbleTimer > 0f)
            {
                m_BubbleTimer -= Time.deltaTime;
                if (m_BubbleTimer <= 0f && m_Bubble != null)
                    m_Bubble.SetText(string.Empty);
            }
        }

        // ---------- IInteractable: say hello (Phase 3 opens the chat here) ----------

        public bool CanInteract(PlayerInteractor interactor) => interactor.HeldBox == null;

        public string GetPrompt(PlayerInteractor interactor) => Loc.Get("prompt.talk");

        public void Interact(PlayerInteractor interactor) => GreetRpc();

        [Rpc(SendTo.Server)]
        void GreetRpc() => ServerSay(Pick("bubble.hello_1", "bubble.hello_2", "bubble.hello_3"), null, 0, CustomerEmotion.Happy);

        // ---------- speech bubble ----------

        /// <summary>Host: shows a localized line over the customer's head on every device.</summary>
        public void ServerSay(string key, ProductDefinition product, long amount, CustomerEmotion emotion)
        {
            if (!IsServer)
                return;
            m_BubbleKey.Value = new FixedString32Bytes(key);
            m_BubbleProduct.Value = product != null ? product.CatalogIndex : -1;
            m_BubbleAmount.Value = amount;
            m_Emotion.Value = emotion;
            m_BubbleSerial.Value++;
        }

        void OnBubbleChanged(int previous, int current) => ShowBubble();

        void ShowBubble()
        {
            if (m_Bubble == null)
                return;
            var product = ProductCatalog.Get(m_BubbleProduct.Value);
            var text = Loc.Format(m_BubbleKey.Value.ToString(), product != null ? product.DisplayName : string.Empty, Money.Format(m_BubbleAmount.Value));
            m_Bubble.SetText(text);
            m_BubbleTimer = k_BubbleSeconds;
        }

        void OnEmotionChanged(CustomerEmotion previous, CustomerEmotion current)
        {
            if (m_Look != null)
                m_Look.SetEmotion(current);
        }

        string Pick(params string[] keys) => keys[(m_Random ?? new System.Random()).Next(keys.Length)];

        // ---------- the shopping trip (host) ----------

        IEnumerator Run()
        {
            yield return WalkTo(m_Spawner.EntranceOutside.position);
            yield return WalkTo(m_Spawner.EntranceInside.position);

            BuildShoppingList();
            if (m_ShoppingList.Count == 0)
            {
                ServerSay("bubble.empty_store", null, 0, CustomerEmotion.Confused);
                StoreState.Instance?.ServerAddReputation(-0.03f);
                StoreState.Instance?.ServerCustomerLost();
                yield return Wander(4f);
                yield return Leave();
                yield break;
            }

            foreach (var wanted in m_ShoppingList)
                yield return Shop(wanted);

            if (m_Basket.Count == 0)
            {
                ServerSay("bubble.nothing_bought", null, 0, CustomerEmotion.Angry);
                StoreState.Instance?.ServerCustomerLost();
                yield return Leave();
                yield break;
            }

            yield return Checkout();
            yield return Leave();
        }

        void BuildShoppingList()
        {
            m_ShoppingList.Clear();
            // What the store sells today: everything on its shelves. Sometimes customers also ask
            // for something the store does not stock, so an empty shelf costs reputation.
            var stocked = new List<ProductDefinition>();
            foreach (var section in ShelfSection.All)
            {
                var product = section.Product;
                if (product != null && section.Count > 0 && !stocked.Contains(product))
                    stocked.Add(product);
            }
            if (stocked.Count == 0)
                return;

            var wanted = 1 + m_Random.Next(Mathf.Min(4, stocked.Count + 1));
            for (var i = 0; i < wanted * 3 && m_ShoppingList.Count < wanted; i++)
            {
                var pick = PickWeighted(stocked);
                if (pick != null && !m_ShoppingList.Contains(pick))
                    m_ShoppingList.Add(pick);
            }

            var catalog = ProductCatalog.Current;
            if (catalog != null && m_Random.NextDouble() < 0.2)
            {
                var store = StoreState.Instance;
                var missing = catalog.Products[m_Random.Next(catalog.Count)];
                if (missing != null && !m_ShoppingList.Contains(missing) && (store == null || missing.RequiredLevel <= store.Level))
                    m_ShoppingList.Add(missing);
            }
        }

        ProductDefinition PickWeighted(List<ProductDefinition> products)
        {
            var total = 0f;
            foreach (var product in products)
                total += Mathf.Max(0.05f, product.Popularity);
            var roll = (float)m_Random.NextDouble() * total;
            foreach (var product in products)
            {
                roll -= Mathf.Max(0.05f, product.Popularity);
                if (roll <= 0f)
                    return product;
            }
            return products[products.Count - 1];
        }

        IEnumerator Shop(ProductDefinition wanted)
        {
            var section = FindSection(wanted);
            if (section == null)
            {
                ServerSay("bubble.not_found", wanted, 0, CustomerEmotion.Confused);
                StoreState.Instance?.ServerAddReputation(-0.015f);
                yield return Wait(1.5f);
                yield break;
            }

            yield return WalkTo(section.StandPoint);
            FaceTowards(section.transform.position);
            yield return Wait(0.8f + (float)m_Random.NextDouble() * 1.5f);

            // Someone may have emptied it while we walked over.
            if (section.Product != wanted || section.Count == 0)
            {
                section = FindSection(wanted);
                if (section == null)
                {
                    ServerSay("bubble.sold_out", wanted, 0, CustomerEmotion.Confused);
                    yield break;
                }
                yield return WalkTo(section.StandPoint);
                FaceTowards(section.transform.position);
            }

            var store = StoreState.Instance;
            var price = store != null ? store.GetPrice(wanted) : wanted.MarketPrice;
            var ratio = wanted.MarketPrice > 0 ? (float)price / wanted.MarketPrice : 1f;

            if (ratio > 1.5f)
            {
                ServerSay(Pick("bubble.too_expensive_1", "bubble.too_expensive_2", "bubble.too_expensive_3"), wanted, price, CustomerEmotion.Angry);
                store?.ServerAddReputation(-0.04f);
                m_Satisfaction -= 1f;
                yield return Wait(2f);
                yield break;
            }
            if (ratio > 1.05f && m_Random.NextDouble() > 1.0 - (ratio - 1.05f) / 0.45f * 0.9f)
            {
                ServerSay("bubble.bit_expensive", wanted, price, CustomerEmotion.Confused);
                store?.ServerAddReputation(-0.015f);
                m_Satisfaction -= 0.5f;
                yield return Wait(1.5f);
                yield break;
            }

            // Groceries: sometimes 2-3; electronics and games: one is plenty.
            var bigTicket = wanted.MarketPrice >= 20000;
            var quantity = bigTicket ? 1 : 1 + (m_Random.NextDouble() < 0.35 ? m_Random.Next(1, 3) : 0);
            for (var i = 0; i < quantity; i++)
            {
                if (!section.ServerTryRemove(out var taken) || taken == null)
                    break;
                m_Basket.Add((taken, price));
                yield return Wait(0.35f);
            }

            if (ratio <= 0.85f)
            {
                ServerSay("bubble.cheap", wanted, price, CustomerEmotion.Happy);
                m_Satisfaction += 0.5f;
            }
        }

        ShelfSection FindSection(ProductDefinition product)
        {
            ShelfSection best = null;
            var bestDistance = float.MaxValue;
            foreach (var section in ShelfSection.All)
            {
                if (section.Product != product || section.Count == 0)
                    continue;
                var distance = (section.StandPoint - transform.position).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = section;
                }
            }
            return best;
        }

        IEnumerator Checkout()
        {
            m_Register = CashRegister.ServerPickShortestQueue();
            if (m_Register == null)
            {
                ServerSay("bubble.no_register", null, 0, CustomerEmotion.Angry);
                ReturnBasket();
                StoreState.Instance?.ServerCustomerLost();
                yield break;
            }

            m_Register.ServerJoinQueue(this);
            var waited = 0f;
            var lastIndex = -1;
            while (!m_Register.IsTurnOf(this))
            {
                var index = m_Register.QueueIndexOf(this);
                if (index != lastIndex)
                {
                    lastIndex = index;
                    SetDestination(m_Register.QueuePosition(index));
                }
                waited += 0.25f;
                if (waited > m_Patience)
                {
                    GiveUp("bubble.queue_too_long");
                    yield break;
                }
                yield return new WaitForSeconds(0.25f);
            }

            yield return WalkTo(m_Register.QueuePosition(0));
            transform.rotation = m_Register.QueueRotation;
            m_Register.ServerBeginCheckout(this, m_Basket);
            ServerSay(Pick("bubble.hello_1", "bubble.hello_2", "bubble.hello_3"), null, 0, CustomerEmotion.Neutral);

            // Waiting for scanning and payment uses the rest of the patience (at least 60 s).
            var checkoutPatience = Mathf.Max(60f, m_Patience - waited);
            var timer = 0f;
            while (!m_CheckoutDone && !m_GaveUp)
            {
                timer += Time.deltaTime;
                if (timer > checkoutPatience)
                {
                    GiveUp("bubble.too_slow");
                    yield break;
                }
                yield return null;
            }
        }

        void GiveUp(string key)
        {
            m_GaveUp = true;
            ServerSay(key, null, 0, CustomerEmotion.Angry);
            StoreState.Instance?.ServerAddReputation(-0.08f);
            StoreState.Instance?.ServerCustomerLost();
            if (m_Register != null)
                m_Register.ServerLeaveQueue(this);
            ReturnBasket();
        }

        /// <summary>Products the customer did not buy go back to the store's shelves when possible.</summary>
        void ReturnBasket()
        {
            foreach (var (product, _) in m_Basket)
            {
                foreach (var section in ShelfSection.All)
                {
                    if (section.Product == product && section.ServerAdd(product, 1))
                        break;
                }
            }
            m_Basket.Clear();
        }

        /// <summary>Host: the register finished the payment.</summary>
        public void ServerCheckoutDone(CheckoutResult result)
        {
            m_CheckoutDone = true;
            var store = StoreState.Instance;
            if (result == CheckoutResult.TooMuchChange)
            {
                ServerSay("bubble.too_much_change", null, 0, CustomerEmotion.Laughing);
                store?.ServerAddReputation(0.02f);
                return;
            }

            var happy = m_Satisfaction >= 0f && m_ChangeMistakes == 0;
            ServerSay(happy ? Pick("bubble.thanks_1", "bubble.thanks_2", "bubble.thanks_3") : "bubble.thanks_meh", null, 0,
                happy ? CustomerEmotion.Happy : CustomerEmotion.Neutral);
            store?.ServerAddReputation(happy ? 0.03f : 0.005f);
        }

        /// <summary>Host: the player gave too little change.</summary>
        public void ServerChangeMistake(long missing)
        {
            m_ChangeMistakes++;
            ServerSay(m_ChangeMistakes >= 2 ? "bubble.short_change_2" : "bubble.short_change_1", null, missing, CustomerEmotion.Angry);
        }

        IEnumerator Leave()
        {
            yield return WalkTo(m_Spawner.EntranceInside.position);
            yield return WalkTo(m_Spawner.EntranceOutside.position);
            yield return WalkTo(m_Spawner.PickExit(m_Random).position);
            if (IsSpawned)
                NetworkObject.Despawn();
        }

        IEnumerator Wander(float seconds)
        {
            var target = m_Spawner.EntranceInside.position + new Vector3((float)m_Random.NextDouble() * 4f - 2f, 0f, 2f + (float)m_Random.NextDouble() * 3f);
            if (NavMesh.SamplePosition(target, out var hit, 2f, NavMesh.AllAreas))
                yield return WalkTo(hit.position);
            yield return Wait(seconds * 0.5f);
        }

        // ---------- movement helpers (host) ----------

        void SetDestination(Vector3 position)
        {
            if (m_Agent.isOnNavMesh)
                m_Agent.SetDestination(position);
        }

        IEnumerator WalkTo(Vector3 position)
        {
            if (!m_Agent.isOnNavMesh)
            {
                if (NavMesh.SamplePosition(transform.position, out var hit, 3f, NavMesh.AllAreas))
                    m_Agent.Warp(hit.position);
                else
                    yield break;
            }

            m_Agent.SetDestination(position);
            var timer = 0f;
            while (m_Agent.pathPending || m_Agent.remainingDistance > m_Agent.stoppingDistance + 0.15f)
            {
                timer += Time.deltaTime;
                if (timer > k_WalkTimeout)
                {
                    // Stuck: jump to the target so the game never deadlocks.
                    if (NavMesh.SamplePosition(position, out var hit, 2f, NavMesh.AllAreas))
                        m_Agent.Warp(hit.position);
                    break;
                }
                yield return null;
            }
        }

        static IEnumerator Wait(float seconds)
        {
            yield return new WaitForSeconds(seconds);
        }

        void FaceTowards(Vector3 position)
        {
            var direction = position - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.LookRotation(direction);
        }
    }
}
