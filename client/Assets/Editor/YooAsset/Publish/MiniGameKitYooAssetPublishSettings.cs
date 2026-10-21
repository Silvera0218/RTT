using System;
using UnityEditor;
using UnityEngine;

namespace MiniGameKit.Editor.YooAsset.Publish
{
    [FilePath("ProjectSettings/MiniGameKitYooAssetPublishSettings.asset", FilePathAttribute.Location.ProjectFolder)]
    public sealed class MiniGameKitYooAssetPublishSettings : ScriptableSingleton<MiniGameKitYooAssetPublishSettings>
    {
        public const string AccessKeyEnvironmentVariable = "MINIGAMEKIT_OBS_ACCESS_KEY";
        public const string SecretKeyEnvironmentVariable = "MINIGAMEKIT_OBS_SECRET_KEY";
        public const string SecurityTokenEnvironmentVariable = "MINIGAMEKIT_OBS_SECURITY_TOKEN";

        [SerializeField] private string endpoint = string.Empty;
        [SerializeField] private string bucketName = string.Empty;
        [SerializeField] private string packageName = "DefaultPackage";
        [SerializeField] private string objectPrefix = "yoo/WebGL/DefaultPackage";
        [SerializeField] private string cdnBaseUrl = string.Empty;
        [SerializeField] private int concurrency = 8;
        [SerializeField] private int retryCount = 3;
        [SerializeField] private int requestTimeoutSeconds = 60;
        [SerializeField] private int multipartThresholdMb = 100;
        [SerializeField] private int multipartPartSizeMb = 8;
        [SerializeField] private int multipartConcurrency = 4;
        [SerializeField] private int maximumBundleMb = 6;
        [SerializeField] private int maximumConfigKb = 256;

        public string Endpoint { get => endpoint.Trim(); set => endpoint = value ?? string.Empty; }
        public int MaximumBundleMb { get => maximumBundleMb; set => maximumBundleMb = value; }
        public int MaximumConfigKb { get => maximumConfigKb; set => maximumConfigKb = value; }
        public long MaximumBundleBytes => maximumBundleMb * 1024L * 1024L;
        public long MaximumConfigBytes => maximumConfigKb * 1024L;
        public string BucketName { get => bucketName.Trim(); set => bucketName = value ?? string.Empty; }
        public string PackageName { get => packageName.Trim(); set => packageName = value ?? string.Empty; }
        public string ObjectPrefix { get => objectPrefix.Trim().Trim('/'); set => objectPrefix = value ?? string.Empty; }
        public string CdnBaseUrl { get => cdnBaseUrl.Trim().TrimEnd('/'); set => cdnBaseUrl = value ?? string.Empty; }
        public int Concurrency { get => Mathf.Clamp(concurrency, 1, 32); set => concurrency = Mathf.Clamp(value, 1, 32); }
        public int RetryCount { get => Mathf.Clamp(retryCount, 0, 3); set => retryCount = Mathf.Clamp(value, 0, 3); }
        public int RequestTimeoutSeconds { get => Mathf.Clamp(requestTimeoutSeconds, 10, 300); set => requestTimeoutSeconds = Mathf.Clamp(value, 10, 300); }
        public long MultipartThresholdBytes => Math.Max(5, multipartThresholdMb) * 1024L * 1024L;
        public long MultipartPartSizeBytes => Math.Max(5, multipartPartSizeMb) * 1024L * 1024L;
        public int MultipartThresholdMb => multipartThresholdMb;
        public int MultipartPartSizeMb => multipartPartSizeMb;
        public int MultipartConcurrency { get => Mathf.Clamp(multipartConcurrency, 1, 4); set => multipartConcurrency = Mathf.Clamp(value, 1, 4); }

        public static string AccessKeyFromEnvironment => Environment.GetEnvironmentVariable(AccessKeyEnvironmentVariable) ?? string.Empty;
        public static string SecretKeyFromEnvironment => Environment.GetEnvironmentVariable(SecretKeyEnvironmentVariable) ?? string.Empty;
        public static string SecurityTokenFromEnvironment => Environment.GetEnvironmentVariable(SecurityTokenEnvironmentVariable) ?? string.Empty;

        public bool HasCredentials =>
            !string.IsNullOrWhiteSpace(AccessKeyFromEnvironment)
            && !string.IsNullOrWhiteSpace(SecretKeyFromEnvironment);

        public void SetMultipartMegabytes(int thresholdMb, int partSizeMb)
        {
            multipartThresholdMb = Mathf.Max(5, thresholdMb);
            multipartPartSizeMb = Mathf.Max(5, partSizeMb);
        }

        public void SaveNow()
        {
            Save(true);
        }

        public void ValidateOrThrow()
        {
            if (maximumBundleMb <= 0 || maximumConfigKb <= 0)
                throw new InvalidOperationException("Bundle budgets must be positive.");
            if (string.IsNullOrWhiteSpace(Endpoint))
                throw new InvalidOperationException("OBS Endpoint must be configured explicitly.");
            if (string.IsNullOrWhiteSpace(BucketName))
                throw new InvalidOperationException("OBS bucket cannot be empty.");
            if (string.IsNullOrWhiteSpace(PackageName))
                throw new InvalidOperationException("YooAsset package name cannot be empty.");
            if (string.IsNullOrWhiteSpace(ObjectPrefix))
                throw new InvalidOperationException("OBS object prefix cannot be empty.");
            if (string.IsNullOrWhiteSpace(CdnBaseUrl))
                throw new InvalidOperationException("CDN base URL must be configured explicitly.");
            if (!HasCredentials)
                throw new InvalidOperationException(
                    "OBS credentials are missing. Set " + AccessKeyEnvironmentVariable + " and " +
                    SecretKeyEnvironmentVariable + " before starting Unity.");
        }
    }
}
