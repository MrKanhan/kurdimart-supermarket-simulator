using System.Collections.Generic;
using KurdiMart.Interaction;
using KurdiMart.Localization;
using KurdiMart.Player;
using KurdiMart.World;
using UnityEngine;

namespace KurdiMart.Delivery
{
    /// <summary>
    /// The mailbox in front of a house on the street behind the stores: a home-delivery address.
    /// When the local player carries a parcel for this house, a marker floats over it and pressing
    /// Use at the mailbox hands the parcel over.
    /// </summary>
    public sealed class DeliveryHouse : MonoBehaviour, IInteractable
    {
        [Tooltip("House number shown to the player (1, 2, 3 ...). Unique in the city.")]
        [SerializeField] int m_Number;
        [Tooltip("Floating marker shown while the local player has a parcel for this house.")]
        [SerializeField] WorldLabel m_Marker;

        static readonly List<DeliveryHouse> s_All = new List<DeliveryHouse>();

        public int Number => m_Number;
        public static IReadOnlyList<DeliveryHouse> All => s_All;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_All.Clear();

        void Awake()
        {
            if (!s_All.Contains(this))
                s_All.Add(this);
            if (m_Marker != null)
                m_Marker.enabled = false;
        }

        void OnDestroy() => s_All.Remove(this);

        public static DeliveryHouse Find(int number)
        {
            foreach (var house in s_All)
            {
                if (house != null && house.m_Number == number)
                    return house;
            }
            return null;
        }

        bool IsLocalTarget
        {
            get
            {
                var service = HomeDeliveryService.Instance;
                return service != null && service.TryGetLocalJob(out var job) && job.House == m_Number;
            }
        }

        void Update()
        {
            if (m_Marker == null)
                return;
            var show = IsLocalTarget;
            if (m_Marker.enabled != show)
                m_Marker.enabled = show;
            if (!show)
                return;
            var player = Net.NetworkPlayer.Local;
            var meters = player != null ? Mathf.RoundToInt(Vector3.Distance(player.transform.position, transform.position)) : 0;
            m_Marker.SetText(Loc.Format("delivery.marker", m_Number, meters));
        }

        // ---------- IInteractable ----------

        public bool CanInteract(PlayerInteractor interactor) => IsLocalTarget;

        public string GetPrompt(PlayerInteractor interactor) => Loc.Get("prompt.deliver_parcel");

        public void Interact(PlayerInteractor interactor) => HomeDeliveryService.Instance?.RequestDeliver(m_Number);
    }
}
