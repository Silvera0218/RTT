using System;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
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
    /// - /v1/data/set 使用 JObject 组合请求，game_data 和内部归档均为对象，
    ///   输入文本先解析校验，组合完毕后整体序列化，不把 JSON 文本当业务字符串；
    /// - /v1/data/get 用 JsonUtility 解析标量信封（DataGetEnvelopeDto），
    ///   再通过 JObject 校验并读取 game_data；顶层扫描器只用于诊断摘要。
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
            string response = null;
            string stage = "request";
            string account = session?.AccountId;
            try
            {
                response = await SendAuthedAsync("/v1/data/get", BuildTokenBody, ct);
                stage = "response-envelope";
                LogCloudDataDiagnostic("GET response", response);
                var dto = ParseJson<DataGetEnvelopeDto>(response);
                if (dto == null || !dto.ok)
                    throw new BackendException(dto != null ? dto.err : "bad_resp");
                stage = "game-data-shape";
                return ReadCloudDataResponse(dto, response);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception error)
            {
                LogCloudReadFailure(account, stage, response, error);
                throw;
            }
        }

        private static PlayerData ReadCloudDataResponse(DataGetEnvelopeDto dto, string response)
        {
            JObject envelope;
            try { envelope = BackendJson.ParseObject(response); }
            catch (FormatException) { throw new BackendException("invalid_game_data_response"); }
            if (envelope["data_version"]?.Type != JTokenType.Integer || dto.data_version < 0)
                throw new BackendException("invalid_game_data_response");
            var gameData = envelope["game_data"];
            if (gameData == null || gameData.Type == JTokenType.Null)
            {
                // Only a never-written account may use the legacy empty placeholder.
                // Missing data at an existing version must not become an empty save.
                if (dto.data_version != 0)
                    throw new BackendException("invalid_game_data_response");
                gameData = new JObject();
            }
            if (!(gameData is JObject))
                throw new BackendException("invalid_game_data_response");

            return new PlayerData
            {
                GameDataJson = gameData.ToString(Formatting.None),
                DataVersion = dto.data_version,
                Name = dto.name
            };
        }

        // Automatic on failure, including non-development WeChat builds. Never log auth bodies.
        private static void LogCloudReadFailure(string account, string stage, string response, Exception error)
        {
            try
            {
                string body = response ?? string.Empty;
                string Number(string field) => long.TryParse(ExtractRawValue(body, field), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out long value) ? value.ToString(CultureInfo.InvariantCulture) : "missing";
                string raw = ExtractRawValue(body, "game_data");
                string shape = raw == null ? "missing" : raw == "null" ? "null" : raw.StartsWith("{") ? "object"
                    : raw.StartsWith("[") ? "array" : raw.StartsWith("\"") ? "string" : "scalar";
                string accountTag;
                using (var hash = System.Security.Cryptography.SHA256.Create())
                    accountTag = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(account ?? string.Empty)), 0, 4).Replace("-", "").ToLowerInvariant();
                string code = error is BackendException backendError ? backendError.Err : error.GetType().Name;
                // Error identifiers only, never arbitrary response text or exception messages.
                if (string.IsNullOrEmpty(code) || code.Length > 80 || !System.Text.RegularExpressions.Regex.IsMatch(code, "\\A[a-zA-Z0-9_]+\\z")) code = "see_error_type";
                string host = Uri.TryCreate(Settings.apiBaseUrl, UriKind.Absolute, out var uri) ? uri.Host : "invalid";
                Debug.LogWarning("[Backend.CloudRead] utc=" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)
                    + " host=" + host + " game_id=" + Settings.gameId + " account_tag=" + accountTag
                    + " endpoint=/v1/data/get stage=" + stage + " error=" + code + " error_type=" + error.GetType().Name
                    + " response_chars=" + body.Length + " ok=" + (ExtractRawValue(body, "ok") == "true" ? "true" : ExtractRawValue(body, "ok") == "false" ? "false" : "missing")
                    + " data_version=" + Number("data_version") + " data_patch_version=" + Number("data_patch_version")
                    + " game_data=" + shape + " game_data_chars=" + (raw?.Length ?? 0));
            }
            catch (Exception) { /* Diagnostics must never replace the original failure. */ }
        }

        public async Task<DataSetResult> SetDataAsync(string gameDataJson, int dataVersion, string name = null, CancellationToken ct = default)
        {
            JObject gameData;
            try { gameData = BackendJson.ParseGameData(gameDataJson); }
            catch (FormatException) { throw new BackendException("invalid_game_data_request"); }
            // Log only the business payload, never BuildSetBody's authentication fields.
            LogCloudDataDiagnostic("SET game_data data_version=" + dataVersion, gameData.ToString(Formatting.None));

            string response = await SendAuthedAsync(
                "/v1/data/set",
                s => BuildSetBody(s, gameData, dataVersion, name),
                ct);
            LogCloudDataDiagnostic("SET response", response);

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

        // Editor-only, opt-in diagnostics. Conditional calls (including their arguments)
        // are removed from player builds; no login request or response is logged here.
        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        private static void LogCloudDataDiagnostic(string stage, string json)
        {
#if UNITY_EDITOR
            if (!UnityEditor.EditorPrefs.GetBool(CloudDataDiagnosticKey, false)) return;
            try
            {
                string body = json ?? string.Empty;
                if (stage.EndsWith("response", StringComparison.Ordinal))
                {
                    // Unexpected credential-bearing responses must not leak into Editor.log.
                    foreach (string field in new[] { "secret", "token", "access_token", "refresh_token" })
                        if (ExtractRawValue(body, field) != null)
                        {
                            Debug.LogWarning("[Backend.CloudData] " + stage + " contains credentials; raw response omitted.");
                            return;
                        }
                }
                const int chunkSize = 4000;
                int parts = Math.Max(1, (body.Length + chunkSize - 1) / chunkSize);
                string capture = Guid.NewGuid().ToString("N").Substring(0, 8);
                for (int part = 0; part < parts; part++)
                {
                    int start = part * chunkSize;
                    Debug.Log("[Backend.CloudData] capture=" + capture + " " + stage
                        + " part=" + (part + 1) + "/" + parts + " chars=" + body.Length + "\n"
                        + body.Substring(start, Math.Min(chunkSize, body.Length - start)));
                }
                if (stage == "GET response")
                {
                    string gameData = ExtractRawValue(body, "game_data");
                    if (string.IsNullOrEmpty(gameData) || gameData == "null")
                        Debug.LogWarning("[Backend.CloudData] capture=" + capture
                            + " 响应未包含有效 game_data；客户端未收到原始云档，无法从这份响应打印存档内容。");
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Backend.CloudData] Diagnostic logging failed: " + error.GetType().Name);
            }
#endif
        }

#if UNITY_EDITOR
        private const string CloudDataDiagnosticMenu = "MiniGameKit/Backend/Log Cloud Save Payloads (Editor)";
        private static string CloudDataDiagnosticKey => "MiniGameKit.CloudDataDiagnostics." + UnityEngine.Application.dataPath;

        [UnityEditor.MenuItem(CloudDataDiagnosticMenu)]
        private static void ToggleCloudDataDiagnostics()
        {
            bool enabled = !UnityEditor.EditorPrefs.GetBool(CloudDataDiagnosticKey, false);
            UnityEditor.EditorPrefs.SetBool(CloudDataDiagnosticKey, enabled);
            UnityEditor.Menu.SetChecked(CloudDataDiagnosticMenu, enabled);
            Debug.Log("[Backend.CloudData] " + (enabled
                ? "云存档原始日志已开启。重新登录或点击重试，在 Console 搜索 Backend.CloudData；排查后再次点击菜单关闭。"
                : "云存档原始日志已关闭。"));
        }

        [UnityEditor.MenuItem(CloudDataDiagnosticMenu, true)]
        private static bool ValidateCloudDataDiagnostics()
        {
            UnityEditor.Menu.SetChecked(CloudDataDiagnosticMenu, UnityEditor.EditorPrefs.GetBool(CloudDataDiagnosticKey, false));
            return true;
        }
#endif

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
        /// /v1/data/set 请求体：组合已校验的业务对象，仅在发送边界整体编码为 JSON 文本。
        /// name 可选：为空时整个键省略。
        /// </summary>
        private static string BuildSetBody(BackendSession s, JObject gameData, int dataVersion, string name)
        {
            var body = new JObject
            {
                ["account_id"] = s.AccountId, ["game_id"] = s.GameId,
                ["tm"] = s.Tm, ["secret"] = s.Secret,
                ["game_data"] = gameData,
                ["data_version"] = dataVersion
            };
            if (!string.IsNullOrEmpty(name)) body["name"] = name;
            return body.ToString(Formatting.None);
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
