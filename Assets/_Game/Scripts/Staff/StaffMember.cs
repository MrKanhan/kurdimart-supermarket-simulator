using System.Collections;
using System.Collections.Generic;
using KurdiMart.Checkout;
using KurdiMart.Cleaning;
using KurdiMart.Customers;
using KurdiMart.Inventory;
using KurdiMart.Progression;
using KurdiMart.Shelves;
using KurdiMart.World;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace KurdiMart.Staff
{
    /// <summary>
    /// A hired worker in the KurdiMart uniform. The host runs the work loop:
    /// the cashier serves the queue at the register, the restocker carries stock from delivery
    /// boxes to the shelves, the cleaner mops spills and picks up trash. Everyone sees the worker
    /// walk (NetworkTransform) with a name tag.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public sealed class StaffMember : NetworkBehaviour
    {
        const float k_WalkTimeout = 30f;
        const int k_ArmfulUnits = 6;

        static readonly Color s_Uniform = new Color(0.12f, 0.55f, 0.3f);
        static readonly Color s_Trousers = new Color(0.14f, 0.15f, 0.17f);

        [SerializeField] CustomerLook m_Look;
        [SerializeField] WorldLabel m_NameTag;
        [SerializeField] float m_ScanSeconds = 0.7f;
        [SerializeField] float m_PaySeconds = 1.6f;

        readonly NetworkVariable<StaffRole> m_Role = new NetworkVariable<StaffRole>();
        readonly NetworkVariable<int> m_Seed = new NetworkVariable<int>();

        NavMeshAgent m_Agent;
        StaffManager m_Manager;

        public StaffRole Role => m_Role.Value;

        void Awake()
        {
            m_Agent = GetComponent<NavMeshAgent>();
            m_Agent.enabled = false;
        }

        public override void OnNetworkSpawn()
        {
            m_Role.OnValueChanged += OnLookChanged;
            m_Seed.OnValueChanged += OnSeedChanged;
            ApplyLook();
        }

        public override void OnNetworkDespawn()
        {
            m_Role.OnValueChanged -= OnLookChanged;
            m_Seed.OnValueChanged -= OnSeedChanged;
        }

        void OnLookChanged(StaffRole previous, StaffRole current) => ApplyLook();

        void OnSeedChanged(int previous, int current) => ApplyLook();

        void ApplyLook()
        {
            if (m_Look != null)
                m_Look.ApplyUniform(m_Seed.Value, s_Uniform, s_Trousers);
            if (m_NameTag != null)
                m_NameTag.SetKey("staff." + m_Role.Value.ToString().ToLowerInvariant());
        }

        /// <summary>Host: called right after spawning.</summary>
        public void ServerStart(StaffManager manager, StaffRole role, int seed)
        {
            m_Manager = manager;
            m_Role.Value = role;
            m_Seed.Value = seed;
            ApplyLook();
            m_Agent.enabled = true;
            m_Agent.Warp(transform.position);
            switch (role)
            {
                case StaffRole.Cashier:
                    StartCoroutine(CashierLoop());
                    break;
                case StaffRole.Restocker:
                    StartCoroutine(RestockerLoop());
                    break;
                case StaffRole.Cleaner:
                    StartCoroutine(CleanerLoop());
                    break;
            }
        }

        // ---------- cashier ----------

        IEnumerator CashierLoop()
        {
            while (true)
            {
                var register = CashRegister.All.Count > 0 ? CashRegister.All[0] : null;
                if (register == null)
                {
                    yield return new WaitForSeconds(2f);
                    continue;
                }
                if (Vector3.Distance(transform.position, register.CashierPoint.position) > 0.6f)
                {
                    yield return WalkTo(register.CashierPoint.position);
                    transform.rotation = register.CashierPoint.rotation;
                }

                var stage = register.Stage;
                if (stage == CheckoutStage.Scanning)
                {
                    yield return new WaitForSeconds(m_ScanSeconds);
                    register.ServerStaffStep();
                }
                else if (stage == CheckoutStage.AwaitCash || stage == CheckoutStage.AwaitCard)
                {
                    // Counting change takes a moment.
                    yield return new WaitForSeconds(m_PaySeconds);
                    if (register.Stage == stage)
                        register.ServerStaffStep();
                }
                else
                {
                    yield return new WaitForSeconds(0.3f);
                }
            }
        }

        // ---------- restocker ----------

        IEnumerator RestockerLoop()
        {
            var carried = new List<ProductDefinition>();
            while (true)
            {
                if (!FindRestockJob(out var box, out var section))
                {
                    yield return WalkTo(m_Manager != null ? m_Manager.IdlePoint(Role) : transform.position);
                    yield return new WaitForSeconds(3f);
                    continue;
                }

                yield return WalkTo(Near(box.transform.position));
                if (box == null || !box.IsSpawned || box.IsHeld || box.IsEmpty)
                    continue;
                FaceTowards(box.transform.position);
                yield return new WaitForSeconds(0.6f);

                carried.Clear();
                while (carried.Count < k_ArmfulUnits && box != null && box.IsSpawned && !box.IsHeld && box.ServerTakeOne())
                    carried.Add(box.Product);
                if (carried.Count == 0)
                    continue;
                if (box != null && box.IsSpawned && box.IsEmpty && !box.IsHeld)
                    box.NetworkObject.Despawn();

                while (carried.Count > 0)
                {
                    var product = carried[0];
                    if (section == null || section.CanAccept(product) != ShelfAcceptResult.Ok)
                        section = FindSectionFor(product);
                    if (section == null)
                        break;
                    yield return WalkTo(section.StandPoint);
                    FaceTowards(section.transform.position);
                    while (carried.Count > 0 && section.CanAccept(product) == ShelfAcceptResult.Ok)
                    {
                        section.ServerAdd(product, 1);
                        carried.RemoveAt(0);
                        yield return new WaitForSeconds(0.3f);
                    }
                }

                // Nowhere left to put them: back into a delivery box of the same product, if there is one.
                foreach (var product in carried)
                {
                    foreach (var other in ProductBox.All)
                    {
                        if (other != null && other.IsSpawned && other.Product == product && !other.IsFull && other.ServerPutOne(product))
                            break;
                    }
                }
                carried.Clear();
            }
        }

        bool FindRestockJob(out ProductBox bestBox, out ShelfSection bestSection)
        {
            bestBox = null;
            bestSection = null;
            var bestDistance = float.MaxValue;
            foreach (var box in ProductBox.All)
            {
                if (box == null || !box.IsSpawned || box.IsHeld || box.IsEmpty || box.Product == null)
                    continue;
                var section = FindSectionFor(box.Product);
                if (section == null)
                    continue;
                var distance = (box.transform.position - transform.position).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestBox = box;
                    bestSection = section;
                }
            }
            return bestBox != null;
        }

        /// <summary>A shelf that already sells this product and has room, else an empty one that fits it.</summary>
        static ShelfSection FindSectionFor(ProductDefinition product)
        {
            ShelfSection empty = null;
            foreach (var section in ShelfSection.All)
            {
                if (section == null || section.CanAccept(product) != ShelfAcceptResult.Ok)
                    continue;
                if (section.Product == product && section.Count > 0)
                    return section;
                if (empty == null && section.Count == 0)
                    empty = section;
            }
            return empty;
        }

        // ---------- cleaner ----------

        IEnumerator CleanerLoop()
        {
            while (true)
            {
                var mess = NearestMess();
                if (mess == null)
                {
                    yield return WalkTo(m_Manager != null ? m_Manager.IdlePoint(Role) : transform.position);
                    yield return new WaitForSeconds(2.5f);
                    continue;
                }
                yield return WalkTo(Near(mess.transform.position));
                while (mess != null && mess.IsSpawned)
                {
                    FaceTowards(mess.transform.position);
                    yield return new WaitForSeconds(1.2f);
                    if (mess != null && mess.IsSpawned)
                        mess.ServerScrub(false);
                }
            }
        }

        Mess NearestMess()
        {
            Mess best = null;
            var bestDistance = float.MaxValue;
            foreach (var mess in Mess.All)
            {
                if (mess == null || !mess.IsSpawned)
                    continue;
                var distance = (mess.transform.position - transform.position).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = mess;
                }
            }
            return best;
        }

        // ---------- movement (host) ----------

        /// <summary>A walkable spot right next to an object lying on the floor.</summary>
        Vector3 Near(Vector3 target)
        {
            var away = transform.position - target;
            away.y = 0f;
            var spot = target + (away.sqrMagnitude > 0.01f ? away.normalized * 0.7f : Vector3.forward * 0.7f);
            return NavMesh.SamplePosition(spot, out var hit, 1.5f, NavMesh.AllAreas) ? hit.position : target;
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
                    if (NavMesh.SamplePosition(position, out var hit, 2f, NavMesh.AllAreas))
                        m_Agent.Warp(hit.position);
                    break;
                }
                yield return null;
            }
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
