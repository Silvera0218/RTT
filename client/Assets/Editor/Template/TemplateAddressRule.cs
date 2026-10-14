using System;
using System.IO;
using System.Linq;
using Y = YooAsset.Editor;
namespace MiniGameKit.Template.Editor
{
    /// <summary>Package-relative ASCII addresses; configuration intentionally omits its Json storage directory.</summary>
    public sealed class TemplateAddressRule : Y.IAddressRule
    {
        public string GetAssetAddress(Y.AddressRuleData data)
        {
            const string root = "Assets/YooAssets/DefaultPackage/";
            string path = data.AssetPath.Replace('\\', '/');
            if (!path.StartsWith(root, StringComparison.Ordinal)) throw new ArgumentException("Asset is outside the template package: " + path);
            string address = Path.ChangeExtension(path.Substring(root.Length), null).Replace('\\', '/');
            if (address.StartsWith("Config/Json/", StringComparison.Ordinal)) address = "Config/" + address.Substring("Config/Json/".Length);
            if (address.Any(c => c < 0x21 || c > 0x7e)) throw new ArgumentException("Resource address must be printable ASCII: " + address);
            return address;
        }
    }

}
