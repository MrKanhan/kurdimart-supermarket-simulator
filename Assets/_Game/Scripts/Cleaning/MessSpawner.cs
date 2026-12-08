using KurdiMart.Customers;
using KurdiMart.Economy;
using KurdiMart.Progression;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace KurdiMart.Cleaning
{
    /// <summary>
    /// Host only: while the store is open, customers drop trash and spill things. Each mess on the
    /// floor costs a little rating every minute, and more if it is still there at closing time.
    /// </summary>
    public sealed class MessSpawner : MonoBehaviour
    {
        [SerializeField] Mess m_Prefab;
        [Tooltip("Real seconds between messes while the store is open (random in this range).")]
        [SerializeField] Vector2 m_IntervalSeconds = new Vector2(40f, 90f);
        [SerializeField] int m_MaxMesses = 6;
        [Tooltip("Store floor in this object's space (x/z min and max): the main room.")]
        [SerializeField] Rect m_StoreArea = new Rect(-7f, 3f, 14f, 10f);
        [Tooltip("The back hall's floor (used once the back hall is built).")]
        [SerializeField] Rect m_HallArea = new Rect(-7f, 14.6f, 14f, 4f);
        [SerializeField] string m_HallUpgrade = "back_hall";
        [Tooltip("Rating lost per mess per minute while the store is open.")]
        [SerializeField] float m_PenaltyPerMinute = 0.008f;
        [Tooltip("Rating lost per mess still on the floor when the day ends.")]
        [SerializeField] float m_PenaltyAtClose = 0.04f;

        float m_Timer = 30f;
        float m_PenaltyTimer = 60f;

        static bool IsServer => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

        void Update()
        {
            var store = StoreState.Instance;
            if (!IsServer || store == null || store.Phase != StorePhase.Open)
                return;

            m_PenaltyTimer -= Time.deltaTime;
            if (m_PenaltyTimer <= 0f)
            {
                m_PenaltyTimer = 60f;
                if (Mess.All.Count > 0)
                    store.ServerAddReputation(-m_PenaltyPerMinute * Mess.All.Count);
            }

            m_Timer -= Time.deltaTime;
            if (m_Timer > 0f)
                return;
            // Busier stores get dirty faster.
            var busy = Mathf.Clamp01(Customer.ActiveCount / 6f);
            m_Timer = Random.Range(m_IntervalSeconds.x, m_IntervalSeconds.y) * Mathf.Lerp(1.2f, 0.6f, busy);
            if (Mess.All.Count < m_MaxMesses)
                TrySpawn();
        }

        void TrySpawn()
        {
            if (m_Prefab == null)
                return;
            for (var attempt = 0; attempt < 8; attempt++)
            {
                if (!TryPickSpot(out var position))
                    continue;
                // The rotation is set before spawning: spawning sends it to every device once.
                var mess = Instantiate(m_Prefab, position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                mess.NetworkObject.Spawn(true);
                mess.ServerSetup(Random.value < 0.5f ? MessKind.Spill : MessKind.Trash);
                return;
            }
        }

        bool TryPickSpot(out Vector3 position)
        {
            position = default;
            Vector3 candidate;
            // Usually where a customer is walking; otherwise anywhere on the floor.
            var customers = Customer.All;
            if (customers.Count > 0 && Random.value < 0.6f)
            {
                var customer = customers[Random.Range(0, customers.Count)];
                candidate = customer.transform.position + new Vector3(Random.Range(-0.8f, 0.8f), 0f, Random.Range(-0.8f, 0.8f));
                if (!InsideStore(candidate))
                    return false;
            }
            else
            {
                var useHall = StoreUpgrades.Instance != null && StoreUpgrades.Instance.HasUpgrade(m_HallUpgrade) && Random.value < 0.3f;
                var area = useHall ? m_HallArea : m_StoreArea;
                candidate = transform.TransformPoint(new Vector3(Random.Range(area.xMin, area.xMax), 0.5f, Random.Range(area.yMin, area.yMax)));
            }

            if (!NavMesh.SamplePosition(candidate, out var hit, 0.8f, NavMesh.AllAreas))
                return false;
            foreach (var other in Mess.All)
            {
                if (other != null && (other.transform.position - hit.position).sqrMagnitude < 1.2f * 1.2f)
                    return false;
            }
            position = hit.position + Vector3.up * 0.005f;
            return true;
        }

        bool InsideStore(Vector3 world)
        {
            var local = transform.InverseTransformPoint(world);
            var point = new Vector2(local.x, local.z);
            var hall = StoreUpgrades.Instance != null && StoreUpgrades.Instance.HasUpgrade(m_HallUpgrade);
            return m_StoreArea.Contains(point) || (hall && m_HallArea.Contains(point));
        }

        /// <summary>Host, end of day: messes left on the floor cost rating.</summary>
        public void ServerDayEnded()
        {
            var store = StoreState.Instance;
            if (!IsServer || store == null || Mess.All.Count == 0)
                return;
            store.ServerAddReputation(-m_PenaltyAtClose * Mess.All.Count);
            store.ServerBroadcast("msg.messes_left", Mess.All.Count);
        }
    }
}
