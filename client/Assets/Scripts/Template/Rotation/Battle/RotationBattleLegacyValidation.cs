using System;
using System.Collections.Generic;
using System.Linq;
using Rotation.Levels;

namespace Rotation.Battle
{
    public sealed partial class RotationBattleSimulation
    {
        internal void ValidateLegacyState(RotationRunState saved)
        {
            if (saved == null || saved.version != 1 || saved.levelIndex < 0 || saved.levelIndex >= levels.levels.Length)
                throw new FormatException("存档关卡或版本无效");
            if (!Enum.IsDefined(typeof(RotationTutorialStep), saved.tutorialStep)) throw new FormatException("新手引导步骤无效");
            if (saved.levelRevives < 0 || saved.challengeAdCounts < 0) throw new FormatException("存档埋点计数无效");
            ValidateItems(saved);
            bool tutorial = saved.tutorialStep != RotationTutorialStep.None;
            var level = tutorial ? TutorialLevel : levels.levels[saved.levelIndex];
            if (saved.axisTurns < 0 || saved.axisTurns > 3 || !level.AxisNeedsOrientation && saved.axisTurns != 0) throw new FormatException("存档转轴方向无效");
            var savedAxis = new HashSet<RotationCell>(level.AxisCells(saved.axisTurns));
            bool cementUnlocked = !tutorial && RotationShapes.IsCementLevel(saved.levelIndex);
            bool waterUnlocked = !tutorial && RotationShapes.IsWaterLevel(saved.levelIndex);
            if (!string.IsNullOrEmpty(saved.nextColor)
                    && !(cementUnlocked && RotationShapes.IsCement(saved.nextColor) || waterUnlocked && RotationShapes.IsWater(saved.nextColor))
                || !cementUnlocked && (saved.current?.IsCement == true || saved.failedPiece?.IsCement == true
                    || saved.board != null && saved.board.Any(c => c?.IsCement == true))
                || !waterUnlocked && (saved.current?.IsWater == true || saved.failedPiece?.IsWater == true
                    || saved.board != null && saved.board.Any(c => c?.IsWater == true)))
                throw new FormatException("存档特殊方块无效");
            if (saved.phaseIndex < 0 || saved.phaseIndex >= level.phases.Length || saved.levelId != level.id || saved.phaseId != level.phases[saved.phaseIndex].id
                || saved.board == null || saved.bag == null || saved.bag.Count > 7 || saved.bag.Any(t => !RotationShapes.IsType(t))
                || !RotationShapes.IsType(saved.next) || saved.lives < 0 || saved.lives > rules.InitialLives
                || saved.levelScore < 0 || saved.totalScore < saved.levelScore || saved.extraDrops < 0
                || (long)level.Drops + saved.extraDrops > int.MaxValue || saved.dropsUsed < 0 || saved.dropsUsed > (long)level.Drops + saved.extraDrops
                || saved.chain < 0 || saved.clearStreak < 0 || saved.pieceSerial < 1 || saved.nextCellId < 1
                || !Enum.IsDefined(typeof(RotationRunStatus), saved.status)) throw new FormatException("存档状态无效");
            var positions = new HashSet<RotationCell>(); var ids = new HashSet<int>();
            foreach (var cell in saved.board)
                if (cell == null || (!rules.InBounds(cell.x, cell.y) && (saved.status != RotationRunStatus.Lost
                    || Math.Abs((long)cell.x) > MaxRotatedCoordinate || Math.Abs((long)cell.y) > MaxRotatedCoordinate)) || savedAxis.Contains(cell.Position)
                    || (!RotationShapes.IsType(cell.color) && !cell.IsCement && !cell.IsWater)
                    || (cell.IsCement || cell.IsWater) && (cell.mirror || cell.diamondMultiplier != 0 || !string.IsNullOrEmpty(cell.effectId))
                    || cell.id <= 0 || cell.id >= saved.nextCellId || !ids.Add(cell.id) || !positions.Add(cell.Position)) throw new FormatException("存档棋盘无效");
            if (saved.failedPiece != null && (saved.status != RotationRunStatus.Lost || !ValidPieceShape(saved.failedPiece)))
                throw new FormatException("存档失败方块无效");
            if (saved.status == RotationRunStatus.Playing)
            {
                var piece = saved.current;
                if (piece == null || !ValidPieceShape(piece)
                    || saved.lives == 0 || saved.dropsUsed >= (long)level.Drops + saved.extraDrops || saved.levelScore >= level.Goal)
                    throw new FormatException("存档当前方块无效");
                if (Cells(piece).Any(c => !rules.InBounds(c.x, c.y)
                    || savedAxis.Contains(c.Position) || positions.Contains(c.Position))) throw new FormatException("存档当前方块发生重叠");
            }
            else if (saved.current != null || !tutorial && saved.status != RotationRunStatus.Lost && saved.levelScore < level.Goal
                || saved.status == RotationRunStatus.Won && saved.levelIndex != levels.levels.Length - 1
                || !tutorial && saved.status == RotationRunStatus.LevelComplete && saved.levelIndex == levels.levels.Length - 1)
                throw new FormatException("存档结算状态无效");
            ValidateTutorialState(saved);
        }
    }
}
