using KurdiMart.Localization;
using UnityEngine;

namespace KurdiMart.Progression
{
    /// <summary>A job the owner can hire someone for. The wage is paid at the end of every day.</summary>
    [CreateAssetMenu(menuName = "KurdiMart/Staff", fileName = "Staff")]
    public sealed class StaffDefinition : ScriptableObject
    {
        [SerializeField] StaffRole m_Role;
        [SerializeField] int m_RequiredLevel = 1;
        [Tooltip("Paid at the end of every day (IQD).")]
        [SerializeField] long m_DailyWage;

        public StaffRole Role => m_Role;
        public int RequiredLevel => m_RequiredLevel;
        public long DailyWage => m_DailyWage;

        public string NameKey => "staff." + m_Role.ToString().ToLowerInvariant();
        public string DisplayName => Loc.Get(NameKey);
        public string Description => Loc.Get(NameKey + ".desc");
    }
}
