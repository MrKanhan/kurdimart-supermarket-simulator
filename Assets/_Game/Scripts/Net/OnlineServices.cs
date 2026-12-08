using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using KurdiMart.Dialogue;
using Unity.Services.CloudCode;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace KurdiMart.Net
{
    /// <summary>Whether online play works right now, and how many players are in online stores.</summary>
    public readonly struct OnlineStatus
    {
        public readonly bool Available;
        public readonly int PlayersOnline;
        public readonly int StoresOnline;

        public OnlineStatus(bool available, int players, int stores)
        {
            Available = available;
            PlayersOnline = players;
            StoresOnline = stores;
        }
    }

    [Serializable]
    public sealed class PlotInfo
    {
        public int Plot;
        public string Store;
        public string OwnerName;
        public int Logo;
        public bool Online;
        public bool Mine;
        public int Players;
        public int DaysOffline;
        public string Invite;
    }

    [Serializable]
    public sealed class WorldInfo
    {
        public int World;
        public int Plots;
        public List<PlotInfo> Stores = new List<PlotInfo>();
    }

    [Serializable]
    public sealed class WorldSummary
    {
        public int World;
        public int Taken;
        public int Online;
        public bool Mine;
    }

    [Serializable]
    public sealed class WorldsResponse
    {
        public bool Ok;
        public string Error;
        public List<WorldSummary> Worlds = new List<WorldSummary>();
    }

    [Serializable]
    public sealed class ClaimResponse
    {
        public bool Ok;
        public string Error;
        public int World;
        public int Plot;
        public string Invite;
        public bool New;
    }

    /// <summary>
    /// Unity Gaming Services for online play: the online check for the menu (sign-in + a Lobby
    /// query that also counts the players in online stores) and the world directory in the
    /// KurdiMartAI Cloud Code module (plots, invite codes, heartbeats).
    /// </summary>
    public static class OnlineServices
    {
        /// <summary>Session type used by every KurdiMart online store (keeps queries to our own sessions).</summary>
        public const string SessionType = "kurdimart-store";
        public const string WorldProperty = "world";
        public const string InviteProperty = "invite";
        public const string PlotProperty = "plot";

        const float k_StatusCacheSeconds = 30f;

        static Task<OnlineStatus> s_StatusTask;
        static float s_StatusTime = -999f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_StatusTask = null;
            s_StatusTime = -999f;
        }

        public static Task<bool> EnsureSignedInAsync() => AiChatClient.EnsureSignedInAsync();

        /// <summary>The last known status without waiting (false until the first check finished).</summary>
        public static OnlineStatus Last =>
            s_StatusTask != null && s_StatusTask.IsCompleted && !s_StatusTask.IsFaulted ? s_StatusTask.Result : default;

        /// <summary>Checks the online services (cached for 30 s unless forced).</summary>
        public static Task<OnlineStatus> GetStatusAsync(bool force = false)
        {
            var fresh = Time.unscaledTime - s_StatusTime < k_StatusCacheSeconds;
            if (s_StatusTask != null && (!s_StatusTask.IsCompleted || (fresh && !force)))
                return s_StatusTask;
            s_StatusTime = Time.unscaledTime;
            s_StatusTask = CheckStatusAsync();
            return s_StatusTask;
        }

        static async Task<OnlineStatus> CheckStatusAsync()
        {
            try
            {
                if (!await EnsureSignedInAsync())
                    return new OnlineStatus(false, 0, 0);
                var players = 0;
                var stores = 0;
                var options = new QuerySessionsOptions { Count = 100 };
                var results = await MultiplayerService.Instance.QuerySessionsAsync(options);
                foreach (var session in results.Sessions)
                {
                    if (!IsOurs(session))
                        continue;
                    stores++;
                    players += Mathf.Max(0, session.MaxPlayers - session.AvailableSlots);
                }
                return new OnlineStatus(true, players, stores);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Online] Online services are not reachable: {e.Message}");
                return new OnlineStatus(false, 0, 0);
            }
        }

        static bool IsOurs(ISessionInfo session) =>
            session.Properties != null && session.Properties.ContainsKey(InviteProperty);

        /// <summary>Finds the open online store with this invite code, or null when it is offline.</summary>
        public static async Task<ISessionInfo> FindStoreAsync(string inviteCode)
        {
            var options = new QuerySessionsOptions
            {
                Count = 5,
                FilterOptions = new List<FilterOption>
                {
                    new FilterOption(FilterField.StringIndex2, inviteCode, FilterOperation.Equal)
                }
            };
            QuerySessionsResults results;
            try
            {
                results = await MultiplayerService.Instance.QuerySessionsAsync(options);
            }
            catch (Exception e)
            {
                // Lobby allows about one query per second; the menu's status check may have just used it.
                Debug.Log($"[Online] Store lookup failed once ({e.Message}), trying again.");
                await Task.Delay(1500);
                results = await MultiplayerService.Instance.QuerySessionsAsync(options);
            }
            foreach (var session in results.Sessions)
            {
                if (IsOurs(session))
                    return session;
            }
            return null;
        }

        // ---------- world directory (Cloud Code) ----------

        public static async Task<WorldsResponse> ListWorldsAsync()
        {
            if (!await EnsureSignedInAsync())
                return null;
            return await CloudCodeService.Instance.CallModuleEndpointAsync<WorldsResponse>(AiChatClient.Module, "ListWorlds",
                new Dictionary<string, object>());
        }

        public static async Task<WorldInfo> ListWorldAsync(int world)
        {
            if (!await EnsureSignedInAsync())
                return null;
            return await CloudCodeService.Instance.CallModuleEndpointAsync<WorldInfo>(AiChatClient.Module, "ListWorld",
                new Dictionary<string, object> { { "world", world } });
        }

        public static async Task<ClaimResponse> ClaimPlotAsync(int world, int slot, string storeName, string ownerName, int logo)
        {
            if (!await EnsureSignedInAsync())
                return new ClaimResponse { Error = "not_signed_in" };
            var args = new Dictionary<string, object>
            {
                { "world", world }, { "slot", slot }, { "store", storeName ?? string.Empty },
                { "ownerName", ownerName ?? string.Empty }, { "logo", logo }
            };
            return await CloudCodeService.Instance.CallModuleEndpointAsync<ClaimResponse>(AiChatClient.Module, "ClaimPlot", args);
        }

        public static async Task<bool> HeartbeatAsync(int world, int plot, int players)
        {
            try
            {
                var args = new Dictionary<string, object> { { "world", world }, { "plot", plot }, { "players", players } };
                return await CloudCodeService.Instance.CallModuleEndpointAsync<bool>(AiChatClient.Module, "Heartbeat", args);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Online] Heartbeat failed: {e.Message}");
                return false;
            }
        }
    }
}
