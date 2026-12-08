using System;
using System.Collections.Generic;
using KurdiMart.Customers;
using UnityEngine;

namespace KurdiMart.Dialogue
{
    public readonly struct ChatLine
    {
        public readonly ulong NpcId;
        public readonly bool FromNpc;
        public readonly string Speaker;
        public readonly string Text;
        public readonly CustomerEmotion Emotion;
        public readonly bool Ai;
        public readonly float Time;
        /// <summary>"en", "ar" or "ckb": the language the text is written in (used for the voice).</summary>
        public readonly string Language;

        public ChatLine(ulong npcId, bool fromNpc, string speaker, string text, CustomerEmotion emotion, bool ai, string language = null)
        {
            Language = string.IsNullOrEmpty(language) ? LanguageDetector.Detect(text, Localization.Loc.CurrentCode) : language;
            NpcId = npcId;
            FromNpc = fromNpc;
            Speaker = speaker;
            Text = text;
            Emotion = emotion;
            Ai = ai;
            Time = UnityEngine.Time.unscaledTime;
        }
    }

    /// <summary>
    /// Every NPC conversation line seen on this device (all players see all NPC chat). The chat
    /// panel shows one NPC's lines; the HUD feed shows the latest lines of everyone.
    /// </summary>
    public static class NpcChatLog
    {
        const int k_MaxPerNpc = 40;

        static readonly Dictionary<ulong, List<ChatLine>> s_Lines = new Dictionary<ulong, List<ChatLine>>();
        static readonly HashSet<ulong> s_Thinking = new HashSet<ulong>();
        static readonly List<ChatLine> s_Empty = new List<ChatLine>();

        public static event Action<ChatLine> LineAdded;
        public static event Action<ulong, bool> ThinkingChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Lines.Clear();
            s_Thinking.Clear();
            LineAdded = null;
            ThinkingChanged = null;
        }

        public static IReadOnlyList<ChatLine> For(ulong npcId) =>
            s_Lines.TryGetValue(npcId, out var lines) ? lines : s_Empty;

        public static void Add(ChatLine line)
        {
            if (string.IsNullOrWhiteSpace(line.Text))
                return;
            if (!s_Lines.TryGetValue(line.NpcId, out var lines))
                s_Lines[line.NpcId] = lines = new List<ChatLine>();
            lines.Add(line);
            if (lines.Count > k_MaxPerNpc)
                lines.RemoveAt(0);
            LineAdded?.Invoke(line);
        }

        public static bool IsThinking(ulong npcId) => s_Thinking.Contains(npcId);

        public static void SetThinking(ulong npcId, bool thinking)
        {
            var changed = thinking ? s_Thinking.Add(npcId) : s_Thinking.Remove(npcId);
            if (changed)
                ThinkingChanged?.Invoke(npcId, thinking);
        }

        public static void Forget(ulong npcId)
        {
            s_Lines.Remove(npcId);
            SetThinking(npcId, false);
        }
    }
}
