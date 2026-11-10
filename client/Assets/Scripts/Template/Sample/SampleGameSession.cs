using LocalPrefs = MiniGameKit.Core.PersistentPlayerPrefs;
using System;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Backend;
using MiniGameKit.Core;
using UnityEngine;

namespace MiniGameKit.Sample
{
    /// <summary>Owns sample score and persistence; UI only issues commands and displays state.</summary>
    public sealed class SampleGameSession
    {
        private const string SaveKey = "SampleSave";
        private readonly IBackendClient backend;
        private readonly IEventBus events;
        private bool initialized;
        private bool hasRestoredState;
        private string localSaveKey;
        private int dataVersion;
        private string playerName = "Player";
        public int Score { get; private set; }
        public int BestScore { get; private set; }
        public IBackendClient Backend => backend;
        public string PlayerName => playerName;

        public SampleGameSession(IBackendClient backend, IEventBus events)
        {
            this.backend = backend ?? throw new ArgumentNullException(nameof(backend));
            this.events = events ?? throw new ArgumentNullException(nameof(events));
        }

        public async Task InitializeAsync(CancellationToken token)
        {
            try
            {
                BackendSession login = await backend.LoginAsync(BackendPlatform.Debug, token);
                token.ThrowIfCancellationRequested();
                LocalAccountPrefs.SetAccount(login.AccountId);
                if (!string.IsNullOrWhiteSpace(login.AccountId))
                    localSaveKey = LocalAccountPrefs.AccountKey(SaveKey);
                if (!string.IsNullOrEmpty(login.Name)) playerName = login.Name;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception exception) { Debug.LogWarning("[Sample] 登录失败: " + exception.Message); }
            try
            {
                PlayerData data = await backend.GetDataAsync(token);
                token.ThrowIfCancellationRequested();
                dataVersion = data.DataVersion;
                SampleSave save = data.GetData<SampleSave>();
                if (save != null) { Score = save.score; BestScore = save.bestScore; }
                hasRestoredState = true;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception exception)
            {
                Debug.LogWarning("[Sample] 读取存档失败: " + exception.Message);
                hasRestoredState = TryRestoreLocal();
            }
            token.ThrowIfCancellationRequested();
            initialized = true;
        }

        public void Tap()
        {
            Score++;
            PublishScore();
        }

        public void DoubleCompletedReward()
        {
            Score *= 2;
            PublishScore();
        }

        private void PublishScore()
        {
            if (Score > BestScore) BestScore = Score;
            events.Publish(new ScoreChangedEvent { Score = Score, BestScore = BestScore });
        }

        public void SaveLocal()
        {
            // Lifecycle saves must not replace an existing backup with uninitialized zero scores.
            // Capture the key at login so another account cannot become this session's save owner.
            if (!initialized || !hasRestoredState || localSaveKey == null) return;
            WriteLocal(localSaveKey);
        }

        private bool TryRestoreLocal()
        {
            if (localSaveKey == null) return false;
            string json = LocalPrefs.GetString(localSaveKey, string.Empty);
            if (string.IsNullOrWhiteSpace(json)) return false;
            try
            {
                SampleSave backup = JsonUtility.FromJson<SampleSave>(json);
                if (backup == null) return false;
                Score = backup.score;
                BestScore = backup.bestScore;
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Sample] 本地备份恢复失败，保留原备份: " + exception.Message);
                return false;
            }
        }

        private void WriteLocal(string key)
        {
            LocalPrefs.SetString(key, SerializeSave());
            LocalPrefs.Save();
        }

        public async Task<int> SaveAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            // The explicit SAVE command retains the original local-save behavior even when
            // startup recovery failed; automatic pause/quit saves use the guarded method above.
            WriteLocal(localSaveKey ?? LocalAccountPrefs.AccountKey(SaveKey));
            hasRestoredState = true;
            string json = SerializeSave();
            DataSetResult result = await backend.SetDataAsync(json, dataVersion, playerName, token);
            token.ThrowIfCancellationRequested();
            if (result.VersionConflict)
            {
                PlayerData latest = await backend.GetDataAsync(token);
                token.ThrowIfCancellationRequested();
                dataVersion = latest.DataVersion;
                result = await backend.SetDataAsync(json, dataVersion, playerName, token);
            }
            token.ThrowIfCancellationRequested();
            if (result.VersionConflict) throw new InvalidOperationException("存档版本冲突，请稍后重试。");
            dataVersion = result.DataVersion;
            return dataVersion;
        }

        private string SerializeSave() => JsonUtility.ToJson(new SampleSave { score = Score, bestScore = BestScore });
    }
}
