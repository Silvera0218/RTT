using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace MiniGameKit.Core
{
    /// <summary>
    /// Uses confirmed synchronous WeChat storage for project-owned preferences. Other
    /// platforms retain Unity's implementation. Existing keys and stored types are preserved.
    /// </summary>
    public static class PersistentPlayerPrefs
    {
        private static bool UsesWechat
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                return MiniGameKitStorageIsWechat() != 0;
#else
                return false;
#endif
            }
        }

        public static bool HasKey(string key)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (UsesWechat)
            {
                int result = MiniGameKitStorageHasKey(key);
                RequireSuccess(result, "read");
                return result != 0;
            }
#endif
            return UnityEngine.PlayerPrefs.HasKey(key);
        }

        public static string GetString(string key, string defaultValue = "")
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (UsesWechat)
            {
                string value = MiniGameKitStorageGetString(key, defaultValue ?? "");
                if (value == null) throw StorageError("read");
                return value;
            }
#endif
            return UnityEngine.PlayerPrefs.GetString(key, defaultValue);
        }

        public static int GetInt(string key, int defaultValue = 0)
        {
            if (!UsesWechat) return UnityEngine.PlayerPrefs.GetInt(key, defaultValue);
            return int.TryParse(GetString(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
                ? value : defaultValue;
        }

        public static void SetString(string key, string value)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (UsesWechat)
            {
                RequireSuccess(MiniGameKitStorageSet(key, value ?? "", 0), "write");
                return;
            }
#endif
            UnityEngine.PlayerPrefs.SetString(key, value);
        }

        public static void SetInt(string key, int value)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (UsesWechat)
            {
                RequireSuccess(MiniGameKitStorageSet(key, value.ToString(CultureInfo.InvariantCulture), 1), "write");
                return;
            }
#endif
            UnityEngine.PlayerPrefs.SetInt(key, value);
        }

        public static void Save()
        {
            // Each WeChat setter has already completed or thrown. No asynchronous queue
            // remains to flush, and a later Save must not hide a failed setter.
            if (!UsesWechat) UnityEngine.PlayerPrefs.Save();
        }

        private static void RequireSuccess(int result, string operation)
        {
            if (result < 0) throw StorageError(operation);
        }

        private static IOException StorageError(string operation) => new IOException(
            "[MiniGameKit.Storage] WeChat storage " + operation + " failed; operation was not confirmed.");

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int MiniGameKitStorageIsWechat();
        [DllImport("__Internal")] private static extern int MiniGameKitStorageHasKey(string key);
        [DllImport("__Internal")] private static extern string MiniGameKitStorageGetString(string key, string defaultValue);
        [DllImport("__Internal")] private static extern int MiniGameKitStorageSet(string key, string value, int number);
#endif
    }
}
