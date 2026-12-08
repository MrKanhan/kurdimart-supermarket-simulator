using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using KurdiMart.Customers;
using KurdiMart.Dialogue;
using UnityEditor;
using UnityEngine;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// Builds the NPC personality ScriptableObjects and the name pools from
    /// ScriptableObjects/Source/npc_personalities.tsv and npc_names.tsv, and puts the catalog on the
    /// customer prefab. Safe to run again: assets keep their GUIDs.
    /// </summary>
    public static class KMNpcBuilder
    {
        public const string Folder = KMPaths.ScriptableObjects + "/Npc";
        public const string CatalogAsset = Folder + "/NpcPersonalities.asset";
        public const string PersonalitiesTsv = KMPaths.ScriptableObjects + "/Source/npc_personalities.tsv";
        public const string NamesTsv = KMPaths.ScriptableObjects + "/Source/npc_names.tsv";

        [MenuItem("KurdiMart/Build NPC Personalities", priority = 30)]
        static void BuildMenu()
        {
            var catalog = Build();
            AssignToPrefab(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log($"[KurdiMart] {catalog.Personalities.Length} NPC personalities and {catalog.Names.Length} names built.");
        }

        public static NpcPersonalityCatalog Build()
        {
            KMUtil.EnsureFolder(Folder);
            var personalities = new List<NpcPersonality>();
            foreach (var row in ReadTsv(PersonalitiesTsv))
            {
                var id = row["id"];
                var path = $"{Folder}/Personality_{id}.asset";
                var asset = AssetDatabase.LoadAssetAtPath<NpcPersonality>(path);
                if (asset == null)
                {
                    asset = ScriptableObject.CreateInstance<NpcPersonality>();
                    AssetDatabase.CreateAsset(asset, path);
                }
                asset.EditorSet(id, row["description"], row["humor"], row["label_en"], row["label_ar"], row["label_ckb"],
                    Float(row["temper"]), Float(row["patience"]), Float(row["tip"]),
                    new Vector2Int(int.Parse(row["age_min"]), int.Parse(row["age_max"])));
                EditorUtility.SetDirty(asset);
                personalities.Add(asset);
            }

            var names = new List<NpcPersonalityCatalog.NpcName>();
            foreach (var row in ReadTsv(NamesTsv))
            {
                names.Add(new NpcPersonalityCatalog.NpcName
                {
                    Female = row["gender"] == "f",
                    En = row["en"],
                    Ar = row["ar"],
                    Ckb = row["ckb"]
                });
            }

            var catalog = AssetDatabase.LoadAssetAtPath<NpcPersonalityCatalog>(CatalogAsset);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<NpcPersonalityCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogAsset);
            }
            catalog.EditorSet(personalities.ToArray(), names.ToArray());
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            return catalog;
        }

        /// <summary>Puts the catalog on the customer prefab (its m_Personalities field).</summary>
        public static void AssignToPrefab(NpcPersonalityCatalog catalog)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(KMPaths.CustomerPrefab);
            var customer = prefab != null ? prefab.GetComponent<Customer>() : null;
            if (customer == null)
            {
                Debug.LogWarning("[KurdiMart] Customer prefab not found; NPC personalities not assigned.");
                return;
            }
            var serialized = new SerializedObject(customer);
            serialized.FindProperty("m_Personalities").objectReferenceValue = catalog;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(prefab);
        }

        static float Float(string value) => float.Parse(value, CultureInfo.InvariantCulture);

        static List<Dictionary<string, string>> ReadTsv(string path)
        {
            var rows = new List<Dictionary<string, string>>();
            var lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines.Length == 0)
                return rows;
            var header = lines[0].Split('\t');
            for (var i = 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i]))
                    continue;
                var cells = lines[i].Split('\t');
                var row = new Dictionary<string, string>();
                for (var c = 0; c < header.Length; c++)
                    row[header[c].Trim()] = c < cells.Length ? cells[c].Trim() : string.Empty;
                rows.Add(row);
            }
            return rows;
        }
    }
}
