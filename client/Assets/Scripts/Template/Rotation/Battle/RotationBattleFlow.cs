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
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.U2D;

namespace Rotation.Battle
{
    /// <summary>Owns the battle page, resource leases and dialogs; the main page remains alive until entry succeeds.</summary>
    public sealed class RotationBattleFlow : IDisposable
    {
        private readonly IUIViewLoader loader;
        private readonly IUISpriteAtlasService atlases;
        private readonly ILoadingOverlayService loading;
        private readonly DataManager data;
        private readonly EventSystem eventSystem;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private readonly List<IAssetHandle<SpriteAtlas>> handles = new List<IAssetHandle<SpriteAtlas>>();
        private ILoadedUIViewHandle<BattleView> battle;
        private ILoadedUIViewHandle<PopupView> popup;
        private ILoadedUIViewHandle<PauseView> pause;
        private ILoadedUIViewHandle<SettleView> settle;
        private ILoadedUIViewHandle<BattleBagView> bag;
        private ILoadedUIViewHandle<SupplyView> supply;
        private ILoadedUIViewHandle<StoreView> store;
        private ILoadedUIViewHandle<StorePopupView> purchase;
        private readonly bool shopEnabled;
        private readonly RotationSettingsService settings;
        private RotationItemCatalog items;
        private RotationAtlasSprites itemSprites;
        private CancellationTokenSource settlementRequest;
        private RotationBattleController controller;
        private RotationBattleSaveService saves;
        private RotationBattleSaveService tutorialSaves;
        private RotationBattleRules rules;
        private RotationLevelDocument levels;
        private MainView main;
        private bool entering, dialog, disposed, settingOpen, applicationPaused;
        private readonly RotationResourceDiagnostics resources = new RotationResourceDiagnostics("BattleFlow");
        public RotationBattleFlow(IUIViewLoader loader, IUISpriteAtlasService atlases, ILoadingOverlayService loading, DataManager data, EventSystem eventSystem, RotationSettingsService settings, bool shopEnabled = true)
        { this.loader = loader; this.atlases = atlases; this.loading = loading; this.data = data; this.eventSystem = eventSystem; this.settings = settings ?? throw new ArgumentNullException(nameof(settings)); this.shopEnabled = shopEnabled; }
        public void BindMain(MainView main, SpriteAtlas mainAtlas)
        {
            levels = data.GetContainer<RotationLevelConfigContainer>().CreateSnapshot();
            var constants = data.GetContainer<ConstCfgs>();
            items = new RotationItemCatalog(data.GetContainer<RotationItemConfigContainer>().GetDatas().Values,
                data.GetContainer<RotationSpecialBlockConfigContainer>().GetDatas().Values, key => constants.GetData(key)?.value, shopEnabled);
            items.ValidateComplete();
            rules = new RotationBattleRules(key => constants.GetData(key)?.value ?? throw new FormatException("缺少玩法常量：" + key));
            // Keep the original signature names so a key-only rename preserves existing saves.
            string values = string.Join("\n", constants.GetDatas().Where(p => p.Key.StartsWith("rotation_battle_", StringComparison.Ordinal)
                && !p.Key.StartsWith("rotation_battle_revive_", StringComparison.Ordinal))
                .OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => "rotation.battle." + p.Key.Substring("rotation_battle_".Length) + "=" + p.Value.value));
            saves = new RotationBattleSaveService(new PlayerPrefsStringStore(), LocalAccountPrefs.AccountKey("Save"), levels, rules, values, items);
            tutorialSaves = new RotationBattleSaveService(new PlayerPrefsStringStore(), LocalAccountPrefs.AccountKey("Save"), levels, rules, values, items, tutorial: true);
            this.main = main;
            main.Bind(Continue, Restart, mainAtlas, OpenSettings);
            RefreshMain();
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
            main.Render(new RotationMainProgress(read == RotationSaveReadResult.Valid ? state : null, saves.BestTotalScore));
        }
        private void Continue() => Enter(false);
        private void Restart() => Enter(true);
        public async Task EnterInitialTutorialAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (disposed) throw new ObjectDisposedException(nameof(RotationBattleFlow));
            if (saves.TutorialCompleted || saves.Read(out _) == RotationSaveReadResult.Valid) return;
            if (entering || controller != null) throw new InvalidOperationException("Initial tutorial entry is already running.");
            entering = true; main.SetBusy(true); main.gameObject.SetActive(false);
            try
            {
                using (var request = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token))
                {
                    var read = tutorialSaves.Read(out var state);
                    await LoadBattleAsync(read == RotationSaveReadResult.Valid ? state : null, true, request.Token, false);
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
        private async void Enter(bool restartRun)
        {
            if (disposed || entering || settingOpen || controller != null) return;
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
                if (restartRun) state = null;
                else if (!new RotationMainProgress(state, saves.BestTotalScore).HasProgress)
                { RefreshMain(); return; }
                await LoadBattleAsync(state, tutorial, token);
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
        private async Task LoadBattleAsync(RotationRunState state, bool tutorial, CancellationToken token, bool hideLoading = true)
        {
            await loading.ShowAsync(token); loading.SetProgress(.3f, "正在准备战斗");
            foreach (string name in new[] { "CommonUI", "Block", "BattleUI", "Float", "Item" })
            {
                var handle = await resources.LoadOptionalAtlasAsync(atlases, name, token);
                if (handle != null) handles.Add(handle);
                if (name == "Item") itemSprites = new RotationAtlasSprites(handle?.Asset, "Item");
            }
            battle = await loader.LoadAsync<BattleView>(RotationViews.Battle, token);
            token.ThrowIfCancellationRequested();
            battle.View.ItemSprites = itemSprites;
            battle.View.Effects.StartSession();
            Start(state, tutorial);
            main.gameObject.SetActive(false);
            if (hideLoading) loading.Hide();
        }
        private void Start(RotationRunState state, bool tutorial = false)
        {
            controller?.Dispose(); controller = null;
            var model = state != null ? new RotationBattleSimulation(levels, rules, state, items)
                : tutorial ? RotationBattleSimulation.CreateTutorial(levels, rules, items)
                : new RotationBattleSimulation(levels, rules, unchecked((uint)DateTime.UtcNow.Ticks), items);
            controller = new RotationBattleController(battle.View, eventSystem, model, rules, model.IsTutorial ? tutorialSaves : saves, settings.Current.layout);
            if (state == null) RotationAudioService.Play(RotationSound.Phase);
            controller.PauseRequested += OnPauseRequested; controller.Settled += OnSettled; controller.BagRequested += OnBagRequested;
            controller.TutorialCompleted += OnTutorialCompleted;
            controller.SetApplicationPaused(applicationPaused);
            controller.Save();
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
                Start(first);
                RotationAudioService.Play(RotationSound.Phase);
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
                if (!settlement && (state.status == RotationRunStatus.Playing || controller.HasPendingMotion))
                {
                    await ShowPause(dialogOwner, token);
                    return;
                }
                var owner = controller;
                if (owner.Supply?.entered == true)
                { await ShowSupply(owner, token); if (!disposed && owner == controller) owner.AdvanceLevel(); return; }
                var action = await ShowSettlement(owner, token);
                if (disposed || owner != controller) return;
                switch (action)
                {
                    case SettleAction.NextLevel:
                        if (owner.NeedsSupply) await ShowSupply(owner, token);
                        if (!disposed && controller == owner) owner.AdvanceLevel(); break;
                    case SettleAction.Restart: Start(null); break;
                    case SettleAction.ReturnHall: Leave(); break;
                    case SettleAction.Revive: controller.Resume(); break;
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
                page?.View.Unbind();
                page?.Dispose(); atlas?.Dispose();
            }
            // Closing or failing to load a pause page must preserve the current battle.
            if (disposed || controller != owner) return;
            if (action == PauseAction.ReturnHall) Leave(); else owner.Resume();
        }
        private async void OnBagRequested()
        {
            if (disposed || dialog || controller == null || !controller.CanOpenBag) return;
            var owner = controller; dialog = true; owner.Pause(false);
            IAssetHandle<SpriteAtlas> atlas = null;
            ILoadedUIViewHandle<BattleBagView> page = null;
            try
            {
                atlas = await resources.LoadOptionalAtlasAsync(atlases, "BattleBagUI", lifetime.Token);
                page = await loader.LoadAsync<BattleBagView>(RotationViews.BattleBag, lifetime.Token);
                lifetime.Token.ThrowIfCancellationRequested(); bag = page;
                page.View.Render(owner.Inventory, items, itemSprites);
                await page.View.WaitForCloseAsync(lifetime.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { Debug.LogError("[Rotation.Bag] " + error); }
            finally
            {
                if (bag == page) bag = null;
                page?.Dispose(); atlas?.Dispose(); dialog = false;
                if (!disposed && controller == owner) owner.Resume();
            }
        }
        private async Task ShowSupply(RotationBattleController owner, CancellationToken token)
        {
            if (!owner.PrepareSupply()) throw new InvalidOperationException("Supply is unavailable.");
            IAssetHandle<SpriteAtlas> atlas = null;
            ILoadedUIViewHandle<SupplyView> page = null;
            try
            {
                atlas = await resources.LoadOptionalAtlasAsync(atlases, "SupplyUI", token);
                page = await loader.LoadAsync<SupplyView>(RotationViews.Supply, token);
                token.ThrowIfCancellationRequested(); supply = page;
                page.View.ValidateBindings();
                using (var request = CancellationTokenSource.CreateLinkedTokenSource(token, page.View.ClosedToken))
                {
                    settlementRequest = request;
                    var view = page.View;
                    var ads = new RotationReviveAdAdapter(RewardedAdServiceFactory.Create(view.AdSettings, false),
                        RotationPlatform.Current == RotationPlatformKind.Wechat, RewardedAdPlacement.ExtraChance);
                    while (true)
                    {
                        view.Render(owner.Supply, owner.Snapshot.coins, items, itemSprites);
                        var choice = await view.WaitForActionAsync(request.Token);
                        if (disposed || controller != owner || supply != page) throw new OperationCanceledException();
                        switch (choice.Action)
                        {
                            case RotationSupplyAction.Store:
                                if (owner.CanShop)
                                {
                                    view.SetInteraction(false);
                                    try { await ShowStore(owner, request.Token); }
                                    finally { if (supply == page) view.SetInteraction(true); }
                                }
                                break;
                            case RotationSupplyAction.Select: owner.SelectSupply(choice.ItemId); break;
                            case RotationSupplyAction.Confirm: owner.ClaimSupply(); break;
                            case RotationSupplyAction.Next: if (owner.Supply.claimed) return; break;
                            case RotationSupplyAction.Refresh:
                                if (owner.Supply.freeRefreshes > 0) { owner.RefreshSupply(false); break; }
                                if (owner.Supply.adRefreshes <= 0 || owner.Supply.claimed) break;
                                view.Render(owner.Supply, owner.Snapshot.coins, items, itemSprites, true);
                                try
                                {
                                    var result = await ads.ShowAsync(request.Token);
                                    await view.WaitForForegroundAsync(request.Token);
                                    if (disposed || controller != owner || supply != page || owner.Snapshot.status != RotationRunStatus.LevelComplete)
                                        throw new OperationCanceledException();
                                    if (result == RewardedAdResult.Completed) owner.RefreshSupply(true);
                                    else Debug.LogWarning("[Rotation.Supply] Refresh not granted: " + result);
                                }
                                catch (OperationCanceledException) { throw; }
                                catch (Exception error) { Debug.LogError("[Rotation.Supply.Ad] " + error); }
                                break;
                        }
                    }
                }
            }
            finally
            { settlementRequest = null; if (supply == page) supply = null; page?.Dispose(); atlas?.Dispose(); }
        }
        private async Task ShowStore(RotationBattleController owner, CancellationToken token)
        {
            if (!owner.CanShop) return;
            IAssetHandle<SpriteAtlas> atlas = null, commonAtlas = null; ILoadedUIViewHandle<StoreView> page = null; RotationAtlasSprites sprites = null;
            try
            {
                atlas = await resources.LoadOptionalAtlasAsync(atlases, "StoreUI", token);
                commonAtlas = await resources.LoadOptionalAtlasAsync(atlases, "CommonUI", token);
                sprites = new RotationAtlasSprites(commonAtlas?.Asset, "CommonUI");
                page = await loader.LoadAsync<StoreView>(RotationViews.Store, token);
                token.ThrowIfCancellationRequested(); store = page; bool selling = false, keepPosition = false;
                using (var request = CancellationTokenSource.CreateLinkedTokenSource(token, page.View.ClosedToken))
                {
                    while (true)
                    {
                        if (disposed || controller != owner || !owner.CanShop) throw new OperationCanceledException();
                        page.View.Render(owner, itemSprites, sprites, selling, keepPosition);
                        var choice = await page.View.WaitForActionAsync(request.Token); keepPosition = true;
                        switch (choice.Action)
                        {
                            case RotationStoreAction.Return: return;
                            case RotationStoreAction.BuyTab: selling = false; keepPosition = false; break;
                            case RotationStoreAction.SellTab: selling = true; keepPosition = false; break;
                            case RotationStoreAction.Product:
                                if (selling) break;
                                page.View.SetInteraction(false);
                                try { await ShowPurchase(owner, choice.ItemId, request.Token); }
                                finally { if (store == page) page.View.SetInteraction(true); }
                                break;
                        }
                    }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception error) { Debug.LogError("[Rotation.Store] " + error); }
            finally { if (store == page) store = null; page?.Dispose(); sprites?.Dispose(); commonAtlas?.Dispose(); atlas?.Dispose(); }
        }
        private async Task ShowPurchase(RotationBattleController owner, string id, CancellationToken token)
        {
            ILoadedUIViewHandle<StorePopupView> page = null;
            try
            {
                if (!owner.CanShop || !owner.ShopItems.Any(i => i.Id == id)) return;
                page = await loader.LoadAsync<StorePopupView>(RotationViews.StorePopup, token);
                token.ThrowIfCancellationRequested(); purchase = page;
                using (var request = CancellationTokenSource.CreateLinkedTokenSource(token, page.View.ClosedToken))
                {
                    while (true)
                    {
                        page.View.Render(id, owner, itemSprites);
                        if (!await page.View.WaitForChoiceAsync(request.Token)) return;
                        if (disposed || controller != owner || purchase != page) throw new OperationCanceledException();
                        if (owner.TryBuyItem(id)) return;
                    }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception error) { Debug.LogError("[Rotation.Store.Purchase] " + error); }
            finally { if (purchase == page) purchase = null; page?.Dispose(); }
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
                    return await FallbackSettlement(owner, token);
                }
                settle = lease;
                using (var request = CancellationTokenSource.CreateLinkedTokenSource(token, lease.View.ClosedToken))
                {
                    settlementRequest = request;
                    var view = lease.View; var display = owner.SettlementData;
                    view.Effects.Bind(battle.View.Effects.Service); view.Render(display);
                    var ads = new RotationReviveAdAdapter(RewardedAdServiceFactory.Create(view.AdSettings, false),
                        RotationPlatform.Current == RotationPlatformKind.Wechat);
                    while (true)
                    {
                        var action = await view.WaitForActionAsync(request.Token);
                        if (action != SettleAction.Revive) return action;
                        try
                        {
                            var result = await ads.ShowAsync(request.Token);
                            await view.WaitForForegroundAsync(request.Token);
                            if (disposed || controller != owner || settle != lease || owner.Snapshot.status != RotationRunStatus.Lost)
                                throw new OperationCanceledException();
                            if (result == RewardedAdResult.Completed && owner.TryRevive()) return SettleAction.Revive;
                            Debug.LogWarning("[Rotation.Revive] Reward not granted: " + result);
                        }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception error) { Debug.LogError("[Rotation.Revive] " + error); }
                        view.SetBusy(false);
                    }
                }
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
            string message = info.Success ? info.ShowCoins ? "通关金币：+" + info.Coins : "本关完成" : info.Reason;
            message += "\n本轮总分：" + info.TotalScore;
            if (info.Success && !info.CanAdvance)
            { await Choice("本轮完成", message, "返回大厅", null, token); return SettleAction.ReturnHall; }
            bool proceed = await Choice(info.Success ? "本关完成" : "本轮结束", message,
                info.CanAdvance ? "下一关" : "重新开始本轮", "返回大厅", token);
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
        public void Save() => controller?.Save();
        private void Leave(bool revealMain = true)
        {
            var request = settlementRequest; settlementRequest = null;
            var page = settle; settle = null;
            var bagPage = bag; bag = null; var supplyPage = supply; supply = null;
            var storePage = store; store = null; var purchasePage = purchase; purchase = null;
            var pausePage = pause; pause = null;
            var owner = controller; controller = null;
            request?.Cancel(); pausePage?.Dispose(); purchasePage?.Dispose(); storePage?.Dispose(); page?.Dispose(); bagPage?.Dispose(); supplyPage?.Dispose(); owner?.Dispose();
            if (battle != null) battle.View.Effects.StopSession();
            battle?.Dispose(); battle = null;
            itemSprites?.Dispose(); itemSprites = null;
            foreach (var handle in handles) handle.Dispose(); handles.Clear();
            if (revealMain) loading.Hide();
            if (revealMain && main != null && !disposed) { RefreshMain(); main.gameObject.SetActive(true); }
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true; lifetime.Cancel(); popup?.Dispose(); popup = null;
            Leave(); main?.Unbind(); main = null; lifetime.Dispose();
        }
    }
}
