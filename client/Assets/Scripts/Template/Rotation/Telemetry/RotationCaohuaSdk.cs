using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using UnityEngine;
using LocalPrefs = MiniGameKit.Core.PersistentPlayerPrefs;
#if UNITY_WEBGL && ROTATION_WECHAT && !UNITY_EDITOR
using CH;
#endif

namespace Rotation.Telemetry
{
    /// <summary>Attribution session using the same CHGameManager wrapper as beetle.</summary>
    public sealed class RotationCaohuaSdk : IDisposable
    {
        private readonly RotationTelemetryGatewaySettings settings;
        private readonly Action<string> diagnostic;
        private Task<bool> startup;
        private Task tail = Task.CompletedTask;
        private int generation, pending;
        private bool disposed, stopped, roleReady, hasAccount;
        private string accountKey;
        private RotationTelemetryAccountContext roleAccount;
        public string UserId { get; private set; }
        private bool tutorialStarted, tutorialFinished, loaded;
        private RotationTelemetryPendingStore eventStore;
        private bool eventDrainQueued;
        private bool CanUseSdk
        {
            get
            {
#if UNITY_WEBGL && ROTATION_WECHAT && !UNITY_EDITOR
                return settings != null && settings.SdkEnabled;
#else
                return false;
#endif
            }
        }

        public RotationCaohuaSdk(RotationTelemetryGatewaySettings settings, Action<string> diagnostic)
        { this.settings = settings; this.diagnostic = diagnostic; }

        public Task<bool> StartAsync()
        {
            if (startup != null) return startup;
#if UNITY_WEBGL && ROTATION_WECHAT && !UNITY_EDITOR
            startup = StartCoreAsync();
#else
            startup = Task.FromResult(false);
#endif
            return startup;
        }

        public async Task<string> GetUserIdAsync() => await StartAsync() && !disposed ? UserId : null;

        private async Task<bool> StartCoreAsync()
        {
            if (disposed || settings == null || !settings.SdkEnabled) return false;
            if (!settings.TryValidateSdk(out string error)) { diagnostic(error); return false; }
            try
            {
                // Match beetle: Tencent first, then vendor CHGameManager.Init/Login.
                var init = new Dictionary<string, object>
                {
                    { "appID", settings.CaohuaAppId }, { "wechatID", settings.CaohuaWechatId },
                    { "appKey", settings.CaohuaAppKey }, { "offerID", settings.WechatOfferId },
                    { "gv", Application.version }, { "user_action_set_id", settings.TencentUserActionSetId },
                    { "secret_key", settings.TencentSecretKey }
                };
                await CallWithRetryAsync("Init", init);
                Reply login = await CallWithRetryAsync("Login", null);
                if (string.IsNullOrWhiteSpace(login.ui) || string.IsNullOrWhiteSpace(login.t))
                    throw new InvalidOperationException("SDK login callback is missing ui/t.");
                await CallAsync("Track", new Dictionary<string, object> { { "type", "START_APP" } });
                UserId = login.ui.Trim();
                diagnostic("[Caohua] SDK login succeeded; START_APP invoked. Verify ingestion in the dashboard.");
                return true;
            }
            catch (Exception failure) { stopped = true; Report("Init/Login", failure); return false; }
        }

        public void SetAccount(RotationTelemetryAccountContext account)
        {
            if (disposed) return;
            string key = account.PlayerId + "\n" + account.RoleCpId + "\n" + account.RoleName;
            if (hasAccount && accountKey == key) return;
            ClearAccount();
            hasAccount = true; accountKey = key;
            roleAccount = account;
            OpenEventStore();
            int current = generation;
            Queue(async () =>
            {
                Reply reply = await CallWithRetryAsync("EnterGame", new Dictionary<string, object>
                {
                    { "cr", account.RoleCpId }, { "rn", account.RoleName },
                    { "ps", settings.ServerId.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                    { "pn", settings.ServerName }, { "rl", settings.SdkRoleLevel }, { "vl", settings.SdkVipLevel }
                }, current);
                if (string.IsNullOrWhiteSpace(reply.ri) || string.IsNullOrWhiteSpace(reply.si))
                    throw new InvalidOperationException("SDK role callback is missing ri/si.");
                if (generation == current) roleReady = true;
            }, current);
            ScheduleEventDrain();
            ListenForShares();
        }

        private bool OpenEventStore()
        {
            if (eventStore != null) return true;
            if (disposed || !hasAccount || !CanUseSdk) return false;
            try
            {
                string storageKey = "Rotation.Telemetry.SdkEvents.v1." + RotationTelemetryPayloadBuilder.CreateLifeId(
                    roleAccount.PlayerId.Length + ":" + roleAccount.PlayerId + roleAccount.RoleCpId + ":" + settings.CaohuaWechatId,
                    settings.CaohuaAppId, "sdk-events");
                eventStore = new RotationTelemetryPendingStore(LocalPrefs.GetString(storageKey, string.Empty), json =>
                { LocalPrefs.SetString(storageKey, json); LocalPrefs.Save(); });
                return true;
            }
            catch (Exception error) { Report("Event storage retained for retry", error); return false; }
        }

        public void ClearAccount()
        {
            StopListeningForShares();
            generation++; roleReady = hasAccount = false; accountKey = null;
            tutorialStarted = tutorialFinished = loaded = false;
            eventStore = null; eventDrainQueued = false;
        }

        public void UpdateRoleName(string name)
        {
            if (disposed || !hasAccount || string.IsNullOrWhiteSpace(name)) return;
            var account = roleAccount;
            roleAccount = new RotationTelemetryAccountContext(account.PlayerId, account.RoleCpId, name,
                account.LoginMethod, account.ServerTimeUtc);
            accountKey = account.PlayerId + "\n" + account.RoleCpId + "\n" + name;
            Queue(async () =>
            {
                if (!roleReady) return;
                await CallWithRetryAsync("UpdateRole", new Dictionary<string, object>
                {
                    { "cr", account.RoleCpId }, { "rn", name },
                    { "ps", settings.ServerId.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                    { "pn", settings.ServerName }, { "rl", settings.SdkRoleLevel }, { "vl", settings.SdkVipLevel }
                }, generation);
            }, generation);
        }

        public void TutorialStarted() { if (!hasAccount || tutorialStarted) return; tutorialStarted = true; Track("TUTORIAL_START"); }
        public void TutorialFinished() { if (!hasAccount || tutorialFinished) return; tutorialFinished = true; Track("TUTORIAL_FINISH"); }
        public void LoadFinished() { if (!hasAccount || loaded) return; loaded = true; Track("LOAD_FINISH"); }

        // Menu callbacks report a share request, never delivery, conversion or a reward.
        public void ShareRequested(bool timeline) => Track("SHARE", new Dictionary<string, object>
        {
            { "target", timeline ? "TIME_LINE" : "APP_MESSAGE" }
        });

        private void ListenForShares()
        {
#if UNITY_WEBGL && ROTATION_WECHAT && !UNITY_EDITOR
            if (disposed || stopped || settings == null || !settings.SdkEnabled) return;
            shareOwner = this;
            try
            {
                if (RotationCaohuaListenShares(ShareCallback) != 3)
                    diagnostic("[Caohua] Some WeChat share listeners are unavailable.");
            }
            catch (Exception error) { Report("Share listeners", error); }
#endif
        }

        private void StopListeningForShares()
        {
#if UNITY_WEBGL && ROTATION_WECHAT && !UNITY_EDITOR
            if (shareOwner != this) return;
            shareOwner = null;
            try { RotationCaohuaUnlistenShares(); }
            catch (Exception error) { Report("Share cleanup", error); }
#endif
        }

        public void Track(string type, Dictionary<string, object> parameters = null)
        {
            if (!OpenEventStore()) return;
            try
            {
                eventStore.Enqueue(new RotationTelemetryEventData(type,
                    parameters ?? new Dictionary<string, object>(), DateTime.UtcNow), false);
                ScheduleEventDrain();
            }
            catch (Exception error) { Report("Event persistence", error); }
        }

        private void ScheduleEventDrain()
        {
            if (disposed || stopped || !CanUseSdk || pending >= 128 || eventDrainQueued || eventStore == null || eventStore.Count == 0) return;
            eventDrainQueued = true;
            int current = generation;
            var store = eventStore;
            Queue(async () =>
            {
                try
                {
                    int batch = 0;
                    while (!disposed && !stopped && current == generation && roleReady && store.Count > 0)
                    {
                        var value = store.Head.ToEvent();
                        var payload = new Dictionary<string, object> { { "type", value.EventName } };
                        if (value.Properties.Count > 0) payload.Add("params", value.Properties);
                        await CallAsync("Track", payload);
                        // trackByTX has no ingestion receipt. This confirms invocation only.
                        store.RemoveHead();
                        if (++batch % 8 == 0) await Task.Yield();
                    }
                }
                finally { if (current == generation) eventDrainQueued = false; }
            }, current);
        }

        public void Flush() { if (OpenEventStore()) ScheduleEventDrain(); }

        private void Queue(Func<Task> operation, int current)
        {
            if (disposed || stopped || !CanUseSdk) return;
            if (pending >= 128) { diagnostic("[Caohua] Pending event limit reached; event skipped."); return; }
            pending++;
            tail = RunAsync(tail, operation, current);
        }

        private async Task RunAsync(Task previous, Func<Task> operation, int current)
        {
            try
            {
                await previous;
                if (disposed || current != generation || !await StartAsync() || stopped) return;
                if (disposed || current != generation) return;
                await operation();
            }
            catch (Exception error) { Report("Role/Event", error); }
            finally { pending--; }
        }

        [Serializable] private sealed class Reply
        {
            public int code;
            public string ui, t, ri, si;
        }

        private sealed class CallbackFailure : Exception
        {
            public readonly int Code;
            public CallbackFailure(int code) { Code = code; }
        }

        private async Task<Reply> CallWithRetryAsync(string operation, Dictionary<string, object> payload, int accountGeneration = -1)
        {
            int attempts = 0;
            while (!disposed && !stopped && (accountGeneration < 0 || accountGeneration == generation))
            {
                try { return await CallAsync(operation, payload); }
                catch (CallbackFailure failure)
                {
                    // A completed failure callback has released the vendor slot. A timeout
                    // has not, and deliberately never enters this retry path.
                    int delay = Math.Min(120, 30 * (1 << Math.Min(2, attempts++)));
                    diagnostic("[Caohua] " + operation + " rejected; code=" + failure.Code + "; retrySeconds=" + delay);
                    double deadline = Time.realtimeSinceStartupAsDouble + delay;
                    while (!disposed && !stopped && (accountGeneration < 0 || accountGeneration == generation)
                        && Time.realtimeSinceStartupAsDouble < deadline) await Task.Yield();
                }
            }
            throw new OperationCanceledException();
        }

        private async Task<Reply> CallAsync(string operation, Dictionary<string, object> payload)
        {
#if UNITY_WEBGL && ROTATION_WECHAT && !UNITY_EDITOR
            if (disposed || stopped) throw new OperationCanceledException();
            if (operation == "Track")
            {
                var parameters = new Dictionary<string, object> { { "type", payload["type"] } };
                if (payload.TryGetValue("params", out object custom))
                    parameters.Add("params", CHGameManager.ConvertJson((Dictionary<string, object>)custom));
                CHGameManager.CommonFunctionSync("trackByTX", CHGameManager.ConvertJson(parameters));
                // Vendor API has no ingestion callback. This acknowledges invocation only.
                return new Reply { code = 200 };
            }
            var completion = new TaskCompletionSource<CHResult>();
            CHGameManager.Callback callback = result => completion.TrySetResult(result);
            switch (operation)
            {
                case "Init":
                    if (RotationCaohuaBootstrapReady() != 1)
                        throw new InvalidOperationException("SDK bootstrap unavailable.");
                    string appId = RotationCaohuaGetWechatAppId();
                    if (string.IsNullOrWhiteSpace(appId))
                        throw new InvalidOperationException("WeChat AppID unavailable.");
                    CHGameManager.CommonFunctionSync("initTXSDK", CHGameManager.ConvertJson(new Dictionary<string, object>
                    {
                        { "user_action_set_id", payload["user_action_set_id"] },
                        { "secret_key", payload["secret_key"] }, { "appid", appId }
                    }));
                    if (RotationCaohuaTencentReady() != 1)
                        throw new InvalidOperationException("Tencent SDK initialization failed.");
                    CHGameManager.Init(payload, callback);
                    break;
                case "Login": CHGameManager.Login(callback); break;
                case "EnterGame": CHGameManager.EnterGame(payload, callback); break;
                case "UpdateRole": CHGameManager.UpdateRole(payload, callback); break;
                default: throw new InvalidOperationException("Unsupported SDK operation.");
            }
            double deadline = Time.realtimeSinceStartupAsDouble + 15;
            while (!disposed && !completion.Task.IsCompleted && Time.realtimeSinceStartupAsDouble < deadline)
                await Task.Yield();
            if (disposed) throw new OperationCanceledException();
            if (!completion.Task.IsCompleted)
            {
                // Vendor methods have one callback slot per operation; never retry after timeout.
                stopped = true;
                throw new TimeoutException("SDK " + operation + " timed out.");
            }
            CHResult reply = await completion.Task;
            if (reply == null || reply.code != 200)
                throw new CallbackFailure(reply?.code ?? -1);
            return new Reply { code = reply.code, ui = reply.getStr("ui"), t = reply.getStr("t"),
                ri = reply.getStr("ri"), si = reply.getStr("si") };
#else
            await Task.CompletedTask;
            throw new PlatformNotSupportedException();
#endif
        }

        private void Report(string operation, Exception error)
        {
            if (disposed) return;
            // Vendor exceptions can contain response data; never log their message or raw replies.
            diagnostic("[Caohua] " + operation + ": " + error.GetType().Name
                + (error is TimeoutException ? " (SDK callback timeout)" : string.Empty));
        }

        public void Dispose() { disposed = true; ClearAccount(); }

#if UNITY_WEBGL && ROTATION_WECHAT && !UNITY_EDITOR
        private delegate void ShareRequestedCallback(int target);
        private static readonly ShareRequestedCallback ShareCallback = OnShareRequested;
        private static RotationCaohuaSdk shareOwner;
        [AOT.MonoPInvokeCallback(typeof(ShareRequestedCallback))]
        private static void OnShareRequested(int target)
        {
            if (target != 1 && target != 2) return;
            var owner = shareOwner;
            if (owner == null) return;
            try { owner.ShareRequested(target == 2); }
            catch (Exception error) { owner.Report("Share", error); }
        }
        [DllImport("__Internal")] private static extern int RotationCaohuaListenShares(ShareRequestedCallback callback);
        [DllImport("__Internal")] private static extern void RotationCaohuaUnlistenShares();
        [DllImport("__Internal")] private static extern int RotationCaohuaBootstrapReady();
        [DllImport("__Internal")] private static extern string RotationCaohuaGetWechatAppId();
        [DllImport("__Internal")] private static extern int RotationCaohuaTencentReady();
#endif
    }
}
