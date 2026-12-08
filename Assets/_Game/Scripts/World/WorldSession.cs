using UnityEngine;

namespace KurdiMart.World
{
    public enum WorldJoinMode
    {
        BuildSupermarket,
        JoinSupermarket
    }

    /// <summary>What the player chose in the main menu; read by the City scene.</summary>
    public static class WorldSession
    {
        public static int WorldId { get; private set; } = 1;
        public static int PlotNumber { get; private set; } = 1;
        public static WorldJoinMode Mode { get; private set; } = WorldJoinMode.BuildSupermarket;
        public static string InviteCode { get; private set; } = string.Empty;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            WorldId = 1;
            PlotNumber = 1;
            Mode = WorldJoinMode.BuildSupermarket;
            InviteCode = string.Empty;
        }

        public static void BeginBuild(int worldId, int plotNumber)
        {
            WorldId = worldId;
            PlotNumber = plotNumber;
            Mode = WorldJoinMode.BuildSupermarket;
            InviteCode = string.Empty;
        }

        public static void BeginJoin(int worldId, string inviteCode)
        {
            WorldId = worldId;
            Mode = WorldJoinMode.JoinSupermarket;
            InviteCode = inviteCode ?? string.Empty;
        }

        /// <summary>The host opened its store online on this plot; friends join with the invite code.</summary>
        public static void BeginHosting(int worldId, int plotNumber, string inviteCode)
        {
            WorldId = worldId;
            PlotNumber = Mathf.Max(1, plotNumber);
            Mode = WorldJoinMode.BuildSupermarket;
            InviteCode = inviteCode ?? string.Empty;
        }

        /// <summary>Joined a friend's online store (world, plot and invite code come from the session).</summary>
        public static void BeginVisiting(int worldId, int plotNumber, string inviteCode)
        {
            WorldId = Mathf.Max(1, worldId);
            PlotNumber = Mathf.Max(1, plotNumber);
            Mode = WorldJoinMode.JoinSupermarket;
            InviteCode = inviteCode ?? string.Empty;
        }

        /// <summary>Invite codes are 6 characters, A-Z and 0-9.</summary>
        public static bool IsValidInviteCode(string code)
        {
            if (string.IsNullOrEmpty(code) || code.Length != 6)
                return false;
            foreach (var c in code)
            {
                if (!((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')))
                    return false;
            }
            return true;
        }
    }
}
