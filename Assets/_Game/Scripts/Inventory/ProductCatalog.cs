using System.Collections.Generic;
using UnityEngine;

namespace KurdiMart.Inventory
{
    /// <summary>
    /// Every product in the game, in a fixed order. Products travel over the network as their
    /// index in this list, so every player must run the same build.
    /// </summary>
    [CreateAssetMenu(menuName = "KurdiMart/Product Catalog", fileName = "ProductCatalog")]
    public sealed class ProductCatalog : ScriptableObject
    {
        [SerializeField] ProductDefinition[] m_Products;

        static ProductCatalog s_Current;
        static readonly Dictionary<ProductDefinition, int> s_IndexByProduct = new Dictionary<ProductDefinition, int>();
        static readonly Dictionary<string, ProductDefinition> s_ById = new Dictionary<string, ProductDefinition>();

        public static ProductCatalog Current => s_Current;
        public IReadOnlyList<ProductDefinition> Products => m_Products;
        public int Count => m_Products != null ? m_Products.Length : 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Current = null;
            s_IndexByProduct.Clear();
            s_ById.Clear();
        }

        /// <summary>Called by the objects that reference the catalog (network root, store) when they wake up.</summary>
        public static void Register(ProductCatalog catalog)
        {
            if (catalog == null || (catalog == s_Current && s_IndexByProduct.Count == catalog.Count))
                return;
            s_Current = catalog;
            s_IndexByProduct.Clear();
            s_ById.Clear();
            for (var i = 0; i < catalog.Count; i++)
            {
                var product = catalog.m_Products[i];
                if (product == null)
                    continue;
                s_IndexByProduct[product] = i;
                if (!string.IsNullOrEmpty(product.ProductId))
                    s_ById[product.ProductId] = product;
            }
        }

        public static ProductDefinition Get(int index)
        {
            var catalog = s_Current;
            if (catalog == null || catalog.m_Products == null || index < 0 || index >= catalog.m_Products.Length)
                return null;
            return catalog.m_Products[index];
        }

        public static int IndexOf(ProductDefinition product)
        {
            var catalog = s_Current;
            if (catalog == null || catalog.m_Products == null || product == null)
                return -1;
            return s_IndexByProduct.TryGetValue(product, out var index) ? index : System.Array.IndexOf(catalog.m_Products, product);
        }

        public static ProductDefinition Find(string productId)
        {
            if (s_Current == null || string.IsNullOrEmpty(productId))
                return null;
            return s_ById.TryGetValue(productId, out var product) ? product : null;
        }
    }
}
