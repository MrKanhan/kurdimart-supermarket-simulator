using System.Collections.Generic;
using KurdiMart.Customers;
using KurdiMart.Progression;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace KurdiMart.Staff
{
    /// <summary>
    /// Host only: keeps one worker in the store for every hired job (StoreUpgrades) and removes
    /// the worker when the job is ended. Workers come in through the front door.
    /// </summary>
    public sealed class StaffManager : MonoBehaviour
    {
        [SerializeField] StaffMember m_Prefab;
        [SerializeField] CustomerSpawner m_Customers;
        [Tooltip("Where idle workers wait: restocker, cleaner (the cashier waits at the register).")]
        [SerializeField] Transform[] m_IdlePoints;

        readonly Dictionary<StaffRole, StaffMember> m_Active = new Dictionary<StaffRole, StaffMember>();
        System.Random m_Random;

        static bool IsServer => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

        public Vector3 IdlePoint(StaffRole role)
        {
            var index = role == StaffRole.Cleaner ? 1 : 0;
            if (m_IdlePoints != null && index < m_IdlePoints.Length && m_IdlePoints[index] != null)
                return m_IdlePoints[index].position;
            return m_Customers != null ? m_Customers.EntranceInside.position : transform.position;
        }

        /// <summary>Host: spawns workers for new hires and sends away the ones whose job ended.</summary>
        public void ServerSync()
        {
            var upgrades = StoreUpgrades.Instance;
            if (!IsServer || upgrades == null || m_Prefab == null)
                return;
            m_Random ??= new System.Random();
            foreach (StaffRole role in System.Enum.GetValues(typeof(StaffRole)))
            {
                var hired = upgrades.IsHired(role);
                m_Active.TryGetValue(role, out var member);
                if (member != null && !member.IsSpawned)
                    member = null;

                if (hired && member == null)
                    m_Active[role] = Spawn(role);
                else if (!hired && member != null)
                {
                    member.NetworkObject.Despawn();
                    m_Active.Remove(role);
                }
            }
        }

        StaffMember Spawn(StaffRole role)
        {
            var start = m_Customers != null ? m_Customers.EntranceInside.position : transform.position;
            if (NavMesh.SamplePosition(start, out var hit, 3f, NavMesh.AllAreas))
                start = hit.position;
            var member = Instantiate(m_Prefab, start, Quaternion.identity);
            member.NetworkObject.Spawn(true);
            member.ServerStart(this, role, m_Random.Next(1, int.MaxValue));
            return member;
        }
    }
}
