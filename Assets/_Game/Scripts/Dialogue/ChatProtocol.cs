using System.Collections.Generic;

namespace KurdiMart.Dialogue
{
    // Mirrors CloudCode/KurdiMartAI/KurdiMartAI/ChatModels.cs (JSON field names must match).

    public sealed class AiChatMessage
    {
        public string Role { get; set; } = "player";
        public string Text { get; set; } = "";
    }

    public sealed class AiChatRequest
    {
        public string NpcName { get; set; } = "";
        public string Gender { get; set; } = "male";
        public int Age { get; set; } = 35;
        public string Role { get; set; } = "customer";
        public string Personality { get; set; } = "";
        public string HumorStyle { get; set; } = "";
        public string Mood { get; set; } = "neutral";
        public long Budget { get; set; }
        public string Event { get; set; } = "chat";
        public string Product { get; set; } = "";
        public long Price { get; set; }
        public long MarketPrice { get; set; }
        public long Amount { get; set; }
        public string Currency { get; set; } = "IQD";
        public string PlayerName { get; set; } = "";
        public string PlayerMessage { get; set; } = "";
        public string Language { get; set; } = "en";
        public int RoastLevel { get; set; } = 1;
        public bool ProfanityFilter { get; set; } = true;
        public List<AiChatMessage> History { get; set; } = new List<AiChatMessage>();
    }

    public sealed class AiChatResponse
    {
        public bool Ok { get; set; }
        public string Reply { get; set; } = "";
        public string Emotion { get; set; } = "neutral";
        public string Action { get; set; } = "none";
        public int ReputationDelta { get; set; }
        public string Language { get; set; } = "en";
        public string Model { get; set; } = "";
        public bool Cached { get; set; }
        public string Error { get; set; } = "";
    }

    public sealed class AiStatusResponse
    {
        public bool HasKey { get; set; }
        public int FreeModels { get; set; }
        public List<string> Models { get; set; } = new List<string>();
    }

    /// <summary>What an NPC does after an AI reply.</summary>
    public enum NpcAction : byte
    {
        None,
        Pay,
        Haggle,
        Complain,
        LeaveStore,
        Tip,
        CallSecurity
    }

    /// <summary>Situations the AI is asked about. The wire name is what the server expects.</summary>
    public enum NpcEvent : byte
    {
        Chat,
        Greeting,
        Overpriced,
        SlightlyExpensive,
        Cheap,
        NotFound,
        SoldOut,
        EmptyStore,
        ShortChange,
        ShortChangeAgain,
        TooMuchChange,
        SlowService,
        GaveUpWaiting,
        NoRegister,
        Shoved,
        RobberyAttempt,
        Insulted,
        GoodService,
        MehService
    }

    public static class NpcEventNames
    {
        static readonly string[] s_Names =
        {
            "chat", "greeting", "overpriced", "slightly_expensive", "cheap", "not_found", "sold_out", "empty_store",
            "short_change", "short_change_again", "too_much_change", "slow_service", "gave_up_waiting", "no_register",
            "shoved", "robbery_attempt", "insulted", "good_service", "meh_service"
        };

        public static string Wire(this NpcEvent e) => s_Names[(int)e];

        public static NpcAction ParseAction(string action)
        {
            switch (action)
            {
                case "pay": return NpcAction.Pay;
                case "haggle": return NpcAction.Haggle;
                case "complain": return NpcAction.Complain;
                case "leave_store": return NpcAction.LeaveStore;
                case "tip": return NpcAction.Tip;
                case "call_security": return NpcAction.CallSecurity;
                default: return NpcAction.None;
            }
        }
    }
}
