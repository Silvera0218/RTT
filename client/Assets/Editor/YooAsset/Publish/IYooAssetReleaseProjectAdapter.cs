namespace MiniGameKit.Editor.YooAsset.Publish
{
    /// <summary>
    /// Supplies project build presets to the reusable release center. Implementations execute builds
    /// synchronously on the Unity editor thread and propagate failures to the window.
    /// </summary>
    public interface IYooAssetReleaseProjectAdapter
    {
        /// <summary>Heading shown above the existing publish settings.</summary>
        string DisplayName { get; }
        string ClientVersion { get; }

        /// <summary>Builds the candidate using the project's package, platform, and preprocessing rules.</summary>
        YooAssetBuildCandidate BuildCandidate(YooAssetRemoteBuildRequest request);

        /// <summary>
        /// Builds a client package pinned to the verified promoted version and returns a displayable result.
        /// </summary>
        string BuildWechatPackage(string promotedVersion);
    }
}
