using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using KurdiMart.Audio;
using KurdiMart.Checkout;
using KurdiMart.Core;
using KurdiMart.Dialogue;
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
    /// A shopper with a generated personality. The host runs the brain (NavMesh walking, shopping
    /// list, price checks, queueing, paying) and asks the AI (Cloud Code proxy) how the customer
    /// reacts; pre-written lines are used when the AI is off or busy. Every device sees the speech
    /// bubble, the emotion and the conversation.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public sealed class Customer : NetworkBehaviour, IInteractable
    {
        const float k_BubbleSeconds = 4f;
        const float k_WalkTimeout = 40f;
        const float k_TalkHoldSeconds = 30f;
        const float k_SlowWarningShare = 0.6f;
        const float k_AiReputationScale = 0.01f;
        const long k_RobberyFine = 25000;
        const long k_AssaultFine = 15000;
        const int k_MaxPlayerText = 200;

        [SerializeField] WorldLabel m_Bubble;
        [SerializeField] CustomerLook m_Look;
        [SerializeField] NpcPersonalityCatalog m_Personalities;
        [SerializeField] Vector2 m_PatienceSeconds = new Vector2(70f, 150f);

        static readonly List<Customer> s_All = new List<Customer>();

        /// <summary>This device's player wants to talk to a customer (the HUD opens the chat panel).</summary>
        public static event Action<Customer> ChatRequested;

        readonly NetworkVariable<int> m_AppearanceSeed = new NetworkVariable<int>();
        readonly NetworkVariable<CustomerEmotion> m_Emotion = new NetworkVariable<CustomerEmotion>();
        readonly NetworkVariable<FixedString32Bytes> m_BubbleKey = new NetworkVariable<FixedString32Bytes>();
        readonly NetworkVariable<int> m_BubbleProduct = new NetworkVariable<int>(-1);
        readonly NetworkVariable<long> m_BubbleAmount = new NetworkVariable<long>();
        readonly NetworkVariable<int> m_BubbleSerial = new NetworkVariable<int>();
        readonly NetworkVariable<bool> m_Thinking = new NetworkVariable<bool>();
        readonly NetworkVariable<bool> m_Leaving = new NetworkVariable<bool>();

        NavMeshAgent m_Agent;
        CustomerSpawner m_Spawner;
        CashRegister m_Register;
        NpcProfile m_Profile;
        readonly List<ProductDefinition> m_ShoppingList = new List<ProductDefinition>();
        readonly List<(ProductDefinition product, long price)> m_Basket = new List<(ProductDefinition, long)>();
        readonly List<AiChatMessage> m_History = new List<AiChatMessage>();
        System.Random m_Random;
        CancellationTokenSource m_Cancel;
        float m_Patience;
        float m_BubbleTimer;
        float m_TalkTimer;
        int m_ChangeMistakes;
        bool m_CheckoutDone;
        bool m_GaveUp;
        bool m_ForceLeave;
        bool m_SlowWarned;
        bool m_Tipped;
        bool m_Complained;
        bool m_PoliceCalled;
        float m_Satisfaction;
        long m_PaidTotal;

        public static int ActiveCount => s_All.Count;
        public static IReadOnlyList<Customer> All => s_All;

        public CustomerLook Look => m_Look;

        /// <summary>The customer closest to a point within a radius, or null.</summary>
        public static Customer NearestTo(Vector3 position, float radius)
        {
            Customer best = null;
            var bestDistance = radius * radius;
            foreach (var customer in s_All)
            {
                if (customer == null)
                    continue;
                var d = (customer.transform.position - position).sqrMagnitude;
                if (d < bestDistance)
                {
                    best = customer;
                    bestDistance = d;
                }
            }
            return best;
        }

        public CustomerEmotion Emotion => m_Emotion.Value;
        public bool IsThinking => m_Thinking.Value;
        public bool IsLeaving => m_Leaving.Value;

        /// <summary>Name, age, mood and personality, the same on every device.</summary>
        public NpcProfile Profile => m_Profile ?? (m_Profile = NpcProfile.Create(m_AppearanceSeed.Value));

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_All.Clear();
            ChatRequested = null;
        }

        void Awake()
        {
            m_Agent = GetComponent<NavMeshAgent>();
            m_Agent.enabled = false;
            NpcPersonalityCatalog.Register(m_Personalities);
        }

        public override void OnNetworkSpawn()
        {
            s_All.Add(this);
            m_BubbleSerial.OnValueChanged += OnBubbleChanged;
            m_Emotion.OnValueChanged += OnEmotionChanged;
            m_AppearanceSeed.OnValueChanged += OnSeedChanged;
            m_Thinking.OnValueChanged += OnThinkingChanged;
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
            m_AppearanceSeed.OnValueChanged -= OnSeedChanged;
            m_Thinking.OnValueChanged -= OnThinkingChanged;
            NpcChatLog.Forget(NetworkObjectId);
            CancelAi();
            if (IsServer && m_Register != null)
                m_Register.ServerLeaveQueue(this);
        }

        public override void OnDestroy()
        {
            s_All.Remove(this);
            CancelAi();
            base.OnDestroy();
        }

        void CancelAi()
        {
            if (m_Cancel == null)
                return;
            m_Cancel.Cancel();
            m_Cancel.Dispose();
            m_Cancel = null;
        }

        /// <summary>Host: called right after spawning.</summary>
        public void ServerStart(CustomerSpawner spawner, int seed)
        {
            m_Spawner = spawner;
            m_Random = new System.Random(seed);
            m_AppearanceSeed.Value = seed;
            m_Profile = NpcProfile.Create(seed);
            if (m_Look != null)
                m_Look.Apply(seed);
            m_Patience = Mathf.Lerp(m_PatienceSeconds.x, m_PatienceSeconds.y, (float)m_Random.NextDouble()) * m_Profile.PatienceFactor;
            m_Satisfaction = 0f;
            m_Cancel = new CancellationTokenSource();
            m_Agent.enabled = true;
            m_Agent.Warp(transform.position);
            StartCoroutine(Run());
        }

        void OnSeedChanged(int previous, int current)
        {
            m_Profile = null;
            if (m_Look != null)
                m_Look.Apply(current);
        }

        void Update()
        {
            if (m_BubbleTimer > 0f)
            {
                m_BubbleTimer -= Time.deltaTime;
                if (m_BubbleTimer <= 0f && m_Bubble != null)
                    m_Bubble.SetText(m_Thinking.Value ? "…" : string.Empty);
            }

            if (IsServer && m_TalkTimer > 0f)
            {
                m_TalkTimer -= Time.deltaTime;
                // Stand still and face the shopkeeper while being talked to.
                if (m_Agent.enabled && m_Agent.isOnNavMesh)
                    m_Agent.isStopped = m_TalkTimer > 0f;
            }

            // Standing in line: once arrived, turn to face the front of the queue.
            if (IsServer && m_HasFacing && !Talking && m_Agent.enabled && m_Agent.isOnNavMesh
                && !m_Agent.pathPending && m_Agent.remainingDistance <= m_Agent.stoppingDistance + 0.1f)
            {
                transform.rotation = Quaternion.RotateTowards(transform.rotation, m_Facing, 240f * Time.deltaTime);
            }
        }

        bool m_HasFacing;
        Quaternion m_Facing;

        void SetFacing(Quaternion? facing)
        {
            m_HasFacing = facing.HasValue;
            if (facing.HasValue)
                m_Facing = facing.Value;
        }

        bool Talking => m_TalkTimer > 0f;

        // ---------- IInteractable: talk ----------

        public bool CanInteract(PlayerInteractor interactor) => interactor.HeldBox == null && !m_Leaving.Value;

        public string GetPrompt(PlayerInteractor interactor) => Loc.Get("prompt.talk");

        public void Interact(PlayerInteractor interactor)
        {
            ChatRequested?.Invoke(this);
            StartTalkingRpc(interactor.transform.position);
        }

        /// <summary>A player opened the chat: the customer stops and turns to them for a while.</summary>
        [Rpc(SendTo.Server)]
        void StartTalkingRpc(Vector3 playerPosition)
        {
            m_TalkTimer = k_TalkHoldSeconds;
            FaceTowards(playerPosition);
        }

        /// <summary>A player closed the chat panel.</summary>
        public void RequestStopTalking() => StopTalkingRpc();

        [Rpc(SendTo.Server)]
        void StopTalkingRpc() => m_TalkTimer = Mathf.Min(m_TalkTimer, 1.5f);

        /// <summary>Sends what the player typed (or a quick-chat button) to the customer.</summary>
        public void RequestPlayerChat(string text, QuickChat quick, string playerName, string language)
        {
            text = (text ?? string.Empty).Trim();
            if (text.Length > k_MaxPlayerText)
                text = text.Substring(0, k_MaxPlayerText);
            if (text.Length == 0 && quick == QuickChat.None)
                return;
            PlayerChatRpc(text, quick, playerName ?? string.Empty, language ?? Loc.CurrentCode);
        }

        [Rpc(SendTo.Server)]
        void PlayerChatRpc(string text, QuickChat quick, string playerName, string language)
        {
            if (m_Leaving.Value && quick != QuickChat.None)
                return;
            if (text.Length > k_MaxPlayerText)
                text = text.Substring(0, k_MaxPlayerText);
            if (playerName.Length > 20)
                playerName = playerName.Substring(0, 20);
            m_TalkTimer = k_TalkHoldSeconds;

            PlayerLineRpc(text, quick, playerName);
            var message = text.Length > 0 ? text : quick.ToString();
            m_History.Add(new AiChatMessage { Role = "player", Text = message });
            TrimHistory();

            var e = FallbackLines.EventFor(quick);
            switch (e)
            {
                case NpcEvent.Shoved:
                    StoreState.Instance?.ServerAddReputation(-0.12f);
                    m_Satisfaction -= 3f;
                    break;
                case NpcEvent.RobberyAttempt:
                    StoreState.Instance?.ServerAddReputation(-0.2f);
                    m_Satisfaction -= 4f;
                    break;
                case NpcEvent.Insulted:
                    StoreState.Instance?.ServerAddReputation(-0.05f);
                    m_Satisfaction -= 2f;
                    break;
            }
            ServerReact(e, null, 0, quick, text, playerName, language, NpcDialogueService.Priority.Conversation);
        }

        /// <summary>Shows the player's line in everyone's chat log.</summary>
        [Rpc(SendTo.ClientsAndHost)]
        void PlayerLineRpc(string text, QuickChat quick, string playerName)
        {
            var shown = text.Length > 0 ? text : Loc.Format(FallbackLines.QuickKey(quick), Money.Format(CurrentTotal()));
            if (quick == QuickChat.Shove || quick == QuickChat.Rob)
                shown = "*" + Loc.Get(FallbackLines.QuickKey(quick)) + "*";
            NpcChatLog.Add(new ChatLine(NetworkObjectId, false, playerName, shown, CustomerEmotion.Neutral, false));
        }

        /// <summary>The total on the register this customer is paying at (0 when not at a register).</summary>
        public long CurrentTotal()
        {
            CashRegister best = null;
            var bestDistance = 4f;
            foreach (var register in CashRegister.All)
            {
                if (register == null || register.Stage == CheckoutStage.Idle)
                    continue;
                var distance = Vector3.Distance(register.QueueStart.position, transform.position);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = register;
                }
            }
            return best != null ? best.Total : 0;
        }

        void TrimHistory()
        {
            while (m_History.Count > 6)
                m_History.RemoveAt(0);
        }

        // ---------- reactions: AI first, pre-written lines as fallback (host) ----------

        /// <summary>
        /// Host: the customer reacts to a situation. The AI is asked when the budget allows;
        /// otherwise, or when it fails, a pre-written line is shown. {1} of a pre-written line shows
        /// <paramref name="amount"/> (the price, or the missing change).
        /// </summary>
        void ServerReact(NpcEvent e, ProductDefinition product, long amount, QuickChat quick = QuickChat.None,
            string playerText = null, string playerName = null, string language = null,
            NpcDialogueService.Priority priority = NpcDialogueService.Priority.Important)
        {
            if (!IsServer)
                return;
            var lang = string.IsNullOrEmpty(language) ? Loc.CurrentCode : language;
            if (!string.IsNullOrEmpty(playerText))
                lang = LanguageDetector.Detect(playerText, lang);

            if (!NpcDialogueService.TryReserve(priority))
            {
                SayFallback(e, quick, product, amount);
                return;
            }

            var store = StoreState.Instance;
            var price = product != null ? (store != null ? store.GetPrice(product) : product.MarketPrice) : 0;
            var playerLine = playerText;
            if (string.IsNullOrEmpty(playerLine) && quick != QuickChat.None && e == NpcEvent.Chat)
                playerLine = QuickForPrompt(quick);
            var history = new List<AiChatMessage>(m_History);
            // The player's newest line goes in PlayerMessage, not twice.
            if (history.Count > 0 && history[history.Count - 1].Role == "player" && !string.IsNullOrEmpty(playerLine))
                history.RemoveAt(history.Count - 1);

            var request = NpcDialogueService.BuildRequest(Profile, e, lang,
                string.IsNullOrEmpty(playerName) ? GameSettings.PlayerName : playerName,
                playerLine, product != null ? product.DisplayName : string.Empty,
                price, product != null ? product.MarketPrice : 0, amount, history);
            _ = ReactWithAiAsync(request, e, quick, product, amount);
        }

        /// <summary>What a quick-chat button means, in English for the prompt.</summary>
        string QuickForPrompt(QuickChat quick)
        {
            switch (quick)
            {
                case QuickChat.Hello: return "Hello! Welcome to my store.";
                case QuickChat.NeedBag: return "Do you need a bag?";
                case QuickChat.PriceTotal: return $"That's {Money.Number(CurrentTotal())} IQD.";
                case QuickChat.OutOfStock: return "Sorry, we're out of that.";
                case QuickChat.ThankYou: return "Thank you, come again!";
                default: return string.Empty;
            }
        }

        async Task ReactWithAiAsync(AiChatRequest request, NpcEvent e, QuickChat quick, ProductDefinition product, long amount)
        {
            m_Thinking.Value = true;
            AiChatResponse reply = null;
            try
            {
                reply = await AiChatClient.ChatAsync(request, m_Cancel != null ? m_Cancel.Token : CancellationToken.None);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[Customer] AI reply failed: {exception.Message}");
            }
            finally
            {
                NpcDialogueService.Release();
            }

            if (this == null || !IsSpawned)
                return;
            m_Thinking.Value = false;
            if (reply == null)
            {
                SayFallback(e, quick, product, amount);
                return;
            }

            m_History.Add(new AiChatMessage { Role = "npc", Text = reply.Reply });
            TrimHistory();
            var emotion = ParseEmotion(reply.Emotion);
            m_Emotion.Value = emotion;
            NpcLineRpc(reply.Reply, emotion, true, reply.Language ?? string.Empty);
            ApplyAiReaction(e, NpcEventNames.ParseAction(reply.Action), reply.ReputationDelta);
        }

        void SayFallback(NpcEvent e, QuickChat quick, ProductDefinition product, long amount)
        {
            if (quick == QuickChat.PriceTotal && amount == 0)
                amount = CurrentTotal();
            var key = FallbackLines.Pick(e, quick, GameSettings.Roast, m_Random ?? new System.Random());
            ServerSay(key, product, amount, FallbackLines.EmotionFor(e, quick));
            m_History.Add(new AiChatMessage { Role = "npc", Text = Loc.Format(key, product != null ? product.DisplayName : string.Empty, Money.Format(amount)) });
            TrimHistory();
            ApplyFallbackReaction(e);
        }

        static CustomerEmotion ParseEmotion(string emotion)
        {
            switch (emotion)
            {
                case "happy": return CustomerEmotion.Happy;
                case "angry": return CustomerEmotion.Angry;
                case "laughing": return CustomerEmotion.Laughing;
                case "confused": return CustomerEmotion.Confused;
                default: return CustomerEmotion.Neutral;
            }
        }

        /// <summary>Host: what the AI decided the customer does.</summary>
        void ApplyAiReaction(NpcEvent e, NpcAction action, int reputationDelta)
        {
            var store = StoreState.Instance;
            store?.ServerAddReputation(reputationDelta * k_AiReputationScale);
            m_Satisfaction += reputationDelta * 0.25f;

            switch (action)
            {
                case NpcAction.LeaveStore:
                    ServerForceLeave();
                    break;
                case NpcAction.CallSecurity:
                    if (e == NpcEvent.Shoved || e == NpcEvent.RobberyAttempt)
                        CallPolice(e == NpcEvent.RobberyAttempt ? k_RobberyFine : k_AssaultFine);
                    ServerForceLeave();
                    break;
                case NpcAction.Tip:
                    TryTip();
                    break;
                case NpcAction.Complain:
                    if (!m_Complained && store != null)
                    {
                        m_Complained = true;
                        store.ServerAddReputation(-0.02f);
                        store.ServerBroadcast("npc.toast_bad_review", 0);
                    }
                    break;
            }

            // Pushing or robbing someone always ends the visit, whatever the AI said.
            if (e == NpcEvent.Shoved || e == NpcEvent.RobberyAttempt)
            {
                if (e == NpcEvent.RobberyAttempt)
                    CallPolice(k_RobberyFine);
                ServerForceLeave();
            }
        }

        /// <summary>Host: the same consequences in pre-written mode.</summary>
        void ApplyFallbackReaction(NpcEvent e)
        {
            switch (e)
            {
                case NpcEvent.Shoved:
                    if (m_Random != null && m_Random.NextDouble() < 0.4)
                        CallPolice(k_AssaultFine);
                    ServerForceLeave();
                    break;
                case NpcEvent.RobberyAttempt:
                    CallPolice(k_RobberyFine);
                    ServerForceLeave();
                    break;
                case NpcEvent.Insulted:
                    ServerForceLeave();
                    break;
                case NpcEvent.GoodService:
                    if (m_Random != null && Profile.Personality != null && m_Random.NextDouble() < Profile.Personality.TipChance)
                        TryTip();
                    break;
            }
        }

        void CallPolice(long fine)
        {
            if (m_PoliceCalled)
                return;
            m_PoliceCalled = true;
            var store = StoreState.Instance;
            if (store == null)
                return;
            store.ServerAddFine(fine);
            store.ServerAddReputation(-0.1f);
            store.ServerBroadcast("npc.toast_police", (int)fine);
        }

        void TryTip()
        {
            if (m_Tipped || !m_CheckoutDone || m_PaidTotal <= 0)
                return;
            m_Tipped = true;
            var tip = Math.Max(Money.Step, Math.Min(5000, Money.RoundToStep(m_PaidTotal / 20)));
            var store = StoreState.Instance;
            store?.ServerAddTip(tip);
            store?.ServerBroadcast("npc.toast_tip", (int)tip);
        }

        /// <summary>Host: the customer walks out now (fed up, insulted, pushed...).</summary>
        void ServerForceLeave()
        {
            if (m_CheckoutDone)
                return;
            m_ForceLeave = true;
            m_TalkTimer = 0f;
            if (m_Agent.enabled && m_Agent.isOnNavMesh)
                m_Agent.isStopped = false;
        }

        // ---------- speech bubble ----------

        /// <summary>Host: shows a localized pre-written line over the customer's head on every device.</summary>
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

        /// <summary>An AI line, already in its language. Shown to every player.</summary>
        [Rpc(SendTo.ClientsAndHost)]
        void NpcLineRpc(string text, CustomerEmotion emotion, bool ai, string language)
        {
            if (GameSettings.ProfanityFilter)
                text = ProfanityFilter.Mask(text);
            SetBubble(text);
            NpcChatLog.Add(new ChatLine(NetworkObjectId, true, Profile.DisplayName, text, emotion, ai, language));
        }

        void OnBubbleChanged(int previous, int current) => ShowBubble();

        void ShowBubble()
        {
            var product = ProductCatalog.Get(m_BubbleProduct.Value);
            var text = Loc.Format(m_BubbleKey.Value.ToString(), product != null ? product.DisplayName : string.Empty, Money.Format(m_BubbleAmount.Value));
            SetBubble(text);
            // Pre-written lines are shown in this device's own UI language.
            NpcChatLog.Add(new ChatLine(NetworkObjectId, true, Profile.DisplayName, text, m_Emotion.Value, false, Loc.CurrentCode));
        }

        void SetBubble(string text)
        {
            if (m_Bubble == null)
                return;
            m_Bubble.SetText(text);
            // Longer AI lines stay up longer.
            m_BubbleTimer = Mathf.Clamp(2.5f + text.Length / 14f, k_BubbleSeconds, 10f);
            if (m_Look != null && !string.IsNullOrEmpty(text))
                m_Look.Talk(Mathf.Clamp(text.Length / 14f, 1f, 6f));
        }

        void OnThinkingChanged(bool previous, bool current)
        {
            NpcChatLog.SetThinking(NetworkObjectId, current);
            if (current && m_Bubble != null && m_BubbleTimer <= 0f)
                m_Bubble.SetText("…");
            else if (!current && m_Bubble != null && m_BubbleTimer <= 0f)
                m_Bubble.SetText(string.Empty);
        }

        void OnEmotionChanged(CustomerEmotion previous, CustomerEmotion current)
        {
            if (m_Look != null)
                m_Look.SetEmotion(current);
        }

        // ---------- the shopping trip (host) ----------

        IEnumerator Run()
        {
            yield return WalkTo(m_Spawner.EntranceOutside.position);
            StoreState.Instance?.ServerPlaySound(SoundId.DoorBell, m_Spawner.EntranceInside.position + Vector3.up * 2.2f);
            yield return WalkTo(m_Spawner.EntranceInside.position);

            BuildShoppingList();
            if (m_ShoppingList.Count == 0)
            {
                ServerReact(NpcEvent.EmptyStore, null, 0, priority: NpcDialogueService.Priority.Minor);
                StoreState.Instance?.ServerAddReputation(-0.03f);
                StoreState.Instance?.ServerCustomerLost();
                yield return Wander(4f);
                yield return Leave();
                yield break;
            }

            foreach (var wanted in m_ShoppingList)
            {
                if (m_ForceLeave)
                    break;
                yield return Shop(wanted);
            }

            if (m_ForceLeave)
            {
                Abandon();
                yield return Leave();
                yield break;
            }

            if (m_Basket.Count == 0)
            {
                ServerSay("bubble.nothing_bought", null, 0, CustomerEmotion.Angry);
                StoreState.Instance?.ServerCustomerLost();
                yield return Leave();
                yield break;
            }

            yield return Checkout();
            if (m_ForceLeave && !m_CheckoutDone && !m_GaveUp)
                Abandon();
            yield return Leave();
        }

        /// <summary>Walks out without paying: the basket goes back to the shelves.</summary>
        void Abandon()
        {
            if (m_GaveUp)
                return;
            m_GaveUp = true;
            StoreState.Instance?.ServerCustomerLost();
            if (m_Register != null)
                m_Register.ServerLeaveQueue(this);
            ReturnBasket();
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
                if (missing != null && !m_ShoppingList.Contains(missing) && (store == null || store.IsProductUnlocked(missing)))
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
                ServerReact(NpcEvent.NotFound, wanted, 0, priority: NpcDialogueService.Priority.Minor);
                StoreState.Instance?.ServerAddReputation(-0.015f);
                yield return Wait(1.5f);
                yield break;
            }

            yield return WalkTo(section.StandPoint);
            if (m_ForceLeave)
                yield break;
            FaceTowards(section.transform.position);
            yield return Wait(0.8f + (float)m_Random.NextDouble() * 1.5f);

            // Someone may have emptied it while we walked over.
            if (section.Product != wanted || section.Count == 0)
            {
                section = FindSection(wanted);
                if (section == null)
                {
                    ServerReact(NpcEvent.SoldOut, wanted, 0, priority: NpcDialogueService.Priority.Minor);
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
                ServerReact(NpcEvent.Overpriced, wanted, price);
                store?.ServerAddReputation(-0.04f);
                m_Satisfaction -= 1f;
                yield return Wait(2.5f);
                yield break;
            }
            // Hot-tempered customers notice a high price sooner.
            var tolerance = Mathf.Lerp(0.95f, 0.75f, Profile.Temper);
            if (ratio > 1.05f && m_Random.NextDouble() > 1.0 - (ratio - 1.05f) / 0.45f * tolerance)
            {
                ServerReact(NpcEvent.SlightlyExpensive, wanted, price, priority: NpcDialogueService.Priority.Minor);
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
                ServerReact(NpcEvent.Cheap, wanted, price, priority: NpcDialogueService.Priority.Minor);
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
                ServerReact(NpcEvent.NoRegister, null, 0);
                ReturnBasket();
                StoreState.Instance?.ServerCustomerLost();
                yield break;
            }

            m_Register.ServerJoinQueue(this);
            var waited = 0f;
            var lastIndex = -1;
            while (!m_Register.IsTurnOf(this))
            {
                if (m_ForceLeave)
                    yield break;
                var index = m_Register.QueueIndexOf(this);
                if (index != lastIndex)
                {
                    lastIndex = index;
                    SetDestination(m_Register.QueuePosition(index));
                    SetFacing(m_Register.QueueFacing(index));
                }
                // Time spent chatting with the shopkeeper does not count as waiting.
                if (!Talking)
                    waited += 0.25f;
                WarnIfSlow(waited, m_Patience);
                if (waited > m_Patience)
                {
                    GiveUp();
                    yield break;
                }
                yield return new WaitForSeconds(0.25f);
            }

            SetFacing(m_Register.QueueRotation);
            yield return WalkTo(m_Register.QueuePosition(0));
            m_Register.ServerBeginCheckout(this, m_Basket);
            ServerSay(Pick("bubble.hello_1", "bubble.hello_2", "bubble.hello_3"), null, 0, CustomerEmotion.Neutral);

            // Waiting for scanning and payment uses the rest of the patience (at least 60 s).
            var checkoutPatience = Mathf.Max(60f, m_Patience - waited);
            var timer = 0f;
            while (!m_CheckoutDone && !m_GaveUp)
            {
                if (m_ForceLeave)
                {
                    Abandon();
                    yield break;
                }
                if (!Talking)
                    timer += Time.deltaTime;
                WarnIfSlow(timer, checkoutPatience);
                if (timer > checkoutPatience)
                {
                    GiveUp();
                    yield break;
                }
                yield return null;
            }
        }

        /// <summary>Once per visit, a customer complains when the wait gets long.</summary>
        void WarnIfSlow(float waited, float patience)
        {
            if (m_SlowWarned || waited < patience * k_SlowWarningShare)
                return;
            m_SlowWarned = true;
            m_Satisfaction -= 0.5f;
            ServerReact(NpcEvent.SlowService, null, 0);
        }

        string Pick(params string[] keys) => keys[(m_Random ?? new System.Random()).Next(keys.Length)];

        void GiveUp()
        {
            ServerReact(NpcEvent.GaveUpWaiting, null, 0);
            StoreState.Instance?.ServerAddReputation(-0.08f);
            Abandon();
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
            m_PaidTotal = 0;
            foreach (var (_, price) in m_Basket)
                m_PaidTotal += price;

            var store = StoreState.Instance;
            if (result == CheckoutResult.TooMuchChange)
            {
                ServerReact(NpcEvent.TooMuchChange, null, 0);
                store?.ServerAddReputation(0.02f);
                return;
            }

            var happy = m_Satisfaction >= 0f && m_ChangeMistakes == 0;
            ServerReact(happy ? NpcEvent.GoodService : NpcEvent.MehService, null, 0, priority: NpcDialogueService.Priority.Minor);
            store?.ServerAddReputation(happy ? 0.03f : 0.005f);
            if (happy)
                Progression.TaskBoard.Report(Progression.TaskType.HappyCustomers, 1);
        }

        /// <summary>Host: the player gave too little change.</summary>
        public void ServerChangeMistake(long missing)
        {
            m_ChangeMistakes++;
            m_Satisfaction -= 1f;
            ServerReact(m_ChangeMistakes >= 2 ? NpcEvent.ShortChangeAgain : NpcEvent.ShortChange, null, missing);
        }

        IEnumerator Leave()
        {
            m_Leaving.Value = true;
            m_TalkTimer = 0f;
            SetFacing(null);
            if (m_Agent.enabled && m_Agent.isOnNavMesh)
                m_Agent.isStopped = false;
            yield return WalkTo(m_Spawner.EntranceInside.position);
            yield return WalkTo(m_Spawner.EntranceOutside.position);
            yield return WalkTo(m_Spawner.PickExit(m_Random).position);
            // Let a last AI line arrive before disappearing.
            var wait = 0f;
            while (m_Thinking.Value && wait < 6f)
            {
                wait += Time.deltaTime;
                yield return null;
            }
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
                // Talking pauses the walk (and the stuck timer).
                if (!Talking)
                    timer += Time.deltaTime;
                if (m_ForceLeave && !m_Leaving.Value)
                    break;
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
