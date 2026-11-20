using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Rotation.Battle
{
    public enum RotationItemEffect { Dye, Repair, Supply, Swap, Spread, Column, Pack, Heavy, Mirror, Diamond, Blast, Bomb, Trim }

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
        public bool RetainTorque { get; }
        public bool Special { get; }
        public int Amount { get; }
        public int Maximum { get; }
        internal RotationItemDefinition(string id, string name, string description, string sprite, RotationItemEffect effect,
            int unlock, int cost, bool torque, int amount, int maximum, bool special)
        { Id = id; Name = name; Description = description; SpriteName = sprite; Effect = effect;
            UnlockStage = unlock; Cost = cost; RetainTorque = torque; Amount = amount; Maximum = maximum; Special = special; }
    }

    public sealed class RotationItemCatalog
    {
        private readonly Dictionary<string, RotationItemDefinition> items;
        public static readonly RotationItemCatalog Empty = new RotationItemCatalog(Array.Empty<global::ItemConfigCfg>(), Array.Empty<global::SpecialBlockConfigCfg>());
        public IEnumerable<RotationItemDefinition> All => items.Values.OrderBy(i => i.Id, StringComparer.Ordinal);
        public const string SameColorId = "10006", BombId = "10007", RefillId = "10008";
        public RotationItemDefinition AtSlot(int index) => Get(index == 0 ? SameColorId : index == 1 ? BombId : index == 2 ? RefillId : null);
        // Keep retired item definitions/IDs readable for old inventories, but never offer health repair.
        public bool IsVisible(string id) => (DeveloperItemsEnabled || id == SameColorId || id == BombId || id == RefillId)
            && Get(id) is RotationItemDefinition item && item.Effect != RotationItemEffect.Repair;
#if UNITY_EDITOR
        public bool DeveloperItemsEnabled { get; internal set; }
#else
        private const bool DeveloperItemsEnabled = false;
#endif
        internal bool IsUnlocked(RotationItemDefinition item, int stage) => DeveloperItemsEnabled || item.UnlockStage <= stage;
        public int SupplyUnlockLevel { get; }
        private static readonly Dictionary<string, string> Sprites = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "prop_bianse", "prop_bianse" }, { "prop_shengming", "prop_shengming" }, { "prop_buchong", "prop_buchong" },
            { "prop_huankuai", "prop_huankuai" }, { "prop_manyan", "prop_manyan" }, { "prop_chanzi", "prop_chanzi" },
            { "prop_tongse", "prop_tongse" }, { "prop_zhadan", "prop_zhadan" }, { "prop_tianchong", "prop_buchong" },
            { "func_bianse", "square_bianse" }, { "func_shousuo", "square_shousuo" },
            { "func_chaozhong", "square_chaozhong" }, { "func_mirror", "square_mirror" },
            { "func_zhuanshi", "square_zuanshi" }, { "func_baozha", "square_baozha" }
        };
        private static readonly Dictionary<string, RotationItemEffect> SpecialEffects = new Dictionary<string, RotationItemEffect>(StringComparer.Ordinal)
        {
            { "20001", RotationItemEffect.Column }, { "20003", RotationItemEffect.Pack },
            { "20004", RotationItemEffect.Heavy }, { "20005", RotationItemEffect.Mirror },
            { "20006", RotationItemEffect.Diamond }, { "20007", RotationItemEffect.Blast }
        };
        public RotationItemCatalog(IEnumerable<global::ItemConfigCfg> ordinary, IEnumerable<global::SpecialBlockConfigCfg> special,
            Func<string, string> readConstant = null)
        {
            int Constant(string key, int fallback) => readConstant?.Invoke("rotation_supply_" + key) is string value
                ? int.Parse(value, CultureInfo.InvariantCulture) : fallback;
            SupplyUnlockLevel = Constant("unlockLevel", 3);
            if (SupplyUnlockLevel < 1) throw new FormatException("Invalid supply constants.");
            items = new Dictionary<string, RotationItemDefinition>(StringComparer.Ordinal);
            foreach (var row in ordinary)
            {
                if (!int.TryParse(row.id, out int id) || id < 10001 || id > 10008) throw new FormatException("Unknown item ID: " + row.id);
                var effect = id == 10006 ? RotationItemEffect.Trim : id == 10007 ? RotationItemEffect.Bomb
                    : id == 10008 ? RotationItemEffect.Spread : (RotationItemEffect)(id - 10001);
                Add(row.id, row.name, row.des, row.des_params, row.res_path, effect, row.unlock_stage, 0, effect == RotationItemEffect.Column);
            }
            foreach (var row in special)
            {
                if (row.id == null || !SpecialEffects.TryGetValue(row.id, out var effect) || row.cost < 0 || row.cost == int.MaxValue)
                    throw new FormatException("Invalid special block: " + row.id);
                Add(row.id, row.name, row.des, row.des_params, row.res_path, effect, row.unlock_stage, row.cost, row.retain_torque, true);
            }
        }
        private void Add(string id, string name, string description, int[] parameters, string resource, RotationItemEffect effect, int unlock, int cost, bool torque, bool special = false)
        {
            if (string.IsNullOrWhiteSpace(name) || unlock < 0 || !Sprites.TryGetValue(resource ?? "", out string sprite))
                throw new FormatException("Invalid item resource/name/unlock: " + id);
            int amount = parameters?.Length > 0 ? parameters[0] : effect == RotationItemEffect.Repair ? 1 : 3;
            int maximum = parameters?.Length > 1 ? parameters[1] : 3;
            if (amount <= 0 || maximum <= 0) throw new FormatException("Invalid item parameters: " + id);
            string text = string.Format(CultureInfo.InvariantCulture, description ?? "", parameters?.Select(p => (object)p).ToArray() ?? Array.Empty<object>());
            items.Add(id, new RotationItemDefinition(id, name, text, sprite, effect, unlock, cost, torque, amount, maximum, special));
        }
        public void ValidateComplete()
        {
            if (items.Count != 14 || AtSlot(0) == null || AtSlot(1) == null || AtSlot(2) == null)
                throw new FormatException("Rotation requires the preserved catalog and three visible tools.");
            if (Unlocked(0).Length == 0) throw new FormatException("The first automatic reward requires an unlocked item.");
        }
        public RotationItemDefinition Get(string id) => id != null && items.TryGetValue(id, out var item) ? item : null;
        internal bool HasUnlockedSpecial(int stage)
        {
            foreach (var item in items.Values)
                if (item.Special && item.Effect != RotationItemEffect.Diamond && IsUnlocked(item, stage) && IsVisible(item.Id)) return true;
            return false;
        }
        public RotationItemDefinition[] Unlocked(int stage) => All.Where(i => i.Effect != RotationItemEffect.Diamond && IsUnlocked(i, stage) && IsVisible(i.Id)).ToArray();
    }
}
