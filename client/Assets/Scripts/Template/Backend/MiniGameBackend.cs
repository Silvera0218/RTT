using UnityEngine;

namespace MiniGameKit.Backend
{
    /// <summary>
    /// 后端客户端的静态服务定位器。用法：<c>MiniGameKit.Backend.MiniGameBackend.Client.LoginAsync(...)</c>。
    ///
    /// 默认策略：
    /// - 在编辑器中，或 <see cref="MiniGameKitSettings.apiBaseUrl"/> 仍是占位域名（含 "example.com"）/为空时，
    ///   使用 <see cref="MockBackendClient"/>，让示例零后端即可运行；
    /// - 其它情况使用 <see cref="HttpBackendClient"/> 连真实后端。
    ///
    /// 需要自定义（例如在编辑器里也连真实后端、或注入测试替身）时，调用 <see cref="Configure"/> 覆盖。
    /// </summary>
    public static class MiniGameBackend
    {
        private static IBackendClient client;

        /// <summary>当前后端客户端；首次访问时按默认策略创建。</summary>
        public static IBackendClient Client
        {
            get
            {
                if (client == null)
                {
                    client = CreateDefault();
                }

                return client;
            }
        }

        /// <summary>覆盖默认客户端（传 null 则下次访问 <see cref="Client"/> 时重新按默认策略创建）。</summary>
        public static void Configure(IBackendClient custom)
        {
            client = custom;
        }

        private static IBackendClient CreateDefault()
        {
            if (ShouldUseMock())
            {
                Debug.Log("[Backend] 使用 MockBackendClient（编辑器 / 占位域名），无需真实后端。");
                return new MockBackendClient();
            }

            return new HttpBackendClient();
        }

        private static bool ShouldUseMock()
        {
#if UNITY_EDITOR
            return true;
#else
            string url = MiniGameKitSettings.Instance.apiBaseUrl;
            if (string.IsNullOrWhiteSpace(url))
            {
                return true;
            }

            return url.Contains("example.com");
#endif
        }
    }
}
