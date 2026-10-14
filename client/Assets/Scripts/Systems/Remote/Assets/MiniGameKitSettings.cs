using System;
using MiniGameKit.Core;
using UnityEngine;

namespace MiniGameKit.Assets.YooAsset
{
    [CreateAssetMenu(menuName = "MiniGameKit/Settings", fileName = "MiniGameKitSettings")]
    public sealed class MiniGameKitSettings : ScriptableObject
    {
        [SerializeField] private string packageName = "DefaultPackage";
        [SerializeField] private string mainSceneAddress = "Scenes/MainScene";
        [SerializeField] private string remotePrimaryUrl = string.Empty;
        [SerializeField] private string remoteFallbackUrl = string.Empty;
        [SerializeField, Min(1)] private int requestTimeoutSeconds = 60;

        public string PackageName => packageName;
        public string MainSceneAddress => mainSceneAddress;
        public string RemotePrimaryUrl => NormalizeRemoteUrl(remotePrimaryUrl);
        public string RemoteFallbackUrl => string.IsNullOrWhiteSpace(remoteFallbackUrl)
            ? RemotePrimaryUrl
            : NormalizeRemoteUrl(remoteFallbackUrl);
        public int RequestTimeoutSeconds => Math.Max(1, requestTimeoutSeconds);

        public void ValidateForStartup()
        {
            if (string.IsNullOrWhiteSpace(packageName))
                throw new InvalidOperationException("YooAsset package name is required.");

            AssetAddress.Validate(mainSceneAddress);
        }

        public void ValidateForRemoteStartup()
        {
            ValidateForStartup();
            if (string.IsNullOrWhiteSpace(RemotePrimaryUrl))
                throw new InvalidOperationException("YooAsset remote primary URL is required for WebGL builds.");
        }

        private static string NormalizeRemoteUrl(string value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? string.Empty
                : value.Trim().TrimEnd('/');
        }
    }
}
