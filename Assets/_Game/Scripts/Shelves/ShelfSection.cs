using System;
using System.Collections.Generic;
using KurdiMart.Audio;
using KurdiMart.Economy;
using KurdiMart.Inventory;
using KurdiMart.World;
using Unity.Netcode;
using UnityEngine;

namespace KurdiMart.Shelves
{
    public enum ShelfAcceptResult
    {
        Ok,
        Full,
        OtherProduct,
        DoesNotFit,
        WrongFixture
    }

    /// <summary>
    /// One slot area on a shelf board that holds a single product type.
    /// The transform sits on the board's top surface; local +z points to the aisle (front).
    /// Its trigger collider is what the player aims at to place or take products.
    /// The host owns the contents (product + count); every device builds the visuals from them.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class ShelfSection : NetworkBehaviour
    {
        const float k_Gap = 0.008f;

        [Tooltip("Usable volume in meters: x = width, y = height to the next board, z = depth.")]
        [SerializeField] Vector3 m_Size = new Vector3(0.94f, 0.4f, 0.46f);
        [Tooltip("Maximum rows from front to back (keeps object counts reasonable).")]
        [SerializeField] int m_MaxRows = 4;
        [Tooltip("Maximum stacked layers for stackable products.")]
        [SerializeField] int m_MaxLayers = 2;
        [SerializeField] ProductFixture m_Fixture = ProductFixture.Shelf;
        [Tooltip("Price tag on the shelf edge (text set in code).")]
        [SerializeField] WorldLabel m_PriceTag;

        static readonly List<ShelfSection> s_All = new List<ShelfSection>();

        readonly NetworkVariable<int> m_ProductIndex = new NetworkVariable<int>(-1);
        readonly NetworkVariable<int> m_Count = new NetworkVariable<int>();
        readonly List<GameObject> m_Items = new List<GameObject>();
        ProductDefinition m_VisualProduct;
        Progression.Buildable m_Buildable;
        bool m_BuildableChecked;

        /// <summary>False while the fixture is not bought yet (an upgrade the owner has not built).</summary>
        public bool IsAvailable
        {
            get
            {
                if (!m_BuildableChecked)
                {
                    m_Buildable = Progression.Buildable.Owning(this);
                    m_BuildableChecked = true;
                }
                return m_Buildable == null || m_Buildable.IsVisible;
            }
        }

        public static IReadOnlyList<ShelfSection> All => s_All;

        /// <summary>Raised on the host when a section's contents change (stock checks, tasks).</summary>
        public static event Action<ShelfSection> ContentsChanged;

        public ProductDefinition Product => ProductCatalog.Get(m_ProductIndex.Value);
        public int Count => m_Count.Value;
        public Vector3 Size => m_Size;
        public ProductFixture Fixture => m_Fixture;

        /// <summary>Stable name used by save files, e.g. "Shelf_Back1/Section0L".</summary>
        public string SaveKey => transform.parent != null ? transform.parent.name + "/" + name : name;

        /// <summary>Where a customer stands to take products from this section.</summary>
        public Vector3 StandPoint
        {
            get
            {
                var front = transform.TransformPoint(new Vector3(0f, 0f, m_Size.z * 0.5f + 0.55f));
                front.y = transform.root.position.y;
                return front;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_All.Clear();
            ContentsChanged = null;
        }

        void Reset() => SyncCollider();

        void OnValidate() => SyncCollider();

        void SyncCollider()
        {
            var box = GetComponent<BoxCollider>();
            if (box == null)
                return;
            box.isTrigger = true;
            box.size = m_Size;
            box.center = new Vector3(0f, m_Size.y * 0.5f, 0f);
        }

        public override void OnNetworkSpawn()
        {
            s_All.Add(this);
            m_ProductIndex.OnValueChanged += OnProductChanged;
            m_Count.OnValueChanged += OnCountChanged;
            StoreState.PricesChanged += RefreshPriceTag;
            RebuildVisuals();
        }

        public override void OnNetworkDespawn()
        {
            s_All.Remove(this);
            m_ProductIndex.OnValueChanged -= OnProductChanged;
            m_Count.OnValueChanged -= OnCountChanged;
            StoreState.PricesChanged -= RefreshPriceTag;
        }

        public override void OnDestroy()
        {
            s_All.Remove(this);
            StoreState.PricesChanged -= RefreshPriceTag;
            base.OnDestroy();
        }

        // ---------- rules ----------

        public int CapacityFor(ProductDefinition product)
        {
            var grid = GridFor(product);
            return grid.x * grid.y * grid.z;
        }

        public ShelfAcceptResult CanAccept(ProductDefinition product)
        {
            if (product == null || !IsAvailable)
                return ShelfAcceptResult.DoesNotFit;
            if (product.Fixture != m_Fixture)
                return ShelfAcceptResult.WrongFixture;
            var current = Product;
            if (current != null && Count > 0 && current != product)
                return ShelfAcceptResult.OtherProduct;
            var capacity = CapacityFor(product);
            if (capacity == 0)
                return ShelfAcceptResult.DoesNotFit;
            return Count < capacity ? ShelfAcceptResult.Ok : ShelfAcceptResult.Full;
        }

        // ---------- requests from players ----------

        /// <summary>Moves one unit from the caller's open box onto this section.</summary>
        public void RequestPlace() => PlaceRpc();

        /// <summary>Moves one unit from this section back into the caller's open box.</summary>
        public void RequestTake() => TakeRpc();

        [Rpc(SendTo.Server)]
        void PlaceRpc(RpcParams rpcParams = default)
        {
            var box = ProductBox.HeldBy(rpcParams.Receive.SenderClientId);
            if (box == null || !box.IsOpen || box.IsEmpty || CanAccept(box.Product) != ShelfAcceptResult.Ok)
                return;
            if (box.ServerTakeOne() && ServerAdd(box.Product, 1))
                Progression.TaskBoard.Report(Progression.TaskType.StockItems, 1);
        }

        [Rpc(SendTo.Server)]
        void TakeRpc(RpcParams rpcParams = default)
        {
            var box = ProductBox.HeldBy(rpcParams.Receive.SenderClientId);
            if (box == null || !box.IsOpen || box.IsFull || Count == 0 || box.Product != Product)
                return;
            if (ServerTryRemove(out var product) && !box.ServerPutOne(product))
                ServerAdd(product, 1);
        }

        // ---------- host-side contents ----------

        public bool ServerAdd(ProductDefinition product, int amount)
        {
            if (!IsServer || amount <= 0 || CanAccept(product) != ShelfAcceptResult.Ok)
                return false;
            var index = product.CatalogIndex;
            if (index < 0)
                return false;
            if (m_ProductIndex.Value != index)
                m_ProductIndex.Value = index;
            m_Count.Value = Mathf.Min(CapacityFor(product), m_Count.Value + amount);
            ContentsChanged?.Invoke(this);
            return true;
        }

        public bool ServerTryRemove(out ProductDefinition product)
        {
            product = Product;
            if (!IsServer || m_Count.Value <= 0)
                return false;
            m_Count.Value--;
            ContentsChanged?.Invoke(this);
            return true;
        }

        /// <summary>Loading a save: sets the contents directly.</summary>
        public void ServerSetContents(ProductDefinition product, int count)
        {
            if (!IsServer)
                return;
            var index = product != null ? product.CatalogIndex : -1;
            m_ProductIndex.Value = index;
            m_Count.Value = index < 0 ? 0 : Mathf.Clamp(count, 0, CapacityFor(product));
            ContentsChanged?.Invoke(this);
        }

        // ---------- visuals ----------

        void OnProductChanged(int previous, int current) => RebuildVisuals();

        void OnCountChanged(int previous, int current)
        {
            if (current > previous)
                GameAudio.Play(SoundId.ProductPlace, transform.position);
            else if (current < previous)
                Customers.Customer.NearestTo(transform.position, 2.2f)?.Look?.PlayTake();
            if (Product != m_VisualProduct)
            {
                RebuildVisuals();
                return;
            }
            while (m_Items.Count > current)
            {
                var last = m_Items[m_Items.Count - 1];
                m_Items.RemoveAt(m_Items.Count - 1);
                if (last != null)
                    Destroy(last);
            }
            while (m_Items.Count < current)
                SpawnItem(m_Items.Count);
            RefreshPriceTag();
        }

        void RebuildVisuals()
        {
            foreach (var item in m_Items)
            {
                if (item != null)
                    Destroy(item);
            }
            m_Items.Clear();
            m_VisualProduct = Product;
            var count = Count;
            for (var i = 0; i < count; i++)
                SpawnItem(i);
            RefreshPriceTag();
        }

        void SpawnItem(int index)
        {
            var product = m_VisualProduct;
            if (product == null || product.Prefab == null)
                return;
            var item = Instantiate(product.Prefab, transform);
            item.transform.localPosition = SlotPosition(product, index);
            item.transform.localRotation = Quaternion.identity;
            m_Items.Add(item);
        }

        void RefreshPriceTag()
        {
            if (m_PriceTag == null)
                return;
            var product = Product;
            if (product == null)
            {
                m_PriceTag.SetText(string.Empty);
                return;
            }
            var state = StoreState.Instance;
            var price = state != null ? state.GetPrice(product) : product.MarketPrice;
            m_PriceTag.SetText($"{product.DisplayName}\n{Money.Format(price)}");
        }

        /// <summary>Language changed: rebuild the tag text.</summary>
        public static void RefreshAllPriceTags()
        {
            foreach (var section in s_All)
                section.RefreshPriceTag();
        }

        Vector3Int GridFor(ProductDefinition product)
        {
            if (product == null)
                return Vector3Int.zero;

            var s = product.Size;
            var columns = Mathf.FloorToInt((m_Size.x + k_Gap) / (s.x + k_Gap));
            var rows = Mathf.Min(m_MaxRows, Mathf.FloorToInt((m_Size.z + k_Gap) / (s.z + k_Gap)));
            int layers;
            if (s.y > m_Size.y)
                layers = 0;
            else if (product.Stackable)
                layers = Mathf.Min(m_MaxLayers, Mathf.FloorToInt((m_Size.y + k_Gap) / (s.y + k_Gap)));
            else
                layers = 1;

            return new Vector3Int(Mathf.Max(0, columns), Mathf.Max(0, layers), Mathf.Max(0, rows));
        }

        // Fills the front row first (left to right), then rows further back, then the next layer up.
        Vector3 SlotPosition(ProductDefinition product, int index)
        {
            var grid = GridFor(product);
            var s = product.Size;
            var perLayer = Mathf.Max(1, grid.x * grid.z);
            var layer = index / perLayer;
            var rest = index % perLayer;
            var row = rest / Mathf.Max(1, grid.x);
            var column = rest % Mathf.Max(1, grid.x);

            var x = (column - (grid.x - 1) * 0.5f) * (s.x + k_Gap);
            var z = m_Size.z * 0.5f - s.z * 0.5f - row * (s.z + k_Gap);
            var y = layer * (s.y + k_Gap);
            return new Vector3(x, y, z);
        }
    }
}
