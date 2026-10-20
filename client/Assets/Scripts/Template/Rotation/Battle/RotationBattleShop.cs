using System;
using System.Collections.Generic;
using System.Linq;

namespace Rotation.Battle
{
    /// <summary>v5 per-run purchase pricing. An unrepresentable price cannot be purchased.</summary>
    public static class RotationShopPricing
    {
        public static bool TryPrice(int basePrice, int purchases, out int price)
        {
            price = 0;
            if (basePrice < 0 || purchases < 0) return false;
            if (basePrice == 0) return true;
            long a = 3, b = 5;
            long multiplier;
            if (purchases < 4) multiplier = new[] { 1, 2, 3, 5 }[purchases];
            else
            {
                for (int n = 3; n < purchases; n++)
                {
                    long next = b + (a * 6 + 5) / 10; a = b; b = next;
                    if (b > int.MaxValue) return false;
                }
                multiplier = b;
            }
            long amount = basePrice * multiplier;
            if (amount > int.MaxValue) return false;
            price = (int)amount; return true;
        }
    }
    public sealed partial class RotationBattleSimulation
    {
        public bool ShopEnabled => catalog.ShopEnabled;
        public bool CanShop => ShopEnabled && NeedsSupply && state.supply?.entered == true;
        public RotationItemDefinition[] ShopItems => catalog.Unlocked(state.levelIndex);
        public int OwnedItemCount(string id) => state.inventory.FirstOrDefault(i => i.id == id)?.count ?? 0;
        public int PurchaseCount(string id) => state.shopPurchases.FirstOrDefault(i => i.id == id)?.count ?? 0;
        public bool TryGetBuyPrice(string id, out int price)
        {
            price = 0; var item = catalog.Get(id);
            return item != null && catalog.IsVisible(id) && item.UnlockStage <= state.levelIndex
                && RotationShopPricing.TryPrice(item.BasePrice, PurchaseCount(id), out price);
        }
        public bool CanBuyItem(string id) => CanShop && TryGetBuyPrice(id, out int price) && state.coins >= price
            && OwnedItemCount(id) < int.MaxValue && PurchaseCount(id) < int.MaxValue;
        public bool TryBuyItem(string id, Func<RotationRunState, bool> persist = null)
        {
            if (!CanBuyItem(id) || !TryGetBuyPrice(id, out int price)) return false;
            var before = persist == null ? null : state.Clone();
            // All arithmetic and eligibility checks precede mutation.
            int owned = checked(OwnedItemCount(id) + 1), purchases = checked(PurchaseCount(id) + 1), coins = checked(state.coins - price);
            var inventory = state.inventory.FirstOrDefault(i => i.id == id);
            var counter = state.shopPurchases.FirstOrDefault(i => i.id == id);
            if (inventory == null) state.inventory.Add(new RotationInventoryEntry { id = id, count = owned }); else inventory.count = owned;
            if (counter == null) state.shopPurchases.Add(new RotationInventoryEntry { id = id, count = purchases }); else counter.count = purchases;
            state.coins = coins;
            try
            {
                if (persist != null && !persist(state.Clone())) { state = before; return false; }
                return true;
            }
            catch { state = before; throw; }
        }
        private void InitializeShop()
        {
            if (state.shopPurchases == null) state.shopPurchases = new List<RotationInventoryEntry>();
            if (ShopEnabled) return;
            if (state.current?.effectId == "20002") state.current.effectId = null;
            if (state.failedPiece?.effectId == "20002") state.failedPiece.effectId = null;
            var supply = state.supply;
            if (supply?.entered != true || supply.claimed || supply.options == null) return;
            var candidates = catalog.Unlocked(state.levelIndex).Select(i => i.Id).Where(id => !supply.options.Contains(id)).ToList();
            for (int i = 0; i < supply.options.Length; i++)
            {
                if (catalog.IsVisible(supply.options[i])) continue;
                if (candidates.Count == 0) throw new FormatException("Supply has no replacement for a disabled item.");
                if (supply.selected == supply.options[i]) supply.selected = null;
                supply.options[i] = candidates[0]; candidates.RemoveAt(0);
            }
        }
    }
}
