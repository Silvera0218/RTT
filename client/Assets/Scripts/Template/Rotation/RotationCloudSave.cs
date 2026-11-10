using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Backend;
using MiniGameKit.Core;
using UnityEngine;

namespace Rotation
{
    /// <summary>Syncs only Rotation account data; preserves local changes on version conflicts.</summary>
    public sealed class RotationCloudSave
    {
        [Serializable] private sealed class Snapshot
        {
            public int schema_version;
            public string account_id;
            public string[] values;
        }
        private static readonly string[] Suffixes =
        {
            "0", "1", "BestTotalScore", "BestLevel", "TotalChallenges", "TutorialCompletedV1",
            "TutorialV1.0", "TutorialV1.1", "TutorialV1.TotalChallenges"
        };
        private readonly IBackendClient backend;
        private readonly IStringStore store;
        private readonly Action<string> log;
        private string account, checkpointKey, restoreKey, acknowledged;
        private string[] keys;
        private int version;
        private bool ready, blocked, flushRequested;
        private Task flushing = Task.CompletedTask;

        public RotationCloudSave(IBackendClient backend, IStringStore store, Action<string> log)
        { this.backend = backend; this.store = store; this.log = log; }

        public async Task InitializeAsync(string accountId, string savePrefix, string profileKey, CancellationToken ct)
        {
            ready = false;
            await flushing;
            account = accountId;
            keys = Suffixes.Select(s => savePrefix + ".Rotation.1003.Battle.v1." + s).Concat(new[] { profileKey }).ToArray();
            checkpointKey = savePrefix + ".Rotation.Cloud.v1.Acknowledged";
            restoreKey = savePrefix + ".Rotation.Cloud.v1.Restoring";
            EnsureAccount();
            // Finish an interrupted local restore before comparing either side again.
            string restoring = store.GetString(restoreKey);
            if (!string.IsNullOrEmpty(restoring)) Restore(Decode(restoring));
            PlayerData remote = await backend.GetDataAsync(ct);
            ct.ThrowIfCancellationRequested();
            EnsureAccount();
            if (remote == null || remote.DataVersion < 0) throw new InvalidOperationException("Invalid cloud save response.");
            log("cloud response account=" + account + " data_version=" + remote.DataVersion
                + " game_data=" + remote.GameDataJson);
            // Only the data-free marker on an untouched account is an empty save.
            // Schema 0 with any other field may contain legacy progress and must be retained.
            bool initialPlaceholder = remote.DataVersion == 0 && IsInitialPlaceholder(remote.GameDataJson);
            Snapshot server = Decode(initialPlaceholder ? "{}" : remote.GameDataJson);
            string remoteJson = Encode(server);
            string localJson = Encode(Capture());
            string previous = store.GetString(checkpointKey);
            // First migration is automatic only when one side is empty or both agree.
            bool firstMigration = string.IsNullOrEmpty(previous);
            if (localJson != remoteJson && localJson != previous && remoteJson != previous
                && (!firstMigration || !IsEmpty(Capture()) && !IsEmpty(server)))
                throw new InvalidOperationException("cloud_save_conflict: 本地和云端都有不同进度，已保留双方数据，请先确认要使用的存档。");
            if (localJson == previous || IsEmpty(Capture())) Restore(server);
            acknowledged = remoteJson;
            version = remote.DataVersion;
            store.SetString(checkpointKey, acknowledged);
            store.Save();
            blocked = false;
            // Creates the Rotation schema even for new accounts with no gameplay yet.
            await FlushCoreAsync(ct, force: initialPlaceholder || string.IsNullOrWhiteSpace(remote.GameDataJson) || remote.GameDataJson.Trim() == "{}");
            ready = true;
            log("cloud loaded account=" + account + " data_version=" + version);
        }

        public Task FlushAsync()
        {
            if (!ready || blocked) return flushing;
            flushRequested = true;
            if (!flushing.IsCompleted) return flushing;
            flushing = FlushObservedAsync();
            return flushing;
        }

        private async Task FlushObservedAsync()
        {
            while (ready && !blocked && flushRequested)
            {
                flushRequested = false;
                try { await FlushCoreAsync(CancellationToken.None, false); }
                catch (Exception e)
                {
                    // Retry on the next explicit checkpoint, not in a tight failure loop.
                    flushRequested = false;
                    log("cloud upload failed; local progress retained: " + e.Message);
                    return;
                }
            }
        }

        private async Task FlushCoreAsync(CancellationToken ct, bool force)
        {
            EnsureAccount();
            string sent = Encode(Capture());
            if (!force && sent == acknowledged) return;
            DataSetResult result = await backend.SetDataAsync(sent, version, ct: ct);
            ct.ThrowIfCancellationRequested();
            EnsureAccount();
            if (result == null || !result.Ok)
            {
                if (result != null && result.VersionConflict)
                {
                    blocked = true;
                    throw new InvalidOperationException("cloud_save_conflict: 云端版本已变化，停止上传并保留本地进度；请重新登录核对存档。");
                }
                throw new InvalidOperationException("Cloud save was not accepted.");
            }
            version = result.DataVersion;
            // The acknowledged baseline is the sent snapshot, never changes made while awaiting HTTP.
            acknowledged = sent;
            store.SetString(checkpointKey, sent);
            store.Save();
            log("cloud saved account=" + account + " data_version=" + version);
        }

        private void EnsureAccount()
        {
            if (backend.Session?.AccountId != account || backend.Session.GameId != 1003)
                throw new InvalidOperationException("Cloud save account changed.");
        }

        private Snapshot Capture() => new Snapshot { schema_version = 1, account_id = account, values = keys.Select(k => store.GetString(k) ?? string.Empty).ToArray() };
        private static bool IsEmpty(Snapshot snapshot) => snapshot.values.All(string.IsNullOrEmpty);
        private static string Encode(Snapshot snapshot) => JsonUtility.ToJson(snapshot);

        private static bool IsInitialPlaceholder(string json) => json != null
            && Regex.IsMatch(json, "\\A\\s*\\{\\s*\"schema_version\"\\s*:\\s*0\\s*\\}\\s*\\z");

        private Snapshot Decode(string json)
        {
            if (string.IsNullOrWhiteSpace(json) || json.Trim() == "{}")
                return new Snapshot { schema_version = 1, account_id = account, values = keys.Select(k => string.Empty).ToArray() };
            Snapshot snapshot = JsonUtility.FromJson<Snapshot>(json);
            if (snapshot == null || snapshot.schema_version != 1 || snapshot.account_id != account
                || snapshot.values == null || snapshot.values.Length != keys.Length)
                throw new InvalidOperationException("Unknown cloud save schema or account; remote data retained.");
            for (int i = 0; i < snapshot.values.Length; i++) snapshot.values[i] = snapshot.values[i] ?? string.Empty;
            return snapshot;
        }

        private void Restore(Snapshot snapshot)
        {
            // Journal the full target so storage interruption cannot turn a partial restore into a new upload.
            store.SetString(restoreKey, Encode(snapshot));
            store.Save();
            for (int i = 0; i < keys.Length; i++) store.SetString(keys[i], snapshot.values[i]);
            store.SetString(checkpointKey, Encode(snapshot));
            store.Save();
            store.SetString(restoreKey, string.Empty);
            store.Save();
        }
    }
}
