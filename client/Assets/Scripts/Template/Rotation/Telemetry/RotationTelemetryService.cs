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
        private readonly List<PendingSignup> pendingSignup = new List<PendingSignup>();
        private readonly HashSet<int> signupSteps = new HashSet<int>();
        private string roleId = string.Empty;
        private string roleName = string.Empty;
        private bool accountReady;
        private bool challengeActive;
        private int challengeCount;
        private int activePveLevel;
        private double accountSessionStart;
        private bool disposed;

        public RotationTelemetryService(IRotationTelemetrySink sink, IRotationTelemetryContextProvider context, Action<string> diagnostic)
        {
            this.sink = sink ?? throw new ArgumentNullException(nameof(sink));
            this.context = context ?? throw new ArgumentNullException(nameof(context));
            this.diagnostic = diagnostic ?? throw new ArgumentNullException(nameof(diagnostic));
        }

        public bool SetAccount(RotationTelemetryAccountContext account)
        {
            if (disposed) return false;
            bool first = context.SetAccount(account);
            roleId = account.RoleCpId;
            roleName = account.RoleName;
            accountSessionStart = Time.realtimeSinceStartupAsDouble;
            accountReady = true;
            try { sink.SetAccount(account.PlayerId); } catch (Exception e) { diagnostic("Telemetry account binding failed: " + e.GetType().Name); }
            for (int i = 0; i < pendingSignup.Count; i++) RecordSignupEvent(pendingSignup[i]);
            pendingSignup.Clear();
            return first;
        }

        public void ClearAccount()
        {
            if (disposed) return;
            accountReady = false; roleId = string.Empty; roleName = string.Empty; challengeActive = false; activePveLevel = 0; accountSessionStart = 0;
            context.ClearAccount();
            try { sink.ClearAccount(); } catch (Exception e) { diagnostic("Telemetry account clearing failed: " + e.GetType().Name); }
        }

        public void RecordSignupTransform(RotationRegistrationStep step)
        {
            if (disposed || !signupSteps.Add((int)step)) return;
            var pending = new PendingSignup((int)step, RegistrationStepName(step));
            if (accountReady) RecordSignupEvent(pending); else pendingSignup.Add(pending);
        }

        public void RecordRoleCreateSuccess(bool isFirstAccount)
        {
            Record(RotationTelemetryEventCatalog.RoleCreateSuccess, new Dictionary<string, object> { { "is_first_account", isFirstAccount } });
        }

        public void RecordRoleLogin(string ipAddress = null)
        {
            if (string.IsNullOrWhiteSpace(ipAddress))
            {
                diagnostic("Role login requires ip_address from the login server.");
                return;
            }
            Record(RotationTelemetryEventCatalog.RoleLogin, new Dictionary<string, object>
            {
                { "ip_address", ipAddress.Trim() },
            });
        }

        public void RecordRoleLogout(int onlineDurationSeconds, int bestPoints, int bestLevel)
        {
            if (onlineDurationSeconds <= 0 && accountSessionStart > 0)
                onlineDurationSeconds = Math.Max(0, (int)Math.Round(Time.realtimeSinceStartupAsDouble - accountSessionStart));
            Record(RotationTelemetryEventCatalog.RoleLogout, new Dictionary<string, object>
            {
                { "online_duration", Math.Max(0, onlineDurationSeconds) },
                { "best_points", Math.Max(0, bestPoints) },
                { "best_level", Math.Max(0, bestLevel) },
            });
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
            activePveLevel = levelId;
            Record(RotationTelemetryEventCatalog.PveStart, new Dictionary<string, object> { { "level_id", levelId } });
        }

        public void RecordPveEnd(int levelId, int currentPoints, int goalPoints, bool success, int revivesNumber)
        {
            if (levelId > 0 && activePveLevel == levelId)
            {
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
            if (triggerId > 0) Record(RotationTelemetryEventCatalog.AdvertisementPlay, new Dictionary<string, object>
            { { "trigger_id", triggerId }, { "play_result", playResult } });
        }

        public void RecordNewbieGuideStep(int guideId)
        {
            if (guideId > 0) Record(RotationTelemetryEventCatalog.NewbieGuideStep, new Dictionary<string, object> { { "guide_id", guideId } });
        }

        public void Flush() { if (!disposed) sink.Flush(); }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try { sink.Flush(); } catch (Exception e) { diagnostic("Telemetry flush failed: " + e.GetType().Name); }
            try { sink.ClearAccount(); } catch (Exception e) { diagnostic("Telemetry dispose failed: " + e.GetType().Name); }
            if (sink is IDisposable disposable) disposable.Dispose();
        }

        private void RecordSignupEvent(PendingSignup pending)
        {
            Record(RotationTelemetryEventCatalog.SignupTransform, new Dictionary<string, object>
            { { "registration_step_id", pending.Id }, { "registration_step_name", pending.Name } });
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

        private void Record(RotationTelemetryEventDefinition definition, IReadOnlyDictionary<string, object> custom)
        {
            if (disposed) return;
            if (custom != null) foreach (KeyValuePair<string, object> entry in custom)
                if (Reserved.Contains(entry.Key)) { diagnostic("Telemetry custom property overrides reserved field: " + entry.Key); return; }
            if (!context.TryCreateProperties(out Dictionary<string, object> properties))
            {
                if (accountReady) diagnostic("Telemetry event requires an active account: " + definition.EventName);
                return;
            }
            DateTime eventTimeUtc = (DateTime)properties["td"];
            properties["td"] = DateTime.SpecifyKind(eventTimeUtc.ToUniversalTime().AddHours(8), DateTimeKind.Unspecified);
            properties.Add("event_type_id", definition.EventTypeId);
            properties.Add("event_type_name", definition.EventTypeName);
            properties.Add("event_id", definition.EventId);
            properties.Add("event_name", definition.EventName);
            properties.Add("log_id", Guid.NewGuid().ToString("N"));
            if (custom != null) foreach (KeyValuePair<string, object> entry in custom) properties.Add(entry.Key, entry.Value);
            try { sink.Track(new RotationTelemetryEventData(definition.EventName, properties, eventTimeUtc)); }
            catch (Exception e) { diagnostic("Telemetry event failed: " + definition.EventName + " (" + e.GetType().Name + ")"); }
        }

        private readonly struct PendingSignup
        {
            public PendingSignup(int id, string name) { Id = id; Name = name; }
            public int Id { get; }
            public string Name { get; }
        }
    }
}
