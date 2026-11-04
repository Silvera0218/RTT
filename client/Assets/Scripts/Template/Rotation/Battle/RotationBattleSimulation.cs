using System;
using System.Collections.Generic;
using System.Linq;
using Rotation.Levels;

namespace Rotation.Battle
{
    /// <summary>v5 ordinary-block model. A command always finishes all model settlement before returning.</summary>
    public sealed partial class RotationBattleSimulation
    {
        private readonly RotationLevelDocument levels;
        private readonly RotationBattleRules rules;
        private readonly List<RotationBattleEvent> events = new List<RotationBattleEvent>();
        private readonly HashSet<RotationCell> collision = new HashSet<RotationCell>();
        private readonly HashSet<int> scoreColorIds = new HashSet<int>();
        private readonly List<RotationBoardCell> compactOrder = new List<RotationBoardCell>();
        private readonly List<RotationCompactStep> compactSteps = new List<RotationCompactStep>();
        private readonly HashSet<RotationCell> compactContour = new HashSet<RotationCell>();
        private readonly Dictionary<int, int> compactGroupHeads = new Dictionary<int, int>();
        private int[] compactGroupNext = Array.Empty<int>();
        private static readonly Comparison<RotationBoardCell> CompactComparison = CompareCompact;
        private RotationRunState state;
        private bool resolving;
        private int pendingPhase = -1;
        private enum Settlement { None, Clear, Rotate }
        private Settlement settlement;
        public RotationRunState Snapshot => state.Clone();
        // Borrowed only by synchronous presenters in this assembly. Never mutate or retain for replay/save.
        internal RotationRunState PresentationState => state;
        internal RotationCell[] PresentationAxis => CurrentLevel.AxisCells(state.axisTurns);
        private HashSet<RotationCell> OccupiedBoard() => new HashSet<RotationCell>(state.board.Select(c => c.Position).Concat(PresentationAxis));
        internal RotationCell[] PresentationTarget => CurrentPhase.cells;
        internal int BoardCapacity => checked((rules.MaxX - rules.MinX + 1) * (rules.MaxY - rules.MinY + 1) - 1);
        internal int OutlineCapacity
        {
            get
            {
                int cells = IsTutorial ? TutorialLevel.phases[0].cells.Length : 0;
                foreach (var level in levels.levels)
                    foreach (var phase in level.phases) cells = Math.Max(cells, phase.cells.Length);
                return checked(cells * 4);
            }
        }
        public RotationRunStatus Status => state.status;
        public int Lives => state.lives;
        public int PieceSerial => state.pieceSerial;
        public IReadOnlyList<RotationBattleEvent> Events => events;
        public RotationLevelConfig Level => CurrentLevel.Clone();
        public RotationCell[] Target => (RotationCell[])CurrentPhase.cells.Clone();
        public int Goal => CurrentLevel.Goal;
        public int DropsRemaining => Math.Max(0, checked(CurrentLevel.Drops + state.extraDrops) - state.dropsUsed);
        public int SpawnHeight
        {
            get
            {
                if (IsTutorial) return 6;
                int maximum = int.MinValue;
                foreach (var cell in CurrentPhase.cells) maximum = Math.Max(maximum, cell.y);
                return Math.Min(rules.MaxY - 2, Math.Max(11, Math.Min(rules.MaxY - 2, 8 + maximum)) + 2);
            }
        }
        private RotationLevelConfig CurrentLevel => IsTutorial ? TutorialLevel : levels.levels[state.levelIndex];
        private RotationPhaseConfig CurrentPhase => CurrentLevel.phases[state.phaseIndex];
        private long MaxRotatedCoordinate => Math.Max(Math.Max(Math.Abs((long)rules.MinX), Math.Abs((long)rules.MaxX)),
            Math.Max(Math.Abs((long)rules.MinY), Math.Abs((long)rules.MaxY)));

        public RotationBattleSimulation(RotationLevelDocument document, RotationBattleRules rules, uint seed, RotationItemCatalog catalog = null)
        {
            RotationLevelValidator.Validate(document).ThrowIfInvalid();
            this.catalog = catalog ?? RotationItemCatalog.Empty;
            levels = document.Clone(); this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
            collision.EnsureCapacity(BoardCapacity + 1);
            compactOrder.Capacity = BoardCapacity + 32;
            state = new RotationRunState { randomState = seed, lives = rules.InitialLives, bag = new List<string> { "L", "L" } };
            InitializeItems(); UpdateIds(); state.next = Take(); Spawn();
        }
        public RotationBattleSimulation(RotationLevelDocument document, RotationBattleRules rules, RotationRunState saved, RotationItemCatalog catalog = null)
            : this(document, rules, saved?.randomState ?? 0, catalog)
        {
            ValidateState(saved); state = saved.Clone(); InitializeItems(); events.Clear();
        }
        // Save validation borrows the save service's immutable config; it does not create a game, spawn a piece or copy levels.
        private RotationBattleSimulation(RotationLevelDocument document, RotationBattleRules rules, RotationItemCatalog catalog)
        {
            levels = document; this.rules = rules; this.catalog = catalog ?? RotationItemCatalog.Empty;
        }
        internal static RotationBattleSimulation CreateSaveValidator(RotationLevelDocument document, RotationBattleRules rules, RotationItemCatalog catalog)
            => new RotationBattleSimulation(document, rules, catalog);
        internal RotationRunState ValidateAndNormalize(RotationRunState saved)
        {
            ValidateState(saved);
            var previous = state;
            try { state = saved; InitializeItems(); return saved; }
            finally { state = previous; }
        }
        public bool Execute(RotationBattleCommand command)
        {
            events.Clear();
            if (state.status != RotationRunStatus.Playing || state.current == null) return false;
            if (IsTutorial && (command == RotationBattleCommand.Down || command == RotationBattleCommand.Rotate)) return false;
            switch (command)
            {
                case RotationBattleCommand.Left: return Move(-1, 0);
                case RotationBattleCommand.Right: return Move(1, 0);
                case RotationBattleCommand.Rotate: return RotatePiece();
                case RotationBattleCommand.Down:
                    if (Move(0, -1)) return true;
                    Lock(); break;
                case RotationBattleCommand.HardDrop:
                    while (Move(0, -1)) { }
                    Lock(); break;
                default: throw new ArgumentOutOfRangeException(nameof(command));
            }
            Resolve(); return true;
        }
        /// <summary>Moves one collision-checked row without locking, spawning, spending a drop or settling.</summary>
        public bool TryMoveActiveDown()
        {
            events.Clear();
            return state.status == RotationRunStatus.Playing && state.current != null && Move(0, -1);
        }
        public bool AdvanceLevel() => AdvanceLevel(out _);
        internal bool AdvanceLevel(out string rewardId)
        {
            rewardId = null;
            events.Clear();
            if (IsTutorial || state.status != RotationRunStatus.LevelComplete) return false;
            rewardId = GrantStageItem();
            state.levelIndex++; state.phaseIndex = 0; state.axisTurns = 0;
            if (state.nextGiant && !RotationShapes.IsGiantLevel(state.levelIndex)
                || RotationShapes.IsCement(state.nextColor) && !RotationShapes.IsCementLevel(state.levelIndex)
                || RotationShapes.IsWater(state.nextColor) && !RotationShapes.IsWaterLevel(state.levelIndex))
            { state.nextGiant = false; state.nextColor = null; }
            state.board.Clear(); state.current = state.failedPiece = null; state.extraDrops = 0;
            state.dropsUsed = state.levelScore = state.chain = state.clearStreak = 0;
            state.fallbackUsed = false; state.reason = null; state.status = RotationRunStatus.Playing;
            UpdateIds(); Spawn(); Resolve(); return true;
        }
        public RotationBoardCell[] ActiveCells() => Cells(state.current);
        public bool TryRevive()
        {
            events.Clear();
            if (IsTutorial || state.status != RotationRunStatus.Lost) return false;
            int extraDrops = checked(state.extraDrops + rules.ReviveExtraDrops);
            // Validate the combined budget before changing any board cells.
            checked { _ = CurrentLevel.Drops + extraDrops; }
            state.extraDrops = extraDrops;
            state.lives = rules.InitialLives;
            var occupied = OccupiedBoard();
            foreach (var p in CurrentPhase.cells)
            {
                if (occupied.Contains(p)) continue;
                string color = state.board.FirstOrDefault(c => !c.IsCement && !c.IsWater && Math.Abs(c.x - p.x) + Math.Abs(c.y - p.y) == 1)?.color ?? "O";
                state.board.Add(new RotationBoardCell { id = state.nextCellId++, x = p.x, y = p.y, color = color });
                occupied.Add(p);
            }
            if (!Valid(state.board, true)) RepackRadially();
            var restored = state.failedPiece?.Clone();
            if (restored != null) { restored.x = 0; restored.y = Math.Min(SpawnHeight, rules.MaxY - restored.shape.Max(c => c.y)); }
            var entry = restored ?? CreateNextPiece();
            var entryCells = new HashSet<RotationCell>(Cells(entry).Select(c => c.Position));
            if (state.board.Any(c => entryCells.Contains(c.Position)))
            {
                RemoveBoardCells(c => entryCells.Contains(c.Position)); RepackRadially();
            }
            RemoveBoardCells(c => entryCells.Contains(c.Position));
            state.status = RotationRunStatus.Playing; state.reason = null; state.failedPiece = state.current = null;
            state.chain = state.clearStreak = 0; settlement = Settlement.None; pendingPhase = -1;
            if (!CheckClear())
            {
                if (restored != null) { state.current = restored; state.pieceSerial++; }
                else Spawn();
            }
            Resolve(); return true;
        }
        // v5 On: assign nearest old cells to the innermost positions with stable tie breaking.
        private void RepackRadially()
        {
            var positions = new List<RotationCell>();
            for (int y = rules.MinY; y <= rules.MaxY; y++)
                for (int x = rules.MinX; x <= rules.MaxX; x++)
                    if (!PresentationAxis.Contains(new RotationCell(x, y))) positions.Add(new RotationCell(x, y));
            var axis = new HashSet<RotationCell>(PresentationAxis);
            foreach (var group in state.board.Where(c => c.giantGroup > 0).GroupBy(c => c.giantGroup).ToArray())
                if (group.Any(c => !rules.InBounds(c.x, c.y) || axis.Contains(c.Position)))
                    foreach (var cell in group) cell.giantGroup = 0;
            bool FixedCell(RotationBoardCell c) => (c.IsCement || c.giantGroup > 0) && rules.InBounds(c.x, c.y) && !axis.Contains(c.Position);
            var remaining = state.board.Where(c => !FixedCell(c)).ToList();
            var packed = state.board.Where(FixedCell).ToList();
            var reserved = new HashSet<RotationCell>(packed.Select(c => c.Position));
            positions.RemoveAll(p => reserved.Contains(p));
            foreach (var p in positions.OrderBy(p => Math.Abs(p.x) + Math.Abs(p.y)).ThenBy(p => p.x * p.x + p.y * p.y)
                .ThenByDescending(p => p.y).ThenBy(p => p.x).Take(remaining.Count).ToArray())
            {
                var cell = remaining.OrderBy(c => (long)(c.x - p.x) * (c.x - p.x) + (long)(c.y - p.y) * (c.y - p.y)).First();
                remaining.Remove(cell); cell.x = p.x; cell.y = p.y; packed.Add(cell);
            }
            state.board = packed;
        }
        public RotationBoardCell[] Ghost()
        {
            if (state.current == null) return Array.Empty<RotationBoardCell>();
            return Cells(state.current, 0, -DropDistance());
        }
        private void PrepareCollision()
        {
            collision.Clear();
            foreach (var cell in PresentationAxis) collision.Add(cell);
            foreach (var cell in state.board) collision.Add(cell.Position);
        }
        private bool Fits(RotationCell[] shape, int x, int y)
        {
            for (int i = 0; i < shape.Length; i++)
            {
                int px = shape[i].x + x, py = shape[i].y + y;
                if (!rules.InBounds(px, py) || collision.Contains(new RotationCell(px, py))) return false;
            }
            return true;
        }
        internal int DropDistance()
        {
            var piece = state.current;
            if (piece == null) return 0;
            PrepareCollision();
            int distance = 0;
            while (Fits(piece.shape, piece.x, piece.y - distance - 1)) distance++;
            return distance;
        }
        internal int FillPieceCells(RotationBoardCell[] buffer, bool ghost = false)
        {
            var piece = state.current;
            if (piece == null) return 0;
            int offset = ghost ? DropDistance() : 0;
            for (int i = 0; i < piece.shape.Length; i++)
            {
                var cell = buffer[i];
                cell.x = piece.shape[i].x + piece.x;
                cell.y = piece.shape[i].y + piece.y - offset;
                cell.color = piece.color; cell.effectId = piece.effectId;
                cell.giantGroup = piece.giant ? i / 4 + 1 : 0;
            }
            return piece.shape.Length;
        }
        private RotationBoardCell[] Cells(RotationPiece piece, int dx = 0, int dy = 0) => piece == null
            ? Array.Empty<RotationBoardCell>() : piece.shape.Select((c, i) => new RotationBoardCell
            { x = c.x + piece.x + dx, y = c.y + piece.y + dy, color = piece.color, effectId = piece.effectId, giantGroup = piece.giant ? i / 4 + 1 : 0 }).ToArray();
        private bool Valid(IEnumerable<RotationBoardCell> cells, bool ignoreBoard = false)
        {
            var occupied = ignoreBoard ? new HashSet<RotationCell>(PresentationAxis) : OccupiedBoard();
            return cells.All(c => rules.InBounds(c.x, c.y) && !occupied.Contains(c.Position));
        }
        private bool Move(int x, int y)
        {
            PrepareCollision();
            if (!Fits(state.current.shape, state.current.x + x, state.current.y + y)) return false;
            state.current.x += x; state.current.y += y; return true;
        }
        private bool RotatePiece()
        {
            // O is invariant under rotation. Rotating its offsets around (0,0) would shift the square.
            if (state.current.type == "O") return false;
            var piece = state.current;
            PrepareCollision();
            foreach (int kick in RotationBattleGeometry.Kicks)
            {
                bool fits = true;
                foreach (var cell in piece.shape)
                {
                    int x = cell.y + piece.x + kick, y = -cell.x + piece.y;
                    if (!rules.InBounds(x, y) || collision.Contains(new RotationCell(x, y))) { fits = false; break; }
                }
                if (!fits) continue;
                piece.x += kick;
                for (int i = 0; i < piece.shape.Length; i++) piece.shape[i] = new RotationCell(piece.shape[i].y, -piece.shape[i].x);
                return true;
            }
            return false;
        }
        private double PieceRandom()
        {
            state.randomState = unchecked(state.randomState * 1664525u + 1013904223u);
            return state.randomState / 4294967296.0;
        }
        private string Take()
        {
            state.nextGiant = false; state.nextColor = null;
            if (!IsTutorial)
            {
                if (RotationShapes.IsWaterLevel(state.levelIndex))
                {
                    if (PieceRandom() < 1.0 / RotationShapes.WaterChanceDenominator)
                        state.nextColor = RotationShapes.WaterColor;
                }
                else if (RotationShapes.IsCementLevel(state.levelIndex))
                {
                    if (PieceRandom() < 1.0 / RotationShapes.CementChanceDenominator)
                        state.nextColor = RotationShapes.CementColor;
                }
                else if (RotationShapes.IsGiantLevel(state.levelIndex)
                    && PieceRandom() < 1.0 / RotationShapes.GiantChanceDenominator)
                {
                    state.nextGiant = true;
                    string giantType = PieceRandom() < .5 ? "T" : "O";
                    state.nextColor = RotationShapes.Types[(int)(PieceRandom() * RotationShapes.Types.Length)];
                    return giantType;
                }
            }
            if (state.bag.Count == 0)
            {
                state.bag.AddRange(RotationShapes.Types);
                for (int i = state.bag.Count - 1; i > 0; i--)
                {
                    state.randomState = unchecked(state.randomState * 1664525u + 1013904223u);
                    int j = (int)(state.randomState / 4294967296.0 * (i + 1));
                    string value = state.bag[i]; state.bag[i] = state.bag[j]; state.bag[j] = value;
                }
            }
            string type = state.bag[0]; state.bag.RemoveAt(0); return type;
        }
        private RotationPiece CreateNextPiece()
        {
            var shape = RotationShapes.Get(state.next, state.nextGiant);
            return new RotationPiece { type = state.next, giant = state.nextGiant,
                color = !string.IsNullOrEmpty(state.nextColor) ? state.nextColor : state.next, shape = shape,
                y = Math.Min(SpawnHeight, rules.MaxY - shape.Max(c => c.y)) };
        }
        private void Spawn()
        {
            if (state.status != RotationRunStatus.Playing) return;
            if (IsTutorial) { SpawnTutorialPiece(); return; }
            if (DropsRemaining == 0) { CheckDropLimit(); return; }
            state.current = CreateNextPiece();
            state.next = Take(); state.pieceSerial++;
            if (!Valid(Cells(state.current))) Fail("进料口被堵住了");
        }
        private void Lock()
        {
            if (RetryTutorialPlacement()) return;
            if (CheckDropLimit()) return;
            var piece = state.current;
            var definition = catalog.Get(piece.effectId);
            if (definition?.Effect == RotationItemEffect.Heavy) { LockHeavy(piece, definition); return; }
            var cells = Cells(piece); state.current = null; state.chain = 0;
            var occupied = OccupiedBoard();
            bool attached = cells.Any(c => RotationBattleGeometry.Neighbours.Any(d => occupied.Contains(new RotationCell(c.x + d.x, c.y + d.y))));
            var before = state.board.Select(c => c.Clone()).ToArray();
            if (attached)
            {
                state.dropsUsed = checked(state.dropsUsed + 1 + (definition?.Cost ?? 0));
                int groupBase = state.nextCellId;
                foreach (var c in cells) { if (c.giantGroup > 0) c.giantGroup = groupBase + (c.giantGroup - 1) * 4; c.id = state.nextCellId++; state.board.Add(c); }
                Emit(RotationBattleEventKind.Lock, before, cells);
                bool compact = ApplyLandingEffect(cells, definition);
                if (piece.IsWater) Compact();
                double meanX = cells.Average(c => (double)c.x);
                int direction = definition != null && !definition.RetainTorque ? 0 : meanX >= rules.TorqueThreshold ? -1 : meanX <= -rules.TorqueThreshold ? 1 : 0;
                if (compact && direction == 0)
                {
                    settlement = Settlement.Clear;
                    return;
                }
                if (compact) Compact();
                if (CheckClear(definition?.Effect == RotationItemEffect.Mirror ? RotationClearSource.Glass : RotationClearSource.Perfect) || Complete()) return;
                if (direction != 0)
                {
                    RotateBoard(direction); return;
                }
            }
            else
            {
                if (definition != null) state.dropsUsed = checked(state.dropsUsed + 1 + definition.Cost);
                state.lives--; state.clearStreak = 0; Emit(RotationBattleEventKind.Miss, before, cells);
                if (state.lives == 0) { Fail("落空次数用尽：把落点对准转轴或已有结构"); return; }
            }
            state.clearStreak = 0; Spawn();
        }
        private bool CheckClear(RotationClearSource source = RotationClearSource.Perfect)
        {
            if (state.status != RotationRunStatus.Playing) return false;
            var inside = new HashSet<RotationCell>(CurrentPhase.cells);
            var occupied = OccupiedBoard();
            if (!inside.IsSubsetOf(occupied)) return false;
            var removed = new HashSet<RotationCell>(inside);
            foreach (var line in RotationBattleGeometry.Lines(state.board, rules.LineMinimum))
                if (line.Any(c => inside.Contains(c.Position))) foreach (var c in line) removed.Add(c.Position);
            foreach (var group in RotationBattleGeometry.ColorGroups(state.board))
                if (RotationBattleGeometry.LogicalBlockCount(group) >= rules.ConnectedMinimum && group.Any(c => inside.Contains(c.Position)) && group.Any(c => !inside.Contains(c.Position)))
                    foreach (var c in group) removed.Add(c.Position);
            var cells = state.board.Where(c => !c.IsCement && removed.Contains(c.Position)).ToArray();
            if (cells.Length == 0) return false;
            var before = state.board.Select(c => c.Clone()).ToArray();
            RemoveBoardCells(c => !c.IsCement && removed.Contains(c.Position));
            var breakdown = default(RotationScoreBreakdown);
            int points = IsTutorial ? 0 : Score(cells, out breakdown);
            Emit(RotationBattleEventKind.Clear, before, cells, points: points, scoreBreakdown: breakdown, clearSource: source);
            if (IsTutorial) state.tutorialStep = RotationTutorialStep.Done;
            if (state.levelScore < Goal && DropsRemaining > 0 && state.phaseIndex + 1 < CurrentLevel.phases.Length)
                pendingPhase = state.phaseIndex + 1;
            settlement = Settlement.Clear; return true;
        }
        private int Score(RotationBoardCell[] cells, out RotationScoreBreakdown breakdown)
        {
            var lineKeys = new HashSet<RotationCell>(RotationBattleGeometry.Lines(cells, rules.LineMinimum).SelectMany(g => g).Select(c => c.Position));
            int bonus = 0; scoreColorIds.Clear();
            foreach (var group in RotationBattleGeometry.ColorGroups(cells))
            {
                int blockCount = RotationBattleGeometry.LogicalBlockCount(group);
                if (blockCount < rules.ConnectedMinimum && (blockCount < rules.LineMinimum || !group.Any(c => lineKeys.Contains(c.Position)))) continue;
                int colorBonus = rules.ColorBonus(group.Count); bonus = checked(bonus + colorBonus);
                if (colorBonus > 0) foreach (var cell in group) scoreColorIds.Add(cell.id);
            }
            if (state.chain == 0) state.clearStreak++;
            state.chain++;
            int diamondBonus = cells.Sum(c => Math.Max(0, c.diamondMultiplier - 1));
            int points = RotationBattleRules.Round((cells.Length + bonus + diamondBonus) * rules.PointsPerCell * (1 + rules.ComboStep * (Math.Max(state.chain, state.clearStreak) - 1)));
            int basis = checked(cells.Length * rules.PointsPerCell);
            int colorPoints = checked(bonus * rules.PointsPerCell), diamondPoints = checked(diamondBonus * rules.PointsPerCell);
            breakdown = new RotationScoreBreakdown(basis, colorPoints, diamondPoints, combo: checked(points - basis - colorPoints - diamondPoints));
            state.totalScore = checked(state.totalScore + points); state.levelScore = checked(state.levelScore + points);
            return points;
        }
        private void Resolve()
        {
            if (resolving) return;
            resolving = true;
            try
            {
                for (int guard = 0; guard < 2048; guard++)
                {
                    var next = settlement; settlement = Settlement.None;
                    if (next == Settlement.None || state.status != RotationRunStatus.Playing) return;
                    if (next == Settlement.Rotate)
                    {
                        if (!Valid(state.board, true)) { Fail("偏心旋转后的结构超出场地"); return; }
                        if (TutorialStep == RotationTutorialStep.Rotate) state.tutorialStep = RotationTutorialStep.Fill;
                        if (!CheckClear()) { state.clearStreak = 0; Spawn(); }
                        continue;
                    }
                    Compact();
                    // Match v5: resolve the old outline first; the pending outline is applied after finishSettlement.
                    if (!CheckClear() && !Complete() && !CheckDropLimit())
                    {
                        if (state.current == null) Spawn();
                        else if (!Valid(Cells(state.current)))
                        {
                            state.current.x = 0; state.current.y = SpawnHeight;
                            if (!Valid(Cells(state.current))) Fail("落位后的结构堵住了进料口");
                        }
                    }
                    if (pendingPhase >= 0)
                    {
                        int phase = pendingPhase; pendingPhase = -1;
                        state.phaseIndex = phase; UpdateIds(); Emit(RotationBattleEventKind.Phase, state.board);
                        if (state.status == RotationRunStatus.Playing && settlement == Settlement.None && !CheckClear()) Complete();
                    }
                }
                throw new InvalidOperationException("Rotation settlement exceeded safety limit.");
            }
            finally { resolving = false; }
        }
        private void SplitBrokenGiantGroups()
        {
            var intact = new HashSet<int>(state.board.Where(c => c.giantGroup > 0).GroupBy(c => c.giantGroup)
                .Where(g => g.Count() == 4).Select(g => g.Key));
            foreach (var c in state.board) if (c.giantGroup > 0 && !intact.Contains(c.giantGroup)) c.giantGroup = 0;
        }
        private void RemoveBoardCells(Predicate<RotationBoardCell> match)
        {
            state.board.RemoveAll(match);
            SplitBrokenGiantGroups();
        }
        private void Compact()
        {
            RotationBoardCell[] before = null;
            compactSteps.Clear();
            // Compact does not add/remove cells or change group membership. Link each group once
            // in board order; its first member must remain the original movement representative.
            PrepareCompactGroups();
            PrepareCollision(); var occupied = collision; bool moved = false;
            compactContour.Clear();
            foreach (var cell in CurrentPhase.cells) compactContour.Add(cell);
            while (true)
            {
                bool pass = false;
                compactOrder.Clear(); compactOrder.AddRange(state.board); compactOrder.Sort(CompactComparison);
                foreach (var c in compactOrder)
                {
                    if (c.IsCement) continue;
                    int head = c.giantGroup > 0 ? compactGroupHeads[c.giantGroup] : -1;
                    if (head >= 0 && !ReferenceEquals(state.board[head], c)) continue;
                    int sumX = c.x, sumY = c.y, radius = Math.Abs(c.x) + Math.Abs(c.y);
                    if (head >= 0)
                    {
                        sumX = sumY = radius = 0;
                        for (int i = head; i >= 0; i = compactGroupNext[i])
                        {
                            var cell = state.board[i];
                            sumX = checked(sumX + cell.x); sumY = checked(sumY + cell.y);
                            radius = checked(radius + Math.Abs(cell.x) + Math.Abs(cell.y));
                        }
                    }
                    var horizontal = new RotationCell(-Math.Sign(sumX), 0); var vertical = new RotationCell(0, -Math.Sign(sumY));
                    bool horizontalFirst = Math.Abs(c.x) >= Math.Abs(c.y);
                    bool stepMoved = false;
                    for (int direction = 0; direction < 2; direction++)
                    {
                        var d = (direction == 0) == horizontalFirst ? horizontal : vertical;
                        var p = new RotationCell(c.x + d.x, c.y + d.y);
                        if (d.x == 0 && d.y == 0) continue;
                        if (head < 0)
                        {
                            if (!rules.InBounds(p.x, p.y) || occupied.Contains(p)) continue;
                        }
                        else if (!CanCompactGroup(head, d, radius, occupied)) continue;
                        if (before == null) before = state.board.Select(cell => cell.Clone()).ToArray();
                        if (head < 0)
                        {
                            occupied.Remove(c.Position); RecordCompactMove(c, p, occupied);
                        }
                        else
                        {
                            // Remove the whole footprint first: another member may move into a vacated cell.
                            for (int i = head; i >= 0; i = compactGroupNext[i]) occupied.Remove(state.board[i].Position);
                            for (int i = head; i >= 0; i = compactGroupNext[i])
                            {
                                var cell = state.board[i];
                                RecordCompactMove(cell, new RotationCell(cell.x + d.x, cell.y + d.y), occupied);
                            }
                        }
                        pass = moved = stepMoved = true; break;
                    }
                    if (!stepMoved && c.IsWater && TryStepWater(c, occupied, compactContour, out var waterDest))
                    {
                        if (before == null) before = state.board.Select(cell => cell.Clone()).ToArray();
                        occupied.Remove(c.Position);
                        compactSteps.Add(new RotationCompactStep(c.id, c.Position, waterDest));
                        c.x = waterDest.x; c.y = waterDest.y; occupied.Add(waterDest);
                        pass = moved = true;
                    }
                }
                if (!pass) break;
            }
            if (moved) Emit(RotationBattleEventKind.Compact, before, steps: compactSteps);
            compactOrder.Clear();
        }
        private void PrepareCompactGroups()
        {
            compactGroupHeads.Clear();
            if (compactGroupNext.Length < state.board.Count)
                compactGroupNext = new int[Math.Max(state.board.Count, BoardCapacity + 32)];
            for (int i = state.board.Count - 1; i >= 0; i--)
            {
                int group = state.board[i].giantGroup;
                if (group <= 0) continue;
                compactGroupNext[i] = compactGroupHeads.TryGetValue(group, out int next) ? next : -1;
                compactGroupHeads[group] = i;
            }
        }
        private bool CanCompactGroup(int head, RotationCell direction, int radius, HashSet<RotationCell> occupied)
        {
            int nextRadius = 0;
            for (int i = head; i >= 0; i = compactGroupNext[i])
            {
                var cell = state.board[i];
                int x = cell.x + direction.x, y = cell.y + direction.y;
                nextRadius = checked(nextRadius + Math.Abs(x) + Math.Abs(y));
                if (!rules.InBounds(x, y)) return false;
                var position = new RotationCell(x, y);
                if (!occupied.Contains(position)) continue;
                bool own = false;
                for (int member = head; member >= 0; member = compactGroupNext[member])
                    if (state.board[member].Position.Equals(position)) { own = true; break; }
                if (!own) return false;
            }
            return nextRadius < radius;
        }
        private void RecordCompactMove(RotationBoardCell cell, RotationCell destination, HashSet<RotationCell> occupied)
        {
            compactSteps.Add(new RotationCompactStep(cell.id, cell.Position, destination));
            cell.x = destination.x; cell.y = destination.y; occupied.Add(destination);
        }
        private bool TryStepWater(RotationBoardCell c, HashSet<RotationCell> occupied, HashSet<RotationCell> contour, out RotationCell best)
        {
            best = c.Position;
            int curM = Math.Abs(c.x) + Math.Abs(c.y);
            int curC = contour.Contains(c.Position) ? 0 : 1;
            int curE = c.x * c.x + c.y * c.y;
            int bestM = curM, bestC = curC, bestE = curE, bestY = c.y;
            bool found = false;
            foreach (var d in RotationBattleGeometry.SpreadDirections)
            {
                var p = new RotationCell(c.x + d.x, c.y + d.y);
                if (!rules.InBounds(p.x, p.y) || occupied.Contains(p)) continue;
                int m = Math.Abs(p.x) + Math.Abs(p.y);
                if (m > curM) continue;
                bool connected = false;
                foreach (var n in RotationBattleGeometry.SpreadDirections)
                {
                    var adj = new RotationCell(p.x + n.x, p.y + n.y);
                    if (!adj.Equals(c.Position) && occupied.Contains(adj)) { connected = true; break; }
                }
                if (!connected) continue;
                int con = contour.Contains(p) ? 0 : 1;
                int e = p.x * p.x + p.y * p.y;
                bool improves = m < curM || m == curM && (con < curC || con == curC && e < curE);
                if (!improves) continue;
                if (!found || m < bestM || m == bestM && (con < bestC || con == bestC && (e < bestE || e == bestE && p.y < bestY)))
                {
                    best = p; bestM = m; bestC = con; bestE = e; bestY = p.y; found = true;
                }
            }
            return found;
        }
        private static int CompareCompact(RotationBoardCell a, RotationBoardCell b)
        {
            int radius = (Math.Abs(a.x) + Math.Abs(a.y)).CompareTo(Math.Abs(b.x) + Math.Abs(b.y));
            if (radius != 0) return radius;
            int x = a.x.CompareTo(b.x);
            return x != 0 ? x : a.y.CompareTo(b.y);
        }
        private bool CheckDropLimit()
        {
            if (state.status != RotationRunStatus.Playing || DropsRemaining > 0) return false;
            if (!state.fallbackUsed)
            {
                state.fallbackUsed = true;
                var inside = new HashSet<RotationCell>(CurrentPhase.cells);
                // Stable insertion order is the v5 tie-breaker for the dominant colour.
                string dominant = state.board.Where(c => !c.IsCement && !c.IsWater && inside.Contains(c.Position)).GroupBy(c => c.color)
                    .OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault()
                    ?? (state.current != null && !state.current.IsCement && !state.current.IsWater ? state.current.color : null) ?? state.next ?? "L";
                var original = state.board.ToArray(); var occupied = OccupiedBoard();
                foreach (var p in CurrentPhase.cells)
                {
                    if (occupied.Contains(p)) continue;
                    string color = original.FirstOrDefault(c => !c.IsCement && !c.IsWater && Math.Abs(c.x - p.x) + Math.Abs(c.y - p.y) == 1)?.color ?? dominant;
                    state.board.Add(new RotationBoardCell { x = p.x, y = p.y, id = state.nextCellId++, color = color });
                }
                state.current = null;
                if (CheckClear(RotationClearSource.Fallback)) return true;
            }
            if (!Complete()) Fail("投放次数已用尽"); return true;
        }
        private bool Complete()
        {
            if (IsTutorial)
            {
                if (state.status != RotationRunStatus.Playing || TutorialStep != RotationTutorialStep.Done) return false;
                state.current = null; state.status = RotationRunStatus.LevelComplete;
                Emit(RotationBattleEventKind.Complete, state.board); return true;
            }
            if (state.status != RotationRunStatus.Playing || state.levelScore < Goal) return false;
            state.current = null;
            state.status = state.levelIndex == levels.levels.Length - 1 ? RotationRunStatus.Won : RotationRunStatus.LevelComplete;
            Emit(RotationBattleEventKind.Complete, state.board); return true;
        }
        // Geometry alone cannot prove defeat: later torque rotates the board against a fixed
        // target, and tools or the drop-limit fallback can still rescue it. Fail only at the
        // actual spawn, bounds, life and exhausted-budget checks in the settlement pipeline.
        private void Fail(string reason)
        { state.failedPiece = state.current?.Clone(); state.status = RotationRunStatus.Lost; state.current = null; state.reason = reason; Emit(RotationBattleEventKind.Lose, state.board); }
        private void RotateBoard(int direction)
        {
            var before = state.board.Select(c => c.Clone()).ToArray();
            foreach (var cell in state.board)
            {
                int x = cell.x;
                cell.x = direction > 0 ? -cell.y : cell.y;
                cell.y = direction > 0 ? x : -x;
            }
            state.axisTurns = (state.axisTurns + direction + 4) % 4;
            Emit(RotationBattleEventKind.Rotate, before, direction: direction);
            settlement = Settlement.Rotate;
        }
        private void UpdateIds() { state.levelId = CurrentLevel.id; state.phaseId = CurrentPhase.id; }
        private void Emit(RotationBattleEventKind kind, RotationBoardCell[] beforeSnapshot,
            IEnumerable<RotationBoardCell> cells = null, int direction = 0, int points = 0, IEnumerable<RotationCompactStep> steps = null,
            RotationItemEffect? effect = null, RotationScoreBreakdown scoreBreakdown = default,
            RotationClearSource clearSource = RotationClearSource.Perfect)
        {
            events.Add(RotationBattleEvent.FromOwnedBeforeSnapshot(kind, beforeSnapshot, state.board, cells, direction, points, CurrentPhase.cells, steps,
                Math.Max(state.chain, state.clearStreak), state.levelScore, state.lives, effect, scoreBreakdown, clearSource,
                kind == RotationBattleEventKind.Clear && scoreBreakdown.Color > 0 ? scoreColorIds : null,
                CurrentLevel.AxisCells(state.axisTurns - (kind == RotationBattleEventKind.Rotate ? direction : 0))));
        }

        private void Emit(RotationBattleEventKind kind, IEnumerable<RotationBoardCell> before,
            IEnumerable<RotationBoardCell> cells = null, int direction = 0, int points = 0, IEnumerable<RotationCompactStep> steps = null,
            RotationItemEffect? effect = null, RotationScoreBreakdown scoreBreakdown = default,
            RotationClearSource clearSource = RotationClearSource.Perfect)
        {
            events.Add(new RotationBattleEvent(kind, before, state.board, cells, direction, points, CurrentPhase.cells, steps,
                Math.Max(state.chain, state.clearStreak), state.levelScore, state.lives, effect, scoreBreakdown, clearSource,
                kind == RotationBattleEventKind.Clear && scoreBreakdown.Color > 0 ? scoreColorIds : null,
                // Rotate replays start from the pre-turn shaft and turn it together with the board.
                CurrentLevel.AxisCells(state.axisTurns - (kind == RotationBattleEventKind.Rotate ? direction : 0))));
        }

        public void ValidateState(RotationRunState saved)
        {
            if (saved == null || saved.version != 1 || saved.levelIndex < 0 || saved.levelIndex >= levels.levels.Length)
                throw new FormatException("存档关卡或版本无效");
            if (!Enum.IsDefined(typeof(RotationTutorialStep), saved.tutorialStep)) throw new FormatException("新手引导步骤无效");
            ValidateItems(saved);
            bool tutorial = saved.tutorialStep != RotationTutorialStep.None;
            if (saved.axisTurns < 0 || saved.axisTurns > 3 || tutorial && saved.axisTurns != 0) throw new FormatException("存档转轴方向无效");
            var savedAxis = new HashSet<RotationCell>(tutorial ? RotationAxisGeometry.Cells(RotationAxisGeometry.Point) : levels.levels[saved.levelIndex].AxisCells(saved.axisTurns));
            bool giantUnlocked = !tutorial && RotationShapes.IsGiantLevel(saved.levelIndex);
            bool cementUnlocked = !tutorial && RotationShapes.IsCementLevel(saved.levelIndex);
            bool waterUnlocked = !tutorial && RotationShapes.IsWaterLevel(saved.levelIndex);
            if (saved.nextGiant && (!giantUnlocked || !RotationShapes.CanBeGiant(saved.next)
                    || !RotationShapes.IsType(saved.nextColor))
                || !saved.nextGiant && !string.IsNullOrEmpty(saved.nextColor)
                    && !(cementUnlocked && RotationShapes.IsCement(saved.nextColor) || waterUnlocked && RotationShapes.IsWater(saved.nextColor))
                || !giantUnlocked && (saved.current?.giant == true || saved.failedPiece?.giant == true)
                || !cementUnlocked && (saved.current?.IsCement == true || saved.failedPiece?.IsCement == true
                    || saved.board != null && saved.board.Any(c => c?.IsCement == true))
                || !waterUnlocked && (saved.current?.IsWater == true || saved.failedPiece?.IsWater == true
                    || saved.board != null && saved.board.Any(c => c?.IsWater == true)))
                throw new FormatException("存档巨大方块无效");
            var level = tutorial ? TutorialLevel : levels.levels[saved.levelIndex];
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
                    || (cell.IsCement || cell.IsWater) && (cell.giantGroup != 0 || cell.mirror || cell.diamondMultiplier != 0 || !string.IsNullOrEmpty(cell.effectId))
                    || cell.id <= 0 || cell.id >= saved.nextCellId || !ids.Add(cell.id) || !positions.Add(cell.Position)) throw new FormatException("存档棋盘无效");
            foreach (var group in saved.board.Where(c => c.giantGroup != 0).GroupBy(c => c.giantGroup))
                if (group.Key < 1 || group.Count() != 4 || group.Select(c => c.color).Distinct().Count() != 1
                    || group.Max(c => c.x) - group.Min(c => c.x) != 1 || group.Max(c => c.y) - group.Min(c => c.y) != 1)
                    throw new FormatException("存档大方块分组无效");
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
        private static bool ValidPieceShape(RotationPiece piece)
        {
            bool validColor = (piece.IsCement || piece.IsWater) ? !piece.giant && string.IsNullOrEmpty(piece.effectId) : RotationShapes.IsType(piece.color);
            if (piece.giant && !RotationShapes.CanBeGiant(piece.type) || !RotationShapes.IsType(piece.type) || !validColor || piece.shape == null || piece.shape.Length != (piece.giant ? RotationShapes.MaxPieceCells : 4)) return false;
            for (int a = 0; a < piece.shape.Length; a++)
                for (int b = 0; b < a; b++) if (piece.shape[a].Equals(piece.shape[b])) return false;
            var shape = RotationShapes.SharedShape(piece.type, piece.giant);
            for (int i = 0; i < 4; i++)
            {
                bool match = true;
                foreach (var original in shape)
                {
                    var rotated = original;
                    for (int turn = 0; turn < i; turn++) rotated = new RotationCell(rotated.y, -rotated.x);
                    bool found = false;
                    foreach (var cell in piece.shape) if (rotated.Equals(cell)) { found = true; break; }
                    if (!found) { match = false; break; }
                }
                if (match) return true;
            }
            return false;
        }
    }
}
