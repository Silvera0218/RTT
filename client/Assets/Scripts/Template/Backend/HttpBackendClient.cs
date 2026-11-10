using System;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Wechat;
using UnityEngine;
using UnityEngine.Networking;

namespace MiniGameKit.Backend
{
    /// <summary>
    /// 真实后端客户端：HTTP + JSON，base 取 <see cref="MiniGameKitSettings.apiBaseUrl"/>，全部 POST。
    ///
    /// 传输层：
    /// - 微信、抖音平台会话各自使用原生网络桥；
    /// - 普通 WebGL、编辑器、Standalone 使用 UnityWebRequest。
    ///
    /// 鉴权：登录拿到 4 个 token 字段（account_id / game_id / tm / secret），随每个 🔒 请求上行；
    /// 若服务端返回 token_expired / bad_secret，则用上次的平台静默重登一次并重试该请求。
    ///
    /// JSON 处理约定（重点）：
    /// - 请求体除 /v1/data/set 外均用 JsonUtility 由请求 DTO 序列化；
    /// - /v1/data/set 因为 game_data 是“任意对象”，JsonUtility 无法原样内嵌，故用字符串拼接，
    ///   把调用方给的 gameDataJson 原样作为 game_data 的值嵌入；
    /// - /v1/data/get 的 game_data 也是任意对象，故用 JsonUtility 解析标量信封（DataGetEnvelopeDto），
    ///   再用一个只处理“扁平顶层对象 + 一个嵌套对象”的小型扫描器提取 game_data 原始子串。
    /// </summary>
    public sealed class HttpBackendClient : IBackendClient, IBackendPresenceClient
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        private readonly WechatNetworkBridge bridge = new WechatNetworkBridge();
        private readonly MiniGameKit.Douyin.DouyinNetworkBridge douyinBridge = new MiniGameKit.Douyin.DouyinNetworkBridge();
#endif

        private BackendSession session;
        private readonly SemaphoreSlim authenticatedRequests = new SemaphoreSlim(1, 1);
        private BackendLoginRequest lastLogin = new BackendLoginRequest(BackendPlatform.Debug);
        private readonly Action<string, string> loginIdentityDiagnostic;

        /// <param name="loginIdentityDiagnostic">Optional, sanitized identity diagnostics; never receives credentials or raw replies.</param>
        public HttpBackendClient(Action<string, string> loginIdentityDiagnostic = null)
        {
            this.loginIdentityDiagnostic = loginIdentityDiagnostic;
        }

        public bool IsLoggedIn => session != null && session.IsValid;

        public BackendSession Session => session;

        private static MiniGameKitSettings Settings => MiniGameKitSettings.Instance;

        private static int TimeoutMs => Mathf.Max(1, Settings.requestTimeoutSeconds) * 1000;

        // -----------------------------------------------------------------
        //  登录
        // -----------------------------------------------------------------

        public Task<BackendSession> LoginAsync(BackendPlatform platform, CancellationToken ct = default)
            => LoginAsync(new BackendLoginRequest(platform), ct);

        public async Task<BackendSession> LoginAsync(BackendLoginRequest request, CancellationToken ct = default)
        {
            await authenticatedRequests.WaitAsync(ct);
            try { return await LoginCoreAsync(request, ct); }
            finally { authenticatedRequests.Release(); }
        }

        private async Task<BackendSession> LoginCoreAsync(BackendLoginRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            session = null;
            lastLogin = request;

            (string platformStr, string code) = await AcquireCredentialAsync(request, ct);

            LoginRequestDto req = new LoginRequestDto
            {
                game_id = Settings.gameId,
                platform = platformStr,
                code = code,
                sdk_user_id = request.SdkUserId
            };

            string requestJson = JsonUtility.ToJson(req);
            LogLoginIdentity("game_login_request", requestJson);
            string response = await PostAsync(BuildUrl("/v1/login"), requestJson, ct);
            LogLoginIdentity("game_login_response", response);
            LoginResponseDto dto = ParseJson<LoginResponseDto>(response);
            ct.ThrowIfCancellationRequested();
            if (dto == null || !dto.ok)
            {
                throw new BackendException(dto != null ? dto.err : "bad_resp");
            }

            var candidate = new BackendSession
            {
                AccountId = dto.account_id,
                GameId = dto.game_id,
                Tm = dto.tm,
                Secret = dto.secret,
                IpAddress = dto.ip_address,
                SdkUserId = request.SdkUserId,
                RoleSessionVersion = dto.role_session_version,
                Name = null
            };
            if (!candidate.IsValid || candidate.GameId != Settings.gameId || candidate.Tm <= 0)
                throw new BackendException("invalid_login_session");
            session = candidate;
            return session;
        }

        private void LogLoginIdentity(string stage, string json)
        {
            if (loginIdentityDiagnostic == null) return;
            try
            {
                string sdkValue = ExtractRawValue(json, "sdk_user_id");
                var details = new LoginIdentityDiagnostic
                {
                    sdk_user_id_field = sdkValue == null ? "missing" : sdkValue == "null" ? "null"
                        : sdkValue.StartsWith("\"", StringComparison.Ordinal) ? "string" : "invalid_type",
                    sdk_user_id = ReadDiagnosticString(sdkValue),
                    account_id = ReadDiagnosticString(ExtractRawValue(json, "account_id")),
                    // An echo does not prove that the server persisted or used the association.
                    server_association = "not_observable"
                };
                int.TryParse(ExtractRawValue(json, "game_id"), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out details.game_id);
                if (details.sdk_user_id_field == "string" && string.IsNullOrWhiteSpace(details.sdk_user_id))
                    details.sdk_user_id_field = "empty";
                loginIdentityDiagnostic(stage, JsonUtility.ToJson(details));
            }
            catch
            {
                // Diagnostics must never change login behavior, even for unexpected JSON.
                try { loginIdentityDiagnostic(stage, "identity_diagnostic_unavailable"); } catch { }
            }
        }

        private static string ReadDiagnosticString(string raw)
        {
            if (raw == null || !raw.StartsWith("\"", StringComparison.Ordinal)) return string.Empty;
            return JsonUtility.FromJson<DiagnosticString>("{\"value\":" + raw + "}")?.value ?? string.Empty;
        }

        [Serializable] private sealed class DiagnosticString { public string value; }
        [Serializable] private sealed class LoginIdentityDiagnostic
        {
            public int game_id;
            public string account_id, sdk_user_id_field, sdk_user_id, server_association;
        }

        /// <summary>取得当前登录方式对应的凭证，不在平台之间降级。</summary>
        private async Task<(string platform, string code)> AcquireCredentialAsync(BackendLoginRequest request, CancellationToken ct)
        {
            BackendPlatform requested = request.Platform;
            if (requested == BackendPlatform.Debug)
            {
                return ("debug", request.Account ?? BuildDebugCode());
            }

#if UNITY_WEBGL && !UNITY_EDITOR
            if (requested == BackendPlatform.Tt)
                return ("tt", await douyinBridge.LoginAsync(TimeoutMs, ct));
            if (requested == BackendPlatform.Wx)
                return ("wx", await bridge.LoginAsync(TimeoutMs, ct));
            throw new PlatformNotSupportedException("Unknown account platform.");
#else
            _ = ct;
            await Task.CompletedTask;
            throw new PlatformNotSupportedException("Platform account login requires its mini-game runtime.");
#endif
        }

        /// <summary>debug 平台的 code = debugOpenId + 设备唯一号。</summary>
        private static string BuildDebugCode()
        {
            string openId = Settings.debugOpenId ?? string.Empty;
            string device = SystemInfo.deviceUniqueIdentifier ?? string.Empty;
            return openId + device;
        }

        // -----------------------------------------------------------------
        //  云存档
        // -----------------------------------------------------------------

        public async Task<PlayerData> GetDataAsync(CancellationToken ct = default)
        {
            string response = await SendAuthedAsync("/v1/data/get", BuildTokenBody, ct);

            DataGetEnvelopeDto dto = ParseJson<DataGetEnvelopeDto>(response);
            if (dto == null || !dto.ok)
            {
                throw new BackendException(dto != null ? dto.err : "bad_resp");
            }

            // game_data 是任意对象，手工提取其原始 JSON 子串。
            string gameData = ExtractRawValue(response, "game_data");
            if (string.IsNullOrEmpty(gameData) || gameData == "null")
            {
                gameData = "{}";
            }

            return new PlayerData
            {
                GameDataJson = gameData,
                DataVersion = dto.data_version,
                Name = dto.name
            };
        }

        public async Task<DataSetResult> SetDataAsync(string gameDataJson, int dataVersion, string name = null, CancellationToken ct = default)
        {
            string raw = string.IsNullOrWhiteSpace(gameDataJson) ? "{}" : gameDataJson.Trim();

            string response = await SendAuthedAsync(
                "/v1/data/set",
                s => BuildSetBody(s, raw, dataVersion, name),
                ct);

            DataSetResponseDto dto = ParseJson<DataSetResponseDto>(response);
            if (dto == null)
            {
                throw new BackendException("bad_resp");
            }

            if (!dto.ok)
            {
                if (dto.err == "version_conflict")
                {
                    // 版本冲突属于正常业务：带回服务端最新版本，交由上层重新拉取后合并再写。
                    return new DataSetResult { Ok = false, VersionConflict = true, DataVersion = dto.data_version };
                }

                throw new BackendException(dto.err);
            }

            return new DataSetResult { Ok = true, VersionConflict = false, DataVersion = dto.data_version };
        }

        // -----------------------------------------------------------------
        //  排行榜
        // -----------------------------------------------------------------

        public async Task<RankSubmitResult> SubmitScoreAsync(string boardId, string zone, int score, string name = null, CancellationToken ct = default)
        {
            string response = await SendAuthedAsync(
                "/v1/rank/submit",
                s => BuildSubmitBody(s, boardId, zone, score, name),
                ct);

            RankSubmitResponseDto dto = ParseJson<RankSubmitResponseDto>(response);
            if (dto == null || !dto.ok)
            {
                throw new BackendException(dto != null ? dto.err : "bad_resp");
            }

            return new RankSubmitResult { BestScore = dto.best_score, Rank = dto.rank };
        }

        public async Task<RankPage> GetTopAsync(string boardId, string zone, int limit = 10, CancellationToken ct = default)
        {
            RankTopRequestDto req = new RankTopRequestDto
            {
                game_id = Settings.gameId,
                board_id = boardId,
                zone = zone,
                limit = limit
            };

            string response = await PostAsync(BuildUrl("/v1/rank/top"), JsonUtility.ToJson(req), ct);
            RankTopResponseDto dto = ParseJson<RankTopResponseDto>(response);
            if (dto == null || !dto.ok)
            {
                throw new BackendException(dto != null ? dto.err : "bad_resp");
            }

            RankPage page = new RankPage { BoardId = boardId, Zone = zone };
            if (dto.entries != null)
            {
                for (int i = 0; i < dto.entries.Length; i++)
                {
                    page.Entries.Add(ToEntry(dto.entries[i]));
                }
            }

            return page;
        }

        public async Task<RankMeResult> GetMyRankAsync(string boardId, string zone, int radius = 0, CancellationToken ct = default)
        {
            string response = await SendAuthedAsync(
                "/v1/rank/me",
                s => BuildMeBody(s, boardId, zone, radius),
                ct);

            RankMeResponseDto dto = ParseJson<RankMeResponseDto>(response);
            if (dto == null || !dto.ok)
            {
                throw new BackendException(dto != null ? dto.err : "bad_resp");
            }

            RankMeResult result = new RankMeResult { Rank = dto.rank, Score = dto.score };
            if (dto.neighbors != null)
            {
                for (int i = 0; i < dto.neighbors.Length; i++)
                {
                    result.Neighbors.Add(ToEntry(dto.neighbors[i]));
                }
            }

            return result;
        }

        // -----------------------------------------------------------------
        //  鉴权请求 + 静默重登
        // -----------------------------------------------------------------

        /// <summary>
        /// 发送一个需要 token 的请求。<paramref name="buildBody"/> 用当前会话构造请求体；
        /// 若响应为 token_expired / bad_secret，则静默重登一次后用新 token 重建请求体重试。
        /// 返回原始响应文本，由各调用方自行做完整解析（含 version_conflict 等业务分支）。
        /// </summary>
        private async Task<string> SendAuthedAsync(string path, Func<BackendSession, string> buildBody, CancellationToken ct)
        {
            string expectedAccount = session?.AccountId;
            await authenticatedRequests.WaitAsync(ct);
            try
            {
                EnsureLoggedIn();
                if (session.AccountId != expectedAccount) throw new BackendException("account_changed");
                return await SendAuthedCoreAsync(path, buildBody, ct);
            }
            finally { authenticatedRequests.Release(); }
        }

        private async Task<string> SendAuthedCoreAsync(string path, Func<BackendSession, string> buildBody, CancellationToken ct)
        {
            EnsureLoggedIn();
            string url = BuildUrl(path);

            string body = buildBody(session);
            string response = await PostAsync(url, body, ct);

            if (IsAuthError(PeekError(response)))
            {
                string expectedAccount = session.AccountId;
                BackendSession previousSession = session;
                try { await LoginCoreAsync(lastLogin, ct); } // 静默重登（仅一次，保留 SDK 身份）
                catch { session = previousSession; throw; }
                if (session.AccountId != expectedAccount)
                {
                    session = null;
                    throw new BackendException("account_changed");
                }
                body = buildBody(session);
                response = await PostAsync(url, body, ct);
            }

            return response;
        }

        public async Task HeartbeatAsync(CancellationToken ct = default)
        {
            var response = ParseJson<ErrorEnvelopeDto>(await SendAuthedAsync("/v1/heartbeat", s => PresenceBody(s, null), ct));
            if (response == null || !response.ok) throw new BackendException(response?.err ?? "bad_resp");
        }

        public async Task<string> EnterRoleAsync(CancellationToken ct = default)
        {
            var response = ParseJson<RoleSessionResponseDto>(await SendAuthedAsync("/v1/session/role-enter", BuildTokenBody, ct));
            if (response == null || !response.ok || string.IsNullOrWhiteSpace(response.session_id))
                throw new BackendException(response?.err ?? "role_session_enter_failed");
            return response.session_id;
        }

        public async Task<bool> HeartbeatRoleAsync(string sessionId, CancellationToken ct = default)
        {
            var response = ParseJson<RoleSessionResponseDto>(await SendAuthedAsync("/v1/session/heartbeat", s => PresenceBody(s, sessionId), ct));
            if (response != null && response.err == "session_expired") return false;
            if (response == null || !response.ok) throw new BackendException(response?.err ?? "bad_resp");
            return true;
        }

        public async Task LogoutRoleAsync(string sessionId, CancellationToken ct = default)
        {
            var response = ParseJson<RoleSessionResponseDto>(await SendAuthedAsync("/v1/logout", s => PresenceBody(s, sessionId), ct));
            if (response == null || (!response.ok && response.err != "session_expired"))
                throw new BackendException(response?.err ?? "bad_resp");
        }

        private static string PresenceBody(BackendSession s, string roleSessionId) => JsonUtility.ToJson(new PresenceRequestDto
        {
            account_id = s.AccountId, game_id = s.GameId, tm = s.Tm, secret = s.Secret,
            sdk_user_id = s.SdkUserId ?? string.Empty, session_id = roleSessionId ?? string.Empty
        });

        private void EnsureLoggedIn()
        {
            if (!IsLoggedIn)
            {
                throw new BackendException("not_logged_in");
            }
        }

        private static bool IsAuthError(string err)
        {
            return err == "token_expired" || err == "bad_secret";
        }

        /// <summary>只解析 ok/err，用于判断是否需要重登。ok:true 或无法解析时返回 null。</summary>
        private static string PeekError(string response)
        {
            ErrorEnvelopeDto dto = ParseJson<ErrorEnvelopeDto>(response);
            if (dto == null || dto.ok)
            {
                return null;
            }

            return dto.err ?? string.Empty;
        }

        // -----------------------------------------------------------------
        //  请求体构造
        // -----------------------------------------------------------------

        private static string BuildTokenBody(BackendSession s)
        {
            TokenRequestDto dto = new TokenRequestDto
            {
                account_id = s.AccountId,
                game_id = s.GameId,
                tm = s.Tm,
                secret = s.Secret
            };
            return JsonUtility.ToJson(dto);
        }

        private static string BuildSubmitBody(BackendSession s, string boardId, string zone, int score, string name)
        {
            RankSubmitRequestDto dto = new RankSubmitRequestDto
            {
                account_id = s.AccountId,
                game_id = s.GameId,
                tm = s.Tm,
                secret = s.Secret,
                board_id = boardId,
                zone = zone,
                score = score,
                // JsonUtility 无法省略字段：未提供时上行空串，服务端约定“空名不改动展示名”。
                name = name ?? string.Empty
            };
            return JsonUtility.ToJson(dto);
        }

        private static string BuildMeBody(BackendSession s, string boardId, string zone, int radius)
        {
            RankMeRequestDto dto = new RankMeRequestDto
            {
                account_id = s.AccountId,
                game_id = s.GameId,
                tm = s.Tm,
                secret = s.Secret,
                board_id = boardId,
                zone = zone,
                radius = radius
            };
            return JsonUtility.ToJson(dto);
        }

        /// <summary>
        /// /v1/data/set 请求体：字符串拼接，把调用方给的 game_data 原始 JSON 原样内嵌（不加引号、不转义）。
        /// name 可选：为空时整个键省略。
        /// </summary>
        private static string BuildSetBody(BackendSession s, string gameDataRaw, int dataVersion, string name)
        {
            StringBuilder sb = new StringBuilder(128 + (gameDataRaw != null ? gameDataRaw.Length : 0));
            sb.Append('{');
            AppendString(sb, "account_id", s.AccountId);
            sb.Append(',');
            AppendNumber(sb, "game_id", s.GameId);
            sb.Append(',');
            AppendNumber(sb, "tm", s.Tm);
            sb.Append(',');
            AppendString(sb, "secret", s.Secret);
            sb.Append(',');
            // game_data 直接内嵌为对象值（gameDataRaw 已保证是形如 {...} 的对象字面量）。
            sb.Append("\"game_data\":").Append(gameDataRaw);
            sb.Append(',');
            AppendNumber(sb, "data_version", dataVersion);
            if (!string.IsNullOrEmpty(name))
            {
                sb.Append(',');
                AppendString(sb, "name", name);
            }
            sb.Append('}');
            return sb.ToString();
        }

        private static RankEntry ToEntry(RankEntryDto dto)
        {
            return new RankEntry
            {
                Rank = dto.rank,
                AccountId = dto.account_id,
                Score = dto.score,
                Name = dto.name
            };
        }

        // -----------------------------------------------------------------
        //  传输层
        // -----------------------------------------------------------------

        private static string BuildUrl(string path)
        {
            string baseUrl = Settings.apiBaseUrl ?? string.Empty;
            baseUrl = baseUrl.TrimEnd('/');
            if (string.IsNullOrEmpty(path))
            {
                return baseUrl;
            }

            return path.StartsWith("/") ? baseUrl + path : baseUrl + "/" + path;
        }

        private async Task<string> PostAsync(string url, string json, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
#if UNITY_WEBGL && !UNITY_EDITOR
            if (lastLogin.Platform == BackendPlatform.Wx)
                return await bridge.PostJsonAsync(url, json, TimeoutMs, ct);
            if (lastLogin.Platform == BackendPlatform.Tt)
                return await douyinBridge.PostJsonAsync(url, json, TimeoutMs, ct);
#endif
            return await UnityWebRequestPostAsync(url, json, TimeoutMs, ct);
        }

        /// <summary>用 UnityWebRequest 发一个 JSON POST，并以 Task 形式等待（编辑器 / 非 WebGL）。</summary>
        private static Task<string> UnityWebRequestPostAsync(string url, string json, int timeoutMs, CancellationToken ct)
        {
            TaskCompletionSource<string> tcs = new TaskCompletionSource<string>();

            UnityWebRequest request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST);
            byte[] payload = Encoding.UTF8.GetBytes(json ?? string.Empty);
            request.uploadHandler = new UploadHandlerRaw(payload);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.timeout = Mathf.Max(1, timeoutMs / 1000);

            CancellationTokenRegistration registration = default;
            if (ct.CanBeCanceled)
            {
                registration = ct.Register(() =>
                {
                    if (!request.isDone)
                    {
                        request.Abort();
                    }
                });
            }

            UnityWebRequestAsyncOperation operation = request.SendWebRequest();
            operation.completed += _ =>
            {
                try
                {
                    if (ct.IsCancellationRequested)
                    {
                        tcs.TrySetCanceled();
                    }
                    else if (request.result != UnityWebRequest.Result.Success)
                    {
                        // 后端业务错误走 HTTP 200 + {ok:false}；到这里的多是连接/协议层错误。
                        string detail = request.responseCode > 0
                            ? "http_" + request.responseCode
                            : (string.IsNullOrEmpty(request.error) ? "http_error" : request.error);
                        tcs.TrySetException(new BackendException(detail));
                    }
                    else
                    {
                        tcs.TrySetResult(request.downloadHandler.text ?? string.Empty);
                    }
                }
                finally
                {
                    registration.Dispose();
                    request.Dispose();
                }
            };

            return tcs.Task;
        }

        // -----------------------------------------------------------------
        //  JSON 辅助
        // -----------------------------------------------------------------

        private static T ParseJson<T>(string json) where T : class
        {
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }

            try
            {
                return JsonUtility.FromJson<T>(json);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Backend] JSON 解析失败: " + ex.Message + " / body=" + json);
                return null;
            }
        }

        private static void AppendString(StringBuilder sb, string key, string value)
        {
            sb.Append('"').Append(key).Append("\":");
            AppendJsonString(sb, value);
        }

        private static void AppendNumber(StringBuilder sb, string key, long value)
        {
            sb.Append('"').Append(key).Append("\":").Append(value.ToString(CultureInfo.InvariantCulture));
        }

        private static void AppendJsonString(StringBuilder sb, string value)
        {
            sb.Append('"');
            if (value != null)
            {
                for (int i = 0; i < value.Length; i++)
                {
                    char c = value[i];
                    switch (c)
                    {
                        case '"': sb.Append("\\\""); break;
                        case '\\': sb.Append("\\\\"); break;
                        case '\b': sb.Append("\\b"); break;
                        case '\f': sb.Append("\\f"); break;
                        case '\n': sb.Append("\\n"); break;
                        case '\r': sb.Append("\\r"); break;
                        case '\t': sb.Append("\\t"); break;
                        default:
                            if (c < ' ')
                            {
                                sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                            }
                            else
                            {
                                sb.Append(c);
                            }
                            break;
                    }
                }
            }

            sb.Append('"');
        }

        // -----------------------------------------------------------------
        //  顶层对象字段提取器
        //  仅用于解析形如 {"ok":true,"game_data":{...},"data_version":1,"name":"x"} 的扁平信封：
        //  逐个走顶层键，跳过字符串内的引号与括号，正确处理值为对象/数组/字符串/标量的情形。
        //  找不到返回 null；返回值为原始子串（对象/数组含括号，字符串含引号）。
        // -----------------------------------------------------------------

        private static string ExtractRawValue(string json, string key)
        {
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }

            int n = json.Length;
            int i = 0;
            while (i < n && json[i] != '{')
            {
                i++;
            }

            if (i >= n)
            {
                return null;
            }

            i++; // 跳过顶层 '{'
            while (i < n)
            {
                i = SkipWhitespace(json, i);
                if (i >= n || json[i] == '}')
                {
                    break;
                }

                if (json[i] != '"')
                {
                    i++; // 跳过意外字符，避免死循环
                    continue;
                }

                int keyStart = i;
                i = SkipString(json, i);
                string currentKey = json.Substring(keyStart + 1, i - keyStart - 2);

                i = SkipWhitespace(json, i);
                if (i < n && json[i] == ':')
                {
                    i++;
                }

                i = SkipWhitespace(json, i);
                int valueStart = i;
                i = SkipValue(json, i);
                if (currentKey == key)
                {
                    return json.Substring(valueStart, i - valueStart).Trim();
                }

                i = SkipWhitespace(json, i);
                if (i < n && json[i] == ',')
                {
                    i++;
                }
            }

            return null;
        }

        private static int SkipWhitespace(string s, int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i]))
            {
                i++;
            }

            return i;
        }

        /// <summary>i 指向开引号，返回闭引号之后的位置。</summary>
        private static int SkipString(string s, int i)
        {
            i++; // 跳过开引号
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '\\')
                {
                    i += 2;
                    continue;
                }

                if (c == '"')
                {
                    i++;
                    break;
                }

                i++;
            }

            return i;
        }

        /// <summary>从值起始位置跳过一个完整 JSON 值，返回其结束后的位置。</summary>
        private static int SkipValue(string s, int i)
        {
            i = SkipWhitespace(s, i);
            if (i >= s.Length)
            {
                return i;
            }

            char c = s[i];
            if (c == '"')
            {
                return SkipString(s, i);
            }

            if (c == '{' || c == '[')
            {
                return SkipContainer(s, i);
            }

            // 标量：数字 / true / false / null，读到分隔符为止。
            while (i < s.Length)
            {
                char d = s[i];
                if (d == ',' || d == '}' || d == ']' || char.IsWhiteSpace(d))
                {
                    break;
                }

                i++;
            }

            return i;
        }

        /// <summary>i 指向 '{' 或 '['，跳过匹配的容器（含嵌套与字符串），返回闭括号之后的位置。</summary>
        private static int SkipContainer(string s, int i)
        {
            char open = s[i];
            char close = open == '{' ? '}' : ']';
            int depth = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '"')
                {
                    i = SkipString(s, i);
                    continue;
                }

                if (c == open)
                {
                    depth++;
                }
                else if (c == close)
                {
                    depth--;
                    if (depth == 0)
                    {
                        i++;
                        break;
                    }
                }

                i++;
            }

            return i;
        }
    }
}
