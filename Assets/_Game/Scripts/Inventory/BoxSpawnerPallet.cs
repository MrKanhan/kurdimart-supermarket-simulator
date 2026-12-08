using KurdiMart.Interaction;
using KurdiMart.Localization;
using KurdiMart.Player;
using UnityEngine;

namespace KurdiMart.Inventory
{
    /// <summary>
    /// TEMPORARY (Phase 1 testing): hands the player a full delivery box, cycling through products.
    /// Phase 2 replaces this with ordering on the in-game computer and a delivery truck.
    /// </summary>
    public sealed class BoxSpawnerPallet : MonoBehaviour, IInteractable
    {
        [SerializeField] ProductDefinition[] m_Products;
        [SerializeField] int m_MaxBoxesInWorld = 16;

        int m_Next;

        public bool CanInteract(PlayerInteractor interactor) => interactor.HeldBox == null && m_Products != null && m_Products.Length > 0;

        public string GetPrompt(PlayerInteractor interactor) => Loc.Get("prompt.spawn_box");

        public void Interact(PlayerInteractor interactor)
        {
            if (ProductBox.All.Count >= m_MaxBoxesInWorld)
            {
                interactor.Notify("msg.too_many_boxes");
                return;
            }

            var product = m_Products[m_Next % m_Products.Length];
            m_Next++;
            if (product == null || product.BoxPrefab == null)
                return;

            var box = Instantiate(product.BoxPrefab, transform.position + Vector3.up * 0.5f, transform.rotation);
            box.Fill(box.Capacity);
            interactor.PickUp(box);
        }
    }
}
