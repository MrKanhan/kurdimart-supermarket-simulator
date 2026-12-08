using System.Collections.Generic;
using KurdiMart.Customers;
using KurdiMart.Economy;
using KurdiMart.Inventory;
using KurdiMart.Net;
using KurdiMart.Player;
using KurdiMart.Store;
using KurdiMart.UI;
using KurdiMart.World;
using Unity.AI.Navigation;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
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
    /// <summary>
    /// Player, customer and network prefabs, UI assets, the City and MainMenu scenes and the build scene list.
    /// </summary>
    internal static class KMSceneBuilder
    {
        /// <summary>
        /// The shared UI assets. Each property loads the asset by path on every access, because
        /// EditorSceneManager.NewScene unloads unused assets and leaves older C# references dead
        /// (a dead reference is saved into a scene as "None").
        /// </summary>
        public sealed class UIAssets
        {
            public PanelSettings Panel => Load<PanelSettings>(KMPaths.PanelSettings);
            public PanelSettings SignPanel => Load<PanelSettings>(KMPaths.SignPanelSettings);
            public UIFontSettings Fonts => Load<UIFontSettings>(KMPaths.FontSettings);
            public WorldCatalog Worlds => Load<WorldCatalog>(KMPaths.WorldCatalog);

            static T Load<T>(string path) where T : UnityEngine.Object
            {
                var asset = AssetDatabase.LoadAssetAtPath<T>(path);
                if (asset == null)
                    throw new System.InvalidOperationException($"{typeof(T).Name} not found at {path}");
                return asset;
            }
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

            // World-space panels (the store's front sign): 1 panel pixel = 1 world unit, scaled on the object.
            var signPanel = KMUtil.LoadOrCreate<PanelSettings>(KMPaths.SignPanelSettings);
            signPanel.themeStyleSheet = theme;
            signPanel.renderMode = PanelRenderMode.WorldSpace;
            EditorUtility.SetDirty(signPanel);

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
            return new UIAssets();
        }

        // ---------- player (networked: the owner drives it, everyone else sees the avatar) ----------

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
            var listener = cameraGo.AddComponent<AudioListener>();
            var cameraData = camera.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing = true;
            cameraGo.AddComponent<CameraQualityApplier>();

            var hold = KMShapes.Group(cameraGo.transform, "HoldPoint", new Vector3(0f, -0.36f, 0.78f));

            // Simple avatar the other players see (realistic characters come with the art pass).
            var avatar = KMShapes.Group(root.transform, "Avatar", Vector3.zero);
            var cloth = KMMaterials.Solid("avatar_cloth", Color.white, 0.3f);
            var skin = KMMaterials.Solid("avatar_skin", KMUtil.Hex("#D9A27E"), 0.35f);
            var trousers = KMMaterials.Solid("avatar_trousers", KMUtil.Hex("#2F3A4A"), 0.3f);
            var a = avatar.transform;
            KMShapes.Box(a, "LegL", new Vector3(-0.17f, 0f, -0.09f), new Vector3(-0.02f, 0.88f, 0.09f), trousers, null, false);
            KMShapes.Box(a, "LegR", new Vector3(0.02f, 0f, -0.09f), new Vector3(0.17f, 0.88f, 0.09f), trousers, null, false);
            var shirt = KMShapes.Box(a, "Shirt", new Vector3(-0.23f, 0.86f, -0.13f), new Vector3(0.23f, 1.44f, 0.13f), cloth, null, false);
            var armL = KMShapes.Box(a, "ArmL", new Vector3(-0.32f, 0.82f, -0.06f), new Vector3(-0.23f, 1.42f, 0.06f), cloth, null, false);
            var armR = KMShapes.Box(a, "ArmR", new Vector3(0.23f, 0.82f, -0.06f), new Vector3(0.32f, 1.42f, 0.06f), cloth, null, false);
            Sphere(a, "Head", new Vector3(0f, 1.6f, 0f), new Vector3(0.24f, 0.27f, 0.25f), skin);
            KMShapes.Box(a, "Apron", new Vector3(-0.2f, 0.7f, 0.13f), new Vector3(0.2f, 1.36f, 0.145f), KMPalette.StoreGreen, null, false);

            var tagGo = KMShapes.Group(root.transform, "NameTag", new Vector3(0f, 2.05f, 0f));
            var nameTag = tagGo.AddComponent<WorldLabel>();
            KMUtil.Set(nameTag, "m_MaxDistance", 30f);
            KMUtil.Set(nameTag, "m_CheckOcclusion", true);
            KMUtil.Set(nameTag, "m_StyleClass", "name-tag");

            var networkObject = root.AddComponent<NetworkObject>();
            networkObject.AutoObjectParentSync = false;
            var netTransform = root.AddComponent<NetworkTransform>();
            netTransform.AuthorityMode = NetworkTransform.AuthorityModes.Owner;
            netTransform.SyncRotAngleX = false;
            netTransform.SyncRotAngleZ = false;
            netTransform.SyncScaleX = false;
            netTransform.SyncScaleY = false;
            netTransform.SyncScaleZ = false;
            netTransform.Interpolate = true;
            root.AddComponent<NavMeshModifier>().ignoreFromBuild = true;

            // Off until the network says who owns this player (NetworkPlayer turns them on for the owner).
            input.enabled = false;
            controller.enabled = false;
            interactor.enabled = false;
            camera.enabled = false;
            listener.enabled = false;

            var player = root.AddComponent<NetworkPlayer>();
            KMUtil.Set(player, "m_Input", input);
            KMUtil.Set(player, "m_Controller", controller);
            KMUtil.Set(player, "m_Interactor", interactor);
            KMUtil.Set(player, "m_Camera", camera);
            KMUtil.Set(player, "m_Listener", listener);
            KMUtil.Set(player, "m_CameraRoot", cameraRoot.transform);
            KMUtil.Set(player, "m_HoldPoint", hold.transform);
            KMUtil.Set(player, "m_Avatar", avatar);
            KMUtil.Set(player, "m_NameTag", nameTag);
            KMUtil.SetArray(player, "m_TintedRenderers", new List<Renderer>
            {
                shirt.GetComponent<Renderer>(), armL.GetComponent<Renderer>(), armR.GetComponent<Renderer>()
            });

            KMUtil.SetLayerRecursively(root, KMUtil.IgnoreRaycastLayer);
            KMUtil.Set(controller, "m_Input", input);
            KMUtil.Set(controller, "m_CameraRoot", cameraRoot.transform);
            KMUtil.Set(interactor, "m_Input", input);
            KMUtil.Set(interactor, "m_Camera", camera);
            KMUtil.Set(interactor, "m_HoldPoint", hold.transform);

            var prefab = KMUtil.SavePrefab(root, KMPaths.PlayerPrefab);
            KMNetUtil.RefreshPrefab(prefab);
            return prefab;
        }

        static GameObject Sphere(Transform parent, string name, Vector3 center, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        // ---------- customer (host moves it with a NavMeshAgent, everyone sees it through NetworkTransform) ----------

        public static GameObject BuildCustomer()
        {
            KMUtil.EnsureFolder(System.IO.Path.GetDirectoryName(KMPaths.CustomerPrefab).Replace('\\', '/'));
            var root = new GameObject("Customer");
            var (look, bubble) = BuildPerson(root, 1.35f);
            var customer = root.AddComponent<Customer>();
            KMUtil.Set(customer, "m_Bubble", bubble);
            KMUtil.Set(customer, "m_Look", look);

            var prefab = KMUtil.SavePrefab(root, KMPaths.CustomerPrefab);
            KMNetUtil.RefreshPrefab(prefab);
            return prefab;
        }

        /// <summary>A hired worker: the customer body in the green KurdiMart uniform, with a job name tag.</summary>
        public static GameObject BuildStaff()
        {
            var root = new GameObject("Staff");
            var (look, _) = BuildPerson(root, 1.7f);
            var tagGo = KMShapes.Group(root.transform, "NameTag", new Vector3(0f, 2.3f, 0f));
            var nameTag = tagGo.AddComponent<WorldLabel>();
            KMUtil.Set(nameTag, "m_MaxDistance", 18f);
            KMUtil.Set(nameTag, "m_CheckOcclusion", true);
            KMUtil.Set(nameTag, "m_StyleClass", "name-tag");
            // Workers never block the crosshair (shelves and customers behind them stay usable).
            KMUtil.SetLayerRecursively(root, KMUtil.IgnoreRaycastLayer);

            var member = root.AddComponent<KurdiMart.Staff.StaffMember>();
            KMUtil.Set(member, "m_Look", look);
            KMUtil.Set(member, "m_NameTag", nameTag);

            var prefab = KMUtil.SavePrefab(root, KMPaths.StaffPrefab);
            KMNetUtil.RefreshPrefab(prefab);
            return prefab;
        }

        /// <summary>A spill (puddle) or trash (crumpled bags and a can) on the floor; Use cleans it.</summary>
        public static GameObject BuildMess()
        {
            KMUtil.EnsureFolder(KMPaths.StorePrefabs);
            var root = new GameObject("Mess");
            var spill = KMShapes.Group(root.transform, "Spill", Vector3.zero);
            var puddle = KMMaterials.Solid("mess_puddle", KMUtil.Hex("#9C6B2F"), 0.9f);
            KMShapes.Cylinder(spill.transform, "Puddle", new Vector3(0f, 0.004f, 0f), 0.85f, 0.008f, puddle);
            KMShapes.Cylinder(spill.transform, "Splash", new Vector3(0.32f, 0.005f, 0.18f), 0.35f, 0.008f, puddle);
            var trash = KMShapes.Group(root.transform, "Trash", Vector3.zero);
            var paper = KMMaterials.Solid("mess_paper", KMUtil.Hex("#ECE6D6"), 0.2f);
            var bag = KMMaterials.Solid("mess_bag", KMUtil.Hex("#3E8E5A"), 0.5f);
            KMShapes.BoxAt(trash.transform, "Paper", new Vector3(-0.12f, 0.05f, 0.05f), new Vector3(0.16f, 0.1f, 0.14f), Quaternion.Euler(12f, 30f, 8f), paper, null, false);
            KMShapes.BoxAt(trash.transform, "Bag", new Vector3(0.14f, 0.05f, -0.06f), new Vector3(0.22f, 0.1f, 0.18f), Quaternion.Euler(-10f, -20f, 14f), bag, null, false);
            KMShapes.Cylinder(trash.transform, "Can", new Vector3(0.02f, 0f, 0.2f), 0.07f, 0.12f, KMPalette.CanSilver);
            trash.SetActive(false);

            var trigger = root.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, 0.15f, 0f);
            trigger.size = new Vector3(0.9f, 0.3f, 0.9f);
            var networkObject = root.AddComponent<NetworkObject>();
            networkObject.AutoObjectParentSync = false;
            root.AddComponent<NavMeshModifier>().ignoreFromBuild = true;

            var mess = root.AddComponent<KurdiMart.Cleaning.Mess>();
            KMUtil.Set(mess, "m_SpillVisual", spill);
            KMUtil.Set(mess, "m_TrashVisual", trash);

            var prefab = KMUtil.SavePrefab(root, KMPaths.MessPrefab);
            KMNetUtil.RefreshPrefab(prefab);
            return prefab;
        }

        /// <summary>
        /// A walking person moved by the host (NavMeshAgent) and seen by everyone (NetworkTransform):
        /// box body with hair and headwear options, a speech bubble and CustomerLook for colors.
        /// </summary>
        static (CustomerLook look, WorldLabel bubble) BuildPerson(GameObject root, float speed)
        {
            var cloth = KMMaterials.Solid("customer_cloth", Color.white, 0.3f);
            var skin = KMMaterials.Solid("customer_skin", Color.white, 0.35f);
            var hair = KMMaterials.Solid("customer_hair", Color.white, 0.2f);
            var sash = KMMaterials.Solid("customer_sash", KMUtil.Hex("#B8863B"), 0.3f);
            var jamana = KMMaterials.Solid("customer_jamana", KMUtil.Hex("#E8E2D6"), 0.3f);
            var scarf = KMMaterials.Solid("customer_scarf", KMUtil.Hex("#5C3D6E"), 0.25f);
            var cap = KMMaterials.Solid("customer_cap", KMUtil.Hex("#1F2A44"), 0.3f);

            var bodyGo = KMShapes.Group(root.transform, "Body", Vector3.zero);
            var b = bodyGo.transform;

            Transform Limb(string name, Vector3 pivot, Vector3 min, Vector3 max, Material material, List<Renderer> list)
            {
                var limb = KMShapes.Group(b, name, pivot).transform;
                list.Add(KMShapes.Box(limb, "Mesh", min, max, material, null, false).GetComponent<Renderer>());
                return limb;
            }

            var tops = new List<Renderer>();
            var bottoms = new List<Renderer>();
            var skins = new List<Renderer>();
            var hairs = new List<Renderer>();

            var legL = Limb("LegL", new Vector3(-0.1f, 0.9f, 0f), new Vector3(-0.075f, -0.9f, -0.085f), new Vector3(0.075f, 0f, 0.085f), cloth, bottoms);
            var legR = Limb("LegR", new Vector3(0.1f, 0.9f, 0f), new Vector3(-0.075f, -0.9f, -0.085f), new Vector3(0.075f, 0f, 0.085f), cloth, bottoms);
            bottoms.Add(KMShapes.Box(b, "Hips", new Vector3(-0.19f, 0.82f, -0.11f), new Vector3(0.19f, 0.95f, 0.11f), cloth, null, false).GetComponent<Renderer>());
            tops.Add(KMShapes.Box(b, "Torso", new Vector3(-0.22f, 0.93f, -0.12f), new Vector3(0.22f, 1.44f, 0.12f), cloth, null, false).GetComponent<Renderer>());
            var armL = Limb("ArmL", new Vector3(-0.28f, 1.41f, 0f), new Vector3(-0.05f, -0.58f, -0.05f), new Vector3(0.05f, 0f, 0.05f), cloth, tops);
            var armR = Limb("ArmR", new Vector3(0.28f, 1.41f, 0f), new Vector3(-0.05f, -0.58f, -0.05f), new Vector3(0.05f, 0f, 0.05f), cloth, tops);
            skins.Add(KMShapes.Box(armL, "Hand", new Vector3(-0.04f, -0.68f, -0.04f), new Vector3(0.04f, -0.58f, 0.04f), skin, null, false).GetComponent<Renderer>());
            skins.Add(KMShapes.Box(armR, "Hand", new Vector3(-0.04f, -0.68f, -0.04f), new Vector3(0.04f, -0.58f, 0.04f), skin, null, false).GetComponent<Renderer>());
            skins.Add(KMShapes.Box(b, "Neck", new Vector3(-0.05f, 1.43f, -0.05f), new Vector3(0.05f, 1.5f, 0.05f), skin, null, false).GetComponent<Renderer>());
            skins.Add(Sphere(b, "Head", new Vector3(0f, 1.6f, 0f), new Vector3(0.23f, 0.26f, 0.24f), skin).GetComponent<Renderer>());
            hairs.Add(Sphere(b, "Hair", new Vector3(0f, 1.655f, -0.015f), new Vector3(0.245f, 0.18f, 0.25f), hair).GetComponent<Renderer>());
            KMShapes.Box(b, "EyeL", new Vector3(-0.065f, 1.61f, 0.112f), new Vector3(-0.035f, 1.63f, 0.118f), KMPalette.Dark, null, false);
            KMShapes.Box(b, "EyeR", new Vector3(0.035f, 1.61f, 0.112f), new Vector3(0.065f, 1.63f, 0.118f), KMPalette.Dark, null, false);

            // Kurdish shal-u-shapik sash (shown with the matching suit colors).
            var sashGo = KMShapes.Box(b, "Sash", new Vector3(-0.235f, 0.86f, -0.135f), new Vector3(0.235f, 1.0f, 0.135f), sash, null, false);

            var headwear = new List<GameObject>();
            var capGo = KMShapes.Group(b, "Cap", Vector3.zero);
            KMShapes.Cylinder(capGo.transform, "Crown", new Vector3(0f, 1.66f, -0.01f), 0.25f, 0.08f, cap);
            KMShapes.Box(capGo.transform, "Brim", new Vector3(-0.09f, 1.66f, 0.08f), new Vector3(0.09f, 1.675f, 0.2f), cap, null, false);
            headwear.Add(capGo);
            var jamanaGo = KMShapes.Group(b, "Jamana", Vector3.zero);
            KMShapes.Cylinder(jamanaGo.transform, "Wrap", new Vector3(0f, 1.64f, -0.005f), 0.27f, 0.11f, jamana);
            headwear.Add(jamanaGo);
            var scarfGo = KMShapes.Group(b, "Scarf", Vector3.zero);
            Sphere(scarfGo.transform, "Cover", new Vector3(0f, 1.62f, -0.03f), new Vector3(0.27f, 0.3f, 0.27f), scarf);
            KMShapes.Box(scarfGo.transform, "Drape", new Vector3(-0.13f, 1.38f, -0.15f), new Vector3(0.13f, 1.56f, -0.02f), scarf, null, false);
            headwear.Add(scarfGo);
            foreach (var go in headwear)
                go.SetActive(false);
            sashGo.SetActive(false);

            var bubbleGo = KMShapes.Group(root.transform, "Bubble", new Vector3(0f, 2.05f, 0f));
            var bubble = bubbleGo.AddComponent<WorldLabel>();
            KMUtil.Set(bubble, "m_MaxDistance", 14f);
            KMUtil.Set(bubble, "m_CheckOcclusion", true);
            KMUtil.Set(bubble, "m_StyleClass", "bubble");

            var collider = root.AddComponent<CapsuleCollider>();
            collider.center = new Vector3(0f, 0.9f, 0f);
            collider.radius = 0.28f;
            collider.height = 1.8f;
            var rigidbody = root.AddComponent<Rigidbody>();
            rigidbody.isKinematic = true;
            rigidbody.useGravity = false;

            var agent = root.AddComponent<UnityEngine.AI.NavMeshAgent>();
            agent.radius = 0.3f;
            agent.height = 1.8f;
            agent.speed = speed;
            agent.angularSpeed = 420f;
            agent.acceleration = 8f;
            agent.stoppingDistance = 0.1f;
            agent.autoBraking = true;
            agent.obstacleAvoidanceType = UnityEngine.AI.ObstacleAvoidanceType.MedQualityObstacleAvoidance;

            var networkObject = root.AddComponent<NetworkObject>();
            networkObject.AutoObjectParentSync = false;
            var netTransform = root.AddComponent<NetworkTransform>();
            netTransform.AuthorityMode = NetworkTransform.AuthorityModes.Server;
            netTransform.SyncRotAngleX = false;
            netTransform.SyncRotAngleZ = false;
            netTransform.SyncScaleX = false;
            netTransform.SyncScaleY = false;
            netTransform.SyncScaleZ = false;
            root.AddComponent<NavMeshModifier>().ignoreFromBuild = true;

            var look = root.AddComponent<CustomerLook>();
            KMUtil.SetArray(look, "m_Skin", skins);
            KMUtil.SetArray(look, "m_Top", tops);
            KMUtil.SetArray(look, "m_Bottom", bottoms);
            KMUtil.SetArray(look, "m_Hair", hairs);
            KMUtil.SetArray(look, "m_Headwear", headwear);
            KMUtil.Set(look, "m_Sash", sashGo);
            KMUtil.Set(look, "m_LeftLeg", legL);
            KMUtil.Set(look, "m_RightLeg", legR);
            KMUtil.Set(look, "m_LeftArm", armL);
            KMUtil.Set(look, "m_RightArm", armR);
            KMUtil.Set(look, "m_Body", b);
            KMUtil.Set(look, "m_Bubble", bubble);

            // Realistic avatar (Rocketbox), shown instead of the placeholder body when available.
            var library = AssetDatabase.LoadAssetAtPath<CharacterLibrary>(KMPaths.ScriptableObjects + "/CharacterLibrary.asset");
            if (library != null)
            {
                var avatarRoot = KMShapes.Group(root.transform, "Avatar", Vector3.zero);
                KMUtil.Set(look, "m_Library", library);
                KMUtil.Set(look, "m_AvatarRoot", avatarRoot.transform);
                KMUtil.Set(look, "m_PlaceholderBody", bodyGo);
            }
            return (look, bubble);
        }

        // ---------- network root (NetworkManager + transport + LAN discovery + GameNetwork) ----------

        public static GameObject BuildNetworkRoot(ProductCatalog catalog, NetworkPrefabsList prefabs)
        {
            KMUtil.EnsureFolder(KMPaths.NetPrefabs);
            var root = new GameObject("NetworkRoot");
            var game = root.AddComponent<GameNetwork>();
            var manager = root.GetComponent<NetworkManager>();
            var transport = root.GetComponent<UnityTransport>();
            if (manager.NetworkConfig == null)
                manager.NetworkConfig = new NetworkConfig();
            var config = manager.NetworkConfig;
            config.NetworkTransport = transport;
            config.ConnectionApproval = true;
            config.EnableSceneManagement = true;
            config.PlayerPrefab = null;
            config.TickRate = 30;
            config.Prefabs.NetworkPrefabsLists = new List<NetworkPrefabsList> { prefabs };
            KMUtil.Set(game, "m_Catalog", catalog);
            return KMUtil.SavePrefab(root, KMPaths.NetworkRootPrefab);
        }

        static void AddBootstrap(bool autoStartSolo)
        {
            var go = new GameObject("NetworkBootstrap");
            var bootstrap = go.AddComponent<NetworkBootstrap>();
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(KMPaths.NetworkRootPrefab);
            if (root == null)
                throw new System.InvalidOperationException($"NetworkRoot prefab not found at {KMPaths.NetworkRootPrefab}");
            KMUtil.Set(bootstrap, "m_NetworkRootPrefab", root.GetComponent<GameNetwork>());
            KMUtil.Set(bootstrap, "m_AutoStartSolo", autoStartSolo);
        }

        // ---------- City scene ----------

        public static void BuildCityScene(UIAssets ui)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // NewScene unloads unused assets: load everything created earlier in this build by path.
            var storePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(KMPaths.StorePrefab);
            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(KMPaths.PlayerPrefab);
            var customerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(KMPaths.CustomerPrefab);
            var catalog = AssetDatabase.LoadAssetAtPath<ProductCatalog>(KMPaths.ProductCatalogAsset);
            if (storePrefab == null || playerPrefab == null || customerPrefab == null || catalog == null)
                throw new System.InvalidOperationException("Build the store, player, customer and product catalog before the City scene.");
            var sun = SetupCityLighting();

            var city = KMCityBuilder.Build(storePrefab);
            if (city.PlayerPlot == null || city.PlayerPlot.SpawnPoint == null || city.PlayerStore == null)
                throw new System.InvalidOperationException("City has no player plot with a store and a spawn point.");
            var plot = city.PlayerPlot.transform;
            var store = city.PlayerStore;

            AddBootstrap(true);

            // Shows the store front until the local player exists.
            var waitingGo = new GameObject("WaitingCamera") { tag = "MainCamera" };
            waitingGo.transform.position = plot.TransformPoint(new Vector3(-6f, 4.2f, -9.5f));
            waitingGo.transform.LookAt(plot.TransformPoint(new Vector3(0f, 2.4f, 4f)));
            var waitingCamera = waitingGo.AddComponent<Camera>();
            waitingCamera.fieldOfView = 60f;
            waitingCamera.nearClipPlane = 0.1f;
            waitingCamera.farClipPlane = 320f;
            waitingCamera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            waitingGo.AddComponent<AudioListener>();
            waitingGo.AddComponent<CameraQualityApplier>();
            waitingGo.AddComponent<WaitingCamera>();

            // The store's game state lives on one in-scene NetworkObject next to the player's plot.
            var managerGo = new GameObject("StoreManager");
            managerGo.transform.SetPositionAndRotation(plot.position, plot.rotation);
            var managerNet = managerGo.AddComponent<NetworkObject>();
            managerNet.AutoObjectParentSync = false;
            managerNet.SynchronizeTransform = false;

            var delivery = managerGo.AddComponent<DeliveryService>();
            KMUtil.Set(delivery, "m_DropArea", FindChild(store, KMStoreBuilder.DeliveryDropName));
            KMUtil.Set(delivery, "m_AreaSize", new Vector2(3f, 1.6f));

            var state = managerGo.AddComponent<StoreState>();
            KMUtil.Set(state, "m_Catalog", catalog);
            KMUtil.Set(state, "m_Delivery", delivery);

            var spawner = managerGo.AddComponent<PlayerSpawner>();
            KMUtil.Set(spawner, "m_PlayerPrefab", playerPrefab.GetComponent<NetworkObject>());
            KMUtil.Set(spawner, "m_SpawnPoint", city.PlayerPlot.SpawnPoint);

            // Walkable area: the store, its forecourt and the sidewalk in front of the neighbors.
            var surface = managerGo.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Volume;
            // z from -5 to 21: forecourt, store and the back hall (upgrade).
            surface.center = new Vector3(0f, 2f, 8f);
            surface.size = new Vector3(36f, 6f, 26f);
            surface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = ~0;

            var points = KMShapes.Group(managerGo.transform, "CustomerPoints", Vector3.zero).transform;
            var west = KMShapes.Group(points, "SidewalkWest", new Vector3(-16.5f, 0f, -2.6f), 90f).transform;
            var east = KMShapes.Group(points, "SidewalkEast", new Vector3(16.5f, 0f, -2.6f), -90f).transform;

            var customers = managerGo.AddComponent<CustomerSpawner>();
            KMUtil.Set(customers, "m_CustomerPrefab", customerPrefab.GetComponent<Customer>());
            KMUtil.Set(customers, "m_Surface", surface);
            KMUtil.SetArray(customers, "m_SpawnPoints", new List<Transform> { west, east });
            KMUtil.SetArray(customers, "m_ExitPoints", new List<Transform> { west, east });
            KMUtil.Set(customers, "m_EntranceOutside", FindChild(store, KMStoreBuilder.EntranceOutsideName));
            KMUtil.Set(customers, "m_EntranceInside", FindChild(store, KMStoreBuilder.EntranceInsideName));

            // Phase 5: licenses/upgrades/staff, tasks, messes, workers and home deliveries.
            var progression = AssetDatabase.LoadAssetAtPath<KurdiMart.Progression.ProgressionCatalog>(KMPaths.ProgressionCatalogAsset);
            var staffPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(KMPaths.StaffPrefab);
            var messPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(KMPaths.MessPrefab);
            if (progression == null || staffPrefab == null || messPrefab == null)
                throw new System.InvalidOperationException("Build the progression catalog, staff and mess prefabs before the City scene.");
            var upgrades = managerGo.AddComponent<KurdiMart.Progression.StoreUpgrades>();
            KMUtil.Set(upgrades, "m_Catalog", progression);
            KMUtil.Set(upgrades, "m_CustomerSpawner", customers);
            var tasks = managerGo.AddComponent<KurdiMart.Progression.TaskBoard>();
            KMUtil.Set(tasks, "m_Catalog", progression);
            var messes = managerGo.AddComponent<KurdiMart.Cleaning.MessSpawner>();
            KMUtil.Set(messes, "m_Prefab", messPrefab.GetComponent<KurdiMart.Cleaning.Mess>());
            var idle = KMShapes.Group(managerGo.transform, "StaffIdlePoints", Vector3.zero).transform;
            var restockerIdle = KMShapes.Group(idle, "Restocker", new Vector3(-5.5f, KMStoreBuilder.FloorTop, 5.2f)).transform;
            var cleanerIdle = KMShapes.Group(idle, "Cleaner", new Vector3(-2f, KMStoreBuilder.FloorTop, 5.8f)).transform;
            var staff = managerGo.AddComponent<KurdiMart.Staff.StaffManager>();
            KMUtil.Set(staff, "m_Prefab", staffPrefab.GetComponent<KurdiMart.Staff.StaffMember>());
            KMUtil.Set(staff, "m_Customers", customers);
            KMUtil.SetArray(staff, "m_IdlePoints", new List<Transform> { restockerIdle, cleanerIdle });
            managerGo.AddComponent<KurdiMart.Delivery.HomeDeliveryService>();

            // Sun and sky follow the store clock; the forecourt lights come on in the evening.
            var dayGo = new GameObject("DayCycle");
            var day = dayGo.AddComponent<DayLighting>();
            KMUtil.Set(day, "m_Sun", sun);
            KMUtil.Set(day, "m_Sky", RenderSettings.skybox);
            KMUtil.Set(day, "m_DaySky", KMRealistic.Sky(KMRealistic.SkyDay));
            KMUtil.Set(day, "m_SunsetSky", KMRealistic.Sky(KMRealistic.SkySunset));
            KMUtil.Set(day, "m_NightSky", KMRealistic.Sky(KMRealistic.SkyNight));
            KMUtil.Edit(day, so =>
            {
                var gradient = new Gradient();
                gradient.SetKeys(
                    new[]
                    {
                        new GradientColorKey(KMUtil.Hex("#FFF4E0"), 0f), new GradientColorKey(KMUtil.Hex("#FFC98A"), 0.6f),
                        new GradientColorKey(KMUtil.Hex("#FF8A4C"), 1f)
                    },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
                so.FindProperty("m_SunColor").gradientValue = gradient;
                so.FindProperty("m_SunIntensity").animationCurveValue = AnimationCurve.EaseInOut(0f, 0.04f, 1f, 1f);
            });
            var nightLights = new List<Light>();
            var nightGroup = FindChild(store, KMStoreBuilder.NightLightsName);
            if (nightGroup != null)
                nightLights.AddRange(nightGroup.GetComponentsInChildren<Light>(true));
            KMUtil.SetArray(day, "m_NightLights", nightLights);

            var controllerGo = new GameObject("CitySceneController");
            var sceneController = controllerGo.AddComponent<CitySceneController>();
            KMUtil.Set(sceneController, "m_Worlds", ui.Worlds);
            KMUtil.SetArray(sceneController, "m_Plots", city.Plots);

            CreateEventSystem();

            var hudGo = new GameObject("HUD");
            var document = hudGo.AddComponent<UIDocument>();
            document.panelSettings = ui.Panel;
            document.visualTreeAsset = LoadUxml(KMPaths.StoreHudUxml);
            var hud = hudGo.AddComponent<StoreHUD>();
            KMUtil.Set(hud, "m_Fonts", ui.Fonts);
            KMUtil.Set(hud, "m_City", sceneController);

            KMUtil.EnsureFolder(KMPaths.Scenes);
            EditorSceneManager.SaveScene(scene, KMPaths.CityScene);
        }

        static Transform FindChild(Transform root, string name)
        {
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == name)
                    return child;
            }
            throw new System.InvalidOperationException($"'{name}' not found under {root.name}");
        }

        /// <summary>
        /// In-scene NetworkObjects get their ids from the saved scene asset, so this runs after both
        /// scenes are saved and listed in the build settings: reopen, generate the ids, save again.
        /// </summary>
        public static void FinalizeNetworkScenes()
        {
            foreach (var path in new[] { KMPaths.CityScene, KMPaths.MainMenuScene })
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                var count = KMNetUtil.RefreshScene(scene);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Debug.Log($"[KurdiMart] {scene.name}: {count} in-scene NetworkObject(s) ready.");
            }
        }

        static Light SetupCityLighting()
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
            var daySky = KMRealistic.Sky(KMRealistic.SkyDay);
            if (daySky != null)
            {
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = daySky;
                RenderSettings.reflectionIntensity = 1f;
            }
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
            return sun;
        }

        static Material SkyMaterial()
        {
            KMUtil.EnsureFolder(KMPaths.Rendering);
            // HDRI sky that DayLighting crossfades (day, sunset, night).
            var shader = Shader.Find("KurdiMart/SkyBlend");
            if (shader == null)
                return RenderSettings.skybox;
            var material = AssetDatabase.LoadAssetAtPath<Material>(KMPaths.SkyboxMaterial);
            if (material == null)
            {
                material = new Material(shader) { name = "KM_Sky" };
                AssetDatabase.CreateAsset(material, KMPaths.SkyboxMaterial);
            }
            material.shader = shader;
            var day = KMRealistic.Sky(KMRealistic.SkyDay);
            material.SetTexture("_TexA", day);
            material.SetTexture("_TexB", day);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_Exposure", 1f);
            material.SetFloat("_Rotation", 0f);
            material.SetColor("_Tint", Color.white);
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
            // Filmic look for the realistic art.
            tonemapping.mode.Override(TonemappingMode.ACES);

            var bloom = GetOrAdd<Bloom>(profile);
            bloom.threshold.Override(1.1f);
            bloom.intensity.Override(0.25f);
            bloom.scatter.Override(0.65f);

            var color = GetOrAdd<ColorAdjustments>(profile);
            color.postExposure.Override(0.35f);
            color.contrast.Override(8f);
            color.saturation.Override(6f);

            var white = GetOrAdd<WhiteBalance>(profile);
            white.temperature.Override(4f);

            var vignette = GetOrAdd<Vignette>(profile);
            vignette.intensity.Override(0.2f);
            vignette.smoothness.Override(0.45f);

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
            AddBootstrap(false);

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
