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
        Household,
        Bakery,
        Electronics,
        Digital
    }

    /// <summary>Which store fixture a product must be placed in.</summary>
    public enum ProductFixture
    {
        Shelf,
        Fridge,
        Freezer
    }

    /// <summary>
    /// One product the store can sell. Prices are whole Iraqi Dinar (IQD), in steps of 250
    /// (the smallest banknote). Brands are fictional: no real logos or brand names.
    /// </summary>
    [CreateAssetMenu(menuName = "KurdiMart/Product", fileName = "Product")]
    public sealed class ProductDefinition : ScriptableObject
    {
        [SerializeField] string m_ProductId;
        [Tooltip("Key in the UI localization table, e.g. product.water")]
        [SerializeField] string m_NameKey;
        [Tooltip("Fictional brand printed on the label (same in every language).")]
        [SerializeField] string m_Brand;
        [SerializeField] ProductCategory m_Category;
        [SerializeField] ProductFixture m_Fixture;
        [Tooltip("Store level needed to buy the license for this product (Phase 5). 1 = available from the start.")]
        [SerializeField] int m_RequiredLevel = 1;
        [Tooltip("What customers expect to pay (IQD).")]
        [SerializeField] long m_MarketPrice;
        [Tooltip("What the store pays the supplier per unit (IQD).")]
        [SerializeField] long m_UnitCost;
        [Tooltip("How popular the product is with customers (relative weight).")]
        [SerializeField] float m_Popularity = 1f;
        [Tooltip("Bounding size of one unit in meters (x = width, y = height, z = depth).")]
        [SerializeField] Vector3 m_Size = new Vector3(0.1f, 0.2f, 0.1f);
        [Tooltip("Can units be stacked on top of each other on a shelf?")]
        [SerializeField] bool m_Stackable;
        [Tooltip("Visual of one unit. Pivot at the bottom center, no colliders.")]
        [SerializeField] GameObject m_Prefab;
        [SerializeField] ProductBox m_BoxPrefab;
        [SerializeField] int m_UnitsPerBox = 12;
        [SerializeField] Color m_LabelColor = Color.white;

        public string ProductId => m_ProductId;
        public string NameKey => m_NameKey;
        public string Brand => m_Brand;
        public ProductCategory Category => m_Category;
        public ProductFixture Fixture => m_Fixture;
        public int RequiredLevel => m_RequiredLevel;
        public long MarketPrice => m_MarketPrice;
        public long UnitCost => m_UnitCost;
        public float Popularity => m_Popularity;
        public Vector3 Size => m_Size;
        public bool Stackable => m_Stackable;
        public GameObject Prefab => m_Prefab;
        public ProductBox BoxPrefab => m_BoxPrefab;
        public int UnitsPerBox => m_UnitsPerBox;
        public long BoxCost => m_UnitCost * m_UnitsPerBox;
        public Color LabelColor => m_LabelColor;

        /// <summary>Index in the ProductCatalog; used to send products over the network.</summary>
        public int CatalogIndex => ProductCatalog.IndexOf(this);

        public string DisplayName => Loc.Get(m_NameKey);
    }
}
