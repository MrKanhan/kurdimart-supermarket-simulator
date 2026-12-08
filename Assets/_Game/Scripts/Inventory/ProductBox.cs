using System.Collections;
using System.Collections.Generic;
using KurdiMart.Interaction;
using KurdiMart.Localization;
using KurdiMart.Player;
using UnityEngine;

namespace KurdiMart.Inventory
{
    /// <summary>
    /// A cardboard delivery box holding units of one product. The player picks it up,
    /// opens it (flaps swing open and the contents appear) and moves units to shelves.
    /// Pivot is the bottom center of the box.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class ProductBox : MonoBehaviour, IInteractable
    {
        const int k_IgnoreRaycastLayer = 2;
        const float k_FlapOpenAngle = 115f;
        const float k_FlapSeconds = 0.22f;
        const float k_Gap = 0.004f;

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

        readonly List<GameObject> m_ContentVisuals = new List<GameObject>();
        Rigidbody m_Body;
        Collider[] m_Colliders;
        int m_DefaultLayer;
        bool m_IsOpen;
        Coroutine m_FlapRoutine;

        public static IReadOnlyList<ProductBox> All => s_All;

        public ProductDefinition Product => m_Product;
        public int Count => m_Count;
        public int Capacity => m_Capacity;
        public bool IsOpen => m_IsOpen;
        public bool IsEmpty => m_Count <= 0;
        public bool IsFull => m_Count >= m_Capacity;
        public Vector3 OuterSize => m_OuterSize;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_All.Clear();

        void Awake()
        {
            m_Body = GetComponent<Rigidbody>();
            m_Colliders = GetComponentsInChildren<Collider>(true);
            m_DefaultLayer = gameObject.layer;
            m_Count = Mathf.Clamp(m_Count, 0, m_Capacity);
        }

        void OnEnable() => s_All.Add(this);

        void OnDisable() => s_All.Remove(this);

        // ---------- IInteractable ----------

        public bool CanInteract(PlayerInteractor interactor) => interactor.HeldBox == null;

        public string GetPrompt(PlayerInteractor interactor)
        {
            if (IsEmpty)
                return Loc.Get("prompt.pickup_empty_box");
            return Loc.Format("prompt.pickup_box", m_Product != null ? m_Product.DisplayName : "?", $"{m_Count}/{m_Capacity}");
        }

        public void Interact(PlayerInteractor interactor) => interactor.PickUp(this);

        // ---------- Contents ----------

        public void Fill(int count)
        {
            m_Count = Mathf.Clamp(count, 0, m_Capacity);
            RebuildContentVisuals();
        }

        public bool TryTakeOne(out ProductDefinition product)
        {
            product = m_Product;
            if (IsEmpty)
                return false;
            m_Count--;
            if (m_ContentVisuals.Count > m_Count)
            {
                var last = m_ContentVisuals[m_ContentVisuals.Count - 1];
                m_ContentVisuals.RemoveAt(m_ContentVisuals.Count - 1);
                Destroy(last);
            }
            return true;
        }

        public bool TryPutOne(ProductDefinition product)
        {
            if (product != m_Product || IsFull)
                return false;
            m_Count++;
            if (m_IsOpen)
                SpawnContentVisual(m_Count - 1);
            return true;
        }

        void RebuildContentVisuals()
        {
            foreach (var visual in m_ContentVisuals)
            {
                if (visual != null)
                    Destroy(visual);
            }
            m_ContentVisuals.Clear();

            if (!m_IsOpen)
                return;
            for (var i = 0; i < m_Count; i++)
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

        // ---------- Open / close ----------

        public void SetOpen(bool open)
        {
            if (m_IsOpen == open)
                return;
            m_IsOpen = open;
            RebuildContentVisuals();
            if (m_FlapRoutine != null)
                StopCoroutine(m_FlapRoutine);
            m_FlapRoutine = StartCoroutine(AnimateFlaps(open ? k_FlapOpenAngle : 0f));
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

        // ---------- Holding / placing ----------

        public void AttachTo(Transform holdPoint)
        {
            m_Body.isKinematic = true;
            m_Body.interpolation = RigidbodyInterpolation.None;
            SetCollidersEnabled(false);
            SetLayerRecursively(transform, k_IgnoreRaycastLayer);
            transform.SetParent(holdPoint, false);
            transform.localPosition = new Vector3(0f, -m_OuterSize.y * 0.5f, 0f);
            transform.localRotation = Quaternion.identity;
        }

        /// <summary>True if the box fits at this bottom-center position without hitting anything.</summary>
        public bool IsSpaceFree(Vector3 bottomCenter, Quaternion rotation)
        {
            var center = bottomCenter + rotation * new Vector3(0f, m_OuterSize.y * 0.5f + 0.01f, 0f);
            var halfExtents = m_OuterSize * 0.5f - new Vector3(0.01f, 0.01f, 0.01f);
            return !Physics.CheckBox(center, halfExtents, rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        public void PlaceAt(Vector3 bottomCenter, Quaternion rotation)
        {
            Release(bottomCenter, rotation);
            m_Body.linearVelocity = Vector3.zero;
            m_Body.angularVelocity = Vector3.zero;
        }

        public void Drop(Vector3 bottomCenter, Quaternion rotation, Vector3 velocity)
        {
            Release(bottomCenter, rotation);
            m_Body.linearVelocity = velocity;
        }

        void Release(Vector3 bottomCenter, Quaternion rotation)
        {
            transform.SetParent(null, true);
            transform.SetPositionAndRotation(bottomCenter, rotation);
            SetLayerRecursively(transform, m_DefaultLayer);
            SetCollidersEnabled(true);
            m_Body.isKinematic = false;
            m_Body.interpolation = RigidbodyInterpolation.Interpolate;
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
