using KurdiMart.Inventory;
using UnityEngine;

namespace KurdiMart.Shelves
{
    /// <summary>A shelf unit made of several sections (4 boards x 2 sections in Phase 1).</summary>
    public sealed class Shelf : MonoBehaviour
    {
        [SerializeField] ShelfSection[] m_Sections;

        public ShelfSection[] Sections => m_Sections;

        public int CountOf(ProductDefinition product)
        {
            var total = 0;
            foreach (var section in m_Sections)
            {
                if (section != null && section.Product == product)
                    total += section.Count;
            }
            return total;
        }
    }
}
