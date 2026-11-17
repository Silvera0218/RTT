using System;
using System.Collections.Generic;
using System.Linq;
using Rotation.Levels;

namespace Rotation.Battle
{
    /// <summary>Authored level zero; attachment, torque, rotation and clearing still use the battle model.</summary>
    public sealed partial class RotationBattleSimulation
    {
        private static readonly RotationLevelConfig TutorialLevel = CreateTutorialLevel();
        public bool IsTutorial => state.tutorialStep != RotationTutorialStep.None;
        public RotationTutorialStep TutorialStep => state.tutorialStep;
        public int TutorialRetries => state.tutorialRetries;

        // Share the instruction with input feedback, including recovery after overshooting the slot.
        internal RotationBattleCommand TutorialGuideCommand
        {
            get
            {
                if (TryGetTutorialCorrection(out var correction)) return correction;
                int targetX = TutorialStep == RotationTutorialStep.Rotate ? 1 : -1;
                return state.current.x < targetX ? RotationBattleCommand.Right
                    : state.current.x > targetX ? RotationBattleCommand.Left : RotationBattleCommand.HardDrop;
            }
        }

        internal bool TryGetTutorialCorrection(out RotationBattleCommand command)
        {
            command = RotationBattleCommand.HardDrop;
            var piece = state.current;
            if (!IsTutorial || Status != RotationRunStatus.Playing || piece == null) return false;
            // The dashed tutorial contour is smaller than the model's movement bounds.
            int minX = int.MaxValue, maxX = int.MinValue;
            foreach (var cell in PresentationTarget)
            { minX = Math.Min(minX, cell.x); maxX = Math.Max(maxX, cell.x); }
            int left = int.MaxValue, right = int.MinValue;
            foreach (var cell in piece.shape)
            { left = Math.Min(left, piece.x + cell.x); right = Math.Max(right, piece.x + cell.x); }
            if (right > maxX) { command = RotationBattleCommand.Left; return true; }
            if (left < minX) { command = RotationBattleCommand.Right; return true; }

            return false;
        }

        private static RotationLevelConfig CreateTutorialLevel()
        {
            var cells = new List<RotationCell>();
            for (int y = -2; y <= 2; y++)
                for (int x = -2; x <= 2; x++)
                    if (x != 0 || y != 0) cells.Add(new RotationCell(x, y));
            return new RotationLevelConfig { id = "tutorial-v1", name = "第0关 · 新手引导", phases = new[]
            {
                new RotationPhaseConfig { id = "tutorial-v1-outline", name = "补满这一圈", goal = 24, drops = 2, cells = cells.ToArray() }
            } };
        }

        public static RotationBattleSimulation CreateTutorial(RotationLevelDocument document, RotationBattleRules rules, RotationItemCatalog catalog = null)
        {
            var model = new RotationBattleSimulation(document, rules, 42u, catalog);
            if (!rules.InBounds(-2, -2) || !rules.InBounds(2, 7) || rules.TorqueThreshold > 1.5)
                throw new InvalidOperationException("当前场地或重心阈值无法运行固定新手残局。");
            model.state = new RotationRunState { version = 2, randomState = 42u, lives = rules.InitialLives,
                tutorialStep = RotationTutorialStep.Rotate, next = "O" };
            var colors = new[] { "L", "J", "S" };
            foreach (var cell in TutorialLevel.phases[0].cells)
            {
                if (cell.x <= -1 && cell.y >= -1 && cell.y <= 0 || cell.x >= 1 && cell.y >= 1) continue;
                model.state.board.Add(new RotationBoardCell { id = model.state.nextCellId++, x = cell.x, y = cell.y,
                    color = colors[(cell.x - cell.y + 6) % 3] });
            }
            model.InitializeItems(); model.UpdateIds(); model.Spawn();
            return model;
        }

        private void SpawnTutorialPiece()
        {
            state.current = new RotationPiece { type = "O", color = "O", shape = RotationShapes.Get("O"), y = SpawnHeight };
            state.next = "O"; state.pieceSerial++;
        }

        private bool RetryTutorialPlacement()
        {
            if (!IsTutorial) return false;
            int left = TutorialStep == RotationTutorialStep.Rotate ? 1 : -1;
            bool inside = state.current.shape.Length > 0;
            foreach (var cell in state.current.shape)
            {
                int x = state.current.x + cell.x, y = state.current.y + cell.y;
                if (x < left || x > left + 1 || y < 1 || y > 2) inside = false;
            }
            if (inside) return false;
            if (state.tutorialRetries < int.MaxValue) state.tutorialRetries++;
            SpawnTutorialPiece();
            Emit(RotationBattleEventKind.TutorialRetry, state.board);
            return true;
        }

        // A tutorial save must describe one of the three authored stable boards, never a normal run with a guide flag.
        private void ValidateTutorialState(RotationRunState saved)
        {
            if (saved.tutorialStep == RotationTutorialStep.None)
            {
                if (saved.tutorialRetries != 0) throw new FormatException("普通续局包含引导重试数据");
                return;
            }
            bool done = saved.tutorialStep == RotationTutorialStep.Done;
            int drops = saved.tutorialStep == RotationTutorialStep.Rotate ? 0 : done ? 2 : 1;
            if (saved.levelIndex != 0 || saved.phaseIndex != 0 || saved.tutorialRetries < 0
                || saved.status != (done ? RotationRunStatus.LevelComplete : RotationRunStatus.Playing)
                || saved.dropsUsed != drops || saved.extraDrops != 0 || saved.totalScore != 0 || saved.levelScore != 0
                || saved.lives != rules.InitialLives || saved.fallbackUsed
                || saved.failedPiece != null || saved.next != "O" || saved.bag.Count != 0
                || saved.inventory?.Count > 0
                || saved.board.Any(c => c.mirror || c.diamondMultiplier != 0 || !string.IsNullOrEmpty(c.effectId)))
                throw new FormatException("新手引导续局状态无效");
            var expected = new HashSet<RotationCell>();
            if (!done) foreach (var cell in TutorialLevel.phases[0].cells)
            {
                bool missing = drops == 0
                    ? cell.x <= -1 && cell.y >= -1 && cell.y <= 0 || cell.x >= 1 && cell.y >= 1
                    : cell.x >= -1 && cell.x <= 0 && cell.y >= 1;
                if (!missing) expected.Add(cell);
            }
            if (!expected.SetEquals(saved.board.Select(c => c.Position))) throw new FormatException("新手引导棋盘与步骤不匹配");
            if (!done && (saved.current.type != "O" || saved.current.color != "O" || !string.IsNullOrEmpty(saved.current.effectId)
                || !new HashSet<RotationCell>(RotationShapes.Get("O")).SetEquals(saved.current.shape)
                || saved.current.y > 6)) throw new FormatException("新手引导当前方块无效");
        }
    }
}
