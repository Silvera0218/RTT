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
        private readonly Dictionary<RotationCell, string> phaseColorRequirements = new Dictionary<RotationCell, string>();
        private RotationPhaseConfig cachedColorPhase;
        private readonly List<RotationBoardCell> compactOrder = new List<RotationBoardCell>();
        private readonly List<RotationCompactStep> compactSteps = new List<RotationCompactStep>();
        private static readonly Comparison<RotationBoardCell> CompactComparison = CompareCompact;
        private RotationRunState state;
        private bool resolving;
        private int pendingPhase = -1;
        private enum Settlement { None, Clear, Rotate }
        private Settlement settlement;
        public RotationRunState Snapshot => state.Clone();
        // Borrowed only by synchronous presenters in this assembly. Never mutate or retain for replay/save.
        internal RotationRunState PresentationState => state;
        internal RotationCell[] PresentationTarget => CurrentPhase.cells;
        internal RotationColorTarget[] PresentationColorTargets => CurrentPhase.colorTargets ?? Array.Empty<RotationColorTarget>();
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
        public RotationColorTarget[] ColorTargets => (RotationColorTarget[])PresentationColorTargets.Clone();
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
            state.levelIndex++; state.phaseIndex = 0;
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
            var occupied = RotationBattleGeometry.Occupied(state.board);
            foreach (var p in CurrentPhase.cells)
            {
                if (occupied.Contains(p)) continue;
                string color = state.board.FirstOrDefault(c => Math.Abs(c.x - p.x) + Math.Abs(c.y - p.y) == 1)?.color ?? "O";
                state.board.Add(new RotationBoardCell { id = state.nextCellId++, x = p.x, y = p.y, color = color });
                occupied.Add(p);
            }
            if (!Valid(state.board, true)) RepackRadially();
            var restored = state.failedPiece?.Clone();
            if (restored != null) { restored.x = 0; restored.y = SpawnHeight; }
            var entry = restored ?? new RotationPiece { type = state.next, color = state.next, shape = RotationShapes.Get(state.next), y = SpawnHeight };
            var entryCells = new HashSet<RotationCell>(Cells(entry).Select(c => c.Position));
            if (state.board.Any(c => entryCells.Contains(c.Position)))
            {
                state.board.RemoveAll(c => entryCells.Contains(c.Position)); RepackRadially();
            }
            state.board.RemoveAll(c => entryCells.Contains(c.Position));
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
                    if (x != 0 || y != 0) positions.Add(new RotationCell(x, y));
            var remaining = state.board.ToList(); var packed = new List<RotationBoardCell>();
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
            collision.Add(new RotationCell(0, 0));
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
            }
            return piece.shape.Length;
        }
        private RotationBoardCell[] Cells(RotationPiece piece, int dx = 0, int dy = 0) => piece == null
            ? Array.Empty<RotationBoardCell>() : piece.shape.Select(c => new RotationBoardCell
            { x = c.x + piece.x + dx, y = c.y + piece.y + dy, color = piece.color, effectId = piece.effectId }).ToArray();
        private bool Valid(IEnumerable<RotationBoardCell> cells, bool ignoreBoard = false)
        {
            var occupied = ignoreBoard ? new HashSet<RotationCell> { new RotationCell(0, 0) } : RotationBattleGeometry.Occupied(state.board);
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
        private string Take()
        {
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
        private void Spawn()
        {
            if (state.status != RotationRunStatus.Playing) return;
            if (IsTutorial) { SpawnTutorialPiece(); return; }
            if (DropsRemaining == 0) { CheckDropLimit(); return; }
            state.current = new RotationPiece { type = state.next, color = state.next, shape = RotationShapes.Get(state.next), y = SpawnHeight };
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
            var occupied = RotationBattleGeometry.Occupied(state.board);
            bool attached = cells.Any(c => RotationBattleGeometry.Neighbours.Any(d => occupied.Contains(new RotationCell(c.x + d.x, c.y + d.y))));
            var before = state.board.Select(c => c.Clone()).ToArray();
            if (attached)
            {
                state.dropsUsed = checked(state.dropsUsed + 1 + (definition?.Cost ?? 0));
                foreach (var c in cells) { c.id = state.nextCellId++; state.board.Add(c); }
                Emit(RotationBattleEventKind.Lock, before, cells);
                double meanX = cells.Average(c => (double)c.x);
                int direction = definition != null && !definition.RetainTorque ? 0 : meanX >= rules.TorqueThreshold ? -1 : meanX <= -rules.TorqueThreshold ? 1 : 0;
                bool compact = ApplyLandingEffect(cells, definition);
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
        private Dictionary<RotationCell, string> PhaseColorRequirements()
        {
            // Config is owned by this model and immutable. Phase identity also covers load and level changes.
            var phase = CurrentPhase;
            if (!ReferenceEquals(cachedColorPhase, phase))
            {
                phaseColorRequirements.Clear();
                foreach (var target in phase.colorTargets ?? Array.Empty<RotationColorTarget>())
                    phaseColorRequirements.Add(target.Position, target.color);
                cachedColorPhase = phase;
            }
            return phaseColorRequirements;
        }
        private bool CheckClear(RotationClearSource source = RotationClearSource.Perfect)
        {
            if (state.status != RotationRunStatus.Playing) return false;
            var inside = new HashSet<RotationCell>(CurrentPhase.cells);
            var occupied = new HashSet<RotationCell>(state.board.Select(c => c.Position));
            if (!inside.IsSubsetOf(occupied)) return false;
            var required = PhaseColorRequirements();
            var eligible = new HashSet<RotationCell>(state.board.Where(c => inside.Contains(c.Position)
                && (!required.TryGetValue(c.Position, out string color) || color == c.color)).Select(c => c.Position));
            // A full but completely mismatched outline is not a clear and must not schedule another settlement.
            if (eligible.Count == 0) return false;
            var removed = new HashSet<RotationCell>(eligible);
            foreach (var line in RotationBattleGeometry.Lines(state.board, rules.LineMinimum))
                if (line.Any(c => eligible.Contains(c.Position)))
                    foreach (var c in line) if (!inside.Contains(c.Position) || eligible.Contains(c.Position)) removed.Add(c.Position);
            foreach (var group in RotationBattleGeometry.ColorGroups(state.board))
                if (group.Count >= rules.ConnectedMinimum && group.Any(c => eligible.Contains(c.Position)) && group.Any(c => !inside.Contains(c.Position)))
                    foreach (var c in group) if (!inside.Contains(c.Position) || eligible.Contains(c.Position)) removed.Add(c.Position);
            var cells = state.board.Where(c => removed.Contains(c.Position)).ToArray();
            var before = state.board.Select(c => c.Clone()).ToArray();
            state.board.RemoveAll(c => removed.Contains(c.Position));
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
                if (group.Count < rules.ConnectedMinimum && (group.Count < rules.LineMinimum || !group.Any(c => lineKeys.Contains(c.Position)))) continue;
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
        private void Compact()
        {
            RotationBoardCell[] before = null;
            compactSteps.Clear();
            var occupied = RotationBattleGeometry.Occupied(state.board); bool moved = false;
            while (true)
            {
                bool pass = false;
                compactOrder.Clear(); compactOrder.AddRange(state.board); compactOrder.Sort(CompactComparison);
                foreach (var c in compactOrder)
                {
                    var horizontal = new RotationCell(-Math.Sign(c.x), 0); var vertical = new RotationCell(0, -Math.Sign(c.y));
                    bool horizontalFirst = Math.Abs(c.x) >= Math.Abs(c.y);
                    for (int direction = 0; direction < 2; direction++)
                    {
                        var d = (direction == 0) == horizontalFirst ? horizontal : vertical;
                        var p = new RotationCell(c.x + d.x, c.y + d.y);
                        if (d.x == 0 && d.y == 0 || !rules.InBounds(p.x, p.y) || occupied.Contains(p)) continue;
                        if (before == null) before = state.board.Select(cell => cell.Clone()).ToArray();
                        compactSteps.Add(new RotationCompactStep(c.id, c.Position, p));
                        occupied.Remove(c.Position); c.x = p.x; c.y = p.y; occupied.Add(p); pass = moved = true; break;
                    }
                }
                if (!pass) break;
            }
            if (moved) Emit(RotationBattleEventKind.Compact, before, steps: compactSteps);
            compactOrder.Clear();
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
                string dominant = state.board.Where(c => inside.Contains(c.Position)).GroupBy(c => c.color)
                    .OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault() ?? state.current?.color ?? state.next ?? "L";
                var original = state.board.ToArray(); var occupied = RotationBattleGeometry.Occupied(state.board);
                foreach (var p in CurrentPhase.cells)
                {
                    if (occupied.Contains(p)) continue;
                    string color = original.FirstOrDefault(c => Math.Abs(c.x - p.x) + Math.Abs(c.y - p.y) == 1)?.color ?? dominant;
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
                kind == RotationBattleEventKind.Clear && scoreBreakdown.Color > 0 ? scoreColorIds : null, CurrentPhase.colorTargets));
        }

        private void Emit(RotationBattleEventKind kind, IEnumerable<RotationBoardCell> before,
            IEnumerable<RotationBoardCell> cells = null, int direction = 0, int points = 0, IEnumerable<RotationCompactStep> steps = null,
            RotationItemEffect? effect = null, RotationScoreBreakdown scoreBreakdown = default,
            RotationClearSource clearSource = RotationClearSource.Perfect)
        {
            events.Add(new RotationBattleEvent(kind, before, state.board, cells, direction, points, CurrentPhase.cells, steps,
                Math.Max(state.chain, state.clearStreak), state.levelScore, state.lives, effect, scoreBreakdown, clearSource,
                kind == RotationBattleEventKind.Clear && scoreBreakdown.Color > 0 ? scoreColorIds : null, CurrentPhase.colorTargets));
        }

        public void ValidateState(RotationRunState saved)
        {
            if (saved == null || saved.version != 1 || saved.levelIndex < 0 || saved.levelIndex >= levels.levels.Length)
                throw new FormatException("存档关卡或版本无效");
            if (!Enum.IsDefined(typeof(RotationTutorialStep), saved.tutorialStep)) throw new FormatException("新手引导步骤无效");
            ValidateItems(saved);
            bool tutorial = saved.tutorialStep != RotationTutorialStep.None;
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
                    || Math.Abs((long)cell.x) > MaxRotatedCoordinate || Math.Abs((long)cell.y) > MaxRotatedCoordinate)) || cell.x == 0 && cell.y == 0 || !RotationShapes.IsType(cell.color)
                    || cell.id <= 0 || cell.id >= saved.nextCellId || !ids.Add(cell.id) || !positions.Add(cell.Position)) throw new FormatException("存档棋盘无效");
            if (saved.failedPiece != null && (saved.status != RotationRunStatus.Lost || !ValidPieceShape(saved.failedPiece)))
                throw new FormatException("存档失败方块无效");
            if (saved.status == RotationRunStatus.Playing)
            {
                var piece = saved.current;
                if (piece == null || !RotationShapes.IsType(piece.type) || !RotationShapes.IsType(piece.color) || piece.shape == null || piece.shape.Length != 4
                    || saved.lives == 0 || saved.dropsUsed >= (long)level.Drops + saved.extraDrops || saved.levelScore >= level.Goal)
                    throw new FormatException("存档当前方块无效");
                if (!ValidPieceShape(piece) || Cells(piece).Any(c => !rules.InBounds(c.x, c.y)
                    || c.x == 0 && c.y == 0 || positions.Contains(c.Position))) throw new FormatException("存档当前方块发生重叠");
            }
            else if (saved.current != null || !tutorial && saved.status != RotationRunStatus.Lost && saved.levelScore < level.Goal
                || saved.status == RotationRunStatus.Won && saved.levelIndex != levels.levels.Length - 1
                || !tutorial && saved.status == RotationRunStatus.LevelComplete && saved.levelIndex == levels.levels.Length - 1)
                throw new FormatException("存档结算状态无效");
            ValidateTutorialState(saved);
        }
        private static bool ValidPieceShape(RotationPiece piece)
        {
            if (!RotationShapes.IsType(piece.type) || !RotationShapes.IsType(piece.color) || piece.shape == null || piece.shape.Length != 4) return false;
            for (int a = 0; a < piece.shape.Length; a++)
                for (int b = 0; b < a; b++) if (piece.shape[a].Equals(piece.shape[b])) return false;
            var shape = RotationShapes.SharedShape(piece.type);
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
