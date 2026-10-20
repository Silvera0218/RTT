using System;
using UnityEngine;

namespace Rotation
{
    [CreateAssetMenu(menuName = "MiniGameKit/Rotation/Feature Settings", fileName = "RotationFeatureSettings")]
    public sealed class RotationFeatureSettings : ScriptableObject
    {
        public const string ResourcePath = "Config/RotationFeatureSettings";
        [SerializeField, InspectorName("启用商店")] private bool enableShop = true;
        public bool ShopEnabled => enableShop;
        public static bool ReadShopEnabled()
        {
            var settings = Resources.Load<RotationFeatureSettings>(ResourcePath);
            if (settings == null) throw new InvalidOperationException("Missing Resources/Config/RotationFeatureSettings asset.");
            return settings.ShopEnabled;
        }
    }
}
