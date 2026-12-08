using System.Collections.Generic;
using KurdiMart.Core;
using UnityEngine;

namespace KurdiMart.Dialogue
{
    /// <summary>
    /// Host-side budget for AI requests. Every NPC line asks the AI while it is up (the owner wants
    /// AI replies, not pre-written text). The only limit is OpenRouter's ~20 free requests per
    /// minute per key: talking to an NPC always wins, small flavor lines yield when the store is
    /// busy. Pre-written lines are used only when the AI is down or the minute budget is full.
    /// </summary>
    public static class NpcDialogueService
    {
        const int k_MaxConcurrent = 4;
        const int k_MaxPerMinute = 17;
        const int k_MinorPerMinute = 12;

        static int s_Active;
        static readonly Queue<float> s_Recent = new Queue<float>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Active = 0;
            s_Recent.Clear();
        }

        public enum Priority
        {
            /// <summary>The player talked to the NPC: always ask the AI.</summary>
            Conversation,
            /// <summary>Strong reactions (overcharging, short change, robbery): ask the AI if possible.</summary>
            Important,
            /// <summary>Flavor lines: ask only when the budget is mostly free.</summary>
            Minor
        }

        /// <summary>Reserves one AI request, or returns false (use a pre-written line).</summary>
        public static bool TryReserve(Priority priority)
        {
            if (!AiChatClient.Available)
                return false;
            var now = Time.unscaledTime;
            while (s_Recent.Count > 0 && now - s_Recent.Peek() > 60f)
                s_Recent.Dequeue();

            switch (priority)
            {
                case Priority.Conversation:
                    if (s_Active >= k_MaxConcurrent + 2 || s_Recent.Count >= k_MaxPerMinute + 3)
                        return false;
                    break;
                case Priority.Important:
                    if (s_Active >= k_MaxConcurrent || s_Recent.Count >= k_MaxPerMinute)
                        return false;
                    break;
                default:
                    if (s_Active >= 2 || s_Recent.Count >= k_MinorPerMinute)
                        return false;
                    break;
            }
            s_Active++;
            s_Recent.Enqueue(now);
            return true;
        }

        public static void Release() => s_Active = Mathf.Max(0, s_Active - 1);

        /// <summary>Builds the request facts. The server adds the prompt and the safety rules.</summary>
        public static AiChatRequest BuildRequest(NpcProfile profile, NpcEvent e, string language, string playerName,
            string playerMessage, string product, long price, long marketPrice, long amount, List<AiChatMessage> history)
        {
            var personality = profile != null ? profile.Personality : null;
            return new AiChatRequest
            {
                NpcName = profile != null && !string.IsNullOrEmpty(profile.Name.En) ? profile.Name.En : "Customer",
                Gender = profile != null && profile.Female ? "female" : "male",
                Age = profile != null ? profile.Age : 35,
                Role = "customer",
                Personality = personality != null ? personality.Description : "ordinary shopper",
                HumorStyle = personality != null ? personality.HumorStyle : "dry sarcasm",
                Mood = profile != null ? profile.MoodForPrompt : "neutral",
                Budget = profile != null ? profile.Budget : 50000,
                Event = e.Wire(),
                Product = product ?? string.Empty,
                Price = price,
                MarketPrice = marketPrice,
                Amount = amount,
                Currency = "IQD",
                PlayerName = playerName ?? string.Empty,
                PlayerMessage = playerMessage ?? string.Empty,
                Language = language,
                RoastLevel = (int)GameSettings.Roast,
                ProfanityFilter = GameSettings.ProfanityFilter,
                History = history != null ? new List<AiChatMessage>(history) : new List<AiChatMessage>()
            };
        }
    }
}
