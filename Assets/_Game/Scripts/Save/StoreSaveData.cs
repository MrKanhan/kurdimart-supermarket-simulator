using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace KurdiMart.Save
{
    /// <summary>Everything needed to restore a store. Stored as JSON (JsonUtility).</summary>
    [Serializable]
    public sealed class StoreSaveData
    {
        /// <summary>2 = Phase 5 (licenses, upgrades, staff, tasks). Version 1 saves are upgraded on load.</summary>
        public const int CurrentVersion = 2;

        public int Version = CurrentVersion;
        public string StoreName = "KurdiMart";
        public string SavedAtUtc;
        public int Day = 1;
        public long Money;
        public float Reputation = 3f;
        public int Xp;
        public int Level = 1;
        public long LifetimeRevenue;
        public int LifetimeCustomers;

        // Added with profiles and leaderboards (older saves read these as 0).
        public int Logo;
        public string OwnerName;
        public long LifetimeProfit;
        public int LifetimeItemsSold;
        public int LifetimeBoxesReceived;
        public int HomeDeliveries;
        public long BestDayProfit;
        public int DaysCompleted;
        public List<PriceEntry> Prices = new List<PriceEntry>();
        public List<ShelfEntry> Shelves = new List<ShelfEntry>();
        public List<BoxEntry> Boxes = new List<BoxEntry>();
        public List<string> Licenses = new List<string>();

        // Added in Phase 5 (version 2).
        public int StoreSeed;
        public List<string> Upgrades = new List<string>();
        public List<string> Staff = new List<string>();
        public int TasksDay;
        public int TasksWeek;
        public List<TaskEntry> Tasks = new List<TaskEntry>();
        public List<TaskLogEntry> TaskLog = new List<TaskLogEntry>();

        [Serializable]
        public sealed class TaskEntry
        {
            public string Id;
            public long Progress;
            public bool Done;
        }

        [Serializable]
        public sealed class TaskLogEntry
        {
            public string Id;
            public int Day;
        }

        [Serializable]
        public sealed class PriceEntry
        {
            public string ProductId;
            public long Price;
        }

        [Serializable]
        public sealed class ShelfEntry
        {
            public string Key;
            public string ProductId;
            public int Count;
        }

        [Serializable]
        public sealed class BoxEntry
        {
            public string ProductId;
            public int Count;
            public bool Open;
            public Vector3 Position;
            public Quaternion Rotation;
        }
    }

    /// <summary>Where saves live: local files, copied to Unity Cloud Save (CloudSaveStore) when signed in.</summary>
    public interface ISaveStore
    {
        bool Exists(int slot);
        StoreSaveData Load(int slot);
        void Save(int slot, StoreSaveData data);
        void Delete(int slot);
    }

    /// <summary>Saves in the game's data folder on this device: saves/slot_1.json ... slot_3.json.</summary>
    public sealed class LocalSaveStore : ISaveStore
    {
        public const int SlotCount = 3;

        static string Folder => Path.Combine(Application.persistentDataPath, "saves");

        static string PathFor(int slot) => Path.Combine(Folder, $"slot_{Mathf.Clamp(slot, 1, SlotCount)}.json");

        public bool Exists(int slot) => File.Exists(PathFor(slot));

        public StoreSaveData Load(int slot)
        {
            var path = PathFor(slot);
            if (!File.Exists(path))
                return null;
            try
            {
                var data = JsonUtility.FromJson<StoreSaveData>(File.ReadAllText(path));
                return data != null && data.Version <= StoreSaveData.CurrentVersion ? data : null;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Save] Could not read {path}: {e.Message}");
                return null;
            }
        }

        public void Save(int slot, StoreSaveData data)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                data.SavedAtUtc = DateTime.UtcNow.ToString("o");
                var path = PathFor(slot);
                var temp = path + ".tmp";
                // Write to a temp file first so a crash during saving never corrupts the old save.
                File.WriteAllText(temp, JsonUtility.ToJson(data, true));
                if (File.Exists(path))
                    File.Delete(path);
                File.Move(temp, path);
            }
            catch (Exception e)
            {
                Debug.LogError($"[Save] Could not save slot {slot}: {e.Message}");
            }
        }

        public void Delete(int slot)
        {
            var path = PathFor(slot);
            if (File.Exists(path))
                File.Delete(path);
        }

        /// <summary>Short summary for the slot picker: store name, day and money, or null when empty.</summary>
        public static StoreSaveData Peek(int slot) => new LocalSaveStore().Load(slot);
    }
}
