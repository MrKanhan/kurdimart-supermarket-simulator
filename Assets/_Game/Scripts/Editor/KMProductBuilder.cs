using System.Collections.Generic;
using KurdiMart.Inventory;
using UnityEditor;
using UnityEngine;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// Phase 1 products (fictional local brands, no real logos): unit prefab, delivery box prefab
    /// and ProductDefinition asset for each.
    /// </summary>
    internal static class KMProductBuilder
    {
        const float k_Wall = 0.008f;
        const float k_Gap = 0.004f;

        enum Shape
        {
            Bottle,
            Can,
            Carton,
            Bag
        }

        sealed class Spec
        {
            public string Id;
            public string NameKey;
            public string FileName;
            public ProductCategory Category;
            public long MarketPrice;
            public long UnitCost;
            public Vector3 Size;
            public bool Stackable;
            public Vector3Int Grid;
            public Shape Shape;
            public Color Label;
        }

        static readonly Spec[] s_Specs =
        {
            new Spec
            {
                Id = "water_500", NameKey = "product.water", FileName = "Water", Category = ProductCategory.Drinks,
                MarketPrice = 500, UnitCost = 300, Size = new Vector3(0.07f, 0.23f, 0.07f), Stackable = false,
                Grid = new Vector3Int(6, 1, 4), Shape = Shape.Bottle, Label = KMUtil.Hex("#1C7ED6")
            },
            new Spec
            {
                Id = "cola_330", NameKey = "product.cola", FileName = "Cola", Category = ProductCategory.Drinks,
                MarketPrice = 750, UnitCost = 450, Size = new Vector3(0.066f, 0.122f, 0.066f), Stackable = true,
                Grid = new Vector3Int(6, 1, 4), Shape = Shape.Can, Label = KMUtil.Hex("#E03131")
            },
            new Spec
            {
                Id = "tea_black", NameKey = "product.tea", FileName = "BlackTea", Category = ProductCategory.Groceries,
                MarketPrice = 3000, UnitCost = 2000, Size = new Vector3(0.12f, 0.18f, 0.06f), Stackable = true,
                Grid = new Vector3Int(3, 1, 4), Shape = Shape.Carton, Label = KMUtil.Hex("#2B8A3E")
            },
            new Spec
            {
                Id = "rice_1kg", NameKey = "product.rice", FileName = "Rice", Category = ProductCategory.Groceries,
                MarketPrice = 2500, UnitCost = 1750, Size = new Vector3(0.18f, 0.27f, 0.09f), Stackable = false,
                Grid = new Vector3Int(2, 1, 3), Shape = Shape.Bag, Label = KMUtil.Hex("#F08C00")
            }
        };

        public static List<ProductDefinition> Build()
        {
            var result = new List<ProductDefinition>();
            KMUtil.EnsureFolder(KMPaths.Products);
            KMUtil.EnsureFolder(KMPaths.ProductPrefabs);

            foreach (var spec in s_Specs)
            {
                var definition = KMUtil.LoadOrCreate<ProductDefinition>($"{KMPaths.Products}/{spec.FileName}.asset");
                KMUtil.Set(definition, "m_ProductId", spec.Id);
                KMUtil.Set(definition, "m_NameKey", spec.NameKey);
                KMUtil.SetEnum(definition, "m_Category", (int)spec.Category);
                KMUtil.Set(definition, "m_MarketPrice", spec.MarketPrice);
                KMUtil.Set(definition, "m_UnitCost", spec.UnitCost);
                KMUtil.Set(definition, "m_Size", spec.Size);
                KMUtil.Set(definition, "m_Stackable", spec.Stackable);
                KMUtil.Set(definition, "m_LabelColor", spec.Label);

                var unit = BuildUnitPrefab(spec);
                KMUtil.Set(definition, "m_Prefab", unit);

                var box = BuildBoxPrefab(spec, definition);
                KMUtil.Set(definition, "m_BoxPrefab", box.GetComponent<ProductBox>());

                result.Add(definition);
            }

            AssetDatabase.SaveAssets();
            return result;
        }

        // ---------- one unit (what sits on the shelf) ----------

        static GameObject BuildUnitPrefab(Spec spec)
        {
            var root = new GameObject("Product_" + spec.FileName);
            var t = root.transform;
            var s = spec.Size;
            var label = KMPalette.Label(spec.FileName.ToLowerInvariant(), spec.Label);

            switch (spec.Shape)
            {
                case Shape.Bottle:
                    KMShapes.Cylinder(t, "Body", Vector3.zero, s.x * 0.96f, s.y * 0.8f, KMPalette.BottlePlastic);
                    KMShapes.Cylinder(t, "Label", new Vector3(0f, s.y * 0.25f, 0f), s.x, s.y * 0.3f, label);
                    KMShapes.Cylinder(t, "Cap", new Vector3(0f, s.y * 0.8f, 0f), s.x * 0.42f, s.y * 0.2f, KMPalette.CapWhite);
                    break;
                case Shape.Can:
                    KMShapes.Cylinder(t, "Body", Vector3.zero, s.x, s.y * 0.95f, label);
                    KMShapes.Cylinder(t, "Top", new Vector3(0f, s.y * 0.95f, 0f), s.x * 0.9f, s.y * 0.05f, KMPalette.CanSilver);
                    break;
                case Shape.Carton:
                    KMShapes.Box(t, "Body", new Vector3(-s.x / 2, 0f, -s.z / 2), new Vector3(s.x / 2, s.y, s.z / 2), label, null, false);
                    KMShapes.Box(t, "Band", new Vector3(-s.x / 2 - 0.001f, s.y * 0.55f, -s.z / 2 - 0.001f),
                        new Vector3(s.x / 2 + 0.001f, s.y * 0.8f, s.z / 2 + 0.001f), KMPalette.SignYellow, null, false);
                    break;
                case Shape.Bag:
                    var bag = KMPalette.Label("rice_bag", KMUtil.Hex("#F1EDE4"));
                    KMShapes.Box(t, "Body", new Vector3(-s.x / 2, 0f, -s.z / 2), new Vector3(s.x / 2, s.y * 0.9f, s.z / 2), bag, null, false);
                    KMShapes.Box(t, "Seal", new Vector3(-s.x * 0.47f, s.y * 0.9f, -s.z * 0.3f), new Vector3(s.x * 0.47f, s.y, s.z * 0.3f), bag, null, false);
                    KMShapes.Box(t, "Label", new Vector3(-s.x / 2 - 0.001f, s.y * 0.25f, -s.z / 2 - 0.001f),
                        new Vector3(s.x / 2 + 0.001f, s.y * 0.55f, s.z / 2 + 0.001f), label, null, false);
                    break;
            }

            return KMUtil.SavePrefab(root, $"{KMPaths.ProductPrefabs}/Product_{spec.FileName}.prefab");
        }

        // ---------- the cardboard delivery box ----------

        public static Vector3 OuterSize(Vector3 unit, Vector3Int grid)
        {
            var inner = new Vector3(
                grid.x * unit.x + (grid.x - 1) * k_Gap,
                grid.y * unit.y + (grid.y - 1) * k_Gap,
                grid.z * unit.z + (grid.z - 1) * k_Gap);
            return new Vector3(inner.x + 2 * k_Wall + 0.012f, inner.y + k_Wall + 0.015f, inner.z + 2 * k_Wall + 0.012f);
        }

        static GameObject BuildBoxPrefab(Spec spec, ProductDefinition definition)
        {
            var size = OuterSize(spec.Size, spec.Grid);
            var hx = size.x / 2;
            var hz = size.z / 2;
            var h = size.y;

            var root = new GameObject("Box_" + spec.FileName);
            var t = root.transform;
            var card = KMPalette.Cardboard;
            var inside = KMPalette.CardboardInside;

            KMShapes.Box(t, "Bottom", new Vector3(-hx, 0f, -hz), new Vector3(hx, k_Wall, hz), card, inside, false);
            KMShapes.Box(t, "WallFront", new Vector3(-hx, 0f, -hz), new Vector3(hx, h, -hz + k_Wall), card, card, false);
            KMShapes.Box(t, "WallBack", new Vector3(-hx, 0f, hz - k_Wall), new Vector3(hx, h, hz), card, card, false);
            KMShapes.Box(t, "WallLeft", new Vector3(-hx, 0f, -hz + k_Wall), new Vector3(-hx + k_Wall, h, hz - k_Wall), card, card, false);
            KMShapes.Box(t, "WallRight", new Vector3(hx - k_Wall, 0f, -hz + k_Wall), new Vector3(hx, h, hz - k_Wall), card, card, false);

            // Flaps hinge on the left and right top edges and meet in the middle when closed.
            var leftPivot = KMShapes.Group(t, "LeftFlap", new Vector3(-hx, h, 0f));
            KMShapes.Box(leftPivot.transform, "Flap", new Vector3(0f, 0f, -hz), new Vector3(hx, 0.006f, hz), card, card, false);
            KMShapes.Box(leftPivot.transform, "Tape", new Vector3(hx - 0.03f, 0.006f, -hz), new Vector3(hx, 0.008f, hz), KMPalette.Tape, null, false);

            var rightPivot = KMShapes.Group(t, "RightFlap", new Vector3(hx, h, 0f));
            KMShapes.Box(rightPivot.transform, "Flap", new Vector3(-hx, 0f, -hz), new Vector3(0f, 0.006f, hz), card, card, false);
            KMShapes.Box(rightPivot.transform, "Tape", new Vector3(-hx, 0.006f, -hz), new Vector3(-hx + 0.03f, 0.008f, hz), KMPalette.Tape, null, false);

            // Product sticker on the front and back so you can see what is inside.
            var label = KMPalette.Label(spec.FileName.ToLowerInvariant(), spec.Label);
            var stickerW = Mathf.Min(0.16f, size.x * 0.6f) / 2;
            var stickerH = Mathf.Min(0.1f, h * 0.5f);
            var stickerY = h * 0.5f - stickerH / 2;
            KMShapes.Box(t, "StickerFront", new Vector3(-stickerW, stickerY, -hz - 0.002f), new Vector3(stickerW, stickerY + stickerH, -hz), label, null, false);
            KMShapes.Box(t, "StickerBack", new Vector3(-stickerW, stickerY, hz), new Vector3(stickerW, stickerY + stickerH, hz + 0.002f), label, null, false);

            var content = KMShapes.Group(t, "Content", new Vector3(0f, k_Wall, 0f));

            var collider = root.AddComponent<BoxCollider>();
            collider.size = size;
            collider.center = new Vector3(0f, h / 2, 0f);

            var body = root.AddComponent<Rigidbody>();
            body.mass = 2.5f;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.interpolation = RigidbodyInterpolation.Interpolate;

            var capacity = spec.Grid.x * spec.Grid.y * spec.Grid.z;
            var box = root.AddComponent<ProductBox>();
            KMUtil.Set(box, "m_Product", definition);
            KMUtil.Set(box, "m_Capacity", capacity);
            KMUtil.Set(box, "m_Count", capacity);
            KMUtil.Set(box, "m_Grid", spec.Grid);
            KMUtil.Set(box, "m_OuterSize", size);
            KMUtil.Set(box, "m_ContentRoot", content.transform);
            KMUtil.Set(box, "m_LeftFlap", leftPivot.transform);
            KMUtil.Set(box, "m_RightFlap", rightPivot.transform);

            return KMUtil.SavePrefab(root, $"{KMPaths.ProductPrefabs}/Box_{spec.FileName}.prefab");
        }
    }
}
