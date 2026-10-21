using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Rotation.Battle
{
    public enum RotationItemEffect { Dye, Repair, Supply, Swap, Spread, Column, Coin, Pack, Heavy, Mirror, Diamond, Blast }

    /// <summary>Immutable per-session copy of the exported configuration. IDs are gameplay contracts.</summary>
    public sealed class RotationItemDefinition
    {
        public string Id { get; }
        public string Name { get; }
        public string Description { get; }
        public string SpriteName { get; }
        public RotationItemEffect Effect { get; }
        public int UnlockStage { get; }
        public int Cost { get; }
        public int BasePrice { get; }
        public bool RetainTorque { get; }
        public bool Special => Effect >= RotationItemEffect.Column;
        public int Amount { get; }
        public int Maximum { get; }
        internal RotationItemDefinition(string id, string name, string description, string sprite, RotationItemEffect effect,
            int unlock, int cost, bool torque, int amount, int maximum, int basePrice)
        { Id = id; Name = name; Description = description; SpriteName = sprite; Effect = effect;
            UnlockStage = unlock; Cost = cost; RetainTorque = torque; Amount = amount; Maximum = maximum; BasePrice = basePrice; }
    }

    public sealed class RotationItemCatalog
    {
        private readonly Dictionary<string, RotationItemDefinition> items;
        public static readonly RotationItemCatalog Empty = new RotationItemCatalog(Array.Empty<global::ItemConfigCfg>(), Array.Empty<global::SpecialBlockConfigCfg>());
        public IEnumerable<RotationItemDefinition> All => items.Values.OrderBy(i => i.Id, StringComparer.Ordinal);
        public bool ShopEnabled { get; }
        public bool IsVisible(string id) => Get(id) is RotationItemDefinition item && (ShopEnabled || item.Effect != RotationItemEffect.Coin);
        public int SupplyUnlockLevel { get; }
        public int FreeRefreshes { get; }
        public int AdRefreshes { get; }
        private static readonly Dictionary<string, string> Sprites = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "prop_bianse", "prop_bianse" }, { "prop_shengming", "prop_shengming" }, { "prop_buchong", "prop_buchong" },
            { "prop_huankuai", "prop_huankuai" }, { "prop_manyan", "prop_manyan" },
            { "func_bianse", "square_bianse" }, { "func_jinbi", "square_jinbi" }, { "func_shousuo", "square_shousuo" },
            { "func_chaozhong", "square_chaozhong" }, { "func_mirror", "square_mirror" },
            { "func_zhuanshi", "square_zuanshi" }, { "func_baozha", "square_baozha" }
        };
        public RotationItemCatalog(IEnumerable<global::ItemConfigCfg> ordinary, IEnumerable<global::SpecialBlockConfigCfg> special,
            Func<string, string> readConstant = null, bool shopEnabled = true)
        {
            ShopEnabled = shopEnabled;
            int Constant(string key, int fallback) => readConstant?.Invoke("rotation_supply_" + key) is string value
                ? int.Parse(value, CultureInfo.InvariantCulture) : fallback;
            SupplyUnlockLevel = Constant("unlockLevel", 3); FreeRefreshes = Constant("freeRefreshes", 1); AdRefreshes = Constant("adRefreshes", 3);
            if (SupplyUnlockLevel < 1 || FreeRefreshes < 0 || AdRefreshes < 0) throw new FormatException("Invalid supply constants.");
            items = new Dictionary<string, RotationItemDefinition>(StringComparer.Ordinal);
            foreach (var row in ordinary)
            {
                if (!int.TryParse(row.id, out int id) || id < 10001 || id > 10005) throw new FormatException("Unknown item ID: " + row.id);
                Add(row.id, row.name, row.des, row.des_params, row.res_path, (RotationItemEffect)(id - 10001), row.unlock_stage, 0, false, row.base_price);
            }
            foreach (var row in special)
            {
                if (!int.TryParse(row.id, out int id) || id < 20001 || id > 20007 || row.cost < 0 || row.cost == int.MaxValue)
                    throw new FormatException("Invalid special block: " + row.id);
                Add(row.id, row.name, row.des, row.des_params, row.res_path, RotationItemEffect.Column + (id - 20001), row.unlock_stage, row.cost, row.retain_torque, row.base_price);
            }
        }
        private void Add(string id, string name, string description, int[] parameters, string resource, RotationItemEffect effect, int unlock, int cost, bool torque, int basePrice)
        {
            if (string.IsNullOrWhiteSpace(name) || unlock < 0 || basePrice < 0 || !Sprites.TryGetValue(resource ?? "", out string sprite))
                throw new FormatException("Invalid item resource/name/unlock: " + id);
            int amount = parameters?.Length > 0 ? parameters[0] : effect == RotationItemEffect.Repair ? 1 : 3;
            int maximum = parameters?.Length > 1 ? parameters[1] : 3;
            if (amount <= 0 || maximum <= 0) throw new FormatException("Invalid item parameters: " + id);
            string text = string.Format(CultureInfo.InvariantCulture, description ?? "", parameters?.Select(p => (object)p).ToArray() ?? Array.Empty<object>());
            items.Add(id, new RotationItemDefinition(id, name, text, sprite, effect, unlock, cost, torque, amount, maximum, basePrice));
        }
        public void ValidateComplete()
        {
            if (items.Count != 12) throw new FormatException("Rotation requires five items and seven special blocks.");
            if (Unlocked(SupplyUnlockLevel - 1).Length < 3) throw new FormatException("The first supply requires at least three unlocked items.");
        }
        public RotationItemDefinition Get(string id) => id != null && items.TryGetValue(id, out var item) ? item : null;
        internal bool HasUnlockedSpecial(int stage)
        {
            foreach (var item in items.Values)
                if (item.Special && item.UnlockStage <= stage && IsVisible(item.Id)) return true;
            return false;
        }
        public RotationItemDefinition[] Unlocked(int stage) => All.Where(i => i.UnlockStage <= stage && IsVisible(i.Id)).ToArray();
    }
}
