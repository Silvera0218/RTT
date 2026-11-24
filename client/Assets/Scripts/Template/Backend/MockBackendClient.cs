using LocalPrefs = MiniGameKit.Core.PersistentPlayerPrefs;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace MiniGameKit.Backend
{
    /// <summary>
    /// 纯本地的 <see cref="IBackendClient"/> 实现：会话 / 存档 / 各榜单分数全部存内存，并镜像到
    /// PlayerPrefs 以便在编辑器里跨次运行保留。让示例在“零后端”的情况下也能跑通登录、云存档、排行榜。
    ///
    /// - 登录永远成功，返回一个 debug 账号（account_id = g{gameId}:debug:{openId}）。
    /// - 存档 set 使用与真实服务端一致的乐观锁：data_version 不匹配则返回 version_conflict。
    /// - 排行榜会生成若干个稳定的“机器人”对手，方便本地查看排行 UI（不联网）。
    /// </summary>
    public sealed class MockBackendClient : IBackendClient
    {
        private const string MockPrefix = "MiniGameKit.MockBackend.";
        private static readonly string[] BotNames = { "Ada", "Bao", "Cleo", "Deng", "Evan", "Fumi", "Gus" };

        private readonly Dictionary<string, int> scores = new Dictionary<string, int>();

        private BackendSession session;
        private string gameDataJson = "{}";
        private int dataVersion;
        private string playerName = string.Empty;
        private string accountScope;

        public MockBackendClient()
        {
            Load();
        }

        public bool IsLoggedIn => session != null && session.IsValid;

        public BackendSession Session => session;

        private static MiniGameKitSettings Settings => MiniGameKitSettings.Instance;

        // -----------------------------------------------------------------
        //  登录
        // -----------------------------------------------------------------

        public Task<BackendSession> LoginAsync(BackendPlatform platform, CancellationToken ct = default)
            => LoginAsync(new BackendLoginRequest(platform), ct);

        public Task<BackendSession> LoginAsync(BackendLoginRequest request, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();

            if (!string.Equals(accountScope, request.Account, StringComparison.Ordinal))
            {
                accountScope = request.Account;
                scores.Clear();
                gameDataJson = "{}";
                dataVersion = 0;
                playerName = string.Empty;
                Load();
            }

            string openId = request.Account ?? (string.IsNullOrEmpty(Settings.debugOpenId) ? "u_editor_dev" : Settings.debugOpenId);
            session = new BackendSession
            {
                AccountId = "g" + Settings.gameId + ":debug:" + openId,
                GameId = Settings.gameId,
                Tm = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                Secret = "mock-secret",
                Name = playerName
            };
            return Task.FromResult(session);
        }

        // -----------------------------------------------------------------
        //  云存档
        // -----------------------------------------------------------------

        public Task<PlayerData> GetDataAsync(CancellationToken ct = default)
        {
            _ = ct;
            EnsureLoggedIn();
            if (dataVersion < 0) throw new BackendException("invalid_game_data_response");
            string data;
            try
            {
                data = BackendJson.ParseObject(string.IsNullOrEmpty(gameDataJson) && dataVersion == 0 ? "{}" : gameDataJson)
                    .ToString(Newtonsoft.Json.Formatting.None);
            }
            catch (FormatException) { throw new BackendException("invalid_game_data_response"); }
            return Task.FromResult(new PlayerData
            {
                GameDataJson = data,
                DataVersion = dataVersion,
                Name = playerName
            });
        }

        public Task<DataSetResult> SetDataAsync(string gameDataJson, int dataVersion, string name = null, CancellationToken ct = default)
        {
            _ = ct;
            EnsureLoggedIn();
            string data;
            try { data = BackendJson.ParseGameData(gameDataJson).ToString(Newtonsoft.Json.Formatting.None); }
            catch (FormatException) { throw new BackendException("invalid_game_data_request"); }

            if (dataVersion != this.dataVersion)
            {
                return Task.FromResult(new DataSetResult
                {
                    Ok = false,
                    VersionConflict = true,
                    DataVersion = this.dataVersion
                });
            }

            this.gameDataJson = data;
            this.dataVersion = dataVersion + 1;
            ApplyName(name);
            Persist();

            return Task.FromResult(new DataSetResult
            {
                Ok = true,
                VersionConflict = false,
                DataVersion = this.dataVersion
            });
        }

        // -----------------------------------------------------------------
        //  排行榜
        // -----------------------------------------------------------------

        public Task<RankSubmitResult> SubmitScoreAsync(string boardId, string zone, int score, string name = null, CancellationToken ct = default)
        {
            _ = ct;
            EnsureLoggedIn();
            ApplyName(name);

            string key = BoardKey(boardId, zone);
            int best = scores.TryGetValue(key, out int cur) ? cur : 0;
            if (score > best)
            {
                best = score;
            }

            scores[key] = best;
            Persist();

            RankEntry me = FindSelf(BuildBoard(boardId, zone));
            return Task.FromResult(new RankSubmitResult
            {
                BestScore = best,
                Rank = me != null ? me.Rank : 0
            });
        }

        public Task<RankPage> GetTopAsync(string boardId, string zone, int limit = 10, CancellationToken ct = default)
        {
            _ = ct;
            List<RankEntry> all = BuildBoard(boardId, zone);
            RankPage page = new RankPage { BoardId = boardId, Zone = zone };
            int count = Mathf.Min(limit <= 0 ? all.Count : limit, all.Count);
            for (int i = 0; i < count; i++)
            {
                page.Entries.Add(all[i]);
            }

            return Task.FromResult(page);
        }

        public Task<RankMeResult> GetMyRankAsync(string boardId, string zone, int radius = 0, CancellationToken ct = default)
        {
            _ = ct;
            List<RankEntry> all = BuildBoard(boardId, zone);
            string myId = SelfId();
            int myIndex = all.FindIndex(e => e.AccountId == myId);

            RankMeResult result = new RankMeResult();
            if (myIndex < 0)
            {
                return Task.FromResult(result);
            }

            result.Rank = all[myIndex].Rank;
            result.Score = all[myIndex].Score;

            int r = radius <= 0 ? 3 : radius;
            int start = Mathf.Max(0, myIndex - r);
            int end = Mathf.Min(all.Count - 1, myIndex + r);
            for (int i = start; i <= end; i++)
            {
                result.Neighbors.Add(all[i]);
            }

            return Task.FromResult(result);
        }

        // -----------------------------------------------------------------
        //  内部：榜单构造
        // -----------------------------------------------------------------

        /// <summary>构造一个含若干稳定机器人对手 + 玩家自己的完整榜单（已按分数降序并填好名次）。</summary>
        private List<RankEntry> BuildBoard(string boardId, string zone)
        {
            string key = BoardKey(boardId, zone);
            List<RankEntry> list = new List<RankEntry>();

            System.Random rng = new System.Random(key.GetHashCode());
            for (int i = 0; i < BotNames.Length; i++)
            {
                list.Add(new RankEntry
                {
                    AccountId = "bot_" + i,
                    Score = 100 + rng.Next(0, 900),
                    Name = BotNames[i]
                });
            }

            int myScore = scores.TryGetValue(key, out int s) ? s : 0;
            list.Add(new RankEntry
            {
                AccountId = SelfId(),
                Score = myScore,
                Name = string.IsNullOrEmpty(playerName) ? "You" : playerName
            });

            list.Sort((a, b) => b.Score.CompareTo(a.Score));
            for (int i = 0; i < list.Count; i++)
            {
                list[i].Rank = i + 1;
            }

            return list;
        }

        private RankEntry FindSelf(List<RankEntry> board)
        {
            string myId = SelfId();
            return board.Find(e => e.AccountId == myId);
        }

        private string SelfId()
        {
            return session != null ? session.AccountId : "me";
        }

        private void ApplyName(string name)
        {
            if (!string.IsNullOrEmpty(name))
            {
                playerName = name;
                if (session != null)
                {
                    session.Name = name;
                }
            }
        }

        private void EnsureLoggedIn()
        {
            if (!IsLoggedIn)
            {
                throw new BackendException("not_logged_in");
            }
        }

        private static string BoardKey(string boardId, string zone)
        {
            return (boardId ?? string.Empty) + "|" + (zone ?? string.Empty);
        }

        // -----------------------------------------------------------------
        //  PlayerPrefs 持久化（编辑器下跨次运行保留）
        // -----------------------------------------------------------------

        private string Key(string suffix)
        {
            return MockPrefix + Settings.gameId + "." + (accountScope == null ? string.Empty : Uri.EscapeDataString(accountScope) + ".") + suffix;
        }

        private void Load()
        {
            gameDataJson = LocalPrefs.GetString(Key("GameData"), string.Empty);
            dataVersion = LocalPrefs.GetInt(Key("DataVersion"), 0);
            playerName = LocalPrefs.GetString(Key("Name"), string.Empty);

            string scoreJson = LocalPrefs.GetString(Key("Scores"), string.Empty);
            if (!string.IsNullOrEmpty(scoreJson))
            {
                try
                {
                    ScoreTable table = JsonUtility.FromJson<ScoreTable>(scoreJson);
                    if (table != null && table.entries != null)
                    {
                        for (int i = 0; i < table.entries.Count; i++)
                        {
                            ScoreEntry e = table.entries[i];
                            if (!string.IsNullOrEmpty(e.key))
                            {
                                scores[e.key] = e.score;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[MockBackend] 分数缓存解析失败: " + ex.Message);
                }
            }
        }

        private void Persist()
        {
            LocalPrefs.SetString(Key("GameData"), gameDataJson ?? "{}");
            LocalPrefs.SetInt(Key("DataVersion"), dataVersion);
            LocalPrefs.SetString(Key("Name"), playerName ?? string.Empty);

            ScoreTable table = new ScoreTable();
            foreach (KeyValuePair<string, int> kv in scores)
            {
                table.entries.Add(new ScoreEntry { key = kv.Key, score = kv.Value });
            }

            LocalPrefs.SetString(Key("Scores"), JsonUtility.ToJson(table));
            LocalPrefs.Save();
        }

        [Serializable]
        private sealed class ScoreEntry
        {
            public string key;
            public int score;
        }

        [Serializable]
        private sealed class ScoreTable
        {
            public List<ScoreEntry> entries = new List<ScoreEntry>();
        }
    }
}
