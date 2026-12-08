using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Random = System.Random;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// Realistic props as prefabs (Assets/_Game/Prefabs/Props):
    /// trees and bushes made of a bark trunk and alpha-cut leaf-cluster cards (about 300 triangles,
    /// light enough for phones), and the Poly Haven CC0 models with URP materials, colliders and a
    /// LOD group that culls them when they get small on screen.
    /// </summary>
    internal static class KMProps
    {
        const string k_Prefabs = KMPaths.Prefabs + "/Props";
        const string k_Vegetation = KMRealistic.Root + "/Vegetation";
        const string k_Models = KMRealistic.Root + "/Models";
        public const int TreeVariants = 3;
        public const int BushVariants = 2;

        static readonly Dictionary<string, GameObject> s_Cache = new Dictionary<string, GameObject>();

        public static void Reset() => s_Cache.Clear();

        // ---------- vegetation ----------

        public static GameObject Tree(int variant) => Cached($"Tree_{variant}", () => BuildTree(variant, false));
        public static GameObject Bush(int variant) => Cached($"Bush_{variant}", () => BuildTree(variant, true));

        static GameObject BuildTree(int variant, bool bush)
        {
            var name = bush ? $"Bush_{variant}" : $"Tree_{variant}";
            var rnd = new Random(1000 + variant * 17 + (bush ? 500 : 0));
            var mesh = new Mesh { name = name };
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var trunkTris = new List<int>();
            var leafTris = new List<int>();

            var trunkHeight = bush ? 0.25f : 2.2f + variant * 0.35f;
            var crownCenter = new Vector3(0f, bush ? 0.55f : trunkHeight + 1.3f, 0f);
            var crownRadius = bush ? new Vector3(0.75f, 0.5f, 0.75f) : new Vector3(1.9f, 1.6f, 1.9f) * (1f + variant * 0.12f);

            if (!bush)
                AddTrunk(vertices, normals, uvs, trunkTris, 0.16f, 0.09f, trunkHeight + 0.9f, 7);

            var cards = bush ? 10 : 26;
            var cardSize = bush ? 0.9f : 1.7f;
            for (var i = 0; i < cards; i++)
            {
                // Points inside the crown ellipsoid, a bit more toward the outside.
                var dir = new Vector3((float)rnd.NextDouble() * 2 - 1, (float)rnd.NextDouble() * 2 - 1, (float)rnd.NextDouble() * 2 - 1);
                if (dir.sqrMagnitude < 0.001f)
                    dir = Vector3.up;
                dir.Normalize();
                var distance = Mathf.Pow((float)rnd.NextDouble(), 0.5f) * 0.8f;
                var center = crownCenter + Vector3.Scale(dir * distance, crownRadius);
                var rotation = Quaternion.Euler((float)rnd.NextDouble() * 50f - 25f, (float)rnd.NextDouble() * 360f, (float)rnd.NextDouble() * 50f - 25f);
                var size = cardSize * (0.75f + (float)rnd.NextDouble() * 0.5f);
                AddCard(vertices, normals, uvs, leafTris, center, rotation, size, crownCenter, crownRadius);
                AddCard(vertices, normals, uvs, leafTris, center, rotation * Quaternion.Euler(0f, 90f, 0f), size, crownCenter, crownRadius);
            }

            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(trunkTris, 0);
            mesh.SetTriangles(leafTris, 1);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            var meshPath = $"{k_Vegetation}/Meshes/{name}.asset";
            SaveMesh(mesh, meshPath);

            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { BarkMaterial(), LeafMaterial(variant) };
            if (!bush)
            {
                var trunk = go.AddComponent<CapsuleCollider>();
                trunk.radius = 0.2f;
                trunk.height = trunkHeight + 0.5f;
                trunk.center = new Vector3(0f, (trunkHeight + 0.5f) / 2f, 0f);
            }
            AddCullLod(go, renderer, bush ? 0.02f : 0.012f);
            return SavePrefab(go, name);
        }

        static void AddTrunk(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> tris, float r0, float r1, float height, int sides)
        {
            var start = v.Count;
            for (var ring = 0; ring <= 1; ring++)
            {
                var y = ring * height;
                var r = ring == 0 ? r0 : r1;
                for (var i = 0; i <= sides; i++)
                {
                    var a = i / (float)sides * Mathf.PI * 2f;
                    var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    v.Add(dir * r + Vector3.up * y);
                    n.Add(dir);
                    uv.Add(new Vector2(i / (float)sides * 2f, y));
                }
            }
            for (var i = 0; i < sides; i++)
            {
                var a = start + i;
                var b = start + i + 1;
                var c = start + sides + 1 + i;
                var d = start + sides + 2 + i;
                tris.AddRange(new[] { a, c, b, b, c, d });
            }
        }

        static void AddCard(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> tris, Vector3 center, Quaternion rotation,
            float size, Vector3 crownCenter, Vector3 crownRadius)
        {
            var start = v.Count;
            var h = size / 2f;
            var corners = new[] { new Vector3(-h, -h, 0f), new Vector3(h, -h, 0f), new Vector3(-h, h, 0f), new Vector3(h, h, 0f) };
            var uvCorners = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
            for (var i = 0; i < 4; i++)
            {
                var p = center + rotation * corners[i];
                v.Add(p);
                // Normals point out of the crown so the cards shade like one soft volume.
                var outward = Vector3.Scale(p - crownCenter, new Vector3(1f / crownRadius.x, 1f / crownRadius.y, 1f / crownRadius.z));
                n.Add((outward.normalized + Vector3.up * 0.35f).normalized);
                uv.Add(uvCorners[i]);
            }
            tris.AddRange(new[] { start, start + 2, start + 1, start + 1, start + 2, start + 3 });
        }

        static Material BarkMaterial()
        {
            var bark = AssetDatabase.LoadAssetAtPath<Texture2D>($"{k_Vegetation}/bark_albedo.jpg");
            var material = KMMaterials.Textured("veg_bark", bark, 1.2f, 0.1f);
            material.enableInstancing = true;
            return material;
        }

        static Material LeafMaterial(int variant)
        {
            var letter = (char)('a' + variant % 3);
            var texture = KMRealistic.LoadCutout($"{k_Vegetation}/leaf_cluster_{letter}.png");
            var material = KMMaterials.Label($"veg_leaves_{letter}", texture, 0.22f);
            material.SetFloat("_AlphaClip", 1f);
            material.SetFloat("_Cutoff", 0.45f);
            material.EnableKeyword("_ALPHATEST_ON");
            material.SetFloat("_Cull", (float)CullMode.Off);
            material.SetOverrideTag("RenderType", "TransparentCutout");
            material.renderQueue = (int)RenderQueue.AlphaTest;
            material.doubleSidedGI = true;
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        // ---------- Poly Haven models ----------

        public const string TrashCan = "metal_trash_can";
        public const string PlanterBox = "planter_box_01";
        public const string UtilityBox = "utility_box_01";
        public const string CashRegister = "CashRegister_01";
        public const string WetFloorSign = "WetFloorSign_01";
        public const string PlasticCrate = "plastic_crate_01";
        public const string HandTruck = "hand_truck";
        public const string TrashBag = "trashbag";
        public const string Chair = "plastic_monobloc_chair_01";
        public const string CardboardBox = "cardboard_box_01";

        /// <summary>The model as a prefab, or null when its files are missing.</summary>
        public static GameObject Model(string id, bool collider = true, float cullScreenHeight = 0.015f) =>
            Cached(id, () => BuildModel(id, collider, cullScreenHeight));

        static GameObject BuildModel(string id, bool collider, float cull)
        {
            var folder = $"{k_Models}/{id}";
            var fbxPath = $"{folder}/{id}.fbx";
            var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[KurdiMart] Model '{id}' is missing. Run: python Tools/prepare_realistic_art.py");
                return null;
            }
            if (importer.importAnimation || importer.importCameras || importer.importLights)
            {
                importer.importAnimation = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.animationType = ModelImporterAnimationType.None;
                importer.SaveAndReimport();
            }

            var sets = new Dictionary<string, Material>();
            foreach (var file in Directory.GetFiles(folder, "*_albedo.*"))
            {
                var fileName = Path.GetFileName(file);
                if (fileName.EndsWith(".meta"))
                    continue;
                var prefix = fileName.Substring(0, fileName.IndexOf("_albedo", System.StringComparison.Ordinal));
                var set = KMRealistic.LoadFiles(file.Replace('\\', '/'), $"{folder}/{prefix}_normal.jpg", $"{folder}/{prefix}_mask.png");
                var material = KMMaterials.Pbr("prop_" + prefix, set, 1f, Color.white);
                material.enableInstancing = true;
                if (fileName.EndsWith(".png"))
                {
                    material.SetFloat("_AlphaClip", 1f);
                    material.SetFloat("_Cutoff", 0.5f);
                    material.EnableKeyword("_ALPHATEST_ON");
                    material.renderQueue = (int)RenderQueue.AlphaTest;
                }
                sets[prefix] = material;
            }

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            var go = (GameObject)Object.Instantiate(model);
            go.name = id;
            foreach (var renderer in go.GetComponentsInChildren<Renderer>(true))
            {
                var slots = renderer.sharedMaterials;
                for (var i = 0; i < slots.Length; i++)
                    slots[i] = Match(slots[i] != null ? slots[i].name : id, sets, id);
                renderer.sharedMaterials = slots;
            }

            var bounds = Bounds(go);
            if (collider && bounds.size != Vector3.zero)
            {
                var box = go.AddComponent<BoxCollider>();
                box.center = go.transform.InverseTransformPoint(bounds.center);
                box.size = bounds.size;
            }
            var renderers = go.GetComponentsInChildren<Renderer>(true);
            var lod = go.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(cull, renderers) });
            lod.RecalculateBounds();
            return SavePrefab(go, id);
        }

        static Material Match(string slotName, Dictionary<string, Material> sets, string id)
        {
            slotName = slotName.Replace(" (Instance)", string.Empty);
            if (sets.TryGetValue(slotName, out var exact))
                return exact;
            Material best = null;
            var bestLength = -1;
            foreach (var pair in sets)
            {
                if ((slotName.Contains(pair.Key) || pair.Key.Contains(slotName)) && pair.Key.Length > bestLength)
                {
                    best = pair.Value;
                    bestLength = pair.Key.Length;
                }
            }
            if (best != null)
                return best;
            return sets.TryGetValue(id, out var main) ? main : first(sets);

            static Material first(Dictionary<string, Material> all)
            {
                foreach (var pair in all)
                    return pair.Value;
                return null;
            }
        }

        static Bounds Bounds(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
                return default;
            var bounds = renderers[0].bounds;
            foreach (var r in renderers)
                bounds.Encapsulate(r.bounds);
            return bounds;
        }

        /// <summary>World-space height of a prop prefab (for placing things on top of it).</summary>
        public static float Height(GameObject prefab) => prefab == null ? 0f : Bounds(prefab).size.y;

        // ---------- helpers ----------

        static GameObject Cached(string key, System.Func<GameObject> make)
        {
            if (!s_Cache.TryGetValue(key, out var prefab) || prefab == null)
            {
                prefab = make();
                s_Cache[key] = prefab;
            }
            return prefab;
        }

        static void AddCullLod(GameObject go, Renderer renderer, float cull)
        {
            var lod = go.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(cull, new[] { renderer }) });
            lod.RecalculateBounds();
        }

        static void SaveMesh(Mesh mesh, string path)
        {
            KMUtil.EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(mesh);
            }
            else
            {
                AssetDatabase.CreateAsset(mesh, path);
            }
        }

        static GameObject SavePrefab(GameObject go, string name)
        {
            KMUtil.EnsureFolder(k_Prefabs);
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{k_Prefabs}/{name}.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }

        /// <summary>Places a prop prefab (kept linked to its prefab) and returns the instance.</summary>
        public static GameObject Place(GameObject prefab, Transform parent, Vector3 localPosition, float yaw = 0f, float scale = 1f)
        {
            if (prefab == null)
                return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.SetLocalPositionAndRotation(localPosition, Quaternion.Euler(0f, yaw, 0f));
            go.transform.localScale = Vector3.one * scale;
            return go;
        }
    }
}
