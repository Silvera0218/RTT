using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Backend;
using MiniGameKit.Core;
using UnityEngine;

namespace Rotation
{
    /// <summary>Account-scoped three-way sync. Discarded branches are backed up before replacement.</summary>
    public sealed class RotationCloudSave
    {
        [Serializable] private sealed class Snapshot
        {
            public int schema_version;
            public string account_id;
            public string[] values;
            public int counter_version;
            public RotationChallengeCounters counters;
        }
        [Serializable] private sealed class RestoreJournal
        {
            public Snapshot target;
            public bool includeRuns;
        }
        [Serializable] private sealed class Backup
        {
            public string local, remote;
            public int data_version;
        }
        private static readonly string[] Suffixes =
        {
            "0", "1", "BestTotalScore", "BestLevel", "TotalChallenges", "TutorialCompletedV1",
            "TutorialV1.0", "TutorialV1.1", "TutorialV1.TotalChallenges"
        };
        private const int MaximumAttempts = 3;
        private readonly IBackendClient backend;
        private readonly IStringStore store;
        private readonly Action<string> log;
        private string account, root, cloudKey, checkpointKey, restoreKey;
        private string[] keys;
        private Snapshot baseline, remote;
        private int version, deferredRuns;
        private bool ready, refresh, forceWrite, flushRequested, archiveAvailable;
        private Task flushing = Task.CompletedTask;

        public RotationCloudSave(IBackendClient backend, IStringStore store, Action<string> log)
        { this.backend = backend; this.store = store; this.log = log; }

        public async Task InitializeAsync(string accountId, string savePrefix, string profileKey, CancellationToken ct)
        {
            ready = false;
            await flushing;
            ct.ThrowIfCancellationRequested();
            account = accountId;
            root = RotationChallengeCounters.Root(savePrefix);
            cloudKey = savePrefix + ".Rotation.Cloud.v1.";
            keys = Suffixes.Select(s => root + s).Concat(new[] { profileKey }).ToArray();
            checkpointKey = cloudKey + "Acknowledged";
            restoreKey = cloudKey + "Restoring";
            EnsureAccount();
            RotationChallengeCounters.Recover(store, root);
            RecoverRestore();
            string previous = store.GetString(checkpointKey);
            baseline = string.IsNullOrEmpty(previous) ? null : Decode(previous);
            deferredRuns = RotationChallengeCounters.Number(store.GetString(cloudKey + "DeferredRuns"));
            flushRequested = false;
            // Authentication/schema/storage failures still require recovery. A genuine version
            // conflict after a valid read is reconciled automatically and never fails login.
            await ReadRemoteAsync(ct);
            try { await SyncAsync(ct, initializing: true); }
            catch (BackendException error)
            {
                EnsureAccount(); refresh = true;
                log("cloud upload deferred; merged local progress retained: " + error.Err);
            }
            ready = true;
            log("cloud loaded account=" + account + " data_version=" + version);
        }

        public Task FlushAsync()
        {
            if (!ready) return flushing;
            flushRequested = true;
            if (!flushing.IsCompleted) return flushing;
            flushing = FlushObservedAsync();
            return flushing;
        }

        private async Task FlushObservedAsync()
        {
            while (ready && flushRequested)
            {
                flushRequested = false;
                try { await SyncAsync(CancellationToken.None, initializing: false); }
                catch (Exception error)
                {
                    refresh = true; flushRequested = false;
                    log("cloud upload deferred; local progress retained: " + error.Message);
                    return;
                }
            }
        }

        private async Task ReadRemoteAsync(CancellationToken ct)
        {
            EnsureAccount();
            PlayerData value = await RequestAsync(() => backend.GetDataAsync(ct));
            ct.ThrowIfCancellationRequested(); EnsureAccount();
            if (value == null || value.DataVersion < 0) throw new InvalidOperationException("Invalid cloud save response.");
            bool placeholder = value.DataVersion == 0 && IsInitialPlaceholder(value.GameDataJson);
            string json = placeholder ? "{}" : value.GameDataJson;
            var parsed = Decode(json);
            forceWrite = placeholder || string.IsNullOrWhiteSpace(json) || json.Trim() == "{}"
                || JsonUtility.FromJson<Snapshot>(json).counter_version == 0;
            remote = parsed; version = value.DataVersion; refresh = false;
            string pending = store.GetString(cloudKey + "PendingUpload");
            if (!string.IsNullOrEmpty(pending) && Encode(Decode(pending)) == Encode(remote))
            {
                // Our last write was committed even if its response/checkpoint was lost.
                // Later local edits descend from it, rather than conflicting with another run.
                Acknowledge(remote);
                store.SetString(cloudKey + "PendingUpload", string.Empty); store.Save();
            }
            log("cloud response account=" + account + " data_version=" + version
                + " best_level=" + remote.values[3] + " best_score=" + remote.values[2]);
        }

        private async Task SyncAsync(CancellationToken ct, bool initializing)
        {
            archiveAvailable = true;
            if (!initializing) RecoverRestore();
            for (int attempt = 0; attempt < MaximumAttempts; attempt++)
            {
                if (refresh) await ReadRemoteAsync(ct);
                EnsureAccount(); ct.ThrowIfCancellationRequested();
                Snapshot sent = Reconcile(initializing);
                string json = Encode(sent);
                if (!forceWrite && json == Encode(remote)) return;
                // A transport error may mean the write succeeded but its reply was lost.
                // Always read again on the next checkpoint; counter components deduplicate it.
                store.SetString(cloudKey + "PendingUpload", json); store.Save();
                refresh = true;
                DataSetResult result = await RequestAsync(() => backend.SetDataAsync(json, version, ct: ct));
                ct.ThrowIfCancellationRequested(); EnsureAccount();
                if (result != null && result.Ok)
                {
                    if (result.DataVersion < version) throw new InvalidOperationException("Cloud save version moved backwards.");
                    remote = sent; version = result.DataVersion; forceWrite = refresh = false;
                    Acknowledge(sent);
                    store.SetString(cloudKey + "PendingUpload", string.Empty); store.Save();
                    if (!initializing) ApplyLiveMetadata(sent);
                    log("cloud saved account=" + account + " data_version=" + version);
                    return;
                }
                if (result == null || !result.VersionConflict)
                    throw new BackendException("cloud_save_not_accepted");
                log("cloud version changed; reconciling attempt=" + (attempt + 1));
            }
            // Adopt the latest confirmed branch even if another device keeps writing.
            // Leave the remaining upload for the next checkpoint instead of a retry loop.
            await ReadRemoteAsync(ct);
            Reconcile(initializing);
            refresh = true; flushRequested = false;
            log("cloud sync deferred after bounded retries; progress retained");
        }

        private Snapshot Reconcile(bool initializing)
        {
            var local = Capture();
            var merged = Merge(local, remote, baseline, deferredRuns, out int cloudBranches);
            if (Encode(local) != Encode(merged))
            {
                bool archive = archiveAvailable && (initializing || (cloudBranches & ~deferredRuns) != 0);
                BackupBranches(local, remote, archive);
                if (archive) archiveAvailable = false;
            }
            if (initializing)
            {
                if (Encode(local) != Encode(merged)) Restore(merged, true);
                SetDeferredRuns(0);
            }
            else
            {
                // The live simulation owns its board. Keep saving that branch locally and
                // backing it up, but never let it overwrite the chosen cloud run on a later tick.
                SetDeferredRuns(deferredRuns | cloudBranches);
                ApplyLiveMetadata(merged);
            }
            Acknowledge(remote);
            return merged;
        }

        private Snapshot Merge(Snapshot local, Snapshot server, Snapshot previous, int pinned, out int cloudBranches)
        {
            var result = new Snapshot { schema_version = 1, account_id = account,
                values = (string[])local.values.Clone(), counter_version = 1 };
            int chosen = 0;
            void Group(int start, int count, int bit)
            {
                bool Same(Snapshot a, Snapshot b) => a != null && b != null
                    && Enumerable.Range(start, count).All(i => a.values[i] == b.values[i]);
                bool Empty(Snapshot a) => Enumerable.Range(start, count).All(i => string.IsNullOrEmpty(a.values[i]));
                bool useCloud = (pinned & bit) != 0 || Same(local, previous)
                    || !Same(server, previous) && !(previous == null && Empty(server));
                if (Same(local, server)) useCloud = false;
                if (!useCloud) return;
                for (int i = start; i < start + count; i++) result.values[i] = server.values[i];
                chosen |= bit;
            }
            // Both rotating slots belong to ONE run; generations are not comparable across devices.
            Group(0, 2, 1); Group(6, 2, 2); Group(9, 1, 4);
            foreach (int i in new[] { 2, 3 })
                result.values[i] = Math.Max(RotationChallengeCounters.Number(local.values[i]),
                    RotationChallengeCounters.Number(server.values[i])).ToString(CultureInfo.InvariantCulture);
            result.values[5] = local.values[5] == "done" || server.values[5] == "done" ? "done" : string.Empty;
            result.counters = IsEmpty(server) && (previous == null || IsEmpty(previous)) ? local.counters
                : RotationChallengeCounters.Merge(local.counters, server.counters);
            SetCounterValues(result);
            cloudBranches = chosen;
            return result;
        }

        private void ApplyLiveMetadata(Snapshot confirmed)
        {
            // Re-capture after HTTP: a new challenge or a higher score may have been saved in flight.
            var current = Capture();
            var metadata = Merge(current, confirmed, null, 0, out _);
            if (new[] { 2, 3, 4, 5, 8 }.All(i => current.values[i] == metadata.values[i])
                && JsonUtility.ToJson(current.counters) == JsonUtility.ToJson(metadata.counters)) return;
            Restore(metadata, false);
        }

        private void SetDeferredRuns(int value)
        {
            if (value == deferredRuns) return;
            store.SetString(cloudKey + "DeferredRuns", value.ToString(CultureInfo.InvariantCulture)); store.Save();
            deferredRuns = value;
        }

        private void Acknowledge(Snapshot value)
        {
            string json = Encode(value);
            if (store.GetString(checkpointKey) != json) { store.SetString(checkpointKey, json); store.Save(); }
            baseline = value;
        }

        private void BackupBranches(Snapshot local, Snapshot server, bool archive)
        {
            string json = JsonUtility.ToJson(new Backup { local = Encode(local), remote = Encode(server), data_version = version });
            if (archive)
            {
                int slot = RotationChallengeCounters.Number(store.GetString(cloudKey + "BackupIndex")) % 3;
                store.SetString(cloudKey + "ConflictBackup." + slot, json);
                store.SetString(cloudKey + "BackupIndex", ((slot + 1) % 3).ToString(CultureInfo.InvariantCulture));
            }
            store.SetString(cloudKey + "LatestLocalBranch", json); store.Save();
        }

        private void EnsureAccount()
        {
            if (backend.Session?.AccountId != account || backend.Session.GameId != 1003)
                throw new InvalidOperationException("Cloud save account changed.");
        }

        private static async Task<T> RequestAsync<T>(Func<Task<T>> request)
        {
            try { return await request(); }
            catch (Exception error) when (error is TimeoutException || error is InvalidOperationException)
            {
                // Mini-game HTTP bridges use these types; the Editor transport uses BackendException.
                // Scope this conversion to HTTP calls so storage/schema/account failures remain fatal.
                throw new BackendException(error.Message);
            }
        }

        private Snapshot Capture()
        {
            var result = new Snapshot { schema_version = 1, account_id = account,
                values = keys.Select(k => store.GetString(k) ?? string.Empty).ToArray(), counter_version = 1,
                counters = RotationChallengeCounters.Read(store, root) };
            SetCounterValues(result); return result;
        }
        private static bool IsEmpty(Snapshot snapshot) => snapshot.values.Where((v, i) => i != 2 && i != 3 && i != 4 && i != 8).All(string.IsNullOrEmpty)
            && new[] { 2, 3, 4, 8 }.All(i => RotationChallengeCounters.Number(snapshot.values[i]) == 0);
        private static string Encode(Snapshot snapshot) => JsonUtility.ToJson(snapshot);
        private static void SetCounterValues(Snapshot snapshot)
        {
            snapshot.values[4] = snapshot.counters.Main.ToString(CultureInfo.InvariantCulture);
            snapshot.values[8] = snapshot.counters.Tutorial.ToString(CultureInfo.InvariantCulture);
        }
        private static bool IsInitialPlaceholder(string json) => json != null
            && Regex.IsMatch(json, "\\A\\s*\\{\\s*\"schema_version\"\\s*:\\s*0\\s*\\}\\s*\\z");

        private Snapshot Decode(string json)
        {
            Snapshot snapshot;
            if (string.IsNullOrWhiteSpace(json) || json.Trim() == "{}")
                snapshot = new Snapshot { schema_version = 1, account_id = account, values = keys.Select(k => string.Empty).ToArray() };
            else snapshot = JsonUtility.FromJson<Snapshot>(json);
            if (snapshot == null || snapshot.schema_version != 1 || snapshot.account_id != account
                || snapshot.values == null || snapshot.values.Length != keys.Length || snapshot.counter_version < 0 || snapshot.counter_version > 1)
                throw new InvalidOperationException("Unknown cloud save schema or account; remote data retained.");
            for (int i = 0; i < snapshot.values.Length; i++) snapshot.values[i] = snapshot.values[i] ?? string.Empty;
            foreach (int i in new[] { 2, 3, 4, 8 }) RotationChallengeCounters.Number(snapshot.values[i]);
            if (snapshot.counter_version == 0)
                snapshot.counters = RotationChallengeCounters.Legacy(snapshot.values[4], snapshot.values[8]);
            if (snapshot.counters == null) throw new FormatException("Missing cloud challenge counters.");
            snapshot.counters.Validate();
            if (snapshot.counters.Main != RotationChallengeCounters.Number(snapshot.values[4])
                || snapshot.counters.Tutorial != RotationChallengeCounters.Number(snapshot.values[8]))
                throw new FormatException("Cloud challenge counters do not match their totals.");
            snapshot.counter_version = 1; SetCounterValues(snapshot);
            return snapshot;
        }

        private void RecoverRestore()
        {
            string raw = store.GetString(restoreKey);
            if (string.IsNullOrEmpty(raw)) return;
            var journal = JsonUtility.FromJson<RestoreJournal>(raw);
            // Compatibility with the old journal, which stored just a snapshot.
            if (journal?.target == null || journal.target.schema_version == 0) Restore(Decode(raw), true);
            else
            {
                var target = Decode(Encode(journal.target));
                // Live metadata restoration can fail while gameplay continues. Preserve challenges
                // and records written since that attempt instead of replaying an older aggregate.
                if (!journal.includeRuns) target = Merge(Capture(), target, null, 0, out _);
                Restore(target, journal.includeRuns);
            }
        }

        private void Restore(Snapshot snapshot, bool includeRuns)
        {
            EnsureAccount();
            store.SetString(restoreKey, JsonUtility.ToJson(new RestoreJournal { target = snapshot, includeRuns = includeRuns }));
            store.Save();
            for (int i = 0; i < keys.Length; i++)
                if (includeRuns || i != 0 && i != 1 && i != 6 && i != 7 && i != 9)
                    store.SetString(keys[i], snapshot.values[i]);
            RotationChallengeCounters.WriteFields(store, root, snapshot.counters);
            store.Save();
            store.SetString(restoreKey, string.Empty); store.Save();
        }
    }
}
