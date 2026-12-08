using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace KurdiMart.EditorTools
{
    /// <summary>Small editor helpers: folders, assets, serialized fields, static flags.</summary>
    internal static class KMUtil
    {
        public const int IgnoreRaycastLayer = 2;

        public static void EnsureFolder(string path)
        {
            path = path.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(path))
                return;
            var parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            var name = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent))
                EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }

        /// <summary>Loads a ScriptableObject asset, or creates it (keeps the GUID stable when rebuilding).</summary>
        public static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null)
                return asset;
            EnsureFolder(Path.GetDirectoryName(path));
            asset = ScriptableObject.CreateInstance<T>();
            asset.name = Path.GetFileNameWithoutExtension(path);
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        public static GameObject SavePrefab(GameObject root, string path)
        {
            EnsureFolder(Path.GetDirectoryName(path));
            AssetDatabase.SaveAssets();
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path, out var success);
            if (!success || prefab == null)
                throw new InvalidOperationException($"Could not save prefab {path}");
            Object.DestroyImmediate(root);
            return prefab;
        }

        public static void SetLayerRecursively(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
                SetLayerRecursively(child.gameObject, layer);
        }

        /// <summary>Marks level geometry static (batching + occlusion), skipping the given subtrees.</summary>
        public static void MakeStatic(GameObject root, ICollection<GameObject> skip = null)
        {
            if (skip != null && skip.Contains(root))
                return;
            GameObjectUtility.SetStaticEditorFlags(root,
                StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            foreach (Transform child in root.transform)
                MakeStatic(child.gameObject, skip);
        }

        // ---------- serialized fields (works for private [SerializeField] fields) ----------

        static SerializedProperty Find(SerializedObject so, string name)
        {
            var property = so.FindProperty(name);
            if (property == null)
                throw new InvalidOperationException($"{so.targetObject.GetType().Name} has no serialized field '{name}'.");
            return property;
        }

        public static void Set(Object target, string name, Object value) =>
            Edit(target, so => Find(so, name).objectReferenceValue = value);

        public static void Set(Object target, string name, int value) =>
            Edit(target, so => Find(so, name).intValue = value);

        public static void Set(Object target, string name, long value) =>
            Edit(target, so => Find(so, name).longValue = value);

        public static void Set(Object target, string name, float value) =>
            Edit(target, so => Find(so, name).floatValue = value);

        public static void Set(Object target, string name, bool value) =>
            Edit(target, so => Find(so, name).boolValue = value);

        public static void Set(Object target, string name, string value) =>
            Edit(target, so => Find(so, name).stringValue = value);

        public static void Set(Object target, string name, Vector3 value) =>
            Edit(target, so => Find(so, name).vector3Value = value);

        public static void Set(Object target, string name, Vector2 value) =>
            Edit(target, so => Find(so, name).vector2Value = value);

        public static void Set(Object target, string name, Vector3Int value) =>
            Edit(target, so => Find(so, name).vector3IntValue = value);

        public static void Set(Object target, string name, Color value) =>
            Edit(target, so => Find(so, name).colorValue = value);

        public static void SetEnum(Object target, string name, int index) =>
            Edit(target, so => Find(so, name).enumValueIndex = index);

        public static void SetArray<T>(Object target, string name, IList<T> values) where T : Object =>
            Edit(target, so =>
            {
                var array = Find(so, name);
                array.arraySize = values.Count;
                for (var i = 0; i < values.Count; i++)
                    array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            });

        public static void Edit(Object target, Action<SerializedObject> edit)
        {
            var so = new SerializedObject(target);
            edit(so);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(target);
        }

        public static Color Hex(string hex)
        {
            if (!ColorUtility.TryParseHtmlString(hex, out var color))
                throw new ArgumentException("Bad color " + hex);
            return color;
        }
    }
}
