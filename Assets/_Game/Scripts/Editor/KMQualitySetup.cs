using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// Three quality levels that match the in-game Graphics setting:
    /// High (Windows: 4 shadow cascades, soft shadows, SSAO), Medium (Android default: 1 cascade,
    /// 0.85 render scale) and Low (older phones: no shadows, no HDR, 0.7 render scale, half-size textures).
    /// Safe to run again.
    /// </summary>
    internal static class KMQualitySetup
    {
        const string k_Settings = "Assets/Settings";
        const string k_High = k_Settings + "/PC_RPAsset.asset";
        const string k_Medium = k_Settings + "/Mobile_RPAsset.asset";
        const string k_Low = k_Settings + "/Low_RPAsset.asset";

        [MenuItem("KurdiMart/Setup Quality Levels", priority = 30)]
        public static void Setup()
        {
            if (AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(k_Low) == null)
                AssetDatabase.CopyAsset(k_Medium, k_Low);
            AssetDatabase.ImportAsset(k_Low, ImportAssetOptions.ForceSynchronousImport);

            var high = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(k_High);
            var medium = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(k_Medium);
            var low = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(k_Low);

            EditAsset(high, so =>
            {
                Set(so, "m_RenderScale", 1f);
                Set(so, "m_ShadowDistance", 60f);
                Set(so, "m_ShadowCascadeCount", 4);
                Set(so, "m_MainLightShadowmapResolution", 2048);
                Set(so, "m_SoftShadowsSupported", true);
                Set(so, "m_MainLightShadowsSupported", true);
                Set(so, "m_SupportsHDR", true);
                Set(so, "m_AdditionalLightsPerObjectLimit", 4);
            });
            EditAsset(medium, so =>
            {
                Set(so, "m_RenderScale", 0.85f);
                Set(so, "m_ShadowDistance", 35f);
                Set(so, "m_ShadowCascadeCount", 1);
                Set(so, "m_MainLightShadowmapResolution", 1024);
                Set(so, "m_SoftShadowsSupported", false);
                Set(so, "m_MainLightShadowsSupported", true);
                Set(so, "m_SupportsHDR", true);
                Set(so, "m_AdditionalLightsPerObjectLimit", 4);
                Set(so, "m_AdditionalLightShadowsSupported", false);
            });
            EditAsset(low, so =>
            {
                Set(so, "m_RenderScale", 0.7f);
                Set(so, "m_ShadowDistance", 20f);
                Set(so, "m_ShadowCascadeCount", 1);
                Set(so, "m_MainLightShadowmapResolution", 512);
                Set(so, "m_SoftShadowsSupported", false);
                Set(so, "m_MainLightShadowsSupported", false);
                Set(so, "m_SupportsHDR", false);
                Set(so, "m_AdditionalLightsPerObjectLimit", 2);
                Set(so, "m_AdditionalLightShadowsSupported", false);
            });

            SetupLevels(medium, high, low);
            AssetDatabase.SaveAssets();
            Debug.Log("[KurdiMart] Quality levels: Medium (Android default), High (Windows default), Low.");
        }

        static void SetupLevels(RenderPipelineAsset medium, RenderPipelineAsset high, RenderPipelineAsset low)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset");
            if (assets == null || assets.Length == 0)
                return;
            var so = new SerializedObject(assets[0]);
            var levels = so.FindProperty("m_QualitySettings");

            // Keep the existing order (0 = Mobile -> Medium, 1 = PC -> High) so the per-platform
            // defaults (Android 0, Windows 1) stay right; Low is added at the end.
            var mediumIndex = Find(levels, "Medium", "Mobile");
            var highIndex = Find(levels, "High", "PC");
            if (mediumIndex < 0 || highIndex < 0)
            {
                Debug.LogWarning("[KurdiMart] Quality levels 'Mobile'/'PC' not found; quality setup skipped.");
                return;
            }
            var lowIndex = Find(levels, "Low", null);
            if (lowIndex < 0)
            {
                levels.InsertArrayElementAtIndex(mediumIndex);
                levels.MoveArrayElement(mediumIndex, levels.arraySize - 1);
                lowIndex = levels.arraySize - 1;
            }

            Level(levels.GetArrayElementAtIndex(mediumIndex), "Medium", medium, 1f, 0, 1);
            Level(levels.GetArrayElementAtIndex(highIndex), "High", high, 1.5f, 0, 2);
            Level(levels.GetArrayElementAtIndex(lowIndex), "Low", low, 0.6f, 1, 0);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Level(SerializedProperty level, string name, RenderPipelineAsset asset, float lodBias, int textureLimit, int aniso)
        {
            level.FindPropertyRelative("name").stringValue = name;
            level.FindPropertyRelative("customRenderPipeline").objectReferenceValue = asset;
            level.FindPropertyRelative("lodBias").floatValue = lodBias;
            level.FindPropertyRelative("anisotropicTextures").intValue = aniso;
            var limit = level.FindPropertyRelative("globalTextureMipmapLimit") ?? level.FindPropertyRelative("masterTextureLimit");
            if (limit != null)
                limit.intValue = textureLimit;
            var vsync = level.FindPropertyRelative("vSyncCount");
            if (vsync != null)
                vsync.intValue = 0;
        }

        static int Find(SerializedProperty levels, string name, string oldName)
        {
            for (var i = 0; i < levels.arraySize; i++)
            {
                var n = levels.GetArrayElementAtIndex(i).FindPropertyRelative("name").stringValue;
                if (n == name || (oldName != null && n == oldName))
                    return i;
            }
            return -1;
        }

        static void EditAsset(Object asset, System.Action<SerializedObject> edit)
        {
            if (asset == null)
                return;
            var so = new SerializedObject(asset);
            edit(so);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }

        static void Set(SerializedObject so, string property, float value)
        {
            var p = so.FindProperty(property);
            if (p != null)
                p.floatValue = value;
        }

        static void Set(SerializedObject so, string property, int value)
        {
            var p = so.FindProperty(property);
            if (p != null)
                p.intValue = value;
        }

        static void Set(SerializedObject so, string property, bool value)
        {
            var p = so.FindProperty(property);
            if (p != null)
                p.boolValue = value;
        }
    }
}
