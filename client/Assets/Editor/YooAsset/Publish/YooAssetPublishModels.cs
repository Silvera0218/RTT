using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MiniGameKit.Editor.YooAsset.Publish
{
    public enum YooAssetPublishState
    {
        Idle,
        Preparing,
        Building,
        Planning,
        Uploading,
        ReadyToPromote,
        Promoting,
        Verifying,
        Succeeded,
        Failed,
        Cancelled,
        Deleting,
        Cancelling,
    }

    [Serializable]
    public sealed class YooAssetRemoteBuildRequest
    {
        public bool ForcePreparation;
        public string PackageVersion;
        public string BaselineVersion;
        public string BaselineManifestPath;
        public string[] ExpectedScopes = Array.Empty<string>();
    }

    [Serializable]
    public sealed class BuildStageTiming
    {
        public string Stage;
        public double Seconds;
    }

    [Serializable]
    public sealed class YooAssetBuildCandidate
    {
        public string ClientVersion;
        public string DiffReportPath;
        public string PackageVersion;
        public string BaselineVersion;
        public string OutputDirectory;
        public string ManifestPath;
        public string ManifestMd5;
        public string PreloadManifestPath;
        public string PreloadManifestMd5;
        public int BundleCount;
        public long BundleBytes;
        public BuildStageTiming[] Timings = Array.Empty<BuildStageTiming>();
    }

    [Serializable]
    public sealed class LocalPublishObject
    {
        public string LocalPath;
        public string ObjectKey;
        public long Size;
        public string Md5Hex;
        public string Md5Base64;
        public string CacheControl;
        public string ContentType;
        public bool IsBundle;
    }

    [Serializable]
    public sealed class RemoteObjectInfo
    {
        public string ObjectKey;
        public long Size;
        public string ETag;
        public string Md5Hex;
        public DateTime LastModifiedUtc;
    }

    public sealed class RemotePackageSnapshot
    {
        public string CurrentVersion = string.Empty;
        public readonly Dictionary<string, RemoteObjectInfo> Objects =
            new Dictionary<string, RemoteObjectInfo>(StringComparer.Ordinal);
    }

    [Serializable]
    public sealed class PublishPlan
    {
        public string ScopeIdentity;
        public string ClientVersion;
        public string PointerKey;
        public YooAssetBuildCandidate Candidate;
        public string CurrentVersion;
        public LocalPublishObject[] UploadObjects = Array.Empty<LocalPublishObject>();
        public LocalPublishObject[] SkippedObjects = Array.Empty<LocalPublishObject>();
        public long UploadBytes;
    }

    [Serializable]
    public sealed class FullUpdatePlan
    {
        public string ScopeIdentity;
        public YooAssetBuildCandidate Candidate;
        public string ClientVersion;
        public string PointerKey;
        public string CurrentVersion;
        public string FallbackVersion;
        public string ObjectPrefix;
        public string[] PointerStates = Array.Empty<string>();
        public string[] DeleteObjectKeys = Array.Empty<string>();
    }

    [Serializable]
    public sealed class PublishProgress
    {
        public YooAssetPublishState State;
        public string CurrentObject;
        public int CompletedObjects;
        public int TotalObjects;
        public long CompletedBytes;
        public long TotalBytes;
        public string Message;
    }

    [Serializable]
    public sealed class ReleaseObjectRecord
    {
        public string ObjectKey;
        public long Size;
        public string Md5Hex;
        public bool IsBundle;
    }

    [Serializable]
    public sealed class ReleaseRecord
    {
        public string ClientVersion;
        public string PointerKey;
        public string PackageVersion;
        public string Baseline;
        public string GitCommit;
        public bool GitDirty;
        public string ManifestMd5;
        public int BundleCount;
        public int UploadedCount;
        public int SkippedCount;
        public long UploadedBytes;
        public BuildStageTiming[] Timings = Array.Empty<BuildStageTiming>();
        public ReleaseObjectRecord[] Objects = Array.Empty<ReleaseObjectRecord>();
        public string Operator;
        public string CreatedUtc;
        public string Status;
        public string Error;
    }

    [Serializable]
    public sealed class CandidateUploadResult
    {
        public PublishPlan Plan;
        public ReleaseRecord Release;
        public string ReleaseObjectKey;
        public bool Verified;
    }

    [Serializable]
    public sealed class PromotionResult
    {
        public string PreviousVersion;
        public string PackageVersion;
        public bool RestoredPreviousPointer;
        public bool Succeeded;
        public string Error;
    }

    [Serializable]
    public sealed class RollbackResult
    {
        public string PreviousVersion;
        public string PackageVersion;
        public bool Succeeded;
        public string Error;
    }

    public sealed class RemoteUploadRequest
    {
        public string LocalPath;
        public string ObjectKey;
        public long ContentLength;
        public string ContentMd5;
        public string CacheControl;
        public string ContentType;
        public long MultipartThresholdBytes;
        public long PartSizeBytes;
        public int PartConcurrency;
    }

    public sealed class RemoteTextUploadRequest
    {
        public string ObjectKey;
        public string Text;
        public string ContentMd5;
        public string CacheControl;
        public string ContentType = "text/plain; charset=utf-8";
    }

    public interface IRemoteObjectStore
    {
        Task<RemotePackageSnapshot> ListPackageAsync(CancellationToken token);
        Task<RemoteObjectInfo> GetMetadataAsync(string objectKey, CancellationToken token);
        Task PutFileAsync(RemoteUploadRequest request, CancellationToken token);
        Task PutTextAsync(RemoteTextUploadRequest request, CancellationToken token);
        Task<string> GetTextAsync(string objectKey, CancellationToken token);
    }

    public interface IRemoteObjectMaintenance
    {
        Task DeleteObjectAsync(string objectKey, CancellationToken token);
    }

    public interface IPublishVerificationReader
    {
        Task<string> ReadTextAsync(string relativeObjectKey, CancellationToken token);
        Task<RemoteObjectInfo> GetMetadataAsync(
            string relativeObjectKey,
            CancellationToken token);
    }
}
