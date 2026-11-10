using System;
using System.Collections.Generic;
using UnityEngine;

namespace MiniGameKit.Backend
{
    // ---------------------------------------------------------------------
    //  面向调用方的结果类型（PascalCase，干净的 C# 视图，不直接对应线上字段名）。
    // ---------------------------------------------------------------------

    /// <summary>
    /// 登录会话：登录后保留的 4 个 token 字段（account_id / game_id / tm / secret），外加展示名。
    /// token 有效期约 3 小时，过期后由客户端在下次请求时静默重登一次。
    /// </summary>
    public sealed class BackendSession
    {
        /// <summary>账号 id，形如 g{gameId}:{platform}:{openId}。</summary>
        public string AccountId;

        /// <summary>游戏 id。</summary>
        public int GameId;

        /// <summary>签发时间戳（秒），token 三要素之一。</summary>
        public long Tm;

        /// <summary>登录密钥，随请求上行做鉴权。</summary>
        public string Secret;

        /// <summary>登录接口返回的客户端出口 IP；后端未返回时为空。</summary>
        public string IpAddress;
        public string SdkUserId;
        public int RoleSessionVersion;

        /// <summary>展示名（登录接口不返回，由存档/排行榜写入时补充）。</summary>
        public string Name;

        /// <summary>是否是一个可用于鉴权的会话。</summary>
        public bool IsValid => !string.IsNullOrEmpty(AccountId) && !string.IsNullOrEmpty(Secret);
    }

    /// <summary>排行榜单条记录（对外视图）。</summary>
    public sealed class RankEntry
    {
        public int Rank;
        public string AccountId;
        public int Score;
        public string Name;
    }

    /// <summary>榜单一页（前 N 名）。</summary>
    public sealed class RankPage
    {
        public string BoardId;
        public string Zone;
        public List<RankEntry> Entries = new List<RankEntry>();
    }

    /// <summary>
    /// 云存档。<see cref="GameDataJson"/> 是 game_data 对象的原始 JSON（形如 {...}）；
    /// 通过 <see cref="GetData{T}"/> / <see cref="SetData{T}"/> 可用 JsonUtility 与自定义存档结构互转。
    /// </summary>
    public sealed class PlayerData
    {
        /// <summary>原始 game_data 对象 JSON，永远是一个对象字面量（至少为 "{}"）。</summary>
        public string GameDataJson;

        /// <summary>存档版本号，写入时需回传以做乐观锁。</summary>
        public int DataVersion;

        /// <summary>展示名。</summary>
        public string Name;

        /// <summary>把 game_data 反序列化为自定义存档结构（需带 [Serializable]）。空存档返回默认实例。</summary>
        public T GetData<T>()
        {
            string json = string.IsNullOrWhiteSpace(GameDataJson) ? "{}" : GameDataJson;
            return JsonUtility.FromJson<T>(json);
        }

        /// <summary>把自定义存档结构序列化写回 <see cref="GameDataJson"/>（不会立即上行，需再调用 SetDataAsync）。</summary>
        public void SetData<T>(T value)
        {
            GameDataJson = value == null ? "{}" : JsonUtility.ToJson(value);
        }
    }

    /// <summary>存档写入结果。</summary>
    public sealed class DataSetResult
    {
        /// <summary>是否写入成功。</summary>
        public bool Ok;

        /// <summary>写入成功后为新版本号；发生版本冲突时为服务端当前（最新）版本号。</summary>
        public int DataVersion;

        /// <summary>true 表示发生版本冲突（本地版本落后）。此时应以 <see cref="DataVersion"/> 重新拉取后合并再写。</summary>
        public bool VersionConflict;
    }

    /// <summary>分数提交结果。</summary>
    public sealed class RankSubmitResult
    {
        /// <summary>提交后服务端记录的历史最好成绩。</summary>
        public int BestScore;

        /// <summary>当前名次。</summary>
        public int Rank;
    }

    /// <summary>「我的名次」结果，含上下相邻玩家。</summary>
    public sealed class RankMeResult
    {
        public int Rank;
        public int Score;
        public List<RankEntry> Neighbors = new List<RankEntry>();
    }

    // ---------------------------------------------------------------------
    //  线上 DTO（snake_case 字段名必须与服务端 JSON 逐字节一致；供 JsonUtility 收发）。
    //  说明：JsonUtility 只按字段名精确匹配，且会忽略 JSON 中多余的键，
    //        因此“信封类”只声明标量字段，嵌套对象 game_data 由 HttpBackendClient 手工扫描提取。
    // ---------------------------------------------------------------------

    /// <summary>POST /v1/login 请求体。</summary>
    [Serializable]
    internal sealed class LoginRequestDto
    {
        public int game_id;
        public string platform;
        public string code;
        public string sdk_user_id;
    }

    [Serializable]
    internal sealed class PresenceRequestDto
    {
        public string account_id;
        public int game_id;
        public long tm;
        public string secret;
        public string sdk_user_id;
        public string session_id;
    }

    [Serializable]
    internal sealed class RoleSessionResponseDto
    {
        public bool ok;
        public string err;
        public string session_id;
    }

    /// <summary>仅含 token 的请求体（用于 /v1/data/get）。</summary>
    [Serializable]
    internal sealed class TokenRequestDto
    {
        public string account_id;
        public int game_id;
        public long tm;
        public string secret;
    }

    /// <summary>POST /v1/rank/submit 请求体。</summary>
    [Serializable]
    internal sealed class RankSubmitRequestDto
    {
        public string account_id;
        public int game_id;
        public long tm;
        public string secret;
        public string board_id;
        public string zone;
        public int score;
        public string name;
    }

    /// <summary>POST /v1/rank/top 请求体（无需 token）。</summary>
    [Serializable]
    internal sealed class RankTopRequestDto
    {
        public int game_id;
        public string board_id;
        public string zone;
        public int limit;
    }

    /// <summary>POST /v1/rank/me 请求体。</summary>
    [Serializable]
    internal sealed class RankMeRequestDto
    {
        public string account_id;
        public int game_id;
        public long tm;
        public string secret;
        public string board_id;
        public string zone;
        public int radius;
    }

    /// <summary>仅用于快速探测 ok / err 的极简信封（用于静默重登判定）。</summary>
    [Serializable]
    internal sealed class ErrorEnvelopeDto
    {
        public bool ok;
        public string err;
    }

    /// <summary>/v1/login 响应。</summary>
    [Serializable]
    internal sealed class LoginResponseDto
    {
        public bool ok;
        public string err;
        public string account_id;
        public int game_id;
        public long tm;
        public string secret;
        public string ip_address;
        public int role_session_version;
    }

    /// <summary>/v1/data/get 响应的标量部分（game_data 对象另行手工提取）。</summary>
    [Serializable]
    internal sealed class DataGetEnvelopeDto
    {
        public bool ok;
        public string err;
        public int data_version;
        public string name;
    }

    /// <summary>/v1/data/set 响应（含冲突时带回的 data_version）。</summary>
    [Serializable]
    internal sealed class DataSetResponseDto
    {
        public bool ok;
        public string err;
        public int data_version;
    }

    /// <summary>/v1/rank/submit 响应。</summary>
    [Serializable]
    internal sealed class RankSubmitResponseDto
    {
        public bool ok;
        public string err;
        public int best_score;
        public int rank;
    }

    /// <summary>排行榜单条记录（线上 DTO）。</summary>
    [Serializable]
    internal sealed class RankEntryDto
    {
        public int rank;
        public string account_id;
        public int score;
        public string name;
    }

    /// <summary>/v1/rank/top 响应。</summary>
    [Serializable]
    internal sealed class RankTopResponseDto
    {
        public bool ok;
        public string err;
        public RankEntryDto[] entries;
    }

    /// <summary>/v1/rank/me 响应。</summary>
    [Serializable]
    internal sealed class RankMeResponseDto
    {
        public bool ok;
        public string err;
        public int rank;
        public int score;
        public RankEntryDto[] neighbors;
    }
}
