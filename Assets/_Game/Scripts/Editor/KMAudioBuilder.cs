using System.Collections.Generic;
using System.IO;
using KurdiMart.Audio;
using UnityEditor;
using UnityEngine;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// Brings the chosen CC0 sounds from ArtSource/Audio/Chosen (git-ignored raw downloads) into
    /// Assets/_Game/Audio, sets their import settings and builds the SoundLibrary that GameAudio
    /// loads from Resources. Files already in Assets are kept, so a fresh clone needs no ArtSource.
    /// </summary>
    internal static class KMAudioBuilder
    {
        const string k_Source = "ArtSource/Audio/Chosen";
        const string k_Audio = KMPaths.Game + "/Audio";
        const string k_Sfx = k_Audio + "/SFX";
        const string k_Music = k_Audio + "/Music";
        const string k_Ambience = k_Audio + "/Ambience";
        const string k_Library = k_Audio + "/Resources/" + SoundLibrary.ResourcePath + ".asset";

        // SoundId -> (file names without extension, volume, pitch jitter, max seconds)
        static readonly (SoundId id, string[] files, float volume, float jitter, float maxSeconds)[] s_Sounds =
        {
            (SoundId.ScannerBeep, new[] { "scanner_beep_1", "scanner_beep_2" }, 0.7f, 0.02f, 0f),
            (SoundId.RegisterKaching, new[] { "register_kaching" }, 0.7f, 0.02f, 0f),
            (SoundId.RegisterDrawer, new[] { "register_drawer" }, 0.6f, 0.03f, 1.6f),
            (SoundId.Coins, new[] { "coins_1", "coins_2" }, 0.6f, 0.08f, 0f),
            (SoundId.MoneyPaper, new[] { "money_paper_1", "money_paper_2" }, 0.5f, 0.05f, 1.6f),
            (SoundId.CardApproved, new[] { "card_approved" }, 0.6f, 0f, 1.2f),
            (SoundId.Error, new[] { "error_denied" }, 0.55f, 0f, 0f),
            (SoundId.ReceiptPrinter, new[] { "receipt_printer" }, 0.5f, 0.03f, 0f),
            (SoundId.BoxOpen, new[] { "box_open_1", "box_open_2" }, 0.7f, 0.06f, 1.4f),
            (SoundId.BoxPickUp, new[] { "box_pickup" }, 0.5f, 0.08f, 1f),
            (SoundId.BoxDrop, new[] { "box_drop_1", "box_drop_2" }, 0.6f, 0.08f, 1.2f),
            (SoundId.ProductPlace, new[] { "product_place_1", "product_place_2", "product_place_3", "product_place_4" }, 0.55f, 0.1f, 0.6f),
            (SoundId.DoorBell, new[] { "door_bell_1", "door_bell_2" }, 0.6f, 0f, 0f),
            (SoundId.Footstep, new[] { "footstep_1", "footstep_2", "footstep_3", "footstep_4", "footstep_5" }, 0.35f, 0.08f, 0f),
            (SoundId.Mop, new[] { "mop_swish" }, 0.6f, 0.08f, 1.2f),
            (SoundId.Spray, new[] { "spray" }, 0.5f, 0.05f, 0f),
            (SoundId.TrashBag, new[] { "trash_bag" }, 0.6f, 0.05f, 1.5f),
            (SoundId.UiClick, new[] { "ui_click" }, 0.45f, 0.03f, 0f),
            (SoundId.UiHover, new[] { "ui_hover" }, 0.3f, 0.03f, 0f),
            (SoundId.Notification, new[] { "notification" }, 0.45f, 0f, 0f),
            (SoundId.LevelUp, new[] { "level_up" }, 0.7f, 0f, 0f),
            (SoundId.TaskComplete, new[] { "task_complete" }, 0.65f, 0f, 0f),
            (SoundId.Purchase, new[] { "purchase_unlock" }, 0.6f, 0f, 0f),
            (SoundId.TruckHorn, new[] { "truck_horn" }, 0.6f, 0f, 1.5f),
            (SoundId.TruckReverse, new[] { "truck_reverse_beep" }, 0.5f, 0f, 3f),
        };

        static readonly string[] s_StoreMusic =
            { "music_shop_1", "music_shop_2", "music_shop_3", "music_shop_4", "music_middle_east_1", "music_middle_east_2" };

        public static SoundLibrary Build()
        {
            KMUtil.EnsureFolder(k_Sfx);
            KMUtil.EnsureFolder(k_Music);
            KMUtil.EnsureFolder(k_Ambience);
            KMUtil.EnsureFolder(Path.GetDirectoryName(k_Library).Replace('\\', '/'));

            var library = AssetDatabase.LoadAssetAtPath<SoundLibrary>(k_Library);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<SoundLibrary>();
                AssetDatabase.CreateAsset(library, k_Library);
            }

            var entries = new List<SoundLibrary.Entry>();
            foreach (var (id, files, volume, jitter, maxSeconds) in s_Sounds)
            {
                var clips = new List<AudioClip>();
                foreach (var file in files)
                {
                    var clip = Clip(file, k_Sfx, Kind.Sfx);
                    if (clip != null)
                        clips.Add(clip);
                }
                entries.Add(new SoundLibrary.Entry
                {
                    Id = id, Clips = clips.ToArray(), Volume = volume, PitchJitter = jitter, MaxSeconds = maxSeconds,
                    MinInterval = id == SoundId.ProductPlace || id == SoundId.ScannerBeep ? 0.06f : id == SoundId.Footstep ? 0.2f : 0.1f
                });
            }
            library.Sounds = entries.ToArray();
            library.MenuMusic = Clip("music_menu", k_Music, Kind.Music);
            var store = new List<AudioClip>();
            foreach (var file in s_StoreMusic)
            {
                var clip = Clip(file, k_Music, Kind.Music);
                if (clip != null)
                    store.Add(clip);
            }
            library.StoreMusic = store.ToArray();
            library.CityAmbience = Clip("city_ambience", k_Ambience, Kind.Ambience);
            library.BirdsAmbience = Clip("city_birds", k_Ambience, Kind.Ambience);
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            return library;
        }

        enum Kind { Sfx, Music, Ambience }

        static AudioClip Clip(string name, string folder, Kind kind)
        {
            var path = FindInFolder(folder, name);
            if (path == null)
            {
                var source = FindSource(name);
                if (source == null)
                {
                    Debug.LogWarning($"[KurdiMart] Sound '{name}' not found in {k_Source}.");
                    return null;
                }
                path = $"{folder}/{Path.GetFileName(source)}";
                File.Copy(source, path, true);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }

            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer != null)
            {
                var settings = importer.defaultSampleSettings;
                var wantLoad = kind == Kind.Sfx ? AudioClipLoadType.DecompressOnLoad
                    : kind == Kind.Music ? AudioClipLoadType.Streaming : AudioClipLoadType.CompressedInMemory;
                var quality = kind == Kind.Music ? 0.5f : 0.6f;
                var mono = kind == Kind.Sfx;
                if (settings.loadType != wantLoad || importer.forceToMono != mono || !Mathf.Approximately(settings.quality, quality))
                {
                    settings.loadType = wantLoad;
                    settings.compressionFormat = AudioCompressionFormat.Vorbis;
                    settings.quality = quality;
                    settings.preloadAudioData = kind != Kind.Music;
                    importer.defaultSampleSettings = settings;
                    importer.forceToMono = mono;
                    importer.loadInBackground = kind != Kind.Sfx;
                    importer.SaveAndReimport();
                }
            }
            return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }

        static string FindInFolder(string folder, string name)
        {
            foreach (var ext in new[] { ".ogg", ".wav", ".mp3" })
            {
                var path = $"{folder}/{name}{ext}";
                if (File.Exists(path))
                    return path;
            }
            return null;
        }

        static string FindSource(string name)
        {
            foreach (var ext in new[] { ".ogg", ".wav", ".mp3" })
            {
                var path = $"{k_Source}/{name}{ext}";
                if (File.Exists(path))
                    return path;
            }
            return null;
        }
    }
}
