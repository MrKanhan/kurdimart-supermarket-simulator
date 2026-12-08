using System;
using System.Collections.Generic;
using UnityEngine;

namespace KurdiMart.World
{
    [Serializable]
    public sealed class WorldDefinition
    {
        [Tooltip("1-based world number.")]
        public int Id;
        [Tooltip("Key in the UI localization table, e.g. world.1")]
        public string NameKey;
        public Color Accent = Color.white;
    }

    /// <summary>
    /// The list of online worlds. Each world is one city map with a fixed number of supermarket plots.
    /// Phase 6 connects these to real online sessions.
    /// </summary>
    [CreateAssetMenu(menuName = "KurdiMart/World Catalog", fileName = "WorldCatalog")]
    public sealed class WorldCatalog : ScriptableObject
    {
        [SerializeField] List<WorldDefinition> m_Worlds = new List<WorldDefinition>();
        [SerializeField, Min(1)] int m_SupermarketsPerWorld = 10;

        public IReadOnlyList<WorldDefinition> Worlds => m_Worlds;
        public int SupermarketsPerWorld => m_SupermarketsPerWorld;

        public WorldDefinition Find(int id)
        {
            foreach (var world in m_Worlds)
            {
                if (world.Id == id)
                    return world;
            }
            return m_Worlds.Count > 0 ? m_Worlds[0] : null;
        }
    }
}
