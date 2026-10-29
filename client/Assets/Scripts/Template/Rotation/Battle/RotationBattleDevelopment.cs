#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Rotation.Battle
{
    public sealed partial class RotationBattleSimulation
    {
        public void DevelopmentSetAllItems()
        {
            if (IsTutorial) throw new InvalidOperationException("请先从工具中进入正式关卡。");
            catalog.DeveloperItemsEnabled = true;
            state.inventory = catalog.All.Select(i => new RotationInventoryEntry { id = i.Id, count = 999 }).ToList();
        }

        // A fresh run at the requested level, with the normal board and spawn initialization.
        public void DevelopmentStartLevel(int index, bool allItems)
        {
            if (index < 0 || index >= levels.levels.Length) throw new ArgumentOutOfRangeException(nameof(index));
            uint seed = state.randomState;
            state = new RotationRunState { randomState = seed, lives = rules.InitialLives,
                levelIndex = index, bag = new System.Collections.Generic.List<string> { "L", "L" } };
            events.Clear(); settlement = Settlement.None; pendingPhase = -1; resolving = false;
            InitializeItems(); UpdateIds(); state.next = Take(); Spawn();
            if (allItems) DevelopmentSetAllItems();
            ValidateState(state);
        }
    }

    public sealed partial class RotationBattleController
    {
        public bool DevelopmentCanRestart => !disposed && !Busy && !itemAdPending;
        public bool DevelopmentReady => DevelopmentCanRestart && !IsTutorial;
        public bool DevelopmentCanUse(string id) => DevelopmentReady && !Paused && model.CanUseItem(id);
        public bool DevelopmentUse(string id) => DevelopmentCanUse(id) && ApplyItem(id, true);
        public int DevelopmentCount(string id) => model.ItemCount(id);
        public void DevelopmentSetAllItems()
        {
            if (!DevelopmentReady) throw new InvalidOperationException("请等待动作结束，并进入正式关卡。");
            var previous = model.Snapshot;
            bool previousAccess = model.Items.DeveloperItemsEnabled;
            model.DevelopmentSetAllItems();
            if (!saves.Save(model.Snapshot))
            {
                model.RestoreItemOperation(previous); model.Items.DeveloperItemsEnabled = previousAccess;
                throw new InvalidOperationException(saves.LastError);
            }
            Render();
        }
    }

    public sealed partial class RotationBattleFlow
    {
        public static RotationBattleFlow DevelopmentActive { get; private set; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetDevelopmentSession() => DevelopmentActive = null;
        public bool DevelopmentReady => !disposed && !entering && !dialog && !settingOpen && main != null
            && (controller == null || controller.DevelopmentCanRestart);
        public RotationBattleController DevelopmentController => controller;
        public string[] DevelopmentLevelNames => levels?.levels.Select((l, i) => (i + 1) + " · " + l.name).ToArray() ?? Array.Empty<string>();

        public async Task DevelopmentStartAsync(int index, bool allItems)
        {
            if (!DevelopmentReady) throw new InvalidOperationException("请先关闭暂停、结算或设置窗口，并等待动作结束。");
            if (index < 0 || index >= levels.levels.Length) throw new ArgumentOutOfRangeException(nameof(index));
            entering = true; main.SetBusy(true);
            try
            {
                var model = new RotationBattleSimulation(levels, rules, unchecked((uint)DateTime.UtcNow.Ticks), items);
                model.DevelopmentStartLevel(index, allItems);
                Leave(false);
                await LoadBattleAsync(model.Snapshot, false, lifetime.Token);
                if (!saves.Save(controller.Snapshot)) throw new InvalidOperationException("测试关卡保存失败：" + saves.LastError);
            }
            catch { Leave(); throw; }
            finally { entering = false; if (main != null && !disposed) main.SetBusy(false); }
        }
    }
}
#endif
