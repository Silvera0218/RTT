using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Rotation.Telemetry
{
    public sealed class RotationTelemetryContextProvider : IRotationTelemetryContextProvider
    {
        private readonly RotationTelemetryStaticContext staticContext;
        private readonly HashSet<string> countedAccounts = new HashSet<string>(StringComparer.Ordinal);
        private RotationTelemetryAccountContext account;
        private int versionCreate;
        private long onlineTimes;
        private double monotonicAnchor;
        private bool hasAccount;

        public RotationTelemetryContextProvider(RotationTelemetryStaticContext staticContext)
        {
            this.staticContext = staticContext;
        }

        public bool SetAccount(RotationTelemetryAccountContext context)
        {
            account = context;
            string key = BuildKey(context.PlayerId);
            bool first = !PlayerPrefs.HasKey(key + ".version_create");
            versionCreate = PlayerPrefs.GetInt(key + ".version_create", staticContext.ClientVersion);
            long savedOnlineTimes;
            if (!long.TryParse(PlayerPrefs.GetString(key + ".online_times", "0"), NumberStyles.Integer, CultureInfo.InvariantCulture, out savedOnlineTimes)) savedOnlineTimes = 0;
            onlineTimes = Math.Max(0L, savedOnlineTimes);
            if (countedAccounts.Add(context.PlayerId)) onlineTimes++;
            PlayerPrefs.SetInt(key + ".version_create", Math.Max(1, versionCreate));
            PlayerPrefs.SetString(key + ".online_times", onlineTimes.ToString(CultureInfo.InvariantCulture));
            PlayerPrefs.Save();
            monotonicAnchor = Time.realtimeSinceStartupAsDouble;
            hasAccount = true;
            return first;
        }

        public void ClearAccount()
        {
            account = default;
            versionCreate = 0;
            onlineTimes = 0;
            monotonicAnchor = 0;
            hasAccount = false;
        }

        public bool TryCreateProperties(out Dictionary<string, object> properties)
        {
            if (!hasAccount)
            {
                properties = null;
                return false;
            }

            DateTime eventTime = account.ServerTimeUtc.AddSeconds(Math.Max(0d, Time.realtimeSinceStartupAsDouble - monotonicAnchor));
            properties = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "gv", staticContext.GameVersion },
                { "td", eventTime },
                { "channel_cp_id", staticContext.ChannelCpId },
                { "player_id", account.PlayerId },
                { "role_cp_id", account.RoleCpId },
                { "role_name", account.RoleName },
                { "version_create", versionCreate },
                { "online_times", onlineTimes },
                { "active", 1 },
                { "version_client", staticContext.ClientVersion },
                { "system_client", staticContext.SystemClient },
                { "login_method", account.LoginMethod },
            };
            return true;
        }

        private static string BuildKey(string playerId)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(playerId ?? string.Empty));
                StringBuilder result = new StringBuilder(bytes.Length * 2);
                for (int i = 0; i < bytes.Length; i++) result.Append(bytes[i].ToString("x2", CultureInfo.InvariantCulture));
                return "Rotation.Telemetry.Account." + result;
            }
        }
    }
}
