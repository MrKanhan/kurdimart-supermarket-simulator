using KurdiMart.Economy;
using KurdiMart.Interaction;
using KurdiMart.Localization;
using KurdiMart.Player;
using UnityEngine;

namespace KurdiMart.Store
{
    /// <summary>The OPEN / CLOSED sign at the door: use it to open the store (and start the day's clock).</summary>
    public sealed class OpenSign : MonoBehaviour, IInteractable
    {
        [SerializeField] GameObject m_OpenSide;
        [SerializeField] GameObject m_ClosedSide;
        [SerializeField] Light m_Glow;

        bool m_ShownOpen;

        void Start() => Apply(false);

        void Update()
        {
            var state = StoreState.Instance;
            var open = state != null && state.Phase == StorePhase.Open;
            if (open != m_ShownOpen)
                Apply(open);
        }

        void Apply(bool open)
        {
            m_ShownOpen = open;
            if (m_OpenSide != null)
                m_OpenSide.SetActive(open);
            if (m_ClosedSide != null)
                m_ClosedSide.SetActive(!open);
            if (m_Glow != null)
                m_Glow.enabled = open;
        }

        public bool CanInteract(PlayerInteractor interactor)
        {
            var state = StoreState.Instance;
            return state != null && state.Phase != StorePhase.DayOver;
        }

        public string GetPrompt(PlayerInteractor interactor)
        {
            var state = StoreState.Instance;
            if (state == null)
                return string.Empty;
            switch (state.Phase)
            {
                case StorePhase.Closed:
                    return Loc.Get("prompt.open_store");
                case StorePhase.Open:
                    return Loc.Get("prompt.close_store");
                default:
                    return Loc.Get("prompt.reopen_store");
            }
        }

        public void Interact(PlayerInteractor interactor) => StoreState.Instance?.RequestToggleOpen();
    }
}
