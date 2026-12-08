using System;
using UnityEngine;

namespace KurdiMart.Core
{
    /// <summary>
    /// The player's market brand: store name and logo. Every store this player hosts uses it
    /// (sign, HUD, leaderboards). Saved on this device; Phase 6 also stores it with the online account.
    /// </summary>
    public static class PlayerProfile
    {
        public const int MaxStoreNameLength = 24;
        const string k_Key = "km.profile.v1";

        [Serializable]
        sealed class Data
        {
            public string StoreName = "KurdiMart";
            public int Logo = StoreLogo.Default.Pack();
        }

        static Data s_Data;

        /// <summary>Raised after the profile is saved.</summary>
        public static event Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Data = null;
            Changed = null;
        }

        static Data Current
        {
            get
            {
                if (s_Data != null)
                    return s_Data;
                try
                {
                    var json = PlayerPrefs.GetString(k_Key, string.Empty);
                    s_Data = string.IsNullOrEmpty(json) ? new Data() : JsonUtility.FromJson<Data>(json) ?? new Data();
                }
                catch (ArgumentException)
                {
                    s_Data = new Data();
                }
                s_Data.StoreName = CleanName(s_Data.StoreName);
                return s_Data;
            }
        }

        public static string StoreName => Current.StoreName;
        public static StoreLogo Logo => StoreLogo.Unpack(Current.Logo);

        public static void Save(string storeName, StoreLogo logo)
        {
            var data = Current;
            data.StoreName = CleanName(storeName);
            data.Logo = logo.Pack();
            PlayerPrefs.SetString(k_Key, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        /// <summary>One line, no control characters, at most <see cref="MaxStoreNameLength"/> characters.</summary>
        public static string CleanName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return "KurdiMart";
            var builder = new System.Text.StringBuilder(name.Length);
            foreach (var c in name.Trim())
            {
                if (!char.IsControl(c))
                    builder.Append(c);
            }
            var clean = builder.ToString().Trim();
            if (clean.Length > MaxStoreNameLength)
                clean = clean.Substring(0, MaxStoreNameLength).Trim();
            return clean.Length == 0 ? "KurdiMart" : clean;
        }
    }
}
