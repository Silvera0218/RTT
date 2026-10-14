namespace MiniGameKit.Data
{
    public sealed class ItemCfgs : ConfigContainer<int, global::ItemCfg>
    {
        public ItemCfgs(MiniGameKit.Core.IAssetService assets)
            : this(new ResourcesConfigAssetProvider(assets))
        {
        }

        public ItemCfgs(IConfigAssetProvider assetProvider)
            : base(assetProvider)
        {
        }

        public override string GetConfigName()
        {
            return "ItemCfgs";
        }

        protected override int GetKey(global::ItemCfg row)
        {
            return row.id;
        }
    }
}
