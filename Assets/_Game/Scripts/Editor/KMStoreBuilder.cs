using System.Collections.Generic;
using KurdiMart.Checkout;
using KurdiMart.Inventory;
using KurdiMart.Progression;
using KurdiMart.Shelves;
using KurdiMart.Store;
using KurdiMart.UI;
using KurdiMart.World;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// The player's supermarket: shelf unit, fridge, chest freezer, checkout counter and the store
    /// building (16 x 12 m). Store prefab frame: origin at the front-center at ground level, +z goes
    /// into the store, the street side (glass front and door) faces -z.
    /// Shelves, fridges, freezers and the counter carry a NetworkObject (host-owned contents).
    /// </summary>
    internal static class KMStoreBuilder
    {
        public const float Width = 16f;
        public const float Depth = 12f;
        public const float WallHeight = 4.2f;
        public const float FloorTop = 0.05f;

        // Objects inside the store instance that the scene builder looks up by name.
        public const string DeliveryDropName = "DeliveryDrop";
        public const string EntranceOutsideName = "EntranceOutside";
        public const string EntranceInsideName = "EntranceInside";
        public const string SignTextName = "SignText";
        public const string NightLightsName = "NightLights";

        const float k_Wall = 0.2f;

        // Doorway in the back wall to the back hall (upgrade "back_hall"), and the hall behind it.
        const float k_DoorwayMinX = 4.6f;
        const float k_DoorwayMaxX = 6.4f;
        const float k_DoorwayTop = 2.6f;
        public const float HallDepth = 5.4f;
        const float k_HallHeight = 3.4f;
        static readonly float[] s_BoardTops = { 0.12f, 0.55f, 0.98f, 1.41f };
        static readonly float[] s_FridgeBoardTops = { 0.2f, 0.62f, 1.04f, 1.46f };

        public sealed class Result
        {
            public GameObject ShelfPrefab;
            public GameObject FridgePrefab;
            public GameObject FreezerPrefab;
            public GameObject CounterPrefab;
            public GameObject StorePrefab;
        }

        public static Result Build()
        {
            KMUtil.EnsureFolder(KMPaths.StorePrefabs);
            var result = new Result
            {
                ShelfPrefab = BuildShelf(),
                FridgePrefab = BuildFridge(),
                FreezerPrefab = BuildFreezer(),
                CounterPrefab = BuildCounter()
            };
            // Write the part prefabs first: saving the store calls SaveAssets, and re-importing a part
            // that is still dirty then would reset its instance overrides (name, position) in the store.
            AssetDatabase.SaveAssets();
            result.StorePrefab = BuildStore(result);
            return result;
        }

        /// <summary>Static, host-owned object: no transform sync, no parent sync.</summary>
        static void AddNetworkObject(GameObject root)
        {
            var networkObject = root.AddComponent<NetworkObject>();
            networkObject.AutoObjectParentSync = false;
            networkObject.SynchronizeTransform = false;
        }

        /// <summary>A product slot with its trigger and a price tag on the board edge.</summary>
        static ShelfSection AddSection(Transform parent, string name, Vector3 localPosition, Vector3 size,
            ProductFixture fixture, int maxRows, int maxLayers, Vector3 tagLocalPosition)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            var section = go.AddComponent<ShelfSection>();
            KMUtil.Set(section, "m_Size", size);
            KMUtil.Set(section, "m_MaxRows", maxRows);
            KMUtil.Set(section, "m_MaxLayers", maxLayers);
            KMUtil.SetEnum(section, "m_Fixture", (int)fixture);
            var trigger = go.GetComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = size;
            trigger.center = new Vector3(0f, size.y * 0.5f, 0f);

            var tag = KMShapes.Group(go.transform, "PriceTag", tagLocalPosition);
            var label = tag.AddComponent<WorldLabel>();
            KMUtil.Set(label, "m_MaxDistance", 4.5f);
            KMUtil.Set(label, "m_CheckOcclusion", true);
            KMUtil.Set(label, "m_FrontOnly", true);
            KMUtil.Set(label, "m_StyleClass", "price-tag");
            KMUtil.Set(section, "m_PriceTag", label);
            return section;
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
                    sections.Add(AddSection(t, $"Section{i}{(side == 0 ? "L" : "R")}", new Vector3(x, top, 0.015f),
                        new Vector3(0.94f, height, 0.47f), ProductFixture.Shelf, 4, 2, new Vector3(0f, -0.025f, 0.25f)));
                }
            }

            // Solid body for the player and boxes, on Ignore Raycast so aiming reaches the sections.
            var blocker = KMShapes.InvisibleBox(t, "Blocker", new Vector3(0f, 0.92f, 0f), new Vector3(2f, 1.84f, 0.5f));
            blocker.layer = KMUtil.IgnoreRaycastLayer;

            var shelf = root.AddComponent<Shelf>();
            KMUtil.SetArray(shelf, "m_Sections", sections);
            AddNetworkObject(root);
            KMUtil.MakeStatic(root);
            return Save(root, KMPaths.ShelfPrefab);
        }

        static GameObject Save(GameObject root, string path)
        {
            var prefab = KMUtil.SavePrefab(root, path);
            KMNetUtil.RefreshPrefab(prefab);
            return prefab;
        }

        // ---------- upright glass-door fridge: 2.0 x 2.2 x 0.75 m, dairy and drinks ----------

        static GameObject BuildFridge()
        {
            var root = new GameObject("Fridge_Upright");
            var t = root.transform;
            var visual = KMShapes.Group(t, "Visual", Vector3.zero).transform;
            var body = KMPalette.FridgeBody;

            KMShapes.Box(visual, "Plinth", new Vector3(-1f, 0f, -0.375f), new Vector3(1f, 0.15f, 0.36f), KMPalette.Rubber, null, false);
            KMShapes.Box(visual, "Back", new Vector3(-1f, 0.15f, -0.375f), new Vector3(1f, 1.95f, -0.33f), body, null, false);
            KMShapes.Box(visual, "Liner", new Vector3(-0.96f, 0.15f, -0.33f), new Vector3(0.96f, 1.93f, -0.32f), KMPalette.FridgeInside, null, false);
            KMShapes.Box(visual, "Floor", new Vector3(-0.96f, 0.15f, -0.32f), new Vector3(0.96f, 0.18f, 0.32f), KMPalette.FridgeInside, null, false);
            KMShapes.Box(visual, "SideLeft", new Vector3(-1f, 0f, -0.375f), new Vector3(-0.96f, 2.2f, 0.36f), body, null, false);
            KMShapes.Box(visual, "SideRight", new Vector3(0.96f, 0f, -0.375f), new Vector3(1f, 2.2f, 0.36f), body, null, false);
            KMShapes.Box(visual, "Header", new Vector3(-1f, 1.95f, -0.375f), new Vector3(1f, 2.2f, 0.37f), KMPalette.FridgeTrim, null, false);
            KMShapes.Box(visual, "Glow", new Vector3(-0.94f, 1.9f, 0.26f), new Vector3(0.94f, 1.93f, 0.3f), KMPalette.FridgeGlow, null, false);

            var sections = new List<ShelfSection>();
            for (var i = 0; i < s_FridgeBoardTops.Length; i++)
            {
                var top = s_FridgeBoardTops[i];
                if (i > 0)
                    KMShapes.Box(visual, $"Board{i}", new Vector3(-0.96f, top - 0.02f, -0.32f), new Vector3(0.96f, top, 0.3f), KMPalette.ShelfMetal, null, false);
                KMShapes.Box(visual, $"PriceStrip{i}", new Vector3(-0.96f, top - 0.045f, 0.3f), new Vector3(0.96f, top, 0.31f), KMPalette.PriceStrip, null, false);
                for (var side = 0; side < 2; side++)
                {
                    var x = side == 0 ? -0.48f : 0.48f;
                    sections.Add(AddSection(t, $"Section{i}{(side == 0 ? "L" : "R")}", new Vector3(x, top, -0.01f),
                        new Vector3(0.92f, 0.38f, 0.6f), ProductFixture.Fridge, 4, 2, new Vector3(0f, -0.022f, 0.325f)));
                }
            }

            // Two glass doors (no colliders, so the player can aim through them at the products).
            var doors = KMShapes.Group(visual, "Doors", Vector3.zero).transform;
            KMShapes.Box(doors, "Glass", new Vector3(-0.97f, 0.16f, 0.34f), new Vector3(0.97f, 1.94f, 0.35f), KMPalette.FridgeGlass, null, false);
            foreach (var x in new[] { -0.98f, 0f, 0.98f })
                KMShapes.Box(doors, $"Frame{x:0.0}", new Vector3(x - 0.025f, 0.15f, 0.33f), new Vector3(x + 0.025f, 1.95f, 0.37f), KMPalette.Metal, null, false);
            KMShapes.Box(doors, "FrameBottom", new Vector3(-1f, 0.15f, 0.33f), new Vector3(1f, 0.19f, 0.37f), KMPalette.Metal, null, false);
            KMShapes.Box(doors, "FrameTop", new Vector3(-1f, 1.91f, 0.33f), new Vector3(1f, 1.95f, 0.37f), KMPalette.Metal, null, false);
            foreach (var x in new[] { -0.08f, 0.08f })
                KMShapes.Box(doors, $"Handle{x:0.00}", new Vector3(x - 0.012f, 0.8f, 0.37f), new Vector3(x + 0.012f, 1.35f, 0.4f), KMPalette.Metal, null, false);

            var blocker = KMShapes.InvisibleBox(t, "Blocker", new Vector3(0f, 1.1f, 0f), new Vector3(2f, 2.2f, 0.78f));
            blocker.layer = KMUtil.IgnoreRaycastLayer;

            var shelf = root.AddComponent<Shelf>();
            KMUtil.SetArray(shelf, "m_Sections", sections);
            AddNetworkObject(root);
            KMUtil.MakeStatic(root);
            return Save(root, KMPaths.FridgePrefab);
        }

        // ---------- chest freezer with glass lids: 2.0 x 0.88 x 0.9 m, frozen food ----------

        static GameObject BuildFreezer()
        {
            var root = new GameObject("Freezer_Chest");
            var t = root.transform;
            var visual = KMShapes.Group(t, "Visual", Vector3.zero).transform;
            var body = KMPalette.FridgeBody;
            // A shallow well (raised false floor), so the stock sits just under the glass and is
            // visible from a standing position, like a well-stocked supermarket freezer.
            const float well = 0.56f;
            const float rim = 0.85f;

            KMShapes.Box(visual, "Plinth", new Vector3(-0.98f, 0f, -0.43f), new Vector3(0.98f, 0.1f, 0.43f), KMPalette.Rubber, null, false);
            KMShapes.Box(visual, "Bottom", new Vector3(-1f, 0.1f, -0.45f), new Vector3(1f, well, 0.45f), body, null, false);
            KMShapes.Box(visual, "WallFront", new Vector3(-1f, well, 0.39f), new Vector3(1f, rim, 0.45f), body, null, false);
            KMShapes.Box(visual, "WallBack", new Vector3(-1f, well, -0.45f), new Vector3(1f, rim, -0.39f), body, null, false);
            KMShapes.Box(visual, "WallLeft", new Vector3(-1f, well, -0.39f), new Vector3(-0.94f, rim, 0.39f), body, null, false);
            KMShapes.Box(visual, "WallRight", new Vector3(0.94f, well, -0.39f), new Vector3(1f, rim, 0.39f), body, null, false);
            KMShapes.Box(visual, "Liner", new Vector3(-0.94f, well, -0.39f), new Vector3(0.94f, well + 0.005f, 0.39f), KMPalette.FridgeInside, null, false);
            KMShapes.Box(visual, "TrimFront", new Vector3(-1f, 0.6f, 0.45f), new Vector3(1f, 0.72f, 0.455f), KMPalette.FridgeTrim, null, false);
            KMShapes.Box(visual, "TrimBack", new Vector3(-1f, 0.6f, -0.455f), new Vector3(1f, 0.72f, -0.45f), KMPalette.FridgeTrim, null, false);
            KMShapes.Box(visual, "RimFront", new Vector3(-1f, rim, 0.39f), new Vector3(1f, rim + 0.02f, 0.45f), KMPalette.Metal, null, false);
            KMShapes.Box(visual, "RimBack", new Vector3(-1f, rim, -0.45f), new Vector3(1f, rim + 0.02f, -0.39f), KMPalette.Metal, null, false);
            KMShapes.Box(visual, "LidLeft", new Vector3(-0.96f, rim + 0.02f, -0.4f), new Vector3(0.02f, rim + 0.03f, 0.4f), KMPalette.FridgeGlass, null, false);
            KMShapes.Box(visual, "LidRight", new Vector3(-0.02f, rim + 0.035f, -0.4f), new Vector3(0.96f, rim + 0.045f, 0.4f), KMPalette.FridgeGlass, null, false);

            var sections = new List<ShelfSection>();
            for (var i = 0; i < 3; i++)
            {
                var x = -0.63f + i * 0.63f;
                sections.Add(AddSection(t, $"Section0{"LCR"[i]}", new Vector3(x, well + 0.005f, 0f),
                    new Vector3(0.6f, 0.29f, 0.76f), ProductFixture.Freezer, 4, 2, new Vector3(0f, 0.1f, 0.46f)));
            }

            var blocker = KMShapes.InvisibleBox(t, "Blocker", new Vector3(0f, 0.45f, 0f), new Vector3(2f, 0.9f, 0.9f));
            blocker.layer = KMUtil.IgnoreRaycastLayer;

            var shelf = root.AddComponent<Shelf>();
            KMUtil.SetArray(shelf, "m_Sections", sections);
            AddNetworkObject(root);
            KMUtil.MakeStatic(root);
            return Save(root, KMPaths.FreezerPrefab);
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

            // Customers put their items on the belt here; the cashier scans them one by one.
            var itemArea = KMShapes.Group(t, "ItemArea", new Vector3(-0.05f, 0.965f, -0.95f));

            var cashRegister = root.AddComponent<CashRegister>();
            KMUtil.Set(cashRegister, "m_CashierPoint", cashier.transform);
            KMUtil.Set(cashRegister, "m_QueueStart", queue.transform);
            KMUtil.Set(cashRegister, "m_ItemArea", itemArea.transform);
            KMUtil.Set(cashRegister, "m_ItemAreaLength", 1.0f);

            AddNetworkObject(root);
            KMUtil.MakeStatic(root);
            return Save(root, KMPaths.CounterPrefab);
        }

        // ---------- the store building ----------

        static GameObject BuildStore(Result parts)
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
            KMShapes.Box(shell, "WallBackLeft", new Vector3(-hx, 0f, Depth - k_Wall), new Vector3(k_DoorwayMinX, h, Depth), white);
            KMShapes.Box(shell, "WallBackRight", new Vector3(k_DoorwayMaxX, 0f, Depth - k_Wall), new Vector3(hx, h, Depth), white);
            KMShapes.Box(shell, "WallBackHeader", new Vector3(k_DoorwayMinX, k_DoorwayTop, Depth - k_Wall), new Vector3(k_DoorwayMaxX, h, Depth), white);
            KMShapes.Box(shell, "WallLeft", new Vector3(-hx, 0f, 0f), new Vector3(-hx + k_Wall, h, Depth - k_Wall), white);
            KMShapes.Box(shell, "WallRight", new Vector3(hx - k_Wall, 0f, 0f), new Vector3(hx, h, Depth - k_Wall), white);
            KMShapes.Box(shell, "SkirtingBackLeft", new Vector3(-hx + k_Wall, FloorTop, Depth - k_Wall - 0.02f), new Vector3(k_DoorwayMinX, FloorTop + 0.15f, Depth - k_Wall), green, null, false);
            KMShapes.Box(shell, "SkirtingBackRight", new Vector3(k_DoorwayMaxX, FloorTop, Depth - k_Wall - 0.02f), new Vector3(hx - k_Wall, FloorTop + 0.15f, Depth - k_Wall), green, null, false);
            BuildDoorwayBlocker(shell, white, green);
            BuildBackHall(shell, hx);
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

            // Interior: 12 shelf units (4 on the back wall, 2 double-sided gondolas), 2 fridges on the
            // left wall, 2 chest freezers on the right wall, checkout, office computer, trash bin.
            var interior = KMShapes.Group(t, "Interior", Vector3.zero).transform;
            var shelves = KMShapes.Group(interior, "Shelves", Vector3.zero).transform;
            var backZ = Depth - k_Wall - 0.25f;
            for (var i = 0; i < 4; i++)
                PlaceInstance(parts.ShelfPrefab, shelves, $"Shelf_Back{i + 1}", new Vector3(-3f + i * 2f, FloorTop, backZ), 180f);
            PlaceGondola(parts.ShelfPrefab, shelves, "A", -4f, 5.5f, 2);
            PlaceGondola(parts.ShelfPrefab, BuildableGroup(shelves, "Upgrade_AisleB", "aisle_b"), "B", 1f, 5.5f, 2);

            // Fridges on the left wall and chest freezers on the right wall are upgrades too.
            var leftX = -hx + k_Wall + 0.38f;
            var fridges = BuildableGroup(shelves, "Upgrade_Fridges", "fridges");
            PlaceInstance(parts.FridgePrefab, fridges, "Fridge_1", new Vector3(leftX, FloorTop, 6.6f), 90f);
            PlaceInstance(parts.FridgePrefab, fridges, "Fridge_2", new Vector3(leftX, FloorTop, 8.65f), 90f);
            var rightX = hx - k_Wall - 0.47f;
            var freezers = BuildableGroup(shelves, "Upgrade_Freezers", "freezers");
            PlaceInstance(parts.FreezerPrefab, freezers, "Freezer_1", new Vector3(rightX, FloorTop, 6.2f), -90f);
            PlaceInstance(parts.FreezerPrefab, freezers, "Freezer_2", new Vector3(rightX, FloorTop, 8.3f), -90f);

            // Back hall fixtures (separate upgrades, each needs the hall).
            var hallShelves = BuildableGroup(shelves, "Upgrade_HallShelves", "hall_shelves");
            var hallBackZ = Depth + HallDepth - k_Wall - 0.25f;
            for (var i = 0; i < 5; i++)
                PlaceInstance(parts.ShelfPrefab, hallShelves, $"HallShelf_Back{i + 1}", new Vector3(-5f + i * 2f, FloorTop, hallBackZ), 180f);
            PlaceGondola(parts.ShelfPrefab, hallShelves, "Hall", -3f, Depth + 2.3f, 1);
            var hallCoolers = BuildableGroup(shelves, "Upgrade_HallCoolers", "hall_coolers");
            PlaceInstance(parts.FridgePrefab, hallCoolers, "HallFridge_1", new Vector3(leftX, FloorTop, Depth + 1.3f), 90f);
            PlaceInstance(parts.FridgePrefab, hallCoolers, "HallFridge_2", new Vector3(leftX, FloorTop, Depth + 3.4f), 90f);
            PlaceInstance(parts.FreezerPrefab, hallCoolers, "HallFreezer_1", new Vector3(rightX, FloorTop, Depth + 1.6f), -90f);
            PlaceInstance(parts.FreezerPrefab, hallCoolers, "HallFreezer_2", new Vector3(rightX, FloorTop, Depth + 3.65f), -90f);

            PlaceInstance(parts.CounterPrefab, interior, "Checkout", new Vector3(3.55f, FloorTop, 2.6f), 0f);

            BuildComputerDesk(interior, new Vector3(-hx + k_Wall + 0.42f, FloorTop, 2.6f));
            BuildTrashBin(interior);
            BuildOpenSign(t, new Vector3(2.35f, FloorTop, 0.75f));
            BuildOutside(t);

            // Everything is static except the moving door.
            BuildDoor(t);
            KMUtil.MakeStatic(shell.gameObject);
            KMUtil.MakeStatic(interior.gameObject);

            return KMUtil.SavePrefab(root, KMPaths.StorePrefab);
        }

        /// <summary>An empty group that appears when the upgrade is bought (see Buildable).</summary>
        static Transform BuildableGroup(Transform parent, string name, string upgradeId, bool showWhenBuilt = true)
        {
            var group = KMShapes.Group(parent, name, Vector3.zero);
            var buildable = group.AddComponent<Buildable>();
            KMUtil.Set(buildable, "m_UpgradeId", upgradeId);
            KMUtil.Set(buildable, "m_ShowWhenBuilt", showWhenBuilt);
            return group.transform;
        }

        /// <summary>The piece of back wall that closes the doorway until the back hall is bought.</summary>
        static void BuildDoorwayBlocker(Transform shell, Material white, Material green)
        {
            var blocker = BuildableGroup(shell, "DoorwayBlocker", "back_hall", false);
            KMShapes.Box(blocker, "Wall", new Vector3(k_DoorwayMinX, 0f, Depth - k_Wall), new Vector3(k_DoorwayMaxX, k_DoorwayTop, Depth), white);
            KMShapes.Box(blocker, "Skirting", new Vector3(k_DoorwayMinX, FloorTop, Depth - k_Wall - 0.02f), new Vector3(k_DoorwayMaxX, FloorTop + 0.15f, Depth - k_Wall), green, null, false);
        }

        /// <summary>
        /// The back hall (upgrade "back_hall"): a 16 x 5.4 m room behind the back wall, entered through
        /// the doorway on the right. Its shelves, fridges and freezers are separate upgrades.
        /// </summary>
        static void BuildBackHall(Transform shell, float hx)
        {
            var hall = BuildableGroup(shell, "BackHall", "back_hall");
            var white = KMPalette.StoreWhite;
            var green = KMPalette.StoreGreen;
            var z0 = Depth;
            var z1 = Depth + HallDepth;
            var hh = k_HallHeight;

            KMShapes.Box(hall, "Floor", new Vector3(-hx, -0.15f, z0), new Vector3(hx, FloorTop, z1), KMPalette.Concrete, KMPalette.StoreFloor);
            KMShapes.Box(hall, "WallBack", new Vector3(-hx, 0f, z1 - k_Wall), new Vector3(hx, hh, z1), white);
            KMShapes.Box(hall, "WallLeft", new Vector3(-hx, 0f, z0), new Vector3(-hx + k_Wall, hh, z1 - k_Wall), white);
            KMShapes.Box(hall, "WallRight", new Vector3(hx - k_Wall, 0f, z0), new Vector3(hx, hh, z1 - k_Wall), white);
            KMShapes.Box(hall, "SkirtingBack", new Vector3(-hx + k_Wall, FloorTop, z1 - k_Wall - 0.02f), new Vector3(hx - k_Wall, FloorTop + 0.15f, z1 - k_Wall), green, null, false);
            KMShapes.Box(hall, "SkirtingLeft", new Vector3(-hx + k_Wall, FloorTop, z0), new Vector3(-hx + k_Wall + 0.02f, FloorTop + 0.15f, z1 - k_Wall), green, null, false);
            KMShapes.Box(hall, "SkirtingRight", new Vector3(hx - k_Wall - 0.02f, FloorTop, z0), new Vector3(hx - k_Wall, FloorTop + 0.15f, z1 - k_Wall), green, null, false);
            KMShapes.Box(hall, "Ceiling", new Vector3(-hx, hh, z0), new Vector3(hx, hh + 0.12f, z1), KMPalette.Ceiling, KMPalette.Roof);
            KMShapes.Box(hall, "GreenBandBack", new Vector3(-hx - 0.05f, hh - 0.4f, z1), new Vector3(hx + 0.05f, hh + 0.12f, z1 + 0.05f), green, null, false);
            KMShapes.Box(hall, "GreenBandLeft", new Vector3(-hx - 0.05f, hh - 0.4f, z0), new Vector3(-hx, hh + 0.12f, z1), green, null, false);
            KMShapes.Box(hall, "GreenBandRight", new Vector3(hx, hh - 0.4f, z0), new Vector3(hx + 0.05f, hh + 0.12f, z1), green, null, false);
            KMShapes.Box(hall, "DoorwayFloor", new Vector3(k_DoorwayMinX, FloorTop, Depth - k_Wall), new Vector3(k_DoorwayMaxX, FloorTop + 0.005f, Depth), KMPalette.StoreFloor, null, false);

            for (var ix = 0; ix < 4; ix++)
            {
                var x = -5.4f + ix * 3.6f;
                var z = z0 + HallDepth * 0.5f;
                KMShapes.Box(hall, $"LightPanel{ix}", new Vector3(x - 0.6f, hh - 0.04f, z - 0.3f), new Vector3(x + 0.6f, hh, z + 0.3f), KMPalette.LightPanel, null, false);
            }
            foreach (var x in new[] { -4f, 4f })
            {
                var go = KMShapes.Group(hall, $"HallLight{x:0}", new Vector3(x, hh - 0.5f, z0 + HallDepth * 0.5f));
                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.range = 9f;
                light.intensity = 2.2f;
                light.color = new Color(1f, 0.96f, 0.9f);
                light.shadows = LightShadows.None;
            }
        }

        static void PlaceGondola(GameObject shelfPrefab, Transform parent, string id, float x, float firstZ, int pairs)
        {
            for (var i = 0; i < pairs; i++)
            {
                var z = firstZ + i * 2f;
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

            // The owner's logo and market name on a world-space UI panel (shapes Kurdish/Arabic names).
            // World-space panels draw 100 panel pixels per meter: 820 x 124 px = 8.2 x 1.24 m, just in front of the board.
            var sign = new GameObject(SignTextName);
            sign.transform.SetParent(shell, false);
            sign.transform.localPosition = new Vector3(0f, bottom + 0.65f, -0.36f);
            var document = sign.AddComponent<UIDocument>();
            document.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(KMPaths.SignPanelSettings);
            document.worldSpaceSizeMode = WorldSpaceSizeMode.Fixed;
            document.worldSpaceSize = new Vector2(820f, 124f);
            document.pivot = Pivot.Center;
            var storeSign = sign.AddComponent<StoreSign>();
            KMUtil.Set(storeSign, "m_Fonts", AssetDatabase.LoadAssetAtPath<UIFontSettings>(KMPaths.FontSettings));
        }

        /// <summary>Office desk with the ordering computer, against the left wall (screen faces into the store).</summary>
        static void BuildComputerDesk(Transform interior, Vector3 position)
        {
            var desk = KMShapes.Group(interior, "OfficeDesk", position, 90f);
            var t = desk.transform;
            var wood = KMPalette.DeskWood;
            KMShapes.Box(t, "Top", new Vector3(-0.7f, 0.72f, -0.35f), new Vector3(0.7f, 0.76f, 0.35f), wood, null, false);
            foreach (var x in new[] { -0.66f, 0.62f })
            {
                foreach (var z in new[] { -0.31f, 0.27f })
                    KMShapes.Box(t, $"Leg{x:0.0}{z:0.0}", new Vector3(x, 0f, z), new Vector3(x + 0.04f, 0.72f, z + 0.04f), KMPalette.Metal, null, false);
            }
            KMShapes.Box(t, "MonitorFoot", new Vector3(-0.12f, 0.76f, -0.2f), new Vector3(0.12f, 0.775f, -0.06f), KMPalette.RegisterBody, null, false);
            KMShapes.Box(t, "MonitorArm", new Vector3(-0.02f, 0.775f, -0.16f), new Vector3(0.02f, 0.98f, -0.12f), KMPalette.RegisterBody, null, false);
            KMShapes.Box(t, "Monitor", new Vector3(-0.32f, 0.93f, -0.15f), new Vector3(0.32f, 1.3f, -0.11f), KMPalette.RegisterBody, null, false);
            KMShapes.Box(t, "Screen", new Vector3(-0.3f, 0.95f, -0.11f), new Vector3(0.3f, 1.28f, -0.105f), KMPalette.RegisterScreen, null, false);
            KMShapes.Box(t, "Keyboard", new Vector3(-0.22f, 0.76f, 0.03f), new Vector3(0.22f, 0.78f, 0.17f), KMPalette.Dark, null, false);
            KMShapes.Box(t, "Mouse", new Vector3(0.3f, 0.76f, 0.08f), new Vector3(0.36f, 0.78f, 0.15f), KMPalette.Dark, null, false);
            KMShapes.Box(t, "Tower", new Vector3(0.42f, 0f, -0.3f), new Vector3(0.62f, 0.45f, 0.15f), KMPalette.RegisterBody, null, false);
            KMShapes.Box(t, "Stool", new Vector3(-0.2f, 0f, 0.55f), new Vector3(0.2f, 0.46f, 0.9f), KMPalette.Dark, null, false);

            var collider = desk.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, 0.65f, 0f);
            collider.size = new Vector3(1.4f, 1.3f, 0.7f);
            desk.AddComponent<StoreComputer>();
        }

        /// <summary>OPEN / CLOSED sign on a stand just inside the right shop window.</summary>
        static void BuildOpenSign(Transform store, Vector3 position)
        {
            var sign = KMShapes.Group(store, "OpenSign", position);
            var t = sign.transform;
            KMShapes.Box(t, "Foot", new Vector3(-0.2f, 0f, -0.15f), new Vector3(0.2f, 0.04f, 0.15f), KMPalette.Dark, null, false);
            KMShapes.Box(t, "Post", new Vector3(-0.025f, 0.04f, -0.025f), new Vector3(0.025f, 1.3f, 0.025f), KMPalette.Metal, null, false);

            GameObject Side(string name, Material board, string key)
            {
                var side = KMShapes.Group(t, name, Vector3.zero);
                KMShapes.Box(side.transform, "Board", new Vector3(-0.34f, 1.3f, -0.02f), new Vector3(0.34f, 1.68f, 0.02f), board, null, false);
                KMShapes.Box(side.transform, "Frame", new Vector3(-0.36f, 1.28f, -0.015f), new Vector3(0.36f, 1.7f, 0.015f), KMPalette.StoreWhite, null, false);
                AddSignWord(side.transform, key, new Vector3(0f, 1.49f, -0.025f), 0f);
                AddSignWord(side.transform, key, new Vector3(0f, 1.49f, 0.025f), 180f);
                return side;
            }

            var open = Side("OpenSide", KMPalette.SignOpen, "sign.open");
            var closed = Side("ClosedSide", KMPalette.SignClosed, "sign.closed");

            var glowGo = KMShapes.Group(t, "Glow", new Vector3(0f, 1.5f, -0.35f));
            var glow = glowGo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.range = 2.2f;
            glow.intensity = 1.2f;
            glow.color = new Color(0.45f, 1f, 0.55f);
            glow.shadows = LightShadows.None;

            var collider = sign.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, 0.85f, 0f);
            collider.size = new Vector3(0.75f, 1.7f, 0.3f);

            var component = sign.AddComponent<OpenSign>();
            KMUtil.Set(component, "m_OpenSide", open);
            KMUtil.Set(component, "m_ClosedSide", closed);
            KMUtil.Set(component, "m_Glow", glow);
        }

        /// <summary>
        /// One face of a sign: a localized word on a world-space UI panel (depth-tested, so the board
        /// hides the word printed on its other side). 260 x 140 px at 0.25 scale = 0.65 x 0.35 m.
        /// </summary>
        static void AddSignWord(Transform parent, string key, Vector3 localPosition, float yaw)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = Vector3.one * 0.25f;
            var document = go.AddComponent<UIDocument>();
            document.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(KMPaths.SignPanelSettings);
            document.worldSpaceSizeMode = WorldSpaceSizeMode.Fixed;
            document.worldSpaceSize = new Vector2(260f, 140f);
            document.pivot = Pivot.Center;
            var text = go.AddComponent<WorldText>();
            KMUtil.Set(text, "m_Fonts", AssetDatabase.LoadAssetAtPath<UIFontSettings>(KMPaths.FontSettings));
            KMUtil.Set(text, "m_Key", key);
            KMUtil.Set(text, "m_FontSize", 58f);
        }

        /// <summary>Delivery zone on the forecourt (left of the door) and the customer entrance points.</summary>
        static void BuildOutside(Transform store)
        {
            var outside = KMShapes.Group(store, "Outside", Vector3.zero).transform;
            // The drop area's origin is its corner; boxes fill it along +x and +z.
            KMShapes.Group(outside, DeliveryDropName, new Vector3(-7.3f, 0f, -1.9f));
            KMShapes.Box(outside, "DropZonePaint", new Vector3(-7.3f, 0f, -1.9f), new Vector3(-4.3f, 0.008f, -0.3f), KMPalette.DropZone, null, false);
            KMShapes.Box(outside, "DropZoneInner", new Vector3(-7.15f, 0f, -1.75f), new Vector3(-4.45f, 0.01f, -0.45f), KMPalette.Concrete, null, false);
            KMShapes.Group(outside, EntranceOutsideName, new Vector3(0f, 0f, -1.6f), 0f);
            KMShapes.Group(outside, EntranceInsideName, new Vector3(0f, FloorTop, 2.3f), 0f);

            // Evening lights over the forecourt (DayLighting switches them on after sunset).
            var night = KMShapes.Group(store, NightLightsName, Vector3.zero).transform;
            foreach (var x in new[] { -5f, 0f, 5f })
            {
                var go = KMShapes.Group(night, $"FrontLight{x:0}", new Vector3(x, 3.4f, -1.4f));
                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.range = 7f;
                light.intensity = 3f;
                light.color = new Color(1f, 0.86f, 0.62f);
                light.shadows = LightShadows.None;
                light.enabled = false;
            }
        }

        static void BuildTrashBin(Transform interior)
        {
            var bin = KMShapes.Group(interior, "TrashBin", new Vector3(-7.2f, FloorTop, 4.2f));
            KMShapes.Cylinder(bin.transform, "Bin", Vector3.zero, 0.55f, 0.85f, KMPalette.TrashBin, true);
            KMShapes.Cylinder(bin.transform, "Rim", new Vector3(0f, 0.85f, 0f), 0.6f, 0.05f, KMPalette.Dark);
            bin.AddComponent<TrashBin>();
            KMProps.Place(KMProps.Model(KMProps.WetFloorSign), interior, new Vector3(-7.4f, FloorTop, 5.2f), 30f);
        }
    }
}
