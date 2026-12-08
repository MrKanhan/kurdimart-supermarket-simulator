using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// KurdiMart > Build Game Content: generates every asset and scene from code (products and their
    /// labels, store, prefabs, network setup, City and MainMenu), so the project can be rebuilt at any
    /// time. Safe to run again (assets keep their GUIDs; the two scenes are regenerated).
    /// </summary>
    public static class KMBuildMenu
    {
        [MenuItem("KurdiMart/Build Game Content", priority = 0)]
        static void BuildFromMenu()
        {
            const string message =
                "This creates or updates:\n\n" +
                "• Localization (English, Arabic, Kurdish Sorani) and all UI strings\n" +
                "• 214 products with printed labels, delivery boxes\n" +
                "• Shelves, fridges, freezers, checkout, the store and its back hall\n" +
                "• Licenses, upgrades, staff jobs and the task pool\n" +
                "• The player, customers, network setup, UI panel settings and the world list\n" +
                "• The City and MainMenu scenes (they are REPLACED: manual edits to them are lost)\n\n" +
                "Continue?";
            if (!EditorUtility.DisplayDialog("KurdiMart", message, "Build", "Cancel"))
                return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            if (Build())
                EditorUtility.DisplayDialog("KurdiMart", "Game content is ready.\n\nThe MainMenu scene is open: press Play.", "OK");
            else
                EditorUtility.DisplayDialog("KurdiMart", "Build failed. See the Console for details.", "OK");
        }

        /// <summary>
        /// Builds every generated asset and both scenes without any dialog (for automation:
        /// unity command script eval "KurdiMart.EditorTools.KMBuildMenu.Build()"). Unsaved changes
        /// in the open scenes are discarded. Returns true on success.
        /// </summary>
        public static bool Build()
        {
            var started = DateTime.Now;
            try
            {
                Progress("Quality levels", 0.02f);
                KMQualitySetup.Setup();

                Progress("Localization", 0.05f);
                KMLocalizationBuilder.SetupAndImport();

                Progress("Sounds and music", 0.07f);
                KMAudioBuilder.Build();

                KMPalette.Reset();
                KMProps.Reset();
                KMCars.Reset();
                KMMeshes.Begin();

                Progress("Products, labels and boxes (first run draws ~200 labels)", 0.1f);
                var catalog = KMProductBuilder.Build();

                // UI assets first: the store's front sign is a world-space UI panel.
                Progress("Licenses, upgrades, staff and tasks", 0.32f);
                KMProgressionBuilder.Build();

                Progress("UI assets", 0.33f);
                var ui = KMSceneBuilder.BuildUIAssets();

                Progress("Store, shelves, fridges and checkout", 0.36f);
                var store = KMStoreBuilder.Build();
                SetHumanoidAgentRadius(0.32f);

                Progress("Realistic characters and animations", 0.43f);
                KMCharacters.Build();

                Progress("Player and customers", 0.45f);
                var player = KMSceneBuilder.BuildPlayer();
                var customer = KMSceneBuilder.BuildCustomer();
                KMNpcBuilder.AssignToPrefab(KMNpcBuilder.Build());
                var staff = KMSceneBuilder.BuildStaff();
                var mess = KMSceneBuilder.BuildMess();

                Progress("Network prefabs", 0.5f);
                var networked = new List<GameObject> { player, customer, staff, mess };
                foreach (var product in catalog.Products)
                {
                    if (product != null && product.BoxPrefab != null)
                        networked.Add(product.BoxPrefab.gameObject);
                }
                var prefabList = KMNetUtil.EnsurePrefabList(networked.ToArray());
                AssetDatabase.SaveAssets();
                KMSceneBuilder.BuildNetworkRoot(catalog, prefabList);

                Progress("City scene (this takes a moment)", 0.6f);
                KMSceneBuilder.BuildCityScene(ui);

                Progress("Main menu scene", 0.85f);
                KMSceneBuilder.BuildMainMenuScene(ui);
                KMSceneBuilder.SetBuildScenes();

                Progress("Saving", 0.9f);
                KMMeshes.End();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                Progress("Network ids", 0.95f);
                KMSceneBuilder.FinalizeNetworkScenes();
                AssetDatabase.SaveAssets();

                EditorSceneManager.OpenScene(KMPaths.MainMenuScene, OpenSceneMode.Single);
                var seconds = (DateTime.Now - started).TotalSeconds;
                Debug.Log($"[KurdiMart] Game content built in {seconds:0.0} s.");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return false;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        /// <summary>
        /// Narrower aisles need a thinner "Humanoid" agent than Unity's default 0.5 m radius
        /// (shelf aisles are about 1.2 m, the checkout lane about 0.9 m).
        /// </summary>
        static void SetHumanoidAgentRadius(float radius)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/NavMeshAreas.asset");
            if (assets == null || assets.Length == 0 || assets[0] == null)
            {
                Debug.LogWarning("[KurdiMart] NavMesh project settings not found; agent radius unchanged.");
                return;
            }
            var settings = new SerializedObject(assets[0]);
            var list = settings.FindProperty("m_Settings");
            if (list == null || list.arraySize == 0)
                return;
            var humanoid = list.GetArrayElementAtIndex(0);
            humanoid.FindPropertyRelative("agentRadius").floatValue = radius;
            humanoid.FindPropertyRelative("agentHeight").floatValue = 1.8f;
            humanoid.FindPropertyRelative("agentClimb").floatValue = 0.3f;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Progress(string step, float value) =>
            EditorUtility.DisplayProgressBar("KurdiMart: Build Game Content", step, value);
    }
}
