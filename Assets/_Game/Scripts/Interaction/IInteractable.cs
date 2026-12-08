using KurdiMart.Player;

namespace KurdiMart.Interaction
{
    /// <summary>Something the player can use with the Interact action (E / "Use" button).</summary>
    public interface IInteractable
    {
        bool CanInteract(PlayerInteractor interactor);

        /// <summary>Localized text shown next to the key hint, e.g. "Pick up box: Chya Water".</summary>
        string GetPrompt(PlayerInteractor interactor);

        void Interact(PlayerInteractor interactor);
    }
}
