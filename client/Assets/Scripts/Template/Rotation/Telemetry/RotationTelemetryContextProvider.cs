using LocalPrefs = MiniGameKit.Core.PersistentPlayerPrefs;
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
        private string creationKey;
        public string PendingRoleCreationLogId { get; private set; }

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
            string key = BuildKey(context.PlayerId);
            bool first = !LocalPrefs.HasKey(key + ".version_create");
            string nextCreationKey = BuildKey(context.PlayerId.Length + ":" + context.PlayerId + context.RoleCpId) + ".creation_pending_v1";
            string pendingCreation = LocalPrefs.GetString(nextCreationKey, string.Empty);
            if (first && string.IsNullOrEmpty(pendingCreation))
            {
                pendingCreation = Guid.NewGuid().ToString("N");
                // Commit the intent before the legacy first-login/version marker.
                LocalPrefs.SetString(nextCreationKey, pendingCreation);
            }
            int nextVersionCreate = LocalPrefs.GetInt(key + ".version_create", staticContext.ClientVersion);
            // Legacy .online_times contains login counts, not seconds; never migrate it as time.
            string nextOnlineKey = BuildKey(context.PlayerId.Length + ":" + context.PlayerId + context.RoleCpId) + ".online_seconds_v1";
            if (!double.TryParse(LocalPrefs.GetString(nextOnlineKey, "0"), NumberStyles.Float,
                CultureInfo.InvariantCulture, out double nextOnlineSeconds)
                || double.IsNaN(nextOnlineSeconds) || double.IsInfinity(nextOnlineSeconds)) nextOnlineSeconds = 0;
            LocalPrefs.SetInt(key + ".version_create", Math.Max(1, nextVersionCreate));
            LocalPrefs.Save();
            // Publish the new context only after every read/write succeeds. A failed
            // account switch must never combine the new role with the old sink/timers.
            account = context;
            creationKey = nextCreationKey;
            PendingRoleCreationLogId = pendingCreation;
            versionCreate = Math.Max(1, nextVersionCreate);
            onlineKey = nextOnlineKey;
            savedOnlineSeconds = Math.Max(0, nextOnlineSeconds);
            sessionSeconds = 0;
            sessionAnchor = onlineClock.Seconds;
            sessionRunning = true;
            monotonicAnchor = Time.realtimeSinceStartupAsDouble;
            hasAccount = true;
            return first || !string.IsNullOrEmpty(PendingRoleCreationLogId);
        }

        public void ConfirmRoleCreationQueued()
        {
            if (string.IsNullOrEmpty(PendingRoleCreationLogId)) return;
            LocalPrefs.SetString(creationKey, string.Empty);
            LocalPrefs.Save();
            PendingRoleCreationLogId = null;
        }

        public void ClearAccount()
        {
            try { SaveOnlineTime(); }
            finally
            {
                account = default;
                versionCreate = 0;
                savedOnlineSeconds = sessionSeconds = 0;
                onlineKey = null;
                sessionRunning = false;
                monotonicAnchor = 0;
                hasAccount = false;
                creationKey = PendingRoleCreationLogId = null;
            }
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
            LocalPrefs.SetString(onlineKey, (savedOnlineSeconds + CurrentSessionSeconds).ToString("R", CultureInfo.InvariantCulture));
            LocalPrefs.Save();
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
