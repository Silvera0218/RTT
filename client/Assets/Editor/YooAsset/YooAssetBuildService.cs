using System;
using YooAssetEditor = global::YooAsset.Editor;

namespace MiniGameKit.Editor.YooAsset
{
    /// <summary>Executes an explicit YooAsset request, without project preparation or platform changes.</summary>
    public static class YooAssetBuildService
    {
        /// <summary>Forwards native parameters unchanged and throws when the supplied pipeline fails.</summary>
        // Native parameter types retain all SDK options, including shader bundle naming on ScriptableBuildParameters.
        public static YooAssetEditor.BuildResult Execute(YooAssetEditor.BuildParameters request,
            YooAssetEditor.IBuildPipeline pipeline, bool enableLog)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (pipeline == null) throw new ArgumentNullException(nameof(pipeline));
            if (request.BuildTarget == UnityEditor.BuildTarget.NoTarget)
                throw new ArgumentException("A concrete YooAsset build target is required.", nameof(request));
            if (string.IsNullOrWhiteSpace(request.PackageName) || string.IsNullOrWhiteSpace(request.BuildPipeline)
                || string.IsNullOrWhiteSpace(request.BuildOutputRoot))
                throw new ArgumentException("Package name, pipeline and output root are required.", nameof(request));
            var result = pipeline.Run(request, enableLog);
            if (result == null || !result.Success)
                throw new InvalidOperationException($"YooAsset package '{request.PackageName}' failed during " +
                    $"'{result?.FailedTask}': {result?.ErrorInfo}");
            return result;
        }
    }
}
