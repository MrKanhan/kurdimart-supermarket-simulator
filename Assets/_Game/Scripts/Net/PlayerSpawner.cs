using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KurdiMart.Net
{
    /// <summary>
    /// Host only: spawns a player for everyone once they have loaded the City scene,
    /// side by side in front of the store entrance.
    /// </summary>
    public sealed class PlayerSpawner : NetworkBehaviour
    {
        [SerializeField] NetworkObject m_PlayerPrefab;
        [SerializeField] Transform m_SpawnPoint;
        [SerializeField] float m_Spacing = 0.9f;

        public override void OnNetworkSpawn()
        {
            if (!IsServer)
                return;
            NetworkManager.SceneManager.OnSynchronizeComplete += SpawnFor;
            NetworkManager.SceneManager.OnLoadComplete += OnLoadComplete;
            foreach (var clientId in new List<ulong>(NetworkManager.ConnectedClientsIds))
                SpawnFor(clientId);
        }

        public override void OnNetworkDespawn()
        {
            if (NetworkManager == null || NetworkManager.SceneManager == null)
                return;
            NetworkManager.SceneManager.OnSynchronizeComplete -= SpawnFor;
            NetworkManager.SceneManager.OnLoadComplete -= OnLoadComplete;
        }

        void OnLoadComplete(ulong clientId, string sceneName, LoadSceneMode mode)
        {
            if (sceneName == gameObject.scene.name)
                SpawnFor(clientId);
        }

        void SpawnFor(ulong clientId)
        {
            if (!IsServer || !NetworkManager.ConnectedClients.TryGetValue(clientId, out var client) || client.PlayerObject != null)
                return;

            var index = (int)(clientId % 4);
            var offset = (index - 1.5f) * m_Spacing;
            var position = m_SpawnPoint.position + m_SpawnPoint.right * offset;
            m_PlayerPrefab.InstantiateAndSpawn(NetworkManager, clientId, destroyWithScene: true, isPlayerObject: true,
                position: position, rotation: m_SpawnPoint.rotation);
        }
    }
}
