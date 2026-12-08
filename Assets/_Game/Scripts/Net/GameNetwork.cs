using System;
using System.Text;
using KurdiMart.Core;
using KurdiMart.Inventory;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KurdiMart.Net
{
    /// <summary>
    /// Starts and stops every kind of game. All modes run the same host-authoritative Netcode code:
    /// Solo is a host that only listens on this device, a LAN host listens on the local network,
    /// and online games (Phase 6) use Unity Relay. Lives on the NetworkRoot prefab (DontDestroyOnLoad).
    /// </summary>
    [RequireComponent(typeof(NetworkManager), typeof(UnityTransport), typeof(LanDiscovery))]
    public sealed class GameNetwork : MonoBehaviour
    {
        const string k_Loopback = "127.0.0.1";
        const string k_AnyAddress = "0.0.0.0";

        [SerializeField] ProductCatalog m_Catalog;

        NetworkManager m_Manager;
        UnityTransport m_Transport;
        LanDiscovery m_Discovery;
        bool m_Leaving;

        public static GameNetwork Instance { get; private set; }

        public NetworkManager Manager => m_Manager;
        public LanDiscovery Discovery => m_Discovery;
        public bool IsRunning => m_Manager != null && (m_Manager.IsServer || m_Manager.IsClient);

        /// <summary>Localization key explaining why the last game ended (shown in the main menu), or null.</summary>
        public static string LastEndReasonKey { get; private set; }

        public int ConnectedPlayers => m_Manager != null && m_Manager.IsServer ? m_Manager.ConnectedClientsIds.Count : 0;

        public event Action<string> ConnectFailed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
            LastEndReasonKey = null;
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            ProductCatalog.Register(m_Catalog);
            m_Manager = GetComponent<NetworkManager>();
            m_Transport = GetComponent<UnityTransport>();
            m_Discovery = GetComponent<LanDiscovery>();
            DontDestroyOnLoad(gameObject);
        }

        void OnEnable()
        {
            if (m_Manager == null)
                return;
            m_Manager.ConnectionApprovalCallback = ApproveConnection;
            m_Manager.OnServerStarted += OnServerStarted;
            m_Manager.OnClientStopped += OnClientStopped;
            m_Manager.OnClientDisconnectCallback += OnClientDisconnect;
        }

        void OnDisable()
        {
            if (m_Manager == null)
                return;
            m_Manager.ConnectionApprovalCallback = null;
            m_Manager.OnServerStarted -= OnServerStarted;
            m_Manager.OnClientStopped -= OnClientStopped;
            m_Manager.OnClientDisconnectCallback -= OnClientDisconnect;
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        // ---------- starting ----------

        /// <summary>Single player: a host nobody else can reach.</summary>
        public bool StartSolo(int saveSlot, bool newGame, string storeName)
        {
            GameSession.Begin(SessionMode.Solo, saveSlot, newGame, storeName);
            m_Transport.SetConnectionData(k_Loopback, GameSession.DefaultPort, k_Loopback);
            return StartHost();
        }

        /// <summary>Hosts a store on the local network; friends on the same Wi-Fi find it in "Join local game".</summary>
        public bool StartLanHost(int saveSlot, bool newGame, string storeName)
        {
            GameSession.Begin(SessionMode.LanHost, saveSlot, newGame, storeName);
            m_Transport.SetConnectionData(k_Loopback, GameSession.DefaultPort, k_AnyAddress);
            if (!StartHost())
                return false;
            m_Discovery.StartAdvertising(GameSession.StoreName, GameSession.DefaultPort, () => ConnectedPlayers);
            return true;
        }

        /// <summary>Joins a LAN host by IP address. The host's scene is loaded automatically once connected.</summary>
        public bool StartLanClient(string address, ushort port)
        {
            if (IsRunning)
                return false;
            GameSession.BeginClient(SessionMode.LanClient);
            LastEndReasonKey = null;
            m_Discovery.StopListening();
            m_Transport.SetConnectionData(address, port);
            SetConnectionPayload();
            if (m_Manager.StartClient())
                return true;
            GameSession.End();
            ConnectFailed?.Invoke("net.error_start");
            return false;
        }

        bool StartHost()
        {
            if (IsRunning)
                return false;
            LastEndReasonKey = null;
            m_Leaving = false;
            m_Discovery.StopListening();
            SetConnectionPayload();
            if (m_Manager.StartHost())
                return true;

            // Usually the port is taken (another copy of the game is hosting on this PC).
            GameSession.End();
            ConnectFailed?.Invoke("net.error_port");
            return false;
        }

        void SetConnectionPayload()
        {
            var payload = $"{Application.version}|{GameSettings.PlayerName}";
            m_Manager.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(payload);
        }

        void OnServerStarted()
        {
            // The host loads the game scene for everyone; clients follow through scene synchronization.
            if (SceneManager.GetActiveScene().name != SceneNames.City)
                m_Manager.SceneManager.LoadScene(SceneNames.City, LoadSceneMode.Single);
        }

        void ApproveConnection(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            response.CreatePlayerObject = false;
            response.Pending = false;

            // The host approves itself.
            if (request.ClientNetworkId == NetworkManager.ServerClientId)
            {
                response.Approved = true;
                return;
            }

            var text = request.Payload != null ? Encoding.UTF8.GetString(request.Payload) : string.Empty;
            var parts = text.Split('|');
            if (parts.Length < 1 || parts[0] != Application.version)
            {
                response.Approved = false;
                response.Reason = "net.error_version";
                return;
            }
            if (m_Manager.ConnectedClientsIds.Count >= GameSession.MaxPlayers)
            {
                response.Approved = false;
                response.Reason = "net.error_full";
                return;
            }
            if (GameSession.Mode == SessionMode.Solo)
            {
                response.Approved = false;
                response.Reason = "net.error_private";
                return;
            }
            response.Approved = true;
        }

        /// <summary>The player name a client sent when connecting (server only).</summary>
        public static string NameFromPayload(byte[] payload)
        {
            if (payload == null)
                return null;
            var parts = Encoding.UTF8.GetString(payload).Split('|');
            return parts.Length >= 2 ? parts[1] : null;
        }

        // ---------- stopping ----------

        /// <summary>Saves (host), disconnects and returns to the main menu.</summary>
        public void Leave()
        {
            if (m_Leaving)
                return;
            m_Leaving = true;
            if (m_Manager.IsServer)
                Leaving?.Invoke();
            m_Discovery.StopAdvertising();
            if (IsRunning)
                m_Manager.Shutdown();
            else
                ReturnToMenu();
        }

        /// <summary>Raised on the host just before it shuts down, so the store can be saved.</summary>
        public event Action Leaving;

        void OnClientDisconnect(ulong clientId)
        {
            // On a client this fires when the connection to the host is lost or refused.
            if (m_Manager.IsServer || clientId != m_Manager.LocalClientId)
                return;
            var reason = m_Manager.DisconnectReason;
            if (!m_Leaving)
                LastEndReasonKey = string.IsNullOrEmpty(reason) ? "net.host_left" : reason;
        }

        void OnClientStopped(bool wasHost)
        {
            m_Discovery.StopAdvertising();
            if (!m_Leaving && LastEndReasonKey == null && !wasHost)
                LastEndReasonKey = "net.host_left";
            ReturnToMenu();
        }

        void ReturnToMenu()
        {
            var wasConnecting = GameSession.Mode == SessionMode.LanClient && SceneManager.GetActiveScene().name == SceneNames.MainMenu;
            GameSession.End();
            m_Leaving = false;
            if (wasConnecting)
            {
                ConnectFailed?.Invoke(LastEndReasonKey ?? "net.error_connect");
                return;
            }
            if (SceneManager.GetActiveScene().name != SceneNames.MainMenu)
                SceneManager.LoadScene(SceneNames.MainMenu);
        }

        void OnApplicationQuit()
        {
            if (m_Manager != null && m_Manager.IsServer)
                Leaving?.Invoke();
        }
    }
}
