using System;
using System.Collections.Generic;
using System.Linq;
using Rotation.Levels;

namespace Rotation.Battle
{
    public enum RotationOnboardingCoach
    {
        None,
        RotatePiece,
        AlignBestSpot,
        TorqueTurn,
        UseBomb,
        UseTrim,
        UseSpread
    }

    internal readonly struct RotationPlacementHint
    {
        public readonly bool Valid;
        public readonly RotationCell[] Cells;
        public readonly bool NeedsRotation;
        public readonly bool IsAligned;
        public readonly int TargetX;

        public RotationPlacementHint(RotationCell[] cells, bool needsRotation, bool isAligned, int targetX)
        {
            Valid = cells != null && cells.Length > 0;
            Cells = cells ?? Array.Empty<RotationCell>();
            NeedsRotation = needsRotation;
            IsAligned = isAligned;
            TargetX = targetX;
        }
    }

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

        public const int OnboardingLevelCount = 5;

        private int cachedHintSerial = -1, cachedHintLevel = -1, cachedHintPhase = -1, cachedHintTurns = -1, cachedHintBoardCount = -1;
        private bool cachedHintValid;
        private RotationCell[] cachedHintShape;
        private RotationCell[] cachedHintCells = Array.Empty<RotationCell>();
        private int onboardingItemUsedLevel = -1;
        private byte[] hintEnclosureMarks = Array.Empty<byte>();
        private int[] hintEnclosureQueue = Array.Empty<int>();
        private readonly List<RotationCell> hintEmptyActive = new List<RotationCell>(0);
        // Scratch buffers belong to this model and are reused between candidate placements.
        private readonly HashSet<RotationCell> hintSimOccupied = new HashSet<RotationCell>();
        private readonly HashSet<RotationCell> hintRotated = new HashSet<RotationCell>();
        private readonly HashSet<RotationCell> hintAxis = new HashSet<RotationCell>();
        private int onboardingTurnedLevel = -1;

        internal bool UsesOnboardingLevels => levels.levels.Length >= OnboardingLevelCount
            && levels.levels[1].id == "onboard-torque";

        internal static string OnboardingItem(int levelIndex) => levelIndex == 2 ? RotationItemCatalog.BombId
            : levelIndex == 3 ? RotationItemCatalog.SameColorId
            : levelIndex == 4 ? RotationItemCatalog.RefillId : null;

        internal bool IsQuickItemUnlocked(RotationItemDefinition item)
        {
            if (item == null || !catalog.IsUnlocked(item, state.levelIndex)) return false;
            if (!UsesOnboardingLevels || itemDemonstration) return true;
            if (item.Id == RotationItemCatalog.SameColorId) return state.levelIndex >= 3;
            if (item.Id == RotationItemCatalog.BombId) return state.levelIndex >= 2;
            if (item.Id == RotationItemCatalog.RefillId) return state.levelIndex >= 4;
            return true;
        }

        public bool IsOnboardingProtected => UsesOnboardingLevels && !IsTutorial && !itemDemonstration && !deadlockProbe
            && state.levelIndex >= 0 && state.levelIndex < OnboardingLevelCount;

        private string EffectivePhaseTorqueMode => IsTutorial || itemDemonstration ? string.Empty : CurrentLevel.EffectiveTorqueMode(state.phaseIndex);

        public int LockedTorqueDropsRemaining
        {
            get
            {
                if (IsTutorial || itemDemonstration) return 0;
                int levelLeft = CurrentLevel.lockTorqueDrops > 0 ? Math.Max(0, CurrentLevel.lockTorqueDrops - state.dropsUsed) : 0;
                int phaseDrops = Math.Max(0, state.dropsUsed - state.phaseStartDrops);
                int phaseLeft = CurrentPhase.lockTorqueDrops > 0 ? Math.Max(0, CurrentPhase.lockTorqueDrops - phaseDrops) : 0;
                return Math.Max(levelLeft, phaseLeft);
            }
        }

        public int LockedTorqueDropsTotal
        {
            get
            {
                if (IsTutorial || itemDemonstration) return 0;
                int levelLeft = CurrentLevel.lockTorqueDrops > 0 ? Math.Max(0, CurrentLevel.lockTorqueDrops - state.dropsUsed) : 0;
                int phaseDrops = Math.Max(0, state.dropsUsed - state.phaseStartDrops);
                int phaseLeft = CurrentPhase.lockTorqueDrops > 0 ? Math.Max(0, CurrentPhase.lockTorqueDrops - phaseDrops) : 0;
                if (levelLeft <= 0 && phaseLeft <= 0) return 0;
                return levelLeft >= phaseLeft ? CurrentLevel.lockTorqueDrops : CurrentPhase.lockTorqueDrops;
            }
        }

        public bool IsBoardTorqueLocked => EffectivePhaseTorqueMode == "locked"
            || LockedTorqueDropsRemaining > 0;
        public bool IsBoardCwOnly => EffectivePhaseTorqueMode == "cwOnly";
        public bool IsBoardCcwOnly => EffectivePhaseTorqueMode == "ccwOnly";

        internal int ResolveTorqueDirection(double meanX)
        {
            if (Math.Abs(meanX) < rules.TorqueThreshold) return 0;
            if (IsBoardCwOnly) return -1;
            if (IsBoardCcwOnly) return 1;
            return meanX >= rules.TorqueThreshold ? -1 : 1;
        }

        public int LevelSkyTheme => IsTutorial ? 0 : CurrentLevel.skyTheme;
        public string LevelSkyTopColor => IsTutorial ? string.Empty : CurrentLevel.skyTopColor;
        public string LevelSkyBottomColor => IsTutorial ? string.Empty : CurrentLevel.skyBottomColor;
        public string LevelDisplayName => IsTutorial ? TutorialLevel.name : CurrentLevel.name;
        public string DebutBannerMessage
        {
            get
            {
                if (IsTutorial || itemDemonstration || state.status != RotationRunStatus.Playing || state.dropsUsed > 0) return string.Empty;
                switch (CurrentLevel.id)
                {
                    case "sp-06-bar": return "金色横杆会跟着一起旋转，放两侧试试转动它！";
                    case "sp-07-l-hook": return "左侧已预置残局，借偏心旋转或3色连消快速清场！";
                    case "sp-08-wings": return "新机关【引爆雷】：方块贴近立刻3×3炸碎木箱并点亮进度！";
                    case "sp-09-bowl-water": return "新方块【水玻璃】：落地自动滑进缝隙，途经水玻璃一并带动！";
                    case "sp-10-ring": return "【水雷联动】：旋转或让水玻璃顺缝滑入，引爆深处地雷！";
                    case "sp-12-duck": return "本关去掉S/Z方块，每5步送【1×1补洞小豆】，配双雷爽消！";
                    case "sp-13-mines": return "【连环引爆雷】：引爆顶雷触发左右接力连爆，一击轰开木箱！";
                    case "sp-14-water-mines": return "新机关【单向激光砖】：紧贴射出横竖光束，随旋转改变朝向！";
                    case "sp-15-lock-torque": return "轴心已上锁：前5步稳稳打底，第6步自动破锁旋转！";
                    case "sp-16-rocket" when CurrentLevel.phases.Length > 1: return "【二阶段开启】：打穿底座展开箭体，迎接多阶段挑战！";
                    case "sp-17-cement-water": return "【水泥块】不可消除但可占格，巧用【水玻璃】绕过它！";
                    case "sp-18-windmill": return "【单向风车轴】：无论偏左或偏右，一律顺时针转90°！";
                    case "after-hours-21-mushroom" when CurrentLevel.phases.Length > 1: return "【三阶段 · 冰封破壳】：过阶段冲击波直接震碎外圈冰壳解冻彩块！";
                    case "after-hours-26-butterfly" when CurrentLevel.phases.Length > 1: return "【十字激光砖】：升级十字双向光束，紧贴瞬间横扫全盘！";
                    case "after-hours-31-paper-plane" when CurrentLevel.phases.Length > 1: return "【正反变向风车】：留意各阶段转轴光晕，顺时针与逆时针交替切换！";
                    default: return string.Empty;
                }
            }
        }

        public double EffectiveFallSeconds => !IsOnboardingProtected ? rules.FallSeconds
            : state.levelIndex < 3 ? rules.FallSeconds * 1.65
            : state.levelIndex < OnboardingLevelCount ? rules.FallSeconds * 1.30
            : rules.FallSeconds;

        internal void InvalidatePlacementHint()
        {
            cachedHintSerial = -1;
        }

        internal void MarkOnboardingItemUsed(string id)
        {
            if (IsOnboardingProtected && id == OnboardingItem(state.levelIndex))
                onboardingItemUsedLevel = state.levelIndex;
        }

        private void MarkOnboardingBoardTurned()
        {
            if (IsOnboardingProtected)
                onboardingTurnedLevel = state.levelIndex;
        }

        internal RotationPlacementHint GetPlacementHint()
        {
            if (!IsOnboardingProtected || state.status != RotationRunStatus.Playing || state.current == null)
                return default;
            EnsureBestPlacementCached();
            if (!cachedHintValid) return default;
            bool sameShape = SameNormalizedShape(state.current.shape, cachedHintShape, out int curMinX);
            int hintMinX = int.MaxValue;
            for (int i = 0; i < cachedHintCells.Length; i++) hintMinX = Math.Min(hintMinX, cachedHintCells[i].x);
            int targetX = hintMinX - curMinX;
            bool aligned = sameShape && state.current.x == targetX;
            return new RotationPlacementHint(cachedHintCells, !sameShape, aligned, targetX);
        }

        public RotationOnboardingCoach ActiveOnboardingCoach
        {
            get
            {
                if (!IsOnboardingProtected || state.status != RotationRunStatus.Playing || state.current == null)
                    return RotationOnboardingCoach.None;
                if (RescueHintSlot == 0 && CanUseItemAt(0)) return RotationOnboardingCoach.UseTrim;
                if (RescueHintSlot == 1 && CanUseItemAt(1)) return RotationOnboardingCoach.UseBomb;
                if (RescueHintSlot == 2 && CanUseItemAt(2)) return RotationOnboardingCoach.UseSpread;
                if (onboardingItemUsedLevel != state.levelIndex)
                {
                    if (state.levelIndex == 2 && CanUseItem(RotationItemCatalog.BombId))
                        return RotationOnboardingCoach.UseBomb;
                    if (state.levelIndex == 3 && CanUseItem(RotationItemCatalog.SameColorId))
                        return RotationOnboardingCoach.UseTrim;
                    if (state.levelIndex == 4 && CanUseItem(RotationItemCatalog.RefillId))
                        return RotationOnboardingCoach.UseSpread;
                }
                var hint = GetPlacementHint();
                if (state.levelIndex == 0 && state.dropsUsed < 2 && hint.Valid)
                    return hint.NeedsRotation ? RotationOnboardingCoach.RotatePiece
                        : !hint.IsAligned ? RotationOnboardingCoach.AlignBestSpot
                        : RotationOnboardingCoach.None;
                if (state.levelIndex == 1 && onboardingTurnedLevel != 1 && state.dropsUsed < 2 && hint.Valid && !hint.IsAligned)
                    return hint.NeedsRotation ? RotationOnboardingCoach.RotatePiece : RotationOnboardingCoach.TorqueTurn;
                return RotationOnboardingCoach.None;
            }
        }

        private static bool SameNormalizedShape(RotationCell[] a, RotationCell[] b, out int minAX)
        {
            minAX = 0;
            if (a == null || b == null || a.Length != b.Length || a.Length == 0) return false;
            int ax = int.MaxValue, ay = int.MaxValue, bx = int.MaxValue, by = int.MaxValue;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i].x < ax) ax = a[i].x;
                if (a[i].y < ay) ay = a[i].y;
                if (b[i].x < bx) bx = b[i].x;
                if (b[i].y < by) by = b[i].y;
            }
            minAX = ax;
            for (int i = 0; i < a.Length; i++)
            {
                var na = new RotationCell(a[i].x - ax, a[i].y - ay);
                bool found = false;
                for (int j = 0; j < b.Length; j++)
                    if (na.x == b[j].x - bx && na.y == b[j].y - by) { found = true; break; }
                if (!found) return false;
            }
            return true;
        }

        private void EnsureBestPlacementCached()
        {
            if (cachedHintSerial == state.pieceSerial && cachedHintLevel == state.levelIndex
                && cachedHintPhase == state.phaseIndex && cachedHintTurns == state.axisTurns
                && cachedHintBoardCount == state.board.Count)
                return;
            cachedHintSerial = state.pieceSerial;
            cachedHintLevel = state.levelIndex;
            cachedHintPhase = state.phaseIndex;
            cachedHintTurns = state.axisTurns;
            cachedHintBoardCount = state.board.Count;
            cachedHintValid = false;

            var piece = state.current;
            if (piece == null || piece.shape == null || piece.shape.Length == 0) return;

            var targets = RemainingTargets;
            var inside = new HashSet<RotationCell>(targets);
            var occupied = OccupiedBoard();
            var def = catalog.Get(piece.effectId);
            bool pieceRetainsTorque = def == null || def.RetainTorque;

            int maxTurns = piece.type == "O" ? 1 : 4;
            var candidateShape = (RotationCell[])piece.shape.Clone();
            var landed = new RotationCell[candidateShape.Length];
            double bestScore = double.NegativeInfinity;
            RotationCell[] bestShape = null;
            RotationCell[] bestCells = null;
            int rotOriginX = 0;

            for (int rot = 0; rot < maxTurns; rot++)
            {
                int startY = EntryHeight(candidateShape);
                if (rot == 0)
                {
                    if (!FitsInSet(candidateShape, 0, startY, occupied)) break;
                    rotOriginX = 0;
                }
                else
                {
                    for (int i = 0; i < candidateShape.Length; i++)
                        candidateShape[i] = new RotationCell(candidateShape[i].y, -candidateShape[i].x);
                    startY = EntryHeight(candidateShape);
                    bool rotatedFits = false;
                    foreach (int kick in RotationBattleGeometry.Kicks)
                    {
                        if (FitsInSet(candidateShape, rotOriginX + kick, startY, occupied))
                        {
                            rotOriginX += kick;
                            rotatedFits = true;
                            break;
                        }
                    }
                    if (!rotatedFits) break;
                }

                int minReachableX = rotOriginX;
                while (minReachableX > rules.MinX && FitsInSet(candidateShape, minReachableX - 1, startY, occupied))
                    minReachableX--;
                int maxReachableX = rotOriginX;
                while (maxReachableX < rules.MaxX && FitsInSet(candidateShape, maxReachableX + 1, startY, occupied))
                    maxReachableX++;

                for (int x = minReachableX; x <= maxReachableX; x++)
                {
                    int dropY = startY;
                    while (FitsInSet(candidateShape, x, dropY - 1, occupied)) dropY--;

                    bool attached = false;
                    double sumX = 0;
                    for (int i = 0; i < candidateShape.Length; i++)
                    {
                        var p = new RotationCell(candidateShape[i].x + x, candidateShape[i].y + dropY);
                        landed[i] = p;
                        sumX += p.x;
                        if (!attached)
                        {
                            foreach (var d in RotationBattleGeometry.Neighbours)
                                if (occupied.Contains(new RotationCell(p.x + d.x, p.y + d.y))) { attached = true; break; }
                        }
                    }
                    if (!attached) continue;

                    hintSimOccupied.Clear(); hintSimOccupied.UnionWith(occupied);
                    var simOccupied = hintSimOccupied;
                    for (int i = 0; i < landed.Length; i++) simOccupied.Add(landed[i]);

                    bool fillsContour = true;
                    foreach (var t in targets)
                        if (!simOccupied.Contains(t)) { fillsContour = false; break; }

                    int turnDir = 0;
                    if (!fillsContour && !IsBoardTorqueLocked && pieceRetainsTorque)
                    {
                        double meanX = sumX / landed.Length;
                        turnDir = meanX >= rules.TorqueThreshold ? -1 : meanX <= -rules.TorqueThreshold ? 1 : 0;
                    }

                    RotationCell[] postAxis = PresentationAxis;
                    if (turnDir != 0)
                    {
                        bool outOfBounds = false;
                        hintRotated.Clear();
                        var rotatedSet = hintRotated;
                        foreach (var c in state.board)
                        {
                            var rc = turnDir > 0 ? new RotationCell(-c.y, c.x) : new RotationCell(c.y, -c.x);
                            if (!rules.InBounds(rc.x, rc.y)) { outOfBounds = true; break; }
                            rotatedSet.Add(rc);
                        }
                        if (!outOfBounds)
                        {
                            for (int i = 0; i < landed.Length; i++)
                            {
                                var rc = turnDir > 0 ? new RotationCell(-landed[i].y, landed[i].x) : new RotationCell(landed[i].y, -landed[i].x);
                                if (!rules.InBounds(rc.x, rc.y)) { outOfBounds = true; break; }
                                rotatedSet.Add(rc);
                            }
                        }
                        if (outOfBounds) continue;
                        postAxis = CurrentLevel.AxisCells(state.axisTurns + turnDir);
                        foreach (var ax in postAxis) rotatedSet.Add(ax);
                        simOccupied = rotatedSet;

                        bool fillsAfterTurn = true;
                        foreach (var t in targets)
                            if (!simOccupied.Contains(t)) { fillsAfterTurn = false; break; }
                        if (fillsAfterTurn) fillsContour = true;
                    }

                    hintAxis.Clear(); hintAxis.UnionWith(postAxis);
                    var axisLookup = hintAxis;
                    int filledAfter = 0;
                    int outsideAfter = 0;
                    int outsideDistSum = 0;
                    int maxCoord = 0;
                    foreach (var c in simOccupied)
                    {
                        if (axisLookup.Contains(c)) continue;
                        int ext = Math.Max(Math.Abs(c.x), Math.Abs(c.y));
                        if (ext > maxCoord) maxCoord = ext;
                        if (inside.Contains(c)) filledAfter++;
                        else
                        {
                            outsideAfter++;
                            outsideDistSum += Math.Abs(c.x) + Math.Abs(c.y);
                        }
                    }

                    double score = filledAfter * 620.0
                        - outsideAfter * 250.0
                        - outsideDistSum * 35.0
                        - maxCoord * 45.0
                        - Math.Abs(x) * 2.0
                        - rot * 3.0;

                    if (fillsContour) score += 50000.0;
                    else
                    {
                        bool enclosed = RotationBattleGeometry.HasEnclosedTarget(
                            simOccupied, targets, rules, false, hintEmptyActive, ref hintEnclosureMarks, ref hintEnclosureQueue);
                        if (enclosed) score -= 25000.0;
                        int totalEmptyAfter = inside.Count - filledAfter;
                        int openAfter = CountTopAccessibleEmptyTargets(inside, simOccupied);
                        int roofedAfter = totalEmptyAfter - openAfter;
                        score -= roofedAfter * (IsBoardTorqueLocked ? 5000.0 : 950.0);
                    }

                    if (score > bestScore)
                    {
                        bestScore = score;
                        if (bestShape == null) bestShape = new RotationCell[candidateShape.Length];
                        if (bestCells == null) bestCells = new RotationCell[landed.Length];
                        Array.Copy(candidateShape, bestShape, candidateShape.Length);
                        Array.Copy(landed, bestCells, landed.Length);
                        cachedHintValid = true;
                    }
                }
            }

            if (cachedHintValid)
            {
                cachedHintShape = bestShape;
                cachedHintCells = bestCells;
            }
        }

        private bool FitsInSet(RotationCell[] shape, int x, int y, HashSet<RotationCell> occupied)
        {
            for (int i = 0; i < shape.Length; i++)
            {
                int px = shape[i].x + x, py = shape[i].y + y;
                if (!rules.InBounds(px, py) || occupied.Contains(new RotationCell(px, py))) return false;
            }
            return true;
        }

        private int CountTopAccessibleEmptyTargets(HashSet<RotationCell> inside, HashSet<RotationCell> occupied)
        {
            int count = 0;
            foreach (var t in inside)
            {
                if (occupied.Contains(t)) continue;
                bool blockedAbove = false;
                for (int y = t.y + 1; y <= rules.MaxY; y++)
                    if (occupied.Contains(new RotationCell(t.x, y))) { blockedAbove = true; break; }
                if (!blockedAbove) count++;
            }
            return count;
        }

        private void SetupOnboardingLevel()
        {
            if (!IsOnboardingProtected) return;
            onboardingItemUsedLevel = -1;
            onboardingTurnedLevel = -1;
            InvalidatePlacementHint();
            if (state.levelIndex < 0 || state.levelIndex >= OnboardingLevelCount) return;

            var axis = new HashSet<RotationCell>(PresentationAxis);
            var target = new HashSet<RotationCell>(CurrentPhase.cells);
            state.board.Clear();
            state.nextCellId = 1;

            void AddBoardCell(int x, int y, string color)
            {
                var pos = new RotationCell(x, y);
                if (!rules.InBounds(x, y) || axis.Contains(pos) || state.board.Any(c => c.x == x && c.y == y)) return;
                state.board.Add(new RotationBoardCell { id = state.nextCellId++, x = x, y = y, color = color });
            }

            switch (state.levelIndex)
            {
                case 0:
                    // Level 1: Unlock eccentric board rotation while teaching manual piece rotation.
                    // Pre-seed 16 cells of the 5x5 ring, leaving symmetric 1x4 side slots (-2,-1..2) and (2,-1..2):
                    // rotating Piece 1 ("I") vertical into a side slot spins the board 90° and brings the other
                    // 1x4 slot flat onto y=2 so Piece 2 ("I") clears all 24 targets smoothly.
                    foreach (var c in CurrentPhase.cells)
                    {
                        if ((c.x == -2 || c.x == 2) && c.y >= -1 && c.y <= 2) continue;
                        AddBoardCell(c.x, c.y, (c.x + c.y + 4) % 2 == 0 ? "L" : "J");
                    }
                    SetActivePiece("I", "I");
                    state.next = "I";
                    state.nextColor = null;
                    state.bag.Clear();
                    state.bag.AddRange(new[] { "O", "T", "L", "J" });
                    break;

                case 1:
                    // Level 2: Learn eccentric board torque spin!
                    if (target.Contains(new RotationCell(-2, 3)) && target.Contains(new RotationCell(0, -2)))
                    {
                        // Heart (26 cells): pre-seed the pre-image (under 90° CW turn) of Heart minus top-left 2x2 lobe
                        // (-2..-1, 2..3), plus floor support (2, -1) -> (1, -2), leaving right 2x2 slot (1..2, 0..1) open.
                        // Dropping Piece 1 ("O") at x=1 gives meanX = 1.5 >= TorqueThreshold (1.0), spinning 90° CW so
                        // Piece 2 ("O") at x=-2 completes all 26 Heart cells cleanly in 2 drops!
                        var topLeftLobe = new HashSet<RotationCell>
                            { new RotationCell(-2, 2), new RotationCell(-1, 2), new RotationCell(-2, 3), new RotationCell(-1, 3) };
                        var rightSlot = new HashSet<RotationCell>
                            { new RotationCell(1, 0), new RotationCell(2, 0), new RotationCell(1, 1), new RotationCell(2, 1) };
                        foreach (var c in CurrentPhase.cells)
                        {
                            if (topLeftLobe.Contains(c)) continue;
                            var pre = new RotationCell(-c.y, c.x);
                            if (rightSlot.Contains(pre)) continue;
                            string col = (c.x >= 0 && c.y <= 0) ? "L" : ((c.x + c.y + 8) % 2 == 0 ? "T" : "J");
                            AddBoardCell(pre.x, pre.y, col);
                        }
                        AddBoardCell(2, -1, "L");
                        SetActivePiece("O", "O");
                        state.next = "O";
                        state.nextColor = null;
                        state.bag.Clear();
                        state.bag.AddRange(new[] { "I", "T", "L", "J" });
                    }
                    else
                    {
                        var rightOpen = new HashSet<RotationCell>
                            { new RotationCell(2, -1), new RotationCell(2, 0), new RotationCell(2, 1), new RotationCell(2, 2) };
                        var leftRoofed = new HashSet<RotationCell>
                            { new RotationCell(-2, -2), new RotationCell(-2, -1), new RotationCell(-2, 0), new RotationCell(-2, 1) };
                        if (rightOpen.IsSubsetOf(target) && leftRoofed.IsSubsetOf(target))
                        {
                            foreach (var c in CurrentPhase.cells)
                            {
                                if (rightOpen.Contains(c) || leftRoofed.Contains(c)) continue;
                                AddBoardCell(c.x, c.y, (c.x + c.y) % 2 == 0 ? "L" : "T");
                            }
                            SetActivePiece("I", "I");
                            state.next = "I";
                            state.nextColor = null;
                            state.bag.Clear();
                            state.bag.AddRange(new[] { "O", "T", "L", "J" });
                        }
                    }
                    break;

                case 2:
                    // Level 3: Bomb clears eight yellow blocks outside the outline without crediting targets.
                    // On Cut Gem (27 cells), leave upper-right facet {(1,2),(2,2),(2,1),(3,1)} open so all 23 inner
                    // cells stay stationary during Bomb compaction, then one "Z" drop at x=2 clears all 27/27!
                    bool isGem = target.Contains(new RotationCell(0, -3));
                    string[] l3Colors = { "L", "J", "T", "I" };
                    int l3Idx = 0;
                    foreach (var p in CurrentPhase.cells)
                    {
                        bool leaveEmpty = isGem
                            ? ((p.y == 2 && p.x >= 1 && p.x <= 2) || (p.y == 1 && p.x >= 2 && p.x <= 3))
                            : (p.x >= 1 && p.x <= 2 && p.y >= 1 && p.y <= 2);
                        if (leaveEmpty) continue;
                        AddBoardCell(p.x, p.y, l3Colors[l3Idx++ % l3Colors.Length]);
                    }
                    var l3Outside = isGem
                        ? new[] {
                            new RotationCell(-4, 0), new RotationCell(-4, 1),
                            new RotationCell(-3, 2), new RotationCell(-3, -1),
                            new RotationCell(4, 0), new RotationCell(4, 1),
                            new RotationCell(3, 2), new RotationCell(3, -1) }
                        : new[] {
                            new RotationCell(-3, -1), new RotationCell(-3, 0),
                            new RotationCell(-3, 1), new RotationCell(-3, 2),
                            new RotationCell(3, -1), new RotationCell(3, 0),
                            new RotationCell(3, 1), new RotationCell(3, 2) };
                    foreach (var p in l3Outside)
                    {
                        if (!target.Contains(p)) AddBoardCell(p.x, p.y, "O");
                    }
                    SetActivePiece(isGem ? "Z" : "O", "O");
                    state.next = "L";
                    state.nextColor = null;
                    state.bag.Clear();
                    state.bag.AddRange(new[] { "J", "O", "I", "T" });
                    EnsureCurrentFitsAfterSeed();
                    break;

                case 3:
                    // Level 4: Debut of [Trim / 铲除] (10006). Seed 18 lower/middle cells of Mini Crown (26 cells)
                    // plus 8 obvious overhang blocks strictly outside the dashed contour!
                    string[] l4InnerColors = { "T", "J", "L", "I" };
                    int l4Idx = 0;
                    string[] trimColors = { "S", "L", "Z", "O" };
                    if (target.Contains(new RotationCell(-3, 3)))
                    {
                        foreach (var c in CurrentPhase.cells)
                        {
                            if (c.y <= 1)
                                AddBoardCell(c.x, c.y, l4InnerColors[l4Idx++ % l4InnerColors.Length]);
                        }
                        int addedCrownOut = 0;
                        foreach (var p in new[] {
                            new RotationCell(-4, 0), new RotationCell(4, 0),
                            new RotationCell(-4, 1), new RotationCell(4, 1),
                            new RotationCell(-3, -1), new RotationCell(3, -1),
                            new RotationCell(-1, -2), new RotationCell(1, -2) })
                        {
                            if (!target.Contains(p))
                            {
                                AddBoardCell(p.x, p.y, trimColors[addedCrownOut % trimColors.Length]);
                                addedCrownOut++;
                            }
                        }
                    }
                    else
                    {
                        for (int y = -2; y <= 0; y++)
                            for (int x = -2; x <= 2; x++)
                            {
                                if (x == 0 && y == 0) continue;
                                if (target.Contains(new RotationCell(x, y)))
                                    AddBoardCell(x, y, l4InnerColors[l4Idx++ % l4InnerColors.Length]);
                            }
                        foreach (var p in new[] { new RotationCell(-1, 1), new RotationCell(0, 1), new RotationCell(1, 1) })
                        {
                            if (target.Contains(p)) AddBoardCell(p.x, p.y, l4InnerColors[l4Idx++ % l4InnerColors.Length]);
                        }
                        int addedOutside = 0;
                        for (int r = 3; r <= 4 && addedOutside < 8; r++)
                        {
                            foreach (var p in new[] {
                                new RotationCell(-r, 0), new RotationCell(r, 0),
                                new RotationCell(-r, 1), new RotationCell(r, 1),
                                new RotationCell(-r, -1), new RotationCell(r, -1),
                                new RotationCell(0, -r), new RotationCell(1, -r) })
                            {
                                if (addedOutside >= 8) break;
                                if (!target.Contains(p))
                                {
                                    AddBoardCell(p.x, p.y, trimColors[addedOutside % trimColors.Length]);
                                    addedOutside++;
                                }
                            }
                        }
                    }
                    SetActivePiece("L", "L");
                    state.next = "J";
                    state.nextColor = null;
                    state.bag.Clear();
                    state.bag.AddRange(new[] { "L", "I", "O", "T" });
                    EnsureCurrentFitsAfterSeed();
                    break;

                case 4:
                    // Level 5: Debut of [Spread / 补充] (10008). Seed 5 inner core cells around the pivot inside
                    // Four-Leaf Clover (26 cells) so tapping Spread blooms 14 new blocks outward cleanly!
                    string[] coreColors = { "I", "O", "T", "L", "J" };
                    int coreIdx = 0;
                    foreach (var p in new[] {
                        new RotationCell(-1, -1), new RotationCell(0, -1), new RotationCell(1, -1),
                        new RotationCell(-1, 0), new RotationCell(1, 0) })
                    {
                        AddBoardCell(p.x, p.y, coreColors[coreIdx++ % coreColors.Length]);
                    }
                    SetActivePiece("I", "I");
                    state.next = "O";
                    state.nextColor = null;
                    state.bag.Clear();
                    state.bag.AddRange(new[] { "T", "L", "J", "I" });
                    EnsureCurrentFitsAfterSeed();
                    break;
            }
        }

        private void SetActivePiece(string type, string color)
        {
            var shape = RotationShapes.Get(type);
            state.current = new RotationPiece
            {
                type = type,
                color = color,
                shape = shape,
                x = 0,
                y = EntryHeight(shape)
            };
            EnsureCurrentFitsAfterSeed();
        }

        private void EnsureCurrentFitsAfterSeed()
        {
            if (state.current == null) return;
            state.current.x = 0;
            state.current.y = EntryHeight(state.current.shape);
            if (!Valid(Cells(state.current))) throw new InvalidOperationException("引导初始方块无法进入棋盘。");
        }
    }
}
