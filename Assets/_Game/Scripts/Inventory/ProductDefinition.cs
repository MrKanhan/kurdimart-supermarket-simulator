using KurdiMart.Localization;
using UnityEngine;

namespace KurdiMart.Inventory
{
    public enum ProductCategory
    {
        Drinks,
        Groceries,
        Snacks,
        Dairy,
        Frozen,
        Household
    }

    /// <summary>One product the store can sell. Prices are whole Iraqi Dinar (IQD).</summary>
    [CreateAssetMenu(menuName = "KurdiMart/Product", fileName = "Product")]
    public sealed class ProductDefinition : ScriptableObject
    {
        [SerializeField] string m_ProductId;
        [Tooltip("Key in the UI localization table, e.g. product.water")]
        [SerializeField] string m_NameKey;
        [SerializeField] ProductCategory m_Category;
        [Tooltip("What customers expect to pay (IQD). Used in Phase 2 for price reactions.")]
        [SerializeField] long m_MarketPrice;
        [Tooltip("What the store pays the supplier per unit (IQD).")]
        [SerializeField] long m_UnitCost;
        [Tooltip("Bounding size of one unit in meters (x = width, y = height, z = depth).")]
        [SerializeField] Vector3 m_Size = new Vector3(0.1f, 0.2f, 0.1f);
        [Tooltip("Can units be stacked on top of each other on a shelf?")]
        [SerializeField] bool m_Stackable;
        [Tooltip("Visual of one unit. Pivot at the bottom center, no colliders.")]
        [SerializeField] GameObject m_Prefab;
        [SerializeField] ProductBox m_BoxPrefab;
        [SerializeField] Color m_LabelColor = Color.white;

        public string ProductId => m_ProductId;
        public string NameKey => m_NameKey;
        public ProductCategory Category => m_Category;
        public long MarketPrice => m_MarketPrice;
        public long UnitCost => m_UnitCost;
        public Vector3 Size => m_Size;
        public bool Stackable => m_Stackable;
        public GameObject Prefab => m_Prefab;
        public ProductBox BoxPrefab => m_BoxPrefab;
        public Color LabelColor => m_LabelColor;

        public string DisplayName => Loc.Get(m_NameKey);
    }
}
