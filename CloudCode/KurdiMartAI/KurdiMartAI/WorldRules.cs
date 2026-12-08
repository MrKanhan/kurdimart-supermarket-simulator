using System.Text;
using System.Text.Json;

namespace KurdiMartAI;

/// <summary>One claimed supermarket plot, stored in Cloud Save custom data "kurdimart_world_{n}", key "plot_{p}".</summary>
public sealed class PlotRecord
{
    public string Owner { get; set; } = "";
    public string OwnerName { get; set; } = "";
    public string Store { get; set; } = "";
    public int Logo { get; set; }
    public int Slot { get; set; }
    public string Invite { get; set; } = "";
    public int Players { get; set; }
    /// <summary>Unix seconds of the last heartbeat (the owner's game was running).</summary>
    public long Seen { get; set; }
    public long Created { get; set; }
}

public sealed class PlotInfo
{
    public int Plot { get; set; }
    public string Store { get; set; } = "";
    public string OwnerName { get; set; } = "";
    public int Logo { get; set; }
    public bool Online { get; set; }
    public bool Mine { get; set; }
    public int Players { get; set; }
    public int DaysOffline { get; set; }
    /// <summary>Only filled for the caller's own plot.</summary>
    public string Invite { get; set; } = "";
}

public sealed class WorldInfo
{
    public int World { get; set; }
    public int Plots { get; set; } = WorldRules.PlotsPerWorld;
    public List<PlotInfo> Stores { get; set; } = new();
}

public sealed class WorldSummary
{
    public int World { get; set; }
    public int Taken { get; set; }
    public int Online { get; set; }
    public bool Mine { get; set; }
}

public sealed class WorldsResponse
{
    public bool Ok { get; set; }
    public string Error { get; set; } = "";
    public List<WorldSummary> Worlds { get; set; } = new();
}

public sealed class ClaimResponse
{
    public bool Ok { get; set; }
    public string Error { get; set; } = "";
    public int World { get; set; }
    public int Plot { get; set; }
    public string Invite { get; set; } = "";
    public bool New { get; set; }
}

/// <summary>Pure rules of the world directory (no I/O), shared by the endpoints and the tests.</summary>
public static class WorldRules
{
    public const int WorldCount = 10;
    public const int PlotsPerWorld = 10;
    public const int MaxStoreName = 24;
    public const int MaxOwnerName = 20;

    /// <summary>A store whose owner has not played for this long is removed from the map.</summary>
    public static readonly TimeSpan OfflineExpiry = TimeSpan.FromDays(7);

    /// <summary>A store counts as online when its host sent a heartbeat within this time.</summary>
    public static readonly TimeSpan OnlineWindow = TimeSpan.FromMinutes(3);

    /// <summary>No 0/O or 1/I, so codes are easy to read out loud.</summary>
    const string k_CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public static bool IsValidWorld(int world) => world >= 1 && world <= WorldCount;
    public static bool IsValidPlot(int plot) => plot >= 1 && plot <= PlotsPerWorld;

    public static string CustomId(int world) => $"kurdimart_world_{world}";
    public static string PlotKey(int plot) => $"plot_{plot}";

    public static int PlotFromKey(string key) =>
        key != null && key.StartsWith("plot_", StringComparison.Ordinal) && int.TryParse(key.AsSpan(5), out var plot) ? plot : 0;

    public static bool IsExpired(PlotRecord record, long now) =>
        now - record.Seen > (long)OfflineExpiry.TotalSeconds;

    public static bool IsOnline(PlotRecord record, long now) =>
        now - record.Seen <= (long)OnlineWindow.TotalSeconds;

    /// <summary>The lowest plot number that nobody holds, or 0 when the world is full.</summary>
    public static int FirstFreePlot(IReadOnlyDictionary<int, PlotRecord> taken)
    {
        for (var plot = 1; plot <= PlotsPerWorld; plot++)
        {
            if (!taken.ContainsKey(plot))
                return plot;
        }
        return 0;
    }

    public static string NewInviteCode(Random random, ICollection<string> used)
    {
        while (true)
        {
            var builder = new StringBuilder(6);
            for (var i = 0; i < 6; i++)
                builder.Append(k_CodeAlphabet[random.Next(k_CodeAlphabet.Length)]);
            var code = builder.ToString();
            if (!used.Contains(code))
                return code;
        }
    }

    /// <summary>Printable text without control characters, trimmed and cut to a length.</summary>
    public static string Clean(string? text, int max, string fallback)
    {
        if (string.IsNullOrWhiteSpace(text))
            return fallback;
        var builder = new StringBuilder(Math.Min(text.Length, max));
        foreach (var c in text.Trim())
        {
            if (char.IsControl(c) || c == '<' || c == '>')
                continue;
            builder.Append(c);
            if (builder.Length >= max)
                break;
        }
        var clean = builder.ToString().Trim();
        return clean.Length > 0 ? clean : fallback;
    }

    public static PlotInfo ToInfo(int plot, PlotRecord record, string playerId, long now)
    {
        var mine = record.Owner == playerId;
        return new PlotInfo
        {
            Plot = plot,
            Store = record.Store,
            OwnerName = record.OwnerName,
            Logo = record.Logo,
            Online = IsOnline(record, now),
            Mine = mine,
            Players = IsOnline(record, now) ? record.Players : 0,
            DaysOffline = (int)Math.Max(0, (now - record.Seen) / 86400),
            Invite = mine ? record.Invite : ""
        };
    }

    static readonly JsonSerializerOptions s_Json = new() { PropertyNameCaseInsensitive = true };

    public static string Serialize(PlotRecord record) => JsonSerializer.Serialize(record, s_Json);

    /// <summary>Cloud Save returns the stored value as a JSON string (or a parsed JSON value).</summary>
    public static PlotRecord? Parse(object? value)
    {
        if (value == null)
            return null;
        var text = value as string ?? value.ToString();
        if (string.IsNullOrWhiteSpace(text))
            return null;
        try
        {
            var trimmed = text.TrimStart();
            // A JSON string that holds the JSON object (stored with an extra layer of quotes).
            if (trimmed.StartsWith('"'))
                text = JsonSerializer.Deserialize<string>(trimmed, s_Json) ?? "";
            var record = JsonSerializer.Deserialize<PlotRecord>(text, s_Json);
            return record != null && !string.IsNullOrEmpty(record.Owner) ? record : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
