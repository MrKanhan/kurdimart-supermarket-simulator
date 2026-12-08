using KurdiMart.Core;
using UnityEngine;

namespace KurdiMart.Net
{
    /// <summary>
    /// Makes sure the NetworkRoot (NetworkManager + GameNetwork) exists in every scene.
    /// In the City scene it also starts a Solo game when nothing is running, so pressing Play
    /// directly in the City scene in the Editor just works.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class NetworkBootstrap : MonoBehaviour
    {
        [SerializeField] GameNetwork m_NetworkRootPrefab;
        [SerializeField] bool m_AutoStartSolo;

        void Awake()
        {
            if (GameNetwork.Instance == null && m_NetworkRootPrefab != null)
            {
                var root = Instantiate(m_NetworkRootPrefab);
                root.name = m_NetworkRootPrefab.name;
            }
        }

        void Start()
        {
            var network = GameNetwork.Instance;
            if (!m_AutoStartSolo || network == null || network.IsRunning)
                return;
            Debug.Log("[KurdiMart] City scene started without a game: starting Solo (save slot 1).");
            network.StartSolo(1, false, "KurdiMart");
        }
    }
}
