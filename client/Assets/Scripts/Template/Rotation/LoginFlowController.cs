using LocalPrefs = MiniGameKit.Core.PersistentPlayerPrefs;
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
    public enum LoginFlowState { Initializing, WaitingForAccount, LoggingIn, PreparingMain, WaitingForRetry, Completed, Cancelled, LoadingCloud }

    public sealed class LoginFlowController : IDisposable
    {
        private const string LastAccountKey = "Rotation.1003.LastLoginAccount";
        private readonly IUIViewLoader loader;
        private readonly ILoadingOverlayService loading;
        private readonly IUISpriteAtlasService atlases;
        private readonly IBackendClient backend;
        private readonly Battle.RotationBattleFlow battles;
        private readonly RotationTelemetryService telemetry;
        private readonly RotationBackendPresence presence;
        private readonly RotationCloudSave cloud;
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
            RotationTelemetryService telemetry, RotationBackendPresence presence = null, RotationCloudSave cloud = null)
        {
            this.loader = loader; this.loading = loading; this.atlases = atlases; this.backend = backend; this.battles = battles;
            this.telemetry = telemetry ?? throw new ArgumentNullException(nameof(telemetry));
            this.presence = presence;
            this.cloud = cloud;
        }

        public async Task RunAsync(CancellationToken cancellationToken)
        {
            if (running || disposed) throw new InvalidOperationException("Login flow cannot be started twice.");
            running = true;
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token))
            {
                CancellationToken token = linked.Token;
                bool manual = RotationPlatform.Current == RotationPlatformKind.Manual;
                string account = LocalPrefs.GetString(LastAccountKey, string.Empty);
                bool authenticated = false;
                string loginIpAddress = null;
                bool askAccount = manual;
                try
                {
                    State = LoginFlowState.Initializing;
                    if (!manual) telemetry.RecordSignupTransform(RotationRegistrationStep.LoginPageEntered);
                    SpriteAtlas mainAtlas = null;
                    while (true)
                    {
                        token.ThrowIfCancellationRequested();
                        try
                        {
                            await loading.ShowAsync(token);
                            if (login != null) login.View.gameObject.SetActive(false);
                            if (mainAtlas == null)
                            {
                                State = LoginFlowState.Initializing;
                                loading.SetProgress(.55f, "正在准备界面资源");
                                try
                                {
                                    foreach (string atlas in new[] { "MainUI", "CommonUI", "Block" })
                                        atlasHandles.Add(await resources.LoadRequiredAtlasAsync(atlases, atlas, token));
                                    mainAtlas = atlasHandles[0].Asset;
                                }
                                catch
                                {
                                    foreach (var handle in atlasHandles) handle.Dispose();
                                    atlasHandles.Clear();
                                    throw;
                                }
                            }
                            if (askAccount)
                            {
                                if (login == null) login = await loader.LoadAsync<LoginView>(RotationViews.Login, token);
                                login.View.gameObject.SetActive(true);
                                await loading.HideAfterPresentationAsync(token);
                                State = LoginFlowState.WaitingForAccount;
                                telemetry.RecordSignupTransform(RotationRegistrationStep.LoginPageEntered);
                                account = await login.View.WaitForAccountAsync(account, token);
                                askAccount = false;
                                await loading.ShowAsync(token);
                                login.View.gameObject.SetActive(false);
                            }
                            if (!authenticated)
                            {
                                State = LoginFlowState.LoggingIn;
                                loading.SetProgress(.65f, "正在登录");
                                // Resolve inside the recoverable operation so missing host APIs also show the retry dialog.
                                MiniGameKitSettings.Instance.apiBaseUrl = RotationPlatform.ResolveApiUrl();
                                MiniGameKitSettings.Instance.environmentName = MiniGameKitSettings.Instance.apiBaseUrl.Contains("api-test-") ? "test" : "production";
                                string sdkUserId = await telemetry.GetLoginSdkUserIdAsync(token);
                                token.ThrowIfCancellationRequested();
                                BackendSession session = await LoadingOperation.RunAsync("Login", () => backend.LoginAsync(
                                    new BackendLoginRequest(RotationPlatform.AccountPlatform, manual ? account : null, sdkUserId), token));
                                token.ThrowIfCancellationRequested();
                                if (session == null || !session.IsValid || session.GameId != 1003)
                                    throw new InvalidOperationException("服务器返回的登录会话无效。");
                                LocalAccountPrefs.SetAccount(session.AccountId);
                                if (cloud != null)
                                {
                                    State = LoginFlowState.LoadingCloud;
                                    loading.SetProgress(.7f, "正在同步游戏进度");
                                    cloud.ConfigureMigration(battles.PrepareSaveMigration());
                                    await cloud.InitializeAsync(session.AccountId, LocalAccountPrefs.AccountKey("Save"),
                                        RotationPlayerProfile.Key(session.AccountId), token);
                                }
                                token.ThrowIfCancellationRequested();
                                if (manual) LocalPrefs.SetString(LastAccountKey, account);
                                LocalPrefs.Save();
                                loginIpAddress = session.IpAddress;
                                string roleName = manual && !string.IsNullOrWhiteSpace(account) ? account
                                    : RotationPlayerProfile.Load(session.AccountId).DisplayName;
                                DateTime serverTime = session.Tm > 0
                                    ? DateTimeOffset.FromUnixTimeSeconds(session.Tm).UtcDateTime
                                    : DateTime.UtcNow;
                                bool firstAccount = telemetry.SetAccount(RotationTelemetryAccountContext.FromGameAccount(
                                    session.AccountId, roleName,
                                    manual ? "guest" : RotationPlatform.Current == RotationPlatformKind.Wechat ? "wechat" : "douyin",
                                    serverTime));
                                if (firstAccount) telemetry.RecordRoleCreateSuccess(true);
                                // A failed local/profile/telemetry binding must be retried too,
                                // otherwise the next attempt enters gameplay without an account context.
                                authenticated = true;
                            }
                            State = LoginFlowState.PreparingMain;
                            loading.SetProgress(.75f, "正在准备游戏");
                            main = await LoadingOperation.RunAsync("MainView", () => loader.LoadAsync<MainView>(RotationViews.Main, token));
                            token.ThrowIfCancellationRequested();
                            main.View.SetBlockAtlas(atlasHandles.Count > 2 ? atlasHandles[2].Asset : null);
                            battles.BindMain(main.View, mainAtlas);
                            main.View.SetBusy(true);
                            await battles.EnterInitialBattleAsync(token, RotationPlatform.IsWechatDirectPlay(allowLaunchSceneFallback: true));
                            token.ThrowIfCancellationRequested();
                            login?.Dispose(); login = null;
                            loading.SetProgress(.98f, "正在准备画面");
                            await loading.HideAfterPresentationAsync(token);
                            token.ThrowIfCancellationRequested();
                            telemetry.RecordLoadFinished();
                            battles.CompleteLoading();
                            main.View.SetBusy(false);
                            State = LoginFlowState.Completed;
                            telemetry.RecordRoleLogin(loginIpAddress);
                            presence?.Start();
                            return;
                        }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception error)
                        {
                            battles.AbortLoading();
                            main?.Dispose(); main = null;
                            bool loginFailed = State == LoginFlowState.LoggingIn;
                            bool cloudFailed = State == LoginFlowState.LoadingCloud;
                            bool storageFailed = error is System.IO.IOException;
                            State = LoginFlowState.WaitingForRetry;
                            Debug.LogWarning("[Rotation.Login] " + error.Message);
                            bool retry = await loading.WaitForRetryAsync(storageFailed ? "本地数据读取或保存失败" : cloudFailed ? "云存档同步失败" : loginFailed ? "登录失败" : "界面加载失败",
                                storageFailed ? "本地存储暂不可用，请稍后重试。" : cloudFailed ? "账号已登录，但游戏进度同步失败，原有数据已保留。请重试；若持续失败，请联系开发人员检查存档。" : loginFailed ? "连接失败，请稍后重试。" : "界面资源准备失败，请重试。",
                                manual && !authenticated && mainAtlas != null, token);
                            askAccount = askAccount || !retry;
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
            presence?.Dispose();
            battles.Dispose();
            login?.Dispose(); login = null;
            main?.Dispose(); main = null;
            foreach (var handle in atlasHandles) handle.Dispose();
            atlasHandles.Clear();
            lifetime.Dispose();
        }
    }
}
