using System;

namespace Rotation.Battle
{
    public enum RotationPauseBlock { None, Giant, Cement, Water }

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

        private static readonly RotationPauseEntry[] Giant = { new RotationPauseEntry(RotationPauseBlock.Giant,
            "大方块", "第6至10关随机出现。\n整体移动；消除时可拆成普通方块。") };
        private static readonly RotationPauseEntry[] Cement = { new RotationPauseEntry(RotationPauseBlock.Cement,
            "水泥方块", "第11至15关随机出现。\n不能染色或消除，收拢时不移动。") };
        private static readonly RotationPauseEntry[] Water = { new RotationPauseEntry(RotationPauseBlock.Water,
            "水玻璃方块", "第16关起随机出现，不能染色。\n落地后自动收拢，可绕过障碍填入空位。") };

        public static RotationPauseEntry[] Tools(RotationItemCatalog catalog)
        {
            var result = new RotationPauseEntry[3];
            for (int i = 0; i < result.Length; i++) result[i] = new RotationPauseEntry(catalog.AtSlot(i));
            return result;
        }
        public static RotationPauseEntry[] Blocks(int stage) => RotationShapes.IsWaterLevel(stage) ? Water
            : RotationShapes.IsCementLevel(stage) ? Cement : RotationShapes.IsGiantLevel(stage) ? Giant
            : Array.Empty<RotationPauseEntry>();
        public static bool IsAvailable(RotationPauseBlock block, int stage)
        {
            var entries = Blocks(stage);
            return entries.Length == 1 && entries[0].Block == block;
        }
    }
}
