using System;
using System.Collections.Generic;
using UnityEngine;

namespace Rotation.Telemetry
{
    public sealed class RotationTelemetryService : IRotationTelemetryService
    {
        private static readonly HashSet<string> Reserved = new HashSet<string>(StringComparer.Ordinal)
        {
            "gv", "td", "event_type_id", "event_type_name", "event_id", "event_name",
            "channel_cp_id", "player_id", "role_cp_id", "role_name", "version_create",
            "online_times", "active", "version_client", "system_client", "login_method", "log_id",
        };

        private readonly IRotationTelemetrySink sink;
        private readonly IRotationTelemetryContextProvider context;
        private readonly Action<string> diagnostic;
        private readonly RotationTelemetryDebugLog debugLog;
        private readonly Func<DateTime> utcNow;
        private readonly List<PendingSignup> pendingSignup = new List<PendingSignup>();
        private readonly HashSet<int> signupSteps = new HashSet<int>();
        private string roleId = string.Empty;
        private string accountId = string.Empty;
        private string roleName = string.Empty;
        private bool accountReady;
        private bool challengeActive;
        private int challengeCount;
        private int activePveLevel;
        private bool disposed;
        private string sessionLogId;
        private bool sessionEnded;
        private bool applicationPaused;
        private int sessionBestPoints, sessionBestLevel;
        private readonly RotationCaohuaSdk attribution;
        private int pveAdCount;
        private int pveStartedAt;
        private bool pveExitReported;
        private int OnlineSeconds => context is IRotationTelemetryOnlineTime clock ? clock.SessionOnlineSeconds : 0;

        public async System.Threading.Tasks.Task<string> GetLoginSdkUserIdAsync(System.Threading.CancellationToken ct = default)
        {
            if (RotationPlatform.Current != RotationPlatformKind.Wechat) return string.Empty;
            if (attribution == null) throw new InvalidOperationException("caohua_login_identity_unavailable");
            var identity = attribution.GetUserIdAsync();
            double deadline = Time.realtimeSinceStartupAsDouble + 60;
            while (!identity.IsCompleted)
            {
                ct.ThrowIfCancellationRequested();
                if (Time.realtimeSinceStartupAsDouble >= deadline) throw new TimeoutException("caohua_login_identity_timeout");
                await System.Threading.Tasks.Task.Yield();
            }
            ct.ThrowIfCancellationRequested();
            string id = await identity;
            if (string.IsNullOrWhiteSpace(id)) throw new InvalidOperationException("caohua_login_identity_unavailable");
            return id;
        }

        public RotationTelemetryService(IRotationTelemetrySink sink, IRotationTelemetryContextProvider context, Action<string> diagnostic,
            Func<DateTime> utcNow = null, RotationCaohuaSdk attribution = null, RotationTelemetryDebugLog debugLog = null)
        {
            this.sink = sink ?? throw new ArgumentNullException(nameof(sink));
            this.context = context ?? throw new ArgumentNullException(nameof(context));
            this.diagnostic = diagnostic ?? throw new ArgumentNullException(nameof(diagnostic));
            this.utcNow = utcNow ?? (() => DateTime.UtcNow);
            this.attribution = attribution;
            this.debugLog = debugLog;
        }

        public bool SetAccount(RotationTelemetryAccountContext account)
        {
            if (disposed) return false;
            if (accountReady) RecordRoleLogout(0, sessionBestPoints, sessionBestLevel);
            bool first = context.SetAccount(account);
            roleId = account.RoleCpId;
            accountId = account.PlayerId;
            roleName = account.RoleName;
            accountReady = true;
            attribution?.SetAccount(account);
            challengeActive = false; activePveLevel = 0; pveAdCount = 0;
            sessionLogId = Guid.NewGuid().ToString("N");
            sessionEnded = false;
            sessionBestPoints = sessionBestLevel = 0;
            try { sink.SetAccount(account.PlayerId); } catch (Exception e) { diagnostic("Telemetry account binding failed: " + e.GetType().Name); }
            CheckpointSession(0, 0, true);
            FlushSignupEvents();
            return first;
        }

        public void ClearAccount()
        {
            if (disposed) return;
            RecordRoleLogout(0, sessionBestPoints, sessionBestLevel);
            accountReady = false; accountId = roleId = roleName = string.Empty; challengeActive = false; activePveLevel = 0;
            try { context.ClearAccount(); } catch (Exception e) { diagnostic("Telemetry context clearing failed: " + e.GetType().Name); }
            attribution?.ClearAccount();
            try { sink.ClearAccount(); } catch (Exception e) { diagnostic("Telemetry account clearing failed: " + e.GetType().Name); }
        }

        public void RecordSignupTransform(RotationRegistrationStep step)
        {
            if (disposed || !signupSteps.Add((int)step)) return;
            // Capture occurrence time before account binding; login/queue delays must not
            // move the startup funnel timestamps to the moment the events are uploaded.
            var pending = new PendingSignup((int)step, RegistrationStepName(step), utcNow().ToUniversalTime(), Guid.NewGuid().ToString("N"));
            pendingSignup.Add(pending);
            FlushSignupEvents();
        }

        public void RecordRoleCreateSuccess(bool isFirstAccount)
        {
            if (sink is RotationDisabledTelemetrySink) return;
            var provider = context as RotationTelemetryContextProvider;
            if (Record(RotationTelemetryEventCatalog.RoleCreateSuccess,
                new Dictionary<string, object> { { "is_first_account", isFirstAccount } },
                logId: provider?.PendingRoleCreationLogId))
            {
                try { provider?.ConfirmRoleCreationQueued(); }
                catch (Exception error) { diagnostic("Creation delivery marker retained for retry: " + error.GetType().Name); }
            }
        }

        public void UpdateRoleName(string name)
        {
            if (disposed || !accountReady || string.IsNullOrWhiteSpace(name) || roleName == name.Trim()) return;
            roleName = name.Trim();
            // Updating presentation data must not create a login/logout or reset online/level timers.
            if (context is RotationTelemetryContextProvider provider) provider.UpdateRoleName(roleName);
            attribution?.UpdateRoleName(roleName);
            CheckpointSession(sessionBestPoints, sessionBestLevel);
        }

        public void RecordRoleLogin(string ipAddress = null)
        {
            if (string.IsNullOrWhiteSpace(ipAddress))
            {
                diagnostic("Role login has no server ip_address; event retained with an empty field. Verify gateway acceptance.");
            }
            Record(RotationTelemetryEventCatalog.RoleLogin, new Dictionary<string, object>
            {
                { "ip_address", ipAddress?.Trim() ?? string.Empty },
            });
        }

        public void RecordRoleLogout(int onlineDurationSeconds, int bestPoints, int bestLevel)
        {
            if (disposed || !accountReady || sessionEnded) return;
            if (context is IRotationTelemetryOnlineTime onlineTime)
            {
                try { onlineTime.EndOnlineSession(); }
                catch (Exception e) { diagnostic("Telemetry online time save failed: " + e.GetType().Name); }
                onlineDurationSeconds = onlineTime.SessionOnlineSeconds;
            }
            UpdateSessionBest(bestPoints, bestLevel);
            if (!TryCreateEvent(RotationTelemetryEventCatalog.RoleLogout, LogoutProperties(onlineDurationSeconds), out var value, sessionLogId)) return;
            try
            {
                if (sink is IRotationTelemetrySessionSink sessions) sessions.EndSession(value);
                else sink.Track(value);
                sessionEnded = true;
            }
            catch (Exception error) { diagnostic("Telemetry logout retained in session checkpoint: " + error.GetType().Name); }
        }

        private void UpdateSessionBest(int points, int level)
        {
            sessionBestPoints = Math.Max(sessionBestPoints, points);
            sessionBestLevel = Math.Max(sessionBestLevel, level);
        }
        private Dictionary<string, object> LogoutProperties(int duration) => new Dictionary<string, object>
        {
            { "online_duration", Math.Max(0, duration) },
            { "best_points", sessionBestPoints }, { "best_level", sessionBestLevel },
        };
        public void CheckpointSession(int bestPoints, int bestLevel, bool captureWhilePaused = false)
        {
            if (disposed || !accountReady || sessionEnded || applicationPaused && !captureWhilePaused) return;
            UpdateSessionBest(bestPoints, bestLevel);
            try
            {
                int duration = 0;
                if (context is IRotationTelemetryOnlineTime onlineTime)
                {
                    onlineTime.SaveOnlineTime(); duration = onlineTime.SessionOnlineSeconds;
                }
                if (sink is IRotationTelemetrySessionSink sessions
                    && TryCreateEvent(RotationTelemetryEventCatalog.RoleLogout, LogoutProperties(duration), out var value, sessionLogId))
                    sessions.CheckpointSession(value);
            }
            catch (Exception error) { diagnostic("Telemetry session checkpoint failed: " + error.GetType().Name); }
        }

        public void RecordChallengeStart(int totalChallenge, int bestPoints, int bestLevel)
        {
            if (challengeActive) return;
            challengeActive = true;
            challengeCount = Math.Max(1, totalChallenge);
            Record(RotationTelemetryEventCatalog.ChallengeStart, new Dictionary<string, object>
            {
                { "total_challenge", challengeCount }, { "best_points", Math.Max(0, bestPoints) }, { "best_level", Math.Max(0, bestLevel) },
            });
        }

        public void RecordChallengeEnd(int matchPoints, int matchLevel, int adCounts, int bestPoints, int bestLevel)
        {
            if (!challengeActive) return;
            challengeActive = false;
            Record(RotationTelemetryEventCatalog.ChallengeEnd, new Dictionary<string, object>
            {
                { "total_challenge", challengeCount }, { "best_points", Math.Max(0, bestPoints) },
                { "best_level", Math.Max(0, bestLevel) }, { "match_points", Math.Max(0, matchPoints) },
                { "match_level", Math.Max(0, matchLevel) }, { "ad_counts", Math.Max(0, adCounts) },
            });
        }

        public void RecordPveStart(int levelId)
        {
            if (levelId <= 0 || activePveLevel == levelId) return;
            RecordPveExit();
            activePveLevel = levelId;
            pveExitReported = false;
            pveAdCount = 0; pveStartedAt = OnlineSeconds;
            attribution?.Track("LEVEL_ENTER", new Dictionary<string, object> { { "level_id", levelId } });
            Record(RotationTelemetryEventCatalog.PveStart, new Dictionary<string, object> { { "level_id", levelId } });
        }

        public void RecordPveEnd(int levelId, int currentPoints, int goalPoints, bool success, int revivesNumber)
        {
            if (levelId > 0 && activePveLevel == levelId)
            {
                var parameters = new Dictionary<string, object>
                { { "ad_cnt", pveAdCount }, { "duration", Math.Max(0, OnlineSeconds - pveStartedAt) } };
                if (success) parameters.Add("level_id", levelId);
                if (!pveExitReported) attribution?.Track(success ? "LEVEL_PASS" : "LEVEL_LOSE", parameters);
                activePveLevel = 0;
                Record(RotationTelemetryEventCatalog.PveEnd, new Dictionary<string, object>
                {
                { "level_id", levelId }, { "current_points", Math.Max(0, currentPoints) },
                { "goal_points", Math.Max(0, goalPoints) }, { "pve_result", success ? 1 : 0 },
                { "revives_number", Math.Max(0, revivesNumber) },
                });
            }
        }

        public void RecordUseItem(int itemId)
        {
            if (itemId > 0) Record(RotationTelemetryEventCatalog.UseItems, new Dictionary<string, object> { { "item_id", itemId } });
        }

        public void RecordAdvertisementPlay(int triggerId, int playResult)
        {
            if (triggerId > 0 && accountReady)
            {
                if (activePveLevel > 0 && playResult == 1) pveAdCount++;
                if (playResult == 1) attribution?.Track("AD_VIDEO_FINISH",
                    new Dictionary<string, object> { { "ad_placement_name", triggerId } });
            }
            if (triggerId > 0) Record(RotationTelemetryEventCatalog.AdvertisementPlay, new Dictionary<string, object>
            { { "trigger_id", triggerId }, { "play_result", playResult } });
        }

        public void RecordNewbieGuideStep(int guideId)
        {
            if (guideId > 0) Record(RotationTelemetryEventCatalog.NewbieGuideStep, new Dictionary<string, object> { { "guide_id", guideId } });
        }

        public void RecordAdClicked(int triggerId)
        {
            if (triggerId > 0) attribution?.Track("AD_CLICK", new Dictionary<string, object> { { "ad_placement_name", triggerId } });
        }
        public void RecordAdPlacementShown(int triggerId)
        {
            if (triggerId > 0) attribution?.Track("AD_PLACEMENT_SHOW", new Dictionary<string, object> { { "ad_placement_name", triggerId } });
        }
        public void RecordTutorialStarted() => attribution?.TutorialStarted();
        public void RecordTutorialFinished() => attribution?.TutorialFinished();
        public void RecordLoadFinished() => attribution?.LoadFinished();
        public void RecordPveExit()
        {
            if (activePveLevel <= 0 || pveExitReported) return;
            attribution?.Track("LEVEL_EXIT", new Dictionary<string, object>
            {
                { "level_id", activePveLevel }, { "ad_cnt", pveAdCount },
                { "duration", Math.Max(0, OnlineSeconds - pveStartedAt) }
            });
            pveExitReported = true;
        }

        public void SetApplicationPaused(bool paused)
        {
            bool changed = applicationPaused != paused;
            applicationPaused = paused;
            if (!disposed && context is IRotationTelemetryOnlineTime onlineTime)
            {
                try { onlineTime.SetApplicationPaused(paused); }
                catch (Exception e) { diagnostic("Telemetry pause time save failed: " + e.GetType().Name); }
            }
            if (changed) CheckpointSession(sessionBestPoints, sessionBestLevel, true);
        }

        public void Flush()
        {
            if (disposed) return;
            if (context is RotationTelemetryContextProvider provider && !string.IsNullOrEmpty(provider.PendingRoleCreationLogId))
                RecordRoleCreateSuccess(true);
            FlushSignupEvents();
            if (context is IRotationTelemetryOnlineTime onlineTime)
            {
                try { onlineTime.SaveOnlineTime(); }
                catch (Exception e) { diagnostic("Telemetry online time save failed: " + e.GetType().Name); }
            }
            attribution?.Flush();
            sink.Flush();
        }

        public void Dispose()
        {
            if (disposed) return;
            RecordRoleLogout(0, sessionBestPoints, sessionBestLevel);
            disposed = true;
            attribution?.Dispose();
            try { sink.Flush(); } catch (Exception e) { diagnostic("Telemetry flush failed: " + e.GetType().Name); }
            try { sink.ClearAccount(); } catch (Exception e) { diagnostic("Telemetry dispose failed: " + e.GetType().Name); }
            if (sink is IDisposable disposable) disposable.Dispose();
        }

        private void FlushSignupEvents()
        {
            if (!accountReady) return;
            for (int i = 0; i < pendingSignup.Count;)
            {
                var pending = pendingSignup[i];
                if (pending.AccountId == null) pending.AccountId = accountId;
                if (pending.AccountId == accountId && RecordSignupEvent(pending)) pendingSignup.RemoveAt(i);
                else i++;
            }
        }

        private bool RecordSignupEvent(PendingSignup pending)
        {
            if (!pending.Snapshot.HasValue)
            {
                if (!TryCreateEvent(RotationTelemetryEventCatalog.SignupTransform, new Dictionary<string, object>
                    { { "registration_step_id", pending.Id }, { "registration_step_name", pending.Name } },
                    out var value, pending.LogId, pending.EventTimeUtc)) return false;
                pending.Snapshot = value;
            }
            try { sink.Track(pending.Snapshot.Value); return true; }
            catch (Exception e) { diagnostic("Startup event retained for the original account: " + e.GetType().Name); return false; }
        }

        private static string RegistrationStepName(RotationRegistrationStep step)
        {
            switch (step)
            {
                case RotationRegistrationStep.GameStarted: return "启动游戏";
                case RotationRegistrationStep.ResourceLoaded: return "资源加载";
                case RotationRegistrationStep.Initialized: return "初始化";
                case RotationRegistrationStep.LoginPageEntered: return "进入登录页";
                case RotationRegistrationStep.TutorialEntered: return "进入引导";
                default: return ((int)step).ToString();
            }
        }

        private bool Record(RotationTelemetryEventDefinition definition, IReadOnlyDictionary<string, object> custom,
            DateTime? occurredAtUtc = null, string logId = null)
        {
            if (!TryCreateEvent(definition, custom, out var value, logId, occurredAtUtc)) return false;
            try { sink.Track(value); return true; }
            catch (Exception e) { diagnostic("Telemetry event failed: " + definition.EventName + " (" + e.GetType().Name + ")"); }
            return false;
        }

        private bool TryCreateEvent(RotationTelemetryEventDefinition definition, IReadOnlyDictionary<string, object> custom,
            out RotationTelemetryEventData value, string logId = null, DateTime? occurredAtUtc = null)
        {
            value = default;
            if (disposed) return false;
            if (custom != null) foreach (KeyValuePair<string, object> entry in custom)
                if (Reserved.Contains(entry.Key)) { diagnostic("Telemetry custom property overrides reserved field: " + entry.Key); return false; }
            if (!context.TryCreateProperties(out Dictionary<string, object> properties))
            {
                debugLog?.Message("skipped_no_account", definition.EventName);
                if (accountReady) diagnostic("Telemetry event requires an active account: " + definition.EventName);
                return false;
            }
            DateTime eventTimeUtc = occurredAtUtc ?? (DateTime)properties["td"];
            properties["td"] = DateTime.SpecifyKind(eventTimeUtc.ToUniversalTime().AddHours(8), DateTimeKind.Unspecified);
            properties.Add("event_type_id", definition.EventTypeId);
            properties.Add("event_type_name", definition.EventTypeName);
            properties.Add("event_id", definition.EventId);
            properties.Add("event_name", definition.EventName);
            properties.Add("log_id", logId ?? Guid.NewGuid().ToString("N"));
            if (custom != null) foreach (KeyValuePair<string, object> entry in custom) properties.Add(entry.Key, entry.Value);
            value = new RotationTelemetryEventData(definition.EventName, properties, eventTimeUtc);
            debugLog?.Event("created", value);
            return true;
        }

        private sealed class PendingSignup
        {
            public PendingSignup(int id, string name, DateTime eventTimeUtc, string logId)
            { Id = id; Name = name; EventTimeUtc = eventTimeUtc; LogId = logId; }
            public int Id { get; }
            public string Name { get; }
            public DateTime EventTimeUtc { get; }
            public string LogId { get; }
            public string AccountId;
            public RotationTelemetryEventData? Snapshot;
        }
    }
}
