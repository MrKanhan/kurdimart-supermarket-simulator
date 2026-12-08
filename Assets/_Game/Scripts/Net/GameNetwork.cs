using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using KurdiMart.Core;
using KurdiMart.Inventory;

using KurdiMart.World;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KurdiMart.Net
{
    /// <summary>
    /// Starts and stops every kind of game. All modes run the same host-authoritative Netcode code:
    /// Solo is a host that only listens on this device, a LAN host listens on the local network,
    /// and online stores run through a Unity Multiplayer Services session (Lobby + Relay): the session's
    /// Netcode for GameObjects integration starts the host or client on this NetworkManager.
    /// Lives on the NetworkRoot prefab (DontDestroyOnLoad).
    /// </summary>
    [RequireComponent(typeof(NetworkManager), typeof(UnityTransport), typeof(LanDiscovery))]
    public sealed class GameNetwork : MonoBehaviour
    {
        const string k_Loopback = "127.0.0.1";
        const string k_AnyAddress = "0.0.0.0";
        const float k_HeartbeatSeconds = 60f;

        [SerializeField] ProductCatalog m_Catalog;

        NetworkManager m_Manager;
        UnityTransport m_Transport;
        LanDiscovery m_Discovery;
        bool m_Leaving;
        ISession m_Session;
        float m_HeartbeatTimer;

        public static GameNetwork Instance { get; private set; }

        public NetworkManager Manager => m_Manager;
        public LanDiscovery Discovery => m_Discovery;
        public bool IsRunning => m_Manager != null && (m_Manager.IsServer || m_Manager.IsClient);

        /// <summary>Localization key explaining why the last game ended (shown in the main menu), or null.</summary>
        public static string LastEndReasonKey { get; private set; }

        public int ConnectedPlayers => m_Manager != null && m_Manager.IsServer ? m_Manager.ConnectedClientsIds.Count : 0;

        /// <summary>True while an online store is being created or joined (sign-in, plot, Relay).</summary>
        public bool IsBusy { get; private set; }

        /// <summary>The online store's invite code (host and clients), or empty.</summary>
        public static string InviteCode =>
            GameSession.Mode == SessionMode.OnlineHost || GameSession.Mode == SessionMode.OnlineClient ? WorldSession.InviteCode : string.Empty;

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

        /// <summary>
        /// Opens one of this device's stores online: claims (or re-opens) the player's plot in the
        /// world, then creates a public session with Relay. Friends join with the store's invite code.
        /// Failures are reported through <see cref="ConnectFailed"/>.
        /// </summary>
        public async Task StartOnlineHostAsync(int world, int saveSlot, bool newGame, string storeName)
        {
            if (IsRunning || IsBusy)
                return;
            IsBusy = true;
            LastEndReasonKey = null;
            m_Leaving = false;
            m_Discovery.StopListening();
            try
            {
                if (!await OnlineServices.EnsureSignedInAsync())
                {
                    Fail("online.error_offline");
                    return;
                }
                var claim = await OnlineServices.ClaimPlotAsync(world, saveSlot, storeName, GameSettings.PlayerName, PlayerProfile.Logo.Pack());
                if (claim == null || !claim.Ok)
                {
                    Debug.LogWarning($"[Online] Could not claim a plot in world {world}: {claim?.Error}");
                    Fail(claim != null && claim.Error == "world_full" ? "online.error_world_full" : "online.error_world");
                    return;
                }

                WorldSession.BeginHosting(world, claim.Plot, claim.Invite);
                GameSession.Begin(SessionMode.OnlineHost, saveSlot, newGame, storeName);
                SetConnectionPayload();
                var options = new SessionOptions
                {
                    Type = OnlineServices.SessionType,
                    Name = GameSession.StoreName,
                    MaxPlayers = GameSession.MaxPlayers,
                    IsPrivate = false,
                    SessionProperties = new Dictionary<string, SessionProperty>
                    {
                        { OnlineServices.WorldProperty, new SessionProperty(world.ToString(), VisibilityPropertyOptions.Public, PropertyIndex.String1) },
                        { OnlineServices.InviteProperty, new SessionProperty(claim.Invite, VisibilityPropertyOptions.Public, PropertyIndex.String2) },
                        { OnlineServices.PlotProperty, new SessionProperty(claim.Plot.ToString(), VisibilityPropertyOptions.Public) }
                    }
                }.WithRelayNetwork();
                // The session's Netcode integration calls StartHost; OnServerStarted then loads the City scene.
                m_Session = await MultiplayerService.Instance.CreateSessionAsync(options);
                HookSession(m_Session);
                m_HeartbeatTimer = k_HeartbeatSeconds;
                Debug.Log($"[Online] Store open in world {world}, plot {claim.Plot}, invite code {claim.Invite}.");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Online] Could not open the store online: {e.Message}");
                AbortOnlineStart("online.error_host");
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>Joins a friend's online store by its invite code (or a session code).</summary>
        public async Task StartOnlineClientAsync(string code)
        {
            if (IsRunning || IsBusy)
                return;
            IsBusy = true;
            LastEndReasonKey = null;
            m_Leaving = false;
            m_Discovery.StopListening();
            try
            {
                if (!await OnlineServices.EnsureSignedInAsync())
                {
                    Fail("online.error_offline");
                    return;
                }
                var store = await OnlineServices.FindStoreAsync(code);
                if (store != null && store.AvailableSlots <= 0)
                {
                    Fail("net.error_full");
                    return;
                }

                // Known before joining, so the HUD shows the right world, plot and code as soon as the store loads.
                if (store != null)
                    ApplyStoreProperties(store.Properties, code);
                GameSession.BeginClient(SessionMode.OnlineClient);
                SetConnectionPayload();
                var join = new JoinSessionOptions { Type = OnlineServices.SessionType };
                try
                {
                    m_Session = store != null
                        ? await MultiplayerService.Instance.JoinSessionByIdAsync(store.Id, join)
                        : await MultiplayerService.Instance.JoinSessionByCodeAsync(code, join);
                }
                catch (SessionException e)
                {
                    Debug.Log($"[Online] Join {code} failed: {e.Error} {e.Message}");
                    AbortOnlineStart(store == null ? "online.store_offline" : "net.error_connect");
                    return;
                }
                HookSession(m_Session);
                ApplyStoreProperties(m_Session.Properties, code);
                Debug.Log($"[Online] Joined {m_Session.Name} (world {WorldSession.WorldId}, plot {WorldSession.PlotNumber}).");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Online] Could not join the store: {e.Message}");
                AbortOnlineStart("net.error_connect");
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>World, plot and invite code of a store, from its session properties.</summary>
        static void ApplyStoreProperties(IReadOnlyDictionary<string, SessionProperty> properties, string code)
        {
            var world = 1;
            var plot = 1;
            var invite = code;
            if (properties != null)
            {
                if (properties.TryGetValue(OnlineServices.WorldProperty, out var worldProperty))
                    int.TryParse(worldProperty.Value, out world);
                if (properties.TryGetValue(OnlineServices.PlotProperty, out var plotProperty))
                    int.TryParse(plotProperty.Value, out plot);
                if (properties.TryGetValue(OnlineServices.InviteProperty, out var inviteProperty) && !string.IsNullOrEmpty(inviteProperty.Value))
                    invite = inviteProperty.Value;
            }
            WorldSession.BeginVisiting(world, plot, invite);
        }

        void Fail(string key)
        {
            GameSession.End();
            ConnectFailed?.Invoke(key);
        }

        /// <summary>An online start failed half way: undo what was started and report the reason.</summary>
        void AbortOnlineStart(string key)
        {
            if (m_Session != null)
                _ = QuietlyLeaveAsync(UnhookSession());
            if (IsRunning)
            {
                // OnClientStopped returns to the menu and reports the reason.
                LastEndReasonKey = key;
                m_Leaving = true;
                m_Manager.Shutdown();
                return;
            }
            Fail(key);
        }

        void HookSession(ISession session)
        {
            if (session == null)
                return;
            session.RemovedFromSession += OnSessionEnded;
            session.Deleted += OnSessionEnded;
        }

        ISession UnhookSession()
        {
            var session = m_Session;
            m_Session = null;
            if (session != null)
            {
                session.RemovedFromSession -= OnSessionEnded;
                session.Deleted -= OnSessionEnded;
            }
            return session;
        }

        /// <summary>The session is gone (the host closed the store, or we were removed): leave the game too.</summary>
        void OnSessionEnded()
        {
            UnhookSession();
            if (IsRunning && !m_Manager.IsServer && !m_Leaving)
            {
                LastEndReasonKey ??= "net.host_left";
                m_Manager.Shutdown();
            }
        }

        static async Task QuietlyLeaveAsync(ISession session)
        {
            if (session == null)
                return;
            try
            {
                if (session.IsHost)
                    await session.AsHost().DeleteAsync();
                else
                    await session.LeaveAsync();
            }
            catch (Exception e)
            {
                Debug.Log($"[Online] Leaving the session: {e.Message}");
            }
        }

        void Update()
        {
            // The host tells the world directory "my store is open" (online status, 7-day expiry).
            if (m_Session == null || GameSession.Mode != SessionMode.OnlineHost || !m_Manager.IsServer)
                return;
            m_HeartbeatTimer -= Time.unscaledDeltaTime;
            if (m_HeartbeatTimer > 0f)
                return;
            m_HeartbeatTimer = k_HeartbeatSeconds;
            _ = OnlineServices.HeartbeatAsync(WorldSession.WorldId, WorldSession.PlotNumber, ConnectedPlayers);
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
            if (m_Session != null)
            {
                _ = LeaveOnlineAsync();
                return;
            }
            if (IsRunning)
                m_Manager.Shutdown();
            else
                ReturnToMenu();
        }

        async Task LeaveOnlineAsync()
        {
            // The host deletes the session (friends are sent back to the menu); a client leaves it.
            await QuietlyLeaveAsync(UnhookSession());
            if (IsRunning)
                m_Manager.Shutdown();
            else if (GameSession.Mode != SessionMode.None)
                ReturnToMenu();
        }

        /// <summary>Raised on the host just before it shuts down, so the store can be saved.</summary>
        public event Action Leaving;

        void OnClientDisconnect(ulong clientId)
        {
            // On a client this fires when the connection to the host is lost or refused.
            if (m_Manager.IsServer || clientId != m_Manager.LocalClientId)
                return;
            // Our approval reasons are localization keys ("net.error_full"); anything else is Netcode's own
            // English text (for example when the host shuts down), shown as "The host closed the store".
            var reason = m_Manager.DisconnectReason;
            if (!m_Leaving)
                LastEndReasonKey = !string.IsNullOrEmpty(reason) && reason.StartsWith("net.", StringComparison.Ordinal) ? reason : "net.host_left";
        }

        void OnClientStopped(bool wasHost)
        {
            m_Discovery.StopAdvertising();
            if (m_Session != null)
                _ = QuietlyLeaveAsync(UnhookSession());
            if (!m_Leaving && LastEndReasonKey == null && !wasHost)
                LastEndReasonKey = "net.host_left";
            ReturnToMenu();
        }

        void ReturnToMenu()
        {
            var wasConnecting = (GameSession.Mode == SessionMode.LanClient || GameSession.Mode == SessionMode.OnlineClient || GameSession.Mode == SessionMode.OnlineHost)
                                && SceneManager.GetActiveScene().name == SceneNames.MainMenu;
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
