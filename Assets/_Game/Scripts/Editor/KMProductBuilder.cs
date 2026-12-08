using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using KurdiMart.Inventory;
using Unity.AI.Navigation;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// Builds the whole product catalog from ScriptableObjects/Source/products.tsv: label textures
    /// (drawn by Tools/Generate-ProductLabels.ps1), materials, a unit prefab, a networked delivery box
    /// prefab and a ProductDefinition per product, and the ProductCatalog asset that lists them.
    /// Brands are fictional and all artwork is generated: no real logos.
    /// </summary>
    internal static class KMProductBuilder
    {
        const float k_Wall = 0.008f;
        const float k_Gap = 0.004f;
        const int k_Segments = 16;
        const float k_PixelsPerMeter = 2400f;
        const int k_MaxLabelSize = 1024;
        const string k_LabelImportMarker = "km-label-v1";

        internal sealed class Row
        {
            public string Id;
            public ProductCategory Category;
            public ProductFixture Fixture;
            public string Shape;
            public Vector3 Size;
            public Vector3Int Grid;
            public bool Stackable;
            public long Market;
            public long Cost;
            public float Popularity;
            public int Level;
            public string Brand;
            public string Color;
            public string Accent;
            public string Style;
            public string Motif;
            public string MotifColor;
            public string Weight;
            public string Body;
            public string Cap;
            public string LabelEn;
            public string LabelAr;
            public string LabelCkb;

            public bool IsLathe => Shape == "bottle" || Shape == "can" || Shape == "tin" || Shape == "jar" || Shape == "tub";
            public int Capacity => Grid.x * Grid.y * Grid.z;
        }

        sealed class LabelPlan
        {
            public string Layout;
            public int Width;
            public int Height;
            public float Split = 0.5f;
            public bool Flat;
        }

        // Unit profiles (radius 1, height 1), bottom to top; a repeated point makes a hard edge.
        static readonly Vector2[] s_BottleBody =
        {
            new Vector2(0f, 0f), new Vector2(0.82f, 0f), new Vector2(0.82f, 0f), new Vector2(0.98f, 0.02f), new Vector2(1f, 0.06f),
            new Vector2(1f, 0.58f), new Vector2(0.97f, 0.64f), new Vector2(0.85f, 0.72f), new Vector2(0.55f, 0.81f),
            new Vector2(0.4f, 0.85f), new Vector2(0.36f, 0.87f), new Vector2(0.36f, 0.87f), new Vector2(0f, 0.87f)
        };
        static readonly Vector2[] s_BottleCap =
        {
            new Vector2(0f, 0.865f), new Vector2(0.42f, 0.865f), new Vector2(0.42f, 0.865f), new Vector2(0.42f, 0.985f),
            new Vector2(0.39f, 1f), new Vector2(0f, 1f)
        };
        static readonly Vector2[] s_CanBody =
        {
            new Vector2(0f, 0f), new Vector2(0.78f, 0f), new Vector2(0.78f, 0f), new Vector2(0.92f, 0.012f), new Vector2(1f, 0.05f),
            new Vector2(1f, 0.9f), new Vector2(0.9f, 0.965f), new Vector2(0.86f, 1f), new Vector2(0.86f, 1f), new Vector2(0f, 1f)
        };
        static readonly Vector2[] s_TinBody =
        {
            new Vector2(0f, 0f), new Vector2(0.96f, 0f), new Vector2(0.96f, 0f), new Vector2(1f, 0.025f), new Vector2(1f, 0.975f),
            new Vector2(0.96f, 1f), new Vector2(0.96f, 1f), new Vector2(0f, 1f)
        };
        static readonly Vector2[] s_JarBody =
        {
            new Vector2(0f, 0f), new Vector2(0.88f, 0f), new Vector2(0.88f, 0f), new Vector2(0.98f, 0.03f), new Vector2(1f, 0.08f),
            new Vector2(1f, 0.74f), new Vector2(0.93f, 0.8f), new Vector2(0.86f, 0.84f), new Vector2(0.86f, 0.84f), new Vector2(0f, 0.84f)
        };
        static readonly Vector2[] s_JarLid =
        {
            new Vector2(0f, 0.82f), new Vector2(0.92f, 0.82f), new Vector2(0.92f, 0.82f), new Vector2(0.92f, 0.97f),
            new Vector2(0.88f, 1f), new Vector2(0f, 1f)
        };
        static readonly Vector2[] s_TubBody =
        {
            new Vector2(0f, 0f), new Vector2(0.8f, 0f), new Vector2(0.8f, 0f), new Vector2(0.82f, 0.02f), new Vector2(0.98f, 0.86f),
            new Vector2(0.98f, 0.86f), new Vector2(0f, 0.86f)
        };
        static readonly Vector2[] s_TubLid =
        {
            new Vector2(0f, 0.85f), new Vector2(1.02f, 0.85f), new Vector2(1.02f, 0.85f), new Vector2(1.02f, 0.93f),
            new Vector2(0.97f, 1f), new Vector2(0f, 1f)
        };

        // ---------- entry point ----------

        public static ProductCatalog Build(bool forceLabels = false)
        {
            var rows = ReadCatalog(KMPaths.ProductsTsv);
            KMUtil.EnsureFolder(KMPaths.Products);
            KMUtil.EnsureFolder(KMPaths.ProductUnitPrefabs);
            KMUtil.EnsureFolder(KMPaths.ProductBoxPrefabs);
            KMProductMeshes.Reset();

            var labels = EnsureLabels(rows, forceLabels);

            var products = new List<ProductDefinition>();
            var keepAssets = new HashSet<string>();
            try
            {
                for (var i = 0; i < rows.Count; i++)
                {
                    var row = rows[i];
                    EditorUtility.DisplayProgressBar("KurdiMart", $"Building products ({i + 1}/{rows.Count}): {row.Id}", (float)i / rows.Count);
                    labels.TryGetValue(row.Id, out var label);
                    products.Add(BuildProduct(row, label, keepAssets));
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            var catalog = KMUtil.LoadOrCreate<ProductCatalog>(KMPaths.ProductCatalogAsset);
            KMUtil.SetArray(catalog, "m_Products", products);

            RemoveStale(KMPaths.Products, "t:ProductDefinition", keepAssets);
            RemoveStale(KMPaths.ProductPrefabs, "t:Prefab", keepAssets);
            AssetDatabase.SaveAssets();
            Debug.Log($"[KurdiMart] Built {products.Count} products.");
            return catalog;
        }

        [MenuItem("KurdiMart/Redraw All Product Labels", priority = 31)]
        static void RedrawLabelsMenu()
        {
            var rows = ReadCatalog(KMPaths.ProductsTsv);
            EnsureLabels(rows, true);
            AssetDatabase.SaveAssets();
        }

        static ProductDefinition BuildProduct(Row row, Texture2D label, HashSet<string> keep)
        {
            var definitionPath = $"{KMPaths.Products}/{row.Id}.asset";
            var definition = KMUtil.LoadOrCreate<ProductDefinition>(definitionPath);
            keep.Add(definitionPath);

            KMUtil.Set(definition, "m_ProductId", row.Id);
            KMUtil.Set(definition, "m_NameKey", "product." + row.Id);
            KMUtil.Set(definition, "m_Brand", row.Brand);
            KMUtil.SetEnum(definition, "m_Category", (int)row.Category);
            KMUtil.SetEnum(definition, "m_Fixture", (int)row.Fixture);
            KMUtil.Set(definition, "m_RequiredLevel", row.Level);
            KMUtil.Set(definition, "m_MarketPrice", row.Market);
            KMUtil.Set(definition, "m_UnitCost", row.Cost);
            KMUtil.Set(definition, "m_Popularity", row.Popularity);
            KMUtil.Set(definition, "m_Size", row.Size);
            KMUtil.Set(definition, "m_Stackable", row.Stackable);
            KMUtil.Set(definition, "m_UnitsPerBox", row.Capacity);
            KMUtil.Set(definition, "m_LabelColor", KMUtil.Hex(row.Color));

            var plan = PlanLabel(row);
            var labelMaterial = LabelMaterial(row, label);

            var unitPath = $"{KMPaths.ProductUnitPrefabs}/{row.Id}.prefab";
            var unit = BuildUnitPrefab(row, plan, labelMaterial, unitPath);
            keep.Add(unitPath);
            KMUtil.Set(definition, "m_Prefab", unit);

            var boxPath = $"{KMPaths.ProductBoxPrefabs}/Box_{row.Id}.prefab";
            var box = BuildBoxPrefab(row, plan, definition, labelMaterial, label, boxPath);
            keep.Add(boxPath);
            KMUtil.Set(definition, "m_BoxPrefab", box.GetComponent<ProductBox>());
            return definition;
        }

        // ---------- catalog file ----------

        internal static List<Row> ReadCatalog(string path)
        {
            if (!File.Exists(path))
                throw new FileNotFoundException("Product catalog not found", path);

            var lines = File.ReadAllLines(path, Encoding.UTF8);
            var header = lines[0].Split('\t').Select(h => h.Trim()).ToList();
            int Col(string name)
            {
                var index = header.IndexOf(name);
                if (index < 0)
                    throw new InvalidDataException($"{path}: missing column '{name}'.");
                return index;
            }

            var c = new
            {
                id = Col("id"), category = Col("category"), fixture = Col("fixture"), shape = Col("shape"),
                sx = Col("sx"), sy = Col("sy"), sz = Col("sz"), gx = Col("gx"), gy = Col("gy"), gz = Col("gz"),
                stackable = Col("stackable"), market = Col("market"), cost = Col("cost"), popularity = Col("popularity"),
                level = Col("level"), brand = Col("brand"), color = Col("color"), accent = Col("accent"), style = Col("style"),
                motif = Col("motif"), motifColor = Col("motif_color"), weight = Col("weight"), body = Col("body"), cap = Col("cap"),
                en = Col("label_en"), ar = Col("label_ar"), ckb = Col("label_ckb")
            };

            var inv = CultureInfo.InvariantCulture;
            var rows = new List<Row>();
            for (var i = 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i]) || lines[i].StartsWith("#"))
                    continue;
                var cells = lines[i].Split('\t');
                if (cells.Length != header.Count)
                {
                    Debug.LogWarning($"[KurdiMart] {path} line {i + 1}: expected {header.Count} columns, found {cells.Length}.");
                    continue;
                }

                float Fl(int column) => float.Parse(cells[column], inv);
                int In(int column) => int.Parse(cells[column], inv);
                rows.Add(new Row
                {
                    Id = cells[c.id].Trim(),
                    Category = (ProductCategory)Enum.Parse(typeof(ProductCategory), cells[c.category]),
                    Fixture = (ProductFixture)Enum.Parse(typeof(ProductFixture), cells[c.fixture]),
                    Shape = cells[c.shape],
                    Size = new Vector3(Fl(c.sx), Fl(c.sy), Fl(c.sz)),
                    Grid = new Vector3Int(In(c.gx), In(c.gy), In(c.gz)),
                    Stackable = cells[c.stackable] == "1",
                    Market = long.Parse(cells[c.market], inv),
                    Cost = long.Parse(cells[c.cost], inv),
                    Popularity = Fl(c.popularity),
                    Level = In(c.level),
                    Brand = cells[c.brand],
                    Color = cells[c.color],
                    Accent = cells[c.accent],
                    Style = cells[c.style],
                    Motif = cells[c.motif],
                    MotifColor = cells[c.motifColor],
                    Weight = cells[c.weight],
                    Body = cells[c.body],
                    Cap = cells[c.cap],
                    LabelEn = cells[c.en],
                    LabelAr = cells[c.ar],
                    LabelCkb = cells[c.ckb]
                });
            }
            return rows;
        }

        // ---------- label textures ----------

        static float BandBottom(string shape) => shape == "bottle" ? 0.18f : shape == "can" ? 0.06f : shape == "tin" ? 0.07f : shape == "jar" ? 0.15f : 0.1f;
        static float BandTop(string shape) => shape == "bottle" ? 0.56f : shape == "can" ? 0.89f : shape == "tin" ? 0.93f : shape == "jar" ? 0.68f : 0.8f;

        static bool IsFlatCarton(Vector3 s) => s.y < 0.75f * Mathf.Min(s.x, s.z);

        static LabelPlan PlanLabel(Row row)
        {
            var s = row.Size;
            var plan = new LabelPlan();
            float widthMeters, heightMeters;
            switch (row.Shape)
            {
                case "carton":
                    plan.Layout = "carton";
                    plan.Flat = IsFlatCarton(s);
                    if (plan.Flat)
                    {
                        var side = Mathf.Max(s.z * 0.5f, s.x * 0.45f);
                        widthMeters = s.x + side;
                        heightMeters = s.z;
                    }
                    else
                    {
                        widthMeters = s.x + Mathf.Max(s.z, s.x * 0.3f);
                        heightMeters = s.y;
                    }
                    plan.Split = s.x / widthMeters;
                    break;
                case "bag":
                    plan.Layout = "bag";
                    widthMeters = s.x * 2f;
                    heightMeters = s.y * 0.9f;
                    break;
                case "flatbag":
                    plan.Layout = "bag";
                    widthMeters = s.x * 2f;
                    heightMeters = s.z * 0.9f;
                    break;
                default:
                    plan.Layout = "wrap";
                    widthMeters = Mathf.PI * s.x;
                    heightMeters = s.y * (BandTop(row.Shape) - BandBottom(row.Shape));
                    break;
            }

            var density = Mathf.Min(k_PixelsPerMeter, k_MaxLabelSize / widthMeters, k_MaxLabelSize / heightMeters);
            plan.Width = Mathf.Max(64, Mathf.RoundToInt(widthMeters * density / 4f) * 4);
            plan.Height = Mathf.Max(64, Mathf.RoundToInt(heightMeters * density / 4f) * 4);
            return plan;
        }

        static string LabelPath(Row row) => $"{KMPaths.ProductLabels}/{row.Id}.png";

        static string LabelJson(Row row, LabelPlan plan, string outPath)
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder("{");
            void Str(string key, string value) => sb.Append('"').Append(key).Append("\":\"").Append(Escape(value)).Append("\",");
            void Num(string key, string value) => sb.Append('"').Append(key).Append("\":").Append(value).Append(',');
            Str("Out", outPath);
            Str("Layout", plan.Layout);
            Num("Width", plan.Width.ToString(inv));
            Num("Height", plan.Height.ToString(inv));
            Num("Split", plan.Split.ToString("0.####", inv));
            Str("Brand", row.Brand);
            Str("NameCkb", row.LabelCkb);
            Str("NameAr", row.LabelAr);
            Str("NameEn", row.LabelEn);
            Str("Weight", row.Weight);
            Str("Color", row.Color);
            Str("Accent", row.Accent);
            Str("Style", row.Style);
            Str("Motif", row.Motif);
            Str("MotifColor", row.MotifColor);
            Num("Seed", StableSeed(row.Id).ToString(inv));
            sb.Length--;
            sb.Append('}');
            return sb.ToString();
        }

        static string Escape(string value)
        {
            var sb = new StringBuilder();
            foreach (var ch in value ?? string.Empty)
            {
                switch (ch)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    default:
                        if (ch < 0x20)
                            sb.Append("\\u").Append(((int)ch).ToString("x4"));
                        else
                            sb.Append(ch);
                        break;
                }
            }
            return sb.ToString();
        }

        static int StableSeed(string text)
        {
            unchecked
            {
                var hash = 17;
                foreach (var ch in text)
                    hash = hash * 31 + ch;
                return hash & 0x7FFFFFFF;
            }
        }

        static string Md5(string text)
        {
            using (var md5 = MD5.Create())
                return BitConverter.ToString(md5.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", string.Empty);
        }

        /// <summary>
        /// Draws the label PNGs that are missing or whose design changed (tracked in a manifest of
        /// hashes next to the labels), imports them and returns every product's label texture.
        /// </summary>
        static Dictionary<string, Texture2D> EnsureLabels(List<Row> rows, bool force)
        {
            KMUtil.EnsureFolder(KMPaths.ProductLabels);
            var project = Path.GetDirectoryName(Application.dataPath);
            var manifestPath = Path.Combine(project, KMPaths.ProductLabels, "labels_manifest.txt");
            var scriptPath = Path.Combine(project, KMPaths.LabelTool);
            var scriptHash = File.Exists(scriptPath) ? Md5(File.ReadAllText(scriptPath)) : "none";

            var manifest = new Dictionary<string, string>();
            if (File.Exists(manifestPath))
            {
                foreach (var line in File.ReadAllLines(manifestPath))
                {
                    var parts = line.Split('\t');
                    if (parts.Length == 2)
                        manifest[parts[0]] = parts[1];
                }
            }

            var todo = new List<(Row row, string json, string hash)>();
            foreach (var row in rows)
            {
                var plan = PlanLabel(row);
                var assetPath = LabelPath(row);
                var fullPath = Path.Combine(project, assetPath).Replace('\\', '/');
                var json = LabelJson(row, plan, fullPath);
                var hash = Md5(scriptHash + LabelJson(row, plan, string.Empty));
                var upToDate = !force && File.Exists(fullPath) && manifest.TryGetValue(row.Id, out var old) && old == hash;
                if (!upToDate)
                    todo.Add((row, json, hash));
            }

            if (todo.Count > 0)
            {
                if (Application.platform != RuntimePlatform.WindowsEditor || !File.Exists(scriptPath))
                {
                    Debug.LogWarning($"[KurdiMart] {todo.Count} product labels are missing or out of date. They are drawn by {KMPaths.LabelTool}, " +
                                     "which needs Windows (GDI+). Products without a label use their plain label color.");
                }
                else if (RunLabelTool(project, scriptPath, todo.Select(t => t.json).ToList()))
                {
                    foreach (var item in todo)
                        manifest[item.row.Id] = item.hash;
                    File.WriteAllLines(manifestPath, manifest.OrderBy(p => p.Key).Select(p => p.Key + "\t" + p.Value));
                }
            }

            // Import (or re-import) the PNGs with label settings.
            var result = new Dictionary<string, Texture2D>();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var changed = new HashSet<string>(todo.Select(t => t.row.Id));
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var row in rows)
                {
                    var path = LabelPath(row);
                    var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (importer == null)
                        continue;
                    if (importer.userData != k_LabelImportMarker)
                        ConfigureLabelImporter(importer, row.IsLathe);
                    else if (changed.Contains(row.Id))
                        importer.SaveAndReimport();
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            foreach (var row in rows)
            {
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(LabelPath(row));
                if (texture != null)
                    result[row.Id] = texture;
            }
            return result;
        }

        static bool RunLabelTool(string project, string scriptPath, List<string> labels)
        {
            var specPath = Path.Combine(project, "Temp", "km_labels.json");
            Directory.CreateDirectory(Path.GetDirectoryName(specPath));
            File.WriteAllText(specPath, "[\n" + string.Join(",\n", labels) + "\n]", new UTF8Encoding(false));

            var regular = Path.Combine(project, KMPaths.FontRegular);
            var bold = Path.Combine(project, KMPaths.FontBold);
            var start = new ProcessStartInfo("powershell.exe",
                $"-NoProfile -ExecutionPolicy Bypass -File \"{scriptPath}\" -Spec \"{specPath}\" -FontRegular \"{regular}\" -FontBold \"{bold}\"")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = project
            };

            EditorUtility.DisplayProgressBar("KurdiMart", $"Drawing {labels.Count} product labels...", 0.2f);
            try
            {
                using (var process = Process.Start(start))
                {
                    if (process == null)
                    {
                        Debug.LogError("[KurdiMart] Could not start PowerShell to draw the product labels.");
                        return false;
                    }
                    var output = process.StandardOutput.ReadToEndAsync();
                    var errors = process.StandardError.ReadToEndAsync();
                    if (!process.WaitForExit(15 * 60 * 1000))
                    {
                        process.Kill();
                        Debug.LogError("[KurdiMart] Drawing product labels timed out.");
                        return false;
                    }
                    if (process.ExitCode != 0)
                    {
                        Debug.LogError($"[KurdiMart] Drawing product labels failed ({process.ExitCode}):\n{errors.Result}\n{output.Result}");
                        return false;
                    }
                    Debug.Log("[KurdiMart] " + output.Result.Trim());
                    return true;
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        static void ConfigureLabelImporter(TextureImporter importer, bool wraps)
        {
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.mipmapEnabled = true;
            importer.wrapMode = wraps ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 4;
            importer.maxTextureSize = 1024;
            importer.textureCompression = TextureImporterCompression.Compressed;
            importer.npotScale = TextureImporterNPOTScale.None;

            var android = importer.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = 512;
            android.format = TextureImporterFormat.ASTC_6x6;
            importer.SetPlatformTextureSettings(android);

            importer.userData = k_LabelImportMarker;
            importer.SaveAndReimport();
        }

        // ---------- materials ----------

        static Material LabelMaterial(Row row, Texture2D label)
        {
            var name = "prod_label_" + row.Id;
            float smoothness, metallic = 0f;
            switch (row.Shape)
            {
                case "can": smoothness = 0.62f; metallic = 0.3f; break;
                case "tin": smoothness = 0.5f; metallic = 0.25f; break;
                case "bag": smoothness = 0.55f; break;
                case "flatbag": smoothness = 0.5f; break;
                case "bottle": smoothness = 0.45f; break;
                case "jar": smoothness = 0.35f; break;
                case "tub": smoothness = 0.3f; break;
                default: smoothness = row.Category == ProductCategory.Electronics || row.Category == ProductCategory.Digital ? 0.45f : 0.22f; break;
            }
            return label != null
                ? KMMaterials.Label(name, label, smoothness, metallic)
                : KMMaterials.Solid(name, KMUtil.Hex(row.Color), smoothness, metallic);
        }

        static Material BodyMaterial(string body)
        {
            if (string.IsNullOrEmpty(body) || body == "metal")
                return KMMaterials.Solid("prod_metal", KMUtil.Hex("#C9CED4"), 0.75f, 0.85f);

            var parts = body.Split(':');
            var color = KMUtil.Hex(parts.Length > 1 ? parts[1] : "#FFFFFF");
            var alpha = parts.Length > 2 ? float.Parse(parts[2], CultureInfo.InvariantCulture) : 1f;
            var name = "prod_" + body.Replace(":", "_").Replace("#", string.Empty).Replace(".", string.Empty);
            switch (parts[0])
            {
                case "pet": return KMMaterials.Clear(name, color, alpha, 0.9f);
                case "glass": return KMMaterials.Clear(name, color, alpha, 0.95f);
                default: return KMMaterials.Solid(name, color, 0.45f);
            }
        }

        static Material CapMaterial(string hex) =>
            KMMaterials.Solid("prod_cap_" + (string.IsNullOrEmpty(hex) ? "white" : hex.TrimStart('#')), KMUtil.Hex(string.IsNullOrEmpty(hex) ? "#F8F9FA" : hex), 0.45f);

        static Material SealMaterial(string hex) => KMMaterials.Solid("prod_seal_" + hex.TrimStart('#'), KMUtil.Hex(hex), 0.5f);

        // ---------- one unit (what sits on the shelf) ----------

        static GameObject BuildUnitPrefab(Row row, LabelPlan plan, Material label, string path)
        {
            var root = new GameObject("Product_" + row.Id);
            var t = root.transform;
            var s = row.Size;
            var radius = s.x * 0.5f;
            var key = $"{row.Shape}_{s.x:0.###}x{s.y:0.###}";

            switch (row.Shape)
            {
                case "bottle":
                    Part(t, "Body", KMProductMeshes.Lathe(key + "_body", KMProductMeshes.Scale(s_BottleBody, radius, s.y), k_Segments, 0f, s.y), BodyMaterial(row.Body));
                    Part(t, "Cap", KMProductMeshes.Lathe(key + "_cap", KMProductMeshes.Scale(s_BottleCap, radius, s.y), k_Segments, 0f, s.y), CapMaterial(row.Cap));
                    Band(t, row, radius * 1.012f, radius * 1.012f, label);
                    break;
                case "can":
                    Part(t, "Body", KMProductMeshes.Lathe(key + "_body", KMProductMeshes.Scale(s_CanBody, radius, s.y), k_Segments, 0f, s.y), BodyMaterial("metal"));
                    Band(t, row, radius * 1.006f, radius * 1.006f, label);
                    break;
                case "tin":
                    Part(t, "Body", KMProductMeshes.Lathe(key + "_body", KMProductMeshes.Scale(s_TinBody, radius, s.y), k_Segments, 0f, s.y), BodyMaterial("metal"));
                    Band(t, row, radius * 1.006f, radius * 1.006f, label);
                    break;
                case "jar":
                    Part(t, "Body", KMProductMeshes.Lathe(key + "_body", KMProductMeshes.Scale(s_JarBody, radius, s.y), k_Segments, 0f, s.y), BodyMaterial(row.Body));
                    Part(t, "Lid", KMProductMeshes.Lathe(key + "_lid", KMProductMeshes.Scale(s_JarLid, radius, s.y), k_Segments, 0f, s.y), CapMaterial(row.Cap));
                    Band(t, row, radius * 1.01f, radius * 1.01f, label);
                    break;
                case "tub":
                {
                    Part(t, "Body", KMProductMeshes.Lathe(key + "_body", KMProductMeshes.Scale(s_TubBody, radius, s.y), k_Segments, 0f, s.y), BodyMaterial(row.Body));
                    Part(t, "Lid", KMProductMeshes.Lathe(key + "_lid", KMProductMeshes.Scale(s_TubLid, radius, s.y), k_Segments, 0f, s.y), CapMaterial(row.Cap));
                    // The tub tapers: the label follows the wall.
                    float WallRadius(float y) => Mathf.Lerp(0.82f, 0.98f, (y - 0.02f) / 0.84f);
                    Band(t, row, radius * WallRadius(BandBottom("tub")) * 1.012f, radius * WallRadius(BandTop("tub")) * 1.012f, label);
                    break;
                }
                case "carton":
                    Part(t, "Box", KMProductMeshes.Carton(s, plan.Split, plan.Flat), label);
                    break;
                case "bag":
                    BuildBag(t, s.x, s.y, s.z, label, row.Color);
                    break;
                case "flatbag":
                {
                    // A bag lying down: its front (label) faces up, its top points away from the aisle.
                    var bag = KMShapes.Group(t, "Bag", new Vector3(0f, s.y * 0.5f, s.z * 0.5f));
                    bag.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                    BuildBag(bag.transform, s.x, s.z, s.y, label, row.Color);
                    break;
                }
                default:
                    throw new InvalidDataException($"Product {row.Id}: unknown shape '{row.Shape}'.");
            }

            KMUtil.SetLayerRecursively(root, 0);
            return KMUtil.SavePrefab(root, path);
        }

        static void Band(Transform parent, Row row, float bottomRadius, float topRadius, Material label)
        {
            var h = row.Size.y;
            var y0 = h * BandBottom(row.Shape);
            var y1 = h * BandTop(row.Shape);
            var key = $"{row.Shape}_band_{bottomRadius:0.####}_{topRadius:0.####}_{y0:0.####}_{y1:0.####}";
            var mesh = KMProductMeshes.Lathe(key, new[] { new Vector2(bottomRadius, y0), new Vector2(topRadius, y1) }, k_Segments, y0, y1);
            Part(parent, "Label", mesh, label);
        }

        static void BuildBag(Transform parent, float w, float h, float d, Material label, string sealHex)
        {
            var seal = h * 0.05f;
            var body = Part(parent, "Body", KMProductMeshes.Pillow(w, h - 2f * seal, d), label);
            body.transform.localPosition = new Vector3(0f, seal, 0f);
            var sealMaterial = SealMaterial(sealHex);
            KMShapes.Box(parent, "SealBottom", new Vector3(-w * 0.49f, 0f, -0.003f), new Vector3(w * 0.49f, seal * 1.2f, 0.003f), sealMaterial, null, false);
            KMShapes.Box(parent, "SealTop", new Vector3(-w * 0.49f, h - seal * 1.2f, -0.003f), new Vector3(w * 0.49f, h, 0.003f), sealMaterial, null, false);
        }

        static GameObject Part(Transform parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return go;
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

        static GameObject BuildBoxPrefab(Row row, LabelPlan plan, ProductDefinition definition, Material label, Texture2D labelTexture, string path)
        {
            var size = OuterSize(row.Size, row.Grid);
            var hx = size.x / 2;
            var hz = size.z / 2;
            var h = size.y;

            var root = new GameObject("Box_" + row.Id);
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

            // Printed product sticker on the front and back so you can see what is inside.
            var uv = plan.Layout == "carton" ? Rect.MinMaxRect(0f, 0f, plan.Split, 1f) : Rect.MinMaxRect(0f, 0f, 0.5f, 1f);
            var aspect = labelTexture != null ? labelTexture.width * uv.width / labelTexture.height : 1f;
            var stickerW = Mathf.Min(0.16f, size.x * 0.6f);
            var stickerH = stickerW / Mathf.Max(0.1f, aspect);
            if (stickerH > h * 0.62f)
            {
                stickerH = h * 0.62f;
                stickerW = stickerH * aspect;
            }
            var front = Part(t, "StickerFront", KMProductMeshes.Quad(stickerW, stickerH, uv, false), label);
            front.transform.localPosition = new Vector3(0f, h * 0.5f, hz + 0.0015f);
            var back = Part(t, "StickerBack", KMProductMeshes.Quad(stickerW, stickerH, uv, true), label);
            back.transform.localPosition = new Vector3(0f, h * 0.5f, -hz - 0.0015f);

            var content = KMShapes.Group(t, "Content", new Vector3(0f, k_Wall, 0f));

            var collider = root.AddComponent<BoxCollider>();
            collider.size = size;
            collider.center = new Vector3(0f, h / 2, 0f);

            var body = root.AddComponent<Rigidbody>();
            body.mass = Mathf.Clamp(1f + row.Capacity * row.Size.x * row.Size.y * row.Size.z * 400f, 1.5f, 12f);
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.interpolation = RigidbodyInterpolation.Interpolate;

            // Networking: the host simulates the box; it is attached to the holder's hands on every
            // peer locally, so parenting is not synced.
            var networkObject = root.AddComponent<NetworkObject>();
            networkObject.AutoObjectParentSync = false;

            // Boxes lying around are not part of the customers' NavMesh.
            root.AddComponent<NavMeshModifier>().ignoreFromBuild = true;

            var box = root.AddComponent<ProductBox>();
            KMUtil.Set(box, "m_Product", definition);
            KMUtil.Set(box, "m_Capacity", row.Capacity);
            KMUtil.Set(box, "m_Count", row.Capacity);
            KMUtil.Set(box, "m_Grid", row.Grid);
            KMUtil.Set(box, "m_OuterSize", size);
            KMUtil.Set(box, "m_ContentRoot", content.transform);
            KMUtil.Set(box, "m_LeftFlap", leftPivot.transform);
            KMUtil.Set(box, "m_RightFlap", rightPivot.transform);

            var prefab = KMUtil.SavePrefab(root, path);
            KMNetUtil.RefreshPrefab(prefab);
            return prefab;
        }

        // ---------- cleanup ----------

        static void RemoveStale(string folder, string filter, HashSet<string> keep)
        {
            if (!AssetDatabase.IsValidFolder(folder))
                return;
            foreach (var guid in AssetDatabase.FindAssets(filter, new[] { folder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!keep.Contains(path))
                    AssetDatabase.DeleteAsset(path);
            }
        }
    }
}
