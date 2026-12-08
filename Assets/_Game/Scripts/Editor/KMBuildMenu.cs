using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// KurdiMart > Build Phase 1 Content: generates every Phase 1 asset and scene from code, so the
    /// project can be rebuilt at any time. Safe to run again (assets keep their GUIDs; the two scenes
    /// are regenerated).
    /// </summary>
    internal static class KMBuildMenu
    {
        [MenuItem("KurdiMart/Build Phase 1 Content", priority = 0)]
        static void BuildPhase1()
        {
            const string message =
                "This creates or updates:\n\n" +
                "• Localization (English, Arabic, Kurdish Sorani) and all UI strings\n" +
                "• Products, delivery boxes, shelf, checkout and store prefabs\n" +
                "• The player, UI panel settings and the world list\n" +
                "• The City and MainMenu scenes (they are REPLACED: manual edits to them are lost)\n\n" +
                "Continue?";
            if (!EditorUtility.DisplayDialog("KurdiMart", message, "Build", "Cancel"))
                return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            var started = DateTime.Now;
            try
            {
                Progress("Localization", 0.05f);
                KMLocalizationBuilder.SetupAndImport();

                KMPalette.Reset();
                KMMeshes.Begin();

                Progress("Products and boxes", 0.15f);
                var products = KMProductBuilder.Build();

                Progress("Store, shelves and checkout", 0.3f);
                var store = KMStoreBuilder.Build(products);

                Progress("UI assets", 0.4f);
                var ui = KMSceneBuilder.BuildUIAssets();

                Progress("Player", 0.45f);
                var player = KMSceneBuilder.BuildPlayer();

                Progress("City scene (this takes a moment)", 0.55f);
                KMSceneBuilder.BuildCityScene(store.StorePrefab, player, products, ui);

                Progress("Main menu scene", 0.85f);
                KMSceneBuilder.BuildMainMenuScene(ui);
                KMSceneBuilder.SetBuildScenes();

                Progress("Saving", 0.95f);
                KMMeshes.End();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                EditorSceneManager.OpenScene(KMPaths.MainMenuScene, OpenSceneMode.Single);
                var seconds = (DateTime.Now - started).TotalSeconds;
                Debug.Log($"[KurdiMart] Phase 1 content built in {seconds:0.0} s.");
                EditorUtility.DisplayDialog("KurdiMart",
                    "Phase 1 content is ready.\n\nThe MainMenu scene is open: press Play.", "OK");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorUtility.DisplayDialog("KurdiMart", "Build failed:\n" + e.Message + "\n\nSee the Console for details.", "OK");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        static void Progress(string step, float value) =>
            EditorUtility.DisplayProgressBar("KurdiMart: Build Phase 1 Content", step, value);
    }
}
