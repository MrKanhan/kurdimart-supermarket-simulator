using System;
using System.Collections.Generic;
using KurdiMart.Core;
using KurdiMart.Dialogue;
using KurdiMart.Localization;
using KurdiMart.Player;
using KurdiMart.World;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace KurdiMart.Net
{
    /// <summary>
    /// One player in the store. The owner moves it (owner-authoritative NetworkTransform) and runs
    /// input, camera and interaction; everyone else sees a simple avatar with a name tag.
    /// Game actions (place products, scan, pay ...) are sent to the host as RPCs on the target objects.
    /// Team chat and emotes go through the host to everyone and show over the player's head.
    /// </summary>
    public sealed class NetworkPlayer : NetworkBehaviour
    {
        const float k_PitchSendThreshold = 1.5f;
        public const int MaxChatLength = 120;
        const float k_ChatCooldown = 0.6f;
        const float k_BubbleSeconds = 5f;

        /// <summary>Localization keys of the quick emotes (index = emote id).</summary>
        public static readonly string[] EmoteKeys = { "emote.hi", "emote.nice", "emote.haha", "emote.help", "emote.come", "emote.thanks" };

        [SerializeField] PlayerInputReader m_Input;
        [SerializeField] FirstPersonController m_Controller;
        [SerializeField] PlayerInteractor m_Interactor;
        [SerializeField] Camera m_Camera;
        [SerializeField] AudioListener m_Listener;
        [SerializeField] Transform m_CameraRoot;
        [SerializeField] Transform m_HoldPoint;
        [Tooltip("Body shown to the other players (hidden for the owner).")]
        [SerializeField] GameObject m_Avatar;
        [SerializeField] WorldLabel m_NameTag;
        [SerializeField] Renderer[] m_TintedRenderers;

        static readonly List<NetworkPlayer> s_All = new List<NetworkPlayer>();
        static readonly Color[] s_ShirtColors =
        {
            new Color(0.12f, 0.55f, 0.31f), new Color(0.18f, 0.45f, 0.85f), new Color(0.91f, 0.28f, 0.31f), new Color(0.95f, 0.72f, 0.02f)
        };

        readonly NetworkVariable<FixedString32Bytes> m_DisplayName = new NetworkVariable<FixedString32Bytes>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        readonly NetworkVariable<float> m_Pitch = new NetworkVariable<float>(
            0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        public static NetworkPlayer Local { get; private set; }
        public static IReadOnlyList<NetworkPlayer> All => s_All;

        /// <summary>Raised when this device's own player appears (or null when it goes away).</summary>
        public static event Action<NetworkPlayer> LocalChanged;

        /// <summary>Raised on every device when a player sends a chat line (player, text).</summary>
        public static event Action<NetworkPlayer, string> ChatReceived;

        float m_LastChatTime = -99f;
        float m_BubbleTimer;

        public PlayerInputReader Input => m_Input;
        public FirstPersonController Controller => m_Controller;
        public PlayerInteractor Interactor => m_Interactor;
        public Camera ViewCamera => m_Camera;
        public Transform HoldPoint => m_HoldPoint;
        public string DisplayName => m_DisplayName.Value.ToString();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_All.Clear();
            Local = null;
            LocalChanged = null;
            ChatReceived = null;
        }

        public static NetworkPlayer Find(ulong clientId)
        {
            foreach (var player in s_All)
            {
                if (player != null && player.OwnerClientId == clientId)
                    return player;
            }
            return null;
        }

        public override void OnNetworkSpawn()
        {
            s_All.Add(this);
            var owner = IsOwner;

            m_Input.enabled = owner;
            m_Controller.enabled = owner;
            m_Interactor.enabled = owner;
            m_Camera.enabled = owner;
            m_Listener.enabled = owner;
            if (m_Avatar != null)
                m_Avatar.SetActive(!owner);
            ApplyShirtColor();

            m_DisplayName.OnValueChanged += OnNameChanged;
            OnNameChanged(default, m_DisplayName.Value);

            if (owner)
            {
                m_DisplayName.Value = new FixedString32Bytes(Truncate(GameSettings.PlayerName, 29));
                Local = this;
                LocalChanged?.Invoke(this);
            }
        }

        public override void OnNetworkDespawn()
        {
            // A box in this player's hands must not be destroyed with the player object.
            Inventory.ProductBox.ReleaseAllHeldBy(this);
            s_All.Remove(this);
            m_DisplayName.OnValueChanged -= OnNameChanged;
            if (Local == this)
            {
                Local = null;
                LocalChanged?.Invoke(null);
            }
        }

        public override void OnDestroy()
        {
            s_All.Remove(this);
            base.OnDestroy();
        }

        void Update()
        {
            if (!IsSpawned)
                return;
            if (IsOwner)
            {
                var pitch = NormalizedPitch(m_CameraRoot.localEulerAngles.x);
                if (Mathf.Abs(pitch - m_Pitch.Value) > k_PitchSendThreshold)
                    m_Pitch.Value = pitch;
            }
            else
            {
                var target = Quaternion.Euler(m_Pitch.Value, 0f, 0f);
                m_CameraRoot.localRotation = Quaternion.Slerp(m_CameraRoot.localRotation, target, Time.deltaTime * 12f);
            }

            if (m_BubbleTimer > 0f)
            {
                m_BubbleTimer -= Time.deltaTime;
                if (m_BubbleTimer <= 0f)
                    OnNameChanged(default, m_DisplayName.Value);
            }
        }

        // ---------- team chat and emotes ----------

        /// <summary>Owner: sends a chat line to everyone in the store.</summary>
        public void SendChat(string text)
        {
            text = CleanChat(text);
            if (!IsOwner || string.IsNullOrEmpty(text))
                return;
            var message = new FixedString512Bytes();
            message.CopyFromTruncated(text);
            ChatServerRpc(message);
        }

        /// <summary>Owner: shows a quick emote ("Hi!", "Help!") to everyone.</summary>
        public void SendEmote(int emote)
        {
            if (IsOwner && emote >= 0 && emote < EmoteKeys.Length)
                EmoteServerRpc((byte)emote);
        }

        [Rpc(SendTo.Server)]
        void ChatServerRpc(FixedString512Bytes message, RpcParams rpcParams = default)
        {
            // Only the player's own device may speak for it, and not faster than the cooldown.
            if (rpcParams.Receive.SenderClientId != OwnerClientId || Time.unscaledTime - m_LastChatTime < k_ChatCooldown)
                return;
            var text = CleanChat(message.ToString());
            if (string.IsNullOrEmpty(text))
                return;
            m_LastChatTime = Time.unscaledTime;
            var clean = new FixedString512Bytes();
            clean.CopyFromTruncated(text);
            ChatClientRpc(clean);
        }

        [Rpc(SendTo.Everyone)]
        void ChatClientRpc(FixedString512Bytes message)
        {
            var text = message.ToString();
            if (GameSettings.ProfanityFilter)
                text = ProfanityFilter.Mask(text);
            ChatReceived?.Invoke(this, text);
            ShowBubble(text);
        }

        [Rpc(SendTo.Server)]
        void EmoteServerRpc(byte emote, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || emote >= EmoteKeys.Length
                || Time.unscaledTime - m_LastChatTime < k_ChatCooldown)
                return;
            m_LastChatTime = Time.unscaledTime;
            EmoteClientRpc(emote);
        }

        [Rpc(SendTo.Everyone)]
        void EmoteClientRpc(byte emote)
        {
            // Every device shows the emote in its own language.
            var text = Loc.Get(EmoteKeys[emote]);
            ChatReceived?.Invoke(this, text);
            ShowBubble(text);
        }

        void ShowBubble(string text)
        {
            if (m_NameTag == null)
                return;
            var shortText = text.Length > 48 ? text.Substring(0, 47) + "…" : text;
            m_NameTag.SetText(DisplayName + "\n« " + shortText + " »");
            m_BubbleTimer = k_BubbleSeconds;
        }

        /// <summary>One line, no rich-text tags, at most <see cref="MaxChatLength"/> characters.</summary>
        public static string CleanChat(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;
            var builder = new System.Text.StringBuilder(Mathf.Min(text.Length, MaxChatLength));
            foreach (var c in text.Trim())
            {
                if (char.IsControl(c) || c == '<' || c == '>')
                    continue;
                builder.Append(c);
                if (builder.Length >= MaxChatLength)
                    break;
            }
            return builder.ToString().Trim();
        }

        static float NormalizedPitch(float angle) => angle > 180f ? angle - 360f : angle;

        void OnNameChanged(FixedString32Bytes previous, FixedString32Bytes current)
        {
            if (m_NameTag != null)
                m_NameTag.SetText(current.ToString());
        }

        void ApplyShirtColor()
        {
            if (m_TintedRenderers == null)
                return;
            var color = s_ShirtColors[(int)(OwnerClientId % (ulong)s_ShirtColors.Length)];
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", color);
            foreach (var renderer in m_TintedRenderers)
            {
                if (renderer != null)
                    renderer.SetPropertyBlock(block);
            }
        }

        static string Truncate(string text, int max) =>
            string.IsNullOrEmpty(text) ? "Player" : text.Length <= max ? text : text.Substring(0, max);
    }
}
