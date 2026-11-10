using LocalPrefs = MiniGameKit.Core.PersistentPlayerPrefs;
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Rotation
{
    [Serializable]
    public sealed class RotationPlayerProfile
    {
        public const string DefaultName = "星航玩家";
        public string nickName;
        public string avatarUrl;
        public string DisplayName => string.IsNullOrWhiteSpace(nickName) ? DefaultName : nickName;

        public static RotationPlayerProfile Load(string account)
        {
            try { return JsonUtility.FromJson<RotationPlayerProfile>(LocalPrefs.GetString(Key(account), "")) ?? new RotationPlayerProfile(); }
            catch (IOException) { throw; }
            catch { return new RotationPlayerProfile(); }
        }

        public void Save(string account)
        {
            if (string.IsNullOrWhiteSpace(nickName)) throw new InvalidOperationException("Profile nickname is missing.");
            nickName = nickName.Trim();
            LocalPrefs.SetString(Key(account), JsonUtility.ToJson(this));
            LocalPrefs.Save();
        }

        internal static string Key(string account)
        {
            if (string.IsNullOrWhiteSpace(account)) throw new ArgumentException("Profile requires an account.");
            using (var sha = SHA256.Create())
                return "Rotation.Profile.v1." + BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(account))).Replace("-", "");
        }
    }
}
