using UnityEngine;

namespace KurdiMart.Net
{
    public enum SessionMode
    {
        None,
        /// <summary>Single player: a host that only listens on this device.</summary>
        Solo,
        /// <summary>Hosting on the local network (same Wi-Fi/LAN); others find it with LAN discovery.</summary>
        LanHost,
        /// <summary>Joined a host on the local network.</summary>
        LanClient,
        /// <summary>Hosting an online store (Lobby + Relay session); friends join with the invite code.</summary>
        OnlineHost,
        /// <summary>Joined an online store with an invite code.</summary>
        OnlineClient
    }

    /// <summary>What the player chose in the menu for the current game; read by the City scene.</summary>
    public static class GameSession
    {
        public const int MaxPlayers = 4;
        public const ushort DefaultPort = 7777;

        public static SessionMode Mode { get; private set; } = SessionMode.None;

        /// <summary>Save slot (1-3) used by Solo and LAN hosts; the save file lives on this device.</summary>
        public static int SaveSlot { get; private set; } = 1;

        /// <summary>True when the host should start a fresh store in this slot instead of loading it.</summary>
        public static bool NewGame { get; private set; }

        public static string StoreName { get; private set; } = "KurdiMart";

        public static bool IsHostMode => Mode == SessionMode.Solo || Mode == SessionMode.LanHost || Mode == SessionMode.OnlineHost;
        /// <summary>Every host saves its store on this device and copies it to Cloud Save (Solo, LAN and online).</summary>
        public static bool IsLocalSave => IsHostMode;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Mode = SessionMode.None;
            SaveSlot = 1;
            NewGame = false;
            StoreName = "KurdiMart";
        }

        public static void Begin(SessionMode mode, int saveSlot, bool newGame, string storeName)
        {
            Mode = mode;
            SaveSlot = Mathf.Clamp(saveSlot, 1, 3);
            NewGame = newGame;
            if (!string.IsNullOrWhiteSpace(storeName))
                StoreName = storeName.Trim();
        }

        public static void BeginClient(SessionMode mode)
        {
            Mode = mode;
            NewGame = false;
        }

        public static void End() => Mode = SessionMode.None;
    }
}
