using System;

namespace MiniGameKit.Assets.YooAsset
{
    public sealed class YooAssetOperationException : InvalidOperationException
    {
        public YooAssetOperationException(string packageName, string phase, string target, string error)
            : base($"YooAsset package '{packageName}' failed during {phase} for '{target}': {error}")
        {
            PackageName = packageName;
            Phase = phase;
            Target = target;
            OperationError = error;
        }

        public string PackageName { get; }
        public string Phase { get; }
        public string Target { get; }
        public string OperationError { get; }
    }
}
