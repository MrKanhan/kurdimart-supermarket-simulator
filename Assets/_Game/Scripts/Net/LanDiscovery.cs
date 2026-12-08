using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace KurdiMart.Net
{
    /// <summary>A game found on the local network.</summary>
    public sealed class LanGame
    {
        public string Address;
        public ushort Port;
        public string StoreName;
        public int Players;
        public int MaxPlayers;
        public string Version;
        public float LastSeen;

        public bool IsFull => Players >= MaxPlayers;
        public bool VersionMatches => Version == Application.version;
    }

    /// <summary>
    /// Finds games on the same Wi-Fi/LAN without any server: a LAN host broadcasts a small UDP
    /// message every second; players in the "Join local game" screen listen for it.
    /// Message: KMLAN1|version|port|players|maxPlayers|storeName
    /// </summary>
    public sealed class LanDiscovery : MonoBehaviour
    {
        public const int DiscoveryPort = 47777;
        const string k_Magic = "KMLAN1";
        const float k_BroadcastInterval = 1f;
        const float k_ForgetAfter = 4f;

        readonly ConcurrentQueue<(string message, string address)> m_Received = new ConcurrentQueue<(string, string)>();
        readonly List<LanGame> m_Games = new List<LanGame>();

        UdpClient m_Sender;
        UdpClient m_Listener;
        Thread m_ListenThread;
        volatile bool m_Listening;
        AndroidJavaObject m_MulticastLock;

        string m_StoreName;
        ushort m_GamePort;
        Func<int> m_PlayerCount;
        float m_NextBroadcast;
        List<IPEndPoint> m_BroadcastTargets;

        public IReadOnlyList<LanGame> Games => m_Games;
        public bool IsAdvertising => m_Sender != null;
        public bool IsListening => m_Listening;

        /// <summary>Raised on the main thread when a game appears, changes or disappears.</summary>
        public event Action GamesChanged;

        // ---------- host side ----------

        public void StartAdvertising(string storeName, ushort gamePort, Func<int> playerCount)
        {
            StopAdvertising();
            m_StoreName = Sanitize(storeName);
            m_GamePort = gamePort;
            m_PlayerCount = playerCount;
            m_BroadcastTargets = FindBroadcastTargets();
            try
            {
                m_Sender = new UdpClient { EnableBroadcast = true };
                m_NextBroadcast = 0f;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[LAN] Could not start advertising: " + e.Message);
                m_Sender = null;
            }
        }

        public void StopAdvertising()
        {
            m_Sender?.Close();
            m_Sender = null;
        }

        void Broadcast()
        {
            var players = m_PlayerCount != null ? m_PlayerCount() : 1;
            var message = $"{k_Magic}|{Sanitize(Application.version)}|{m_GamePort}|{players}|{GameSession.MaxPlayers}|{m_StoreName}";
            var bytes = Encoding.UTF8.GetBytes(message);
            foreach (var target in m_BroadcastTargets)
            {
                try
                {
                    m_Sender.Send(bytes, bytes.Length, target);
                }
                catch (Exception)
                {
                    // An interface can go down while hosting; the others still work.
                }
            }
        }

        /// <summary>
        /// 255.255.255.255 plus the subnet broadcast address of every active IPv4 interface,
        /// because Windows sends the global broadcast on one adapter only (often a virtual one).
        /// </summary>
        static List<IPEndPoint> FindBroadcastTargets()
        {
            var targets = new List<IPEndPoint> { new IPEndPoint(IPAddress.Broadcast, DiscoveryPort) };
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                        continue;
                    foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
                    {
                        if (unicast.Address.AddressFamily != AddressFamily.InterNetwork || unicast.IPv4Mask == null)
                            continue;
                        var ip = unicast.Address.GetAddressBytes();
                        var mask = unicast.IPv4Mask.GetAddressBytes();
                        var broadcast = new byte[4];
                        for (var i = 0; i < 4; i++)
                            broadcast[i] = (byte)(ip[i] | ~mask[i]);
                        var endPoint = new IPEndPoint(new IPAddress(broadcast), DiscoveryPort);
                        if (!targets.Exists(t => t.Equals(endPoint)))
                            targets.Add(endPoint);
                    }
                }
            }
            catch (Exception)
            {
                // Some platforms (Android) do not expose subnet masks; the global broadcast still works there.
            }
            return targets;
        }

        // ---------- joining side ----------

        public void StartListening()
        {
            if (m_Listening)
                return;
            m_Games.Clear();
            AcquireMulticastLock();
            try
            {
                m_Listener = new UdpClient();
                m_Listener.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                m_Listener.Client.Bind(new IPEndPoint(IPAddress.Any, DiscoveryPort));
                m_Listening = true;
                m_ListenThread = new Thread(ListenLoop) { IsBackground = true, Name = "KurdiMart LAN discovery" };
                m_ListenThread.Start();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[LAN] Could not listen for local games: " + e.Message);
                StopListening();
            }
        }

        public void StopListening()
        {
            m_Listening = false;
            m_Listener?.Close();
            m_Listener = null;
            m_ListenThread = null;
            ReleaseMulticastLock();
        }

        void ListenLoop()
        {
            var any = new IPEndPoint(IPAddress.Any, 0);
            while (m_Listening)
            {
                try
                {
                    var data = m_Listener.Receive(ref any);
                    m_Received.Enqueue((Encoding.UTF8.GetString(data), any.Address.ToString()));
                }
                catch (Exception)
                {
                    // Closing the socket ends Receive with an exception: that is how the loop stops.
                    if (!m_Listening)
                        return;
                }
            }
        }

        void Update()
        {
            if (m_Sender != null && Time.unscaledTime >= m_NextBroadcast)
            {
                m_NextBroadcast = Time.unscaledTime + k_BroadcastInterval;
                Broadcast();
            }

            var changed = false;
            while (m_Received.TryDequeue(out var packet))
                changed |= Handle(packet.message, packet.address);

            for (var i = m_Games.Count - 1; i >= 0; i--)
            {
                if (Time.unscaledTime - m_Games[i].LastSeen > k_ForgetAfter)
                {
                    m_Games.RemoveAt(i);
                    changed = true;
                }
            }

            if (changed)
                GamesChanged?.Invoke();
        }

        bool Handle(string message, string address)
        {
            var parts = message.Split('|');
            if (parts.Length < 6 || parts[0] != k_Magic)
                return false;
            if (!ushort.TryParse(parts[2], out var port) || !int.TryParse(parts[3], out var players) || !int.TryParse(parts[4], out var max))
                return false;

            var game = m_Games.Find(g => g.Address == address && g.Port == port);
            var isNew = game == null;
            if (isNew)
            {
                game = new LanGame { Address = address, Port = port };
                m_Games.Add(game);
            }

            var changed = isNew || game.Players != players || game.StoreName != parts[5];
            game.Version = parts[1];
            game.Players = players;
            game.MaxPlayers = max;
            game.StoreName = parts[5];
            game.LastSeen = Time.unscaledTime;
            return changed;
        }

        static string Sanitize(string text)
        {
            text = (text ?? string.Empty).Replace('|', ' ').Trim();
            return text.Length > 24 ? text.Substring(0, 24) : text;
        }

        // Android drops incoming broadcast packets unless the app holds a Wi-Fi multicast lock.
        void AcquireMulticastLock()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var wifi = activity.Call<AndroidJavaObject>("getSystemService", "wifi");
                m_MulticastLock = wifi.Call<AndroidJavaObject>("createMulticastLock", "kurdimart-lan");
                m_MulticastLock.Call("acquire");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[LAN] Multicast lock unavailable: " + e.Message);
                m_MulticastLock = null;
            }
#endif
        }

        void ReleaseMulticastLock()
        {
            if (m_MulticastLock == null)
                return;
            try
            {
                m_MulticastLock.Call("release");
            }
            catch (Exception)
            {
                // Already released.
            }
            m_MulticastLock.Dispose();
            m_MulticastLock = null;
        }

        void OnDestroy()
        {
            StopAdvertising();
            StopListening();
        }
    }
}
