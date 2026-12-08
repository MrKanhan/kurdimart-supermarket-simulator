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
        public static Texture2D Facade(string name, Color wall)
        {
            return Make("tex_facade_" + name, (x, y, rnd) =>
            {
                // Window: 1.2 m wide, 1.5 m tall, from 0.9 m to 2.4 m above the floor.
                var u = x / (float)k_Size * 3f;
                var v = y / (float)k_Size * 3f;
                var inX = u > 0.9f && u < 2.1f;
                var inY = v > 0.9f && v < 2.4f;
                var frameX = u > 0.84f && u < 2.16f;
                var frameY = v > 0.84f && v < 2.46f;
                if (inX && inY)
                {
                    // Glass with a soft diagonal reflection.
                    var reflect = Mathf.Abs(((u - 0.9f) + (v - 0.9f)) % 0.9f - 0.45f) < 0.08f ? 0.12f : 0f;
                    return new Color(0.22f + reflect, 0.36f + reflect, 0.50f + reflect);
                }
                if (frameX && frameY)
                    return new Color(0.96f, 0.96f, 0.94f);
                if (v > 0.74f && v < 0.84f && u > 0.76f && u < 2.24f)
                    return new Color(0.90f, 0.90f, 0.88f); // window sill
                return Noise(wall, rnd, 0.018f);
            });
        }

        static Color Noise(Color c, Random rnd, float amount)
        {
            var n = (float)(rnd.NextDouble() * 2.0 - 1.0) * amount;
            return new Color(Mathf.Clamp01(c.r + n), Mathf.Clamp01(c.g + n), Mathf.Clamp01(c.b + n), 1f);
        }

        static Texture2D Make(string name, Func<int, int, Random, Color> pixel)
        {
            KMUtil.EnsureFolder(KMPaths.Textures);
            var path = $"{KMPaths.Textures}/{name}.png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null)
                return existing;

            var rnd = new Random(name.GetHashCode());
            var texture = new Texture2D(k_Size, k_Size, TextureFormat.RGBA32, false);
            var pixels = new Color[k_Size * k_Size];
            for (var y = 0; y < k_Size; y++)
            {
                for (var x = 0; x < k_Size; x++)
                    pixels[y * k_Size + x] = pixel(x, y, rnd);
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
            importer.maxTextureSize = 256;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
