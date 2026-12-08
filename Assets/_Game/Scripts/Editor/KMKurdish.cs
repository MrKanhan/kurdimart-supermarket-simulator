using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// Kurdish traditional outfits made from the Rocketbox avatars:
    ///   men   - "shal u shapik" (jacket and trousers of one wool fabric), a wide patterned waist sash
    ///           ("pishten") and a wrapped "jamana" turban;
    ///   women - a long, bright dress ("kras") with gold sparkle, a dark vest ("kawa") with gold trim
    ///           and a gold waist band.
    /// The clothing texture is recolored per body region: each triangle is painted into UV space with
    /// the body part its skeleton weights belong to, so hands, faces and shoes keep their colors and
    /// the cloth keeps its folds and seams (only the color changes).
    /// </summary>
    static class KMKurdish
    {
        const string k_Art = "Assets/_Game/Art/Characters/Kurdish";
        const string k_Prefabs = "Assets/_Game/Prefabs/Characters";
        const int k_Size = 1024;

        enum Region : byte { None, Keep, Torso, Arm, Leg }

        struct Outfit
        {
            public string Id, Base, Fabric, Second, Accent, Turban;
            public bool Female;
        }

        // Fabric = jacket/trousers or dress; Second = sash or vest; Accent = sash stripes or gold;
        // Turban = jamana pattern color (men).
        static readonly Outfit[] s_Outfits =
        {
            new Outfit { Id = "Kurd_M1", Base = "Male_Adult_14", Fabric = "#6A5A48", Second = "#8E2B22", Accent = "#E9DFC8", Turban = "#1B1B1B" },
            new Outfit { Id = "Kurd_M2", Base = "Business_Male_06", Fabric = "#4B5058", Second = "#7A5A2E", Accent = "#D9C38A", Turban = "#9E1B1B" },
            new Outfit { Id = "Kurd_M3", Base = "Male_Adult_05", Fabric = "#857659", Second = "#3F4F7A", Accent = "#E2D3A8", Turban = "#1B1B1B" },
            new Outfit { Id = "Kurd_M4", Base = "Male_Adult_12", Fabric = "#5D5E46", Second = "#6B2A3A", Accent = "#D8CBB0", Turban = "#2B2B2B" },
            new Outfit { Id = "Kurd_F1", Base = "Female_Adult_06", Fabric = "#5B2A86", Second = "#1E1424", Accent = "#D9B44A", Female = true },
            new Outfit { Id = "Kurd_F2", Base = "Female_Adult_06", Fabric = "#0F6B4C", Second = "#5A1621", Accent = "#E0BE5C", Female = true },
            new Outfit { Id = "Kurd_F3", Base = "Female_Adult_10", Fabric = "#A3162B", Second = "#16213F", Accent = "#E2C15E", Female = true },
            new Outfit { Id = "Kurd_F4", Base = "Female_Adult_10", Fabric = "#1D4FA0", Second = "#4A2A14", Accent = "#E7C766", Female = true },
        };

        /// <summary>Builds every outfit and returns (male, female) prefab lists.</summary>
        public static (List<GameObject> male, List<GameObject> female) Build()
        {
            var male = new List<GameObject>();
            var female = new List<GameObject>();
            KMUtil.EnsureFolder(k_Art);
            foreach (var outfit in s_Outfits)
            {
                var prefab = BuildOutfit(outfit);
                if (prefab != null)
                    (outfit.Female ? female : male).Add(prefab);
            }
            return (male, female);
        }

        static GameObject BuildOutfit(Outfit outfit)
        {
            var basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{k_Prefabs}/{outfit.Base}.prefab");
            if (basePrefab == null)
                return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = outfit.Id;
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            try
            {
                var skinned = go.GetComponentInChildren<SkinnedMeshRenderer>(true);
                var materials = skinned.sharedMaterials;
                var bodySlot = -1;
                for (var i = 0; i < materials.Length; i++)
                {
                    if (materials[i] != null && materials[i].name.EndsWith("_body"))
                        bodySlot = i;
                }
                if (bodySlot < 0)
                    return null;
                var bodyMaterial = materials[bodySlot];
                var albedoPath = AssetDatabase.GetAssetPath(bodyMaterial.GetTexture("_BaseMap"));
                if (string.IsNullOrEmpty(albedoPath))
                    return null;

                var body = new BodyInfo(skinned);
                var texturePath = $"{k_Art}/{outfit.Id}_body_albedo.jpg";
                var pixels = Recolor(LoadPixels(albedoPath), body, bodySlot, outfit);
                SaveJpg(pixels, texturePath);

                var material = new Material(bodyMaterial) { name = $"npc_{outfit.Id}_body" };
                material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
                material = SaveMaterial(material, $"{k_Art}/npc_{outfit.Id}_body.mat");
                materials[bodySlot] = material;
                skinned.sharedMaterials = materials;

                if (!outfit.Female)
                    AddTurban(go, body, outfit);

                return PrefabUtility.SaveAsPrefabAsset(go, $"{k_Prefabs}/{outfit.Id}.prefab");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // ---------- body analysis ----------

        sealed class BodyInfo
        {
            public readonly Mesh Mesh;
            public readonly Vector3[] World;
            public readonly Region[] Regions;
            public readonly float PelvisY;
            public readonly Transform Head;
            public readonly Vector2[] Uv;

            public BodyInfo(SkinnedMeshRenderer skinned)
            {
                Mesh = skinned.sharedMesh;
                Uv = Mesh.uv;
                var baked = new Mesh();
                skinned.BakeMesh(baked, true);
                var local = baked.vertices;
                World = new Vector3[local.Length];
                var matrix = Matrix4x4.TRS(skinned.transform.position, skinned.transform.rotation, Vector3.one);
                for (var i = 0; i < local.Length; i++)
                    World[i] = matrix.MultiplyPoint3x4(local[i]);
                Object.DestroyImmediate(baked);

                var bones = skinned.bones;
                var boneRegion = new Region[bones.Length];
                for (var b = 0; b < bones.Length; b++)
                {
                    var name = bones[b] != null ? bones[b].name : string.Empty;
                    if (name.Contains("Pelvis"))
                        PelvisY = bones[b].position.y;
                    if (name.EndsWith("Head"))
                        Head = bones[b];
                    boneRegion[b] = RegionOf(name);
                }
                var weights = Mesh.boneWeights;
                Regions = new Region[World.Length];
                for (var i = 0; i < weights.Length; i++)
                    Regions[i] = boneRegion[weights[i].boneIndex0];
            }

            static Region RegionOf(string bone)
            {
                if (bone.Contains("Hand") || bone.Contains("Finger") || bone.Contains("Foot") || bone.Contains("Toe")
                    || bone.Contains("Head") || bone.Contains("Neck") || bone.Contains("Jaw") || bone.Contains("Eye"))
                    return Region.Keep;
                if (bone.Contains("Thigh") || bone.Contains("Calf"))
                    return Region.Leg;
                if (bone.Contains("UpperArm") || bone.Contains("Forearm") || bone.Contains("ForeTwist") || bone.Contains("Arm"))
                    return Region.Arm;
                return Region.Torso;
            }
        }

        // ---------- texture recolor ----------

        static Color[] LoadPixels(string assetPath)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            texture.LoadImage(File.ReadAllBytes(assetPath));
            if (texture.width != k_Size)
            {
                var rt = RenderTexture.GetTemporary(k_Size, k_Size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(texture, rt);
                var previous = RenderTexture.active;
                RenderTexture.active = rt;
                var resized = new Texture2D(k_Size, k_Size, TextureFormat.RGBA32, false);
                resized.ReadPixels(new Rect(0, 0, k_Size, k_Size), 0, 0);
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(texture);
                texture = resized;
            }
            var pixels = texture.GetPixels();
            Object.DestroyImmediate(texture);
            return pixels;
        }

        static Color[] Recolor(Color[] source, BodyInfo body, int submesh, Outfit outfit)
        {
            // 1. Paint each triangle's region and height into UV space.
            var region = new Region[k_Size * k_Size];
            var height = new float[k_Size * k_Size];
            var tris = body.Mesh.GetTriangles(submesh);
            for (var t = 0; t < tris.Length; t += 3)
            {
                int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                var r = Majority(body.Regions[a], body.Regions[b], body.Regions[c]);
                Raster(body.Uv[a], body.Uv[b], body.Uv[c], body.World[a].y, body.World[b].y, body.World[c].y, r, region, height);
            }
            Dilate(region, height, 3);

            // 2. Average brightness of the cloth, so folds keep their relative shading.
            double sum = 0;
            var count = 0;
            for (var i = 0; i < source.Length; i++)
            {
                if (region[i] == Region.Torso || region[i] == Region.Arm || region[i] == Region.Leg)
                {
                    sum += Luma(source[i]);
                    count++;
                }
            }
            var average = count > 0 ? (float)(sum / count) : 0.5f;
            var localMean = BoxBlur(source, 14);

            var fabric = KMUtil.Hex(outfit.Fabric);
            var second = KMUtil.Hex(outfit.Second);
            var accent = KMUtil.Hex(outfit.Accent);
            var random = new System.Random(outfit.Id.GetHashCode());
            var pelvis = body.PelvisY;
            var result = new Color[source.Length];
            for (var y = 0; y < k_Size; y++)
            {
                for (var x = 0; x < k_Size; x++)
                {
                    var i = y * k_Size + x;
                    var original = source[i];
                    var r = region[i];
                    if (r == Region.None || r == Region.Keep)
                    {
                        result[i] = original;
                        continue;
                    }
                    // Keep the folds (detail against the local average), drop most of the old color blocks.
                    var local = Mathf.Max(0.04f, localMean[i]);
                    var shade = Mathf.Clamp(Mathf.Pow(Luma(original) / local, 0.9f) * Mathf.Pow(local / Mathf.Max(0.05f, average), 0.2f), 0.5f, 1.4f);
                    var h = height[i] - pelvis;
                    Color color;
                    if (!outfit.Female)
                        color = MenColor(r, h, fabric, second, accent, x, y);
                    else
                        color = WomenColor(r, h, fabric, second, accent, x, y, region);
                    // A little woven texture.
                    var weave = 1f + ((x + y) % 4 == 0 ? 0.025f : 0f) - ((x * 7 + y * 3) % 11 == 0 ? 0.03f : 0f)
                        + (float)(random.NextDouble() - 0.5) * 0.04f;
                    color *= shade * weave;
                    color.a = original.a;
                    result[i] = color;
                }
            }
            return result;
        }

        static Color MenColor(Region region, float aboveHips, Color fabric, Color sash, Color stripe, int x, int y)
        {
            // The sash: a wide band of cloth wound around the waist, with stripes across it.
            if (region == Region.Torso && aboveHips > -0.02f && aboveHips < 0.2f)
            {
                var band = Mathf.Repeat(aboveHips * 100f, 4f);
                if (band < 0.45f)
                    return stripe;
                if (band > 2f && band < 2.25f)
                    return Color.Lerp(stripe, sash, 0.5f);
                // Small diamonds along the sash.
                var d = Mathf.Abs(Mathf.Repeat(x / 9f, 2f) - 1f) + Mathf.Abs(Mathf.Repeat(aboveHips * 50f, 2f) - 1f);
                return d < 0.35f ? Color.Lerp(sash, stripe, 0.55f) : sash;
            }
            return fabric;
        }

        static Color WomenColor(Region region, float aboveHips, Color dress, Color vest, Color gold, int x, int y, Region[] map)
        {
            // Gold band at the waist.
            if (region == Region.Torso && aboveHips > 0.12f && aboveHips < 0.17f)
                return gold * (((x / 3) % 2 == 0) ? 1f : 0.85f);
            if (region == Region.Torso && aboveHips >= 0.17f)
            {
                // The vest: gold trim where it meets the sleeves, gold dots of embroidery.
                if (NearRegion(map, x, y, Region.Arm, 7))
                    return gold;
                if ((x % 14 == 0 && y % 14 == 0) || ((x + 7) % 14 == 0 && (y + 7) % 14 == 0))
                    return Color.Lerp(vest, gold, 0.8f);
                return vest;
            }
            // The dress: sparkling sequins in a diamond lattice.
            var px = Mathf.Repeat(x + (y / 12 % 2) * 6, 12f);
            var py = Mathf.Repeat(y, 12f);
            if (Mathf.Abs(px - 6f) + Mathf.Abs(py - 6f) < 1.6f)
                return Color.Lerp(dress, gold, 0.75f) * 1.25f;
            return dress;
        }

        static bool NearRegion(Region[] map, int x, int y, Region wanted, int radius)
        {
            for (var dy = -radius; dy <= radius; dy += 2)
            {
                for (var dx = -radius; dx <= radius; dx += 2)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx >= 0 && ny >= 0 && nx < k_Size && ny < k_Size && map[ny * k_Size + nx] == wanted)
                        return true;
                }
            }
            return false;
        }

        static Region Majority(Region a, Region b, Region c)
        {
            if (a == b || a == c)
                return a;
            if (b == c)
                return b;
            // Mixed triangle: keep skin and shoes safe.
            if (a == Region.Keep || b == Region.Keep || c == Region.Keep)
                return Region.Keep;
            return a;
        }

        static void Raster(Vector2 ua, Vector2 ub, Vector2 uc, float ha, float hb, float hc, Region r, Region[] map, float[] heights)
        {
            Vector2 pa = Wrap(ua) * k_Size, pb = Wrap(ub) * k_Size, pc = Wrap(uc) * k_Size;
            var minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pa.x, Mathf.Min(pb.x, pc.x))));
            var maxX = Mathf.Min(k_Size - 1, Mathf.CeilToInt(Mathf.Max(pa.x, Mathf.Max(pb.x, pc.x))));
            var minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pa.y, Mathf.Min(pb.y, pc.y))));
            var maxY = Mathf.Min(k_Size - 1, Mathf.CeilToInt(Mathf.Max(pa.y, Mathf.Max(pb.y, pc.y))));
            var area = Edge(pa, pb, pc);
            if (Mathf.Abs(area) < 1e-6f)
                return;
            for (var y = minY; y <= maxY; y++)
            {
                for (var x = minX; x <= maxX; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    var w0 = Edge(pb, pc, p) / area;
                    var w1 = Edge(pc, pa, p) / area;
                    var w2 = 1f - w0 - w1;
                    if (w0 < -0.01f || w1 < -0.01f || w2 < -0.01f)
                        continue;
                    var i = y * k_Size + x;
                    map[i] = r;
                    heights[i] = w0 * ha + w1 * hb + w2 * hc;
                }
            }
        }

        static Vector2 Wrap(Vector2 uv) => new Vector2(Mathf.Repeat(uv.x, 1f), Mathf.Repeat(uv.y, 1f));

        static float Edge(Vector2 a, Vector2 b, Vector2 p) => (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);

        /// <summary>Grows painted areas into empty pixels so UV island borders don't keep the old color.</summary>
        static void Dilate(Region[] map, float[] heights, int passes)
        {
            for (var pass = 0; pass < passes; pass++)
            {
                var copy = (Region[])map.Clone();
                for (var y = 1; y < k_Size - 1; y++)
                {
                    for (var x = 1; x < k_Size - 1; x++)
                    {
                        var i = y * k_Size + x;
                        if (copy[i] != Region.None)
                            continue;
                        foreach (var n in new[] { i - 1, i + 1, i - k_Size, i + k_Size })
                        {
                            if (copy[n] != Region.None)
                            {
                                map[i] = copy[n];
                                heights[i] = heights[n];
                                break;
                            }
                        }
                    }
                }
            }
        }

        /// <summary>Average brightness around each pixel (separable box blur).</summary>
        static float[] BoxBlur(Color[] source, int radius)
        {
            var luma = new float[source.Length];
            for (var i = 0; i < source.Length; i++)
                luma[i] = Luma(source[i]);
            var temp = new float[source.Length];
            for (var y = 0; y < k_Size; y++)
            {
                float acc = 0;
                var n = 0;
                for (var x = -radius; x < k_Size + radius; x++)
                {
                    if (x + radius < k_Size) { acc += luma[y * k_Size + x + radius]; n++; }
                    if (x - radius - 1 >= 0) { acc -= luma[y * k_Size + x - radius - 1]; n--; }
                    if (x >= 0 && x < k_Size)
                        temp[y * k_Size + x] = acc / Mathf.Max(1, n);
                }
            }
            var result = new float[source.Length];
            for (var x = 0; x < k_Size; x++)
            {
                float acc = 0;
                var n = 0;
                for (var y = -radius; y < k_Size + radius; y++)
                {
                    if (y + radius < k_Size) { acc += temp[(y + radius) * k_Size + x]; n++; }
                    if (y - radius - 1 >= 0) { acc -= temp[(y - radius - 1) * k_Size + x]; n--; }
                    if (y >= 0 && y < k_Size)
                        result[y * k_Size + x] = acc / Mathf.Max(1, n);
                }
            }
            return result;
        }

        static float Luma(Color c) => c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;

        static void SaveJpg(Color[] pixels, string path)
        {
            var texture = new Texture2D(k_Size, k_Size, TextureFormat.RGB24, false);
            texture.SetPixels(pixels);
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToJPG(90));
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.maxTextureSize = k_Size;
            importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            {
                name = "Android", overridden = true, maxTextureSize = 1024, format = TextureImporterFormat.Automatic
            });
            importer.SaveAndReimport();
        }

        static Material SaveMaterial(Material material, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(material, path);
                return material;
            }
            existing.CopyPropertiesFromMaterial(material);
            existing.shader = material.shader;
            existing.shaderKeywords = material.shaderKeywords;
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(material);
            return existing;
        }

        // ---------- jamana turban ----------

        static void AddTurban(GameObject go, BodyInfo body, Outfit outfit)
        {
            if (body.Head == null)
                return;
            // Head shape from the skin of the head only (the hair/eyelash cards reach higher than the scalp).
            var skinned = go.GetComponentInChildren<SkinnedMeshRenderer>(true);
            var onHead = new bool[body.World.Length];
            var slots = skinned.sharedMaterials;
            for (var m = 0; m < slots.Length && m < body.Mesh.subMeshCount; m++)
            {
                if (slots[m] == null || !slots[m].name.EndsWith("_head"))
                    continue;
                foreach (var index in body.Mesh.GetTriangles(m))
                    onHead[index] = true;
            }
            var top = float.MinValue;
            for (var i = 0; i < body.World.Length; i++)
            {
                if (onHead[i] && body.World[i].y > body.Head.position.y - 0.05f)
                    top = Mathf.Max(top, body.World[i].y);
            }
            if (top == float.MinValue)
                return;
            var crown = new List<Vector3>();
            for (var i = 0; i < body.World.Length; i++)
            {
                var v = body.World[i];
                // Forehead level: where the wrap sits, the head is at its widest.
                if (onHead[i] && v.y > top - 0.13f && v.y < top - 0.05f
                    && Mathf.Abs(v.x - body.Head.position.x) < 0.2f && Mathf.Abs(v.z - body.Head.position.z) < 0.2f)
                    crown.Add(v);
            }
            if (crown.Count < 10)
                return;
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var v in crown)
            {
                minX = Mathf.Min(minX, v.x);
                maxX = Mathf.Max(maxX, v.x);
                minZ = Mathf.Min(minZ, v.z);
                maxZ = Mathf.Max(maxZ, v.z);
            }
            var center = new Vector3((minX + maxX) / 2f, top, (minZ + maxZ) / 2f);
            var rx = (maxX - minX) / 2f + 0.008f;
            var rz = (maxZ - minZ) / 2f + 0.008f;

            var mesh = TurbanMesh(rx, rz);
            mesh.name = "turban_" + outfit.Id;
            var meshPath = $"{k_Art}/turban_{outfit.Id}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existing != null)
            {
                existing.Clear();
                existing.vertices = mesh.vertices;
                existing.normals = mesh.normals;
                existing.uv = mesh.uv;
                existing.triangles = mesh.triangles;
                existing.RecalculateBounds();
                existing.RecalculateTangents();
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(mesh);
                mesh = existing;
            }
            else
            {
                AssetDatabase.CreateAsset(mesh, meshPath);
            }

            var turban = new GameObject("Jamana");
            turban.transform.SetPositionAndRotation(center, Quaternion.identity);
            turban.AddComponent<MeshFilter>().sharedMesh = mesh;
            turban.AddComponent<MeshRenderer>().sharedMaterial = JamanaMaterial(outfit.Turban);
            turban.transform.SetParent(body.Head, true);
        }

        static Mesh TurbanMesh(float rx, float rz)
        {
            const int rings = 14, segments = 36;
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            for (var r = 0; r <= rings; r++)
            {
                var t = r / (float)rings;
                // Profile: starts on the forehead, puffs out, closes over the crown.
                // Rounded, wide wrap from the top of the forehead (above the brows) over the crown.
                var y = -0.07f + t * 0.14f;
                var scale = t < 0.4f ? Mathf.Lerp(1.06f, 1.22f, Mathf.Sin(t / 0.4f * Mathf.PI * 0.5f))
                    : 1.22f * Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow((t - 0.4f) / 0.6f, 2f)));
                for (var s = 0; s <= segments; s++)
                {
                    var angle = s / (float)segments * Mathf.PI * 2f;
                    var dx = Mathf.Sin(angle);
                    var dz = Mathf.Cos(angle);
                    // Diagonal folds of the wound cloth, a little lower over the forehead.
                    var fold = 1f + 0.05f * Mathf.Sin(angle * 2f + t * 17f) * (1f - t * 0.6f);
                    var front = Mathf.Max(0f, dz);
                    vertices.Add(new Vector3(dx * rx * scale * fold, y - front * 0.01f * (1f - t), dz * rz * scale * fold));
                    uvs.Add(new Vector2(s / (float)segments * 3f, t * 1.4f));
                }
            }
            var row = segments + 1;
            for (var r = 0; r < rings; r++)
            {
                for (var s = 0; s < segments; s++)
                {
                    int a = r * row + s, b = a + 1, c = a + row, d = c + 1;
                    triangles.AddRange(new[] { a, b, c, b, d, c });
                }
            }
            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Material JamanaMaterial(string colorHex)
        {
            var key = colorHex.TrimStart('#').ToLowerInvariant();
            var texturePath = $"{k_Art}/jamana_{key}.png";
            var color = KMUtil.Hex(colorHex);
            var light = new Color(0.93f, 0.92f, 0.88f);
            const int size = 256;
            var texture = new Texture2D(size, size, TextureFormat.RGB24, false);
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    // The jamana pattern: a light cloth with small dark diamonds and fine lines.
                    var cx = Mathf.Repeat(x, 32f) - 16f;
                    var cy = Mathf.Repeat(y + (x / 32 % 2) * 16, 32f) - 16f;
                    var diamond = Mathf.Abs(cx) + Mathf.Abs(cy);
                    var c = light;
                    if (diamond < 9f || (diamond > 11f && diamond < 13.5f))
                        c = color;
                    if (y % 16 < 3)
                        c = Color.Lerp(c, color, 0.75f);
                    var noise = 1f + (Mathf.PerlinNoise(x * 0.2f, y * 0.2f) - 0.5f) * 0.12f;
                    texture.SetPixel(x, y, c * noise);
                }
            }
            texture.Apply();
            File.WriteAllBytes(texturePath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(texturePath, ImportAssetOptions.ForceUpdate);
            var loaded = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            var material = KMMaterials.Textured("jamana_" + key, loaded, 1f, 0.15f);
            material.SetTextureScale("_BaseMap", Vector2.one);
            return material;
        }
    }
}
