using System;
using System.Collections.Generic;
using KurdiMart.Audio;
using KurdiMart.Economy;
using KurdiMart.Localization;
using KurdiMart.Save;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace KurdiMart.Progression
{
    /// <summary>
    /// Daily and weekly tasks with money and XP rewards. The host picks new daily tasks every
    /// morning and new weekly tasks every 7 days, counts progress from the game systems
    /// (TaskBoard.Report), pays the reward when a task is done and keeps a log of finished tasks.
    /// In co-op any player can give a task to one player; everyone's work still counts toward it.
    /// </summary>
    public sealed class TaskBoard : NetworkBehaviour
    {
        const int k_DailyCount = 3;
        const int k_WeeklyCount = 2;
        const int k_LogSize = 30;

        [SerializeField] ProgressionCatalog m_Catalog;

        NetworkList<TaskState> m_Tasks;
        NetworkList<TaskLogEntry> m_Log;
        readonly NetworkVariable<int> m_Week = new NetworkVariable<int>();
        int m_TasksDay;
        int m_TasksWeek = -1;

        public static TaskBoard Instance { get; private set; }

        /// <summary>Raised on every device when tasks or progress change.</summary>
        public static event Action Changed;

        public int Version { get; private set; }
        public int Count => m_Tasks != null ? m_Tasks.Count : 0;
        public int LogCount => m_Log != null ? m_Log.Count : 0;
        public int Week => m_Week.Value;

        public TaskState Get(int index) => m_Tasks[index];
        public TaskLogEntry GetLog(int index) => m_Log[index];
        public TaskDefinition Definition(int taskIndex) => m_Catalog != null ? m_Catalog.GetTask(taskIndex) : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
            Changed = null;
        }

        void Awake()
        {
            ProgressionCatalog.Register(m_Catalog);
            m_Tasks = new NetworkList<TaskState>();
            m_Log = new NetworkList<TaskLogEntry>();
        }

        public override void OnNetworkSpawn()
        {
            Instance = this;
            m_Tasks.OnListChanged += OnTasksChanged;
            m_Log.OnListChanged += OnLogChanged;
            if (IsServer)
                NetworkManager.OnClientDisconnectCallback += ServerOnClientLeft;
            RaiseChanged();
        }

        public override void OnNetworkDespawn()
        {
            m_Tasks.OnListChanged -= OnTasksChanged;
            m_Log.OnListChanged -= OnLogChanged;
            if (NetworkManager != null)
                NetworkManager.OnClientDisconnectCallback -= ServerOnClientLeft;
            if (Instance == this)
                Instance = null;
        }

        void OnTasksChanged(NetworkListEvent<TaskState> change) => RaiseChanged();

        void OnLogChanged(NetworkListEvent<TaskLogEntry> change) => RaiseChanged();

        void RaiseChanged()
        {
            Version++;
            Changed?.Invoke();
        }

        // ---------- co-op assignment ----------

        /// <summary>Gives task <paramref name="index"/> to a player, or to nobody when <paramref name="assigned"/> is false.</summary>
        public void RequestAssign(int index, ulong clientId, bool assigned) => AssignRpc(index, clientId, assigned);

        [Rpc(SendTo.Server)]
        void AssignRpc(int index, ulong clientId, bool assigned, RpcParams rpcParams = default)
        {
            if (index < 0 || index >= m_Tasks.Count)
                return;
            if (assigned && !NetworkManager.ConnectedClients.ContainsKey(clientId))
                return;
            var state = m_Tasks[index];
            if (state.Done)
                return;
            state.Assigned = assigned;
            state.Assignee = assigned ? clientId : 0;
            m_Tasks[index] = state;
            var sender = rpcParams.Receive.SenderClientId;
            if (assigned && clientId != sender)
            {
                var by = Net.NetworkPlayer.Find(sender);
                AssignedNoticeRpc(state.Task, new FixedString32Bytes(by != null ? by.DisplayName : string.Empty),
                    RpcTarget.Single(clientId, RpcTargetUse.Temp));
            }
        }

        [Rpc(SendTo.SpecifiedInParams)]
        void AssignedNoticeRpc(int taskIndex, FixedString32Bytes by, RpcParams rpcParams)
        {
            var task = Definition(taskIndex);
            if (task != null)
                StoreState.ShowNotice(Loc.Format("tasks.assigned_to_you", task.Title, by.ToString()));
        }

        /// <summary>Host: a player left, so their tasks are free again.</summary>
        void ServerOnClientLeft(ulong clientId)
        {
            if (!IsServer)
                return;
            for (var i = 0; i < m_Tasks.Count; i++)
            {
                var state = m_Tasks[i];
                if (!state.Assigned || state.Assignee != clientId)
                    continue;
                state.Assigned = false;
                state.Assignee = 0;
                m_Tasks[i] = state;
            }
        }

        // ---------- progress (host) ----------

        /// <summary>Host: something happened that tasks count (safe to call when there is no board).</summary>
        public static void Report(TaskType type, long amount)
        {
            var board = Instance;
            if (board != null && board.IsServer && amount > 0)
                board.ServerReport(type, amount);
        }

        void ServerReport(TaskType type, long amount)
        {
            for (var i = 0; i < m_Tasks.Count; i++)
            {
                var state = m_Tasks[i];
                var task = Definition(state.Task);
                if (state.Done || task == null || task.Type != type)
                    continue;
                var progress = type == TaskType.ProfitDay
                    ? (amount >= task.Target ? task.Target : state.Progress)
                    : Math.Min(task.Target, state.Progress + amount);
                if (progress == state.Progress)
                    continue;
                state.Progress = progress;
                state.Done = progress >= task.Target;
                m_Tasks[i] = state;
                if (state.Done)
                    Complete(state.Task, task);
            }
        }

        void Complete(int taskIndex, TaskDefinition task)
        {
            var store = StoreState.Instance;
            store?.ServerAddReward(task.RewardMoney, task.RewardXp);
            m_Log.Insert(0, new TaskLogEntry { Task = taskIndex, Day = store != null ? store.Day : 0 });
            while (m_Log.Count > k_LogSize)
                m_Log.RemoveAt(m_Log.Count - 1);
            TaskDoneRpc(taskIndex);
        }

        [Rpc(SendTo.Everyone)]
        void TaskDoneRpc(int taskIndex)
        {
            var task = Definition(taskIndex);
            GameAudio.Play(SoundId.TaskComplete);
            if (task != null)
                StoreState.ShowNotice(Loc.Format("msg.task_done", task.Title, task.RewardText));
        }

        /// <summary>Host, end of day: counts the finished day and its profit.</summary>
        public void ServerOnDayEnded(DayStats stats)
        {
            if (!IsServer)
                return;
            ServerReport(TaskType.FinishDays, 1);
            if (stats.Profit > 0)
                ServerReport(TaskType.ProfitDay, stats.Profit);
        }

        // ---------- picking tasks (host) ----------

        /// <summary>Host: new daily tasks each day and new weekly tasks every 7 days.</summary>
        public void ServerEnsureTasks(int day)
        {
            if (!IsServer || m_Catalog == null)
                return;
            var week = Mathf.Max(0, day - 1) / 7;
            if (m_TasksWeek != week)
            {
                m_TasksWeek = week;
                m_Week.Value = week + 1;
                Roll(TaskPeriod.Weekly, k_WeeklyCount, 7919 * (week + 1));
            }
            if (m_TasksDay != day)
            {
                m_TasksDay = day;
                Roll(TaskPeriod.Daily, k_DailyCount, 104729 * day);
            }
        }

        void Roll(TaskPeriod period, int count, int seed)
        {
            for (var i = m_Tasks.Count - 1; i >= 0; i--)
            {
                var task = Definition(m_Tasks[i].Task);
                if (task == null || task.Period == period)
                    m_Tasks.RemoveAt(i);
            }

            var store = StoreState.Instance;
            var level = store != null ? store.Level : 1;
            var upgrades = StoreUpgrades.Instance;
            var pool = new List<int>();
            for (var i = 0; i < m_Catalog.Tasks.Count; i++)
            {
                var task = m_Catalog.Tasks[i];
                if (task == null || task.Period != period || task.MinLevel > level)
                    continue;
                if (!string.IsNullOrEmpty(task.RequiresUpgrade) && (upgrades == null || !upgrades.HasUpgrade(task.RequiresUpgrade)))
                    continue;
                pool.Add(i);
            }

            // Different kinds of work each day; harder versions replace easier ones at higher levels.
            var random = new System.Random(seed ^ (store != null ? store.StoreSeed : 0));
            var types = new HashSet<TaskType>();
            while (pool.Count > 0 && count > 0)
            {
                var pick = pool[random.Next(pool.Count)];
                pool.Remove(pick);
                var task = m_Catalog.Tasks[pick];
                if (!types.Add(task.Type))
                    continue;
                m_Tasks.Add(new TaskState { Task = pick });
                count--;
            }
        }

        // ---------- save / load (host) ----------

        public void ServerResetForNewStore(int day)
        {
            if (!IsServer)
                return;
            m_Tasks.Clear();
            m_Log.Clear();
            m_TasksDay = 0;
            m_TasksWeek = -1;
            ServerEnsureTasks(day);
        }

        public void ServerRead(StoreSaveData data, int day)
        {
            if (!IsServer || m_Catalog == null)
                return;
            m_Tasks.Clear();
            m_Log.Clear();
            m_TasksDay = data.TasksDay;
            m_TasksWeek = data.TasksDay > 0 ? data.TasksWeek : -1;
            m_Week.Value = Mathf.Max(1, m_TasksWeek + 1);
            foreach (var entry in data.Tasks)
            {
                var index = m_Catalog.IndexOfTask(entry.Id);
                var task = m_Catalog.GetTask(index);
                if (task != null)
                    m_Tasks.Add(new TaskState { Task = index, Progress = Math.Min(entry.Progress, task.Target), Done = entry.Done });
            }
            foreach (var entry in data.TaskLog)
            {
                var index = m_Catalog.IndexOfTask(entry.Id);
                if (index >= 0 && m_Log.Count < k_LogSize)
                    m_Log.Add(new TaskLogEntry { Task = index, Day = entry.Day });
            }
            ServerEnsureTasks(day);
        }

        public void ServerWrite(StoreSaveData data)
        {
            data.TasksDay = m_TasksDay;
            data.TasksWeek = m_TasksWeek;
            data.Tasks.Clear();
            foreach (var state in m_Tasks)
            {
                var task = Definition(state.Task);
                if (task != null)
                    data.Tasks.Add(new StoreSaveData.TaskEntry { Id = task.Id, Progress = state.Progress, Done = state.Done });
            }
            data.TaskLog.Clear();
            foreach (var entry in m_Log)
            {
                var task = Definition(entry.Task);
                if (task != null)
                    data.TaskLog.Add(new StoreSaveData.TaskLogEntry { Id = task.Id, Day = entry.Day });
            }
        }
    }
}
