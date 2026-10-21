using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OBS;
using OBS.Model;

namespace MiniGameKit.Editor.YooAsset.Publish
{
    internal interface IHuaweiObsSdkClient
    {
        ListObjectsResponse ListObjects(ListObjectsRequest request);
        GetObjectMetadataResponse GetObjectMetadata(GetObjectMetadataRequest request);
        GetObjectResponse GetObject(GetObjectRequest request);
        PutObjectResponse PutObject(PutObjectRequest request);
        InitiateMultipartUploadResponse InitiateMultipartUpload(InitiateMultipartUploadRequest request);
        UploadPartResponse UploadPart(UploadPartRequest request);
        CompleteMultipartUploadResponse CompleteMultipartUpload(CompleteMultipartUploadRequest request);
        AbortMultipartUploadResponse AbortMultipartUpload(AbortMultipartUploadRequest request);
        GetBucketVersioningResponse GetBucketVersioning(GetBucketVersioningRequest request);
    }

    internal interface IHuaweiObsMaintenanceClient
    {
        DeleteObjectResponse DeleteObject(DeleteObjectRequest request);
    }

    public sealed class HuaweiObsObjectStore : IRemoteObjectStore, IRemoteObjectMaintenance
    {
        private readonly IHuaweiObsSdkClient client;
        private readonly MiniGameKitYooAssetPublishSettings settings;
        private readonly string bucketName;
        private readonly string objectPrefix;

        public HuaweiObsObjectStore(MiniGameKitYooAssetPublishSettings settings)
            : this(settings, CreateSdkClient(settings))
        {
        }

        internal HuaweiObsObjectStore(MiniGameKitYooAssetPublishSettings settings, IHuaweiObsSdkClient client)
        {
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
            this.client = client ?? throw new ArgumentNullException(nameof(client));
            bucketName = settings.BucketName;
            objectPrefix = settings.ObjectPrefix;
        }

        private static IHuaweiObsSdkClient CreateSdkClient(MiniGameKitYooAssetPublishSettings settings)
        {
            if (settings == null)
                throw new ArgumentNullException(nameof(settings));
            settings.ValidateOrThrow();
            ObsConfig config = new ObsConfig
            {
                Endpoint = settings.Endpoint,
                Timeout = settings.RequestTimeoutSeconds * 1000,
                ReadWriteTimeout = settings.RequestTimeoutSeconds * 1000,
                AsyncSocketTimeout = settings.RequestTimeoutSeconds * 1000,
                MaxErrorRetry = 0,
                // Unity's HttpWebRequest can retain half-closed OBS sockets in CLOSE_WAIT.
                // Upload concurrency is already bounded by YooAssetPublishService.
                KeepAlive = false,
            };
            string token = MiniGameKitYooAssetPublishSettings.SecurityTokenFromEnvironment;
            ObsClient obsClient = string.IsNullOrWhiteSpace(token)
                ? new ObsClient(
                    MiniGameKitYooAssetPublishSettings.AccessKeyFromEnvironment,
                    MiniGameKitYooAssetPublishSettings.SecretKeyFromEnvironment,
                    config)
                : new ObsClient(
                    MiniGameKitYooAssetPublishSettings.AccessKeyFromEnvironment,
                    MiniGameKitYooAssetPublishSettings.SecretKeyFromEnvironment,
                    token,
                    config);
            return new HuaweiObsSdkClient(obsClient);
        }

        public async Task<RemotePackageSnapshot> ListPackageAsync(CancellationToken token)
        {
            RemotePackageSnapshot snapshot = new RemotePackageSnapshot();
            string prefix = objectPrefix.TrimEnd('/') + "/";
            string marker = null;
            do
            {
                token.ThrowIfCancellationRequested();
                using (ListObjectsResponse response = await ExecuteWithRetryAsync(
                    () => Task.Run(() => client.ListObjects(new ListObjectsRequest
                    {
                        BucketName = bucketName,
                        Prefix = prefix,
                        Marker = marker,
                        MaxKeys = 1000,
                    }), token), token))
                {
                    foreach (OBS.Model.ObsObject item in response.ObsObjects ?? Array.Empty<OBS.Model.ObsObject>())
                    {
                        string relative = ToRelativeKey(item.ObjectKey);
                        snapshot.Objects[relative] = new RemoteObjectInfo
                        {
                            ObjectKey = relative,
                            Size = item.Size,
                            ETag = item.ETag,
                            Md5Hex = NormalizeEtag(item.ETag),
                            LastModifiedUtc = item.LastModified?.ToUniversalTime() ?? default(DateTime),
                        };
                    }
                    marker = response.IsTruncated ? response.NextMarker : null;
                    if (response.IsTruncated && string.IsNullOrWhiteSpace(marker) && response.ObsObjects.Count > 0)
                        marker = response.ObsObjects[response.ObsObjects.Count - 1].ObjectKey;
                }
            }
            while (!string.IsNullOrWhiteSpace(marker));

            if (snapshot.Objects.ContainsKey(YooAssetPublishService.VersionPointerObjectKey))
            {
                try { snapshot.CurrentVersion = (await GetTextAsync(YooAssetPublishService.VersionPointerObjectKey, token)).Trim(); }
                catch (FileNotFoundException) { snapshot.CurrentVersion = string.Empty; }
            }
            return snapshot;
        }

        public async Task<string> GetBucketVersioningStatusAsync(CancellationToken token)
        {
            using (GetBucketVersioningResponse response = await ExecuteWithRetryAsync(
                () => Task.Run(() => client.GetBucketVersioning(new GetBucketVersioningRequest
                {
                    BucketName = bucketName,
                }), token), token))
            {
                return response.Configuration?.Status?.ToString() ?? "Disabled";
            }
        }

        public async Task<RemoteObjectInfo> GetMetadataAsync(string objectKey, CancellationToken token)
        {
            try
            {
                using (GetObjectMetadataResponse response = await ExecuteWithRetryAsync(
                    () => Task.Run(() => client.GetObjectMetadata(new GetObjectMetadataRequest
                    {
                        BucketName = bucketName,
                        ObjectKey = ToFullKey(objectKey),
                    }), token), token))
                {
                    return new RemoteObjectInfo
                    {
                        ObjectKey = objectKey,
                        Size = response.ContentLength,
                        ETag = response.ETag,
                        Md5Hex = NormalizeEtag(response.ETag),
                        LastModifiedUtc = response.LastModified?.ToUniversalTime() ?? default(DateTime),
                    };
                }
            }
            catch (Exception exception) when (IsNotFound(exception))
            {
                throw new FileNotFoundException("OBS object was not found: " + objectKey, exception);
            }
        }

        public Task PutFileAsync(RemoteUploadRequest request, CancellationToken token)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));
            if (!File.Exists(request.LocalPath))
                throw new FileNotFoundException("Upload file was not found.", request.LocalPath);
            return request.ContentLength >= request.MultipartThresholdBytes
                ? PutMultipartAsync(request, token)
                : PutSingleAsync(request, token);
        }

        public async Task PutTextAsync(RemoteTextUploadRequest request, CancellationToken token)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));
            byte[] bytes = new UTF8Encoding(false).GetBytes(request.Text ?? string.Empty);
            await ExecuteWithRetryAsync(async () =>
            {
                token.ThrowIfCancellationRequested();
                using (MemoryStream stream = new MemoryStream(bytes, false))
                {
                    PutObjectRequest put = new PutObjectRequest
                    {
                        BucketName = bucketName,
                        ObjectKey = ToFullKey(request.ObjectKey),
                        InputStream = stream,
                        ContentLength = bytes.Length,
                        ContentMd5 = request.ContentMd5,
                        ContentType = request.ContentType,
                        AutoClose = false,
                    };
                    AddCacheMetadata(put.Metadata, request.CacheControl);
                    using (PutObjectResponse response = await Task.Run(() => client.PutObject(put), token))
                    {
                    }
                }
                return true;
            }, token);
        }

        public async Task<string> GetTextAsync(string objectKey, CancellationToken token)
        {
            try
            {
                using (GetObjectResponse response = await ExecuteWithRetryAsync(
                    () => Task.Run(() => client.GetObject(new GetObjectRequest
                    {
                        BucketName = bucketName,
                        ObjectKey = ToFullKey(objectKey),
                    }), token), token))
                {
                    using (Stream stream = response.OutputStream)
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8, true))
                        return await reader.ReadToEndAsync();
                }
            }
            catch (Exception exception) when (IsNotFound(exception))
            {
                throw new FileNotFoundException("OBS object was not found: " + objectKey, exception);
            }
        }

        private async Task PutSingleAsync(RemoteUploadRequest request, CancellationToken token)
        {
            await ExecuteWithRetryAsync(() => Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                PutObjectRequest put = new PutObjectRequest
                {
                    BucketName = bucketName,
                    ObjectKey = ToFullKey(request.ObjectKey),
                    FilePath = request.LocalPath,
                    ContentLength = request.ContentLength,
                    ContentMd5 = request.ContentMd5,
                    ContentType = request.ContentType,
                };
                AddCacheMetadata(put.Metadata, request.CacheControl);
                using (PutObjectResponse response = client.PutObject(put))
                {
                }
                return true;
            }, token), token);
        }

        private async Task PutMultipartAsync(RemoteUploadRequest request, CancellationToken token)
        {
            InitiateMultipartUploadResponse initiated = await ExecuteWithRetryAsync(
                () => Task.Run(() =>
                {
                    InitiateMultipartUploadRequest start = new InitiateMultipartUploadRequest
                    {
                        BucketName = bucketName,
                        ObjectKey = ToFullKey(request.ObjectKey),
                        ContentType = request.ContentType,
                    };
                    AddCacheMetadata(start.Metadata, request.CacheControl);
                    return client.InitiateMultipartUpload(start);
                }, token), token);

            string uploadId;
            using (initiated)
                uploadId = initiated.UploadId;
            try
            {
                long partSize = Math.Max(5L * 1024L * 1024L, request.PartSizeBytes);
                int partCount = checked((int)((request.ContentLength + partSize - 1L) / partSize));
                PartETag[] tags = new PartETag[partCount];
                using (SemaphoreSlim semaphore = new SemaphoreSlim(Math.Max(1, Math.Min(4, request.PartConcurrency))))
                {
                    List<Task> uploads = new List<Task>();
                    for (int index = 0; index < partCount; index++)
                    {
                        int capturedIndex = index;
                        uploads.Add(Task.Run(async () =>
                        {
                            await semaphore.WaitAsync(token);
                            try
                            {
                                long offset = capturedIndex * partSize;
                                long length = Math.Min(partSize, request.ContentLength - offset);
                                string md5 = ComputePartMd5Base64(request.LocalPath, offset, length);
                                using (UploadPartResponse response = await ExecuteWithRetryAsync(
                                    () => Task.Run(() => client.UploadPart(new UploadPartRequest
                                    {
                                        BucketName = bucketName,
                                        ObjectKey = ToFullKey(request.ObjectKey),
                                        UploadId = uploadId,
                                        PartNumber = capturedIndex + 1,
                                        FilePath = request.LocalPath,
                                        Offset = offset,
                                        PartSize = length,
                                        ContentMd5 = md5,
                                    }), token), token))
                                {
                                    tags[capturedIndex] = new PartETag
                                    {
                                        PartNumber = capturedIndex + 1,
                                        ETag = response.ETag,
                                    };
                                }
                            }
                            finally { semaphore.Release(); }
                        }, token));
                    }
                    await Task.WhenAll(uploads);
                }

                token.ThrowIfCancellationRequested();
                await ExecuteWithRetryAsync(() => Task.Run(() =>
                {
                    CompleteMultipartUploadRequest complete = new CompleteMultipartUploadRequest
                    {
                        BucketName = bucketName,
                        ObjectKey = ToFullKey(request.ObjectKey),
                        UploadId = uploadId,
                    };
                    foreach (PartETag tag in tags.OrderBy(item => item.PartNumber))
                        complete.PartETags.Add(tag);
                    using (CompleteMultipartUploadResponse response = client.CompleteMultipartUpload(complete))
                    {
                    }
                    return true;
                }, token), token);
            }
            catch
            {
                try
                {
                    using (AbortMultipartUploadResponse response = await Task.Run(() => client.AbortMultipartUpload(new AbortMultipartUploadRequest
                    {
                        BucketName = bucketName,
                        ObjectKey = ToFullKey(request.ObjectKey),
                        UploadId = uploadId,
                    })))
                    {
                    }
                }
                catch { /* The original multipart error is more useful. */ }
                throw;
            }
        }

        public async Task DeleteObjectAsync(string objectKey, CancellationToken token)
        {
            if (!(client is IHuaweiObsMaintenanceClient maintenance))
                throw new NotSupportedException("OBS maintenance client is unavailable.");
            using (var response = await ExecuteWithRetryAsync(() => Task.Run(() => maintenance.DeleteObject(
                new DeleteObjectRequest { BucketName = bucketName, ObjectKey = ToFullKey(objectKey) }), token), token)) { }
        }

        private async Task<T> ExecuteWithRetryAsync<T>(Func<Task<T>> action, CancellationToken token)
        {
            Exception last = null;
            for (int attempt = 0; attempt <= settings.RetryCount; attempt++)
            {
                token.ThrowIfCancellationRequested();
                try { return await action(); }
                catch (OperationCanceledException) { throw; }
                catch (Exception exception) when (IsNotFound(exception)) { throw; }
                catch (Exception exception)
                {
                    last = exception;
                    if (attempt >= settings.RetryCount)
                        break;
                    await Task.Delay(TimeSpan.FromSeconds(1 << attempt), token);
                }
            }
            throw new InvalidOperationException("OBS request failed after retries.", last);
        }

        private static bool IsNotFound(Exception exception)
        {
            for (Exception current = exception; current != null; current = current.InnerException)
            {
                if (current is ObsException obsException && (int)obsException.StatusCode == 404)
                    return true;
            }
            return false;
        }

        private string ToFullKey(string relative)
        {
            return objectPrefix.TrimEnd('/') + "/" + (relative ?? string.Empty).TrimStart('/');
        }

        private string ToRelativeKey(string full)
        {
            string prefix = objectPrefix.TrimEnd('/') + "/";
            return full != null && full.StartsWith(prefix, StringComparison.Ordinal)
                ? full.Substring(prefix.Length)
                : full ?? string.Empty;
        }

        private static string NormalizeEtag(string value)
        {
            return (value ?? string.Empty).Trim().Trim('"').ToLowerInvariant();
        }

        private static void AddCacheMetadata(MetadataCollection metadata, string cacheControl)
        {
            // SDK 3.22.11.4 has no first-class CacheControl property on PutObjectRequest.
            // Preserve the requested policy as object metadata so the CDN path rule can map it;
            // Settings & Diagnostics must confirm the effective response header before production.
            if (!string.IsNullOrWhiteSpace(cacheControl))
                metadata.Add("cache-control", cacheControl);
        }

        private static string ComputePartMd5Base64(string path, long offset, long length)
        {
            using (MD5 md5 = MD5.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                stream.Position = offset;
                byte[] buffer = new byte[1024 * 1024];
                long remaining = length;
                while (remaining > 0)
                {
                    int read = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                    if (read <= 0)
                        throw new EndOfStreamException(path);
                    md5.TransformBlock(buffer, 0, read, null, 0);
                    remaining -= read;
                }
                md5.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                return Convert.ToBase64String(md5.Hash);
            }
        }
    }

    internal sealed class HuaweiObsSdkClient : IHuaweiObsSdkClient, IHuaweiObsMaintenanceClient
    {
        private readonly ObsClient client;
        public HuaweiObsSdkClient(ObsClient client) { this.client = client; }
        public DeleteObjectResponse DeleteObject(DeleteObjectRequest request) => client.DeleteObject(request);
        public ListObjectsResponse ListObjects(ListObjectsRequest request) => client.ListObjects(request);
        public GetObjectMetadataResponse GetObjectMetadata(GetObjectMetadataRequest request) => client.GetObjectMetadata(request);
        public GetObjectResponse GetObject(GetObjectRequest request) => client.GetObject(request);
        public PutObjectResponse PutObject(PutObjectRequest request) => client.PutObject(request);
        public InitiateMultipartUploadResponse InitiateMultipartUpload(InitiateMultipartUploadRequest request) => client.InitiateMultipartUpload(request);
        public UploadPartResponse UploadPart(UploadPartRequest request) => client.UploadPart(request);
        public CompleteMultipartUploadResponse CompleteMultipartUpload(CompleteMultipartUploadRequest request) => client.CompleteMultipartUpload(request);
        public AbortMultipartUploadResponse AbortMultipartUpload(AbortMultipartUploadRequest request) => client.AbortMultipartUpload(request);
        public GetBucketVersioningResponse GetBucketVersioning(GetBucketVersioningRequest request) => client.GetBucketVersioning(request);
    }
}

