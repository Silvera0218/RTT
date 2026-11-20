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
        // Only the independent help replay opts in; never stored in a save or enabled by gameplay constructors.
        private readonly bool itemDemonstration;
        private readonly List<RotationBattleEvent> events = new List<RotationBattleEvent>();
        private readonly HashSet<RotationCell> collision = new HashSet<RotationCell>();
        private readonly HashSet<int> scoreColorIds = new HashSet<int>();
        private readonly List<RotationBoardCell> compactOrder = new List<RotationBoardCell>();
        private readonly List<RotationCompactStep> compactSteps = new List<RotationCompactStep>();
        private readonly HashSet<RotationCell> compactContour = new HashSet<RotationCell>();
        private static readonly Comparison<RotationBoardCell> CompactComparison = CompareCompact;
        private RotationRunState state;
        private bool resolving;
        private bool deadlockProbe;
        private byte[] enclosureMarks = Array.Empty<byte>();
        private int[] enclosureQueue = Array.Empty<int>();
        private readonly List<RotationCell> enclosureActive = new List<RotationCell>(RotationShapes.MaxPieceCells);
        private RotationBattleSimulation deadlockWorker;
        private enum DeadlockResult { Pending, Open, Closed, Unknown, TrimRescue, BombRescue, RefillRescue }
        private IEnumerator<DeadlockResult> deadlockSearch;
        private HashSet<RotationRunState> closedWaterCache;
        // Complete negative proofs only, shared by immediate advice and the fallback search.
        // Scope and size are bounded to one immutable live-board search.
        private HashSet<RotationRunState> closedRescueCache;
        private bool deadlockDirty;
        // A slice is bounded by both work units and elapsed time; unfinished iterators resume.
        private const int DeadlockStepsPerFrame = 32;
        private const double DeadlockMillisecondsPerFrame = 0.5;
        internal bool HasPendingDeadlock => deadlockDirty || deadlockSearch != null;
        internal int RescueHintSlot { get; private set; } = -1;
        private const string ClosedDeadlockReason = "轮廓空格已封闭，旋转和现有道具无法解围";
        private RotationCell[] enclosedDeadlockCells = Array.Empty<RotationCell>();
        internal RotationCell[] EnclosedDeadlockCells => enclosedDeadlockCells;
        private int pendingPhase = -1;
        private enum Settlement { None, Clear, Rotate }
        private Settlement settlement;
        public RotationRunState Snapshot => state.Clone();
        public int LevelRevives => state.levelRevives;
        public int ChallengeAdCounts => state.challengeAdCounts;
        public void CountAdvertisement()
        {
            if (state.challengeAdCounts < int.MaxValue) state.challengeAdCounts++;
        }
        // Borrowed only by synchronous presenters in this assembly. Never mutate or retain for replay/save.
        internal RotationRunState PresentationState => state;
        internal RotationCell[] PresentationAxis => CurrentLevel.AxisCells(state.axisTurns);
        private HashSet<RotationCell> OccupiedBoard() => new HashSet<RotationCell>(state.board.Select(c => c.Position).Concat(PresentationAxis));
        internal RotationCell[] PresentationTarget => CurrentPhase.cells;
        internal int BoardCapacity => checked((rules.MaxX - rules.MinX + 1) * (rules.MaxY - rules.MinY + 1) - 1);
        internal int MineCapacity
        {
            get
            {
                int count = 0;
                foreach (var level in levels.levels)
                    foreach (var phase in level.phases) count = Math.Max(count, phase.mines?.Length ?? 0);
                return count;
            }
        }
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
        public int PhaseCount => CurrentLevel.phases.Length;
        public RotationCell[] Target => (RotationCell[])CurrentPhase.cells.Clone();
        public int Goal => IsTutorial ? CurrentLevel.Goal : CurrentLevel.TargetCount;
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

        internal bool LevelAllowsWater(int index)
            => !IsTutorial && index >= 0 && index < levels.levels.Length
                && levels.levels[index].AllowsWater(RotationShapes.IsWaterLevel(index));
        internal bool LevelAllowsCement(int index)
            => !IsTutorial && index >= 0 && index < levels.levels.Length
                && levels.levels[index].AllowsCement(RotationShapes.IsCementLevel(index));
        private RotationRunState mineOwner;
        private RotationPhaseConfig minePhase;
        private int triggeredMineCount = -1;
        private RotationMineCell[] activeMines = Array.Empty<RotationMineCell>();
        internal RotationMineCell[] ActiveMines
        {
            get
            {
                var all = CurrentPhase.mines;
                if (IsTutorial || all == null || all.Length == 0) return Array.Empty<RotationMineCell>();
                int count = state.triggeredMines?.Count ?? 0;
                if (!ReferenceEquals(mineOwner, state) || !ReferenceEquals(minePhase, CurrentPhase) || triggeredMineCount != count)
                {
                    mineOwner = state; minePhase = CurrentPhase; triggeredMineCount = count;
                    activeMines = new RotationMineCell[all.Length - count];
                    int n = 0;
                    for (int i = 0; i < all.Length; i++)
                        if (state.triggeredMines == null || !state.triggeredMines.Contains(i)) activeMines[n++] = all[i];
                }
                return activeMines;
            }
        }
        public RotationBattleSimulation(RotationLevelDocument document, RotationBattleRules rules, uint seed, RotationItemCatalog catalog = null)
        {
            RotationLevelValidator.Validate(document).ThrowIfInvalid();
            this.catalog = catalog ?? RotationItemCatalog.Empty;
            levels = document.Clone(); this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
            collision.EnsureCapacity(BoardCapacity + 1);
            compactOrder.Capacity = BoardCapacity + 32;
            state = new RotationRunState { version = 2, randomState = seed, lives = rules.InitialLives };
            InitializeItems(); UpdateIds(); state.next = Take(); Spawn();
            SetupOnboardingLevel();
            SetupLevelInitialBoard();
        }
        public RotationBattleSimulation(RotationLevelDocument document, RotationBattleRules rules, RotationRunState saved, RotationItemCatalog catalog = null)
            : this(document, rules, saved, catalog, false) { }

        private RotationBattleSimulation(RotationLevelDocument document, RotationBattleRules rules, RotationRunState saved,
            RotationItemCatalog catalog, bool itemDemonstration)
            : this(document, rules, saved?.randomState ?? 0, catalog)
        {
            this.itemDemonstration = itemDemonstration;
            ValidateState(saved); state = saved.Clone(); InitializeItems(); events.Clear();
            enclosedDeadlockCells = state.status == RotationRunStatus.Lost && state.reason == ClosedDeadlockReason
                ? FindCurrentEnclosedTargets() : Array.Empty<RotationCell>();
            CheckClosedDeadlock();
        }

        internal static RotationBattleSimulation CreateItemDemonstration(RotationLevelDocument document,
            RotationBattleRules rules, RotationRunState saved, RotationItemCatalog catalog)
            => new RotationBattleSimulation(document, rules, saved, catalog, true);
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
                    tutorialHardDropLock = true;
                    try { Lock(); }
                    finally { tutorialHardDropLock = false; }
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(command));
            }
            Resolve(); CheckClosedDeadlock(); return true;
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
            enclosedDeadlockCells = Array.Empty<RotationCell>();
            bool previousHasCustomDeck = CurrentLevel.HasCustomDeck;
            state.levelIndex++; state.phaseIndex = 0; state.axisTurns = 0;
            InitializeItems();
            rewardId = GrantStageItem();
            state.levelRevives = 0;
            state.board.Clear(); state.current = state.failedPiece = null; state.extraDrops = 0;
            state.dropsUsed = state.targetProgress = state.chain = state.clearStreak = 0;
            state.clearedTargetIndices.Clear(); InvalidateTargets();
            state.triggeredMines.Clear();
            state.dotSpawnCounter = 0;
            state.fallbackUsed = false; state.reason = null; state.status = RotationRunStatus.Playing;
            UpdateIds();
            if (previousHasCustomDeck || CurrentLevel.HasCustomDeck)
            {
                state.bag.Clear();
                state.nextColor = null;
                state.next = Take();
            }
            else if (RotationShapes.IsCement(state.nextColor) && !LevelAllowsCement(state.levelIndex)
                || RotationShapes.IsWater(state.nextColor) && !LevelAllowsWater(state.levelIndex)
                || RotationShapes.IsDot(state.next) && !CurrentLevel.AllowsDot)
            { state.nextColor = null; if (RotationShapes.IsDot(state.next)) state.next = Take(); }
            Spawn();
            SetupOnboardingLevel();
            SetupLevelInitialBoard();
            Resolve(); CheckClosedDeadlock(); return true;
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
            var before = state.board.Select(c => c.Clone()).ToArray();
            var inside = new HashSet<RotationCell>(CurrentPhase.cells);
            // All formal levels use the same rescue; onboarding is not an automatic full-fill reward.
            var enclosed = state.reason == ClosedDeadlockReason ? FindCurrentEnclosedTargets() : Array.Empty<RotationCell>();
            var filled = new List<RotationBoardCell>();
            RotationBoardCell[] cleared = Array.Empty<RotationBoardCell>();
            if (enclosed.Length > 0)
            {
                // Fill ONLY the fatal enclosed cells that caused the deadlock instead of auto-filling the whole outline.
                var occupied = OccupiedBoard();
                foreach (var p in enclosed)
                {
                    if (occupied.Contains(p)) continue;
                    string color = state.board.FirstOrDefault(c => !c.IsCement && !c.IsWater && !c.IsCrate && Math.Abs(c.x - p.x) + Math.Abs(c.y - p.y) == 1)?.color ?? "O";
                    var added = new RotationBoardCell { id = state.nextCellId++, x = p.x, y = p.y, color = color };
                    state.board.Add(added);
                    filled.Add(added);
                    occupied.Add(p);
                }
            }
            else
            {
                // Non-deadlock losses (out of drops / out of bounds / blocked inlet): clear outside overhang so the player can continue.
                cleared = state.board.Where(c => !c.IsCement && !inside.Contains(c.Position)).ToArray();
                if (cleared.Length > 0) RemoveBoardCells(c => !c.IsCement && !inside.Contains(c.Position));
            }
            if (!Valid(state.board, true)) RepackRadially();
            var restored = state.failedPiece?.Clone();
            if (restored != null) { restored.x = 0; restored.y = EntryHeight(restored.shape); }
            var entry = restored ?? CreateNextPiece();
            var entryCells = new HashSet<RotationCell>(Cells(entry).Select(c => c.Position));
            // Repacking cannot move valid cement; handle fixed obstructions by relocating the inlet piece below.
            RemoveBoardCells(c => !c.IsCement && entryCells.Contains(c.Position));
            enclosedDeadlockCells = Array.Empty<RotationCell>();
            state.status = RotationRunStatus.Playing; state.reason = null; state.failedPiece = state.current = null;
            state.chain = state.clearStreak = 0; settlement = Settlement.None; pendingPhase = -1;
            if (filled.Count > 0)
                Emit(RotationBattleEventKind.Effect, before, filled, effect: RotationItemEffect.Spread);
            else if (cleared.Length > 0)
                Emit(RotationBattleEventKind.Effect, before, cleared, effect: RotationItemEffect.Trim);
            if (!CheckClear())
            {
                // A fixed inlet obstruction must not discard the failed piece or immediately fail another spawn.
                if (TryPositionReviveEntry(entry))
                {
                    state.current = entry;
                    if (restored == null) state.next = Take();
                    state.pieceSerial++;
                }
                else Fail("复活后进料口仍被固定方块堵住");
            }
            Resolve(); CheckClosedDeadlock();
            if (state.levelRevives < int.MaxValue) state.levelRevives++;
            return true;
        }
        private bool TryPositionReviveEntry(RotationPiece piece)
        {
            PrepareCollision();
            if (Fits(piece.shape, piece.x, piece.y)) return true;
            // Search only the inlet row, nearest first. Preserve the board and fixed obstacles.
            for (int offset = 1; offset <= Math.Max(-rules.MinX, rules.MaxX); offset++)
            {
                if (Fits(piece.shape, -offset, piece.y)) { piece.x = -offset; return true; }
                if (Fits(piece.shape, offset, piece.y)) { piece.x = offset; return true; }
            }
            return false;
        }
        // v5 On: assign nearest old cells to the innermost positions with stable tie breaking.
        private void RepackRadially()
        {
            var positions = new List<RotationCell>();
            for (int y = rules.MinY; y <= rules.MaxY; y++)
                for (int x = rules.MinX; x <= rules.MaxX; x++)
                    if (!(x == 0 && y == 0) && !PresentationAxis.Contains(new RotationCell(x, y))) positions.Add(new RotationCell(x, y));
            var axis = new HashSet<RotationCell>(PresentationAxis);
            bool FixedCell(RotationBoardCell c) => (c.IsCement || c.IsCrate) && rules.InBounds(c.x, c.y) && !axis.Contains(c.Position);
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
            }
            return piece.shape.Length;
        }
        private RotationBoardCell[] Cells(RotationPiece piece, int dx = 0, int dy = 0) => piece == null
            ? Array.Empty<RotationBoardCell>() : piece.shape.Select(c => new RotationBoardCell
            { x = c.x + piece.x + dx, y = c.y + piece.y + dy, color = piece.color, effectId = piece.effectId }).ToArray();
        private bool Valid(IEnumerable<RotationBoardCell> cells, bool ignoreBoard = false)
        {
            var occupied = ignoreBoard ? new HashSet<RotationCell>(PresentationAxis) : OccupiedBoard();
            return cells.All(c => rules.InBounds(c.x, c.y) && !occupied.Contains(c.Position));
        }
        private bool Move(int x, int y)
        {
            PrepareCollision();
            if (!Fits(state.current.shape, state.current.x + x, state.current.y + y)) return false;
            state.current.x += x; state.current.y += y; InvalidateDeadlock(); return true;
        }
        private bool RotatePiece()
        {
            // O and 1x1 dot pieces are invariant under rotation.
            if (state.current.type == "O" || state.current.IsDot) return false;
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
                InvalidateDeadlock();
                return true;
            }
            return false;
        }
        private int UnoccupiedRemainingTargetCount()
        {
            var remaining = RemainingTargets;
            if (remaining.Length == 0) return 0;
            var occupied = OccupiedBoard();
            int empty = 0;
            for (int i = 0; i < remaining.Length; i++)
                if (!occupied.Contains(remaining[i])) empty++;
            return empty;
        }
        private double PieceRandom()
        {
            state.randomState = unchecked(state.randomState * 1664525u + 1013904223u);
            return state.randomState / 4294967296.0;
        }
        private string Take()
        {
            state.nextColor = null;
            var level = CurrentLevel;
            var deck = IsTutorial ? null : level.deck;
            if (!IsTutorial && deck != null && !deck.IsDefault)
            {
                state.dotSpawnCounter++;
                bool spawnDot = deck.dotInterval > 0 && state.dotSpawnCounter % deck.dotInterval == 0;
                if (!spawnDot && deck.endgameDotThreshold > 0 && state.board.Count > 0
                    && state.current?.IsDot != true && !RotationShapes.IsDot(state.next))
                {
                    int emptyTargets = UnoccupiedRemainingTargetCount();
                    if (emptyTargets > 0 && emptyTargets <= deck.endgameDotThreshold)
                        spawnDot = PieceRandom() < 0.55;
                }
                if (spawnDot)
                {
                    var palette = deck.colors != null && deck.colors.Length > 0 ? deck.colors : RotationShapes.Types;
                    state.nextColor = palette[(int)(PieceRandom() * palette.Length)];
                    return RotationShapes.DotType;
                }
            }
            if (!IsTutorial)
            {
                double waterChance = level.WaterChance(RotationShapes.IsWaterLevel(state.levelIndex), RotationShapes.WaterChanceDenominator);
                double cementChance = level.CementChance(RotationShapes.IsCementLevel(state.levelIndex), RotationShapes.CementChanceDenominator);
                if (waterChance > 0 && cementChance > 0)
                {
                    double roll = PieceRandom();
                    if (roll < waterChance) state.nextColor = RotationShapes.WaterColor;
                    else if (roll < waterChance + cementChance) state.nextColor = RotationShapes.CementColor;
                }
                else if (waterChance > 0)
                {
                    if (PieceRandom() < waterChance) state.nextColor = RotationShapes.WaterColor;
                }
                else if (cementChance > 0)
                {
                    if (PieceRandom() < cementChance) state.nextColor = RotationShapes.CementColor;
                }
            }
            if (state.bag.Count == 0)
            {
                if (deck?.excludeShapes != null && deck.excludeShapes.Length > 0)
                {
                    var excluded = new HashSet<string>(deck.excludeShapes, StringComparer.Ordinal);
                    foreach (var t in RotationShapes.Types)
                        if (!excluded.Contains(t)) state.bag.Add(t);
                    if (state.bag.Count == 0) state.bag.AddRange(RotationShapes.Types);
                }
                else state.bag.AddRange(RotationShapes.Types);
                for (int i = state.bag.Count - 1; i > 0; i--)
                {
                    state.randomState = unchecked(state.randomState * 1664525u + 1013904223u);
                    int j = (int)(state.randomState / 4294967296.0 * (i + 1));
                    string value = state.bag[i]; state.bag[i] = state.bag[j]; state.bag[j] = value;
                }
            }
            string type = state.bag[0]; state.bag.RemoveAt(0);
            if (state.nextColor == null && deck?.colors != null && deck.colors.Length > 0)
                state.nextColor = deck.colors[(int)(PieceRandom() * deck.colors.Length)];
            return type;
        }
        private void SetupLevelInitialBoard()
        {
            if (IsTutorial || itemDemonstration || deadlockProbe) return;
            var level = CurrentLevel;
            if (level.initialBoard != null && level.initialBoard.Length > 0)
            {
                var axis = new HashSet<RotationCell>(PresentationAxis);
                var occupied = new HashSet<RotationCell>(state.board.Select(c => c.Position));
                foreach (var seed in level.initialBoard)
                {
                    var pos = seed.Position;
                    if (!rules.InBounds(pos.x, pos.y) || axis.Contains(pos) || !occupied.Add(pos)) continue;
                    state.board.Add(new RotationBoardCell
                    {
                        id = state.nextCellId++, x = pos.x, y = pos.y,
                        color = seed.crate ? RotationShapes.CrateColor : seed.color
                    });
                }
            }
            var deck = level.deck;
            if (deck != null && !string.IsNullOrEmpty(deck.firstPieceColor) && state.current != null && !state.current.IsDot)
                state.current.color = deck.firstPieceColor;
            EnsureCurrentFitsAfterSeed();
        }
        internal bool TriggerMines(IEnumerable<RotationBoardCell> touchedCells)
        {
            var mines = CurrentPhase.mines;
            if (IsTutorial || mines == null || mines.Length == 0 || touchedCells == null) return false;
            var touched = new HashSet<RotationCell>(touchedCells.Select(c => c.Position));
            var detonated = new List<int>();
            for (int i = 0; i < mines.Length; i++)
            {
                if (state.triggeredMines.Contains(i)) continue;
                var m = mines[i];
                bool hit = touched.Contains(m.Position);
                if (!hit)
                {
                    foreach (var d in RotationBattleGeometry.Neighbours)
                        if (touched.Contains(new RotationCell(m.x + d.x, m.y + d.y))) { hit = true; break; }
                }
                if (hit) detonated.Add(i);
            }
            if (detonated.Count == 0) return false;
            var before = state.board.Select(c => c.Clone()).ToArray();
            var blastArea = new HashSet<RotationCell>();
            foreach (int idx in detonated)
            {
                state.triggeredMines.Add(idx);
                var m = mines[idx];
                for (int dy = -m.radius; dy <= m.radius; dy++)
                    for (int dx = -m.radius; dx <= m.radius; dx++)
                    {
                        var p = new RotationCell(m.x + dx, m.y + dy);
                        if (rules.InBounds(p.x, p.y)) blastArea.Add(p);
                    }
            }
            state.triggeredMines.Sort();
            var removed = state.board.Where(c => !c.IsCement && blastArea.Contains(c.Position)).ToArray();
            RemoveBoardCells(c => !c.IsCement && blastArea.Contains(c.Position));
            var visualCells = new List<RotationBoardCell>(removed);
            var existingVisual = new HashSet<RotationCell>(removed.Select(c => c.Position));
            var inside = new HashSet<RotationCell>(CurrentPhase.cells);
            var creditedPositions = new List<RotationCell>();
            foreach (var p in blastArea)
            {
                if (inside.Contains(p))
                {
                    creditedPositions.Add(p);
                    if (existingVisual.Add(p))
                        visualCells.Add(new RotationBoardCell { id = -1, x = p.x, y = p.y, color = "O" });
                }
            }
            int points = ScorePositions(creditedPositions, out var breakdown);
            Emit(RotationBattleEventKind.Clear, before, visualCells, points: points, effect: RotationItemEffect.Blast,
                scoreBreakdown: breakdown, clearSource: RotationClearSource.Blast);
            ScheduleTargetPhase();
            return true;
        }
        private int EntryHeight(RotationCell[] shape) => Math.Min(SpawnHeight, rules.MaxY - shape.Max(c => c.y));
        private RotationPiece CreateNextPiece()
        {
            var shape = RotationShapes.Get(state.next);
            return new RotationPiece { type = state.next,
                color = !string.IsNullOrEmpty(state.nextColor) ? state.nextColor : state.next, shape = shape,
                y = EntryHeight(shape) };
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
        private bool tutorialHardDropLock;
        private void Lock()
        {
            if (tutorialHardDropLock && RetryTutorialPlacement()) return;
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
                bool torqueLocked = IsBoardTorqueLocked;
                state.dropsUsed = checked(state.dropsUsed + 1 + (definition?.Cost ?? 0));
                foreach (var c in cells) { c.id = state.nextCellId++; state.board.Add(c); }
                Emit(RotationBattleEventKind.Lock, before, cells);
                bool compact = ApplyLandingEffect(cells, definition);
                if (TriggerMines(cells)) compact = true;
                if (piece.IsWater)
                {
                    Compact();
                    if (TriggerMines(state.board.Where(c => c.IsWater))) compact = true;
                }
                double meanX = cells.Average(c => (double)c.x);
                int direction = torqueLocked || definition != null && definition.Effect != RotationItemEffect.Trim && !definition.RetainTorque
                    ? 0
                    : Math.Abs(meanX) >= rules.TorqueThreshold
                        ? (CurrentLevel.IsCwOnly ? -1 : (meanX >= rules.TorqueThreshold ? -1 : 1))
                        : 0;
                if (compact && direction == 0)
                {
                    settlement = Settlement.Clear;
                    return;
                }
                if (compact) Compact();
                ApplyTargetPhase();
                if (CheckClear(definition?.Effect == RotationItemEffect.Mirror ? RotationClearSource.Glass : RotationClearSource.Perfect) || Complete()) return;
                if (direction != 0)
                {
                    RotateBoard(direction); MarkOnboardingBoardTurned(); return;
                }
            }
            else
            {
                if (definition != null) state.dropsUsed = checked(state.dropsUsed + 1 + definition.Cost);
                // A miss no longer spends legacy lives or ends the run. Keep existing special-piece costs.
                state.clearStreak = 0; Emit(RotationBattleEventKind.Miss, before, cells);
            }
            state.clearStreak = 0; Spawn();
        }
        private bool CheckClear(RotationClearSource source = RotationClearSource.Perfect)
        {
            if (state.status != RotationRunStatus.Playing) return false;
            var remaining = RemainingTargets;
            var occupied = OccupiedBoard();
            if (remaining.Length == 0 || remaining.Any(cell => !occupied.Contains(cell))) return false;
            // Progress is deduplicated by target, but the clear still covers the whole visible pattern.
            var inside = new HashSet<RotationCell>(CurrentPhase.cells);
            var removed = new HashSet<RotationCell>(inside);
            foreach (var line in RotationBattleGeometry.Lines(state.board, rules.LineMinimum))
                if (line.Any(c => inside.Contains(c.Position))) foreach (var c in line) removed.Add(c.Position);
            foreach (var group in RotationBattleGeometry.ColorGroups(state.board))
                if (RotationBattleGeometry.LogicalBlockCount(group) >= rules.ConnectedMinimum && group.Any(c => inside.Contains(c.Position)) && group.Any(c => !inside.Contains(c.Position)))
                    foreach (var c in group) removed.Add(c.Position);
            var cells = state.board.Where(c => !c.IsCement && removed.Contains(c.Position)).ToArray();
            // Cement and a rotated shaft can fill the remaining targets without removable cells.
            // Complete those targets while keeping the fixed cells out of the removal event.
            if (cells.Length == 0 && IsTutorial) return false;
            var before = state.board.Select(c => c.Clone()).ToArray();
            RemoveBoardCells(c => !c.IsCement && removed.Contains(c.Position));
            var breakdown = default(RotationScoreBreakdown);
            int points = IsTutorial ? 0 : Score(cells, out breakdown, completePattern: true);
            Emit(RotationBattleEventKind.Clear, before, cells, points: points, scoreBreakdown: breakdown, clearSource: source);
            if (IsTutorial) state.tutorialStep = RotationTutorialStep.Done;
            ScheduleTargetPhase();
            settlement = Settlement.Clear; return true;
        }
        private int Score(RotationBoardCell[] cells, out RotationScoreBreakdown breakdown, bool completePattern = false)
            => ScorePositions(completePattern ? (IEnumerable<RotationCell>)CurrentPhase.cells : cells.Select(c => c.Position), out breakdown);
        private int ScorePositions(IEnumerable<RotationCell> positions, out RotationScoreBreakdown breakdown)
        {
            int count = CreditTargets(positions);
            if (state.chain == 0) state.clearStreak++;
            state.chain++;
            scoreColorIds.Clear();
            breakdown = new RotationScoreBreakdown(count, 0, 0);
            return count;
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
                        if (TriggerMines(state.board.Where(c => !c.IsCrate))) { settlement = Settlement.Clear; continue; }
                        if (!CheckClear() && !Complete()) { state.clearStreak = 0; Spawn(); }
                        continue;
                    }
                    Compact();
                    if (TriggerMines(state.board.Where(c => c.IsWater))) { settlement = Settlement.Clear; continue; }
                    // Finish the old outline's clear/compact presentation before revealing the next outline.
                    ApplyTargetPhase();
                    if (!CheckClear() && !Complete() && !CheckDropLimit())
                    {
                        if (state.current == null) Spawn();
                        else if (!Valid(Cells(state.current)))
                        {
                            state.current.x = 0; state.current.y = EntryHeight(state.current.shape);
                            if (!Valid(Cells(state.current))) Fail("落位后的结构堵住了进料口");
                        }
                    }
                }
                throw new InvalidOperationException("Rotation settlement exceeded safety limit.");
            }
            finally { resolving = false; }
        }
        private void RemoveBoardCells(Predicate<RotationBoardCell> match)
        {
            state.board.RemoveAll(match);
        }
        private void Compact()
        {
            RotationBoardCell[] before = null;
            compactSteps.Clear();
            PrepareCollision(); var occupied = collision; bool moved = false;
            compactContour.Clear();
            foreach (var cell in CurrentPhase.cells) compactContour.Add(cell);
            while (true)
            {
                bool pass = false;
                compactOrder.Clear(); compactOrder.AddRange(state.board); compactOrder.Sort(CompactComparison);
                foreach (var c in compactOrder)
                {
                    if (c.IsCement || c.IsCrate) continue;
                    var horizontal = new RotationCell(-Math.Sign(c.x), 0); var vertical = new RotationCell(0, -Math.Sign(c.y));
                    bool horizontalFirst = Math.Abs(c.x) >= Math.Abs(c.y);
                    bool stepMoved = false;
                    for (int direction = 0; direction < 2; direction++)
                    {
                        var d = (direction == 0) == horizontalFirst ? horizontal : vertical;
                        var p = new RotationCell(c.x + d.x, c.y + d.y);
                        if (d.x == 0 && d.y == 0) continue;
                        if (!rules.InBounds(p.x, p.y) || occupied.Contains(p)) continue;
                        if (!deadlockProbe && before == null) before = state.board.Select(cell => cell.Clone()).ToArray();
                        occupied.Remove(c.Position); RecordCompactMove(c, p, occupied);
                        pass = moved = stepMoved = true; break;
                    }
                    if (!stepMoved && c.IsWater && TryStepWater(c, occupied, compactContour, out var waterDest))
                    {
                        if (!deadlockProbe && before == null) before = state.board.Select(cell => cell.Clone()).ToArray();
                        occupied.Remove(c.Position);
                        if (!deadlockProbe) compactSteps.Add(new RotationCompactStep(c.id, c.Position, waterDest));
                        c.x = waterDest.x; c.y = waterDest.y; occupied.Add(waterDest);
                        pass = moved = true;
                    }
                }
                if (!pass) break;
            }
            if (moved) Emit(RotationBattleEventKind.Compact, before, steps: compactSteps);
            compactOrder.Clear();
        }
        private void RecordCompactMove(RotationBoardCell cell, RotationCell destination, HashSet<RotationCell> occupied)
        {
            if (!deadlockProbe) compactSteps.Add(new RotationCompactStep(cell.id, cell.Position, destination));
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
            // The last drop may itself seal a cavity. Check before the automatic refill,
            // even though that piece has already landed and there is no next active piece.
            CheckClosedDeadlock(true);
            if (state.status == RotationRunStatus.Lost) return true;
            if (!IsTutorial && !state.fallbackUsed)
            {
                // One fallback clear per level, retained across phase changes, saves and revives.
                state.fallbackUsed = true;
                var inside = new HashSet<RotationCell>(CurrentPhase.cells);
                if (CurrentLevel.phases.Length == 1 && !IsOnboardingProtected)
                {
                    // Single-phase 0-drop fallback: clear only blocks already inside the dashed outline
                    // (plus connected same-color extensions), without synthesizing blocks into empty cells.
                    var removed = new HashSet<RotationCell>();
                    foreach (var c in state.board)
                        if (!c.IsCement && inside.Contains(c.Position)) removed.Add(c.Position);
                    if (removed.Count > 0)
                    {
                        foreach (var line in RotationBattleGeometry.Lines(state.board, rules.LineMinimum))
                            if (line.Any(c => inside.Contains(c.Position))) foreach (var c in line) removed.Add(c.Position);
                        foreach (var group in RotationBattleGeometry.ColorGroups(state.board))
                            if (RotationBattleGeometry.LogicalBlockCount(group) >= rules.ConnectedMinimum
                                && group.Any(c => inside.Contains(c.Position)) && group.Any(c => !inside.Contains(c.Position)))
                                foreach (var c in group) removed.Add(c.Position);
                    }
                    var cells = state.board.Where(c => !c.IsCement && removed.Contains(c.Position)).ToArray();
                    var creditSet = new HashSet<RotationCell>();
                    foreach (var c in cells) if (inside.Contains(c.Position)) creditSet.Add(c.Position);
                    foreach (var c in state.board) if (c.IsCement && inside.Contains(c.Position)) creditSet.Add(c.Position);
                    foreach (var ax in PresentationAxis) if (inside.Contains(ax)) creditSet.Add(ax);
                    if (cells.Length > 0 || creditSet.Count > 0)
                    {
                        var before = state.board.Select(c => c.Clone()).ToArray();
                        RemoveBoardCells(c => !c.IsCement && removed.Contains(c.Position));
                        int points = ScorePositions(creditSet, out var breakdown);
                        state.current = null;
                        Emit(RotationBattleEventKind.Clear, before, cells, points: points, scoreBreakdown: breakdown, clearSource: RotationClearSource.Fallback);
                        ScheduleTargetPhase();
                        settlement = Settlement.Clear;
                        return true;
                    }
                }
                else
                {
                    string dominant = state.board.Where(c => !c.IsCement && !c.IsWater && !c.IsCrate && inside.Contains(c.Position)).GroupBy(c => c.color)
                        .OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault()
                        ?? (state.current != null && !state.current.IsCement && !state.current.IsWater ? state.current.color : null) ?? state.next ?? "L";
                    var original = state.board.ToArray(); var occupied = OccupiedBoard();
                    foreach (var p in CurrentPhase.cells)
                    {
                        if (occupied.Contains(p)) continue;
                        string color = original.FirstOrDefault(c => !c.IsCement && !c.IsWater && !c.IsCrate && Math.Abs(c.x - p.x) + Math.Abs(c.y - p.y) == 1)?.color ?? dominant;
                        state.board.Add(new RotationBoardCell { x = p.x, y = p.y, id = state.nextCellId++, color = color });
                    }
                    state.current = null;
                    if (CheckClear(RotationClearSource.Fallback)) return true;
                }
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
            if (state.status != RotationRunStatus.Playing || !TargetsFinished(state, CurrentLevel)) return false;
            state.current = null;
            state.status = state.levelIndex == levels.levels.Length - 1 ? RotationRunStatus.Won : RotationRunStatus.LevelComplete;
            Emit(RotationBattleEventKind.Complete, state.board); return true;
        }
        // Run once after a complete command/settlement, never during falling or animation.
        // Closed runs do not wait for the drop-limit fallback or unearned advertisement tools.
        private void CheckClosedDeadlock(bool withoutActivePiece = false)
        {
            if (deadlockProbe) return;
            RescueHintSlot = -1;
            CancelDeadlockCheck();
            if (IsTutorial || state.status != RotationRunStatus.Playing
                || state.current == null && !withoutActivePiece) return;
            bool water = LevelAllowsWater(state.levelIndex);
            bool mines = DropsRemaining > 0 && HasUntriggeredMines();
            bool permanentlyLocked = IsBoardTorqueLocked && (CurrentLevel.lockTorqueDrops <= 0 || DropsRemaining <= LockedTorqueDropsRemaining);
            for (int turn = 0; turn < (mines || permanentlyLocked ? 1 : 4); turn++)
                if (!EnclosedAtOrientation(turn, water, out bool valid) && valid) return;
            if (HasLandingRescue()) return;
            // Use the search's tool roster so a shovel-only rescue reaches the worker too.
            bool tools = DropsRemaining > 0 && state.current != null && HasOwnedRescueTool();
            if ((!water || state.board.Count == 0 || DropsRemaining == 0) && !tools && !mines)
            { Fail(ClosedDeadlockReason, FindCurrentEnclosedTargets()); return; }
            // Only the worker's immutable source snapshot is captured, never the live board.
            closedWaterCache = new HashSet<RotationRunState>(DeadlockStateComparer.Water);
            closedRescueCache = new HashSet<RotationRunState>(DeadlockStateComparer.Full);
            deadlockSearch = CreateDeadlockProbe(state).SearchClosedDeadlock(recommend: true).GetEnumerator();
        }
        internal void CancelDeadlockCheck()
        {
            deadlockSearch?.Dispose(); deadlockSearch = null; deadlockDirty = false;
            if (!deadlockProbe) { closedWaterCache?.Clear(); closedWaterCache = null; }
            if (!deadlockProbe) { closedRescueCache?.Clear(); closedRescueCache = null; }
        }
        private void InvalidateDeadlock()
        {
            if (!HasPendingDeadlock) return;
            CancelDeadlockCheck(); deadlockDirty = true;
        }
        // Returns true only when a fresh Lose event must be saved and presented by the controller.
        internal bool AdvanceDeadlockCheck()
        {
            if (!HasPendingDeadlock) return false;
            if (state.status != RotationRunStatus.Playing) { CancelDeadlockCheck(); return false; }
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            if (deadlockDirty)
            {
                events.Clear(); CheckClosedDeadlock();
                if (state.status == RotationRunStatus.Lost) return true;
                // Restarting also costs work; leave the new search for the next frame.
                return false;
            }
            for (int step = 0; step < DeadlockStepsPerFrame && deadlockSearch != null; step++)
            {
                if (!deadlockSearch.MoveNext()) { CancelDeadlockCheck(); return false; }
                var result = deadlockSearch.Current;
                if (result != DeadlockResult.Pending)
                {
                    CancelDeadlockCheck();
                    if (result == DeadlockResult.TrimRescue || result == DeadlockResult.BombRescue || result == DeadlockResult.RefillRescue)
                    {
                        RescueHintSlot = result == DeadlockResult.TrimRescue ? 0 : result == DeadlockResult.BombRescue ? 1 : 2;
                        return false;
                    }
                    if (result == DeadlockResult.Open || result == DeadlockResult.Unknown) return false;
                    events.Clear(); Fail(ClosedDeadlockReason, FindCurrentEnclosedTargets()); return true;
                }
                if ((System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0
                    >= System.Diagnostics.Stopwatch.Frequency * DeadlockMillisecondsPerFrame) break;
            }
            return false;
        }
        private IEnumerable<DeadlockResult> SearchClosedDeadlock(bool recommend = false)
        {
            // Mine rescue needs real reachable moves, not hypothetical board orientations.
            if (DropsRemaining > 0 && HasUntriggeredMines())
            {
                foreach (var result in SearchMineRescue()) yield return result;
                yield break;
            }
            if (closedRescueCache != null && closedRescueCache.Contains(state))
            { yield return DeadlockResult.Closed; yield break; }
            foreach (var result in ClosedInEveryOrientation())
            {
                if (result == DeadlockResult.Open) { yield return result; yield break; }
                if (result == DeadlockResult.Pending) yield return result;
            }
            if (recommend)
                foreach (var result in FindImmediateRescue())
                {
                    yield return result;
                    if (result != DeadlockResult.Pending) yield break;
                }
            foreach (var result in CanRescueClosedBoard())
            {
                if (result == DeadlockResult.Closed && closedRescueCache != null)
                {
                    // Eviction only costs reuse; it never turns Pending into a death verdict.
                    if (closedRescueCache.Count >= 256) closedRescueCache.Clear();
                    closedRescueCache.Add(state);
                }
                yield return result;
            }
        }
        private static RotationCell TurnCell(RotationCell cell, int turns)
        {
            for (int i = 0; i < turns; i++) cell = new RotationCell(-cell.y, cell.x);
            return cell;
        }
        private bool EnclosedAtOrientation(int turn, bool water, out bool inBounds)
        {
            collision.Clear(); inBounds = true;
            foreach (var cell in state.board)
            {
                var rotated = TurnCell(cell.Position, turn);
                if (!rules.InBounds(rotated.x, rotated.y)) inBounds = false;
                collision.Add(rotated);
            }
            foreach (var cell in PresentationAxis) collision.Add(TurnCell(cell, turn));
            enclosureActive.Clear();
            if (state.current != null)
                foreach (var cell in state.current.shape)
                    enclosureActive.Add(TurnCell(new RotationCell(cell.x + state.current.x, cell.y + state.current.y), turn));
            return inBounds && RotationBattleGeometry.HasEnclosedTarget(collision, RemainingTargets,
                rules, water, enclosureActive, ref enclosureMarks, ref enclosureQueue);
        }
        private bool HasUntriggeredMines()
        {
            var mines = CurrentPhase.mines;
            if (mines == null || mines.Length == 0) return false;
            for (int i = 0; i < mines.Length; i++)
                if (state.triggeredMines == null || !state.triggeredMines.Contains(i)) return true;
            return false;
        }
        private IEnumerable<DeadlockResult> ClosedInEveryOrientation()
        {
            bool water = LevelAllowsWater(state.levelIndex);
            bool permanentlyLocked = IsBoardTorqueLocked && (CurrentLevel.lockTorqueDrops <= 0 || DropsRemaining <= LockedTorqueDropsRemaining);
            for (int turn = 0; turn < (permanentlyLocked ? 1 : 4); turn++)
            {
                if (!EnclosedAtOrientation(turn, water, out bool valid) && valid)
                { yield return DeadlockResult.Open; yield break; }
                yield return DeadlockResult.Pending;
            }
            if (!water || state.board.Count == 0 || DropsRemaining == 0)
            { yield return DeadlockResult.Closed; yield break; }
            if (closedWaterCache != null && closedWaterCache.Contains(state))
            { yield return DeadlockResult.Closed; yield break; }

            // Future water landings can compact ordinary cells too. Explore repeated turns and
            // compaction on isolated snapshots. Each branch yields without losing its progress.
            var queue = new Queue<RotationRunState>();
            var seen = new HashSet<RotationRunState>(DeadlockStateComparer.Geometry) { state };
            queue.Enqueue(state);
            while (queue.Count > 0)
            {
                var candidate = queue.Dequeue();
                for (int turn = 0; turn < 4; turn++)
                {
                    var probe = CreateDeadlockProbe(candidate);
                    if (!probe.EnclosedAtOrientation(turn, true, out bool valid))
                    {
                        if (valid) { yield return DeadlockResult.Open; yield break; }
                        yield return DeadlockResult.Pending; continue;
                    }
                    probe.TurnDeadlockBoard(turn);
                    probe.Compact();
                    yield return DeadlockResult.Pending;
                    if (!probe.EnclosedAtOrientation(0, true, out _))
                    { yield return DeadlockResult.Open; yield break; }
                    if (seen.Add(probe.state)) queue.Enqueue(probe.state);
                    yield return DeadlockResult.Pending;
                }
            }
            // Colours do not affect water compaction. Reuse a completed geometric proof across
            // tool branches that only differ in colour; never cache a partial/unknown result.
            if (closedWaterCache != null)
                foreach (var candidate in seen)
                {
                    if (closedWaterCache.Count >= 256) closedWaterCache.Clear();
                    closedWaterCache.Add(candidate);
                    yield return DeadlockResult.Pending;
                }
            yield return DeadlockResult.Closed;
        }
        private static bool SameClosure(RotationRunState a, RotationRunState b)
        {
            // Compaction preserves cell order and properties; only positions/orientation change.
            if (a.levelIndex != b.levelIndex || a.phaseIndex != b.phaseIndex || a.targetProgress != b.targetProgress
                || !a.clearedTargetIndices.SequenceEqual(b.clearedTargetIndices)
                || a.axisTurns != b.axisTurns || a.board.Count != b.board.Count) return false;
            for (int i = 0; i < a.board.Count; i++)
                if (a.board[i].x != b.board[i].x || a.board[i].y != b.board[i].y) return false;
            return true;
        }
        // Queued states are immutable. Hash collisions are resolved by exact comparison.
        private sealed class DeadlockStateComparer : IEqualityComparer<RotationRunState>
        {
            internal static readonly DeadlockStateComparer Geometry = new DeadlockStateComparer(true);
            internal static readonly DeadlockStateComparer Water = new DeadlockStateComparer(true, true);
            internal static readonly DeadlockStateComparer Full = new DeadlockStateComparer(false);
            private readonly bool geometryOnly;
            private readonly bool waterOnly;
            private DeadlockStateComparer(bool geometryOnly, bool waterOnly = false)
            { this.geometryOnly = geometryOnly; this.waterOnly = waterOnly; }
            public int GetHashCode(RotationRunState value)
            {
                unchecked
                {
                    int hash = value.axisTurns;
                    foreach (var cell in value.board) hash = (hash * 31 + cell.x) * 31 + cell.y;
                    if (geometryOnly) return hash;
                    hash = hash * 31 + value.targetProgress;
                    hash = hash * 31 + (int)value.itemRandomState;
                    foreach (var entry in value.inventory) hash = (hash * 31 + entry.id.GetHashCode()) * 31 + entry.count;
                    return hash;
                }
            }
            public bool Equals(RotationRunState a, RotationRunState b)
            {
                if (ReferenceEquals(a, b)) return true;
                if (a == null || b == null || !SameClosure(a, b)) return false;
                if (waterOnly)
                {
                    if (a.levelIndex != b.levelIndex || a.phaseIndex != b.phaseIndex || !SamePiece(a.current, b.current)) return false;
                    for (int i = 0; i < a.board.Count; i++)
                        if (a.board[i].IsCement != b.board[i].IsCement || a.board[i].IsWater != b.board[i].IsWater
                            || a.board[i].IsCrate != b.board[i].IsCrate) return false;
                    return true;
                }
                if (geometryOnly) return true;
                if (a.levelIndex != b.levelIndex || a.phaseIndex != b.phaseIndex || a.status != b.status
                    || a.randomState != b.randomState || a.itemRandomState != b.itemRandomState
                    || a.targetProgress != b.targetProgress || a.totalScore != b.totalScore || a.lives != b.lives
                    || a.dropsUsed != b.dropsUsed || a.extraDrops != b.extraDrops || a.fallbackUsed != b.fallbackUsed
                    || a.chain != b.chain || a.clearStreak != b.clearStreak || a.nextCellId != b.nextCellId
                    || a.pieceSerial != b.pieceSerial || a.next != b.next || a.nextColor != b.nextColor
                    || a.dotSpawnCounter != b.dotSpawnCounter || !a.triggeredMines.SequenceEqual(b.triggeredMines)
                    || a.inventory.Count != b.inventory.Count || a.bag.Count != b.bag.Count || !SamePiece(a.current, b.current)) return false;
                for (int i = 0; i < a.board.Count; i++)
                {
                    var x = a.board[i]; var y = b.board[i];
                    if (x.id != y.id || x.color != y.color || x.effectId != y.effectId
                        || x.mirror != y.mirror || x.diamondMultiplier != y.diamondMultiplier) return false;
                }
                for (int i = 0; i < a.inventory.Count; i++)
                    if (a.inventory[i].id != b.inventory[i].id || a.inventory[i].count != b.inventory[i].count) return false;
                for (int i = 0; i < a.bag.Count; i++) if (a.bag[i] != b.bag[i]) return false;
                return true;
            }
            private static bool SamePiece(RotationPiece a, RotationPiece b)
            {
                if (ReferenceEquals(a, b)) return true;
                if (a == null || b == null || a.x != b.x || a.y != b.y || a.type != b.type || a.color != b.color
                    || a.effectId != b.effectId || a.shape.Length != b.shape.Length) return false;
                for (int i = 0; i < a.shape.Length; i++) if (!a.shape[i].Equals(b.shape[i])) return false;
                return true;
            }
        }
        private void TurnDeadlockBoard(int turn)
        {
            foreach (var cell in state.board)
            {
                var rotated = TurnCell(cell.Position, turn); cell.x = rotated.x; cell.y = rotated.y;
            }
            state.axisTurns = CurrentLevel.AxisNeedsOrientation ? (state.axisTurns + turn) % 4 : 0;
        }
        private RotationBattleSimulation CreateDeadlockProbe(RotationRunState snapshot)
        {
            if (deadlockWorker == null)
                deadlockWorker = new RotationBattleSimulation(levels, rules, catalog) { deadlockProbe = true };
            deadlockWorker.state = snapshot.Clone();
            deadlockWorker.closedWaterCache = closedWaterCache;
            deadlockWorker.closedRescueCache = closedRescueCache;
            deadlockWorker.events.Clear(); deadlockWorker.settlement = Settlement.None;
            deadlockWorker.pendingPhase = -1; deadlockWorker.resolving = false;
            return deadlockWorker;
        }

        private RotationCell[] FindCurrentEnclosedTargets()
        {
            collision.Clear();
            foreach (var cell in state.board) collision.Add(cell.Position);
            foreach (var cell in PresentationAxis) collision.Add(cell);
            enclosureActive.Clear();
            var piece = state.current ?? state.failedPiece;
            if (piece != null)
                foreach (var cell in piece.shape)
                    enclosureActive.Add(new RotationCell(cell.x + piece.x, cell.y + piece.y));
            return RotationBattleGeometry.FindEnclosedTargets(collision, RemainingTargets,
                rules, LevelAllowsWater(state.levelIndex), enclosureActive, ref enclosureMarks, ref enclosureQueue);
        }
        private void Fail(string reason, RotationCell[] enclosedCells = null)
        { CancelDeadlockCheck(); enclosedDeadlockCells = enclosedCells ?? Array.Empty<RotationCell>(); state.failedPiece = state.current?.Clone(); state.status = RotationRunStatus.Lost; state.current = null; state.reason = reason; Emit(RotationBattleEventKind.Lose, state.board, enclosedCells: enclosedDeadlockCells); }
        private void RotateBoard(int direction)
        {
            var before = state.board.Select(c => c.Clone()).ToArray();
            foreach (var cell in state.board)
            {
                int x = cell.x;
                cell.x = direction > 0 ? -cell.y : cell.y;
                cell.y = direction > 0 ? x : -x;
            }
            state.axisTurns = CurrentLevel.AxisNeedsOrientation ? (state.axisTurns + direction + 4) % 4 : 0;
            Emit(RotationBattleEventKind.Rotate, before, direction: direction);
            settlement = Settlement.Rotate;
        }
        private void UpdateIds() { state.levelId = CurrentLevel.id; state.phaseId = CurrentPhase.id; }
        private void Emit(RotationBattleEventKind kind, RotationBoardCell[] beforeSnapshot,
            IEnumerable<RotationBoardCell> cells = null, int direction = 0, int points = 0, IEnumerable<RotationCompactStep> steps = null,
            RotationItemEffect? effect = null, RotationScoreBreakdown scoreBreakdown = default,
            RotationClearSource clearSource = RotationClearSource.Perfect, RotationCell[] enclosedCells = null)
        {
            if (deadlockProbe) return;
            events.Add(RotationBattleEvent.FromOwnedBeforeSnapshot(kind, beforeSnapshot, state.board, cells, direction, points, CurrentPhase.cells, steps,
                Math.Max(state.chain, state.clearStreak), state.targetProgress, state.lives, effect, scoreBreakdown, clearSource,
                kind == RotationBattleEventKind.Clear && scoreBreakdown.Color > 0 ? scoreColorIds : null,
                CurrentLevel.AxisCells(state.axisTurns - (kind == RotationBattleEventKind.Rotate ? direction : 0)), enclosedCells));
            CaptureEventPresentation(events[events.Count - 1]);
        }

        private void Emit(RotationBattleEventKind kind, IEnumerable<RotationBoardCell> before,
            IEnumerable<RotationBoardCell> cells = null, int direction = 0, int points = 0, IEnumerable<RotationCompactStep> steps = null,
            RotationItemEffect? effect = null, RotationScoreBreakdown scoreBreakdown = default,
            RotationClearSource clearSource = RotationClearSource.Perfect, RotationCell[] enclosedCells = null)
        {
            if (deadlockProbe) return;
            events.Add(new RotationBattleEvent(kind, before, state.board, cells, direction, points, CurrentPhase.cells, steps,
                Math.Max(state.chain, state.clearStreak), state.targetProgress, state.lives, effect, scoreBreakdown, clearSource,
                kind == RotationBattleEventKind.Clear && scoreBreakdown.Color > 0 ? scoreColorIds : null,
                // Rotate replays start from the pre-turn shaft and turn it together with the board.
                CurrentLevel.AxisCells(state.axisTurns - (kind == RotationBattleEventKind.Rotate ? direction : 0)), enclosedCells));
            CaptureEventPresentation(events[events.Count - 1]);
        }
        private void CaptureEventPresentation(RotationBattleEvent entry)
        {
            // Cached arrays are replaced on change, so queued events retain their own phase's view.
            entry.ClearedTargets = ClearedTargets;
            entry.Mines = ActiveMines;
            entry.LockedTorqueDrops = LockedTorqueDropsRemaining;
            entry.IsCwOnly = IsBoardCwOnly;
        }

        public void ValidateState(RotationRunState saved)
        {
            if (saved == null || saved.version != 2 || saved.levelIndex < 0 || saved.levelIndex >= levels.levels.Length)
                throw new FormatException("存档关卡或版本无效");
            if (!Enum.IsDefined(typeof(RotationTutorialStep), saved.tutorialStep)) throw new FormatException("新手引导步骤无效");
            if (saved.levelRevives < 0 || saved.challengeAdCounts < 0 || saved.dotSpawnCounter < 0) throw new FormatException("存档埋点计数无效");
            if (saved.triggeredMines == null) saved.triggeredMines = new List<int>();
            ValidateItems(saved);
            bool tutorial = saved.tutorialStep != RotationTutorialStep.None;
            var level = tutorial ? TutorialLevel : levels.levels[saved.levelIndex];
            if (saved.axisTurns < 0 || saved.axisTurns > 3 || !level.AxisNeedsOrientation && saved.axisTurns != 0) throw new FormatException("存档转轴方向无效");
            var savedAxis = new HashSet<RotationCell>(level.AxisCells(saved.axisTurns));
            bool cementUnlocked = !tutorial && level.AllowsCement(RotationShapes.IsCementLevel(saved.levelIndex));
            bool waterUnlocked = !tutorial && level.AllowsWater(RotationShapes.IsWaterLevel(saved.levelIndex));
            bool allowDot = !tutorial && level.AllowsDot;
            bool allowCrate = !tutorial && level.HasCrates;
            bool customNextColor = !tutorial && (level.deck?.colors?.Length > 0 || !string.IsNullOrEmpty(level.deck?.firstPieceColor) || allowDot);
            if (!string.IsNullOrEmpty(saved.nextColor)
                    && !(cementUnlocked && RotationShapes.IsCement(saved.nextColor) || waterUnlocked && RotationShapes.IsWater(saved.nextColor) || customNextColor && RotationShapes.IsType(saved.nextColor))
                || !cementUnlocked && (saved.current?.IsCement == true || saved.failedPiece?.IsCement == true
                    || saved.board != null && saved.board.Any(c => c?.IsCement == true))
                || !waterUnlocked && (saved.current?.IsWater == true || saved.failedPiece?.IsWater == true
                    || saved.board != null && saved.board.Any(c => c?.IsWater == true))
                || !allowCrate && (saved.board != null && saved.board.Any(c => c?.IsCrate == true)))
                throw new FormatException("存档特殊方块无效");
            if (saved.phaseIndex < 0 || saved.phaseIndex >= level.phases.Length || saved.levelId != level.id || saved.phaseId != level.phases[saved.phaseIndex].id
                || saved.board == null || saved.bag == null || saved.bag.Count > 7 || saved.bag.Any(t => !RotationShapes.IsType(t))
                || !(RotationShapes.IsType(saved.next) || allowDot && RotationShapes.IsDot(saved.next)) || saved.lives < 0 || saved.lives > rules.InitialLives
                || saved.totalScore < 0 || saved.levelScore < 0 || saved.targetProgress < 0 || saved.extraDrops < 0
                || (long)level.Drops + saved.extraDrops > int.MaxValue || saved.dropsUsed < 0 || saved.dropsUsed > (long)level.Drops + saved.extraDrops
                || saved.chain < 0 || saved.clearStreak < 0 || saved.pieceSerial < 1 || saved.nextCellId < 1
                || !Enum.IsDefined(typeof(RotationRunStatus), saved.status)) throw new FormatException("存档状态无效");
            var currentPhase = level.phases[saved.phaseIndex];
            int mineCount = currentPhase.mines?.Length ?? 0;
            int prevM = -1;
            foreach (int mi in saved.triggeredMines) { if (mi <= prevM || mi >= mineCount) throw new FormatException("存档引爆雷索引无效"); prevM = mi; }
            var positions = new HashSet<RotationCell>(); var ids = new HashSet<int>();
            foreach (var cell in saved.board)
                if (cell == null || (!rules.InBounds(cell.x, cell.y) && (saved.status != RotationRunStatus.Lost
                    || Math.Abs((long)cell.x) > MaxRotatedCoordinate || Math.Abs((long)cell.y) > MaxRotatedCoordinate)) || savedAxis.Contains(cell.Position)
                    || (!RotationShapes.IsType(cell.color) && !cell.IsCement && !cell.IsWater && !cell.IsCrate)
                    || (cell.IsCement || cell.IsWater || cell.IsCrate) && (cell.mirror || cell.diamondMultiplier != 0 || !string.IsNullOrEmpty(cell.effectId))
                    || cell.id <= 0 || cell.id >= saved.nextCellId || !ids.Add(cell.id) || !positions.Add(cell.Position)) throw new FormatException("存档棋盘无效");
            if (saved.failedPiece != null && (saved.status != RotationRunStatus.Lost || !ValidPieceShape(saved.failedPiece, allowDot)))
                throw new FormatException("存档失败方块无效");
            if (saved.status == RotationRunStatus.Playing)
            {
                var piece = saved.current;
                if (piece == null || !ValidPieceShape(piece, allowDot)
                    || saved.lives == 0 || saved.dropsUsed >= (long)level.Drops + saved.extraDrops || (!tutorial && TargetsFinished(saved, level)))
                    throw new FormatException("存档当前方块无效");
                if (Cells(piece).Any(c => !rules.InBounds(c.x, c.y)
                    || savedAxis.Contains(c.Position) || positions.Contains(c.Position))) throw new FormatException("存档当前方块发生重叠");
            }
            else if (saved.current != null || !tutorial && saved.status != RotationRunStatus.Lost && !TargetsFinished(saved, level)
                || saved.status == RotationRunStatus.Won && saved.levelIndex != levels.levels.Length - 1
                || !tutorial && saved.status == RotationRunStatus.LevelComplete && saved.levelIndex == levels.levels.Length - 1)
                throw new FormatException("存档结算状态无效");
            ValidateTargets(saved, level);
            ValidateTutorialState(saved);
        }
        private static bool ValidPieceShape(RotationPiece piece, bool allowDot = false)
        {
            if (piece.IsDot)
                return allowDot && string.IsNullOrEmpty(piece.effectId) && RotationShapes.IsType(piece.color)
                    && piece.shape != null && piece.shape.Length == 1 && piece.shape[0].Equals(new RotationCell(0, 0));
            bool validColor = (piece.IsCement || piece.IsWater) ? string.IsNullOrEmpty(piece.effectId) : RotationShapes.IsType(piece.color);
            if (!RotationShapes.IsType(piece.type) || !validColor || piece.shape == null || piece.shape.Length != RotationShapes.MaxPieceCells) return false;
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
