using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Random = System.Random;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// Small procedural textures (PNG) for the stylized city and store: asphalt, pavers, grass,
    /// floor tiles and colored facades with windows. Placeholders until Phase 7 art.
    /// </summary>
    internal static class KMTextures
    {
        const int k_Size = 128;

        public static Texture2D Asphalt() => Make("tex_asphalt", (x, y, rnd) =>
            Noise(new Color(0.36f, 0.37f, 0.40f), rnd, 0.05f));

        public static Texture2D Roof() => Make("tex_roof", (x, y, rnd) =>
            Noise(new Color(0.80f, 0.79f, 0.76f), rnd, 0.04f));

        public static Texture2D Grass() => Make("tex_grass", (x, y, rnd) =>
            Noise(new Color(0.42f, 0.70f, 0.30f), rnd, 0.07f));

        public static Texture2D Dirt() => Make("tex_dirt", (x, y, rnd) =>
            Noise(new Color(0.66f, 0.53f, 0.38f), rnd, 0.08f));

        /// <summary>2 m tile: 4 x 4 pavers of 0.5 m with grout lines.</summary>
        public static Texture2D Pavers() => Make("tex_pavers", (x, y, rnd) =>
        {
            const int cell = k_Size / 4;
            var gx = x % cell;
            var gy = y % cell;
            if (gx < 2 || gy < 2)
                return new Color(0.62f, 0.60f, 0.56f);
            var shade = ((x / cell) + (y / cell)) % 2 == 0 ? 0.86f : 0.80f;
            return Noise(new Color(shade, shade * 0.97f, shade * 0.92f), rnd, 0.025f);
        });

        /// <summary>1.2 m tile: 2 x 2 glossy floor tiles of 0.6 m.</summary>
        public static Texture2D StoreFloor() => Make("tex_store_floor", (x, y, rnd) =>
        {
            const int cell = k_Size / 2;
            var gx = x % cell;
            var gy = y % cell;
            if (gx < 2 || gy < 2)
                return new Color(0.70f, 0.70f, 0.68f);
            var light = ((x / cell) + (y / cell)) % 2 == 0;
            var c = light ? new Color(0.95f, 0.94f, 0.90f) : new Color(0.88f, 0.90f, 0.86f);
            return Noise(c, rnd, 0.012f);
        });

        /// <summary>3 x 3 m facade tile: wall color with one framed window (one floor).</summary>
        const int k_FacadeSize = 512;

        /// <summary>
        /// A 3 m x 3 m facade cell with one window. Alpha = smoothness (glass 0.9, frame 0.45,
        /// plaster 0.12); the wall itself stays a flat color so a realistic detail map can add texture.
        /// </summary>
        public static Texture2D Facade(string name, Color wall)
        {
            return Make("tex_facade2_" + name, k_FacadeSize, (x, y, rnd) =>
            {
                var cell = FacadeCell(x, y);
                switch (cell)
                {
                    case 2:
                    {
                        // Glass with a soft diagonal reflection.
                        var u = x / (float)k_FacadeSize * 3f;
                        var v = y / (float)k_FacadeSize * 3f;
                        var reflect = Mathf.Abs(((u - 0.9f) + (v - 0.9f)) % 0.9f - 0.45f) < 0.08f ? 0.1f : 0f;
                        return new Color(0.16f + reflect, 0.24f + reflect, 0.30f + reflect, 0.9f);
                    }
                    case 1:
                        return new Color(0.93f, 0.93f, 0.91f, 0.45f);
                    default:
                        return new Color(wall.r, wall.g, wall.b, 0.12f);
                }
            });
        }

        /// <summary>White on the plaster, black on windows and frames (detail mask for every facade).</summary>
        public static Texture2D FacadeMask() => Make("tex_facade2_mask", k_FacadeSize, (x, y, rnd) =>
        {
            var wall = FacadeCell(x, y) == 0 ? 1f : 0f;
            return new Color(wall, wall, wall, wall);
        });

        /// <summary>0 = wall, 1 = frame or sill, 2 = glass (window 1.2 m x 1.5 m, 0.9 m above the floor).</summary>
        static int FacadeCell(int x, int y)
        {
            var u = x / (float)k_FacadeSize * 3f;
            var v = y / (float)k_FacadeSize * 3f;
            if (u > 0.9f && u < 2.1f && v > 0.9f && v < 2.4f)
                return 2;
            if (u > 0.84f && u < 2.16f && v > 0.84f && v < 2.46f)
                return 1;
            if (v > 0.74f && v < 0.84f && u > 0.76f && u < 2.24f)
                return 1;
            return 0;
        }

        static Color Noise(Color c, Random rnd, float amount)
        {
            var n = (float)(rnd.NextDouble() * 2.0 - 1.0) * amount;
            return new Color(Mathf.Clamp01(c.r + n), Mathf.Clamp01(c.g + n), Mathf.Clamp01(c.b + n), 1f);
        }

        static Texture2D Make(string name, Func<int, int, Random, Color> pixel) => Make(name, k_Size, pixel);

        static Texture2D Make(string name, int size, Func<int, int, Random, Color> pixel)
        {
            KMUtil.EnsureFolder(KMPaths.Textures);
            var path = $"{KMPaths.Textures}/{name}.png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null)
                return existing;

            var rnd = new Random(name.GetHashCode());
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                    pixels[y * size + x] = pixel(x, y, rnd);
            }
            texture.SetPixels(pixels);
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 4;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.maxTextureSize = Mathf.Max(256, size);
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
