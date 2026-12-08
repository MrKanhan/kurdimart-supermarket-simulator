using KurdiMart.Localization;
using UnityEngine;

namespace KurdiMart.Progression
{
    /// <summary>
    /// Something the owner buys once on the office computer: new fixtures, the back hall, or a
    /// service such as home delivery. Fixtures that belong to an upgrade carry a Buildable with its id.
    /// </summary>
    [CreateAssetMenu(menuName = "KurdiMart/Store Upgrade", fileName = "Upgrade")]
    public sealed class UpgradeDefinition : ScriptableObject
    {
        [Tooltip("Stable id used by saves and Buildable components, e.g. aisle_b.")]
        [SerializeField] string m_Id;
        [SerializeField] int m_RequiredLevel = 1;
        [Tooltip("Price in IQD.")]
        [SerializeField] long m_Price;
        [Tooltip("Must be bought first (optional).")]
        [SerializeField] UpgradeDefinition m_Requires;
        [Tooltip("Stores saved before Phase 5 already had this (the original store layout).")]
        [SerializeField] bool m_OwnedByOldSaves;

        public string Id => m_Id;
        public int RequiredLevel => m_RequiredLevel;
        public long Price => m_Price;
        public UpgradeDefinition Requires => m_Requires;
        public bool OwnedByOldSaves => m_OwnedByOldSaves;

        public string NameKey => "upgrade." + m_Id;
        public string DisplayName => Loc.Get(NameKey);
        public string Description => Loc.Get(NameKey + ".desc");
    }
}
