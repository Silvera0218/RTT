namespace MiniGameKit.Data
{
    /// <summary>
    /// 常量表容器（对应 C_常量表.xlsx）。以常量 name 为主键。
    /// 用法：<c>DataManager.GetContainer&lt;ConstCfgs&gt;().GetData("first_day_reward")?.value</c>
    /// </summary>
    public sealed class ConstCfgs : ConfigContainer<string, global::ConstCfg>
    {
        public ConstCfgs(MiniGameKit.Core.IAssetService assets)
            : this(new ResourcesConfigAssetProvider(assets))
        {
        }

        public ConstCfgs(IConfigAssetProvider assetProvider)
            : base(assetProvider)
        {
        }

        public override string GetConfigName()
        {
            return "ConstCfgs";
        }

        protected override string GetKey(global::ConstCfg row)
        {
            return row.name;
        }
    }
}
