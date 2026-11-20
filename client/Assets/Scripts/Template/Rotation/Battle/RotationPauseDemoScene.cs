using System;
using System.Collections.Generic;
using System.Linq;
using Rotation.Levels;

namespace Rotation.Battle
{
    public sealed class RotationPauseDemoStep
    {
        public readonly RotationBoardFrame Frame;
        public readonly RotationCompactTimeline Compact;
        public readonly float Seconds, FallDistance;
        public readonly string Caption;
        public RotationPauseDemoStep(RotationBoardFrame frame, float seconds, string caption, float fallDistance = 0,
            RotationCompactTimeline compact = null)
        { Frame = frame; Seconds = seconds; Caption = caption; FallDistance = fallDistance; Compact = compact; }
    }

    /// <summary>Bounded, immutable replay compiled with the real model. No live battle or save service is accepted.</summary>
    public sealed class RotationPauseDemoClip
    {
        public readonly RotationPauseDemoStep[] Steps;
        public readonly RotationRunState Initial, Result;
        public readonly float Radius, MinY, MaxY;
        public RotationPauseDemoClip(List<RotationPauseDemoStep> steps, RotationRunState initial, RotationRunState result)
        {
            Steps = steps.ToArray(); Initial = initial; Result = result;
            Radius = 3;
            foreach (var step in Steps) Radius = Math.Max(Radius, step.Frame.CalculateDemoRadius());
            MinY = -Radius; MaxY = Radius;
            foreach (var step in Steps) foreach (var cell in step.Frame.Active)
                MaxY = Math.Max(MaxY, cell.y + step.FallDistance);
        }
    }

    public static class RotationPauseDemoScene
    {
        public static bool RequiresBoardDemo(RotationItemDefinition item)
            => item != null && (item.Special || item.Effect == RotationItemEffect.Trim || item.Effect == RotationItemEffect.Column || item.Effect == RotationItemEffect.Bomb
                || item.Effect == RotationItemEffect.Dye || item.Effect == RotationItemEffect.Spread);

        public static RotationPauseDemoClip Build(string id, int stage, RotationLevelDocument source,
            RotationBattleRules rules, RotationItemCatalog catalog, RotationMotionSettings motion,
            Func<RotationBattleEventKind, float> duration)
            => Build(new RotationPauseEntry(catalog.Get(id) ?? throw new ArgumentException("Unknown demo item: " + id)),
                stage, source, rules, catalog, motion, duration);

        public static RotationPauseDemoClip Build(RotationPauseEntry entry, int stage, RotationLevelDocument source,
            RotationBattleRules rules, RotationItemCatalog catalog, RotationMotionSettings motion,
            Func<RotationBattleEventKind, float> duration)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            string id = entry.Id;
            var item = entry.Item;
            bool natural = entry.Block != RotationPauseBlock.None;
            if (natural ? !RotationPauseEntry.IsAvailable(entry.Block, source, stage) : !RequiresBoardDemo(item))
                throw new ArgumentException("This entry is not available for a board demo: " + id);
            var document = source.Clone();
            // A teaching outline and a high goal prevent unrelated phase/level transitions; budgets use the current level.
            var target = new[] { new RotationCell(-1,-1), new RotationCell(0,-1), new RotationCell(1,-1),
                new RotationCell(-1,0), new RotationCell(1,0), new RotationCell(-1,1), new RotationCell(0,1), new RotationCell(1,1),
                new RotationCell(-1,2), new RotationCell(0,2), new RotationCell(1,2), new RotationCell(2,2) };
            document.levels[stage].axisShape = RotationAxisGeometry.Point;
            document.levels[stage].axisCells = Array.Empty<RotationCell>();
            document.levels[stage].initialBoard = Array.Empty<RotationInitialBoardCell>();
            document.levels[stage].lockTorqueDrops = 0;
            document.levels[stage].torqueMode = null;
            var sourceDeck = source.levels[stage].deck;
            document.levels[stage].deck = sourceDeck != null && !sourceDeck.IsDefault
                ? new RotationLevelDeckConfig { waterPercent = sourceDeck.waterPercent, cementPercent = sourceDeck.cementPercent }
                : null;
            document.levels[stage].phases = new[] { new RotationPhaseConfig { id = "pause-demo", name = "效果演示",
                goal = int.MaxValue / 4, drops = source.levels[stage].Drops, cells = target } };
            var model = new RotationBattleSimulation(document, rules, 1729u, catalog);
            var state = model.Snapshot;
            state.levelIndex = stage; state.phaseIndex = 0;
            state.levelId = document.levels[stage].id; state.phaseId = "pause-demo";
            state.board.Clear(); state.nextCellId = 1; state.inventory.Clear();
            state.randomState = 1729u; state.itemRandomState = 314159u;
            state.next = "I"; state.bag = new List<string> { "I", "O", "T", "L", "J", "S", "Z" };
            state.current = new RotationPiece { type = "I", color = "T", shape = RotationShapes.Get("I"), x = 0, y = 5 };
            state.lives = rules.InitialLives;
            state.targetProgress = 0;
            void Cell(int x, int y, string color) => state.board.Add(new RotationBoardCell { id = state.nextCellId++, x = x, y = y, color = color });
            Cell(-1,0,"T"); Cell(1,0,"L"); Cell(-1,-1,"T"); Cell(0,-1,"T"); Cell(1,-1,"L");
            if (item?.Effect == RotationItemEffect.Dye) state.current.color = "I";
            if (item?.Effect == RotationItemEffect.Column) state.current.x = 1;
            if (item?.Effect == RotationItemEffect.Trim)
            { Cell(-2,0,"S"); Cell(-3,0,"S"); Cell(2,0,"O"); Cell(2,-1,"Z"); }
            if (item?.Effect == RotationItemEffect.Pack)
            { Cell(-3,2,"S"); Cell(3,2,"O"); Cell(-2,-3,"J"); Cell(2,-3,"Z"); }
            if (item?.Effect == RotationItemEffect.Heavy)
            { Cell(-1,-2,"S"); Cell(-1,-3,"J"); Cell(1,-2,"O"); Cell(2,-1,"Z"); }
            if (item?.Effect == RotationItemEffect.Mirror)
                state.current = new RotationPiece { type = "O", color = "T", shape = RotationShapes.Get("O"), x = -2, y = 5 };
            if (natural)
            {
                string color = entry.Block == RotationPauseBlock.Cement ? RotationShapes.CementColor
                    : entry.Block == RotationPauseBlock.Water ? RotationShapes.WaterColor : "O";
                state.current = new RotationPiece { type = "O", color = color,
                    shape = RotationShapes.Get("O"), x = 1, y = 5 };
            }
            else state.inventory.Add(new RotationInventoryEntry { id = id, count = 1 });
            // Viewing help is not using an item in the live game. Keep the current level/budget,
            // but let this isolated replay demonstrate tools before gameplay unlocks them.
            model = natural ? new RotationBattleSimulation(document, rules, state, catalog)
                : RotationBattleSimulation.CreateItemDemonstration(document, rules, state, catalog);
            var initial = model.Snapshot;
            var steps = new List<RotationPauseDemoStep>();
            string Numbers(RotationRunState value) => "生命 " + value.lives + "  次数 "
                + (document.levels[stage].Drops + value.extraDrops - value.dropsUsed) + "  目标完成 " + value.targetProgress;
            void Hold(float seconds, string label, bool active = true)
                => steps.Add(new RotationPauseDemoStep(new RotationBoardFrame(model, showActive: active), seconds, label + "\n" + Numbers(model.Snapshot)));
            void Events()
            {
                foreach (var entry in model.Events)
                {
                    if (entry.Kind == RotationBattleEventKind.Lose) throw new InvalidOperationException("Teaching scene failed: " + id);
                    if (entry.Kind == RotationBattleEventKind.Complete || entry.Kind == RotationBattleEventKind.Phase) continue;
                    var compact = entry.Kind == RotationBattleEventKind.Compact ? new RotationCompactTimeline(entry) : null;
                    float seconds = entry.Kind == RotationBattleEventKind.Effect ? .7f : Math.Max(.25f, duration(entry.Kind));
                    if (compact != null) seconds = Math.Max(seconds, compact.Steps * motion.compactStepSeconds);
                    var shown = entry.Kind == RotationBattleEventKind.Lock
                        ? new RotationBattleEvent(RotationBattleEventKind.Effect, entry.After, entry.After, target: entry.Target) : entry;
                    string label = entry.Kind == RotationBattleEventKind.Clear ? "消除 +" + entry.Points
                        : entry.Kind == RotationBattleEventKind.Rotate ? "结构旋转"
                        : entry.Kind == RotationBattleEventKind.Spread ? "沿外围补充"
                        : entry.Kind == RotationBattleEventKind.Compact ? "结构收拢"
                        : entry.Kind == RotationBattleEventKind.Lock ? "方块落地" : "效果触发";
                    // Final operation totals are shown only after all intermediate events have played.
                    steps.Add(new RotationPauseDemoStep(new RotationBoardFrame(model, shown), seconds, label, compact: compact));
                }
            }
            void Drop()
            {
                int rows = 0;
                while (model.TryMoveActiveDown()) rows++;
                float seconds = Math.Min(motion.rapidMaxSeconds, motion.rapidBaseSeconds + rows * motion.rapidPerCellSeconds);
                steps.Add(new RotationPauseDemoStep(new RotationBoardFrame(model), seconds, "投放方块", rows));
                if (!model.Execute(RotationBattleCommand.HardDrop)) throw new InvalidOperationException("Demo drop rejected: " + id);
                Events();
            }
            Hold(.6f, natural ? "随机投放：" + entry.Name : "使用前");
            if (!natural)
            {
                if (!model.TryUseItem(id)) throw new InvalidOperationException("Demo item rejected: " + id);
                if (item.Effect == RotationItemEffect.Spread || item.Effect == RotationItemEffect.Bomb || item.Effect == RotationItemEffect.Trim) Events();
                else Hold(.7f, item.Special ? "已改造 · 本次投放消耗 " + (1 + item.Cost) + " 次" : "使用后");
            }
            if (natural || item.Special || item.Effect == RotationItemEffect.Column)
            {
                Drop();
                if (item?.Effect == RotationItemEffect.Diamond)
                {
                    Hold(.9f, "已落地，等待消除触发奖励", false);
                    while (model.Snapshot.current != null && model.Snapshot.current.y > 6 && model.TryMoveActiveDown()) { }
                    Drop();
                    if (!model.Events.Any(e => e.Kind == RotationBattleEventKind.Clear))
                        throw new InvalidOperationException("Reward demo must include a later clear: " + id);
                }
            }
            Hold(1.5f, "演示结果", false);
            return new RotationPauseDemoClip(steps, initial, model.Snapshot);
        }
    }
}
