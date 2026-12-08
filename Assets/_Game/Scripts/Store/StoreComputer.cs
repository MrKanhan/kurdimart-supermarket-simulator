using System;
using KurdiMart.Interaction;
using KurdiMart.Localization;
using KurdiMart.Player;
using UnityEngine;

namespace KurdiMart.Store
{
    /// <summary>The office computer: order stock (Phase 5 adds licenses, staff and expansion tabs).</summary>
    public sealed class StoreComputer : MonoBehaviour, IInteractable
    {
        /// <summary>Raised on the device of the player who used the computer.</summary>
        public static event Action<StoreComputer> Opened;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Opened = null;

        public bool CanInteract(PlayerInteractor interactor) => interactor.HeldBox == null;

        public string GetPrompt(PlayerInteractor interactor) => Loc.Get("prompt.use_computer");

        public void Interact(PlayerInteractor interactor) => Opened?.Invoke(this);
    }
}
