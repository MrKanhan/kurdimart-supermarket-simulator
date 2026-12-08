using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using KurdiMart.Localization;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// Sets up Unity Localization for English, Arabic and Kurdish (Sorani) and imports
    /// Localization/Source/ui_strings.tsv (columns: key, en, ar, ckb) into the "UI" string table.
    /// The TSV is the source of truth: edit it (or a copy in Google Sheets) and run
    /// KurdiMart > Import UI Strings again.
    /// </summary>
    internal static class KMLocalizationBuilder
    {
        static readonly (string code, string name)[] s_Locales =
        {
            ("en", "English"),
            ("ar", "Arabic"),
            ("ckb", "Kurdish (Sorani)")
        };

        public static void SetupAndImport()
        {
            var settings = EnsureSettings();
            var locales = EnsureLocales();
            EnsureStartupSelectors(settings);
            var collection = EnsureCollection(locales);
            ImportTsv(collection, KMPaths.UIStringsTsv);
            ImportProductNames(collection, KMPaths.ProductsTsv);
            UseShortBundleNames();
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Addressables names bundles with long hashes by default, which can exceed Windows path
        /// limits; the Localization groups use plain names instead.
        /// </summary>
        static void UseShortBundleNames()
        {
            var addressables = UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject.Settings;
            if (addressables == null)
                return;

            foreach (var template in addressables.GroupTemplateObjects)
            {
                if (template is UnityEditor.AddressableAssets.Settings.AddressableAssetGroupTemplate groupTemplate)
                    SetNoHash(groupTemplate.GetSchemaByType(typeof(UnityEditor.AddressableAssets.Settings.GroupSchemas.BundledAssetGroupSchema)));
            }
            foreach (var group in addressables.groups)
            {
                if (group != null)
                    SetNoHash(group.GetSchema<UnityEditor.AddressableAssets.Settings.GroupSchemas.BundledAssetGroupSchema>());
            }
        }

        static void SetNoHash(UnityEditor.AddressableAssets.Settings.AddressableAssetGroupSchema schema)
        {
            if (schema is UnityEditor.AddressableAssets.Settings.GroupSchemas.BundledAssetGroupSchema bundled &&
                bundled.BundleNaming != UnityEditor.AddressableAssets.Settings.GroupSchemas.BundledAssetGroupSchema.BundleNamingStyle.NoHash)
            {
                bundled.BundleNaming = UnityEditor.AddressableAssets.Settings.GroupSchemas.BundledAssetGroupSchema.BundleNamingStyle.NoHash;
                EditorUtility.SetDirty(bundled);
            }
        }

        static LocalizationSettings EnsureSettings()
        {
            var settings = LocalizationEditorSettings.ActiveLocalizationSettings;
            if (settings != null)
                return settings;

            settings = AssetDatabase.LoadAssetAtPath<LocalizationSettings>(KMPaths.LocalizationSettings);
            if (settings == null)
            {
                KMUtil.EnsureFolder(KMPaths.Localization);
                settings = ScriptableObject.CreateInstance<LocalizationSettings>();
                settings.name = "LocalizationSettings";
                AssetDatabase.CreateAsset(settings, KMPaths.LocalizationSettings);
            }
            LocalizationEditorSettings.ActiveLocalizationSettings = settings;
            return settings;
        }

        static List<Locale> EnsureLocales()
        {
            KMUtil.EnsureFolder(KMPaths.Locales);
            var result = new List<Locale>();
            for (var i = 0; i < s_Locales.Length; i++)
            {
                var (code, name) = s_Locales[i];
                var id = new LocaleIdentifier(code);
                var locale = LocalizationEditorSettings.GetLocale(id);
                if (locale == null)
                {
                    locale = Locale.CreateLocale(id);
                    locale.name = $"{name} ({code})";
                    AssetDatabase.CreateAsset(locale, $"{KMPaths.Locales}/{name} ({code}).asset");
                    LocalizationEditorSettings.AddLocale(locale, false);
                }

                locale.LocaleName = name;
                locale.SortOrder = (ushort)i;
                EditorUtility.SetDirty(locale);
                result.Add(locale);
            }
            return result;
        }

        /// <summary>Remembered language first, then command line, system language, and English.</summary>
        static void EnsureStartupSelectors(LocalizationSettings settings)
        {
            var selectors = settings.GetStartupLocaleSelectors();
            var playerPref = selectors.OfType<PlayerPrefLocaleSelector>().FirstOrDefault();
            if (playerPref == null)
            {
                playerPref = new PlayerPrefLocaleSelector();
                selectors.Insert(0, playerPref);
            }
            else if (selectors.IndexOf(playerPref) != 0)
            {
                selectors.Remove(playerPref);
                selectors.Insert(0, playerPref);
            }
            playerPref.PlayerPreferenceKey = Loc.PlayerPrefKey;

            var specific = selectors.OfType<SpecificLocaleSelector>().FirstOrDefault();
            if (specific == null)
            {
                specific = new SpecificLocaleSelector();
                selectors.Add(specific);
            }
            specific.LocaleId = new LocaleIdentifier("en");

            EditorUtility.SetDirty(settings);
        }

        static StringTableCollection EnsureCollection(List<Locale> locales)
        {
            var collection = LocalizationEditorSettings.GetStringTableCollection(Loc.Table);
            if (collection == null)
            {
                KMUtil.EnsureFolder(KMPaths.StringTables);
                collection = LocalizationEditorSettings.CreateStringTableCollection(Loc.Table, KMPaths.StringTables, locales);
            }

            foreach (var locale in locales)
            {
                if (collection.GetTable(locale.Identifier) == null)
                    collection.AddNewTable(locale.Identifier);
            }

            // Load the UI table with the language so texts are ready without a hitch.
            foreach (var table in collection.StringTables)
                LocalizationEditorSettings.SetPreloadTableFlag(table, true, false);

            return collection;
        }

        public static void ImportTsv(StringTableCollection collection, string path)
        {
            if (!File.Exists(path))
            {
                Debug.LogError($"[KurdiMart] Strings file not found: {path}");
                return;
            }

            var lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines.Length == 0)
                return;

            var header = lines[0].Split('\t');
            var shared = collection.SharedData;
            var imported = 0;

            for (var row = 1; row < lines.Length; row++)
            {
                var line = lines[row];
                if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#"))
                    continue;

                var cells = line.Split('\t');
                if (cells.Length != header.Length)
                {
                    Debug.LogWarning($"[KurdiMart] {path} line {row + 1}: expected {header.Length} columns, found {cells.Length}.");
                    continue;
                }

                var key = cells[0].Trim();
                var entry = shared.GetEntry(key) ?? shared.AddKey(key);

                for (var column = 1; column < header.Length; column++)
                {
                    var table = collection.GetTable(new LocaleIdentifier(header[column].Trim())) as StringTable;
                    if (table == null)
                        continue;

                    var value = cells[column].Replace("\\n", "\n");
                    var tableEntry = table.GetEntry(entry.Id);
                    if (tableEntry == null)
                        table.AddEntry(entry.Id, value);
                    else
                        tableEntry.Value = value;
                    EditorUtility.SetDirty(table);
                }
                imported++;
            }

            EditorUtility.SetDirty(shared);
            LocalizationEditorSettings.EditorEvents.RaiseCollectionModified(null, collection);
            Debug.Log($"[KurdiMart] Imported {imported} UI strings from {path}.");
        }

        [MenuItem("KurdiMart/Import UI Strings", priority = 20)]
        static void ImportMenu()
        {
            var collection = LocalizationEditorSettings.GetStringTableCollection(Loc.Table);
            if (collection == null)
            {
                SetupAndImport();
                return;
            }
            ImportTsv(collection, KMPaths.UIStringsTsv);
            ImportProductNames(collection, KMPaths.ProductsTsv);
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Product names come from the product catalog (ScriptableObjects/Source/products.tsv,
        /// columns id + name_en / name_ar / name_ckb) and are stored as "product.&lt;id&gt;".
        /// </summary>
        public static void ImportProductNames(StringTableCollection collection, string path)
        {
            if (!File.Exists(path))
            {
                Debug.LogError($"[KurdiMart] Product catalog not found: {path}");
                return;
            }

            var lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines.Length == 0)
                return;
            var header = lines[0].Split('\t').Select(h => h.Trim()).ToList();
            var idColumn = header.IndexOf("id");
            var shared = collection.SharedData;
            var imported = 0;

            for (var row = 1; row < lines.Length; row++)
            {
                if (string.IsNullOrWhiteSpace(lines[row]) || lines[row].StartsWith("#"))
                    continue;
                var cells = lines[row].Split('\t');
                if (cells.Length != header.Count)
                    continue;

                var key = "product." + cells[idColumn].Trim();
                var entry = shared.GetEntry(key) ?? shared.AddKey(key);
                foreach (var (code, _) in s_Locales)
                {
                    var column = header.IndexOf("name_" + code);
                    var table = collection.GetTable(new LocaleIdentifier(code)) as StringTable;
                    if (column < 0 || table == null)
                        continue;
                    var tableEntry = table.GetEntry(entry.Id);
                    if (tableEntry == null)
                        table.AddEntry(entry.Id, cells[column]);
                    else
                        tableEntry.Value = cells[column];
                    EditorUtility.SetDirty(table);
                }
                imported++;
            }

            EditorUtility.SetDirty(shared);
            LocalizationEditorSettings.EditorEvents.RaiseCollectionModified(null, collection);
            Debug.Log($"[KurdiMart] Imported {imported} product names from {path}.");
        }
    }
}
