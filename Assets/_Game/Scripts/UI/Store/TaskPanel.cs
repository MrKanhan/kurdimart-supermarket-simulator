using System;
using KurdiMart.Economy;
using KurdiMart.Localization;
using KurdiMart.Net;
using KurdiMart.Progression;
using UnityEngine;
using UnityEngine.UIElements;

namespace KurdiMart.UI.Store
{
    /// <summary>
    /// The task board (Tab): today's tasks, this week's tasks and the log of finished tasks.
    /// With more than one player in the store each open task has a button that gives it to a player.
    /// </summary>
    public sealed class TaskPanel : HudPanel
    {
        enum Tab
        {
            Daily,
            Weekly,
            Log
        }

        readonly VisualElement m_Tabs;
        readonly ScrollView m_List;
        readonly Label m_Subtitle;
        readonly (Button button, Tab tab)[] m_TabButtons = new (Button, Tab)[3];
        Tab m_Tab = Tab.Daily;
        int m_Signature = int.MinValue;
        int m_LanguageVersion;

        public TaskPanel(VisualElement root, Action<VisualElement> applyFonts) : base(root, applyFonts)
        {
            if (root == null)
                return;
            m_Tabs = Q<VisualElement>("taskTabs");
            m_List = Q<ScrollView>("taskList");
            m_Subtitle = Q<Label>("taskSubtitle");
            Q<Button>("taskClose").clicked += Close;
            var i = 0;
            foreach (Tab tab in Enum.GetValues(typeof(Tab)))
            {
                var target = tab;
                var button = new Button(() => ShowTab(target));
                button.AddToClassList("km-button");
                button.AddToClassList("order-tab");
                button.AddToClassList(UIFontSettings.BoldClass);
                m_Tabs.Add(button);
                m_TabButtons[i++] = (button, tab);
            }
        }

        public void Open()
        {
            if (Root == null)
                return;
            Show();
            RefreshTexts();
        }

        void ShowTab(Tab tab)
        {
            m_Tab = tab;
            m_Signature = int.MinValue;
            Tick();
        }

        public override void Tick()
        {
            var board = TaskBoard.Instance;
            var signature = HashCode.Combine(m_Tab, board != null ? board.Version : 0, m_LanguageVersion, PlayersSignature());
            if (signature == m_Signature)
                return;
            m_Signature = signature;
            Rebuild(board);
        }

        public override void RefreshTexts()
        {
            if (!IsOpen)
                return;
            m_LanguageVersion++;
            foreach (var (button, tab) in m_TabButtons)
                button.text = Loc.Get("tasks.tab_" + tab.ToString().ToLowerInvariant());
            ApplyFonts?.Invoke(m_Tabs);
            Tick();
        }

        void Rebuild(TaskBoard board)
        {
            foreach (var (button, tab) in m_TabButtons)
                button.EnableInClassList("order-tab--active", tab == m_Tab);
            m_List.Clear();
            var store = StoreState.Instance;
            if (m_Subtitle != null && store != null)
            {
                m_Subtitle.text = m_Tab == Tab.Weekly && board != null
                    ? Loc.Format("tasks.week", board.Week)
                    : Loc.Format("tasks.day", store.Day);
            }
            if (board == null)
                return;

            var any = false;
            if (m_Tab == Tab.Log)
            {
                for (var i = 0; i < board.LogCount; i++)
                {
                    var entry = board.GetLog(i);
                    var task = board.Definition(entry.Task);
                    if (task == null)
                        continue;
                    any = true;
                    AddRow(task, task.Target, true, Loc.Format("tasks.done_on_day", entry.Day));
                }
            }
            else
            {
                var period = m_Tab == Tab.Weekly ? TaskPeriod.Weekly : TaskPeriod.Daily;
                for (var i = 0; i < board.Count; i++)
                {
                    var state = board.Get(i);
                    var task = board.Definition(state.Task);
                    if (task == null || task.Period != period)
                        continue;
                    any = true;
                    AddRow(task, state.Progress, state.Done, null, i, state);
                }
            }

            if (!any)
            {
                var empty = new Label(Loc.Get(m_Tab == Tab.Log ? "tasks.log_empty" : "tasks.none"));
                empty.AddToClassList("panel-advice");
                m_List.Add(empty);
            }
            ApplyFonts?.Invoke(m_List);
        }

        static int PlayersSignature()
        {
            var hash = 17;
            foreach (var player in NetworkPlayer.All)
            {
                if (player != null)
                    hash = HashCode.Combine(hash, player.OwnerClientId, player.DisplayName);
            }
            return hash;
        }

        /// <summary>The players in the store, in join order.</summary>
        static System.Collections.Generic.List<NetworkPlayer> SortedPlayers()
        {
            var players = new System.Collections.Generic.List<NetworkPlayer>();
            foreach (var player in NetworkPlayer.All)
            {
                if (player != null && player.IsSpawned)
                    players.Add(player);
            }
            players.Sort((a, b) => a.OwnerClientId.CompareTo(b.OwnerClientId));
            return players;
        }

        /// <summary>Name of the player a task was given to ("" when nobody or they left).</summary>
        public static string AssigneeName(TaskState state)
        {
            if (!state.Assigned)
                return string.Empty;
            var player = NetworkPlayer.Find(state.Assignee);
            return player != null ? player.DisplayName : string.Empty;
        }

        /// <summary>Nobody → first player → second player … → nobody.</summary>
        static void CycleAssignee(TaskBoard board, int index)
        {
            if (board == null || index < 0 || index >= board.Count)
                return;
            var state = board.Get(index);
            var players = SortedPlayers();
            if (players.Count == 0)
                return;
            var next = 0;
            if (state.Assigned)
            {
                next = players.FindIndex(p => p.OwnerClientId == state.Assignee) + 1;
                if (next >= players.Count)
                {
                    board.RequestAssign(index, 0, false);
                    return;
                }
            }
            board.RequestAssign(index, players[next].OwnerClientId, true);
        }

        void AddRow(TaskDefinition task, long progress, bool done, string note, int boardIndex = -1, TaskState state = default)
        {
            var row = new VisualElement();
            row.AddToClassList("task-row");
            row.EnableInClassList("task-row--done", done);

            var top = new VisualElement();
            top.AddToClassList("task-row__top");
            var title = new Label(task.Title);
            title.AddToClassList("task-row__title");
            title.AddToClassList(UIFontSettings.BoldClass);
            var status = new Label(done ? Loc.Get("tasks.done") : $"{task.FormatAmount(progress)} / {task.FormatAmount(task.Target)}");
            status.AddToClassList("task-row__status");
            status.AddToClassList(UIFontSettings.BoldClass);
            top.Add(title);
            top.Add(status);
            row.Add(top);

            var bar = new VisualElement();
            bar.AddToClassList("task-bar");
            var fill = new VisualElement();
            fill.AddToClassList("task-bar__fill");
            var share = task.Target > 0 ? Mathf.Clamp01(progress / (float)task.Target) : 1f;
            fill.style.width = Length.Percent(share * 100f);
            bar.Add(fill);
            row.Add(bar);

            var bottom = new VisualElement();
            bottom.AddToClassList("task-row__bottom");
            var reward = new Label(note ?? task.RewardText);
            reward.AddToClassList("task-row__reward");
            bottom.Add(reward);

            // Co-op: give the task to a player (shown to everyone, the player gets a message).
            if (boardIndex >= 0 && !done && NetworkPlayer.All.Count > 1)
            {
                var name = AssigneeName(state);
                var mine = state.Assigned && NetworkPlayer.Local != null && state.Assignee == NetworkPlayer.Local.OwnerClientId;
                var index = boardIndex;
                var assign = new Button(() => CycleAssignee(TaskBoard.Instance, index))
                {
                    text = string.IsNullOrEmpty(name) ? Loc.Get("tasks.assign") : Loc.Format(mine ? "tasks.assigned_me" : "tasks.assigned", name)
                };
                assign.AddToClassList("km-button");
                assign.AddToClassList("task-row__assign");
                assign.EnableInClassList("task-row__assign--set", state.Assigned);
                assign.EnableInClassList("task-row__assign--mine", mine);
                bottom.Add(assign);
            }
            row.Add(bottom);
            m_List.Add(row);
        }
    }
}
