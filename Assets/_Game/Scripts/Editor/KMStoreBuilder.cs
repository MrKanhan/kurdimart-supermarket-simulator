using System.Collections.Generic;
using KurdiMart.Checkout;
using KurdiMart.Inventory;
using KurdiMart.Shelves;
using KurdiMart.World;
using UnityEditor;
using UnityEngine;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// The player's supermarket: shelf unit, checkout counter and the store building (16 x 12 m).
    /// Store prefab frame: origin at the front-center at ground level, +z goes into the store,
    /// the street side (glass front and door) faces -z.
    /// </summary>
    internal static class KMStoreBuilder
    {
        public const float Width = 16f;
        public const float Depth = 12f;
        public const float WallHeight = 4.2f;
        public const float FloorTop = 0.05f;

        const float k_Wall = 0.2f;
        static readonly float[] s_BoardTops = { 0.12f, 0.55f, 0.98f, 1.41f };

        public sealed class Result
        {
            public GameObject ShelfPrefab;
            public GameObject CounterPrefab;
            public GameObject StorePrefab;
        }

        public static Result Build(IList<ProductDefinition> products)
        {
            KMUtil.EnsureFolder(KMPaths.StorePrefabs);
            var result = new Result
            {
                ShelfPrefab = BuildShelf(),
                CounterPrefab = BuildCounter()
            };
            result.StorePrefab = BuildStore(result.ShelfPrefab, result.CounterPrefab, products);
            return result;
        }

        // ---------- shelf unit: 2.0 x 1.8 x 0.5 m, 4 boards x 2 sections, front = +z ----------

        static GameObject BuildShelf()
        {
            var root = new GameObject("Shelf_Standard");
            var t = root.transform;
            var visual = KMShapes.Group(t, "Visual", Vector3.zero).transform;
            var metal = KMPalette.ShelfMetal;
            var green = KMPalette.StoreGreen;

            KMShapes.Box(visual, "Base", new Vector3(-1f, 0f, -0.25f), new Vector3(1f, 0.1f, 0.25f), green, null, false);
            KMShapes.Box(visual, "Back", new Vector3(-0.97f, 0.1f, -0.25f), new Vector3(0.97f, 1.8f, -0.22f), metal, null, false);
            KMShapes.Box(visual, "SideLeft", new Vector3(-1f, 0f, -0.25f), new Vector3(-0.97f, 1.84f, 0.25f), green, null, false);
            KMShapes.Box(visual, "SideRight", new Vector3(0.97f, 0f, -0.25f), new Vector3(1f, 1.84f, 0.25f), green, null, false);
            KMShapes.Box(visual, "Top", new Vector3(-1f, 1.8f, -0.25f), new Vector3(1f, 1.84f, 0.25f), green, null, false);

            var sections = new List<ShelfSection>();
            for (var i = 0; i < s_BoardTops.Length; i++)
            {
                var top = s_BoardTops[i];
                KMShapes.Box(visual, $"Board{i}", new Vector3(-0.97f, top - 0.025f, -0.22f), new Vector3(0.97f, top, 0.25f), metal, null, false);
                KMShapes.Box(visual, $"PriceStrip{i}", new Vector3(-0.97f, top - 0.05f, 0.25f), new Vector3(0.97f, top, 0.262f), KMPalette.PriceStrip, null, false);

                var height = i < s_BoardTops.Length - 1 ? 0.4f : 0.38f;
                for (var side = 0; side < 2; side++)
                {
                    var x = side == 0 ? -0.48f : 0.48f;
                    var go = new GameObject($"Section{i}{(side == 0 ? "L" : "R")}");
                    go.transform.SetParent(t, false);
                    go.transform.localPosition = new Vector3(x, top, 0.015f);
                    var size = new Vector3(0.94f, height, 0.47f);
                    var section = go.AddComponent<ShelfSection>();
                    KMUtil.Set(section, "m_Size", size);
                    KMUtil.Set(section, "m_MaxRows", 4);
                    KMUtil.Set(section, "m_MaxLayers", 2);
                    var trigger = go.GetComponent<BoxCollider>();
                    trigger.isTrigger = true;
                    trigger.size = size;
                    trigger.center = new Vector3(0f, size.y * 0.5f, 0f);
                    sections.Add(section);
                }
            }

            // Solid body for the player and boxes, on Ignore Raycast so aiming reaches the sections.
            var blocker = KMShapes.InvisibleBox(t, "Blocker", new Vector3(0f, 0.92f, 0f), new Vector3(2f, 1.84f, 0.5f));
            blocker.layer = KMUtil.IgnoreRaycastLayer;

            var shelf = root.AddComponent<Shelf>();
            KMUtil.SetArray(shelf, "m_Sections", sections);
            KMUtil.MakeStatic(root);
            return KMUtil.SavePrefab(root, KMPaths.ShelfPrefab);
        }

        // ---------- checkout counter: long side along z, cashier on +x, customers on -x ----------

        static GameObject BuildCounter()
        {
            var root = new GameObject("Checkout_Counter");
            var t = root.transform;

            KMShapes.Box(t, "Body", new Vector3(-0.35f, 0f, -1.1f), new Vector3(0.35f, 0.9f, 1.1f), KMPalette.StoreGreen, null, true);
            KMShapes.Box(t, "Top", new Vector3(-0.4f, 0.9f, -1.15f), new Vector3(0.4f, 0.95f, 1.15f), KMPalette.CounterTop, null, true);
            KMShapes.Box(t, "Belt", new Vector3(-0.3f, 0.95f, -1.05f), new Vector3(0.3f, 0.965f, 0.15f), KMPalette.Dark, null, false);
            KMShapes.Box(t, "ScannerGlass", new Vector3(-0.14f, 0.95f, 0.22f), new Vector3(0.14f, 0.97f, 0.42f), KMPalette.CarGlass, null, false);

            var register = KMShapes.Group(t, "Register", new Vector3(0.12f, 0.95f, 0.75f)).transform;
            KMShapes.Box(register, "Drawer", new Vector3(-0.2f, 0f, -0.22f), new Vector3(0.2f, 0.12f, 0.22f), KMPalette.RegisterBody, null, true);
            KMShapes.Box(register, "Pole", new Vector3(-0.02f, 0.12f, -0.02f), new Vector3(0.02f, 0.32f, 0.02f), KMPalette.Metal, null, false);
            KMShapes.Box(register, "Monitor", new Vector3(-0.02f, 0.3f, -0.16f), new Vector3(0.03f, 0.52f, 0.16f), KMPalette.RegisterBody, null, true);
            KMShapes.Box(register, "MonitorScreen", new Vector3(0.03f, 0.32f, -0.14f), new Vector3(0.035f, 0.5f, 0.14f), KMPalette.RegisterScreen, null, false);
            KMShapes.Box(register, "CustomerDisplay", new Vector3(-0.07f, 0.3f, -0.08f), new Vector3(-0.02f, 0.4f, 0.08f), KMPalette.RegisterScreen, null, false);

            KMShapes.Box(t, "CardTerminal", new Vector3(-0.36f, 0.95f, 0.85f), new Vector3(-0.24f, 1.0f, 1.0f), KMPalette.Dark, null, false);
            KMShapes.Box(t, "BagShelf", new Vector3(-0.38f, 0.55f, 0.3f), new Vector3(-0.35f, 0.6f, 1.05f), KMPalette.Metal, null, false);

            var cashier = KMShapes.Group(t, "CashierPoint", new Vector3(0.95f, 0f, 0.7f), -90f);
            var queue = KMShapes.Group(t, "QueueStart", new Vector3(-0.95f, 0f, 0.4f), 90f);

            var cashRegister = root.AddComponent<CashRegister>();
            KMUtil.Set(cashRegister, "m_CashierPoint", cashier.transform);
            KMUtil.Set(cashRegister, "m_QueueStart", queue.transform);

            KMUtil.MakeStatic(root);
            return KMUtil.SavePrefab(root, KMPaths.CounterPrefab);
        }

        // ---------- the store building ----------

        static GameObject BuildStore(GameObject shelfPrefab, GameObject counterPrefab, IList<ProductDefinition> products)
        {
            var root = new GameObject("Store_KurdiMart");
            var t = root.transform;
            var hx = Width / 2;
            var h = WallHeight;
            var white = KMPalette.StoreWhite;
            var green = KMPalette.StoreGreen;

            // Floor and walls.
            var shell = KMShapes.Group(t, "Building", Vector3.zero).transform;
            KMShapes.Box(shell, "Floor", new Vector3(-hx, -0.15f, 0f), new Vector3(hx, FloorTop, Depth), KMPalette.Concrete, KMPalette.StoreFloor);
            KMShapes.Box(shell, "WallBack", new Vector3(-hx, 0f, Depth - k_Wall), new Vector3(hx, h, Depth), white);
            KMShapes.Box(shell, "WallLeft", new Vector3(-hx, 0f, 0f), new Vector3(-hx + k_Wall, h, Depth - k_Wall), white);
            KMShapes.Box(shell, "WallRight", new Vector3(hx - k_Wall, 0f, 0f), new Vector3(hx, h, Depth - k_Wall), white);
            KMShapes.Box(shell, "SkirtingBack", new Vector3(-hx + k_Wall, FloorTop, Depth - k_Wall - 0.02f), new Vector3(hx - k_Wall, FloorTop + 0.15f, Depth - k_Wall), green, null, false);
            KMShapes.Box(shell, "SkirtingLeft", new Vector3(-hx + k_Wall, FloorTop, k_Wall), new Vector3(-hx + k_Wall + 0.02f, FloorTop + 0.15f, Depth - k_Wall), green, null, false);
            KMShapes.Box(shell, "SkirtingRight", new Vector3(hx - k_Wall - 0.02f, FloorTop, k_Wall), new Vector3(hx - k_Wall, FloorTop + 0.15f, Depth - k_Wall), green, null, false);
            KMShapes.Box(shell, "GreenBandBack", new Vector3(-hx - 0.05f, h - 0.5f, Depth), new Vector3(hx + 0.05f, h + 0.3f, Depth + 0.05f), green, null, false);
            KMShapes.Box(shell, "GreenBandLeft", new Vector3(-hx - 0.05f, h - 0.5f, -0.05f), new Vector3(-hx, h + 0.3f, Depth), green, null, false);
            KMShapes.Box(shell, "GreenBandRight", new Vector3(hx, h - 0.5f, -0.05f), new Vector3(hx + 0.05f, h + 0.3f, Depth), green, null, false);

            BuildFront(shell, hx, h);

            // Ceiling, lights and roof.
            KMShapes.Box(shell, "Ceiling", new Vector3(-hx, h, 0f), new Vector3(hx, h + 0.12f, Depth), KMPalette.Ceiling, KMPalette.Roof);
            BuildRoof(shell, hx, h);
            BuildLights(t, h);

            // Awnings and sign over the glass front.
            BuildAwning(shell, -7.4f, -1.7f, h);
            BuildAwning(shell, 1.7f, 7.4f, h);
            BuildSign(shell, h);

            // Entrance mat.
            KMShapes.Box(shell, "EntranceMat", new Vector3(-1.4f, FloorTop, 0.35f), new Vector3(1.4f, FloorTop + 0.01f, 1.9f), KMPalette.StoreGreen, null, false);

            // Interior: 12 shelf units (4 on the back wall, 2 double-sided gondolas), checkout, pallet, trash bin.
            var interior = KMShapes.Group(t, "Interior", Vector3.zero).transform;
            var shelves = KMShapes.Group(interior, "Shelves", Vector3.zero).transform;
            var backZ = Depth - k_Wall - 0.25f;
            for (var i = 0; i < 4; i++)
                PlaceInstance(shelfPrefab, shelves, $"Shelf_Back{i + 1}", new Vector3(-3f + i * 2f, FloorTop, backZ), 180f);
            PlaceGondola(shelfPrefab, shelves, "A", -4f);
            PlaceGondola(shelfPrefab, shelves, "B", 1f);

            PlaceInstance(counterPrefab, interior, "Checkout", new Vector3(3.55f, FloorTop, 2.6f), 0f);

            BuildPallet(interior, products);
            BuildTrashBin(interior);

            // Everything is static except the moving door.
            BuildDoor(t);
            KMUtil.MakeStatic(shell.gameObject);
            KMUtil.MakeStatic(interior.gameObject);

            return KMUtil.SavePrefab(root, KMPaths.StorePrefab);
        }

        static void PlaceGondola(GameObject shelfPrefab, Transform parent, string id, float x)
        {
            for (var i = 0; i < 2; i++)
            {
                var z = 5.5f + i * 2f;
                PlaceInstance(shelfPrefab, parent, $"Gondola{id}_West{i + 1}", new Vector3(x - 0.25f, FloorTop, z), -90f);
                PlaceInstance(shelfPrefab, parent, $"Gondola{id}_East{i + 1}", new Vector3(x + 0.25f, FloorTop, z), 90f);
            }
        }

        public static GameObject PlaceInstance(GameObject prefab, Transform parent, string name, Vector3 localPosition, float yaw)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            instance.name = name;
            instance.transform.localPosition = localPosition;
            instance.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return instance;
        }

        static void BuildFront(Transform shell, float hx, float h)
        {
            var white = KMPalette.StoreWhite;
            var green = KMPalette.StoreGreen;
            const float z0 = 0f;
            const float z1 = k_Wall;

            KMShapes.Box(shell, "PillarLeft", new Vector3(-hx, 0f, z0), new Vector3(-7.4f, h, z1), green);
            KMShapes.Box(shell, "PillarRight", new Vector3(7.4f, 0f, z0), new Vector3(hx, h, z1), green);
            KMShapes.Box(shell, "PillarDoorLeft", new Vector3(-1.7f, 0f, z0), new Vector3(-1.3f, h, z1), green);
            KMShapes.Box(shell, "PillarDoorRight", new Vector3(1.3f, 0f, z0), new Vector3(1.7f, h, z1), green);
            KMShapes.Box(shell, "DoorHeader", new Vector3(-1.3f, 2.6f, z0), new Vector3(1.3f, h, z1), green);

            foreach (var (minX, maxX, side) in new[] { (-7.4f, -1.7f, "Left"), (1.7f, 7.4f, "Right") })
            {
                KMShapes.Box(shell, $"Plinth{side}", new Vector3(minX, 0f, z0), new Vector3(maxX, 0.5f, z1), white);
                KMShapes.Box(shell, $"Header{side}", new Vector3(minX, 3.0f, z0), new Vector3(maxX, h, z1), green);
                KMShapes.Box(shell, $"Glass{side}", new Vector3(minX, 0.5f, 0.08f), new Vector3(maxX, 3.0f, 0.12f), KMPalette.Glass);
                var count = 4;
                for (var i = 1; i < count; i++)
                {
                    var x = Mathf.Lerp(minX, maxX, i / (float)count);
                    KMShapes.Box(shell, $"Mullion{side}{i}", new Vector3(x - 0.04f, 0.5f, 0.05f), new Vector3(x + 0.04f, 3.0f, 0.15f), white, null, false);
                }
                // Window graphic: a green stripe across the glass.
                KMShapes.Box(shell, $"WindowStripe{side}", new Vector3(minX, 0.95f, 0.06f), new Vector3(maxX, 1.1f, 0.075f), green, null, false);
            }
        }

        static void BuildDoor(Transform store)
        {
            var door = KMShapes.Group(store, "SlidingDoor", new Vector3(0f, FloorTop, 0.32f));
            var left = KMShapes.Group(door.transform, "LeftPanel", new Vector3(-0.65f, 0f, 0f));
            var right = KMShapes.Group(door.transform, "RightPanel", new Vector3(0.65f, 0f, 0f));
            foreach (var panel in new[] { left.transform, right.transform })
            {
                KMShapes.Box(panel, "Glass", new Vector3(-0.62f, 0.05f, -0.015f), new Vector3(0.62f, 2.5f, 0.015f), KMPalette.Glass, null, false);
                KMShapes.Box(panel, "FrameTop", new Vector3(-0.65f, 2.45f, -0.03f), new Vector3(0.65f, 2.55f, 0.03f), KMPalette.Metal, null, false);
                KMShapes.Box(panel, "FrameBottom", new Vector3(-0.65f, 0f, -0.03f), new Vector3(0.65f, 0.1f, 0.03f), KMPalette.Metal, null, false);
                KMShapes.Box(panel, "FrameLeft", new Vector3(-0.65f, 0f, -0.03f), new Vector3(-0.6f, 2.55f, 0.03f), KMPalette.Metal, null, false);
                KMShapes.Box(panel, "FrameRight", new Vector3(0.6f, 0f, -0.03f), new Vector3(0.65f, 2.55f, 0.03f), KMPalette.Metal, null, false);
                KMShapes.Box(panel, "Handle", new Vector3(-0.05f, 1.0f, -0.05f), new Vector3(0.05f, 1.2f, -0.03f), KMPalette.StoreGreen, null, false);
            }

            var sliding = door.AddComponent<SlidingDoor>();
            KMUtil.Set(sliding, "m_LeftPanel", left.transform);
            KMUtil.Set(sliding, "m_RightPanel", right.transform);
        }

        static void BuildRoof(Transform shell, float hx, float h)
        {
            var roofY = h + 0.12f;
            var white = KMPalette.StoreWhite;
            KMShapes.Box(shell, "ParapetFront", new Vector3(-hx, roofY, 0f), new Vector3(hx, roofY + 0.5f, 0.2f), white);
            KMShapes.Box(shell, "ParapetBack", new Vector3(-hx, roofY, Depth - 0.2f), new Vector3(hx, roofY + 0.5f, Depth), white);
            KMShapes.Box(shell, "ParapetLeft", new Vector3(-hx, roofY, 0.2f), new Vector3(-hx + 0.2f, roofY + 0.5f, Depth - 0.2f), white);
            KMShapes.Box(shell, "ParapetRight", new Vector3(hx - 0.2f, roofY, 0.2f), new Vector3(hx, roofY + 0.5f, Depth - 0.2f), white);

            // Rooftop AC units and the water tank every Kurdish roof has.
            for (var i = 0; i < 3; i++)
            {
                var x = -5f + i * 2.2f;
                KMShapes.Box(shell, $"AC{i}", new Vector3(x, roofY, 8f), new Vector3(x + 1.4f, roofY + 0.9f, 9f), KMPalette.Metal);
                KMShapes.Box(shell, $"ACGrille{i}", new Vector3(x + 0.2f, roofY + 0.15f, 7.98f), new Vector3(x + 1.2f, roofY + 0.75f, 8f), KMPalette.Dark, null, false);
            }
            KMShapes.Box(shell, "TankStand", new Vector3(4f, roofY, 7.5f), new Vector3(5.6f, roofY + 0.6f, 9.1f), KMPalette.Metal);
            KMShapes.Cylinder(shell, "WaterTank", new Vector3(4.8f, roofY + 0.6f, 8.3f), 1.4f, 1.6f, KMPalette.WaterTank, true);
        }

        static void BuildLights(Transform store, float h)
        {
            var lights = KMShapes.Group(store, "Lights", Vector3.zero).transform;
            for (var ix = 0; ix < 4; ix++)
            {
                for (var iz = 0; iz < 3; iz++)
                {
                    var x = -5.4f + ix * 3.6f;
                    var z = 3f + iz * 3f;
                    KMShapes.Box(lights, $"Panel{ix}{iz}", new Vector3(x - 0.6f, h - 0.04f, z - 0.3f), new Vector3(x + 0.6f, h, z + 0.3f), KMPalette.LightPanel, null, false);
                }
            }

            var positions = new[] { new Vector3(-3.8f, h - 0.6f, 3.5f), new Vector3(3.8f, h - 0.6f, 3.5f), new Vector3(-3.8f, h - 0.6f, 8.5f), new Vector3(3.8f, h - 0.6f, 8.5f) };
            for (var i = 0; i < positions.Length; i++)
            {
                var go = KMShapes.Group(lights, $"PointLight{i + 1}", positions[i]);
                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.range = 10f;
                light.intensity = 2.4f;
                light.color = new Color(1f, 0.96f, 0.9f);
                light.shadows = LightShadows.None;
            }
        }

        static void BuildAwning(Transform shell, float minX, float maxX, float h)
        {
            var stripes = Mathf.Max(1, Mathf.RoundToInt((maxX - minX) / 0.5f));
            var width = (maxX - minX) / stripes;
            for (var i = 0; i < stripes; i++)
            {
                var x = minX + width * (i + 0.5f);
                var material = i % 2 == 0 ? KMPalette.StoreGreen : KMPalette.StoreWhite;
                KMShapes.BoxAt(shell, $"Awning{minX:0}_{i}", new Vector3(x, 3.2f, -0.5f), new Vector3(width, 0.05f, 1.15f),
                    Quaternion.Euler(-20f, 0f, 0f), material, null, false);
            }
            KMShapes.Box(shell, $"AwningRail{minX:0}", new Vector3(minX, 2.95f, -1.07f), new Vector3(maxX, 3.03f, -1.02f), KMPalette.Metal, null, false);
        }

        static void BuildSign(Transform shell, float h)
        {
            var bottom = h + 0.3f;
            KMShapes.Box(shell, "SignBoard", new Vector3(-4.2f, bottom, -0.35f), new Vector3(4.2f, bottom + 1.3f, -0.05f), KMPalette.SignYellow);
            KMShapes.Box(shell, "SignBorder", new Vector3(-4.3f, bottom - 0.08f, -0.3f), new Vector3(4.3f, bottom + 1.38f, -0.06f), KMPalette.StoreGreen, null, false);

            // Latin logo text; localized store names are shown by the HUD world label above.
            var text = new GameObject("SignText");
            text.transform.SetParent(shell, false);
            text.transform.localPosition = new Vector3(0f, bottom + 0.65f, -0.37f);
            text.AddComponent<MeshRenderer>();
            var mesh = text.AddComponent<TextMesh>();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            mesh.font = font;
            mesh.text = "KurdiMart";
            mesh.fontSize = 100;
            mesh.characterSize = 0.1f;
            mesh.fontStyle = FontStyle.Bold;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.color = KMUtil.Hex("#145C34");
            if (font != null)
                text.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        }

        static void BuildPallet(Transform interior, IList<ProductDefinition> products)
        {
            var pallet = KMShapes.Group(interior, "StockPallet_TEMP", new Vector3(-6.2f, FloorTop, 2f));
            var t = pallet.transform;
            for (var i = 0; i < 3; i++)
            {
                var z = -0.45f + i * 0.45f;
                KMShapes.Box(t, $"Plank{i}", new Vector3(-0.6f, 0.1f, z - 0.05f), new Vector3(0.6f, 0.14f, z + 0.05f), KMPalette.Pallet, null, false);
            }
            KMShapes.Box(t, "Runners", new Vector3(-0.6f, 0f, -0.5f), new Vector3(0.6f, 0.1f, 0.5f), KMPalette.Pallet, null, false);
            // A stack of closed boxes so it reads as "stock".
            KMShapes.Box(t, "Stack1", new Vector3(-0.55f, 0.14f, -0.45f), new Vector3(-0.02f, 0.5f, 0.0f), KMPalette.Cardboard, null, false);
            KMShapes.Box(t, "Stack2", new Vector3(0.02f, 0.14f, -0.45f), new Vector3(0.55f, 0.5f, 0.0f), KMPalette.Cardboard, null, false);
            KMShapes.Box(t, "Stack3", new Vector3(-0.3f, 0.5f, -0.4f), new Vector3(0.3f, 0.82f, 0.05f), KMPalette.Cardboard, null, false);
            KMShapes.Box(t, "Tape3", new Vector3(-0.3f, 0.82f, -0.2f), new Vector3(0.3f, 0.825f, -0.15f), KMPalette.Tape, null, false);

            var collider = pallet.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, 0.45f, 0f);
            collider.size = new Vector3(1.2f, 0.9f, 1.0f);

            var spawner = pallet.AddComponent<BoxSpawnerPallet>();
            var list = new List<ProductDefinition>(products);
            KMUtil.SetArray(spawner, "m_Products", list);
        }

        static void BuildTrashBin(Transform interior)
        {
            var bin = KMShapes.Group(interior, "TrashBin", new Vector3(-7.2f, FloorTop, 4.2f));
            KMShapes.Cylinder(bin.transform, "Bin", Vector3.zero, 0.55f, 0.85f, KMPalette.TrashBin, true);
            KMShapes.Cylinder(bin.transform, "Rim", new Vector3(0f, 0.85f, 0f), 0.6f, 0.05f, KMPalette.Dark);
            bin.AddComponent<TrashBin>();
        }
    }
}
