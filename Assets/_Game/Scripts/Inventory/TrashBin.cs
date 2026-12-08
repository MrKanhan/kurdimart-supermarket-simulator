using KurdiMart.Interaction;
using KurdiMart.Localization;
using KurdiMart.Player;
using UnityEngine;

namespace KurdiMart.Inventory
{
    /// <summary>Throw away empty boxes (look at the bin while holding an empty box and press E).</summary>
    public sealed class TrashBin : MonoBehaviour, IInteractable
    {
        public bool CanInteract(PlayerInteractor interactor) => interactor.HeldBox != null;

        public string GetPrompt(PlayerInteractor interactor) =>
            Loc.Get(interactor.HeldBox != null && interactor.HeldBox.IsEmpty ? "prompt.trash" : "msg.need_empty_box");

        public void Interact(PlayerInteractor interactor)
        {
            if (interactor.HeldBox == null)
                return;
            if (!interactor.HeldBox.IsEmpty)
            {
                interactor.Notify("msg.need_empty_box");
                return;
            }

            var box = interactor.ReleaseHeldBox();
            Destroy(box.gameObject);
            interactor.Notify("msg.box_trashed");
        }
    }
}
