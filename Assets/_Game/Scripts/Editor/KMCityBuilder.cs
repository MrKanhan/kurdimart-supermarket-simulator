using System.Collections.Generic;
using KurdiMart.Delivery;
using KurdiMart.World;
using UnityEngine;
using UnityEngine.Rendering;
using Random = System.Random;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// Builds an original, bright stylized city around the player's supermarket: a boulevard with a
    /// grass median, cross streets, paver sidewalks, colorful 2-5 floor buildings with awnings,
    /// balconies and rooftop water tanks, a park, a car shop and 10 supermarket plots.
    /// World layout (meters): boulevard along x at z = 0, streets at x = -120/-40/40/120 and z = +-88.
    /// </summary>
    internal static class KMCityBuilder
    {
        public const float Curb = 0.15f;

        const float k_MinX = -175f;
        const float k_MaxX = 175f;
        const float k_MinZ = -145f;
        const float k_MaxZ = 135f;
        const float k_Sidewalk = 4f;
        const float k_BoulevardHalf = 10f;
        const float k_MedianHalf = 3f;
        const float k_StreetHalf = 5f;
        const float k_CrosswalkHalf = 2.5f;
        const float k_LineY = 0.012f;

        static readonly float[] s_StreetX = { -120f, -40f, 40f, 120f };
        static readonly float[] s_StreetZ = { -88f, 88f };
        static readonly (float min, float max)[] s_XSpans = { (-175f, -125f), (-115f, -45f), (-35f, 35f), (45f, 115f), (125f, 175f) };
        static readonly (float min, float max)[] s_ZSpans = { (-145f, -93f), (-83f, -10f), (10f, 83f), (93f, 135f) };

        // Plot 1 is the player's store; the others are free in Phase 1 (Phase 6 fills them with other players).
        static readonly (int number, float x, bool north)[] s_Plots =
        {
            (1, -15f, true), (2, 15f, true), (3, -65f, true), (4, 65f, true), (5, -95f, true), (6, 95f, true),
            (7, -65f, false), (8, 65f, false), (9, -95f, false), (10, 95f, false)
        };

        enum Style
        {
            Shop,
            Apartment,
            House
        }

        public sealed class Result
        {
            public GameObject Root;
            public readonly List<SupermarketPlot> Plots = new List<SupermarketPlot>();
            public SupermarketPlot PlayerPlot;
            public Transform PlayerStore;
        }

        static Random s_Rnd;
        static Transform s_DeliveryPoints;
        static int s_DeliveryCount;

        public static Result Build(GameObject storePrefab)
        {
            s_Rnd = new Random(20261208);
            s_DeliveryCount = 0;

            var result = new Result { Root = new GameObject("City") };
            var city = result.Root.transform;
            s_DeliveryPoints = KMShapes.Group(city, "DeliveryPoints", Vector3.zero).transform;

            BuildGround(city);
            BuildBlocks(city);
            BuildBoulevard(city);
            BuildMarkings(city);
            BuildPlots(city, storePrefab, result);
            BuildBuildings(city);
            BuildPark(city);
            BuildVehicleShop(city);
            BuildStreetFurniture(city);
            BuildCars(city);
            BuildBounds(city);

            var skip = new HashSet<GameObject>();
            if (result.PlayerStore != null)
                skip.Add(result.PlayerStore.gameObject);
            KMUtil.MakeStatic(result.Root, skip);
            return result;
        }

        // ---------- random helpers (seeded, so every build makes the same city) ----------

        static float Range(float min, float max) => min + (float)s_Rnd.NextDouble() * (max - min);
        static int Int(int minInclusive, int maxInclusive) => s_Rnd.Next(minInclusive, maxInclusive + 1);
        static bool Chance(float p) => s_Rnd.NextDouble() < p;

        static Transform Group(Transform parent, string name) => KMShapes.Group(parent, name, Vector3.zero).transform;

        /// <summary>Splits [min, max] around gaps (center, half width); keeps pieces longer than 1 m.</summary>
        static List<(float a, float b)> Segments(float min, float max, IEnumerable<(float center, float half)> gaps)
        {
            var cuts = new List<(float a, float b)>();
            foreach (var (center, half) in gaps)
                cuts.Add((center - half, center + half));
            cuts.Sort((p, q) => p.a.CompareTo(q.a));

            var result = new List<(float a, float b)>();
            var start = min;
            foreach (var (a, b) in cuts)
            {
                if (a - start > 1f)
                    result.Add((start, Mathf.Min(a, max)));
                start = Mathf.Max(start, b);
            }
            if (max - start > 1f)
                result.Add((start, max));
            return result;
        }

        static IEnumerable<(float, float)> StreetGapsX(float extra)
        {
            foreach (var x in s_StreetX)
                yield return (x, k_StreetHalf + extra);
        }

        static bool NearAny(float value, IEnumerable<float> centers, float distance)
        {
            foreach (var c in centers)
            {
                if (Mathf.Abs(value - c) < distance)
                    return true;
            }
            return false;
        }

        // ---------- ground, blocks, boulevard ----------

        static void BuildGround(Transform city)
        {
            var g = Group(city, "Ground");
            KMShapes.Box(g, "Asphalt", new Vector3(k_MinX, -1f, k_MinZ), new Vector3(k_MaxX, 0f, k_MaxZ), KMPalette.Concrete, KMPalette.Asphalt);
            // Countryside around the city, softened by fog.
            KMShapes.Box(g, "Fields", new Vector3(-700f, -1.3f, -700f), new Vector3(700f, -0.05f, 700f), KMPalette.Grass, KMPalette.Grass, false);
        }

        static void BuildBlocks(Transform city)
        {
            var g = Group(city, "Blocks");
            foreach (var (x0, x1) in s_XSpans)
            {
                foreach (var (z0, z1) in s_ZSpans)
                    KMShapes.Box(g, $"Block_{x0:0}_{z0:0}", new Vector3(x0, 0f, z0), new Vector3(x1, Curb, z1), KMPalette.Curb, KMPalette.Pavers);
            }
        }

        static void BuildBoulevard(Transform city)
        {
            var g = Group(city, "BoulevardMedian");
            var gaps = new List<(float, float)>(StreetGapsX(0f)) { (0f, k_CrosswalkHalf) };
            var index = 0;
            foreach (var (a, b) in Segments(k_MinX, k_MaxX, gaps))
            {
                KMShapes.Box(g, $"Median{index++}", new Vector3(a, 0f, -k_MedianHalf), new Vector3(b, 0.22f, k_MedianHalf), KMPalette.Curb, KMPalette.Grass);
                for (var x = a + 6f; x < b - 4f; x += 14f)
                    Tree(g, new Vector3(x, 0.22f, 0f), 1.1f);
                for (var x = a + 13f; x < b - 4f; x += 14f)
                    Bush(g, new Vector3(x, 0.22f, 0f));
            }
        }

        // ---------- road markings: three meshes (white, yellow, pink) ----------

        static void BuildMarkings(Transform city)
        {
            var g = Group(city, "RoadMarkings");
            var white = new KMMeshes.QuadBatch();
            var yellow = new KMMeshes.QuadBatch();
            var pink = new KMMeshes.QuadBatch();
            const float w = 0.15f;

            // Boulevard: yellow lines along the curbs and the median, white dashes between the lanes.
            var crosswalkX = new List<float> { 0f };
            foreach (var x in s_StreetX)
            {
                crosswalkX.Add(x - k_StreetHalf - 3f);
                crosswalkX.Add(x + k_StreetHalf + 3f);
            }

            var laneGaps = new List<(float, float)>(StreetGapsX(5.5f));
            foreach (var x in crosswalkX)
                laneGaps.Add((x, 3f));

            foreach (var (a, b) in Segments(k_MinX, k_MaxX, StreetGapsX(0f)))
            {
                foreach (var z in new[] { k_BoulevardHalf - 0.35f, -(k_BoulevardHalf - 0.35f), k_MedianHalf + 0.35f, -(k_MedianHalf + 0.35f) })
                    yellow.Add(a, z - w / 2, b, z + w / 2, k_LineY);
            }
            foreach (var (a, b) in Segments(k_MinX, k_MaxX, laneGaps))
            {
                Dashes(white, a, b, 6.5f, true);
                Dashes(white, a, b, -6.5f, true);
            }

            // Cross streets.
            var nsGaps = new List<(float, float)> { (0f, k_BoulevardHalf) };
            foreach (var z in s_StreetZ)
                nsGaps.Add((z, k_StreetHalf));
            foreach (var x in s_StreetX)
            {
                foreach (var (a, b) in Segments(k_MinZ, k_MaxZ, nsGaps))
                {
                    yellow.Add(x - k_StreetHalf + 0.3f, a, x - k_StreetHalf + 0.45f, b, k_LineY);
                    yellow.Add(x + k_StreetHalf - 0.45f, a, x + k_StreetHalf - 0.3f, b, k_LineY);
                    Dashes(white, a + 2f, b - 2f, x, false);
                }
            }
            foreach (var z in s_StreetZ)
            {
                foreach (var (a, b) in Segments(k_MinX, k_MaxX, StreetGapsX(0f)))
                {
                    yellow.Add(a, z - k_StreetHalf + 0.3f, b, z - k_StreetHalf + 0.45f, k_LineY);
                    yellow.Add(a, z + k_StreetHalf - 0.45f, b, z + k_StreetHalf - 0.3f, k_LineY);
                    Dashes(white, a + 2f, b - 2f, z, true);
                }
            }

            // Pink zebra crossings over the boulevard.
            foreach (var x in crosswalkX)
            {
                for (var z = -k_BoulevardHalf + 0.5f; z < k_BoulevardHalf - 0.5f; z += 1f)
                {
                    var onMedian = Mathf.Abs(z + 0.25f) < k_MedianHalf && Mathf.Abs(x) > 0.1f;
                    if (!onMedian)
                        pink.Add(x - 2f, z, x + 2f, z + 0.5f, k_LineY);
                }
            }

            MeshObject(g, "MarkingsWhite", white.Build("Markings_White"), KMPalette.MarkWhite);
            MeshObject(g, "MarkingsYellow", yellow.Build("Markings_Yellow"), KMPalette.MarkYellow);
            MeshObject(g, "Crosswalks", pink.Build("Markings_Pink"), KMPalette.MarkPink);
        }

        static void Dashes(KMMeshes.QuadBatch batch, float a, float b, float c, bool alongX)
        {
            const float dash = 3f;
            const float gap = 3f;
            const float w = 0.15f;
            for (var s = a + 1f; s + dash <= b - 1f; s += dash + gap)
            {
                if (alongX)
                    batch.Add(s, c - w / 2, s + dash, c + w / 2, k_LineY);
                else
                    batch.Add(c - w / 2, s, c + w / 2, s + dash, k_LineY);
            }
        }

        static void MeshObject(Transform parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ---------- supermarket plots ----------

        static void BuildPlots(Transform city, GameObject storePrefab, Result result)
        {
            var g = Group(city, "SupermarketPlots");
            foreach (var (number, x, north) in s_Plots)
            {
                var z = north ? k_BoulevardHalf + k_Sidewalk : -(k_BoulevardHalf + k_Sidewalk);
                var plotGo = KMShapes.Group(g, $"Plot_{number:00}", new Vector3(x, Curb, z), north ? 0f : 180f);
                var plot = plotGo.AddComponent<SupermarketPlot>();
                KMUtil.Set(plot, "m_PlotNumber", number);

                var isPlayer = number == 1;
                KMUtil.SetEnum(plot, "m_State", (int)(isPlayer ? PlotState.PlayerStore : PlotState.ForSale));
                if (isPlayer)
                {
                    var store = KMStoreBuilder.PlaceInstance(storePrefab, plotGo.transform, "Store_KurdiMart", new Vector3(0f, 0f, 2f), 0f);
                    result.PlayerStore = store.transform;
                    var spawn = KMShapes.Group(plotGo.transform, "SpawnPoint", new Vector3(0f, KMStoreBuilder.FloorTop + 0.05f, 4.4f));
                    KMUtil.Set(plot, "m_SpawnPoint", spawn.transform);
                    Label(plotGo.transform, "label.your_store", 0, new Vector3(0f, KMStoreBuilder.WallHeight + 2.4f, 1.4f), true, 90f);
                    BuildStoreSurroundings(plotGo.transform);
                    result.PlayerPlot = plot;
                }
                else
                {
                    BuildForSalePlot(plotGo.transform, number);
                }
                result.Plots.Add(plot);
            }
        }

        static void Label(Transform parent, string key, int number, Vector3 localPosition, bool highlight, float maxDistance)
        {
            var go = KMShapes.Group(parent, "Label_" + key, localPosition);
            var label = go.AddComponent<WorldLabel>();
            KMUtil.Set(label, "m_Key", key);
            KMUtil.Set(label, "m_Number", number);
            KMUtil.Set(label, "m_Highlight", highlight);
            KMUtil.Set(label, "m_MaxDistance", maxDistance);
        }

        static void BuildStoreSurroundings(Transform plot)
        {
            foreach (var x in new[] { -3.2f, 3.2f })
            {
                var planter = KMShapes.Group(plot, "Planter", new Vector3(x, 0f, 0.9f)).transform;
                var box = KMProps.Model(KMProps.PlanterBox);
                if (box != null)
                {
                    KMProps.Place(box, planter, Vector3.zero, 90f);
                    var top = KMProps.Height(box);
                    KMProps.Place(KMProps.Bush(0), planter, new Vector3(-0.35f, top - 0.15f, 0f), 30f, 0.55f);
                    KMProps.Place(KMProps.Bush(1), planter, new Vector3(0.35f, top - 0.15f, 0f), 200f, 0.5f);
                }
                else
                {
                    KMShapes.Box(planter, "Box", new Vector3(-0.9f, 0f, -0.35f), new Vector3(0.9f, 0.5f, 0.35f), KMPalette.Concrete);
                }
            }

            // Loading area beside the store (the back hall upgrade fills the space behind it).
            var back = KMShapes.Group(plot, "LoadingArea", new Vector3(8.75f, 0f, 6f), 90f).transform;
            KMShapes.Box(back, "Pallet1", new Vector3(-0.6f, 0f, -0.5f), new Vector3(0.6f, 0.14f, 0.5f), KMPalette.Pallet);
            KMShapes.Box(back, "Pallet2", new Vector3(-0.6f, 0.14f, -0.5f), new Vector3(0.6f, 0.28f, 0.5f), KMPalette.Pallet);
            var crate = KMProps.Model(KMProps.PlasticCrate);
            KMProps.Place(crate, back, new Vector3(1.3f, 0f, -0.2f), 5f);
            KMProps.Place(crate, back, new Vector3(1.9f, 0f, -0.15f), -8f);
            KMProps.Place(KMProps.Model(KMProps.CardboardBox), back, new Vector3(0f, 0.28f, 0f), 12f);
            KMProps.Place(KMProps.Model(KMProps.HandTruck), back, new Vector3(-1.2f, 0f, 0.3f), 160f);
            KMProps.Place(KMProps.Model(KMProps.TrashBag, false), back, new Vector3(2.6f, 0f, 0.4f), 40f);
            KMProps.Place(KMProps.Model(KMProps.TrashBag, false), back, new Vector3(2.9f, 0f, 0.1f), 200f);
            KMProps.Place(KMProps.Model(KMProps.UtilityBox), back, new Vector3(-2.4f, 0f, 0.5f), 180f);
        }

        static void BuildForSalePlot(Transform plot, int number)
        {
            KMShapes.Box(plot, "Dirt", new Vector3(-9.5f, 0f, 0.6f), new Vector3(9.5f, 0.02f, 19.5f), KMPalette.Dirt, KMPalette.Dirt, false);

            var fence = Group(plot, "Fence");
            FenceLine(fence, new Vector3(-9.8f, 0f, 0.4f), new Vector3(-9.8f, 0f, 19.8f));
            FenceLine(fence, new Vector3(-9.8f, 0f, 19.8f), new Vector3(9.8f, 0f, 19.8f));
            FenceLine(fence, new Vector3(9.8f, 0f, 0.4f), new Vector3(9.8f, 0f, 19.8f));
            FenceLine(fence, new Vector3(-9.8f, 0f, 0.4f), new Vector3(-2.5f, 0f, 0.4f));
            FenceLine(fence, new Vector3(2.5f, 0f, 0.4f), new Vector3(9.8f, 0f, 0.4f));

            var sign = KMShapes.Group(plot, "ForSaleSign", new Vector3(-5f, 0f, 1.2f)).transform;
            KMShapes.Box(sign, "PostL", new Vector3(-1.25f, 0f, -0.05f), new Vector3(-1.15f, 2.8f, 0.05f), KMPalette.Wood);
            KMShapes.Box(sign, "PostR", new Vector3(1.15f, 0f, -0.05f), new Vector3(1.25f, 2.8f, 0.05f), KMPalette.Wood);
            KMShapes.Box(sign, "Board", new Vector3(-1.6f, 1.5f, -0.08f), new Vector3(1.6f, 2.8f, -0.03f), KMPalette.SignYellow, null, false);
            KMShapes.Box(sign, "Stripe", new Vector3(-1.6f, 1.5f, -0.09f), new Vector3(1.6f, 1.7f, -0.08f), KMPalette.StoreGreen, null, false);
            Label(plot, "label.plot_free", number, new Vector3(-5f, 3.5f, 1.2f), false, 45f);
        }

        static void FenceLine(Transform parent, Vector3 from, Vector3 to)
        {
            var length = Vector3.Distance(from, to);
            var posts = Mathf.Max(1, Mathf.RoundToInt(length / 2.5f));
            for (var i = 0; i <= posts; i++)
            {
                var p = Vector3.Lerp(from, to, i / (float)posts);
                KMShapes.Box(parent, "Post", p + new Vector3(-0.05f, 0f, -0.05f), p + new Vector3(0.05f, 1.1f, 0.05f), KMPalette.Wood, null, false);
            }
            var alongX = Mathf.Abs(to.x - from.x) > Mathf.Abs(to.z - from.z);
            var t = alongX ? new Vector3(0f, 0f, 0.03f) : new Vector3(0.03f, 0f, 0f);
            KMShapes.Box(parent, "RailTop", from - t + Vector3.up * 0.95f, to + t + Vector3.up * 1.02f, KMPalette.Wood);
            KMShapes.Box(parent, "RailLow", from - t + Vector3.up * 0.45f, to + t + Vector3.up * 0.52f, KMPalette.Wood, null, false);
        }

        // ---------- buildings ----------

        static void BuildBuildings(Transform city)
        {
            var g = Group(city, "Buildings");
            var inset = k_Sidewalk;

            // Far rows behind the cross streets (z = +-88): shops and apartments facing the street.
            for (var i = 0; i < s_XSpans.Length; i++)
            {
                var (x0, x1) = s_XSpans[i];
                Row(g, $"FarNorth{i}", new Vector3(x0 + inset, Curb, 93f + inset), Vector3.right, Vector3.forward, x1 - x0 - 2 * inset,
                    i % 2 == 0 ? Style.Shop : Style.Apartment, 12f, 18f);
                Row(g, $"FarSouth{i}", new Vector3(x0 + inset, Curb, -93f - inset), Vector3.right, Vector3.back, x1 - x0 - 2 * inset,
                    i % 2 == 0 ? Style.Apartment : Style.Shop, 12f, 18f);
            }

            // Plot blocks: courtyard houses on the north side (delivery addresses), apartments on the south side.
            foreach (var i in new[] { 1, 2, 3 })
            {
                var (x0, x1) = s_XSpans[i];
                Row(g, $"Houses{i}", new Vector3(x0 + inset, Curb, 83f - inset), Vector3.right, Vector3.back, x1 - x0 - 2 * inset, Style.House, 10f, 12f);
                BackyardTrees(g, x0 + 7f, x1 - 7f, 40f, 63f);
            }
            foreach (var i in new[] { 1, 3 })
            {
                var (x0, x1) = s_XSpans[i];
                Row(g, $"Apartments{i}", new Vector3(x0 + inset, Curb, -83f + inset), Vector3.right, Vector3.forward, x1 - x0 - 2 * inset, Style.Apartment, 13f, 15f);
                BackyardTrees(g, x0 + 7f, x1 - 7f, -61f, -40f);
            }

            // Edge blocks: shops on the boulevard, apartments on the cross streets.
            Row(g, "WestNorthFront", new Vector3(-175f + inset, Curb, 10f + inset), Vector3.right, Vector3.forward, 50f - 2 * inset, Style.Shop, 12f, 16f);
            Row(g, "WestNorthBack", new Vector3(-175f + inset, Curb, 83f - inset), Vector3.right, Vector3.back, 50f - 2 * inset, Style.Apartment, 12f, 16f);
            Row(g, "WestSouthFront", new Vector3(-175f + inset, Curb, -10f - inset), Vector3.right, Vector3.back, 50f - 2 * inset, Style.Shop, 12f, 16f);
            Row(g, "WestSouthBack", new Vector3(-175f + inset, Curb, -83f + inset), Vector3.right, Vector3.forward, 50f - 2 * inset, Style.Apartment, 12f, 16f);
            Row(g, "EastSouthFront", new Vector3(125f + inset, Curb, -10f - inset), Vector3.right, Vector3.back, 50f - 2 * inset, Style.Shop, 12f, 16f);
            Row(g, "EastSouthBack", new Vector3(125f + inset, Curb, -83f + inset), Vector3.right, Vector3.forward, 50f - 2 * inset, Style.Apartment, 12f, 16f);
            Row(g, "EastNorthBack", new Vector3(125f + inset, Curb, 83f - inset), Vector3.right, Vector3.back, 50f - 2 * inset, Style.Apartment, 12f, 16f);
        }

        /// <summary>A row of buildings along 'along', fronts facing away from 'inward' (toward the street).</summary>
        static void Row(Transform parent, string name, Vector3 origin, Vector3 along, Vector3 inward, float length,
            Style style, float minDepth, float maxDepth)
        {
            var g = Group(parent, name);
            var front = -inward;
            var yaw = Mathf.Atan2(-front.x, -front.z) * Mathf.Rad2Deg;
            var u = 0f;
            var index = 0;
            while (length - u >= 9f)
            {
                var width = Mathf.Round(Mathf.Min(style == Style.House ? Range(11f, 14f) : Range(11f, 17f), length - u));
                var depth = Mathf.Round(Range(minDepth, maxDepth));
                var center = origin + along * (u + width / 2f) + inward * (depth / 2f);
                int floors;
                switch (style)
                {
                    case Style.House: floors = 2; break;
                    case Style.Apartment: floors = Int(3, 5); break;
                    default: floors = Int(2, 4); break;
                }
                Building(g, $"{name}_{index}", center, width, depth, yaw, floors, style);

                if (style == Style.House)
                {
                    var door = center + front * (depth / 2f + 1.2f);
                    var marker = KMShapes.Group(s_DeliveryPoints, $"DeliveryPoint_{++s_DeliveryCount:00}", door, yaw + 180f);
                    marker.transform.position = door;
                    Mailbox(marker.transform, s_DeliveryCount);
                }

                u += width + Mathf.Round(Range(2f, 4f));
                index++;
            }
        }

        /// <summary>
        /// A mailbox beside the house's front step: the home-delivery address (DeliveryHouse) with
        /// a floating marker that shows while the local player carries a parcel for this house.
        /// </summary>
        static void Mailbox(Transform point, int number)
        {
            var box = KMShapes.Group(point, "Mailbox", new Vector3(1.6f, 0f, 0f)).transform;
            KMShapes.Box(box, "Post", new Vector3(-0.04f, 0f, -0.04f), new Vector3(0.04f, 1.0f, 0.04f), KMPalette.Dark, null, false);
            KMShapes.Box(box, "Box", new Vector3(-0.2f, 1.0f, -0.15f), new Vector3(0.2f, 1.32f, 0.15f), KMPalette.StoreGreen, null, false);
            KMShapes.Box(box, "Lid", new Vector3(-0.21f, 1.32f, -0.16f), new Vector3(0.21f, 1.36f, 0.16f), KMPalette.Metal, null, false);
            var collider = box.gameObject.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, 0.8f, 0f);
            collider.size = new Vector3(0.6f, 1.6f, 0.6f);

            var markerGo = KMShapes.Group(box, "Marker", new Vector3(0f, 3.2f, 0f));
            var marker = markerGo.AddComponent<WorldLabel>();
            KMUtil.Set(marker, "m_Highlight", true);
            KMUtil.Set(marker, "m_MaxDistance", 500f);
            KMUtil.Set(marker, "m_CheckOcclusion", false);
            marker.enabled = false;

            var house = box.gameObject.AddComponent<DeliveryHouse>();
            KMUtil.Set(house, "m_Number", number);
            KMUtil.Set(house, "m_Marker", marker);
        }

        static void Building(Transform parent, string name, Vector3 center, float width, float depth, float yaw, int floors, Style style)
        {
            var g = KMShapes.Group(parent, name, center, yaw).transform;
            var hw = width / 2f;
            var hd = depth / 2f;
            var height = floors * 3f;
            var facade = s_Rnd.Next(KMPalette.FacadeCount);

            KMShapes.Box(g, "Body", new Vector3(-hw, 0f, -hd), new Vector3(hw, height, hd), KMPalette.Facade(facade), KMPalette.Roof);
            KMShapes.Box(g, "Cornice", new Vector3(-hw - 0.15f, height - 0.1f, -hd - 0.15f), new Vector3(hw + 0.15f, height + 0.35f, hd + 0.15f),
                KMPalette.Trim, KMPalette.Roof, false);
            KMShapes.Box(g, "Plinth", new Vector3(-hw - 0.05f, 0f, -hd - 0.05f), new Vector3(hw + 0.05f, 0.35f, hd + 0.05f), KMPalette.Concrete, null, false);

            switch (style)
            {
                case Style.Shop:
                    ShopFront(g, hw, hd);
                    break;
                case Style.House:
                    KMShapes.Box(g, "Door", new Vector3(-0.6f, 0f, -hd - 0.06f), new Vector3(0.6f, 2.3f, -hd), KMPalette.Door, null, false);
                    KMShapes.Box(g, "Step", new Vector3(-1f, 0f, -hd - 0.7f), new Vector3(1f, 0.15f, -hd), KMPalette.Concrete);
                    KMShapes.Box(g, "DoorCanopy", new Vector3(-1f, 2.45f, -hd - 0.8f), new Vector3(1f, 2.55f, -hd), KMPalette.Awning(s_Rnd.Next(KMPalette.AwningCount)), null, false);
                    break;
                case Style.Apartment:
                    KMShapes.Box(g, "Entrance", new Vector3(-1f, 0f, -hd - 0.06f), new Vector3(1f, 2.5f, -hd), KMPalette.ShopWindow, null, false);
                    Balconies(g, hw, hd, floors);
                    break;
            }

            Rooftop(g, hw, hd, height + 0.35f);
        }

        static void ShopFront(Transform g, float hw, float hd)
        {
            var awning = KMPalette.Awning(s_Rnd.Next(KMPalette.AwningCount));
            KMShapes.Box(g, "ShopWindow", new Vector3(-hw + 0.8f, 0.35f, -hd - 0.06f), new Vector3(hw - 0.8f, 2.7f, -hd), KMPalette.ShopWindow, null, false);
            KMShapes.Box(g, "ShopDoor", new Vector3(-0.7f, 0.35f, -hd - 0.08f), new Vector3(0.7f, 2.5f, -hd - 0.06f), KMPalette.Glass, null, false);
            KMShapes.BoxAt(g, "Awning", new Vector3(0f, 2.95f, -hd - 0.6f), new Vector3(hw * 2f - 1.2f, 0.08f, 1.3f),
                Quaternion.Euler(-18f, 0f, 0f), awning, null, false);
            KMShapes.Box(g, "AwningValance", new Vector3(-hw + 0.6f, 2.55f, -hd - 1.25f), new Vector3(hw - 0.6f, 2.78f, -hd - 1.2f), KMPalette.Trim, null, false);
            KMShapes.Box(g, "SignBoard", new Vector3(-hw + 1.5f, 3.2f, -hd - 0.12f), new Vector3(hw - 1.5f, 3.8f, -hd), KMPalette.Awning(s_Rnd.Next(KMPalette.AwningCount)), null, false);
        }

        static void Balconies(Transform g, float hw, float hd, int floors)
        {
            // Facade texture repeats every 3 m from the left edge, so window centers are at -hw + 1.5 + 3k.
            var columns = Mathf.FloorToInt(hw * 2f / 3f);
            for (var floor = 1; floor < floors; floor++)
            {
                var y = floor * 3f;
                for (var c = 0; c < columns; c += 2)
                {
                    var x = -hw + 1.5f + c * 3f;
                    KMShapes.Box(g, "BalconySlab", new Vector3(x - 1.1f, y - 0.1f, -hd - 1f), new Vector3(x + 1.1f, y + 0.05f, -hd), KMPalette.Concrete, null, false);
                    KMShapes.Box(g, "BalconyRail", new Vector3(x - 1.1f, y + 0.05f, -hd - 1f), new Vector3(x + 1.1f, y + 0.95f, -hd - 0.95f), KMPalette.Trim, null, false);
                }
            }
        }

        static void Rooftop(Transform g, float hw, float hd, float roofY)
        {
            var tankX = Range(-hw + 1.5f, hw - 1.5f);
            var tankZ = Range(-hd + 1.5f, hd - 1.5f);
            KMShapes.Box(g, "TankStand", new Vector3(tankX - 0.7f, roofY, tankZ - 0.7f), new Vector3(tankX + 0.7f, roofY + 0.5f, tankZ + 0.7f), KMPalette.Metal, null, false);
            KMShapes.Cylinder(g, "WaterTank", new Vector3(tankX, roofY + 0.5f, tankZ), 1.1f, 1.3f, KMPalette.WaterTank);

            var units = Int(1, 2);
            for (var i = 0; i < units; i++)
            {
                var x = Range(-hw + 1f, hw - 2f);
                var z = Range(-hd + 1f, hd - 2f);
                if (Mathf.Abs(x - tankX) < 2f && Mathf.Abs(z - tankZ) < 2f)
                    continue;
                KMShapes.Box(g, "ACUnit", new Vector3(x, roofY, z), new Vector3(x + 1.1f, roofY + 0.8f, z + 0.8f), KMPalette.Metal, null, false);
            }
        }

        static void BackyardTrees(Transform parent, float x0, float x1, float z0, float z1)
        {
            var g = Group(parent, "BackyardTrees");
            for (var x = x0; x <= x1; x += 10f)
            {
                for (var z = z0; z <= z1; z += 10f)
                {
                    if (Chance(0.65f))
                        Tree(g, new Vector3(x + Range(-2f, 2f), Curb, z + Range(-2f, 2f)), Chance(0.5f) ? 1f : 1.25f);
                }
            }
        }

        // ---------- park and car shop ----------

        static void BuildPark(Transform city)
        {
            var g = Group(city, "CityPark");
            const float x0 = -31f, x1 = 31f, z0 = -79f, z1 = -14f;
            const float cz = -47f;

            KMShapes.Box(g, "Lawn", new Vector3(x0, Curb, z0), new Vector3(x1, Curb + 0.05f, z1), KMPalette.Curb, KMPalette.Grass);
            KMShapes.Box(g, "PathEastWest", new Vector3(x0, Curb + 0.05f, cz - 1.5f), new Vector3(x1, Curb + 0.07f, cz + 1.5f), KMPalette.Pavers, KMPalette.Pavers);
            KMShapes.Box(g, "PathNorthSouth", new Vector3(-1.5f, Curb + 0.05f, z0), new Vector3(1.5f, Curb + 0.07f, z1), KMPalette.Pavers, KMPalette.Pavers);

            var fountain = KMShapes.Group(g, "Fountain", new Vector3(0f, Curb + 0.07f, cz)).transform;
            KMShapes.Cylinder(fountain, "Basin", Vector3.zero, 7f, 0.55f, KMPalette.Concrete, true);
            KMShapes.Cylinder(fountain, "Water", new Vector3(0f, 0.3f, 0f), 6.4f, 0.22f, KMPalette.Water);
            KMShapes.Cylinder(fountain, "Column", Vector3.zero, 0.7f, 1.8f, KMPalette.Concrete);
            KMShapes.Cylinder(fountain, "Bowl", new Vector3(0f, 1.8f, 0f), 1.8f, 0.25f, KMPalette.Concrete);

            for (var x = x0 + 4f; x <= x1 - 4f; x += 8f)
            {
                for (var z = z0 + 4f; z <= z1 - 4f; z += 8f)
                {
                    var nearPath = Mathf.Abs(x) < 4f || Mathf.Abs(z - cz) < 4f;
                    var nearFountain = Mathf.Abs(x) < 8f && Mathf.Abs(z - cz) < 8f;
                    if (nearPath || nearFountain || !Chance(0.75f))
                        continue;
                    Tree(g, new Vector3(x + Range(-1.5f, 1.5f), Curb + 0.05f, z + Range(-1.5f, 1.5f)), Chance(0.5f) ? 1.25f : 1f);
                }
            }

            foreach (var x in new[] { -20f, -10f, 10f, 20f })
            {
                // Benches face the path (a bench faces its local -z).
                Bench(g, new Vector3(x, Curb + 0.07f, cz + 2.4f), 0f);
                Bench(g, new Vector3(x, Curb + 0.07f, cz - 2.4f), 180f);
            }
            Label(g, "label.park", 0, new Vector3(0f, 5.5f, cz), false, 70f);
        }

        static void BuildVehicleShop(Transform city)
        {
            var g = KMShapes.Group(city, "VehicleShop", new Vector3(150f, Curb, 34f)).transform;
            const float hw = 16f, hd = 8f, height = 7f;
            KMShapes.Box(g, "Showroom", new Vector3(-hw, 0f, -hd), new Vector3(hw, height, hd), KMPalette.FacadePlain(4), KMPalette.Roof);
            KMShapes.Box(g, "GlassFront", new Vector3(-hw + 1f, 0.3f, -hd - 0.08f), new Vector3(hw - 1f, 5f, -hd), KMPalette.ShopWindow, null, false);
            KMShapes.Box(g, "Canopy", new Vector3(-hw, 5.2f, -hd - 2.5f), new Vector3(hw, 5.5f, -hd), KMPalette.Trim, null, false);
            KMShapes.Box(g, "SignBoard", new Vector3(-8f, 5.6f, -hd - 0.3f), new Vector3(8f, 6.8f, -hd), KMPalette.Car(2), null, false);
            Rooftop(g, hw, hd, height);

            var cars = Group(g, "DisplayCars");
            var showroom = new[] { KMCars.Body.Suv, KMCars.Body.Sedan, KMCars.Body.Pickup, KMCars.Body.Hatchback };
            for (var i = 0; i < 4; i++)
                KMCars.Place(cars, new Vector3(-12f + i * 8f, 0f, -hd - 6f), 30f, showroom[i], i * 3 + 1);
            Label(g, "label.vehicle_shop", 0, new Vector3(0f, 8.5f, -hd - 2f), false, 80f);
        }

        // ---------- street furniture ----------

        static void BuildStreetFurniture(Transform city)
        {
            var g = Group(city, "StreetFurniture");
            var lamps = Group(g, "Lamps");
            var trees = Group(g, "SidewalkTrees");
            var plotXsNorth = new List<float>();
            var plotXsSouth = new List<float>();
            foreach (var (_, x, north) in s_Plots)
                (north ? plotXsNorth : plotXsSouth).Add(x);

            var avoid = new List<float>(s_StreetX) { 0f };

            // Boulevard sidewalks.
            foreach (var north in new[] { true, false })
            {
                var lampZ = north ? k_BoulevardHalf + 0.6f : -(k_BoulevardHalf + 0.6f);
                var treeZ = north ? k_BoulevardHalf + 2.4f : -(k_BoulevardHalf + 2.4f);
                for (var x = -165f; x <= 165f; x += 20f)
                {
                    if (!NearAny(x, avoid, 8f))
                        Lamp(lamps, new Vector3(x, Curb, lampZ), north ? 180f : 0f);
                    var tx = x + 10f;
                    var plots = north ? plotXsNorth : plotXsSouth;
                    if (tx < 170f && !NearAny(tx, avoid, 8f) && !NearAny(tx, plots, 11f))
                        Tree(trees, new Vector3(tx, Curb, treeZ), 1f);
                }
            }

            // Cross street sidewalks.
            foreach (var sx in s_StreetX)
            {
                for (var z = -135f; z <= 125f; z += 25f)
                {
                    if (Mathf.Abs(z) < 16f || Mathf.Abs(Mathf.Abs(z) - 88f) < 10f)
                        continue;
                    Lamp(lamps, new Vector3(sx - k_StreetHalf - 0.6f, Curb, z), 90f);
                    Lamp(lamps, new Vector3(sx + k_StreetHalf + 0.6f, Curb, z + 12f), -90f);
                }
            }

            // In front of the player's store.
            var front = Group(g, "StoreFront");
            Bench(front, new Vector3(-21f, Curb, 12.6f), 0f);
            Bench(front, new Vector3(-9f, Curb, 12.6f), 0f);
            Bin(front, new Vector3(-19.6f, Curb, 12.6f));
            Bin(front, new Vector3(-10.4f, Curb, 12.6f));
            Bench(front, new Vector3(-5f, Curb, -12.6f), 180f);
            Bench(front, new Vector3(5f, Curb, -12.6f), 180f);
        }

        static void Lamp(Transform parent, Vector3 position, float yaw)
        {
            var g = KMShapes.Group(parent, "StreetLamp", position, yaw).transform;
            KMShapes.Box(g, "Base", new Vector3(-0.18f, 0f, -0.18f), new Vector3(0.18f, 0.5f, 0.18f), KMPalette.LampPole);
            KMShapes.Cylinder(g, "Pole", Vector3.zero, 0.16f, 6f, KMPalette.LampPole);
            KMShapes.Box(g, "Arm", new Vector3(-0.05f, 5.8f, 0f), new Vector3(0.05f, 5.9f, 1.3f), KMPalette.LampPole, null, false);
            KMShapes.Box(g, "Head", new Vector3(-0.22f, 5.65f, 1f), new Vector3(0.22f, 5.85f, 1.6f), KMPalette.LampPole, null, false);
            KMShapes.Box(g, "Glow", new Vector3(-0.18f, 5.62f, 1.05f), new Vector3(0.18f, 5.65f, 1.55f), KMPalette.LampGlow, null, false);
        }

        static void Tree(Transform parent, Vector3 position, float scale)
        {
            var realistic = KMProps.Tree(s_Rnd.Next(KMProps.TreeVariants));
            if (realistic != null)
            {
                KMProps.Place(realistic, parent, position, Range(0f, 360f), scale * Range(0.9f, 1.15f));
                return;
            }
            var g = KMShapes.Group(parent, "Tree", position, Range(0f, 90f)).transform;
            var trunk = 1.6f * scale;
            var size = 2.4f * scale;
            KMShapes.Box(g, "Trunk", new Vector3(-0.15f * scale, 0f, -0.15f * scale), new Vector3(0.15f * scale, trunk, 0.15f * scale), KMPalette.Trunk);
            var leaves = s_Rnd.Next(3);
            KMShapes.BoxAt(g, "Canopy", new Vector3(0f, trunk + size * 0.42f, 0f), new Vector3(size, size * 0.85f, size),
                Quaternion.identity, KMPalette.Leaves(leaves), null, false);
            KMShapes.BoxAt(g, "CanopyTop", new Vector3(0.15f * scale, trunk + size * 0.95f, -0.1f * scale), new Vector3(size * 0.62f, size * 0.5f, size * 0.62f),
                Quaternion.Euler(0f, 35f, 0f), KMPalette.Leaves(leaves + 1), null, false);
        }

        static void Bush(Transform parent, Vector3 position)
        {
            var realistic = KMProps.Bush(s_Rnd.Next(KMProps.BushVariants));
            if (realistic != null)
            {
                KMProps.Place(realistic, parent, position, Range(0f, 360f), Range(0.9f, 1.2f));
                return;
            }
            var g = KMShapes.Group(parent, "Bush", position, Range(0f, 90f)).transform;
            KMShapes.BoxAt(g, "Leaves", new Vector3(0f, 0.45f, 0f), new Vector3(1.3f, 0.9f, 1.3f), Quaternion.identity, KMPalette.Leaves(s_Rnd.Next(3)), null, false);
        }

        static void Bench(Transform parent, Vector3 position, float yaw)
        {
            var g = KMShapes.Group(parent, "Bench", position, yaw).transform;
            KMShapes.Box(g, "Seat", new Vector3(-0.9f, 0.42f, -0.22f), new Vector3(0.9f, 0.48f, 0.22f), KMPalette.Wood);
            KMShapes.Box(g, "Back", new Vector3(-0.9f, 0.55f, 0.18f), new Vector3(0.9f, 0.9f, 0.24f), KMPalette.Wood, null, false);
            KMShapes.Box(g, "LegL", new Vector3(-0.8f, 0f, -0.2f), new Vector3(-0.74f, 0.42f, 0.22f), KMPalette.Metal, null, false);
            KMShapes.Box(g, "LegR", new Vector3(0.74f, 0f, -0.2f), new Vector3(0.8f, 0.42f, 0.22f), KMPalette.Metal, null, false);
        }

        static void Bin(Transform parent, Vector3 position)
        {
            var can = KMProps.Model(KMProps.TrashCan);
            if (can != null)
            {
                KMProps.Place(can, parent, position, Range(0f, 360f));
                return;
            }
            var g = KMShapes.Group(parent, "Bin", position).transform;
            KMShapes.Cylinder(g, "Body", Vector3.zero, 0.45f, 0.8f, KMPalette.TrashBin, true);
            KMShapes.Cylinder(g, "Lid", new Vector3(0f, 0.8f, 0f), 0.5f, 0.05f, KMPalette.Dark);
        }

        // ---------- cars ----------

        static void BuildCars(Transform city)
        {
            var g = Group(city, "ParkedCars");
            foreach (var sx in s_StreetX)
            {
                foreach (var (z0, z1) in new[] { (15f, 80f), (-80f, -15f), (96f, 130f), (-140f, -96f) })
                {
                    for (var z = z0 + 3f; z < z1 - 3f; z += 7f)
                    {
                        if (Chance(0.45f))
                            Car(g, new Vector3(sx - 3.4f, 0f, z), 0f, s_Rnd.Next(KMCars.PaintCount));
                        if (Chance(0.45f))
                            Car(g, new Vector3(sx + 3.4f, 0f, z + 2f), 180f, s_Rnd.Next(KMCars.PaintCount));
                    }
                }
            }

            // A few cars on the boulevard (traffic drives on the right).
            var traffic = Group(city, "BoulevardTraffic");
            foreach (var x in new[] { -150f, -88f, -58f, 22f, 75f, 140f })
                Car(traffic, new Vector3(x, 0f, 8.25f), -90f, s_Rnd.Next(KMCars.PaintCount));
            foreach (var x in new[] { -135f, -72f, -25f, 58f, 98f, 160f })
                Car(traffic, new Vector3(x, 0f, -4.75f), 90f, s_Rnd.Next(KMCars.PaintCount));
        }

        static void Car(Transform parent, Vector3 position, float yaw, int color)
        {
            // Realistic generated cars (KMCars); the color picks the paint, a second roll the body type.
            KMCars.Place(parent, position, yaw, KMCars.PickBody(s_Rnd.Next()), color);
        }

        // ---------- invisible walls at the edge of the map ----------

        static void BuildBounds(Transform city)
        {
            var g = Group(city, "MapBounds");
            var cx = (k_MinX + k_MaxX) / 2f;
            var cz = (k_MinZ + k_MaxZ) / 2f;
            var sx = k_MaxX - k_MinX + 2f;
            var sz = k_MaxZ - k_MinZ + 2f;
            KMShapes.InvisibleBox(g, "West", new Vector3(k_MinX - 0.5f, 5f, cz), new Vector3(1f, 10f, sz));
            KMShapes.InvisibleBox(g, "East", new Vector3(k_MaxX + 0.5f, 5f, cz), new Vector3(1f, 10f, sz));
            KMShapes.InvisibleBox(g, "South", new Vector3(cx, 5f, k_MinZ - 0.5f), new Vector3(sx, 10f, 1f));
            KMShapes.InvisibleBox(g, "North", new Vector3(cx, 5f, k_MaxZ + 0.5f), new Vector3(sx, 10f, 1f));
        }
    }
}
