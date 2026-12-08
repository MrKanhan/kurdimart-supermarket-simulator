using System;
using System.Collections.Generic;
using UnityEngine;

namespace KurdiMart.Progression
{
    /// <summary>
    /// A part of the store that appears when an upgrade is bought (extra shelves, fridges, the back
    /// hall), or disappears then (the wall that closes the back hall's doorway). Hidden parts keep
    /// their GameObjects and NetworkObjects; only renderers, colliders and lights are switched off,
    /// so in-scene network objects stay spawned and the NavMesh ignores them.
    /// </summary>
    public sealed class Buildable : MonoBehaviour
    {
        [Tooltip("UpgradeDefinition id, e.g. aisle_b.")]
        [SerializeField] string m_UpgradeId;
        [Tooltip("On: shown once the upgrade is bought. Off: shown until then (doorway blockers).")]
        [SerializeField] bool m_ShowWhenBuilt = true;

        static readonly List<Buildable> s_All = new List<Buildable>();

        Renderer[] m_Renderers;
        Collider[] m_Colliders;
        Light[] m_Lights;
        bool m_Visible = true;

        public string UpgradeId => m_UpgradeId;

        /// <summary>False while the part is hidden (its shelves cannot be used).</summary>
        public bool IsVisible => m_Visible;

        public static IReadOnlyList<Buildable> All => s_All;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_All.Clear();

        void Awake()
        {
            m_Renderers = GetComponentsInChildren<Renderer>(true);
            m_Colliders = GetComponentsInChildren<Collider>(true);
            m_Lights = GetComponentsInChildren<Light>(true);
            if (!s_All.Contains(this))
                s_All.Add(this);
        }

        void OnDestroy() => s_All.Remove(this);

        public void Apply(bool built)
        {
            var visible = built == m_ShowWhenBuilt;
            if (m_Renderers == null)
                Awake();
            if (visible == m_Visible)
                return;
            m_Visible = visible;
            foreach (var r in m_Renderers)
            {
                if (r != null)
                    r.enabled = visible;
            }
            foreach (var c in m_Colliders)
            {
                if (c != null)
                    c.enabled = visible;
            }
            foreach (var l in m_Lights)
            {
                if (l != null)
                    l.enabled = visible;
            }
        }

        /// <summary>Shows or hides every buildable part for the owned upgrades.</summary>
        public static void ApplyAll(Func<string, bool> isBuilt)
        {
            foreach (var buildable in s_All)
            {
                if (buildable != null)
                    buildable.Apply(isBuilt(buildable.m_UpgradeId));
            }
            Physics.SyncTransforms();
        }

        /// <summary>The buildable part an object belongs to, or null when it is always there.</summary>
        public static Buildable Owning(Component component) =>
            component != null ? component.GetComponentInParent<Buildable>(true) : null;
    }
}
