using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace KurdiMart.EditorTools
{
    /// <summary>URP Lit materials for the generated content. Re-running the builder updates them in place.</summary>
    internal static class KMMaterials
    {
        const string k_LitShader = "Universal Render Pipeline/Lit";

        public static Material Solid(string name, Color color, float smoothness = 0.25f, float metallic = 0f) =>
            Make(name, color, smoothness, metallic, null, 1f, null, 1f);

        /// <summary>Textured material; tileMeters = how many meters one texture repeat covers.</summary>
        public static Material Textured(string name, Texture2D texture, float tileMeters, float smoothness = 0.15f) =>
            Make(name, UnityEngine.Color.white, smoothness, 0f, texture, tileMeters, null, 1f);

        public static Material Emissive(string name, Color color, float intensity) =>
            Make(name, color, 0.5f, 0f, null, 1f, color * intensity, 1f);

        public static Material Glass(string name, Color color, float alpha) =>
            Make(name, color, 0.92f, 0f, null, 1f, null, alpha);

        /// <summary>Printed label texture shown once (no tiling).</summary>
        public static Material Label(string name, Texture2D texture, float smoothness, float metallic = 0f) =>
            Make(name, UnityEngine.Color.white, smoothness, metallic, texture, 1f, null, 1f);

        /// <summary>See-through bottle or jar body; smoothness sets how glassy it looks.</summary>
        public static Material Clear(string name, Color color, float alpha, float smoothness) =>
            Make(name, color, smoothness, 0f, null, 1f, null, alpha);

        /// <summary>
        /// Realistic PBR material: albedo (tinted), normal map and the packed metallic/AO/smoothness
        /// mask. tileMeters = how many meters one texture repeat covers (generated meshes have meter UVs).
        /// </summary>
        public static Material Pbr(string name, KMRealistic.Pbr set, float tileMeters, Color tint,
            float smoothness = 1f, float normalStrength = 1f)
        {
            var material = Make(name, tint, smoothness, 0f, set.Albedo, tileMeters, null, 1f);
            ApplyMaps(material, set, normalStrength);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>
        /// Adds a grey detail albedo + normal (plaster, stone, brick) on top of a material, limited
        /// to where mask's alpha is white. detailRepeats = detail repeats per base texture repeat.
        /// </summary>
        public static void AddDetail(Material material, KMRealistic.Pbr detail, float detailRepeats, Texture2D mask,
            float normalStrength = 1f)
        {
            if (detail == null || detail.Detail == null)
                return;
            material.SetTexture("_DetailAlbedoMap", detail.Detail);
            material.SetTexture("_DetailNormalMap", detail.Normal);
            material.SetTexture("_DetailMask", mask);
            material.SetFloat("_DetailAlbedoMapScale", 1f);
            material.SetFloat("_DetailNormalMapScale", normalStrength);
            material.SetTextureScale("_DetailAlbedoMap", new Vector2(detailRepeats, detailRepeats));
            material.EnableKeyword("_DETAIL_MULX2");
            EditorUtility.SetDirty(material);
        }

        /// <summary>Smoothness comes from the base map's alpha (facades: glossy windows, rough walls).</summary>
        public static void SmoothnessFromAlbedoAlpha(Material material)
        {
            material.SetFloat("_SmoothnessTextureChannel", 1f);
            material.SetFloat("_Smoothness", 1f);
            material.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            EditorUtility.SetDirty(material);
        }

        static void ApplyMaps(Material material, KMRealistic.Pbr set, float normalStrength)
        {
            if (set.Normal != null)
            {
                material.SetTexture("_BumpMap", set.Normal);
                material.SetFloat("_BumpScale", normalStrength);
                material.EnableKeyword("_NORMALMAP");
            }
            if (set.Mask != null)
            {
                // URP Lit: metallic = R, smoothness = A * _Smoothness; occlusion = G.
                material.SetTexture("_MetallicGlossMap", set.Mask);
                material.EnableKeyword("_METALLICSPECGLOSSMAP");
                material.SetTexture("_OcclusionMap", set.Mask);
                material.SetFloat("_OcclusionStrength", 1f);
                material.EnableKeyword("_OCCLUSIONMAP");
            }
        }

        static void ClearMaps(Material material)
        {
            material.SetTexture("_BumpMap", null);
            material.SetTexture("_MetallicGlossMap", null);
            material.SetTexture("_OcclusionMap", null);
            material.SetTexture("_DetailAlbedoMap", null);
            material.SetTexture("_DetailNormalMap", null);
            material.SetTexture("_DetailMask", null);
            material.SetFloat("_SmoothnessTextureChannel", 0f);
            material.DisableKeyword("_NORMALMAP");
            material.DisableKeyword("_METALLICSPECGLOSSMAP");
            material.DisableKeyword("_OCCLUSIONMAP");
            material.DisableKeyword("_DETAIL_MULX2");
            material.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
        }

        static Material Make(string name, Color color, float smoothness, float metallic, Texture2D texture,
            float tileMeters, Color? emission, float alpha)
        {
            KMUtil.EnsureFolder(KMPaths.Materials);
            var path = $"{KMPaths.Materials}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = Shader.Find(k_LitShader);
            if (shader == null)
                throw new System.InvalidOperationException("URP Lit shader not found. Is URP the active render pipeline?");

            if (material == null)
            {
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
            }

            ClearMaps(material);
            color.a = alpha;
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metallic);
            material.SetTexture("_BaseMap", texture);
            var scale = texture != null ? new Vector2(1f / tileMeters, 1f / tileMeters) : Vector2.one;
            material.SetTextureScale("_BaseMap", scale);

            if (emission.HasValue)
            {
                material.SetColor("_EmissionColor", emission.Value);
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                material.SetColor("_EmissionColor", UnityEngine.Color.black);
                material.DisableKeyword("_EMISSION");
            }

            if (alpha < 0.999f)
                MakeTransparent(material);
            else
                MakeOpaque(material);

            EditorUtility.SetDirty(material);
            return material;
        }

        static void MakeTransparent(Material material)
        {
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            // URP 17 multiplies color by alpha in the shader, so the source factor is One
            // (this is also what Unity's own material validation writes on build).
            material.SetFloat("_SrcBlend", (float)BlendMode.One);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetShaderPassEnabled("ShadowCaster", false);
            material.SetShaderPassEnabled("DepthOnly", false);
        }

        static void MakeOpaque(Material material)
        {
            material.SetFloat("_Surface", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.One);
            material.SetFloat("_DstBlend", (float)BlendMode.Zero);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.Zero);
            material.SetFloat("_ZWrite", 1f);
            material.SetOverrideTag("RenderType", "Opaque");
            material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = -1;
            material.SetShaderPassEnabled("ShadowCaster", true);
            material.SetShaderPassEnabled("DepthOnly", true);
        }
    }
}
