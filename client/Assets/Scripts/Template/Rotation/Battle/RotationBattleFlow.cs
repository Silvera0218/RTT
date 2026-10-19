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
        private ILoadedUIViewHandle<SettleView> settle;
        private CancellationTokenSource settlementRequest;
        private RotationBattleController controller;
        private RotationBattleSaveService saves;
        private RotationBattleRules rules;
        private RotationLevelDocument levels;
        private MainView main;
        private bool entering, dialog, disposed;
        private readonly RotationResourceDiagnostics resources = new RotationResourceDiagnostics("BattleFlow");
        public RotationBattleFlow(IUIViewLoader loader, IUISpriteAtlasService atlases, ILoadingOverlayService loading, DataManager data, EventSystem eventSystem)
        { this.loader = loader; this.atlases = atlases; this.loading = loading; this.data = data; this.eventSystem = eventSystem; }
        public void BindMain(MainView main, SpriteAtlas mainAtlas)
        {
            levels = data.GetContainer<RotationLevelConfigContainer>().CreateSnapshot();
            var constants = data.GetContainer<ConstCfgs>();
            rules = new RotationBattleRules(key => constants.GetData(key)?.value ?? throw new FormatException("缺少玩法常量：" + key));
            string values = string.Join("\n", constants.GetDatas().Where(p => p.Key.StartsWith("rotation.battle.", StringComparison.Ordinal)
                && !p.Key.StartsWith("rotation.battle.revive.", StringComparison.Ordinal))
                .OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value.value));
            saves = new RotationBattleSaveService(new RotationBattlePrefsStore(), LocalAccountPrefs.AccountKey("Save"), levels, rules, values);
            this.main = main;
            main.Bind(Continue, Restart, mainAtlas);
            RefreshMain();
        }
        private void RefreshMain()
        {
            var read = saves.Read(out var state);
            main.Render(new RotationMainProgress(read == RotationSaveReadResult.Valid ? state : null, saves.BestTotalScore));
        }
        private void Continue() => Enter(false);
        private void Restart() => Enter(true);
        private async void Enter(bool restartRun)
        {
            if (disposed || entering || controller != null) return;
            entering = true; main.SetBusy(true);
            try
            {
                var token = lifetime.Token;
                var read = saves.Read(out var state);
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
                await loading.ShowAsync(token); loading.SetProgress(.3f, "正在准备战斗");
                foreach (string name in new[] { "Block", "BattleUI" })
                {
                    var handle = await resources.LoadOptionalAtlasAsync(atlases, name, token);
                    if (handle != null) handles.Add(handle);
                }
                battle = await loader.LoadAsync<BattleView>(RotationViews.Battle, token);
                token.ThrowIfCancellationRequested();
                Start(state);
                main.gameObject.SetActive(false); loading.Hide();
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
        private void Start(RotationRunState state)
        {
            controller?.Dispose(); controller = null;
            var model = state == null ? new RotationBattleSimulation(levels, rules, unchecked((uint)DateTime.UtcNow.Ticks))
                : new RotationBattleSimulation(levels, rules, state);
            controller = new RotationBattleController(battle.View, eventSystem, model, rules, saves);
            controller.PauseRequested += OnPauseRequested; controller.Settled += OnSettled;
            controller.Save();
        }
        private async void OnPauseRequested() => await ShowDialog(false);
        private async void OnSettled() => await ShowDialog(true);
        private async Task ShowDialog(bool settlement)
        {
            if (disposed || dialog || controller == null) return;
            var dialogOwner = controller;
            dialog = true;
            try
            {
                controller.Pause(false); var state = controller.Snapshot; var token = lifetime.Token;
                if (!settlement && (state.status == RotationRunStatus.Playing || controller.HasPendingMotion))
                {
                    if (await Choice("游戏暂停", "", "继续游戏", "返回主页", token)) controller.Resume(); else Leave();
                    return;
                }
                var owner = controller;
                var action = await ShowSettlement(owner, token);
                if (disposed || owner != controller) return;
                switch (action)
                {
                    case SettleAction.NextLevel: controller.AdvanceLevel(); break;
                    case SettleAction.Restart: Start(null); break;
                    case SettleAction.ReturnHall: Leave(); break;
                    case SettleAction.Revive: controller.Resume(); break;
                }
            }
            catch (OperationCanceledException) { if (!disposed && controller == dialogOwner) Leave(); }
            catch (Exception error) { Debug.LogError("[Rotation.Battle.Dialog] " + error); Leave(); }
            finally { dialog = false; }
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
                    var view = lease.View; var display = owner.SettlementData; view.Render(display);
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
            string message = info.Success ? "通关金币：+" + info.Coins : info.Reason;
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
        public void Suspend() { if (controller != null) controller.Pause(true); }
        public void Save() => controller?.Save();
        private void Leave()
        {
            var request = settlementRequest; settlementRequest = null;
            var page = settle; settle = null;
            var owner = controller; controller = null;
            request?.Cancel(); page?.Dispose(); owner?.Dispose();
            battle?.Dispose(); battle = null;
            foreach (var handle in handles) handle.Dispose(); handles.Clear();
            loading.Hide();
            if (main != null && !disposed) { RefreshMain(); main.gameObject.SetActive(true); }
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true; lifetime.Cancel(); popup?.Dispose(); popup = null;
            Leave(); main?.Unbind(); main = null; lifetime.Dispose();
        }
    }
}
