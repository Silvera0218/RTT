using MiniGameKit.Data;

namespace Rotation.Battle
{
    public sealed class RotationItemConfigContainer : ConfigContainer<string, global::ItemConfigCfg>
    {
        public RotationItemConfigContainer(IConfigAssetProvider provider) : base(provider) { }
        public override string GetConfigName() => "ItemCfgs";
        protected override string GetKey(global::ItemConfigCfg row) => row.id;
    }

    public sealed class RotationSpecialBlockConfigContainer : ConfigContainer<string, global::SpecialBlockConfigCfg>
    {
        public RotationSpecialBlockConfigContainer(IConfigAssetProvider provider) : base(provider) { }
        public override string GetConfigName() => "SpecialBlockCfgs";
        protected override string GetKey(global::SpecialBlockConfigCfg row) => row.id;
    }

}
