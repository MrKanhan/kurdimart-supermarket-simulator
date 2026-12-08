using UnityEditor;
using UnityEngine;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// Loads the realistic CC0 textures and HDRI skies prepared by Tools/prepare_realistic_art.py
    /// (Assets/_Game/Art/Realistic) and sets their import settings (normal maps, linear masks,
    /// smaller Android sizes, sky cubemaps).
    /// </summary>
    internal static class KMRealistic
    {
        public const string Root = KMPaths.Game + "/Art/Realistic";
        const string k_Textures = Root + "/Textures";
        const string k_Sky = Root + "/Sky";

        public sealed class Pbr
        {
            public Texture2D Albedo;
            public Texture2D Normal;
            public Texture2D Mask;
            public Texture2D Detail;
            public bool IsValid => Albedo != null;
        }

        public const string Asphalt = "clean_asphalt";
        public const string Pavers = "concrete_pavers_02";
        public const string Concrete = "concrete_wall_009";
        public const string Grass = "grass005";
        public const string Dirt = "dry_ground_rocks";
        public const string Stucco = "white_stucco";
        public const string Sandstone = "sandstone_blocks_08";
        public const string RedBrick = "red_brick";
        public const string Bitumen = "bitumen";
        public const string StoreTiles = "interior_tiles";
        public const string WallPaint = "beige_wall_001";
        public const string Oak = "oak_veneer_01";
        public const string BrushedMetal = "metal009";
        public const string Cardboard = "cardboard004";
        public const string CeilingTiles = "officeceiling001";

        public const string SkyDay = "kloofendal_48d_partly_cloudy_puresky";
        public const string SkySunset = "qwantani_sunset_puresky";
        public const string SkyNight = "kloppenheim_02_puresky";

        public static Pbr Load(string id, bool ground = false)
        {
            var folder = $"{k_Textures}/{id}";
            var set = new Pbr
            {
                Albedo = Import($"{folder}/{id}_albedo.jpg", TextureKind.Color, ground),
                Normal = Import($"{folder}/{id}_normal.jpg", TextureKind.Normal, ground),
                Mask = Import($"{folder}/{id}_mask.png", TextureKind.Linear, ground),
                Detail = Import($"{folder}/{id}_detail.jpg", TextureKind.Color, ground)
            };
            if (!set.IsValid)
                Debug.LogWarning($"[KurdiMart] Realistic texture '{id}' is missing. Run: python Tools/prepare_realistic_art.py");
            return set;
        }

        /// <summary>A texture set from explicit files (props); missing files stay null.</summary>
        public static Pbr LoadFiles(string albedo, string normal, string mask) => new Pbr
        {
            Albedo = Import(albedo, TextureKind.Color, false),
            Normal = Import(normal, TextureKind.Normal, false),
            Mask = Import(mask, TextureKind.Linear, false)
        };

        /// <summary>A color texture with alpha (leaf cards), clamped so cards have no bleeding edges.</summary>
        public static Texture2D LoadCutout(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
                return null;
            if (importer.wrapMode != TextureWrapMode.Clamp || !importer.alphaIsTransparency)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.mipmapEnabled = true;
                importer.mipMapsPreserveCoverage = true;
                importer.alphaTestReferenceValue = 0.45f;
                importer.maxTextureSize = 512;
                SetAndroidSize(importer, 256);
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>An HDRI sky as a cubemap (also used as the reflection source).</summary>
        public static Cubemap Sky(string id)
        {
            var path = $"{k_Sky}/{id}.hdr";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[KurdiMart] Sky '{id}' is missing. Run: python Tools/prepare_realistic_art.py");
                return null;
            }
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            var changed = settings.textureShape != TextureImporterShape.TextureCube
                || settings.generateCubemap != TextureImporterGenerateCubemap.AutoCubemap
                || settings.cubemapConvolution != TextureImporterCubemapConvolution.Specular
                || !settings.mipmapEnabled;
            if (changed)
            {
                settings.textureShape = TextureImporterShape.TextureCube;
                settings.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap;
                settings.cubemapConvolution = TextureImporterCubemapConvolution.Specular;
                settings.seamlessCubemap = true;
                settings.mipmapEnabled = true;
                settings.wrapMode = TextureWrapMode.Clamp;
                settings.filterMode = FilterMode.Trilinear;
                importer.SetTextureSettings(settings);
                importer.maxTextureSize = 2048;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                SetAndroidSize(importer, 1024);
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Cubemap>(path);
        }

        enum TextureKind { Color, Normal, Linear }

        static Texture2D Import(string path, TextureKind kind, bool ground)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
                return null;

            var type = kind == TextureKind.Normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            var srgb = kind == TextureKind.Color;
            var aniso = ground ? 8 : 4;
            var changed = importer.textureType != type || importer.sRGBTexture != srgb || importer.anisoLevel != aniso
                || importer.wrapMode != TextureWrapMode.Repeat || !importer.mipmapEnabled
                || !importer.GetPlatformTextureSettings("Android").overridden;
            if (changed)
            {
                importer.textureType = type;
                importer.sRGBTexture = srgb;
                importer.alphaSource = kind == TextureKind.Linear ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.filterMode = FilterMode.Trilinear;
                importer.mipmapEnabled = true;
                importer.anisoLevel = aniso;
                importer.maxTextureSize = 2048;
                importer.textureCompression = TextureImporterCompression.Compressed;
                // Phones get half-size maps (512 for everything but the albedo).
                SetAndroidSize(importer, kind == TextureKind.Color ? 1024 : 512);
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static void SetAndroidSize(TextureImporter importer, int size)
        {
            var android = importer.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = size;
            android.format = TextureImporterFormat.Automatic;
            android.textureCompression = TextureImporterCompression.Compressed;
            importer.SetPlatformTextureSettings(android);
        }
    }
}
