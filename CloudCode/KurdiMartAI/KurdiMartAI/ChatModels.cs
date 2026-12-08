namespace KurdiMartAI;

/// <summary>One earlier line of the conversation (only the last 6 are used).</summary>
public class ChatMessage
{
    /// <summary>"player" or "npc".</summary>
    public string Role { get; set; } = "player";
    public string Text { get; set; } = "";
}

/// <summary>
/// What the game sends. It holds only facts about the NPC and the situation: the system prompt and
/// the safety rules are added here on the server, so a modified client cannot change them.
/// </summary>
public class ChatRequest
{
    // The NPC
    public string NpcName { get; set; } = "";
    public string Gender { get; set; } = "male";
    public int Age { get; set; } = 35;
    public string Role { get; set; } = "customer";
    public string Personality { get; set; } = "";
    public string HumorStyle { get; set; } = "";
    public string Mood { get; set; } = "neutral";
    public long Budget { get; set; }

    // The situation
    public string Event { get; set; } = "chat";
    public string Product { get; set; } = "";
    public long Price { get; set; }
    public long MarketPrice { get; set; }
    public long Amount { get; set; }
    public string Currency { get; set; } = "IQD";

    // The player and the settings
    public string PlayerName { get; set; } = "";
    public string PlayerMessage { get; set; } = "";
    public string Language { get; set; } = "en";
    public int RoastLevel { get; set; } = 1;
    public bool ProfanityFilter { get; set; } = true;
    public List<ChatMessage> History { get; set; } = new();
}

/// <summary>What the game gets back. Ok = false means "use a pre-written line".</summary>
public class ChatResponse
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

    public static ChatResponse Fail(string error) => new() { Ok = false, Error = error };

    public ChatResponse Copy() => (ChatResponse)MemberwiseClone();
}

/// <summary>Cheap health check for the game's "AI online" indicator. Uses no tokens.</summary>
public class AiStatus
{
    public bool HasKey { get; set; }
    public int FreeModels { get; set; }
    public List<string> Models { get; set; } = new();
}
