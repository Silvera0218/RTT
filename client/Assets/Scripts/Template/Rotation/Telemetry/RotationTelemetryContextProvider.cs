using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Rotation.Telemetry
{
    public sealed class RotationTelemetryContextProvider : IRotationTelemetryContextProvider, IRotationTelemetryOnlineTime
    {
        private readonly RotationTelemetryStaticContext staticContext;
        private readonly RotationOnlineClock onlineClock;
        private readonly Func<string> sdkUserId;
        private RotationTelemetryAccountContext account;
        private int versionCreate;
        private double savedOnlineSeconds;
        private double sessionAnchor;
        private double sessionSeconds;
        private string onlineKey;
        private bool sessionRunning;
        private double monotonicAnchor;
        private bool hasAccount;

        public RotationTelemetryContextProvider(RotationTelemetryStaticContext staticContext, RotationOnlineClock onlineClock = null,
            Func<string> sdkUserId = null)
        {
            this.staticContext = staticContext;
            this.onlineClock = onlineClock ?? new RotationOnlineClock();
            this.sdkUserId = sdkUserId;
            // Install host lifecycle listeners before login, including login in background.
            sessionAnchor = this.onlineClock.Seconds;
        }

        public bool SetAccount(RotationTelemetryAccountContext context)
        {
            SaveOnlineTime();
            account = context;
            string key = BuildKey(context.PlayerId);
            bool first = !PlayerPrefs.HasKey(key + ".version_create");
            versionCreate = PlayerPrefs.GetInt(key + ".version_create", staticContext.ClientVersion);
            // Legacy .online_times contains login counts, not seconds; never migrate it as time.
            onlineKey = BuildKey(context.PlayerId.Length + ":" + context.PlayerId + context.RoleCpId) + ".online_seconds_v1";
            if (!double.TryParse(PlayerPrefs.GetString(onlineKey, "0"), NumberStyles.Float,
                CultureInfo.InvariantCulture, out savedOnlineSeconds)
                || double.IsNaN(savedOnlineSeconds) || double.IsInfinity(savedOnlineSeconds)) savedOnlineSeconds = 0;
            savedOnlineSeconds = Math.Max(0, savedOnlineSeconds);
            sessionSeconds = 0;
            sessionAnchor = onlineClock.Seconds;
            sessionRunning = true;
            PlayerPrefs.SetInt(key + ".version_create", Math.Max(1, versionCreate));
            PlayerPrefs.Save();
            monotonicAnchor = Time.realtimeSinceStartupAsDouble;
            hasAccount = true;
            return first;
        }

        public void ClearAccount()
        {
            SaveOnlineTime();
            account = default;
            versionCreate = 0;
            savedOnlineSeconds = sessionSeconds = 0;
            onlineKey = null;
            sessionRunning = false;
            monotonicAnchor = 0;
            hasAccount = false;
        }

        public void UpdateRoleName(string name)
        {
            if (!hasAccount || string.IsNullOrWhiteSpace(name)) return;
            account = new RotationTelemetryAccountContext(account.PlayerId, account.RoleCpId, name,
                account.LoginMethod, account.ServerTimeUtc);
        }

        public int SessionOnlineSeconds => (int)Math.Min(int.MaxValue, Math.Floor(CurrentSessionSeconds));
        private double CurrentSessionSeconds => sessionSeconds + (sessionRunning ? Math.Max(0, onlineClock.Seconds - sessionAnchor) : 0);

        public void SetApplicationPaused(bool paused)
        {
            onlineClock.SetPaused(paused);
            SaveOnlineTime();
        }

        public void SaveOnlineTime()
        {
            if (!hasAccount) return;
            PlayerPrefs.SetString(onlineKey, (savedOnlineSeconds + CurrentSessionSeconds).ToString("R", CultureInfo.InvariantCulture));
            PlayerPrefs.Save();
        }

        public void EndOnlineSession()
        {
            sessionSeconds = CurrentSessionSeconds;
            sessionRunning = false;
            SaveOnlineTime();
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
                // A WeChat SDK identity may still be pending. The gateway identity sink holds
                // this snapshot until ui arrives; never substitute the game account in that path.
                { "player_id", sdkUserId == null ? account.PlayerId : sdkUserId() ?? string.Empty },
                { "role_cp_id", account.RoleCpId },
                { "role_name", account.RoleName },
                { "version_create", versionCreate },
                { "online_times", (long)Math.Floor(savedOnlineSeconds + CurrentSessionSeconds) },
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
