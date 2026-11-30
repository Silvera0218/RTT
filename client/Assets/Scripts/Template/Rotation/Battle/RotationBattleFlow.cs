using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit;
using MiniGameKit.Core;
using MiniGameKit.Data;
using MiniGameKit.UI;
using MiniGameKit.Ads;
using Rotation.Levels;
using Rotation.Telemetry;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.U2D;

namespace Rotation.Battle
{
    /// <summary>Owns the battle page, resource leases and dialogs; the main page remains alive until entry succeeds.</summary>
    public sealed partial class RotationBattleFlow : IDisposable
    {
        private readonly IUIViewLoader loader;
        private readonly IUISpriteAtlasService atlases;
        private readonly ILoadingOverlayService loading;
        private readonly DataManager data;
        private readonly EventSystem eventSystem;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private static readonly string[] BattleAtlasNames = { "CommonUI", "Block", "BattleUI", "Float", "Item" };
        private readonly List<IAssetHandle<SpriteAtlas>> handles = new List<IAssetHandle<SpriteAtlas>>();
        private readonly IAssetHandle<SpriteAtlas>[] warmAtlases = new IAssetHandle<SpriteAtlas>[5];
        private ILoadedUIViewHandle<BattleView> warmBattle;
        private RotationAtlasSprites warmItemSprites;
        private CancellationTokenSource idleWarmupCts;
        private ILoadedUIViewHandle<BattleView> battle;
        private ILoadedUIViewHandle<PopupView> popup;
        private ILoadedUIViewHandle<PauseView> pause;
        private ILoadedUIViewHandle<SettleView> settle;
        private RotationFluidTransition fluidTransition;
        private readonly RotationSettingsService settings;
        private readonly RotationTelemetryService telemetry;
        private RotationItemCatalog items;
        private RotationAtlasSprites itemSprites;
        private CancellationTokenSource settlementRequest;
        private RotationBattleController controller;
        private Action completeLoading;
        private RotationBattleSaveService saves;
        private RotationBattleSaveService tutorialSaves;
        private RotationBattleRules rules;
        private RotationLevelDocument levels;
        private readonly HashSet<int> completedOnboardingGuides = new HashSet<int>();
        private string onboardingGuideKey;
        private MainView main;
        private bool entering, dialog, disposed, settingOpen, applicationPaused;
        private readonly RotationResourceDiagnostics resources = new RotationResourceDiagnostics("BattleFlow");
        public RotationBattleFlow(IUIViewLoader loader, IUISpriteAtlasService atlases, ILoadingOverlayService loading, DataManager data, EventSystem eventSystem, RotationSettingsService settings, RotationTelemetryService telemetry)
        { this.loader = loader; this.atlases = atlases; this.loading = loading; this.data = data; this.eventSystem = eventSystem; this.settings = settings ?? throw new ArgumentNullException(nameof(settings)); this.telemetry = telemetry ?? throw new ArgumentNullException(nameof(telemetry)); }
        internal Func<RotationBattleSaveService.CloudSlot[], bool, RotationBattleSaveService.CloudSlot[]> PrepareSaveMigration()
        {
            levels = data.GetContainer<RotationLevelConfigContainer>().CreateSnapshot();
            var onboardingAsset = Resources.Load<TextAsset>("Config/RotationOnboardingLevels");
            if (onboardingAsset == null) throw new InvalidOperationException("前五关配置资源缺失。");
            var firstLevels = RotationLevelJson.Parse(onboardingAsset.text);
            if (firstLevels.levels.Length != RotationBattleSimulation.OnboardingLevelCount)
                throw new FormatException("前五关配置数量不匹配。");
            levels.levels = firstLevels.levels.Concat(levels.levels.Skip(firstLevels.levels.Length)).ToArray();
            RotationLevelValidator.Validate(levels).ThrowIfInvalid();
            var preOnboardingAsset = Resources.Load<TextAsset>("Config/RotationLevelsBeforeOnboarding20261119");
            if (preOnboardingAsset == null) throw new InvalidOperationException("前五关历史迁移资源缺失。");
            var preOnboardingLevels = RotationLevelJson.Parse(preOnboardingAsset.text);
            var preSinglePhaseAsset = Resources.Load<TextAsset>("Config/RotationLevelsBeforeSinglePhase20261120");
            if (preSinglePhaseAsset == null) throw new InvalidOperationException("单阶段关卡历史迁移资源缺失。");
            var preSinglePhaseLevels = RotationLevelJson.Parse(preSinglePhaseAsset.text);
            var preShortOnboardingAsset = Resources.Load<TextAsset>("Config/RotationLevelsBeforeShortOnboarding20261120");
            if (preShortOnboardingAsset == null) throw new InvalidOperationException("教学关卡精简历史迁移资源缺失。");
            var preShortOnboardingLevels = RotationLevelJson.Parse(preShortOnboardingAsset.text);
            var preCrateMineFixAsset = Resources.Load<TextAsset>("Config/RotationLevelsBeforeCrateMineFix20261121");
            if (preCrateMineFixAsset == null) throw new InvalidOperationException("木箱与引爆雷布局修复迁移资源缺失。");
            var preCrateMineFixLevels = RotationLevelJson.Parse(preCrateMineFixAsset.text);
            var oldAfterHours = Resources.Load<TextAsset>("Config/RotationAfterHoursBeforeTuning");
            if (oldAfterHours == null) throw new FormatException("续篇调难前的配置缺失。");
            var originalAfterHours = RotationLevelJson.Parse(oldAfterHours.text);
            var oldSingle16To40 = Resources.Load<TextAsset>("Config/RotationBeforeMultiStage16To40");
            if (oldSingle16To40 == null) throw new FormatException("多阶段升级前的16～40关配置缺失。");
            var originalSingle16To40 = RotationLevelJson.Parse(oldSingle16To40.text);
            var oldMidgame1To15 = Resources.Load<TextAsset>("Config/RotationBeforeMidgameRedesign1To15");
            if (oldMidgame1To15 == null) throw new FormatException("前中期节奏改版前的1～15关配置缺失。");
            var originalMidgame1To15 = RotationLevelJson.Parse(oldMidgame1To15.text);
            var oldContour40 = Resources.Load<TextAsset>("Config/RotationBeforeContourRedesign40");
            if (oldContour40 == null) throw new FormatException("轮廓重绘前的40关配置缺失。");
            var preContourRedesign40 = RotationLevelJson.Parse(oldContour40.text);
            var oldMineTuning40 = Resources.Load<TextAsset>("Config/RotationBeforeMineTuning40");
            if (oldMineTuning40 == null) throw new FormatException("雷区调整前的40关配置缺失。");
            var preMineTuning40 = RotationLevelJson.Parse(oldMineTuning40.text);
            var constants = data.GetContainer<ConstCfgs>();
            items = new RotationItemCatalog(data.GetContainer<RotationItemConfigContainer>().GetDatas().Values,
                data.GetContainer<RotationSpecialBlockConfigContainer>().GetDatas().Values, key => constants.GetData(key)?.value);
            items.ValidateComplete();
            rules = new RotationBattleRules(key => constants.GetData(key)?.value ?? throw new FormatException("缺少玩法常量：" + key));
            // Keep the original signature names so a key-only rename preserves existing saves.
            string values = string.Join("\n", constants.GetDatas().Where(p => p.Key.StartsWith("rotation_battle_", StringComparison.Ordinal)
                && !p.Key.StartsWith("rotation_battle_revive_", StringComparison.Ordinal))
                .OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => "rotation.battle." + p.Key.Substring("rotation_battle_".Length) + "=" + p.Value.value));
            var historicalAsset = Resources.Load<TextAsset>("Config/RotationLevelsBefore20261118");
            if (historicalAsset == null) throw new InvalidOperationException("历史关卡迁移资源缺失，请检查客户端资源。");
            var previousLevels = RotationLevelJson.Parse(historicalAsset.text);
            var ordinary4Asset = Resources.Load<TextAsset>("Config/RotationLevelsOrdinary4");
            if (ordinary4Asset == null) throw new InvalidOperationException("v4 历史关卡迁移资源缺失，请检查客户端资源。");
            var ordinary4Levels = RotationLevelJson.Parse(ordinary4Asset.text);
            var ordinary5Asset = Resources.Load<TextAsset>("Config/RotationLevelsOrdinary5Cfab925");
            if (ordinary5Asset == null) throw new InvalidOperationException("cfab925 历史关卡迁移资源缺失，请检查客户端资源。");
            var ordinary5Levels = RotationLevelJson.Parse(ordinary5Asset.text);
            var earlyAsset = Resources.Load<TextAsset>("Config/RotationLevelsEarlyOrdinary1And3");
            if (earlyAsset == null) throw new InvalidOperationException("早期关卡迁移资源缺失。");
            var earlyLevels = RotationLevelJson.Parse(earlyAsset.text);
            var store = new PlayerPrefsStringStore();
            string accountKey = LocalAccountPrefs.AccountKey("Save");
            onboardingGuideKey = accountKey + ".Rotation.OnboardingGuide.";
            completedOnboardingGuides.Clear();
            saves = new RotationBattleSaveService(store, accountKey, levels, rules, values, items,
                previousLevels: previousLevels, ordinary4Levels: ordinary4Levels, ordinary5Levels: ordinary5Levels,
                preOnboardingLevels: preOnboardingLevels, preSinglePhaseLevels: preSinglePhaseLevels,
                preShortOnboardingLevels: preShortOnboardingLevels, preCrateMineFixLevels: preCrateMineFixLevels,
                originalAfterHours: originalAfterHours, originalSingle16To40: originalSingle16To40,
                originalMidgame1To15: originalMidgame1To15, preContourRedesign40: preContourRedesign40, preMineTuning40: preMineTuning40, earlyLegacyLevels: earlyLevels);
            tutorialSaves = saves.CreateTutorialService();
#if UNITY_EDITOR
            CacheDevelopmentMainline(values);
#endif
            return (slots, tutorial) => (tutorial ? tutorialSaves : saves).UpgradeSlots(slots);
        }
        public void BindMain(MainView main, SpriteAtlas mainAtlas)
        {
            if (saves == null) PrepareSaveMigration();
            CheckpointTelemetrySession();
            this.main = main;
            main.SetLevels(levels);
            main.Bind(Continue, Restart, mainAtlas, OpenSettings);
            main.BindProfile(LocalAccountPrefs.CurrentAccountName, telemetry.UpdateRoleName);
            RefreshMain();
            ScheduleIdleBattlePreload(1.05f);
            // Start network preparation before an ad button is clicked. The bridge
            // shares a cached video when the two placements use the same ad unit.
            if (RotationPlatform.Current == RotationPlatformKind.Wechat)
            {
                var adService = RewardedAdServiceFactory.Create(Resources.Load<RewardedAdSettings>("Config/RewardedAdSettings"), false);
                new RotationReviveAdAdapter(adService, true, RewardedAdPlacement.ExtraChance).Preload();
                new RotationReviveAdAdapter(adService, true, RewardedAdPlacement.Revive).Preload();
            }
#if UNITY_EDITOR
            DevelopmentActive = this;
#endif
        }
        private void RefreshMain()
        {
            var read = saves.Read(out var state);
            // Persist migration evidence before a later config update can invalidate the legacy run.
            if (read == RotationSaveReadResult.Valid && !saves.TutorialCompleted && !saves.MarkTutorialCompleted())
                Debug.LogError("[Rotation.Tutorial.Migrate] " + saves.LastError);
            if (!saves.TutorialCompleted && read != RotationSaveReadResult.Valid
                && tutorialSaves.Read(out var guide) == RotationSaveReadResult.Valid)
            { state = guide; read = RotationSaveReadResult.Valid; }
            main.SetLevels(levels);
            main.Render(new RotationMainProgress(read == RotationSaveReadResult.Valid ? state : null));
        }
        private void Continue() => Enter(false);
        private async void Restart()
        {
            if (disposed || entering || dialog || settingOpen || controller != null) return;
            var read = saves.Read(out var existing);
            bool hasExistingProgress = read == RotationSaveReadResult.Valid && new RotationMainProgress(existing).HasSavedRun;
            if (hasExistingProgress)
            {
                dialog = true;
                main?.SetBusy(true);
                bool confirmed = false;
                try
                {
                    confirmed = await Choice("开始新游戏？", "将清除当前关卡进度，从第 1 关重新开始失重挑战。", "确定重置", "取消", lifetime.Token);
                }
                catch (OperationCanceledException) { return; }
                finally
                {
                    dialog = false;
                    if (main != null && !disposed && !entering) main.SetBusy(false);
                }
                if (!confirmed || disposed || entering || dialog || settingOpen || controller != null) return;
            }
            Enter(true);
        }
        public Task EnterInitialTutorialAsync(CancellationToken token) => EnterInitialBattleAsync(token, false);

        internal async Task EnterInitialBattleAsync(CancellationToken token, bool directPlay)
        {
            token.ThrowIfCancellationRequested();
            if (disposed) throw new ObjectDisposedException(nameof(RotationBattleFlow));
            if (!directPlay && saves.TutorialCompleted) return;
            var read = saves.Read(out var state);
            bool tutorial = !saves.TutorialCompleted && read != RotationSaveReadResult.Valid;
            if (!directPlay && !tutorial) return;
            if (directPlay && read != RotationSaveReadResult.Empty && read != RotationSaveReadResult.Valid) return;
            if (tutorial) read = tutorialSaves.Read(out state);
            // Leave recovery and settlement decisions to the existing main screen.
            if (directPlay && read != RotationSaveReadResult.Empty
                && (read != RotationSaveReadResult.Valid || state.status != RotationRunStatus.Playing)) return;
            if (entering || controller != null) throw new InvalidOperationException("Initial battle entry is already running.");
            CancelIdleBattlePreload();
            entering = true; main.SetBusy(true); main.gameObject.SetActive(false);
            try
            {
                using (var request = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token))
                {
                    await LoadBattleAsync(read == RotationSaveReadResult.Valid ? state : null, tutorial, request.Token, false);
                }
            }
            catch { Leave(false); throw; }
            finally { entering = false; if (main != null && !disposed) main.SetBusy(false); }
        }
        private async void OpenSettings()
        {
            if (disposed || entering || settingOpen || controller != null) return;
            settingOpen = true; main.SetBusy(true);
            IAssetHandle<SpriteAtlas> atlas = null;
            ILoadedUIViewHandle<SettingView> page = null;
            RotationAtlasSprites sprites = null;
            try
            {
                var token = lifetime.Token;
                atlas = await atlases.LoadAsync("Setting", token);
                token.ThrowIfCancellationRequested();
                if (atlas?.Asset == null) throw new InvalidOperationException("Setting atlas is missing.");
                sprites = new RotationAtlasSprites(atlas.Asset, "Setting");
                page = await loader.LoadAsync<SettingView>(RotationViews.Setting, token);
                token.ThrowIfCancellationRequested();
                var draft = await page.View.WaitForSettingsAsync(settings.Current, sprites, token);
                token.ThrowIfCancellationRequested();
                if (draft != null) settings.Commit(draft);
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                Debug.LogError("[Rotation.Settings] " + error);
                if (!disposed) try { await Choice("设置失败", "设置未能应用，请重试。", "返回主页", null, lifetime.Token); }
                    catch (OperationCanceledException) { }
            }
            finally
            {
                page?.Dispose(); sprites?.Dispose(); atlas?.Dispose();
                settingOpen = false;
                if (main != null && !disposed) main.SetBusy(false);
            }
        }
        private void CancelIdleBattlePreload()
        {
            if (idleWarmupCts == null) return;
            try { idleWarmupCts.Cancel(); }
            catch (ObjectDisposedException) { }
            idleWarmupCts.Dispose();
            idleWarmupCts = null;
        }

        private void DisposeIdleWarmup()
        {
            CancelIdleBattlePreload();
            if (warmBattle != null)
            {
                warmBattle.View?.Effects?.StopSession();
                warmBattle.Dispose();
                warmBattle = null;
            }
            warmItemSprites?.Dispose();
            warmItemSprites = null;
            for (int i = 0; i < warmAtlases.Length; i++)
            {
                warmAtlases[i]?.Dispose();
                warmAtlases[i] = null;
            }
        }

        private async void ScheduleIdleBattlePreload(float delaySeconds)
        {
            if (disposed || entering || controller != null) return;
            CancelIdleBattlePreload();
            var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            idleWarmupCts = cts;
            var token = cts.Token;

            async Task WaitForMainIdleAsync()
            {
                while (main != null && main.isActiveAndEnabled && main.BeadStage != null && !main.BeadStage.IsIdleSettled)
                {
                    token.ThrowIfCancellationRequested();
                    if (entering || controller != null || disposed) return;
                    await Task.Yield();
                }
            }

            try
            {
                float waitUntil = Time.realtimeSinceStartup + Mathf.Max(0f, delaySeconds);
                while (Time.realtimeSinceStartup < waitUntil)
                {
                    token.ThrowIfCancellationRequested();
                    await Task.Yield();
                }
                await WaitForMainIdleAsync();

                // Step 1: Load 5 battle atlases 1-per-frame only while MainView is completely settled
                for (int i = 0; i < BattleAtlasNames.Length; i++)
                {
                    token.ThrowIfCancellationRequested();
                    if (entering || controller != null || disposed) return;
                    if (warmAtlases[i] != null) continue;
                    await WaitForMainIdleAsync();
                    if (entering || controller != null || disposed) return;
                    var loadedAtlas = await resources.LoadRequiredAtlasAsync(atlases, BattleAtlasNames[i], token);
                    if (token.IsCancellationRequested || entering || controller != null || disposed)
                    {
                        loadedAtlas.Dispose();
                        return;
                    }
                    warmAtlases[i] = loadedAtlas;
                    await Task.Yield();
                }

                if (warmItemSprites == null && warmAtlases[BattleAtlasNames.Length - 1]?.Asset != null)
                {
                    warmItemSprites = new RotationAtlasSprites(warmAtlases[BattleAtlasNames.Length - 1].Asset, "Item");
                    await Task.Yield();
                }

                // Step 2: Build static DeadlockGlow LUT once per app lifetime
                await WaitForMainIdleAsync();
                token.ThrowIfCancellationRequested();
                RotationDeadlockGlowGraphic.EnsureLutWarm();
                await Task.Yield();

                // Step 3: Instantiate BattleView silently while inactive (0 draw calls, 0 Canvas rebuilds!)
                if (warmBattle == null)
                {
                    await WaitForMainIdleAsync();
                    token.ThrowIfCancellationRequested();
                    if (entering || controller != null || disposed) return;
                    var loaded = await loader.LoadAsync<BattleView>(RotationViews.Battle, token);
                    if (token.IsCancellationRequested || entering || controller != null || disposed)
                    {
                        loaded.Dispose();
                        return;
                    }
                    loaded.View.SetSeamlessRevealHidden(true);
                    loaded.View.gameObject.SetActive(false);
                    warmBattle = loaded;
                    await Task.Yield();
                }

                // Step 4: Pre-start Spine effect pool & cache HUD entrance slots while inactive
                if (warmBattle != null && warmBattle.View != null)
                {
                    await WaitForMainIdleAsync();
                    token.ThrowIfCancellationRequested();
                    warmBattle.View.PrewarmStaticVisuals();
                    if (!warmBattle.View.Effects.IsSessionStarted)
                    {
                        warmBattle.View.Effects.StartSession();
                        await Task.Yield();
                    }

                    // Step 5: Warm at most 16 cells per idle frame; check interaction/cancellation before allocation.
                    while (warmBattle != null && warmBattle.View != null)
                    {
                        await WaitForMainIdleAsync();
                        token.ThrowIfCancellationRequested();
                        if (entering || controller != null || disposed) return;
                        if (warmBattle == null || warmBattle.View == null
                            || !warmBattle.View.WarmSharedCellPoolStep(220, 16)) break;
                        await Task.Yield();
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                Debug.LogWarning("[Rotation.Battle.Warmup] " + error.Message);
            }
            finally
            {
                if (ReferenceEquals(idleWarmupCts, cts))
                {
                    idleWarmupCts = null;
                    cts.Dispose();
                }
            }
        }

        private async void Enter(bool restartRun)
        {
            if (disposed || entering || settingOpen || controller != null) return;
            CancelIdleBattlePreload();
            entering = true; main.SetBusy(true);
            try
            {
                var token = lifetime.Token;
                var read = saves.Read(out var state);
                // A valid pre-guide run is an existing player's progress. Continue it without forcing level zero.
                bool tutorial = !saves.TutorialCompleted && read != RotationSaveReadResult.Valid;
                if (tutorial && !restartRun) read = tutorialSaves.Read(out state);
                if (!restartRun && (read == RotationSaveReadResult.Damaged || read == RotationSaveReadResult.Incompatible))
                {
                    bool restart = await Choice("本地续局", read == RotationSaveReadResult.Incompatible ? "关卡或玩法配置已更新，原续局无法继续。是否重新开始？" : "本地续局数据损坏，是否重新开始？",
                        "重新开始", "返回主页", token);
                    if (!restart) return;
                    state = null; restartRun = true;
                }
                if (restartRun)
                {
                    // Hall "New Game" always starts a fresh formal run at level 1.
                    // Leave the previous save intact until the normal entry commit.
                    state = null;
                    tutorial = false;
                }
                else if (!new RotationMainProgress(state).HasProgress)
                { RefreshMain(); return; }
                int targetLevelIndex = state != null ? state.levelIndex : 0;
                bool canSeamless = !disposed && !tutorial && main != null && main.isActiveAndEnabled
                    && main.BeadStage != null && !main.BeadStage.ReducedMotion;
                bool seamlessSameLevel = canSeamless && !restartRun && main.ViewedLevelIndex == targetLevelIndex;
                bool attemptSeamless = canSeamless;
                if (attemptSeamless) main.BeginSeamlessBattleTransition();

                while (true)
                {
                    try { await LoadBattleAsync(state, tutorial, token, hideLoading: true, seamlessFromMain: attemptSeamless, seamlessSameLevel: seamlessSameLevel); break; }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception error)
                    {
                        attemptSeamless = false;
                        main?.BeadStage?.CancelBattleAnticipationVisuals();
                        Leave(false);
                        Debug.LogException(error);
                        await loading.WaitForRetryAsync("战斗加载失败", "游戏资源准备失败，请重试。", false, token);
                    }
                }
            }
            catch (OperationCanceledException) { Leave(); }
            catch (Exception error)
            {
                Leave(); Debug.LogError("[Rotation.Battle.Enter] " + error);
                if (!disposed) try { await Choice("无法进入战斗", error.Message, "返回主页", null, lifetime.Token); }
                    catch (OperationCanceledException) { }
            }
            finally { entering = false; if (main != null) main.SetBusy(false); }
        }
        private async Task LoadBattleAsync(
            RotationRunState state,
            bool tutorial,
            CancellationToken token,
            bool hideLoading = true,
            bool seamlessFromMain = false,
            bool seamlessSameLevel = false)
        {
            const float SeamlessLoadingFallbackSeconds = 0.65f;
            float loadStartedAt = Time.realtimeSinceStartup;
            bool loadingShown = !seamlessFromMain;
            if (loadingShown) await loading.ShowAsync(token);

            // Initial tutorial occupies the final part of startup; normal battle entry owns a fresh range.
            float startProgress = hideLoading ? 0f : .8f;
            void Report(float value, string message)
            {
                if (loadingShown) loading.SetProgress(startProgress + (.98f - startProgress) * value, message);
            }
            async Task EnsureFallbackLoadingIfSlowAsync(float value, string message)
            {
                if (!loadingShown && (Time.realtimeSinceStartup - loadStartedAt) >= SeamlessLoadingFallbackSeconds)
                {
                    loadingShown = true;
                    await loading.ShowAsync(token);
                }
                Report(value, message);
            }

            // Let frame 0 of MainView's scatter draw immediately (<16ms) before any synchronous bind work!
            if (seamlessFromMain) await Task.Yield();
            token.ThrowIfCancellationRequested();

            Report(0, "正在准备战斗");
            string[] atlasNames = BattleAtlasNames;
            var loadedAtlases = new IAssetHandle<SpriteAtlas>[atlasNames.Length];
            int completed = 0;
            for (int i = 0; i < atlasNames.Length; i++)
            {
                if (warmAtlases[i] != null)
                {
                    loadedAtlases[i] = warmAtlases[i];
                    warmAtlases[i] = null;
                    completed++;
                }
            }

            if (completed < atlasNames.Length)
            {
                using (var request = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    int next = 0;
                    Exception failure = null;
                    async Task LoadNextAsync()
                    {
                        try
                        {
                            while (true)
                            {
                                int index = -1;
                                while (next < atlasNames.Length)
                                {
                                    int candidate = next++;
                                    if (loadedAtlases[candidate] == null) { index = candidate; break; }
                                }
                                if (index < 0) break;
                                request.Token.ThrowIfCancellationRequested();
                                loadedAtlases[index] = await resources.LoadRequiredAtlasAsync(atlases, atlasNames[index], request.Token);
                                request.Token.ThrowIfCancellationRequested();
                                Report(.65f * ++completed / atlasNames.Length, "正在加载战斗资源");
                                if (seamlessFromMain) await Task.Yield();
                            }
                        }
                        catch (Exception error)
                        {
                            if (failure == null) failure = error;
                            request.Cancel();
                        }
                    }
                    try
                    {
                        await Task.WhenAll(LoadNextAsync(), LoadNextAsync());
                        token.ThrowIfCancellationRequested();
                        if (failure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
                    }
                    catch
                    {
                        foreach (var handle in loadedAtlases) handle?.Dispose();
                        throw;
                    }
                }
            }

            for (int i = 0; i < loadedAtlases.Length; i++)
            {
                handles.Add(loadedAtlases[i]);
                loadedAtlases[i] = null;
            }
            if (warmItemSprites != null)
            {
                itemSprites = warmItemSprites;
                warmItemSprites = null;
            }
            else
            {
                itemSprites = new RotationAtlasSprites(handles[handles.Count - 1].Asset, "Item");
            }

            await EnsureFallbackLoadingIfSlowAsync(.7f, "正在准备战斗界面");
            bool adoptedWarmBattle = warmBattle != null;
            if (adoptedWarmBattle)
            {
                battle = warmBattle;
                warmBattle = null;
                if (!battle.View.gameObject.activeSelf) battle.View.gameObject.SetActive(true);
            }
            else
            {
                battle = await LoadingOperation.RunAsync("BattleView", () => loader.LoadAsync<BattleView>(RotationViews.Battle, token));
                token.ThrowIfCancellationRequested();
                if (seamlessFromMain)
                {
                    battle.View.SetSeamlessRevealHidden(true);
                    await Task.Yield();
                }
            }

            bool doSeamlessHandoff = seamlessFromMain && !loadingShown && main != null && main.BeadStage != null;
            if (doSeamlessHandoff)
            {
                battle.View.SetSeamlessRevealHidden(true);
                battle.View.PrepareSeamlessEntry(skipOutlineReveal: seamlessSameLevel);
            }
            else
            {
                battle.View.SetSeamlessRevealHidden(false);
            }

            battle.View.ItemSprites = itemSprites;
            if (!battle.View.Effects.IsSessionStarted)
            {
                battle.View.Effects.StartSession();
                if (seamlessFromMain) await Task.Yield();
            }
            using (var measurement = LoadingOperation.Measure("BattleInitialize"))
            { Start(state, tutorial, waitForPresentation: true); measurement.Complete(); }

            if (doSeamlessHandoff)
            {
                Vector2 axisCentroid = main.BeadStage.StageAxisCentroid;
                if (battle.View.TryGetSeamlessBoardAnchor(axisCentroid.x, axisCentroid.y, out Vector3 worldPivot, out float worldCellSize))
                {
                    main.BeadStage.SetSeamlessBattleTarget(worldPivot, worldCellSize);
                }

                // Deactivate BattleView while MainView finishes scattering so Unity NEVER double-batches both UI trees!
                if (!main.BeadStage.IsEnterBattleScatterComplete)
                {
                    battle.View.gameObject.SetActive(false);
                    await main.BeadStage.WaitForEnterBattleScatterAsync(token);
                }

                // Disable MainView BEFORE activating BattleView so both trees are never active on the Canvas together!
                if (main != null)
                {
                    main.gameObject.SetActive(false);
                    main.BeadStage?.CancelBattleAnticipationVisuals();
                }
                if (!battle.View.gameObject.activeSelf) battle.View.gameObject.SetActive(true);
                battle.View.SetSeamlessRevealHidden(false);
                battle.View.PlaySeamlessHudEntrance();
                CompleteLoading();
                return;
            }

            Report(1, "正在准备画面");
            main.gameObject.SetActive(false);
            main.BeadStage?.CancelBattleAnticipationVisuals();
            if (hideLoading)
            {
                if (loadingShown) await loading.HideAfterPresentationAsync(token);
                CompleteLoading();
            }
        }

        public void CompleteLoading()
        {
            var completion = completeLoading; completeLoading = null;
            completion?.Invoke();
            controller?.SetLoading(false);
        }
        public void AbortLoading() => Leave(false);
        private void Start(RotationRunState state, bool tutorial = false, bool waitForPresentation = false)
        {
            controller?.Dispose(); controller = null;
            var model = state != null ? new RotationBattleSimulation(levels, rules, state, items)
                : tutorial ? RotationBattleSimulation.CreateTutorial(levels, rules, items)
                : new RotationBattleSimulation(levels, rules, unchecked((uint)DateTime.UtcNow.Ticks), items);
            var adSettings = Resources.Load<RewardedAdSettings>("Config/RewardedAdSettings");
            var itemAds = new RotationReviveAdAdapter(RewardedAdServiceFactory.Create(adSettings, false),
                RotationPlatform.Current == RotationPlatformKind.Wechat, RewardedAdPlacement.ExtraChance);
            itemAds.Preload();
            controller = new RotationBattleController(battle.View, eventSystem, model, rules, model.IsTutorial ? tutorialSaves : saves,
                settings.Current.layout, itemAds, ChooseItemAdRetryAsync, prepareForLoading: true);
            if (state == null) RotationAudioService.Play(RotationSound.Phase);
            controller.PauseRequested += OnPauseRequested; controller.Settled += OnSettled;
            controller.TutorialCompleted += OnTutorialCompleted;
            controller.ItemUsed += OnItemUsed;
            controller.AdvertisementPlayed += OnAdvertisementPlayed;
            controller.AdvertisementRequested += telemetry.RecordAdClicked;
            controller.AdvertisementPlacementShown += telemetry.RecordAdPlacementShown;
            controller.TutorialStepCompleted += OnTutorialStepCompleted;
            controller.OnboardingStepCompleted += OnOnboardingStepCompleted;
            controller.LevelAdvanced += OnLevelAdvanced;
            // Commit entry only after presentation succeeds. A failed first frame must not count
            // another challenge or overwrite a save when the player presses retry.
            completeLoading = () =>
            {
                if (!model.IsTutorial)
                {
                    int totalChallenge = state == null ? saves.BeginChallenge() : saves.TotalChallenges;
                    if (totalChallenge <= 0) totalChallenge = saves.BeginChallenge();
                    telemetry.RecordChallengeStart(totalChallenge, 0, saves.BestLevel);
                    if (model.Status == RotationRunStatus.Playing) telemetry.RecordPveStart(PveLevelId(model.Snapshot.levelIndex + 1));
                }
                else
                {
                    telemetry.RecordSignupTransform(RotationRegistrationStep.TutorialEntered);
                    telemetry.RecordTutorialStarted();
                }
                controller.Save();
            };
            controller.SetApplicationPaused(applicationPaused);
            // Tutorial exit and settlement restart reuse the prepared view. They have no Loading
            // completion callback; only LoadBattleAsync keeps entry locked until presentation.
            if (!waitForPresentation) CompleteLoading();
        }

        private async Task<bool> ChooseItemAdRetryAsync(CancellationToken token)
        {
            if (disposed || dialog || controller == null) return false;
            var owner = controller;
            dialog = true;
            try
            {
                bool retry = await Choice("使用失败", string.Empty, "免广告重试", "稍后重试", token);
                token.ThrowIfCancellationRequested();
                return !disposed && controller == owner && retry;
            }
            finally { dialog = false; }
        }
        private void OnItemUsed(int itemId) => telemetry.RecordUseItem(itemId);
        private void OnAdvertisementPlayed(int triggerId, int playResult) => telemetry.RecordAdvertisementPlay(triggerId, playResult);
        private void OnTutorialStepCompleted(RotationTutorialStep completedStep)
        {
            // 埋点表 2001/newbie_guide_step：101=旋转引导完成，102=填充引导完成。
            switch (completedStep)
            {
                case RotationTutorialStep.Rotate: telemetry.RecordNewbieGuideStep(101); break;
                case RotationTutorialStep.Fill: telemetry.RecordNewbieGuideStep(102); break;
            }
        }
        private void OnOnboardingStepCompleted(int guideId)
        {
            // 103: rotate a piece, 104: turn the board, 105–107: use the three debut tools.
            if (completedOnboardingGuides.Contains(guideId)) return;
            try
            {
                var store = new PlayerPrefsStringStore();
                string key = onboardingGuideKey + guideId;
                if (store.GetString(key) == "done") { completedOnboardingGuides.Add(guideId); return; }
                // Rejected events must not consume the persisted completion marker.
                if (!telemetry.TryRecordNewbieGuideStep(guideId)) return;
                store.SetString(key, "done");
                store.Save();
                completedOnboardingGuides.Add(guideId);
            }
            catch (Exception error) { Debug.LogWarning("[Rotation.Onboarding.Telemetry] " + error.GetType().Name); }
        }
        private int PveLevelId(int levelNumber)
            => levelNumber <= RotationBattleSimulation.OnboardingLevelCount
                ? 20 + levelNumber : levelNumber; // 21–25 are reserved for the five replacement levels.
        private void OnLevelAdvanced(int levelId) => telemetry.RecordPveStart(PveLevelId(levelId));
        private RotationFluidTransition EnsureFluidTransition()
        {
            if (disposed || battle?.View == null) return null;
            if (fluidTransition != null) return fluidTransition;
            var uiRoot = battle.View.GetComponentInParent<UIRoot>();
            Transform mount = uiRoot != null ? uiRoot.GetLayer(UILayer.Toast) : battle.View.transform.parent;
            if (mount == null) mount = battle.View.transform;
            fluidTransition = RotationFluidTransition.Create(mount);
            return fluidTransition;
        }
        private async Task AdvanceLevelWithTransitionAsync(
            RotationBattleController owner,
            RectTransform originTarget,
            TMP_FontAsset font,
            Action closeSettlement,
            CancellationToken token)
        {
            var transition = EnsureFluidTransition();
            if (transition == null)
            {
                closeSettlement?.Invoke();
                if (!disposed && controller == owner) owner.AdvanceLevel();
                return;
            }
            int nextStageIndex = owner.Snapshot.levelIndex + 1;
            await transition.PlayAsync(nextStageIndex, originTarget, font, () =>
            {
                closeSettlement?.Invoke();
                if (!disposed && controller == owner) owner.AdvanceLevel(pauseAfterAdvance: true);
            }, token);
            if (!disposed && controller == owner) owner.Resume();
        }
        private async void OnTutorialCompleted()
        {
            if (disposed || entering || dialog || controller == null || !controller.CanCompleteTutorial) return;
            var owner = controller; dialog = true;
            try
            {
                owner.Pause(false);
                var first = new RotationBattleSimulation(levels, rules, unchecked((uint)DateTime.UtcNow.Ticks), items).Snapshot;
                // Persist the destination before recording completion; tutorial runs never overwrite ordinary progress before clearing.
                if (!saves.Save(first) || !saves.MarkTutorialCompleted())
                    throw new InvalidOperationException("引导进度未能保存，请重试。" + saves.LastError);
                telemetry.RecordTutorialFinished();
                var transition = EnsureFluidTransition();
                if (transition != null)
                {
                    await transition.PlayAsync(first.levelIndex, null, battle?.View?.UIFont, () =>
                    {
                        if (disposed || controller != owner) return;
                        Start(first);
                        RotationAudioService.Play(RotationSound.Phase);
                        controller?.Pause(false);
                    }, lifetime.Token);
                    if (!disposed && controller != null && controller != owner)
                        controller.Resume();
                }
                else
                {
                    Start(first);
                    RotationAudioService.Play(RotationSound.Phase);
                }
            }
            catch (Exception error)
            {
                Debug.LogError("[Rotation.Tutorial.Exit] " + error);
                if (!disposed)
                    try { await Choice("无法开始第1关", error.Message, "返回引导", null, lifetime.Token); }
                    catch (OperationCanceledException) { }
                if (!disposed && controller == owner)
                {
                    battle.View.ShowTutorialCompletionRetry(); owner.Resume();
                }
                else if (!disposed) Leave();
            }
            finally { dialog = false; }
        }
        private async void OnPauseRequested() => await ShowDialog(false);
        private async void OnSettled() => await ShowDialog(true);
        private async Task ShowDialog(bool settlement)
        {
            if (disposed || dialog || controller == null || controller.IsTutorial) return;
            var dialogOwner = controller;
            dialog = true;
            try
            {
                controller.Pause(false); var state = controller.Snapshot; var token = lifetime.Token;
                // Record a confirmed win before loading or awaiting the settlement UI.
                // RecordPveEnd consumes the active level, so later button actions are deduplicated.
                if (state.status == RotationRunStatus.LevelComplete || state.status == RotationRunStatus.Won)
                    RecordPveEnd(dialogOwner);
                if (!settlement && (state.status == RotationRunStatus.Playing || controller.HasPendingMotion))
                {
                    await ShowPause(dialogOwner, token);
                    return;
                }
                var owner = controller;
                while (!disposed && owner == controller)
                {
                    var action = await ShowSettlement(owner, token);
                    if (disposed || owner != controller) return;
                    if (action == SettleAction.Restart)
                    {
                        // End the old attempt before beginning the same level again; the run counter is unchanged.
                        var failed = owner.Snapshot;
                        if (!owner.TryRetryCurrentLevel(out string error))
                        { await Choice("保存失败", error, "返回结算", null, token); continue; }
                        telemetry.RecordPveEnd(PveLevelId(failed.levelIndex + 1), 0, 0, false, failed.levelRevives);
                        telemetry.RecordPveStart(PveLevelId(failed.levelIndex + 1));
                        owner.Resume(); return;
                    }
                    if (action != SettleAction.Revive && action != SettleAction.NextLevel) RecordPveEnd(owner);
                    if (action == SettleAction.ReturnHall) Leave();
                    else if (action == SettleAction.Revive) controller.Resume();
                    return;
                }
            }
            catch (OperationCanceledException) { if (!disposed && controller == dialogOwner) Leave(); }
            catch (Exception error) { Debug.LogError("[Rotation.Battle.Dialog] " + error); Leave(); }
            finally { dialog = false; }
        }
        private async Task ShowPause(RotationBattleController owner, CancellationToken token)
        {
            IAssetHandle<SpriteAtlas> atlas = null;
            ILoadedUIViewHandle<PauseView> page = null;
            var action = PauseAction.Close;
            try
            {
                atlas = await resources.LoadOptionalAtlasAsync(atlases, "PauseUI", token);
                page = await loader.LoadAsync<PauseView>(RotationViews.Pause, token);
                token.ThrowIfCancellationRequested();
                if (disposed || controller != owner) throw new OperationCanceledException();
                pause = page;
                page.View.BindDemo(levels, rules, items, owner.Snapshot.levelIndex, itemSprites, battle.View.Presentation);
                action = await page.View.WaitForActionAsync(token);
            }
            catch (OperationCanceledException) { token.ThrowIfCancellationRequested(); }
            catch (Exception error) { Debug.LogError("[Rotation.Pause] " + error); }
            finally
            {
                if (pause == page) pause = null;
                // The handle owns Unbind; an externally released handle has already cleared View.
                page?.Dispose(); atlas?.Dispose();
            }
            // Closing or failing to load a pause page must preserve the current battle.
            if (disposed || controller != owner) return;
            if (action == PauseAction.ReturnHall) Leave(); else owner.Resume();
        }
        private async Task<SettleAction> ShowSettlement(RotationBattleController owner, CancellationToken token)
        {
            IAssetHandle<SpriteAtlas> atlas = null;
            ILoadedUIViewHandle<SettleView> lease = null;
            try
            {
                // Only resource/binding failures fall back; gameplay/ad errors never become a reward.
                try
                {
                    atlas = await resources.LoadOptionalAtlasAsync(atlases, "SettleUI", token);
                    lease = await loader.LoadAsync<SettleView>(RotationViews.Settle, token);
                    lease.View.ValidateBindings();
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception error)
                {
                    lease?.Dispose(); lease = null; atlas?.Dispose(); atlas = null;
                    Debug.LogError("[Rotation.Settlement.Load] " + error);
                    var fallbackAction = await FallbackSettlement(owner, token);
                    if (fallbackAction == SettleAction.NextLevel)
                    {
                        RecordPveEnd(owner);
                        await AdvanceLevelWithTransitionAsync(owner, null, battle?.View?.UIFont, null, token);
                    }
                    return fallbackAction;
                }
                settle = lease;
                var view = lease.View; var display = owner.SettlementData;
                SettleAction action;
                using (var request = CancellationTokenSource.CreateLinkedTokenSource(token, view.ClosedToken))
                {
                    settlementRequest = request;
                    view.Effects.Bind(battle.View.Effects.Service); view.Render(display);
                    if (!display.Success) telemetry.RecordAdPlacementShown(RotationTelemetryAdTriggerIds.Revive);
                    var ads = new RotationReviveAdAdapter(RewardedAdServiceFactory.Create(view.AdSettings, false),
                        RotationPlatform.Current == RotationPlatformKind.Wechat);
                    // The credit belongs to this failure settlement and survives a declined save retry.
                    var reviveRetry = new RotationItemAdRetry();
                    if (!display.Success) ads.Preload();
                    while (true)
                    {
                        action = await view.WaitForActionAsync(request.Token);
                        if (action != SettleAction.Revive) break;
                        bool revived = false;
                        try
                        {
                            await reviveRetry.RunAsync("revive", async adToken =>
                            {
                                try { telemetry.RecordAdClicked(RotationTelemetryAdTriggerIds.Revive); }
                                catch (Exception error) { Debug.LogWarning("[Rotation.Revive.Telemetry] " + error); }
                                var result = await ads.ShowAsync(adToken);
                                adToken.ThrowIfCancellationRequested();
                                if (disposed || controller != owner || settle != lease) throw new OperationCanceledException();
                                if (result == RewardedAdResult.Completed) owner.CountAdvertisement();
                                // Tracking failures must not discard an already earned reward.
                                try { telemetry.RecordAdvertisementPlay(RotationTelemetryAdTriggerIds.Revive, ToPlayResult(result)); }
                                catch (Exception error) { Debug.LogWarning("[Rotation.Revive.Telemetry] " + error); }
                                if (result != RewardedAdResult.Completed) Debug.LogWarning("[Rotation.Revive] Reward not granted: " + result);
                                return result == RewardedAdResult.Completed;
                            }, view.WaitForForegroundAsync,
                            () => !disposed && controller == owner && settle == lease && owner.Snapshot.status == RotationRunStatus.Lost,
                            owner.TrySaveRevive,
                            () => { revived = true; owner.PresentRevive(); },
                            retryToken => Choice("复活保存失败", "进度暂未保存，仍停留在失败结算。本次广告资格已保留，重试无需再看广告。",
                                "重试保存", "返回结算", retryToken), request.Token);
                        }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception error) { Debug.LogError("[Rotation.Revive] " + error); }
                        // A presentation error cannot consume the reward twice or leave the old failure page active.
                        if (revived) return SettleAction.Revive;
                        view.SetBusy(false);
                    }
                }
                settlementRequest = null;
                if (action == SettleAction.NextLevel)
                {
                    RecordPveEnd(owner);
                    var origin = view.NextLevelButtonRect;
                    var font = view.UIFont != null ? view.UIFont : battle?.View?.UIFont;
                    await AdvanceLevelWithTransitionAsync(owner, origin, font, () =>
                    {
                        if (settle == lease) settle = null;
                        var closingLease = lease; lease = null;
                        var closingAtlas = atlas; atlas = null;
                        closingLease?.Dispose();
                        closingAtlas?.Dispose();
                    }, token);
                }
                return action;
            }
            finally
            {
                settlementRequest = null;
                if (settle == lease) settle = null;
                lease?.Dispose(); atlas?.Dispose();
            }
        }
        private async Task<SettleAction> FallbackSettlement(RotationBattleController owner, CancellationToken token)
        {
            var info = owner.SettlementData;
            string message = info.Success ? "本关完成" : info.Reason;
            if (info.Success && !info.CanAdvance)
            { await Choice("本轮完成", message, "返回大厅", null, token); return SettleAction.ReturnHall; }
            bool proceed = await Choice(info.Success ? "本关完成" : "本轮结束", message,
                info.CanAdvance ? "下一关" : "重新开始本关", "返回大厅", token);
            return !proceed ? SettleAction.ReturnHall : info.CanAdvance ? SettleAction.NextLevel : SettleAction.Restart;
        }
        private async Task<bool> Choice(string title, string message, string primary, string secondary, CancellationToken token)
        {
            using (var lease = await loader.LoadAsync<PopupView>(RotationViews.Popup, token))
            {
                popup = lease;
                try { return await lease.View.WaitForChoiceAsync(title, message, primary, secondary, token); }
                finally { if (popup == lease) popup = null; }
            }
        }
        public void SetApplicationPaused(bool paused)
        {
            applicationPaused = paused; controller?.SetApplicationPaused(paused);
        }
        public void RecordTelemetryLogout()
        {
            telemetry.RecordRoleLogout(0, saves?.BestTotalScore ?? 0, saves?.BestLevel ?? 0);
        }
        public void CheckpointTelemetrySession()
            => telemetry.CheckpointSession(saves?.BestTotalScore ?? 0, saves?.BestLevel ?? 0);
        public void Save() { if (completeLoading == null) controller?.Save(); }
        private void Leave(bool revealMain = true)
        {
            bool entryCompleted = completeLoading == null;
            completeLoading = null;
            var request = settlementRequest; settlementRequest = null;
            var page = settle; settle = null;
            var pausePage = pause; pause = null;
            var owner = controller; controller = null;
            if (entryCompleted && owner != null && !owner.IsTutorial)
            {
                var state = owner.Snapshot;
                RecordPveEnd(owner);
                telemetry.RecordChallengeEnd(0, state.levelIndex + 1, owner.AdCounts,
                    0, saves.BestLevel);
            }
            request?.Cancel(); pausePage?.Dispose(); page?.Dispose(); owner?.Dispose();
            if (fluidTransition != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(fluidTransition.gameObject);
                else UnityEngine.Object.DestroyImmediate(fluidTransition.gameObject);
                fluidTransition = null;
            }
            bool recycleWarm = revealMain && !disposed && battle != null && battle.View != null
                && handles.Count == BattleAtlasNames.Length && itemSprites != null;
            if (recycleWarm)
            {
                // Keep BattleView + 5 atlases + cell pool warm across rounds so returning to MainView
                // NEVER triggers destroy/re-instantiate hitches during the bead convergence animation!
                battle.View.SetSeamlessRevealHidden(true);
                battle.View.gameObject.SetActive(false);
                if (warmBattle != null && !ReferenceEquals(warmBattle, battle))
                {
                    warmBattle.View?.Effects?.StopSession();
                    warmBattle.Dispose();
                }
                warmBattle = battle;
                battle = null;

                if (warmItemSprites != null && !ReferenceEquals(warmItemSprites, itemSprites))
                    warmItemSprites.Dispose();
                warmItemSprites = itemSprites;
                itemSprites = null;

                for (int i = 0; i < BattleAtlasNames.Length; i++)
                {
                    if (warmAtlases[i] != null && !ReferenceEquals(warmAtlases[i], handles[i]))
                        warmAtlases[i].Dispose();
                    warmAtlases[i] = handles[i];
                }
                handles.Clear();
            }
            else
            {
                if (battle != null) battle.View.Effects.StopSession();
                battle?.Dispose(); battle = null;
                itemSprites?.Dispose(); itemSprites = null;
                foreach (var handle in handles) handle.Dispose(); handles.Clear();
            }
            if (revealMain) loading.Hide();
            if (revealMain && main != null && !disposed)
            {
                RefreshMain();
                main.gameObject.SetActive(true);
                main.PlayReturnFromBattleEntrance();
                if (!recycleWarm) ScheduleIdleBattlePreload(1.25f);
            }
        }

        private void RecordPveEnd(RotationBattleController owner)
        {
            if (owner == null || owner.IsTutorial) return;
            var state = owner.Snapshot;
            if (state.status != RotationRunStatus.Lost && state.status != RotationRunStatus.LevelComplete
                && state.status != RotationRunStatus.Won) telemetry.RecordPveExit();
            telemetry.RecordPveEnd(PveLevelId(state.levelIndex + 1), 0, 0,
                state.status == RotationRunStatus.LevelComplete || state.status == RotationRunStatus.Won,
                owner.RevivesNumber);
        }

        private static int ToPlayResult(RewardedAdResult result)
        {
            switch (result)
            {
                case RewardedAdResult.Completed: return 1;
                case RewardedAdResult.Skipped: return 0;
                default: return 2;
            }
        }
        public void Dispose()
        {
            if (disposed) return;
#if UNITY_EDITOR
            if (DevelopmentActive == this) DevelopmentActive = null;
#endif
            disposed = true; lifetime.Cancel(); DisposeIdleWarmup(); popup?.Dispose(); popup = null;
            Leave(); main?.Unbind(); main = null; lifetime.Dispose();
        }
    }
}
