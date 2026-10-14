using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace MiniGameKit.Editor.YooAsset.Publish
{
    public sealed class YooAssetCdnVerificationReader : IPublishVerificationReader
    {
        private static readonly HttpClient Client = new HttpClient();
        private readonly string cdnBaseUrl;
        private readonly TimeSpan requestTimeout;

        public YooAssetCdnVerificationReader(string cdnBaseUrl, int requestTimeoutSeconds = 60)
        {
            if (string.IsNullOrWhiteSpace(cdnBaseUrl))
                throw new ArgumentException("CDN base URL cannot be empty.", nameof(cdnBaseUrl));
            if (requestTimeoutSeconds <= 0)
                throw new ArgumentOutOfRangeException(nameof(requestTimeoutSeconds));
            this.cdnBaseUrl = cdnBaseUrl.Trim().TrimEnd('/');
            requestTimeout = TimeSpan.FromSeconds(requestTimeoutSeconds);
        }

        public async Task<string> ReadTextAsync(string relativeObjectKey, CancellationToken token)
        {
            string url = CreateVerificationUrl(relativeObjectKey);
            using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, url))
            using (CancellationTokenSource timeout = CreateTimeoutToken(token))
            using (HttpResponseMessage response = await Client.SendAsync(
                       request,
                       HttpCompletionOption.ResponseContentRead,
                       timeout.Token))
            {
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync();
            }
        }

        public async Task<RemoteObjectInfo> GetMetadataAsync(
            string relativeObjectKey,
            CancellationToken token)
        {
            string url = CreateVerificationUrl(relativeObjectKey);
            using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Head, url))
            using (CancellationTokenSource timeout = CreateTimeoutToken(token))
            using (HttpResponseMessage response = await Client.SendAsync(
                       request,
                       HttpCompletionOption.ResponseHeadersRead,
                       timeout.Token))
            {
                response.EnsureSuccessStatusCode();
                return new RemoteObjectInfo
                {
                    ObjectKey = relativeObjectKey,
                    Size = response.Content.Headers.ContentLength ?? -1L,
                    ETag = response.Headers.ETag?.Tag ?? string.Empty,
                    Md5Hex = response.Content.Headers.ContentMD5 == null
                        ? string.Empty
                        : BitConverter.ToString(response.Content.Headers.ContentMD5)
                            .Replace("-", string.Empty)
                            .ToLowerInvariant(),
                    LastModifiedUtc = response.Content.Headers.LastModified?.UtcDateTime
                                      ?? default(DateTime),
                };
            }
        }

        private string CreateVerificationUrl(string relativeObjectKey)
        {
            string key = (relativeObjectKey ?? string.Empty).TrimStart('/');
            string separator = key.IndexOf('?') >= 0 ? "&" : "?";
            return cdnBaseUrl + "/" + key + separator +
                   "obs_verify=" + Guid.NewGuid().ToString("N");
        }

        private CancellationTokenSource CreateTimeoutToken(CancellationToken token)
        {
            CancellationTokenSource linked =
                CancellationTokenSource.CreateLinkedTokenSource(token);
            linked.CancelAfter(requestTimeout);
            return linked;
        }
    }
}
