#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using MiniGameKit;
using MiniGameKit.Core;
using Rotation.Levels;
using UnityEngine;

namespace Rotation.Battle
{
    public sealed partial class RotationBattleSimulation
    {
        internal RotationLevelDocument DevelopmentLevels => levels;
        public void DevelopmentSetAllItems(bool includeLegacy = false)
        {
            if (IsTutorial) throw new InvalidOperationException("请先从工具中进入正式关卡。");
            catalog.DeveloperItemsEnabled = includeLegacy;
            state.inventory = catalog.Unlocked(state.levelIndex).Select(i => new RotationInventoryEntry { id = i.Id, count = 999 }).ToList();
        }

        // A fresh run at the requested level, with the normal board and spawn initialization.
        public void DevelopmentStartLevel(int index, bool allItems, bool includeLegacy = false)
        {
            if (index < 0 || index >= levels.levels.Length) throw new ArgumentOutOfRangeException(nameof(index));
            uint seed = state.randomState;
            state = new RotationRunState { version = 2, randomState = seed, lives = rules.InitialLives,
                levelIndex = index };
            events.Clear(); settlement = Settlement.None; pendingPhase = -1; resolving = false;
            enclosedDeadlockCells = Array.Empty<RotationCell>();
            catalog.DeveloperItemsEnabled = includeLegacy;
            InitializeItems(); UpdateIds(); state.next = Take(); Spawn();
            SetupOnboardingLevel();
            SetupLevelInitialBoard();
            if (allItems) DevelopmentSetAllItems(includeLegacy);
            ValidateState(state);
        }

        public void DevelopmentSetNextBlock(RotationPauseBlock block)
        {
            if (IsTutorial || !RotationPauseEntry.IsAvailable(block, levels, state.levelIndex))
                throw new InvalidOperationException("当前关卡不会投放该特殊方块。");
            state.next = "O";
            state.nextColor = block == RotationPauseBlock.Cement ? RotationShapes.CementColor
                : block == RotationPauseBlock.Water ? RotationShapes.WaterColor : "O";
            ValidateState(state);
        }
    }

    public sealed partial class RotationBattleController
    {
        public bool DevelopmentCanRestart => !disposed && !Busy && !itemAdPending;
        public bool DevelopmentReady => DevelopmentCanRestart && !IsTutorial;
        public int DevelopmentLevelIndex => model.PresentationState.levelIndex;
        public RotationPauseEntry[] DevelopmentSpecialBlocks => RotationPauseEntry.Blocks(model.DevelopmentLevels, model.PresentationState.levelIndex);
        public bool DevelopmentCanUse(string id) => DevelopmentReady && !Paused && model.CanUseItem(id);
        public bool DevelopmentUse(string id) => DevelopmentCanUse(id) && ApplyItem(id, true);
        public int DevelopmentCount(string id) => model.ItemCount(id);
        public void DevelopmentSetAllItems(bool includeLegacy = false)
        {
            if (!DevelopmentReady) throw new InvalidOperationException("请等待动作结束，并进入正式关卡。");
            var previous = model.Snapshot;
            bool previousAccess = model.Items.DeveloperItemsEnabled;
            model.DevelopmentSetAllItems(includeLegacy);
            if (!saves.Save(model.Snapshot))
            {
                model.RestoreItemOperation(previous); model.Items.DeveloperItemsEnabled = previousAccess;
                throw new InvalidOperationException(saves.LastError);
            }
            Render();
        }

        public void DevelopmentSetNextBlock(RotationPauseBlock block)
        {
            if (!DevelopmentReady || Paused) throw new InvalidOperationException("请关闭弹窗并等待动作结束。");
            var previous = model.Snapshot;
            try
            {
                model.DevelopmentSetNextBlock(block);
                if (!saves.Save(model.Snapshot)) throw new InvalidOperationException(saves.LastError);
            }
            catch { model.RestoreItemOperation(previous); throw; }
            Render();
        }
    }

    public sealed partial class RotationBattleFlow
    {
        private RotationLevelDocument devMainlineLevels;
        private RotationBattleSaveService devMainlineSaves, devMainlineTutorialSaves;
        private string devRulesSignature;
        private string devSchemeId = "Main";

        public static RotationBattleFlow DevelopmentActive { get; private set; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetDevelopmentSession() => DevelopmentActive = null;
        public bool DevelopmentReady => !disposed && !entering && !dialog && !settingOpen && main != null
            && (controller == null || controller.DevelopmentCanRestart);
        public RotationBattleController DevelopmentController => controller;
        public string DevelopmentSchemeId => devSchemeId ?? "Main";
        public string[] DevelopmentLevelNames => levels?.levels.Select((l, i) => (i + 1) + " · " + l.name + " (" + l.phases.Length + "阶)").ToArray() ?? Array.Empty<string>();

        private void CacheDevelopmentMainline(string rulesValuesSignature)
        {
            devMainlineLevels = levels;
            devMainlineSaves = saves;
            devMainlineTutorialSaves = tutorialSaves;
            devRulesSignature = rulesValuesSignature;
            devSchemeId = "Main";
        }

        public void DevelopmentSelectScheme(string schemeId, RotationLevelDocument schemeDocument)
        {
            if (!DevelopmentReady) throw new InvalidOperationException("请先关闭暂停、结算或设置窗口，并等待动作结束。");
            if (string.IsNullOrEmpty(schemeId) || schemeId == "Main")
            {
                if (devMainlineLevels != null)
                {
                    levels = devMainlineLevels;
                    saves = devMainlineSaves;
                    tutorialSaves = devMainlineTutorialSaves;
                }
                devSchemeId = "Main";
            }
            else
            {
                if (schemeDocument == null || schemeDocument.levels == null || schemeDocument.levels.Length <= RotationBattleSimulation.OnboardingLevelCount)
                    throw new ArgumentException("所选方案关卡配置不完整。", nameof(schemeDocument));
                var onboardingAsset = Resources.Load<TextAsset>("Config/RotationOnboardingLevels");
                if (onboardingAsset == null) throw new InvalidOperationException("前五关配置资源缺失。");
                var firstLevels = RotationLevelJson.Parse(onboardingAsset.text);
                var spliced = schemeDocument.Clone();
                spliced.levels = firstLevels.levels.Concat(spliced.levels.Skip(firstLevels.levels.Length)).ToArray();
                RotationLevelValidator.Validate(spliced).ThrowIfInvalid();
                var store = new PlayerPrefsStringStore();
                string devKey = LocalAccountPrefs.AccountKey("Save") + ".DevScheme." + schemeId;
                saves = new RotationBattleSaveService(store, devKey, spliced, rules, devRulesSignature ?? string.Empty, items);
                tutorialSaves = new RotationBattleSaveService(store, devKey, spliced, rules, devRulesSignature ?? string.Empty, items, tutorial: true);
                levels = spliced;
                devSchemeId = schemeId;
            }
            if (controller != null) Leave();
            else if (main != null && !disposed) RefreshMain();
        }

        public async Task DevelopmentStartAsync(int index, bool allItems, bool includeLegacy = false)
        {
            if (!DevelopmentReady) throw new InvalidOperationException("请先关闭暂停、结算或设置窗口，并等待动作结束。");
            if (index < 0 || index >= levels.levels.Length) throw new ArgumentOutOfRangeException(nameof(index));
            entering = true; main.SetBusy(true);
            bool previousAccess = items.DeveloperItemsEnabled;
            try
            {
                var model = new RotationBattleSimulation(levels, rules, unchecked((uint)DateTime.UtcNow.Ticks), items);
                model.DevelopmentStartLevel(index, allItems, includeLegacy);
                Leave(false);
                await LoadBattleAsync(model.Snapshot, false, lifetime.Token);
                if (!saves.Save(controller.Snapshot)) throw new InvalidOperationException("测试关卡保存失败：" + saves.LastError);
            }
            catch { items.DeveloperItemsEnabled = previousAccess; Leave(); throw; }
            finally { entering = false; if (main != null && !disposed) main.SetBusy(false); }
        }
    }
}
#endif
