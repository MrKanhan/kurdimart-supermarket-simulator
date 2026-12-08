using System.Collections;
using System.Collections.Generic;
using KurdiMart.Audio;
using KurdiMart.Interaction;
using KurdiMart.Localization;
using KurdiMart.Net;
using KurdiMart.Player;
using Unity.Netcode;
using UnityEngine;

namespace KurdiMart.Inventory
{
    /// <summary>Position and rotation of a box lying in the world, sent by the host.</summary>
    public struct BoxPose : INetworkSerializeByMemcpy
    {
        public Vector3 Position;
        public Quaternion Rotation;
    }

    /// <summary>
    /// A cardboard delivery box holding units of one product. A player picks it up, opens it
    /// (flaps swing open and the contents appear) and moves units to shelves.
    /// The host owns the state (count, open, who holds it) and runs the physics; every other
    /// device shows the box where the host says it is, or in the hands of the player holding it.
    /// Pivot is the bottom center of the box.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class ProductBox : NetworkBehaviour, IInteractable
    {
        public const ulong NoHolder = ulong.MaxValue;

        const int k_IgnoreRaycastLayer = 2;
        const float k_FlapOpenAngle = 115f;
        const float k_FlapSeconds = 0.22f;
        const float k_Gap = 0.004f;
        const float k_PoseInterval = 0.1f;
        const float k_MaxReach = 4.5f;

        [SerializeField] ProductDefinition m_Product;
        [SerializeField] int m_Capacity = 12;
        [SerializeField] int m_Count = 12;
        [Tooltip("Units along x (columns), y (layers) and z (rows).")]
        [SerializeField] Vector3Int m_Grid = new Vector3Int(3, 1, 4);
        [SerializeField] Vector3 m_OuterSize = new Vector3(0.4f, 0.25f, 0.3f);
        [SerializeField] Transform m_ContentRoot;
        [SerializeField] Transform m_LeftFlap;
        [SerializeField] Transform m_RightFlap;

        static readonly List<ProductBox> s_All = new List<ProductBox>();

        readonly NetworkVariable<int> m_NetCount = new NetworkVariable<int>();
        readonly NetworkVariable<bool> m_NetOpen = new NetworkVariable<bool>();
        readonly NetworkVariable<ulong> m_Holder = new NetworkVariable<ulong>(NoHolder);
        readonly NetworkVariable<BoxPose> m_Pose = new NetworkVariable<BoxPose>();

        readonly List<GameObject> m_ContentVisuals = new List<GameObject>();
        Rigidbody m_Body;
        Collider[] m_Colliders;
        int m_DefaultLayer;
        Coroutine m_FlapRoutine;
        NetworkPlayer m_AttachedTo;
        float m_PoseTimer;
        bool m_VisualOpen;

        public static IReadOnlyList<ProductBox> All => s_All;

        public ProductDefinition Product => m_Product;
        public int Count => IsSpawned ? m_NetCount.Value : m_Count;
        public int Capacity => m_Capacity;
        public bool IsOpen => IsSpawned && m_NetOpen.Value;
        public bool IsEmpty => Count <= 0;
        public bool IsFull => Count >= m_Capacity;
        public Vector3 OuterSize => m_OuterSize;
        public ulong Holder => m_Holder.Value;
        public bool IsHeld => IsSpawned && m_Holder.Value != NoHolder;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_All.Clear();

        void Awake()
        {
            m_Body = GetComponent<Rigidbody>();
            m_Colliders = GetComponentsInChildren<Collider>(true);
            m_DefaultLayer = gameObject.layer;
        }

        public static ProductBox HeldBy(ulong clientId)
        {
            foreach (var box in s_All)
            {
                if (box != null && box.IsSpawned && box.m_Holder.Value == clientId)
                    return box;
            }
            return null;
        }

        // ---------- network lifecycle ----------

        public override void OnNetworkSpawn()
        {
            s_All.Add(this);
            if (IsServer)
            {
                if (!m_Initialized)
                    m_NetCount.Value = Mathf.Clamp(m_Count, 0, m_Capacity);
                m_Pose.Value = new BoxPose { Position = transform.position, Rotation = transform.rotation };
            }
            else
            {
                m_Body.isKinematic = true;
                m_Body.interpolation = RigidbodyInterpolation.None;
                transform.SetPositionAndRotation(m_Pose.Value.Position, m_Pose.Value.Rotation);
            }

            m_NetCount.OnValueChanged += OnCountChanged;
            m_NetOpen.OnValueChanged += OnOpenChanged;
            m_Holder.OnValueChanged += OnHolderChanged;
            SetFlaps(m_NetOpen.Value, true);
            RebuildContentVisuals();
            ApplyHolder();
        }

        public override void OnNetworkDespawn()
        {
            s_All.Remove(this);
            m_NetCount.OnValueChanged -= OnCountChanged;
            m_NetOpen.OnValueChanged -= OnOpenChanged;
            m_Holder.OnValueChanged -= OnHolderChanged;
            Detach();
        }

        public override void OnDestroy()
        {
            s_All.Remove(this);
            base.OnDestroy();
        }

        bool m_Initialized;

        /// <summary>Host: sets the contents of a box right after spawning it (deliveries, loading a save).</summary>
        public void ServerInitialize(int count, bool open)
        {
            if (!IsServer)
                return;
            m_Initialized = true;
            m_NetCount.Value = Mathf.Clamp(count, 0, m_Capacity);
            m_NetOpen.Value = open;
        }

        void Update()
        {
            if (!IsSpawned)
                return;

            if (m_Holder.Value != NoHolder)
            {
                // The holder's player object can arrive after the box (late join): attach when it exists.
                if (m_AttachedTo == null)
                    ApplyHolder();
                return;
            }

            if (IsServer)
            {
                m_PoseTimer -= Time.deltaTime;
                if (m_PoseTimer > 0f)
                    return;
                m_PoseTimer = k_PoseInterval;
                var pose = m_Pose.Value;
                if ((pose.Position - transform.position).sqrMagnitude > 0.000001f || Quaternion.Angle(pose.Rotation, transform.rotation) > 0.3f)
                    m_Pose.Value = new BoxPose { Position = transform.position, Rotation = transform.rotation };
            }
            else
            {
                var pose = m_Pose.Value;
                var t = 1f - Mathf.Exp(-Time.deltaTime * 14f);
                transform.SetPositionAndRotation(
                    Vector3.Lerp(transform.position, pose.Position, t),
                    Quaternion.Slerp(transform.rotation, pose.Rotation, t));
            }
        }

        // ---------- IInteractable ----------

        public bool CanInteract(PlayerInteractor interactor) => IsSpawned && interactor.HeldBox == null && !IsHeld;

        public string GetPrompt(PlayerInteractor interactor)
        {
            if (IsEmpty)
                return Loc.Get("prompt.pickup_empty_box");
            return Loc.Format("prompt.pickup_box", m_Product != null ? m_Product.DisplayName : "?", $"{Count}/{m_Capacity}");
        }

        public void Interact(PlayerInteractor interactor) => PickUpRpc();

        // ---------- requests from players (run on the host) ----------

        [Rpc(SendTo.Server)]
        void PickUpRpc(RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            if (m_Holder.Value != NoHolder || HeldBy(sender) != null)
                return;
            var player = NetworkPlayer.Find(sender);
            if (player == null || Vector3.Distance(player.transform.position, transform.position) > k_MaxReach)
                return;
            m_Holder.Value = sender;
        }

        public void RequestToggleOpen() => ToggleOpenRpc();

        [Rpc(SendTo.Server)]
        void ToggleOpenRpc(RpcParams rpcParams = default)
        {
            if (m_Holder.Value == rpcParams.Receive.SenderClientId)
                m_NetOpen.Value = !m_NetOpen.Value;
        }

        /// <summary>Puts the held box down at a spot the holder checked (place = no throw).</summary>
        public void RequestRelease(Vector3 bottomCenter, Quaternion rotation, Vector3 velocity) =>
            ReleaseRpc(bottomCenter, rotation, velocity);

        [Rpc(SendTo.Server)]
        void ReleaseRpc(Vector3 bottomCenter, Quaternion rotation, Vector3 velocity, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            if (m_Holder.Value != sender)
                return;
            var player = NetworkPlayer.Find(sender);
            if (player != null && Vector3.Distance(player.transform.position, bottomCenter) > k_MaxReach)
                bottomCenter = player.HoldPoint.position - Vector3.up * (m_OuterSize.y * 0.5f);
            ServerRelease(bottomCenter, rotation, Vector3.ClampMagnitude(velocity, 4f));
        }

        public void RequestTrash() => TrashRpc();

        [Rpc(SendTo.Server)]
        void TrashRpc(RpcParams rpcParams = default)
        {
            if (m_Holder.Value != rpcParams.Receive.SenderClientId || m_NetCount.Value > 0)
                return;
            m_Holder.Value = NoHolder;
            Economy.StoreState.Instance?.ServerPlaySound(SoundId.TrashBag, transform.position);
            NetworkObject.Despawn();
        }

        // ---------- host-side contents ----------

        public bool ServerTakeOne()
        {
            if (!IsServer || m_NetCount.Value <= 0)
                return false;
            m_NetCount.Value--;
            return true;
        }

        public bool ServerPutOne(ProductDefinition product)
        {
            if (!IsServer || product != m_Product || m_NetCount.Value >= m_Capacity)
                return false;
            m_NetCount.Value++;
            return true;
        }

        void ServerRelease(Vector3 bottomCenter, Quaternion rotation, Vector3 velocity)
        {
            m_Holder.Value = NoHolder;
            Detach();
            transform.SetPositionAndRotation(bottomCenter, rotation);
            m_Body.isKinematic = false;
            m_Body.interpolation = RigidbodyInterpolation.Interpolate;
            m_Body.linearVelocity = velocity;
            m_Body.angularVelocity = Vector3.zero;
            m_Pose.Value = new BoxPose { Position = bottomCenter, Rotation = rotation };
        }

        /// <summary>A player left or despawned: their box falls where they stood.</summary>
        public static void ReleaseAllHeldBy(NetworkPlayer player)
        {
            foreach (var box in s_All.ToArray())
            {
                if (box == null || box.m_AttachedTo != player)
                    continue;
                var position = box.transform.position;
                var rotation = Quaternion.Euler(0f, box.transform.eulerAngles.y, 0f);
                if (box.IsServer && box.IsSpawned)
                    box.ServerRelease(position, rotation, Vector3.zero);
                else
                    box.Detach();
            }
        }

        // ---------- visuals ----------

        void OnCountChanged(int previous, int current)
        {
            if (!m_VisualOpen)
                return;
            while (m_ContentVisuals.Count > current)
            {
                var last = m_ContentVisuals[m_ContentVisuals.Count - 1];
                m_ContentVisuals.RemoveAt(m_ContentVisuals.Count - 1);
                if (last != null)
                    Destroy(last);
            }
            while (m_ContentVisuals.Count < current)
                SpawnContentVisual(m_ContentVisuals.Count);
        }

        void OnOpenChanged(bool previous, bool current)
        {
            if (current && !previous)
                GameAudio.Play(SoundId.BoxOpen, transform.position);
            SetFlaps(current, false);
            RebuildContentVisuals();
        }

        void RebuildContentVisuals()
        {
            foreach (var visual in m_ContentVisuals)
            {
                if (visual != null)
                    Destroy(visual);
            }
            m_ContentVisuals.Clear();

            if (!m_VisualOpen)
                return;
            var count = Count;
            for (var i = 0; i < count; i++)
                SpawnContentVisual(i);
        }

        void SpawnContentVisual(int index)
        {
            if (m_Product == null || m_Product.Prefab == null || m_ContentRoot == null)
                return;

            var size = m_Product.Size;
            var perLayer = Mathf.Max(1, m_Grid.x * m_Grid.z);
            var layer = index / perLayer;
            var rest = index % perLayer;
            var row = rest / Mathf.Max(1, m_Grid.x);
            var column = rest % Mathf.Max(1, m_Grid.x);

            var position = new Vector3(
                (column - (m_Grid.x - 1) * 0.5f) * (size.x + k_Gap),
                layer * (size.y + k_Gap),
                (row - (m_Grid.z - 1) * 0.5f) * (size.z + k_Gap));

            var visual = Instantiate(m_Product.Prefab, m_ContentRoot);
            visual.transform.localPosition = position;
            visual.transform.localRotation = Quaternion.identity;
            SetLayerRecursively(visual.transform, gameObject.layer);
            m_ContentVisuals.Add(visual);
        }

        void SetFlaps(bool open, bool instant)
        {
            m_VisualOpen = open;
            if (m_FlapRoutine != null)
                StopCoroutine(m_FlapRoutine);
            m_FlapRoutine = null;
            var angle = open ? k_FlapOpenAngle : 0f;
            if (instant || !isActiveAndEnabled)
            {
                if (m_LeftFlap != null)
                    m_LeftFlap.localRotation = Quaternion.Euler(0f, 0f, angle);
                if (m_RightFlap != null)
                    m_RightFlap.localRotation = Quaternion.Euler(0f, 0f, -angle);
                return;
            }
            m_FlapRoutine = StartCoroutine(AnimateFlaps(angle));
        }

        IEnumerator AnimateFlaps(float targetAngle)
        {
            var startLeft = m_LeftFlap != null ? m_LeftFlap.localRotation : Quaternion.identity;
            var startRight = m_RightFlap != null ? m_RightFlap.localRotation : Quaternion.identity;
            var endLeft = Quaternion.Euler(0f, 0f, targetAngle);
            var endRight = Quaternion.Euler(0f, 0f, -targetAngle);

            for (var t = 0f; t < 1f; t += Time.deltaTime / k_FlapSeconds)
            {
                var eased = Mathf.SmoothStep(0f, 1f, t);
                if (m_LeftFlap != null)
                    m_LeftFlap.localRotation = Quaternion.Slerp(startLeft, endLeft, eased);
                if (m_RightFlap != null)
                    m_RightFlap.localRotation = Quaternion.Slerp(startRight, endRight, eased);
                yield return null;
            }

            if (m_LeftFlap != null)
                m_LeftFlap.localRotation = endLeft;
            if (m_RightFlap != null)
                m_RightFlap.localRotation = endRight;
            m_FlapRoutine = null;
        }

        // ---------- holding ----------

        void OnHolderChanged(ulong previous, ulong current)
        {
            if (previous == NoHolder && current != NoHolder)
                GameAudio.Play(SoundId.BoxPickUp, transform.position, 0.8f);
            else if (previous != NoHolder && current == NoHolder)
                GameAudio.Play(SoundId.BoxDrop, transform.position, 0.6f);
            ApplyHolder();
        }

        void ApplyHolder()
        {
            if (m_Holder.Value == NoHolder)
            {
                Detach();
                if (!IsServer)
                    transform.SetPositionAndRotation(m_Pose.Value.Position, m_Pose.Value.Rotation);
                return;
            }

            var player = NetworkPlayer.Find(m_Holder.Value);
            if (player == null || player == m_AttachedTo)
                return;

            m_AttachedTo = player;
            m_Body.isKinematic = true;
            m_Body.interpolation = RigidbodyInterpolation.None;
            SetCollidersEnabled(false);
            SetLayerRecursively(transform, k_IgnoreRaycastLayer);
            transform.SetParent(player.HoldPoint, false);
            transform.localPosition = new Vector3(0f, -m_OuterSize.y * 0.5f, 0f);
            transform.localRotation = Quaternion.identity;

            if (player.IsOwner && player.Interactor != null)
                player.Interactor.OnBoxAttached(this);
        }

        void Detach()
        {
            if (m_AttachedTo == null)
                return;
            var player = m_AttachedTo;
            m_AttachedTo = null;
            transform.SetParent(null, true);
            SetLayerRecursively(transform, m_DefaultLayer);
            SetCollidersEnabled(true);
            if (!IsServer)
            {
                m_Body.isKinematic = true;
            }
            if (player != null && player.Interactor != null)
                player.Interactor.OnBoxDetached(this);
        }

        /// <summary>True if the box fits at this bottom-center position without hitting anything.</summary>
        public bool IsSpaceFree(Vector3 bottomCenter, Quaternion rotation)
        {
            var center = bottomCenter + rotation * new Vector3(0f, m_OuterSize.y * 0.5f + 0.01f, 0f);
            var halfExtents = m_OuterSize * 0.5f - new Vector3(0.01f, 0.01f, 0.01f);
            return !Physics.CheckBox(center, halfExtents, rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        void SetCollidersEnabled(bool enabled)
        {
            foreach (var c in m_Colliders)
            {
                if (c != null)
                    c.enabled = enabled;
            }
        }

        static void SetLayerRecursively(Transform root, int layer)
        {
            root.gameObject.layer = layer;
            for (var i = 0; i < root.childCount; i++)
                SetLayerRecursively(root.GetChild(i), layer);
        }
    }
}
