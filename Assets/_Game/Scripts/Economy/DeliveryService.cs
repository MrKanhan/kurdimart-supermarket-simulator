using System.Collections.Generic;
using KurdiMart.Audio;
using KurdiMart.Inventory;
using Unity.Netcode;
using UnityEngine;

namespace KurdiMart.Economy
{
    /// <summary>
    /// Host only: ordered boxes arrive after a short wait and are stacked in the delivery area
    /// outside the store door. Phase 5 adds the delivery truck.
    /// </summary>
    public sealed class DeliveryService : MonoBehaviour
    {
        [Tooltip("Bottom-left corner of the drop zone; boxes are placed along +x and +z of this transform.")]
        [SerializeField] Transform m_DropArea;
        [SerializeField] Vector2 m_AreaSize = new Vector2(3f, 1.6f);
        [SerializeField] float m_DeliverySeconds = 12f;
        [SerializeField] int m_MaxStack = 3;

        sealed class Pending
        {
            public ProductDefinition Product;
            public int Boxes;
            public float ArriveAt;
        }

        readonly List<Pending> m_Pending = new List<Pending>();

        public int PendingBoxes
        {
            get
            {
                var total = 0;
                foreach (var pending in m_Pending)
                    total += pending.Boxes;
                return total;
            }
        }

        public void ServerSchedule(ProductDefinition product, int boxes)
        {
            m_Pending.Add(new Pending { Product = product, Boxes = boxes, ArriveAt = Time.time + m_DeliverySeconds });
        }

        void Update()
        {
            if (m_Pending.Count == 0 || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
                return;
            for (var i = m_Pending.Count - 1; i >= 0; i--)
            {
                var pending = m_Pending[i];
                if (Time.time < pending.ArriveAt)
                    continue;
                m_Pending.RemoveAt(i);
                ServerSpawnNow(pending.Product, pending.Boxes);
                StoreState.Instance?.ServerPlaySound(SoundId.TruckHorn, transform.position);
                StoreState.Instance?.ServerAddBoxesReceived(pending.Boxes);
                StoreState.Instance?.ServerBroadcast("msg.delivery_arrived", pending.Boxes);
            }
        }

        public void ServerSpawnNow(ProductDefinition product, int boxes)
        {
            for (var i = 0; i < boxes; i++)
            {
                var size = product.BoxPrefab != null ? GetOuterSize(product) : new Vector3(0.4f, 0.3f, 0.3f);
                var position = FindFreeSpot(size, out var rotation);
                ServerSpawnBox(product, position, rotation, product.UnitsPerBox, false);
            }
        }

        public ProductBox ServerSpawnBox(ProductDefinition product, Vector3 position, Quaternion rotation, int count, bool open)
        {
            if (product.BoxPrefab == null)
                return null;
            var box = Instantiate(product.BoxPrefab, position, rotation);
            box.NetworkObject.Spawn(true);
            box.ServerInitialize(count, open);
            // Make the new collider visible to the next FindFreeSpot in this same frame.
            Physics.SyncTransforms();
            return box;
        }

        static Vector3 GetOuterSize(ProductDefinition product) => product.BoxPrefab.OuterSize;

        /// <summary>Next free spot in the drop zone, stacking boxes when the floor is full.</summary>
        Vector3 FindFreeSpot(Vector3 size, out Quaternion rotation)
        {
            rotation = m_DropArea.rotation;
            var step = new Vector2(size.x + 0.08f, size.z + 0.08f);
            var columns = Mathf.Max(1, Mathf.FloorToInt(m_AreaSize.x / step.x));
            var rows = Mathf.Max(1, Mathf.FloorToInt(m_AreaSize.y / step.y));

            for (var layer = 0; layer < m_MaxStack; layer++)
            {
                for (var row = 0; row < rows; row++)
                {
                    for (var column = 0; column < columns; column++)
                    {
                        var local = new Vector3((column + 0.5f) * step.x, 0f, (row + 0.5f) * step.y);
                        var bottom = m_DropArea.TransformPoint(local) + Vector3.up * (0.02f + layer * (size.y + 0.03f));
                        var center = bottom + Vector3.up * (size.y * 0.5f);
                        if (layer > 0 && !Physics.Raycast(center, Vector3.down, size.y, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                            continue;
                        if (!Physics.CheckBox(center, size * 0.5f - Vector3.one * 0.02f, rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                            return bottom;
                    }
                }
            }
            // Everything is full: drop it from above the zone and let physics sort it out.
            return m_DropArea.TransformPoint(new Vector3(m_AreaSize.x * 0.5f, 1.2f, m_AreaSize.y * 0.5f));
        }
    }
}
