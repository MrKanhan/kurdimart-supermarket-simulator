using KurdiMart.Economy;
using KurdiMart.Localization;
using UnityEngine;

namespace KurdiMart.Progression
{
    /// <summary>A daily or weekly task with a target and a reward (money and XP).</summary>
    [CreateAssetMenu(menuName = "KurdiMart/Task", fileName = "Task")]
    public sealed class TaskDefinition : ScriptableObject
    {
        [Tooltip("Stable id used by saves, e.g. daily_serve_10.")]
        [SerializeField] string m_Id;
        [SerializeField] TaskType m_Type;
        [SerializeField] TaskPeriod m_Period;
        [Tooltip("Customers, items, IQD, ... depending on the type.")]
        [SerializeField] long m_Target = 10;
        [SerializeField] long m_RewardMoney;
        [SerializeField] int m_RewardXp;
        [Tooltip("The task is only offered from this store level on.")]
        [SerializeField] int m_MinLevel = 1;
        [Tooltip("Only offered when this upgrade is owned (empty = always).")]
        [SerializeField] string m_RequiresUpgrade;

        public string Id => m_Id;
        public TaskType Type => m_Type;
        public TaskPeriod Period => m_Period;
        public long Target => m_Target;
        public long RewardMoney => m_RewardMoney;
        public int RewardXp => m_RewardXp;
        public int MinLevel => m_MinLevel;
        public string RequiresUpgrade => m_RequiresUpgrade;

        /// <summary>Money targets are shown as money, counts as plain numbers.</summary>
        public bool IsMoney => m_Type == TaskType.EarnRevenue || m_Type == TaskType.ProfitDay;

        public string FormatAmount(long amount) => IsMoney ? Money.Format(amount) : amount.ToString();

        /// <summary>"Serve 10 customers" in the current language.</summary>
        public string Title => Loc.Format("task." + m_Type.ToString().ToLowerInvariant(), FormatAmount(m_Target));

        public string RewardText => m_RewardMoney > 0
            ? Loc.Format("task.reward", Money.Format(m_RewardMoney), m_RewardXp)
            : Loc.Format("task.reward_xp", m_RewardXp);
    }
}
