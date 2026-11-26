using System;
using Rotation.Levels;

namespace Rotation.Battle
{
    public enum RotationPauseBlock { None = 0, Cement = 2, Water = 3 }

    // Help entries are not inventory items: natural blocks must never enter the reward pool.
    public sealed class RotationPauseEntry
    {
        public readonly string Id, Name, Description;
        public readonly RotationItemDefinition Item;
        public readonly RotationPauseBlock Block;
        public RotationPauseEntry(RotationItemDefinition item)
        {
            Item = item ?? throw new ArgumentNullException(nameof(item));
            Id = item.Id; Name = item.Name; Description = item.Description;
        }
        private RotationPauseEntry(RotationPauseBlock block, string name, string description)
        { Block = block; Id = "pause." + block; Name = name; Description = description; }

        private static readonly RotationPauseEntry CementEntry = new RotationPauseEntry(RotationPauseBlock.Cement,
            "水泥方块", "第17关起部分关卡随机出现。\n不能染色或消除，但会随结构收拢向中心移动。");
        private static readonly RotationPauseEntry WaterEntry = new RotationPauseEntry(RotationPauseBlock.Water,
            "水玻璃方块", "第9关起部分关卡随机出现，不能染色。\n落地后自动滑入缝隙，途经水玻璃会一并带动。");
        private static readonly RotationPauseEntry[] Cement = { CementEntry };
        private static readonly RotationPauseEntry[] Water = { WaterEntry };
        private static readonly RotationPauseEntry[] WaterAndCement = { WaterEntry, CementEntry };

        public static RotationPauseEntry[] Tools(RotationItemCatalog catalog)
        {
            var result = new RotationPauseEntry[3];
            for (int i = 0; i < result.Length; i++) result[i] = new RotationPauseEntry(catalog.AtSlot(i));
            return result;
        }
        public static RotationPauseEntry[] Blocks(int stage) => RotationShapes.IsWaterLevel(stage) ? Water
            : RotationShapes.IsCementLevel(stage) ? Cement
            : Array.Empty<RotationPauseEntry>();
        public static bool IsAvailable(RotationPauseBlock block, int stage)
        {
            var entries = Blocks(stage);
            for (int i = 0; i < entries.Length; i++) if (entries[i].Block == block) return true;
            return false;
        }
        public static RotationPauseEntry[] Blocks(RotationLevelDocument levels, int stage)
        {
            if (levels?.levels == null || stage < 0 || stage >= levels.levels.Length) return Blocks(stage);
            var level = levels.levels[stage];
            bool water = level.AllowsWater(RotationShapes.IsWaterLevel(stage));
            bool cement = level.AllowsCement(RotationShapes.IsCementLevel(stage));
            if (water && cement) return WaterAndCement;
            if (water) return Water;
            if (cement) return Cement;
            return Array.Empty<RotationPauseEntry>();
        }
        public static bool IsAvailable(RotationPauseBlock block, RotationLevelDocument levels, int stage)
        {
            var entries = Blocks(levels, stage);
            for (int i = 0; i < entries.Length; i++) if (entries[i].Block == block) return true;
            return false;
        }
    }
}
