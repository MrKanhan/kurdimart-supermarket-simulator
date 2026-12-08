using System.Collections.Concurrent;

namespace KurdiMartAI;

/// <summary>
/// Per-player rate limit. It lives in the module's memory, so it is best effort: Cloud Code may run
/// several workers, and a restart resets it. It still stops one game from burning the free quota.
/// </summary>
public static class RateLimiter
{
    public const int PerMinute = 20;
    public const int PerDay = 800;

    static readonly ConcurrentDictionary<string, Queue<DateTime>> s_Calls = new();

    public static bool TryAcquire(string playerId, DateTime now)
    {
        var calls = s_Calls.GetOrAdd(playerId ?? "anonymous", _ => new Queue<DateTime>());
        lock (calls)
        {
            while (calls.Count > 0 && now - calls.Peek() > TimeSpan.FromDays(1))
                calls.Dequeue();
            if (calls.Count >= PerDay)
                return false;
            var lastMinute = calls.Count(t => now - t < TimeSpan.FromMinutes(1));
            if (lastMinute >= PerMinute)
                return false;
            calls.Enqueue(now);
            return true;
        }
    }

    internal static void Reset() => s_Calls.Clear();
}

/// <summary>
/// Caches replies to common, history-free situations (greetings, quick-chat buttons, a price
/// complaint about the same product and price). After a few different replies are stored for a
/// situation, the cache answers by itself most of the time, which saves free-tier requests.
/// </summary>
public static class ReplyCache
{
    public const int Variants = 5;
    public const double ServeChance = 0.35;
    static readonly TimeSpan s_Ttl = TimeSpan.FromHours(6);

    sealed class Entry
    {
        public readonly List<ChatResponse> Replies = new();
        public DateTime Created = DateTime.UtcNow;
    }

    static readonly ConcurrentDictionary<string, Entry> s_Entries = new();

    /// <summary>A key for requests that are worth caching, or null.</summary>
    public static string? KeyFor(ChatRequest r)
    {
        if (r.History.Count > 0 || r.PlayerMessage.Length > 40)
            return null;
        return string.Join("|", r.Event, r.Language, r.RoastLevel, r.ProfanityFilter ? 1 : 0, r.Role,
            r.Mood, r.Product, r.Price, r.MarketPrice, r.Amount, r.PlayerMessage.ToLowerInvariant());
    }

    public static ChatResponse? TryServe(string key, Random random)
    {
        if (!s_Entries.TryGetValue(key, out var entry))
            return null;
        lock (entry)
        {
            if (DateTime.UtcNow - entry.Created > s_Ttl)
            {
                s_Entries.TryRemove(key, out _);
                return null;
            }
            if (entry.Replies.Count < Variants || random.NextDouble() > ServeChance)
                return null;
            var copy = entry.Replies[random.Next(entry.Replies.Count)].Copy();
            copy.Cached = true;
            return copy;
        }
    }

    public static void Store(string key, ChatResponse reply)
    {
        if (s_Entries.Count > 5000)
            s_Entries.Clear();
        var entry = s_Entries.GetOrAdd(key, _ => new Entry());
        lock (entry)
        {
            if (entry.Replies.Count < Variants * 2)
                entry.Replies.Add(reply.Copy());
        }
    }

    internal static void Reset() => s_Entries.Clear();
}
