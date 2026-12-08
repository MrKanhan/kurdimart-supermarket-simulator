using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using KurdiMart.Dialogue;
using Unity.Services.CloudSave;
using UnityEngine;
using PlayerLoadOptions = Unity.Services.CloudSave.Models.Data.Player.LoadOptions;
using PlayerSaveOptions = Unity.Services.CloudSave.Models.Data.Player.SaveOptions;

namespace KurdiMart.Save
{
    /// <summary>
    /// Keeps a copy of every save slot in Unity Cloud Save (player data, one key per slot), next to
    /// the local file. Loading takes whichever copy was saved last. Every call has a timeout and
    /// never throws: without internet the game simply uses the local save.
    /// </summary>
    public static class CloudSaveStore
    {
        const float k_TimeoutSeconds = 6f;

        static string KeyFor(int slot) => $"store_slot_{Mathf.Clamp(slot, 1, LocalSaveStore.SlotCount)}";

        /// <summary>Last result, for the debug log: "uploaded", "downloaded", "offline", ...</summary>
        public static string LastStatus { get; private set; } = string.Empty;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => LastStatus = string.Empty;

        /// <summary>Uploads a slot in the background (fire and forget).</summary>
        public static void UploadInBackground(int slot, StoreSaveData data)
        {
            if (data == null)
                return;
            var json = JsonUtility.ToJson(data);
            _ = UploadAsync(slot, json);
        }

        static async Task UploadAsync(int slot, string json)
        {
            try
            {
                if (!await SignedInAsync())
                    return;
                var save = CloudSaveService.Instance.Data.Player.SaveAsync(
                    new Dictionary<string, object> { { KeyFor(slot), json } }, new PlayerSaveOptions());
                if (await Task.WhenAny(save, Task.Delay(TimeSpan.FromSeconds(k_TimeoutSeconds * 2))) != save)
                {
                    LastStatus = "upload timeout";
                    return;
                }
                await save;
                LastStatus = "uploaded";
            }
            catch (Exception e)
            {
                LastStatus = "upload failed";
                Debug.LogWarning($"[CloudSave] Upload of slot {slot} failed: {e.Message}");
            }
        }

        /// <summary>The cloud copy of a slot, or null (none, offline, timeout or unreadable).</summary>
        public static async Task<StoreSaveData> DownloadAsync(int slot)
        {
            try
            {
                var signIn = SignedInAsync();
                if (await Task.WhenAny(signIn, Task.Delay(TimeSpan.FromSeconds(k_TimeoutSeconds))) != signIn || !await signIn)
                {
                    LastStatus = "offline";
                    return null;
                }
                var key = KeyFor(slot);
                var load = CloudSaveService.Instance.Data.Player.LoadAsync(new HashSet<string> { key }, new PlayerLoadOptions());
                if (await Task.WhenAny(load, Task.Delay(TimeSpan.FromSeconds(k_TimeoutSeconds))) != load)
                {
                    LastStatus = "download timeout";
                    return null;
                }
                var items = await load;
                if (items == null || !items.TryGetValue(key, out var item) || item?.Value == null)
                {
                    LastStatus = "no cloud save";
                    return null;
                }
                var data = JsonUtility.FromJson<StoreSaveData>(item.Value.GetAs<string>());
                LastStatus = "downloaded";
                return data != null && data.Version <= StoreSaveData.CurrentVersion ? data : null;
            }
            catch (Exception e)
            {
                LastStatus = "download failed";
                Debug.LogWarning($"[CloudSave] Download of slot {slot} failed: {e.Message}");
                return null;
            }
        }

        /// <summary>The newer of two saves (by SavedAtUtc); either may be null.</summary>
        public static StoreSaveData Newer(StoreSaveData local, StoreSaveData cloud)
        {
            if (local == null)
                return cloud;
            if (cloud == null)
                return local;
            return Parse(cloud.SavedAtUtc) > Parse(local.SavedAtUtc) ? cloud : local;
        }

        static DateTime Parse(string utc) =>
            DateTime.TryParse(utc, null, System.Globalization.DateTimeStyles.RoundtripKind, out var time) ? time : DateTime.MinValue;

        static Task<bool> SignedInAsync() => AiChatClient.EnsureSignedInAsync();
    }
}
