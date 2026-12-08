using System.Collections.Generic;
using KurdiMart.Inventory;
using UnityEngine;

namespace KurdiMart.Shelves
{
    public enum ShelfAcceptResult
    {
        Ok,
        Full,
        OtherProduct,
        DoesNotFit
    }

    /// <summary>
    /// One slot area on a shelf board that holds a single product type.
    /// The transform sits on the board's top surface; local +z points to the aisle (front).
    /// Its trigger collider is what the player aims at to place or take products.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class ShelfSection : MonoBehaviour
    {
        const float k_Gap = 0.008f;

        [Tooltip("Usable volume in meters: x = width, y = height to the next board, z = depth.")]
        [SerializeField] Vector3 m_Size = new Vector3(0.94f, 0.4f, 0.46f);
        [Tooltip("Maximum rows from front to back (keeps object counts reasonable).")]
        [SerializeField] int m_MaxRows = 4;
        [Tooltip("Maximum stacked layers for stackable products.")]
        [SerializeField] int m_MaxLayers = 2;

        readonly List<GameObject> m_Items = new List<GameObject>();
        ProductDefinition m_Product;

        public ProductDefinition Product => m_Product;
        public int Count => m_Items.Count;
        public Vector3 Size => m_Size;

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

        public int CapacityFor(ProductDefinition product)
        {
            var grid = GridFor(product);
            return grid.x * grid.y * grid.z;
        }

        public ShelfAcceptResult CanAccept(ProductDefinition product)
        {
            if (product == null)
                return ShelfAcceptResult.DoesNotFit;
            if (m_Product != null && m_Product != product)
                return ShelfAcceptResult.OtherProduct;
            var capacity = CapacityFor(product);
            if (capacity == 0)
                return ShelfAcceptResult.DoesNotFit;
            return Count < capacity ? ShelfAcceptResult.Ok : ShelfAcceptResult.Full;
        }

        public bool TryAdd(ProductDefinition product)
        {
            if (CanAccept(product) != ShelfAcceptResult.Ok || product.Prefab == null)
                return false;

            m_Product = product;
            var item = Instantiate(product.Prefab, transform);
            item.transform.localPosition = SlotPosition(product, Count);
            item.transform.localRotation = Quaternion.identity;
            m_Items.Add(item);
            return true;
        }

        public bool TryRemove(out ProductDefinition product)
        {
            product = m_Product;
            if (Count == 0)
                return false;

            var last = m_Items[m_Items.Count - 1];
            m_Items.RemoveAt(m_Items.Count - 1);
            Destroy(last);
            if (Count == 0)
                m_Product = null;
            return true;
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
