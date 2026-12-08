namespace KurdiMart.EditorTools
{
    /// <summary>Where the Phase 1 builder reads and writes assets.</summary>
    internal static class KMPaths
    {
        public const string Game = "Assets/_Game";

        // Inputs (written by hand, kept in git).
        public const string UIStringsTsv = Game + "/Localization/Source/ui_strings.tsv";
        public const string UIScreens = Game + "/UI/Screens";
        public const string MainMenuUxml = UIScreens + "/MainMenu.uxml";
        public const string StoreHudUxml = UIScreens + "/StoreHUD.uxml";
        public const string ThemeTss = Game + "/UI/Themes/KurdiMartTheme.tss";
        public const string FontRegular = Game + "/UI/Fonts/IBMPlexSansArabic-Regular.ttf";
        public const string FontBold = Game + "/UI/Fonts/IBMPlexSansArabic-Bold.ttf";

        // Localization.
        public const string Localization = Game + "/Localization";
        public const string LocalizationSettings = Localization + "/LocalizationSettings.asset";
        public const string Locales = Localization + "/Locales";
        public const string StringTables = Localization + "/Tables";

        // Generated art (safe to delete: the builder makes it again).
        public const string Generated = Game + "/Art/Generated";
        public const string Textures = Generated + "/Textures";
        public const string Materials = Generated + "/Materials";
        public const string MeshLibrary = Generated + "/KM_Meshes.asset";

        // Generated game assets.
        public const string Prefabs = Game + "/Prefabs";
        public const string ProductPrefabs = Prefabs + "/Products";
        public const string StorePrefabs = Prefabs + "/Store";
        public const string PlayerPrefab = Prefabs + "/Player.prefab";
        public const string ShelfPrefab = StorePrefabs + "/Shelf_Standard.prefab";
        public const string CounterPrefab = StorePrefabs + "/Checkout_Counter.prefab";
        public const string FridgePrefab = StorePrefabs + "/Fridge_Upright.prefab";
        public const string FreezerPrefab = StorePrefabs + "/Freezer_Chest.prefab";
        public const string StorePrefab = StorePrefabs + "/Store_KurdiMart.prefab";
        public const string ProductUnitPrefabs = ProductPrefabs + "/Units";
        public const string ProductBoxPrefabs = ProductPrefabs + "/Boxes";
        public const string NetPrefabs = Prefabs + "/Net";
        public const string NetworkRootPrefab = NetPrefabs + "/NetworkRoot.prefab";
        public const string CustomerPrefab = Prefabs + "/Customers/Customer.prefab";
        public const string StaffPrefab = Prefabs + "/Customers/Staff.prefab";
        public const string MessPrefab = StorePrefabs + "/Mess.prefab";

        public const string ScriptableObjects = Game + "/ScriptableObjects";
        public const string Products = ScriptableObjects + "/Products";
        public const string ProductCatalogAsset = ScriptableObjects + "/ProductCatalog.asset";
        public const string ProductsTsv = ScriptableObjects + "/Source/products.tsv";
        public const string WorldCatalog = ScriptableObjects + "/WorldCatalog.asset";
        public const string Progression = ScriptableObjects + "/Progression";
        public const string ProgressionCatalogAsset = Progression + "/ProgressionCatalog.asset";

        // Product labels: drawn by a PowerShell + GDI+ tool (Windows Editor only), cached by hash.
        public const string ProductLabels = Game + "/Art/Products/Labels";
        public const string LabelTool = "Tools/Generate-ProductLabels.ps1";

        public const string UI = Game + "/UI";
        public const string PanelSettings = UI + "/KurdiMartPanelSettings.asset";
        public const string SignPanelSettings = UI + "/KurdiMartSignPanelSettings.asset";
        public const string FontSettings = UI + "/UIFontSettings.asset";

        public const string Scenes = Game + "/Scenes";
        public const string MainMenuScene = Scenes + "/MainMenu.unity";
        public const string CityScene = Scenes + "/City.unity";
        public const string Rendering = Game + "/Art/Rendering";
        public const string SkyboxMaterial = Rendering + "/KM_Sky.mat";
        public const string VolumeProfile = Rendering + "/KM_CityVolume.asset";
    }
}
