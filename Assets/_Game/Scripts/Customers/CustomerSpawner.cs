using KurdiMart.Economy;
using Unity.AI.Navigation;
using Unity.Netcode;
using UnityEngine;

namespace KurdiMart.Customers
{
    /// <summary>
    /// Host only: bakes the walkable area around the store and sends customers in while the store
    /// is open. Better reputation and busy hours (lunch, evening) bring more customers.
    /// </summary>
    public sealed class CustomerSpawner : NetworkBehaviour
    {
        [SerializeField] Customer m_CustomerPrefab;
        [SerializeField] NavMeshSurface m_Surface;
        [SerializeField] Transform[] m_SpawnPoints;
        [SerializeField] Transform[] m_ExitPoints;
        [SerializeField] Transform m_EntranceOutside;
        [SerializeField] Transform m_EntranceInside;
        [Tooltip("Seconds between customers at 3 stars, off-peak.")]
        [SerializeField] float m_BaseInterval = 22f;
        [SerializeField] int m_MaxCustomers = 8;

        float m_Timer = 3f;
        System.Random m_Random;

        public Transform EntranceOutside => m_EntranceOutside;
        public Transform EntranceInside => m_EntranceInside;

        public override void OnNetworkSpawn()
        {
            if (!IsServer)
                return;
            m_Random = new System.Random();
            // Only the host moves customers, so only the host needs a NavMesh.
            if (m_Surface != null)
                m_Surface.BuildNavMesh();
        }

        /// <summary>
        /// Host: new fixtures or rooms were built. Updates the NavMesh in place, so customers and
        /// staff keep walking while it is rebaked.
        /// </summary>
        public void ServerRebuildNavMesh()
        {
            if (!IsServer || m_Surface == null)
                return;
            Physics.SyncTransforms();
            if (m_Surface.navMeshData != null)
                m_Surface.UpdateNavMesh(m_Surface.navMeshData);
            else
                m_Surface.BuildNavMesh();
        }

        public Transform PickExit(System.Random random) =>
            m_ExitPoints != null && m_ExitPoints.Length > 0 ? m_ExitPoints[random.Next(m_ExitPoints.Length)] : m_EntranceOutside;

        void Update()
        {
            if (!IsServer || m_Random == null)
                return;
            var store = StoreState.Instance;
            if (store == null || store.Phase != StorePhase.Open)
                return;

            m_Timer -= Time.deltaTime;
            if (m_Timer > 0f)
                return;
            m_Timer = NextInterval(store);

            if (Customer.ActiveCount < m_MaxCustomers)
                Spawn();
        }

        float NextInterval(StoreState store)
        {
            // 1 star: about twice as long between customers; 5 stars: about half.
            var reputationFactor = Mathf.Lerp(2f, 0.5f, store.Reputation / 5f);
            var hour = store.Minute / 60;
            var rush = (hour >= 12 && hour < 14) || (hour >= 18 && hour < 21) ? 0.65f : 1f;
            var jitter = 0.7f + (float)m_Random.NextDouble() * 0.6f;
            return m_BaseInterval * reputationFactor * rush * jitter;
        }

        void Spawn()
        {
            if (m_SpawnPoints == null || m_SpawnPoints.Length == 0 || m_CustomerPrefab == null)
                return;
            var point = m_SpawnPoints[m_Random.Next(m_SpawnPoints.Length)];
            var customer = Instantiate(m_CustomerPrefab, point.position, point.rotation);
            customer.NetworkObject.Spawn(true);
            customer.ServerStart(this, m_Random.Next(1, int.MaxValue));
        }
    }
}
