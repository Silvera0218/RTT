using System.Threading;
using System.Threading.Tasks;

namespace MiniGameKit.Backend
{
    /// <summary>
    /// 登录平台。真实设备上会转换为后端约定的字符串：Wx-&gt;"wx"、Tt-&gt;"tt"、Debug-&gt;"debug"。
    /// 编辑器及普通平台显式使用 Debug；小游戏平台凭证不可用时失败，不转换账号类型。
    /// </summary>
    public enum BackendPlatform
    {
        /// <summary>微信小游戏（wx.login）。</summary>
        Wx,

        /// <summary>抖音 / 头条小游戏（tt.login）。</summary>
        Tt,

        /// <summary>调试平台：code = debugOpenId + 设备号，用于编辑器与自测。</summary>
        Debug
    }

    /// <summary>Explicit manual identity; a null identity preserves the legacy device-based debug login.</summary>
    public readonly struct BackendLoginRequest
    {
        public BackendPlatform Platform { get; }
        public string Account { get; }
        public string SdkUserId { get; }
        public BackendLoginRequest(BackendPlatform platform, string account = null, string sdkUserId = null)
        {
            Platform = platform;
            SdkUserId = sdkUserId == null ? string.Empty : sdkUserId.Trim();
            Account = account == null ? null : account.Trim();
            if (platform == BackendPlatform.Debug && Account != null && Account.Length == 0)
                throw new System.ArgumentException("Account must not be empty.", nameof(account));
        }
    }

    public interface IBackendPresenceClient
    {
        Task HeartbeatAsync(CancellationToken ct = default);
        Task<string> EnterRoleAsync(CancellationToken ct = default);
        Task<bool> HeartbeatRoleAsync(string sessionId, CancellationToken ct = default);
        Task LogoutRoleAsync(string sessionId, CancellationToken ct = default);
    }

    /// <summary>
    /// 通用后端客户端：账号登录、云存档（get/set）、排行榜（submit/top/me）。
    /// 所有方法均为异步，且默认在 Unity 主线程上下文中回调（内部使用 await，不切线程）。
    /// 失败时抛出 <see cref="BackendException"/>（携带服务端错误码），
    /// 但存档写入的版本冲突通过 <see cref="DataSetResult.VersionConflict"/> 返回而非抛异常。
    /// </summary>
    public interface IBackendClient
    {
        /// <summary>是否已持有有效登录态（account_id + secret）。</summary>
        bool IsLoggedIn { get; }

        /// <summary>当前登录会话（含 4 个 token 字段与展示名）；未登录时可能为 null。</summary>
        BackendSession Session { get; }

        /// <summary>
        /// 登录。Wx/Tt 在真机 WebGL 下获取各自平台凭证；其他环境应显式选择 Debug。
        /// 成功后 <see cref="Session"/> 生效，token 有效期约 3 小时，过期后会在下次请求时静默重登一次。
        /// </summary>
        Task<BackendSession> LoginAsync(BackendPlatform platform, CancellationToken ct = default);

        Task<BackendSession> LoginAsync(BackendLoginRequest request, CancellationToken ct = default);

        /// <summary>拉取云存档。首次读取由服务端惰性创建空存档（game_data = {}，data_version = 0）。</summary>
        Task<PlayerData> GetDataAsync(CancellationToken ct = default);

        /// <summary>
        /// 写入云存档。<paramref name="gameDataJson"/> 为任意对象的原始 JSON（形如 {...}），
        /// 实现必须先解析校验，再以对象嵌入 game_data；迁移归档等内部结构也不能为 JSON 字符串。
        /// 空白或不合法输入必须拒绝，不能替换为空档。<paramref name="dataVersion"/> 需与服务端当前版本一致，
        /// 否则返回 <see cref="DataSetResult.VersionConflict"/> = true 并带回服务端最新版本。
        /// </summary>
        Task<DataSetResult> SetDataAsync(string gameDataJson, int dataVersion, string name = null, CancellationToken ct = default);

        /// <summary>提交分数（仅在超过历史最好成绩时更新）。返回最好成绩与名次。</summary>
        Task<RankSubmitResult> SubmitScoreAsync(string boardId, string zone, int score, string name = null, CancellationToken ct = default);

        /// <summary>拉取榜单前 N 名（无需登录）。</summary>
        Task<RankPage> GetTopAsync(string boardId, string zone, int limit = 10, CancellationToken ct = default);

        /// <summary>拉取「我的名次」及上下相邻若干名玩家（radius = 0 时由实现给出默认半径）。</summary>
        Task<RankMeResult> GetMyRankAsync(string boardId, string zone, int radius = 0, CancellationToken ct = default);
    }
}
