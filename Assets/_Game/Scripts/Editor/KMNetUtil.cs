using System.Reflection;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// Netcode helpers for generated content. NetworkObjects get their GlobalObjectIdHash in an
    /// internal OnValidate; generated prefabs and scene objects call it here so every peer agrees on the ids.
    /// </summary>
    internal static class KMNetUtil
    {
        public const string DefaultPrefabsList = "Assets/DefaultNetworkPrefabs.asset";

        static readonly MethodInfo s_OnValidate =
            typeof(NetworkObject).GetMethod("OnValidate", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static void Validate(NetworkObject networkObject)
        {
            if (networkObject == null || s_OnValidate == null)
                return;
            s_OnValidate.Invoke(networkObject, null);
            EditorUtility.SetDirty(networkObject);
        }

        /// <summary>Generates the network id of a saved prefab asset.</summary>
        public static void RefreshPrefab(GameObject prefabAsset)
        {
            if (prefabAsset == null)
                return;
            foreach (var networkObject in prefabAsset.GetComponentsInChildren<NetworkObject>(true))
                Validate(networkObject);
            EditorUtility.SetDirty(prefabAsset);
        }

        /// <summary>Generates the ids of in-scene NetworkObjects. The scene must be saved and in the build list.</summary>
        public static int RefreshScene(Scene scene)
        {
            var count = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var networkObject in root.GetComponentsInChildren<NetworkObject>(true))
                {
                    Validate(networkObject);
                    count++;
                }
            }
            return count;
        }

        /// <summary>The prefab list the NetworkManager uses (Netcode keeps it up to date; we double-check).</summary>
        public static NetworkPrefabsList EnsurePrefabList(params GameObject[] prefabs)
        {
            var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(DefaultPrefabsList);
            if (list == null)
            {
                list = ScriptableObject.CreateInstance<NetworkPrefabsList>();
                AssetDatabase.CreateAsset(list, DefaultPrefabsList);
            }

            // Drop entries whose prefab was deleted.
            for (var i = list.PrefabList.Count - 1; i >= 0; i--)
            {
                var entry = list.PrefabList[i];
                if (entry == null || entry.Prefab == null)
                    list.Remove(entry);
            }

            foreach (var prefab in prefabs)
            {
                if (prefab != null && prefab.GetComponent<NetworkObject>() != null && !list.Contains(prefab))
                    list.Add(new NetworkPrefab { Prefab = prefab });
            }
            EditorUtility.SetDirty(list);
            return list;
        }
    }
}
