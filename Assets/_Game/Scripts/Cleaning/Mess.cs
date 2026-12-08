using System.Collections.Generic;
using KurdiMart.Audio;
using KurdiMart.Economy;
using KurdiMart.Interaction;
using KurdiMart.Localization;
using KurdiMart.Net;
using KurdiMart.Player;
using KurdiMart.Progression;
using Unity.Netcode;
using UnityEngine;

namespace KurdiMart.Cleaning
{
    public enum MessKind : byte
    {
        Spill,
        Trash
    }

    /// <summary>
    /// A spill or a bit of trash on the store floor. Customers do not like a dirty store: every mess
    /// costs a little rating while the store is open. Press Use three times to clean it (or hire a
    /// cleaner). The host owns it; every device sees it shrink as it is cleaned.
    /// </summary>
    public sealed class Mess : NetworkBehaviour, IInteractable
    {
        public const byte FullDirt = 3;
        const float k_MaxUseDistance = 3.5f;

        [SerializeField] GameObject m_SpillVisual;
        [SerializeField] GameObject m_TrashVisual;

        static readonly List<Mess> s_All = new List<Mess>();

        readonly NetworkVariable<MessKind> m_Kind = new NetworkVariable<MessKind>();
        readonly NetworkVariable<byte> m_Dirt = new NetworkVariable<byte>(FullDirt);

        public static IReadOnlyList<Mess> All => s_All;
        public MessKind Kind => m_Kind.Value;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_All.Clear();

        public override void OnNetworkSpawn()
        {
            s_All.Add(this);
            m_Kind.OnValueChanged += OnKindChanged;
            m_Dirt.OnValueChanged += OnDirtChanged;
            ApplyVisual();
        }

        public override void OnNetworkDespawn()
        {
            s_All.Remove(this);
            m_Kind.OnValueChanged -= OnKindChanged;
            m_Dirt.OnValueChanged -= OnDirtChanged;
        }

        public override void OnDestroy()
        {
            s_All.Remove(this);
            base.OnDestroy();
        }

        /// <summary>Host: called right after spawning.</summary>
        public void ServerSetup(MessKind kind)
        {
            m_Kind.Value = kind;
            m_Dirt.Value = FullDirt;
            ApplyVisual();
        }

        void OnKindChanged(MessKind previous, MessKind current) => ApplyVisual();

        void OnDirtChanged(byte previous, byte current) => ApplyVisual();

        void ApplyVisual()
        {
            if (m_SpillVisual != null)
                m_SpillVisual.SetActive(m_Kind.Value == MessKind.Spill);
            if (m_TrashVisual != null)
                m_TrashVisual.SetActive(m_Kind.Value == MessKind.Trash);
            // Shrinks with every wipe.
            var scale = Mathf.Lerp(0.45f, 1f, m_Dirt.Value / (float)FullDirt);
            var visual = m_Kind.Value == MessKind.Spill ? m_SpillVisual : m_TrashVisual;
            if (visual != null)
                visual.transform.localScale = new Vector3(scale, 1f, scale);
        }

        // ---------- IInteractable ----------

        public bool CanInteract(PlayerInteractor interactor) => IsSpawned && interactor.HeldBox == null;

        public string GetPrompt(PlayerInteractor interactor) =>
            Loc.Get(m_Kind.Value == MessKind.Spill ? "prompt.clean_spill" : "prompt.pick_trash");

        public void Interact(PlayerInteractor interactor) => CleanRpc();

        [Rpc(SendTo.Server)]
        void CleanRpc(RpcParams rpcParams = default)
        {
            var player = NetworkPlayer.Find(rpcParams.Receive.SenderClientId);
            if (player == null || Vector3.Distance(player.transform.position, transform.position) > k_MaxUseDistance)
                return;
            ServerScrub(true);
        }

        /// <summary>Host: one wipe. The third one removes the mess.</summary>
        public void ServerScrub(bool byPlayer)
        {
            if (!IsServer || !IsSpawned)
                return;
            StoreState.Instance?.ServerPlaySound(SoundId.Mop, transform.position);
            if (m_Dirt.Value > 1)
            {
                m_Dirt.Value--;
                return;
            }

            var store = StoreState.Instance;
            store?.ServerAddReputation(0.01f);
            if (byPlayer)
            {
                // Hired cleaners do it for their wage; the owner's own work earns XP and counts for tasks.
                store?.ServerAddXp(4);
                TaskBoard.Report(TaskType.CleanMesses, 1);
            }
            NetworkObject.Despawn();
        }
    }
}
