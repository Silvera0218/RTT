using System;
using System.Collections.Generic;
using System.Linq;
using Rotation.Levels;

namespace Rotation.Battle
{
    public sealed partial class RotationBattleSimulation
    {
        private readonly RotationItemCatalog catalog;
        public RotationItemCatalog Items => catalog;
        public bool NeedsSupply => !IsTutorial && state.status == RotationRunStatus.LevelComplete && state.levelIndex + 1 >= catalog.SupplyUnlockLevel
            && catalog.All.Any();
        public RotationInventoryEntry[] Inventory => state.inventory.Where(i => catalog.IsVisible(i.id)).Select(i => i.Clone()).ToArray();
        internal int VisibleInventoryCount
        {
            get
            {
                int count = 0;
                foreach (var entry in state.inventory) if (catalog.IsVisible(entry.id)) count++;
                return count;
            }
        }
        internal RotationInventoryEntry VisibleInventoryAt(int index)
        {
            foreach (var entry in state.inventory)
                if (catalog.IsVisible(entry.id) && index-- == 0) return entry;
            return null;
        }
        public RotationSupplyState Supply => state.supply?.entered == true ? state.supply.Clone() : null;

        private void InitializeItems()
        {
            InitializeShop();
            if (state.inventory == null) state.inventory = new List<RotationInventoryEntry>();
            if (state.supply?.entered != true) state.supply = null;
            if (state.itemsInitialized) return;
            state.itemRandomState = state.randomState ^ 0x9e3779b9u;
            state.itemsInitialized = true;
        }
        private double ItemRandom()
        { state.itemRandomState = unchecked(state.itemRandomState * 1664525u + 1013904223u); return state.itemRandomState / 4294967296.0; }
        public bool GrantItem(string id, int count = 1)
        {
            if (IsTutorial || !catalog.IsVisible(id) || count <= 0) return false;
            var entry = state.inventory.FirstOrDefault(i => i.id == id);
            if (entry == null) state.inventory.Add(new RotationInventoryEntry { id = id, count = count });
            else entry.count = checked(entry.count + count);
            return true;
        }
        private string DominantColor()
        {
            string best = null;
            int maximum = 0;
            foreach (var color in RotationShapes.Types)
            {
                int count = 0;
                foreach (var cell in state.board) if (cell.color == color) count++;
                if (count > maximum || count > 0 && count == maximum && string.CompareOrdinal(color, best) < 0)
                { best = color; maximum = count; }
            }
            return best;
        }
        private bool IsQuickItem(string id)
        {
            for (int i = 0; i < 3; i++)
            {
                var entry = VisibleInventoryAt(i);
                if (entry == null) break;
                if (entry.id == id && entry.count > 0) return true;
            }
            return false;
        }
        private bool CanSpread()
        {
            PrepareCollision();
            bool missing = false;
            foreach (var cell in CurrentPhase.cells) if (!collision.Contains(cell)) { missing = true; break; }
            if (!missing) return false;
            // Eligibility needs only one empty neighbouring cell, not a sorted spread result.
            if (state.board.Count == 0)
            {
                foreach (var direction in RotationBattleGeometry.SpreadDirections)
                    if (rules.InBounds(direction.x, direction.y) && !collision.Contains(direction)) return true;
            }
            else foreach (var cell in state.board)
                foreach (var direction in RotationBattleGeometry.SpreadDirections)
                {
                    var point = new RotationCell(cell.x + direction.x, cell.y + direction.y);
                    if (rules.InBounds(point.x, point.y) && !collision.Contains(point)) return true;
                }
            return false;
        }
        public bool CanUseItem(string id)
        {
            var item = catalog.Get(id);
            if (IsTutorial || state.status != RotationRunStatus.Playing || state.current == null || item == null
                || !IsQuickItem(id)) return false;
            if (item.Special) return item.Id != state.current.effectId && DropsRemaining >= 1 + item.Cost;
            switch (item.Effect)
            {
                case RotationItemEffect.Dye: return DominantColor() is string color && color != state.current.color;
                case RotationItemEffect.Repair: return state.lives < Math.Min(rules.InitialLives, item.Maximum);
                case RotationItemEffect.Supply: return (long)CurrentLevel.Drops + state.extraDrops + SupplyAmount <= int.MaxValue;
                case RotationItemEffect.Swap: return catalog.HasUnlockedSpecial(state.levelIndex);
                case RotationItemEffect.Spread: return CanSpread();
                default: return false;
            }
        }
        private int SupplyAmount => checked(3 + RotationBattleRules.Round(CurrentLevel.Drops * .1));
        public bool TryUseItem(string id)
        {
            events.Clear();
            if (!CanUseItem(id)) return false;
            var item = catalog.Get(id);
            var entry = state.inventory.First(i => i.id == id);
            switch (item.Effect)
            {
                case RotationItemEffect.Dye: state.current.color = DominantColor(); break;
                case RotationItemEffect.Repair: state.lives = (int)Math.Min(Math.Min(rules.InitialLives, item.Maximum), (long)state.lives + item.Amount); break;
                case RotationItemEffect.Supply: state.extraDrops = checked(state.extraDrops + SupplyAmount); break;
                case RotationItemEffect.Swap:
                    var pool = catalog.Unlocked(state.levelIndex).Where(i => i.Special).ToArray();
                    GrantItem(pool[(int)(ItemRandom() * pool.Length)].Id); break;
                case RotationItemEffect.Spread: Spread(); break;
                default: state.current.effectId = item.Id; break;
            }
            if (--entry.count == 0) state.inventory.Remove(entry);
            if (item.Effect == RotationItemEffect.Spread)
            {
                state.chain = 0;
                if (!CheckClear(RotationClearSource.Tool) && !Complete()) EnsureActiveSpace();
                Resolve();
            }
            return true;
        }
        private List<RotationCell> SpreadRing()
        {
            var basis = state.board.Count > 0 ? state.board.Select(c => c.Position).ToArray() : new[] { new RotationCell(0, 0) };
            var occupied = RotationBattleGeometry.Occupied(state.board); var ring = new List<RotationCell>(); var seen = new HashSet<RotationCell>();
            foreach (var c in basis) foreach (var d in RotationBattleGeometry.SpreadDirections)
            {
                var p = new RotationCell(c.x + d.x, c.y + d.y);
                if (rules.InBounds(p.x, p.y) && !occupied.Contains(p) && seen.Add(p)) ring.Add(p);
            }
            double cx = basis.Average(c => (double)c.x), cy = basis.Average(c => (double)c.y);
            bool clockwise = cx > 0 || cx == 0 && cy >= 0;
            double start = cx != 0 || cy != 0 ? Math.Atan2(cy, cx) : Math.PI / 2;
            double Angle(RotationCell p)
            { double a = clockwise ? start - Math.Atan2(p.y, p.x) : Math.Atan2(p.y, p.x) - start; return (a % (2 * Math.PI) + 2 * Math.PI) % (2 * Math.PI); }
            return ring.OrderBy(Angle).ThenBy(p => p.x * p.x + p.y * p.y).Take(32).ToList();
        }
        private void Spread()
        {
            string dominant = DominantColor();
            string[] colors = { "I", "J", "L", "O", "S", "T", "Z" };
            var before = state.board.Select(c => c.Clone()).ToArray();
            foreach (var p in SpreadRing()) state.board.Add(new RotationBoardCell { id = state.nextCellId++, x = p.x, y = p.y,
                color = dominant != null && ItemRandom() < .6 ? dominant : colors[(int)(ItemRandom() * colors.Length)] });
            Emit(RotationBattleEventKind.Compact, before);
        }
        private void EnsureActiveSpace()
        {
            if (state.current == null || Valid(Cells(state.current))) return;
            state.current.x = 0; state.current.y = SpawnHeight;
            if (!Valid(Cells(state.current))) Fail("道具效果后的结构堵住了进料口");
        }
        private bool CanRescue()
        {
            if (DropsRemaining <= 0) return false;
            bool Rescue(RotationItemDefinition item) => item != null && (item.Effect == RotationItemEffect.Pack
                || item.Effect == RotationItemEffect.Heavy || item.Effect == RotationItemEffect.Blast || item.Effect == RotationItemEffect.Mirror);
            var active = catalog.Get(state.current?.effectId);
            if (Rescue(active) && DropsRemaining >= 1 + active.Cost) return true;
            foreach (var entry in Inventory.Take(3))
            {
                var item = catalog.Get(entry.id);
                if (item == null || entry.count <= 0) continue;
                if (item.Effect == RotationItemEffect.Spread && SpreadRing().Count > 0
                    && CurrentPhase.cells.Any(p => !state.board.Any(c => c.Position.Equals(p)))) return true;
                if (Rescue(item) && DropsRemaining >= 1 + item.Cost) return true;
                if (item.Effect == RotationItemEffect.Swap && catalog.Unlocked(state.levelIndex).Any(i => Rescue(i) && DropsRemaining >= 1 + i.Cost)) return true;
            }
            return false;
        }

        // Returns whether the standard clear/compaction pipeline must run before spawning.
        private bool ApplyLandingEffect(RotationBoardCell[] cells, RotationItemDefinition item)
        {
            if (item == null) return false;
            var before = state.board.Select(c => c.Clone()).ToArray();
            var ids = new HashSet<int>(cells.Select(c => c.id));
            string color = cells[0].color; bool compact = false;
            switch (item.Effect)
            {
                case RotationItemEffect.Column:
                    var columns = new HashSet<int>(cells.Select(c => c.x));
                    foreach (var c in state.board) if (columns.Contains(c.x) && !c.mirror) c.color = color;
                    break;
                case RotationItemEffect.Coin: if (catalog.ShopEnabled) foreach (var c in cells) c.coin = true; break;
                case RotationItemEffect.Pack:
                    state.board.RemoveAll(c => ids.Contains(c.id)); RepackRadially(); compact = true; break;
                case RotationItemEffect.Mirror:
                    int left = cells.Count(c => c.x < 0), right = cells.Count(c => c.x > 0);
                    double average = cells.Average(c => (double)c.x);
                    if (left != right || Math.Abs(average) > .0001)
                    {
                        bool fromLeft = average < 0 || left > right;
                        foreach (var c in state.board.Where(c => fromLeft ? c.x < 0 : c.x > 0).ToArray())
                        {
                            if (!rules.InBounds(-c.x, c.y) || state.board.Any(other => other.x == -c.x && other.y == c.y)) continue;
                            state.board.Add(new RotationBoardCell { id = state.nextCellId++, x = -c.x, y = c.y, color = c.color, mirror = true });
                        }
                    }
                    break;
                case RotationItemEffect.Diamond:
                    foreach (var c in state.board) if (c.color == color && !c.mirror) c.diamondMultiplier = Math.Max(c.diamondMultiplier, item.Amount);
                    break;
                case RotationItemEffect.Blast:
                    int snapshot = state.levelScore;
                    var removed = state.board.Where(c => c.color == color && !c.mirror).ToArray();
                    state.board.RemoveAll(c => c.color == color && !c.mirror);
                    int points = Score(removed, out var breakdown);
                    // Compound the configured percentage, then round once, as in v5.
                    var denominator = System.Numerics.BigInteger.Pow(100, removed.Length);
                    var growth = System.Numerics.BigInteger.Pow(100 + item.Amount, removed.Length) - denominator;
                    int extra = checked((int)(((System.Numerics.BigInteger)snapshot * growth * 2 + denominator) / (denominator * 2)));
                    state.totalScore = checked(state.totalScore + extra); state.levelScore = checked(state.levelScore + extra);
                    Emit(RotationBattleEventKind.Clear, before, removed, points: checked(points + extra), effect: item.Effect, scoreBreakdown: breakdown.WithBlast(extra), clearSource: RotationClearSource.Blast); compact = true; break;
            }
            // Landing powers are single-use; persistent coin/diamond/mirror marks live on cells.
            foreach (var c in state.board) if (ids.Contains(c.id)) c.effectId = null;
            if (compact && item.Effect != RotationItemEffect.Blast) Emit(RotationBattleEventKind.Compact, before, effect: item.Effect);
            else if (!compact) Emit(RotationBattleEventKind.Effect, before, effect: item.Effect);
            return compact;
        }
        private void LockHeavy(RotationPiece piece, RotationItemDefinition item)
        {
            var before = state.board.Select(c => c.Clone()).ToArray();
            state.current = null; state.chain = 0; state.dropsUsed = checked(state.dropsUsed + 1 + item.Cost);
            var landed = new List<RotationBoardCell>();
            foreach (var raw in Cells(piece).OrderBy(c => c.y).ThenBy(c => c.x))
            {
                int? obstacle = null;
                foreach (var c in state.board.Concat(landed)) if (c.x == raw.x && c.y < raw.y && (!obstacle.HasValue || c.y > obstacle.Value)) obstacle = c.y;
                if (raw.x == 0 && raw.y > 0 && (!obstacle.HasValue || obstacle.Value < 0)) obstacle = 0;
                if (!obstacle.HasValue) continue; // v5 heavy misses vanish without losing a life.
                raw.y = obstacle.Value + 1; raw.id = state.nextCellId++; landed.Add(raw);
            }
            var removed = state.board.Where(c => landed.Any(l => l.x == c.x && c.y < landed.Where(l => l.x == c.x).Min(l => l.y))).ToArray();
            state.board.RemoveAll(c => removed.Any(r => r.id == c.id));
            var batch = removed.Concat(landed).ToArray();
            int points = 0;
            var breakdown = default(RotationScoreBreakdown);
            if (batch.Length > 0)
            {
                points = Score(batch, out breakdown);
                int extra = RotationBattleRules.Round(batch.Length * Math.Min(3, batch.Length / 3) * rules.PointsPerCell
                    * (1 + rules.ComboStep * (Math.Max(state.chain, state.clearStreak) - 1)));
                state.totalScore = checked(state.totalScore + extra); state.levelScore = checked(state.levelScore + extra); points += extra;
                breakdown = breakdown.WithHeavy(extra);
            }
            Emit(RotationBattleEventKind.Clear, before, batch, points: points, effect: item.Effect, scoreBreakdown: breakdown);
            Compact();
            double mean = landed.Count > 0 ? landed.Average(c => (double)c.x) : 0;
            int direction = item.RetainTorque ? mean >= rules.TorqueThreshold ? -1 : mean <= -rules.TorqueThreshold ? 1 : 0 : 0;
            if (CheckClear() || Complete()) return;
            if (direction != 0)
            {
                RotateBoard(direction);
            }
            else { state.clearStreak = 0; if (!CheckDropLimit() && !Deadlock()) Spawn(); }
        }

        public bool PrepareSupply()
        {
            if (!NeedsSupply) return false;
            if (state.supply?.entered == true) return true;
            state.supply = new RotationSupplyState { entered = true, levelIndex = state.levelIndex,
                freeRefreshes = catalog.FreeRefreshes, adRefreshes = catalog.AdRefreshes, options = SupplyOptions(Array.Empty<string>()) };
            return true;
        }
        private string[] SupplyOptions(string[] previous)
        {
            List<RotationItemDefinition> Shuffle(IEnumerable<RotationItemDefinition> source)
            {
                var result = source.ToList();
                for (int i = result.Count - 1; i > 0; i--) { int j = (int)(ItemRandom() * (i + 1)); var a = result[i]; result[i] = result[j]; result[j] = a; }
                return result;
            }
            var pool = catalog.Unlocked(state.levelIndex);
            var ordinary = Shuffle(pool.Where(i => !i.Special)); var special = Shuffle(pool.Where(i => i.Special));
            var options = new List<RotationItemDefinition>();
            if (ordinary.Count > 0) options.Add(ordinary[0]); if (special.Count > 0) options.Add(special[0]);
            var newly = pool.FirstOrDefault(i => i.UnlockStage == state.levelIndex);
            if (previous.Length == 0 && newly != null && !options.Contains(newly)) options.Add(newly);
            var remaining = Shuffle(pool.Where(i => !options.Contains(i)));
            while (options.Count < 3 && remaining.Count > 0)
            {
                var item = remaining.FirstOrDefault(i => !previous.Contains(i.Id)) ?? remaining[0];
                options.Add(item); remaining.Remove(item);
            }
            return Shuffle(options).Select(i => i.Id).ToArray();
        }
        public bool SelectSupply(string id)
        {
            var s = state.supply;
            if (!NeedsSupply || s?.entered != true || s.claimed || !s.options.Contains(id)) return false;
            s.selected = id; return true;
        }
        public bool ClaimSupply()
        {
            var s = state.supply;
            if (!NeedsSupply || s?.entered != true || s.claimed || string.IsNullOrEmpty(s.selected) || !s.options.Contains(s.selected)) return false;
            GrantItem(s.selected); s.received = s.selected; s.selected = null; s.claimed = true; return true;
        }
        public bool RefreshSupply(bool completedAd)
        {
            var s = state.supply;
            if (!NeedsSupply || s?.entered != true || s.claimed) return false;
            if (completedAd) { if (s.freeRefreshes != 0 || s.adRefreshes <= 0) return false; s.adRefreshes--; }
            else { if (s.freeRefreshes <= 0) return false; s.freeRefreshes--; }
            s.options = SupplyOptions(s.options); s.selected = null; return true;
        }
        private void ValidateItems(RotationRunState saved)
        {
            var inventory = saved.inventory ?? new List<RotationInventoryEntry>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in inventory)
                if (entry == null || entry.count <= 0 || catalog.Get(entry.id) == null || !ids.Add(entry.id)) throw new FormatException("存档道具库存无效");
            bool ValidEffect(string id) => string.IsNullOrEmpty(id) || catalog.Get(id)?.Special == true;
            if (!ValidEffect(saved.current?.effectId) || !ValidEffect(saved.failedPiece?.effectId)) throw new FormatException("存档功能方块无效");
            if (saved.current != null && catalog.Get(saved.current.effectId) is RotationItemDefinition active
                && (long)levels.levels[saved.levelIndex].Drops + saved.extraDrops - saved.dropsUsed < 1L + active.Cost)
                throw new FormatException("存档功能方块投放预算不足");
            if (saved.board != null && saved.board.Any(c => c != null && (!ValidEffect(c.effectId) || c.diamondMultiplier < 0)))
                throw new FormatException("存档功能格无效");
            var purchases = saved.shopPurchases ?? new List<RotationInventoryEntry>();
            ids.Clear();
            foreach (var entry in purchases)
                if (entry == null || entry.count < 0 || catalog.Get(entry.id) == null || !ids.Add(entry.id)) throw new FormatException("存档购买次数无效");
            var s = saved.supply;
            if (s?.entered != true) return; // Unity serializes absent inline classes as empty objects.
            if (saved.status != RotationRunStatus.LevelComplete || s.levelIndex != saved.levelIndex || saved.levelIndex + 1 < catalog.SupplyUnlockLevel
                || s.options == null || s.options.Length != 3 || s.options.Distinct().Count() != 3
                || s.options.Any(id => catalog.Get(id) == null || catalog.Get(id).UnlockStage > saved.levelIndex)
                || s.freeRefreshes < 0 || s.freeRefreshes > catalog.FreeRefreshes || s.adRefreshes < 0 || s.adRefreshes > catalog.AdRefreshes
                || !string.IsNullOrEmpty(s.selected) && (s.claimed || !s.options.Contains(s.selected))
                || s.claimed && !s.options.Contains(s.received) || !s.claimed && !string.IsNullOrEmpty(s.received))
                throw new FormatException("存档补给状态无效");
        }
    }
}
