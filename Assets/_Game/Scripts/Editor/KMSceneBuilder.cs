using System.Collections.Generic;
using KurdiMart.Inventory;
using KurdiMart.Player;
using KurdiMart.UI;
using KurdiMart.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace KurdiMart.EditorTools
{
    /// <summary>Player prefab, UI assets, the City and MainMenu scenes and the build scene list.</summary>
    internal static class KMSceneBuilder
    {
        public sealed class UIAssets
        {
            public PanelSettings Panel;
            public UIFontSettings Fonts;
            public WorldCatalog Worlds;
        }

        static readonly string[] s_WorldAccents =
        {
            "#F2B705", "#1E8C4E", "#E8484F", "#2F7FD8", "#F08C2E", "#12B886", "#7048E8", "#E64980", "#15AABF", "#94D82D"
        };

        // ---------- UI assets ----------

        public static UIAssets BuildUIAssets()
        {
            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(KMPaths.ThemeTss);
            if (theme == null)
                throw new System.InvalidOperationException($"Theme not found at {KMPaths.ThemeTss}");

            var panel = KMUtil.LoadOrCreate<PanelSettings>(KMPaths.PanelSettings);
            panel.themeStyleSheet = theme;
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1920, 1080);
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.match = 0.5f;
            EditorUtility.SetDirty(panel);

            var fonts = KMUtil.LoadOrCreate<UIFontSettings>(KMPaths.FontSettings);
            var regular = AssetDatabase.LoadAssetAtPath<Font>(KMPaths.FontRegular);
            var bold = AssetDatabase.LoadAssetAtPath<Font>(KMPaths.FontBold);
            if (regular == null)
                throw new System.InvalidOperationException($"Font not found at {KMPaths.FontRegular}");
            KMUtil.Set(fonts, "m_Regular", regular);
            KMUtil.Set(fonts, "m_Bold", bold);

            var worlds = KMUtil.LoadOrCreate<WorldCatalog>(KMPaths.WorldCatalog);
            KMUtil.Edit(worlds, so =>
            {
                var list = so.FindProperty("m_Worlds");
                list.arraySize = s_WorldAccents.Length;
                for (var i = 0; i < s_WorldAccents.Length; i++)
                {
                    var element = list.GetArrayElementAtIndex(i);
                    element.FindPropertyRelative("Id").intValue = i + 1;
                    element.FindPropertyRelative("NameKey").stringValue = $"world.{i + 1}";
                    element.FindPropertyRelative("Accent").colorValue = KMUtil.Hex(s_WorldAccents[i]);
                }
                so.FindProperty("m_SupermarketsPerWorld").intValue = 10;
            });

            AssetDatabase.SaveAssets();
            return new UIAssets { Panel = panel, Fonts = fonts, Worlds = worlds };
        }

        // ---------- player ----------

        public static GameObject BuildPlayer()
        {
            var root = new GameObject("Player") { tag = "Player" };
            var body = root.AddComponent<CharacterController>();
            body.height = 1.8f;
            body.radius = 0.32f;
            body.center = new Vector3(0f, 0.9f, 0f);
            body.stepOffset = 0.35f;
            body.slopeLimit = 45f;
            body.skinWidth = 0.03f;
            body.minMoveDistance = 0f;

            var input = root.AddComponent<PlayerInputReader>();
            var controller = root.AddComponent<FirstPersonController>();
            var interactor = root.AddComponent<PlayerInteractor>();

            var cameraRoot = KMShapes.Group(root.transform, "CameraRoot", new Vector3(0f, 1.62f, 0f));
            var cameraGo = new GameObject("PlayerCamera") { tag = "MainCamera" };
            cameraGo.transform.SetParent(cameraRoot.transform, false);
            var camera = cameraGo.AddComponent<Camera>();
            camera.fieldOfView = 70f;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 320f;
            cameraGo.AddComponent<AudioListener>();
            var cameraData = camera.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing = true;
            cameraGo.AddComponent<CameraQualityApplier>();

            var hold = KMShapes.Group(cameraGo.transform, "HoldPoint", new Vector3(0f, -0.36f, 0.78f));

            KMUtil.SetLayerRecursively(root, KMUtil.IgnoreRaycastLayer);
            KMUtil.Set(controller, "m_Input", input);
            KMUtil.Set(controller, "m_CameraRoot", cameraRoot.transform);
            KMUtil.Set(interactor, "m_Input", input);
            KMUtil.Set(interactor, "m_Camera", camera);
            KMUtil.Set(interactor, "m_HoldPoint", hold.transform);

            return KMUtil.SavePrefab(root, KMPaths.PlayerPrefab);
        }

        // ---------- City scene ----------

        public static void BuildCityScene(GameObject storePrefab, GameObject playerPrefab, IList<ProductDefinition> products, UIAssets ui)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SetupCityLighting();

            var city = KMCityBuilder.Build(storePrefab);
            if (city.PlayerPlot == null || city.PlayerPlot.SpawnPoint == null)
                throw new System.InvalidOperationException("City has no player plot with a spawn point.");

            var spawn = city.PlayerPlot.SpawnPoint;
            var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab, scene);
            player.transform.SetPositionAndRotation(spawn.position, spawn.rotation);

            // Starting boxes on the floor next to the stock pallet, one per product.
            var boxes = new GameObject("StartingBoxes");
            var store = city.PlayerStore;
            for (var i = 0; i < products.Count; i++)
            {
                if (products[i].BoxPrefab == null)
                    continue;
                var box = (GameObject)PrefabUtility.InstantiatePrefab(products[i].BoxPrefab.gameObject, boxes.transform);
                box.transform.SetPositionAndRotation(
                    store.TransformPoint(new Vector3(-6.6f + i * 0.62f, KMStoreBuilder.FloorTop + 0.01f, 3.5f)),
                    store.rotation);
            }

            var controllerGo = new GameObject("CitySceneController");
            var sceneController = controllerGo.AddComponent<CitySceneController>();
            KMUtil.Set(sceneController, "m_Worlds", ui.Worlds);
            KMUtil.Set(sceneController, "m_Player", player.GetComponent<FirstPersonController>());
            KMUtil.SetArray(sceneController, "m_Plots", city.Plots);

            CreateEventSystem();

            var hudGo = new GameObject("HUD");
            var document = hudGo.AddComponent<UIDocument>();
            document.panelSettings = ui.Panel;
            document.visualTreeAsset = LoadUxml(KMPaths.StoreHudUxml);
            var hud = hudGo.AddComponent<StoreHUD>();
            KMUtil.Set(hud, "m_Fonts", ui.Fonts);
            KMUtil.Set(hud, "m_Input", player.GetComponent<PlayerInputReader>());
            KMUtil.Set(hud, "m_Interactor", player.GetComponent<PlayerInteractor>());
            KMUtil.Set(hud, "m_City", sceneController);

            KMUtil.EnsureFolder(KMPaths.Scenes);
            EditorSceneManager.SaveScene(scene, KMPaths.CityScene);
        }

        static void SetupCityLighting()
        {
            var sunGo = new GameObject("Sun");
            sunGo.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = KMUtil.Hex("#FFF2DC");
            sun.intensity = 1.35f;
            sun.shadows = LightShadows.Soft;
            RenderSettings.sun = sun;

            RenderSettings.skybox = SkyMaterial();
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.72f, 0.80f, 0.92f);
            RenderSettings.ambientEquatorColor = new Color(0.62f, 0.64f, 0.62f);
            RenderSettings.ambientGroundColor = new Color(0.38f, 0.36f, 0.32f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.80f, 0.87f, 0.95f);
            RenderSettings.fogStartDistance = 90f;
            RenderSettings.fogEndDistance = 330f;

            var volumeGo = new GameObject("GlobalVolume");
            var volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = VolumeProfileAsset();
        }

        static Material SkyMaterial()
        {
            KMUtil.EnsureFolder(KMPaths.Rendering);
            var material = AssetDatabase.LoadAssetAtPath<Material>(KMPaths.SkyboxMaterial);
            if (material == null)
            {
                var shader = Shader.Find("Skybox/Procedural");
                if (shader == null)
                    return RenderSettings.skybox;
                material = new Material(shader) { name = "KM_Sky" };
                AssetDatabase.CreateAsset(material, KMPaths.SkyboxMaterial);
            }
            material.SetFloat("_SunSize", 0.04f);
            material.SetFloat("_AtmosphereThickness", 0.8f);
            material.SetColor("_SkyTint", new Color(0.42f, 0.62f, 0.9f));
            material.SetColor("_GroundColor", new Color(0.55f, 0.58f, 0.52f));
            material.SetFloat("_Exposure", 1.25f);
            EditorUtility.SetDirty(material);
            return material;
        }

        static VolumeProfile VolumeProfileAsset()
        {
            KMUtil.EnsureFolder(KMPaths.Rendering);
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(KMPaths.VolumeProfile);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, KMPaths.VolumeProfile);
            }

            var tonemapping = GetOrAdd<Tonemapping>(profile);
            tonemapping.mode.Override(TonemappingMode.Neutral);

            var bloom = GetOrAdd<Bloom>(profile);
            bloom.threshold.Override(1f);
            bloom.intensity.Override(0.35f);
            bloom.scatter.Override(0.6f);

            var color = GetOrAdd<ColorAdjustments>(profile);
            color.postExposure.Override(0.15f);
            color.contrast.Override(6f);
            color.saturation.Override(12f);

            var vignette = GetOrAdd<Vignette>(profile);
            vignette.intensity.Override(0.18f);
            vignette.smoothness.Override(0.4f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        static T GetOrAdd<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet<T>(out var component))
                return component;
            component = profile.Add<T>(true);
            component.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(component, profile);
            return component;
        }

        // ---------- Main menu scene ----------

        public static void BuildMainMenuScene(UIAssets ui)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cameraGo = new GameObject("MenuCamera") { tag = "MainCamera" };
            var camera = cameraGo.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = KMUtil.Hex("#0A3A22");
            cameraGo.AddComponent<AudioListener>();
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;

            CreateEventSystem();

            var menuGo = new GameObject("MainMenu");
            var document = menuGo.AddComponent<UIDocument>();
            document.panelSettings = ui.Panel;
            document.visualTreeAsset = LoadUxml(KMPaths.MainMenuUxml);
            var menu = menuGo.AddComponent<MainMenuController>();
            KMUtil.Set(menu, "m_Fonts", ui.Fonts);
            KMUtil.Set(menu, "m_Worlds", ui.Worlds);

            KMUtil.EnsureFolder(KMPaths.Scenes);
            EditorSceneManager.SaveScene(scene, KMPaths.MainMenuScene);
        }

        static void CreateEventSystem()
        {
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            var module = go.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
        }

        static VisualTreeAsset LoadUxml(string path)
        {
            var asset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path);
            if (asset == null)
                throw new System.InvalidOperationException($"UXML not found at {path}");
            return asset;
        }

        // ---------- build settings ----------

        public static void SetBuildScenes()
        {
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(KMPaths.MainMenuScene, true),
                new EditorBuildSettingsScene(KMPaths.CityScene, true)
            };
        }
    }
}
