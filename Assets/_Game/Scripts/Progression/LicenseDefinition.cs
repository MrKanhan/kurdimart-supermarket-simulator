using KurdiMart.Inventory;
using KurdiMart.Localization;
using UnityEngine;

namespace KurdiMart.Progression
{
    /// <summary>
    /// A license to sell one product category. Starter licenses are owned from day one; the others
    /// are bought on the office computer once the store reaches the required level.
    /// </summary>
    [CreateAssetMenu(menuName = "KurdiMart/License", fileName = "License")]
    public sealed class LicenseDefinition : ScriptableObject
    {
        [SerializeField] ProductCategory m_Category;
        [SerializeField] bool m_Starter;
        [SerializeField] int m_RequiredLevel = 1;
        [Tooltip("Price in IQD.")]
        [SerializeField] long m_Price;

        public ProductCategory Category => m_Category;
        public bool Starter => m_Starter;
        public int RequiredLevel => m_RequiredLevel;
        public long Price => m_Price;

        public string NameKey => "category." + m_Category.ToString().ToLowerInvariant();
        public string DisplayName => Loc.Get(NameKey);
    }
}
