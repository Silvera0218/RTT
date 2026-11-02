using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit;
using MiniGameKit.Backend;
using MiniGameKit.Core;
using MiniGameKit.UI;
using UnityEngine;
using UnityEngine.U2D;
using Rotation.Telemetry;

namespace Rotation
{
    public enum LoginFlowState { Initializing, WaitingForAccount, LoggingIn, PreparingMain, WaitingForRetry, Completed, Cancelled }

    public sealed class LoginFlowController : IDisposable
    {
        private const string LastAccountKey = "Rotation.1003.LastLoginAccount";
        private readonly IUIViewLoader loader;
        private readonly ILoadingOverlayService loading;
        private readonly IUISpriteAtlasService atlases;
        private readonly IBackendClient backend;
        private readonly Battle.RotationBattleFlow battles;
        private readonly RotationTelemetryService telemetry;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private readonly List<IAssetHandle<SpriteAtlas>> atlasHandles = new List<IAssetHandle<SpriteAtlas>>();
        private ILoadedUIViewHandle<LoginView> login;
        private ILoadedUIViewHandle<MainView> main;
        private bool running;
        private bool disposed;
        private readonly RotationResourceDiagnostics resources = new RotationResourceDiagnostics("LoginFlow");
        public LoginFlowState State { get; private set; }

        public LoginFlowController(IUIViewLoader loader, ILoadingOverlayService loading,
            IUISpriteAtlasService atlases, IBackendClient backend, Battle.RotationBattleFlow battles,
            RotationTelemetryService telemetry)
        {
            this.loader = loader; this.loading = loading; this.atlases = atlases; this.backend = backend; this.battles = battles;
            this.telemetry = telemetry ?? throw new ArgumentNullException(nameof(telemetry));
        }

        public async Task RunAsync(CancellationToken cancellationToken)
        {
            if (running || disposed) throw new InvalidOperationException("Login flow cannot be started twice.");
            running = true;
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token))
            {
                CancellationToken token = linked.Token;
                bool manual = RotationPlatform.Current == RotationPlatformKind.Manual;
                string account = PlayerPrefs.GetString(LastAccountKey, string.Empty);
                bool authenticated = false;
                bool askAccount = manual;
                try
                {
                    State = LoginFlowState.Initializing;
                    if (!manual) telemetry.RecordSignupTransform(RotationRegistrationStep.LoginPageEntered);
                    SpriteAtlas mainAtlas = null;
                    foreach (string atlas in new[] { "MainUI", "CommonUI" })
                    {
                        var handle = await resources.LoadOptionalAtlasAsync(atlases, atlas, token);
                        if (handle == null) continue;
                        atlasHandles.Add(handle);
                        if (atlas == "MainUI") mainAtlas = handle.Asset;
                    }
                    while (true)
                    {
                        token.ThrowIfCancellationRequested();
                        if (askAccount)
                        {
                            if (login == null) login = await loader.LoadAsync<LoginView>(RotationViews.Login, token);
                            login.View.gameObject.SetActive(true);
                            await loading.HideAfterPresentationAsync(token);
                            State = LoginFlowState.WaitingForAccount;
                            telemetry.RecordSignupTransform(RotationRegistrationStep.LoginPageEntered);
                            account = await login.View.WaitForAccountAsync(account, token);
                            askAccount = false;
                        }
                        try
                        {
                            await loading.ShowAsync(token);
                            if (login != null) login.View.gameObject.SetActive(false);
                            if (!authenticated)
                            {
                                State = LoginFlowState.LoggingIn;
                                loading.SetProgress(.65f, "正在登录");
                                // Resolve inside the recoverable operation so missing host APIs also show the retry dialog.
                                MiniGameKitSettings.Instance.apiBaseUrl = RotationPlatform.ResolveApiUrl();
                                MiniGameKitSettings.Instance.environmentName = MiniGameKitSettings.Instance.apiBaseUrl.Contains("api-test-") ? "test" : "production";
                                BackendSession session = await backend.LoginAsync(new BackendLoginRequest(RotationPlatform.AccountPlatform,
                                    manual ? account : null), token);
                                token.ThrowIfCancellationRequested();
                                if (session == null || !session.IsValid || session.GameId != 1003)
                                    throw new InvalidOperationException("服务器返回的登录会话无效。");
                                LocalAccountPrefs.SetAccount(session.AccountId);
                                if (manual) PlayerPrefs.SetString(LastAccountKey, account);
                                PlayerPrefs.Save();
                                authenticated = true;
                                string roleName = manual && !string.IsNullOrWhiteSpace(account) ? account : session.AccountId;
                                DateTime serverTime = session.Tm > 0
                                    ? DateTimeOffset.FromUnixTimeSeconds(session.Tm).UtcDateTime
                                    : DateTime.UtcNow;
                                bool firstAccount = telemetry.SetAccount(new RotationTelemetryAccountContext(
                                    session.AccountId, session.AccountId, roleName,
                                    manual ? "guest" : RotationPlatform.Current == RotationPlatformKind.Wechat ? "wechat" : "douyin",
                                    serverTime));
                                if (firstAccount) telemetry.RecordRoleCreateSuccess(true);
                                telemetry.RecordRoleLogin(session.IpAddress);
                            }
                            State = LoginFlowState.PreparingMain;
                            loading.SetProgress(.9f, "正在准备游戏");
                            main = await loader.LoadAsync<MainView>(RotationViews.Main, token);
                            token.ThrowIfCancellationRequested();
                            battles.BindMain(main.View, mainAtlas);
                            telemetry.RecordSignupTransform(RotationRegistrationStep.TutorialEntered);
                            await battles.EnterInitialTutorialAsync(token);
                            token.ThrowIfCancellationRequested();
                            login?.Dispose(); login = null;
                            loading.SetProgress(1f, "加载完成");
                            State = LoginFlowState.Completed;
                            return;
                        }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception error)
                        {
                            main?.Dispose(); main = null;
                            State = LoginFlowState.WaitingForRetry;
                            Debug.LogWarning("[Rotation.Login] " + error.Message);
                            bool retry = await loading.WaitForRetryAsync(authenticated ? "界面加载失败" : "登录失败",
                                (authenticated ? "界面资源准备失败，请重试。\n" : "连接失败，请稍后重试。\n") + error.Message,
                                manual && !authenticated, token);
                            askAccount = !retry;
                        }
                    }
                }
                catch (OperationCanceledException) { State = LoginFlowState.Cancelled; throw; }
                finally { running = false; }
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            lifetime.Cancel();
            battles.Dispose();
            login?.Dispose(); login = null;
            main?.Dispose(); main = null;
            foreach (var handle in atlasHandles) handle.Dispose();
            atlasHandles.Clear();
            lifetime.Dispose();
        }
    }
}
