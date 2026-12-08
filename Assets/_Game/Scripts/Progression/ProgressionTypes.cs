using System;
using Unity.Netcode;

namespace KurdiMart.Progression
{
    /// <summary>What a task counts. The host reports progress from the systems that cause it.</summary>
    public enum TaskType
    {
        ServeCustomers,
        SellItems,
        EarnRevenue,
        StockItems,
        ReceiveBoxes,
        CleanMesses,
        HomeDeliveries,
        HappyCustomers,
        FinishDays,
        /// <summary>End one day with at least this much profit (progress jumps to the target).</summary>
        ProfitDay
    }

    public enum TaskPeriod
    {
        Daily,
        Weekly
    }

    /// <summary>Staff the owner can hire on the office computer. Each costs a daily wage.</summary>
    public enum StaffRole
    {
        Cashier,
        Restocker,
        Cleaner
    }

    /// <summary>One active task on the board (index into the progression catalog's task list).</summary>
    public struct TaskState : INetworkSerializeByMemcpy, IEquatable<TaskState>
    {
        public int Task;
        public long Progress;
        public bool Done;
        /// <summary>Co-op: the task was given to one player (<see cref="Assignee"/> = their client id).</summary>
        public bool Assigned;
        public ulong Assignee;

        public bool Equals(TaskState other) =>
            Task == other.Task && Progress == other.Progress && Done == other.Done && Assigned == other.Assigned && Assignee == other.Assignee;
        public override bool Equals(object obj) => obj is TaskState other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Task, Progress, Done, Assigned, Assignee);
    }

    /// <summary>A finished task in the log.</summary>
    public struct TaskLogEntry : INetworkSerializeByMemcpy, IEquatable<TaskLogEntry>
    {
        public int Task;
        public int Day;

        public bool Equals(TaskLogEntry other) => Task == other.Task && Day == other.Day;
        public override bool Equals(object obj) => obj is TaskLogEntry other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Task, Day);
    }
}
