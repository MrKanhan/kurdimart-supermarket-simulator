using System.Net;
using Microsoft.Extensions.Logging;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudCode.Shared;
using Unity.Services.CloudSave.Model;

namespace KurdiMartAI;

/// <summary>
/// The online worlds: 10 cities with 10 supermarket plots each. Plots live in Cloud Save custom data,
/// which only server code can write, so a player cannot take somebody else's plot.
/// - ClaimPlot: gives the caller a plot in a world (the same one again on later visits) and the
///   store's invite code.
/// - Heartbeat: the host's game says "my store is open" about once a minute.
/// - ListWorlds / ListWorld: plot counts and the stores in a world, for the menu.
/// A store whose owner has not played for 7 days is removed from the map the next time anyone
/// reads its world, so no scheduled job is needed.
/// </summary>
public class WorldDirectory
{
    static readonly Random s_Random = new();

    readonly IGameApiClient m_Api;
    readonly ILogger<WorldDirectory> m_Logger;

    public WorldDirectory(IGameApiClient api, ILogger<WorldDirectory> logger)
    {
        m_Api = api;
        m_Logger = logger;
    }

    static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    [CloudCodeFunction("ListWorlds")]
    public async Task<WorldsResponse> ListWorlds(IExecutionContext context)
    {
        try
        {
            var now = Now;
            var tasks = Enumerable.Range(1, WorldRules.WorldCount).Select(w => LoadWorldAsync(context, w, now)).ToArray();
            var worlds = await Task.WhenAll(tasks);
            var response = new WorldsResponse { Ok = true };
            for (var i = 0; i < worlds.Length; i++)
            {
                response.Worlds.Add(new WorldSummary
                {
                    World = i + 1,
                    Taken = worlds[i].Count,
                    Online = worlds[i].Values.Count(r => WorldRules.IsOnline(r.Record, now)),
                    Mine = worlds[i].Values.Any(r => r.Record.Owner == context.PlayerId)
                });
            }
            return response;
        }
        catch (Exception e)
        {
            m_Logger.LogError(e, "ListWorlds failed");
            return new WorldsResponse { Ok = false, Error = "server_error" };
        }
    }

    [CloudCodeFunction("ListWorld")]
    public async Task<WorldInfo> ListWorld(IExecutionContext context, int world)
    {
        var info = new WorldInfo { World = world };
        if (!WorldRules.IsValidWorld(world))
            return info;
        var now = Now;
        var plots = await LoadWorldAsync(context, world, now);
        foreach (var pair in plots.OrderBy(p => p.Key))
            info.Stores.Add(WorldRules.ToInfo(pair.Key, pair.Value.Record, context.PlayerId ?? "", now));
        return info;
    }

    [CloudCodeFunction("ClaimPlot")]
    public async Task<ClaimResponse> ClaimPlot(IExecutionContext context, int world, int slot, string store, string ownerName, int logo)
    {
        var playerId = context.PlayerId;
        if (string.IsNullOrEmpty(playerId))
            return new ClaimResponse { Error = "not_signed_in" };
        if (!WorldRules.IsValidWorld(world))
            return new ClaimResponse { Error = "bad_world" };

        store = WorldRules.Clean(store, WorldRules.MaxStoreName, "KurdiMart");
        ownerName = WorldRules.Clean(ownerName, WorldRules.MaxOwnerName, "Player");
        var now = Now;

        try
        {
            for (var attempt = 0; attempt < 4; attempt++)
            {
                var plots = await LoadWorldAsync(context, world, now);

                // The player already has a store in this world: open it again on the same plot.
                foreach (var pair in plots)
                {
                    var record = pair.Value.Record;
                    if (record.Owner != playerId)
                        continue;
                    record.Store = store;
                    record.OwnerName = ownerName;
                    record.Logo = logo;
                    record.Slot = slot;
                    record.Seen = now;
                    record.Players = 1;
                    if (await TryWriteAsync(context, world, pair.Key, record, pair.Value.WriteLock))
                        return new ClaimResponse { Ok = true, World = world, Plot = pair.Key, Invite = record.Invite };
                    goto retry;
                }

                var free = WorldRules.FirstFreePlot(plots.ToDictionary(p => p.Key, p => p.Value.Record));
                if (free == 0)
                    return new ClaimResponse { Error = "world_full", World = world };

                var used = plots.Values.Select(p => p.Record.Invite).ToHashSet();
                var fresh = new PlotRecord
                {
                    Owner = playerId,
                    OwnerName = ownerName,
                    Store = store,
                    Logo = logo,
                    Slot = slot,
                    Invite = WorldRules.NewInviteCode(s_Random, used),
                    Players = 1,
                    Seen = now,
                    Created = now
                };
                if (await TryWriteAsync(context, world, free, fresh, null))
                {
                    // Two players may have picked the same free plot at the same moment: the last write
                    // wins, so read it back and try the next plot when somebody else got it.
                    var check = await LoadPlotAsync(context, world, free);
                    if (check?.Owner == playerId)
                        return new ClaimResponse { Ok = true, World = world, Plot = free, Invite = fresh.Invite, New = true };
                }
                retry:;
            }
            return new ClaimResponse { Error = "busy", World = world };
        }
        catch (Exception e)
        {
            m_Logger.LogError(e, "ClaimPlot failed");
            return new ClaimResponse { Error = "server_error", World = world };
        }
    }

    [CloudCodeFunction("Heartbeat")]
    public async Task<bool> Heartbeat(IExecutionContext context, int world, int plot, int players)
    {
        if (!WorldRules.IsValidWorld(world) || !WorldRules.IsValidPlot(plot) || string.IsNullOrEmpty(context.PlayerId))
            return false;
        try
        {
            var item = await LoadItemAsync(context, world, plot);
            var record = item.record;
            if (record == null || record.Owner != context.PlayerId)
                return false;
            record.Seen = Now;
            record.Players = Math.Clamp(players, 0, 8);
            return await TryWriteAsync(context, world, plot, record, item.writeLock);
        }
        catch (Exception e)
        {
            m_Logger.LogWarning(e, "Heartbeat failed");
            return false;
        }
    }

    // ---------- Cloud Save ----------

    readonly struct Stored
    {
        public readonly PlotRecord Record;
        public readonly string WriteLock;

        public Stored(PlotRecord record, string writeLock)
        {
            Record = record;
            WriteLock = writeLock;
        }
    }

    /// <summary>The claimed plots of a world. Expired stores (7 days offline) are deleted on the way.</summary>
    async Task<Dictionary<int, Stored>> LoadWorldAsync(IExecutionContext context, int world, long now)
    {
        var result = new Dictionary<int, Stored>();
        List<Item> items;
        try
        {
            var response = await m_Api.CloudSaveData.GetCustomItemsAsync(context, context.ServiceToken, context.ProjectId,
                WorldRules.CustomId(world), null, null);
            items = response.Data?.Results ?? new List<Item>();
        }
        catch (ApiException e) when (e.Response?.StatusCode == HttpStatusCode.NotFound)
        {
            return result;
        }

        foreach (var item in items)
        {
            var plot = WorldRules.PlotFromKey(item.Key);
            var record = WorldRules.Parse(item.Value);
            if (!WorldRules.IsValidPlot(plot) || record == null)
                continue;
            if (WorldRules.IsExpired(record, now))
            {
                await TryDeleteAsync(context, world, plot, item.WriteLock);
                continue;
            }
            result[plot] = new Stored(record, item.WriteLock);
        }
        return result;
    }

    async Task<(PlotRecord? record, string? writeLock)> LoadItemAsync(IExecutionContext context, int world, int plot)
    {
        try
        {
            var response = await m_Api.CloudSaveData.GetCustomItemsAsync(context, context.ServiceToken, context.ProjectId,
                WorldRules.CustomId(world), new List<string> { WorldRules.PlotKey(plot) }, null);
            var item = response.Data?.Results?.FirstOrDefault();
            return item == null ? (null, null) : (WorldRules.Parse(item.Value), item.WriteLock);
        }
        catch (ApiException e) when (e.Response?.StatusCode == HttpStatusCode.NotFound)
        {
            return (null, null);
        }
    }

    async Task<PlotRecord?> LoadPlotAsync(IExecutionContext context, int world, int plot) =>
        (await LoadItemAsync(context, world, plot)).record;

    /// <summary>Writes a plot. With a write lock the write fails (false) when someone changed it since it was read.</summary>
    async Task<bool> TryWriteAsync(IExecutionContext context, int world, int plot, PlotRecord record, string? writeLock)
    {
        try
        {
            var body = new SetItemBody(WorldRules.PlotKey(plot), WorldRules.Serialize(record), writeLock);
            await m_Api.CloudSaveData.SetCustomItemAsync(context, context.ServiceToken, context.ProjectId, WorldRules.CustomId(world), body);
            return true;
        }
        catch (ApiException e) when (e.Response?.StatusCode == HttpStatusCode.Conflict)
        {
            return false;
        }
    }

    async Task TryDeleteAsync(IExecutionContext context, int world, int plot, string? writeLock)
    {
        try
        {
            await m_Api.CloudSaveData.DeleteCustomItemAsync(context, context.ServiceToken, context.ProjectId,
                WorldRules.CustomId(world), WorldRules.PlotKey(plot), writeLock);
            m_Logger.LogInformation("Removed the store on world {World} plot {Plot} after 7 days offline", world, plot);
        }
        catch (ApiException e)
        {
            m_Logger.LogWarning("Could not remove expired plot {World}/{Plot}: {Status}", world, plot, e.Response?.StatusCode);
        }
    }
}
