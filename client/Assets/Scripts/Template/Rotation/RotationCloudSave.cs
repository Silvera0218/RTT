using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Backend;
using MiniGameKit.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Rotation.Battle;
using UnityEngine;

namespace Rotation
{
    /// <summary>Account-scoped three-way sync. Discarded branches are backed up before replacement.</summary>
    public sealed class RotationCloudSave
    {
        private const int SchemaVersion = 4;
        [Serializable] private sealed class SchemaHeader { public int schema_version; }
        // Named business sections on the wire; local PlayerPrefs strings never enter this DTO.
        [Serializable] private sealed class Payload
        {
            public int schema_version;
            public string account_id;
            public RotationBattleSaveService.CloudSlot[] battle;
            public RotationBattleSaveService.CloudSlot[] tutorial;
            public Progress progress;
            public Profile profile;
            public RotationChallengeCounters counters;
        }
        [Serializable] private sealed class Progress
        {
            public int best_score, best_level, total_challenges, tutorial_challenges;
            public bool tutorial_completed;
        }
        [Serializable] private sealed class Profile
        {
            public bool present;
            public string nickName, avatarUrl;
        }
        [Serializable] private sealed class LocalProfile
        {
            public string nickName, avatarUrl;
        }
        [Serializable] private sealed class Snapshot
        {
            public int schema_version;
            public string account_id;
            public string legacy_payload;
            public string level_config_archive;
            public string[] values;
            public RotationChallengeCounters counters;
            [NonSerialized] public bool requiresMigration;
            [NonSerialized] public bool requiresArchiveRewrite;
            [NonSerialized] public bool discardedSlots;
        }
        [Serializable] private sealed class RestoreJournal
        {
            public Snapshot target;
            public bool includeRuns;
        }
        // These private snapshots are not mutated during reconciliation. Cache encodings only
        // within that synchronous operation; never reuse captured progress after an HTTP await.
        private sealed class SnapshotEncodings
        {
            private sealed class Entry
            {
                internal JObject data;
                internal string full, checkpoint;
            }
            private readonly Dictionary<Snapshot, Entry> entries = new Dictionary<Snapshot, Entry>();
            internal string Get(Snapshot snapshot, bool includeArchive = true)
            {
                if (!entries.TryGetValue(snapshot, out Entry entry))
                {
                    entry = new Entry { data = EncodeObject(snapshot, false) };
                    entries.Add(snapshot, entry);
                }
                if (!includeArchive)
                    return entry.checkpoint ?? (entry.checkpoint = entry.data.ToString(Formatting.None));
                if (entry.full != null) return entry.full;
                try
                {
                    AppendArchive(entry.data, snapshot);
                    return entry.full = entry.data.ToString(Formatting.None);
                }
                finally { entry.data.Remove("level_config_archive"); }
            }
        }
        [Serializable] private sealed class Backup
        {
            public string kind;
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
        private bool ready, refresh, forceWrite, flushRequested, archiveAvailable, retentionCompacted;
        private string repairedCloudSource;
        private string diagnosticStage;
        private Task flushing = Task.CompletedTask;
        private string[] legacyKeys;
        private Func<RotationBattleSaveService.CloudSlot[], bool, RotationBattleSaveService.CloudSlot[]> migrate;
        internal void ConfigureMigration(Func<RotationBattleSaveService.CloudSlot[], bool, RotationBattleSaveService.CloudSlot[]> converter)
        { migrate = converter ?? throw new ArgumentNullException(nameof(converter)); }

        public RotationCloudSave(IBackendClient backend, IStringStore store, Action<string> log)
        { this.backend = backend; this.store = store; this.log = log; }

        public async Task InitializeAsync(string accountId, string savePrefix, string profileKey, CancellationToken ct)
        {
            diagnosticStage = "wait-previous-upload";
            try { await InitializeCoreAsync(accountId, savePrefix, profileKey, ct); }
            catch (OperationCanceledException) { throw; }
            catch (Exception error)
            {
                LogInitializationFailure(savePrefix, error);
                throw;
            }
        }

        private void LogInitializationFailure(string savePrefix, Exception error)
        {
            try
            {
                string cloudPrefix = savePrefix + ".Rotation.Cloud.v2.";
                string battlePrefix = RotationChallengeCounters.Root(savePrefix);
                int Length(string key) => store.GetString(key)?.Length ?? 0;
                string confirmed = store.GetString(cloudPrefix + "ConfirmedDataVersion");
                string confirmedLabel = string.IsNullOrEmpty(confirmed) ? "missing"
                    : int.TryParse(confirmed, NumberStyles.None, CultureInfo.InvariantCulture, out int known) && known >= 0
                        ? known.ToString(CultureInfo.InvariantCulture) : "invalid";
                log("cloud initialization failed stage=" + diagnosticStage + " error_type=" + error.GetType().Name
                    + " acknowledged_chars=" + Length(cloudPrefix + "Acknowledged")
                    + " pending_chars=" + Length(cloudPrefix + "PendingUpload")
                    + " restoring_chars=" + Length(cloudPrefix + "Restoring")
                    + " archive_chars=" + Length(cloudPrefix + "LevelConfig20261118.Source")
                    + " battle_slot_chars=" + Length(battlePrefix + "TargetsV2.0") + "," + Length(battlePrefix + "TargetsV2.1")
                    + " tutorial_slot_chars=" + Length(battlePrefix + "TutorialV1.0") + "," + Length(battlePrefix + "TutorialV1.1")
                    + " local_confirmed_version=" + confirmedLabel
                    + " (local snapshots are not the server's raw game_data)");
            }
            catch (Exception) { /* Storage/log failures must not hide the original error. */ }
        }

        private async Task InitializeCoreAsync(string accountId, string savePrefix, string profileKey, CancellationToken ct)
        {
            ready = false;
            await flushing;
            ct.ThrowIfCancellationRequested();
            remote = null; // Never recover a new account from the previous account's validated snapshot.
            archiveAvailable = true;
            retentionCompacted = false; repairedCloudSource = null;
            account = accountId;
            root = RotationChallengeCounters.Root(savePrefix);
            cloudKey = savePrefix + ".Rotation.Cloud.v2.";
            keys = Suffixes.Select(s => root + s).Concat(new[] { profileKey }).ToArray();
            // Keep recovery-key identity: v2 acknowledgements, pending uploads and journals are still meaningful.
            legacyKeys = (string[])keys.Clone();
            keys[0] = root + "TargetsV2.0"; keys[1] = root + "TargetsV2.1";
            checkpointKey = cloudKey + "Acknowledged";
            restoreKey = cloudKey + "Restoring";
            EnsureAccount();
            diagnosticStage = "local-version";
            string confirmedVersion = store.GetString(cloudKey + "ConfirmedDataVersion");
            version = -1;
            if (!string.IsNullOrEmpty(confirmedVersion)
                && (!int.TryParse(confirmedVersion, NumberStyles.None, CultureInfo.InvariantCulture, out version) || version < 0))
                throw new InvalidOperationException("本地云档版本记录异常，已保留进度；请检查存档后重试。");
            diagnosticStage = "local-recovery";
            RotationChallengeCounters.Recover(store, root);
            RecoverRestore();
            diagnosticStage = "local-baseline-migration";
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
            CompactRetainedBackups();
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
                try { await SyncAsync(CancellationToken.None, initializing: false); CompactRetainedBackups(); }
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
            diagnosticStage = "remote-request";
            PlayerData value = await RequestAsync(() => backend.GetDataAsync(ct));
            ct.ThrowIfCancellationRequested(); EnsureAccount();
            diagnosticStage = "remote-version";
            if (value == null || value.DataVersion < 0) throw new InvalidOperationException("Invalid cloud save response.");
            if (value.DataVersion < version)
                throw new InvalidOperationException("云端存档版本发生倒退，已保留本地进度；请恢复正确云档后重试。");
            bool placeholder = value.DataVersion == 0 && IsInitialPlaceholder(value.GameDataJson);
            string json = placeholder ? "{}" : value.GameDataJson;
            int incomingSchema = string.IsNullOrWhiteSpace(json) ? 0 : JsonUtility.FromJson<SchemaHeader>(json)?.schema_version ?? 0;
            if (incomingSchema == 2 && store.GetString(cloudKey + "ConfirmedSchema3") == "done")
                throw new InvalidOperationException("云端存档格式发生降级，已保留本地进度；请恢复新版云档后重试。");
            if (incomingSchema >= 2 && incomingSchema < SchemaVersion && store.GetString(cloudKey + "ConfirmedSchema4") == "done")
                throw new InvalidOperationException("云端存档格式发生降级，已保留本地进度；请恢复对象格式云档后重试。");
            diagnosticStage = "remote-decode-migration";
            var parsed = Decode(json); // Validate account/schema before writing any account-scoped archive.
            diagnosticStage = "remote-branch-protection";
            if (baseline != null)
            {
                // There is no automatic run-deletion operation in the save protocol.
                // An empty branch cannot replace a previously confirmed formal/tutorial run.
                foreach (int start in new[] { 0, 6 })
                    if ((!string.IsNullOrEmpty(baseline.values[start]) || !string.IsNullOrEmpty(baseline.values[start + 1]))
                        && string.IsNullOrEmpty(parsed.values[start]) && string.IsNullOrEmpty(parsed.values[start + 1]))
                        throw new InvalidOperationException("云端已确认的战斗存档异常缺失，已保留本地进度；请检查云档后重试。");
                if (!IsEmpty(baseline) && IsEmpty(parsed))
                    throw new InvalidOperationException("云端存档异常变空，已保留本地进度；请检查云档后重试。");
            }
            diagnosticStage = "remote-checkpoint";
            ConfirmDataVersion(value.DataVersion);
            if (parsed.discardedSlots && archiveAvailable)
            {
                repairedCloudSource = json;
                SaveRecoveryBackup(new Backup { kind = "repaired-cloud", remote = json, data_version = value.DataVersion });
                archiveAvailable = false;
            }
            if (incomingSchema == SchemaVersion) ConfirmObjectSchema();
            else if (incomingSchema == 3 && store.GetString(cloudKey + "ConfirmedSchema3") != "done")
            { store.SetString(cloudKey + "ConfirmedSchema3", "done"); store.Save(); }
            forceWrite = placeholder || string.IsNullOrWhiteSpace(json) || json.Trim() == "{}"
                || incomingSchema != SchemaVersion || parsed.requiresMigration || parsed.requiresArchiveRewrite;
            remote = parsed; refresh = false;
            string pending = store.GetString(cloudKey + "PendingUpload");
            if (!string.IsNullOrEmpty(pending) && SameSnapshot(Decode(pending), remote))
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
            if (!initializing) { archiveAvailable = true; repairedCloudSource = null; RecoverRestore(); }
            for (int attempt = 0; attempt < MaximumAttempts; attempt++)
            {
                if (refresh) await ReadRemoteAsync(ct);
                EnsureAccount(); ct.ThrowIfCancellationRequested();
                diagnosticStage = "local-reconcile";
                Snapshot sent;
                string json;
                {
                    var encodings = new SnapshotEncodings();
                    sent = Reconcile(initializing, encodings);
                    json = encodings.Get(sent);
                    if (!forceWrite && json == encodings.Get(remote)) return;
                }
                // A transport error may mean the write succeeded but its reply was lost.
                // Always read again on the next checkpoint; counter components deduplicate it.
                store.SetString(cloudKey + "PendingUpload", json); store.Save();
                refresh = true;
                diagnosticStage = "remote-upload";
                DataSetResult result = await RequestAsync(() => backend.SetDataAsync(json, version, ct: ct));
                ct.ThrowIfCancellationRequested(); EnsureAccount();
                if (result != null && result.Ok)
                {
                    diagnosticStage = "upload-checkpoint";
                    if (result.DataVersion < version) throw new InvalidOperationException("Cloud save version moved backwards.");
                    ConfirmDataVersion(result.DataVersion);
                    remote = sent; forceWrite = refresh = false;
                    ConfirmObjectSchema();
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

        private Snapshot Reconcile(bool initializing, SnapshotEncodings encodings = null)
        {
            encodings = encodings ?? new SnapshotEncodings();
            var local = Capture();
            var merged = Merge(local, remote, baseline, deferredRuns, out int cloudBranches);
            if (archiveAvailable && HasRunConflict(local, remote, baseline)
                && (initializing || (cloudBranches & ~deferredRuns) != 0))
            {
                SaveRecoveryBackup(new Backup { kind = "conflict", local = encodings.Get(local, false), remote = encodings.Get(remote, false), data_version = version });
                archiveAvailable = false;
            }
            if (initializing)
            {
                if (local.requiresMigration || encodings.Get(local) != encodings.Get(merged)
                    || store.GetString(cloudKey + "TargetsV2Committed") != "done") Restore(merged, true);
                SetDeferredRuns(0);
            }
            else
            {
                // The live simulation owns its board. Keep saving that branch locally and
                // backing it up, but never let it overwrite the chosen cloud run on a later tick.
                SetDeferredRuns(deferredRuns | cloudBranches);
                ApplyLiveMetadata(merged);
            }
            Acknowledge(remote, encodings.Get(remote, false));
            return merged;
        }

        private Snapshot Merge(Snapshot local, Snapshot server, Snapshot previous, int pinned, out int cloudBranches)
        {
            var result = new Snapshot { schema_version = SchemaVersion, account_id = account,
                values = (string[])local.values.Clone() };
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
            // Carry the original source of the selected run, rather than attaching another
            // device's old save to the migrated local run. Discarded branches remain in backups.
            result.level_config_archive = (chosen & 1) != 0 ? server.level_config_archive : local.level_config_archive;
            if (string.IsNullOrEmpty(result.level_config_archive))
                result.level_config_archive = !string.IsNullOrEmpty(server.level_config_archive)
                    ? server.level_config_archive : local.level_config_archive;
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

        private void ConfirmDataVersion(int value)
        {
            // Account-scoped scalar only; never add it to game_data or reset it on login.
            string key = cloudKey + "ConfirmedDataVersion";
            string encoded = value.ToString(CultureInfo.InvariantCulture);
            if (store.GetString(key) != encoded) { store.SetString(key, encoded); store.Save(); }
            version = value;
        }

        private void Acknowledge(Snapshot value, string encoded = null)
        {
            string json = encoded ?? Encode(value, false); // Checkpoints omit migration archives.
            if (store.GetString(checkpointKey) != json) { store.SetString(checkpointKey, json); store.Save(); }
            baseline = value;
        }

        private static bool HasRunConflict(Snapshot local, Snapshot server, Snapshot previous)
        {
            foreach (int start in new[] { 0, 6 })
            {
                bool Same(Snapshot a, Snapshot b) => b != null && a.values[start] == b.values[start] && a.values[start + 1] == b.values[start + 1];
                bool Empty(Snapshot s) => string.IsNullOrEmpty(s.values[start]) && string.IsNullOrEmpty(s.values[start + 1]);
                if (!Empty(local) && !Empty(server) && !Same(local, server) && !Same(local, previous) && !Same(server, previous)) return true;
            }
            return false;
        }
        private void SaveRecoveryBackup(Backup backup)
        {
            string json = JsonUtility.ToJson(backup);
            string key = cloudKey + "RecoveryBackup";
            if (store.GetString(key) == json) return;
            store.SetString(key, json); store.Save();
            if (store.GetString(key) != json) throw new IOException("恢复备份回读失败，保留原存档。");
        }
        private void CompactRetainedBackups()
        {
            // Retire diagnostic copies only after confirmed sync and completed local recovery.
            // Maintenance failure must not block an otherwise playable account.
            try
            {
                EnsureAccount();
                if (retentionCompacted || refresh || forceWrite || remote == null || deferredRuns != 0
                    || !string.IsNullOrEmpty(store.GetString(cloudKey + "PendingUpload"))
                    || !string.IsNullOrEmpty(store.GetString(restoreKey))
                    || store.GetString(cloudKey + "TargetsV2Committed") != "done") return;
                string archive = remote.level_config_archive ?? string.Empty;
                string sourceKey = cloudKey + "LevelConfig20261118.Source";
                if (!string.IsNullOrEmpty(archive) && store.GetString(sourceKey) != archive)
                { store.SetString(sourceKey, archive); store.Save(); }
                if (!string.IsNullOrEmpty(archive) && store.GetString(sourceKey) != archive) return;
                if (string.IsNullOrEmpty(store.GetString(cloudKey + "RecoveryBackup")))
                {
                    int newest = (RotationChallengeCounters.Number(store.GetString(cloudKey + "BackupIndex")) + 2) % 3;
                    string previous = store.GetString(cloudKey + "ConflictBackup." + newest);
                    if (string.IsNullOrEmpty(previous)) previous = store.GetString(cloudKey + "LatestLocalBranch");
                    if (!string.IsNullOrEmpty(previous))
                    {
                        store.SetString(cloudKey + "RecoveryBackup", previous); store.Save();
                        if (store.GetString(cloudKey + "RecoveryBackup") != previous) return;
                    }
                }
                bool changed = false;
                void Clear(string key)
                {
                    if (string.IsNullOrEmpty(store.GetString(key))) return;
                    store.SetString(key, string.Empty); changed = true;
                }
                Clear(legacyKeys[0]); Clear(legacyKeys[1]);
                foreach (string suffix in new[] { "LegacySchema2", "LegacyLocalSchema2", "LevelConfig20261118.LocalSource",
                    "LevelConfig20261118.RemoteSource", "LatestLocalBranch", "BackupIndex", "ConflictBackup.0", "ConflictBackup.1", "ConflictBackup.2" })
                    Clear(cloudKey + suffix);
                foreach (int index in new[] { 0, 1, 6, 7, 9 }) Clear(cloudKey + "InvalidLocalValue." + index);
                foreach (int index in new[] { 0, 1, 6, 7 }) Clear(cloudKey + "InvalidLocalRun." + index);
                if (changed) store.Save();
                retentionCompacted = true;
            }
            catch (Exception error) { log("backup cleanup deferred: " + error.Message); }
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
            var result = new Snapshot { schema_version = SchemaVersion, account_id = account,
                values = keys.Select(k => store.GetString(k) ?? string.Empty).ToArray(),
                counters = RotationChallengeCounters.Read(store, root),
                level_config_archive = store.GetString(cloudKey + "LevelConfig20261118.Source") };
            if (string.IsNullOrEmpty(result.level_config_archive))
                foreach (string suffix in new[] { "LevelConfig20261118.LocalSource", "LevelConfig20261118.RemoteSource", "LegacySchema2", "LegacyLocalSchema2" })
                {
                    string historicalSource = store.GetString(cloudKey + suffix);
                    if (string.IsNullOrEmpty(historicalSource)) continue;
                    result.level_config_archive = historicalSource; break;
                }
            if (string.IsNullOrEmpty(result.values[0]) && string.IsNullOrEmpty(result.values[1])
                && store.GetString(cloudKey + "TargetsV2Committed") != "done")
            { result.values[0] = store.GetString(legacyKeys[0]); result.values[1] = store.GetString(legacyKeys[1]); }
            bool hadBattle = !string.IsNullOrEmpty(result.values[0]) || !string.IsNullOrEmpty(result.values[1]);
            bool hadTutorial = !string.IsNullOrEmpty(result.values[6]) || !string.IsNullOrEmpty(result.values[7]);
            var originalValues = (string[])result.values.Clone();
            bool corruptionBackedUp = false;
            void BackupCorruption()
            {
                if (corruptionBackedUp) return;
                SaveRecoveryBackup(new Backup { kind = "corrupt-local", data_version = version, remote = repairedCloudSource,
                    local = JsonUtility.ToJson(new Snapshot { schema_version = SchemaVersion, account_id = account,
                        values = originalValues, counters = result.counters }) });
                corruptionBackedUp = true; archiveAvailable = false;
            }
            foreach (int i in new[] { 0, 1, 6, 7, 9 })
            {
                try
                {
                    if (i != 9) RotationBattleSaveService.ToCloudSlot(result.values[i], i == 1 || i == 7 ? 1 : 0);
                    else if (!string.IsNullOrEmpty(result.values[i])) JsonUtility.FromJson<LocalProfile>(result.values[i]);
                }
                catch (Exception error) when (error is FormatException || error is ArgumentException)
                {
                    // Preserve the local reader's healthy-slot fallback. A damaged slot must not
                    // prevent login or be uploaded as valid state with a newly generated checksum.
                    BackupCorruption();
                    log("invalid local save value backed up; omitted from cloud index=" + i);
                    result.values[i] = string.Empty;
                }
            }
            bool recoveredLocal = false;
            void ValidateLocalRun(int start, bool hadRun)
            {
                if (!hadRun) return;
                try
                {
                    var slots = Enumerable.Range(0, 2).Select(i => RotationBattleSaveService.ToCloudSlot(result.values[start + i], i))
                        .Where(slot => slot != null).ToArray();
                    if (slots.Length == 0) throw new FormatException("本地存档没有有效槽位。");
                    if (migrate == null) throw new InvalidOperationException("存档迁移配置尚未准备好。");
                    migrate(slots, start == 6);
                }
                catch (FormatException)
                {
                    // Only proven corruption may fall back to an already validated cloud run.
                    // Unknown configs/future versions throw InvalidOperationException and stay protected.
                    if (remote == null || string.IsNullOrEmpty(remote.values[start]) && string.IsNullOrEmpty(remote.values[start + 1]))
                        throw;
                    BackupCorruption();
                    for (int i = start; i < start + 2; i++)
                    {
                        result.values[i] = remote.values[i];
                    }
                    recoveredLocal = true;
                    if (start == 0)
                        result.level_config_archive = remote.level_config_archive;
                    log("invalid local run backed up; recovering validated cloud run index=" + start);
                }
            }
            if (hadBattle && string.IsNullOrEmpty(result.values[0]) && string.IsNullOrEmpty(result.values[1]))
                ValidateLocalRun(0, true);
            if (hadTutorial && string.IsNullOrEmpty(result.values[6]) && string.IsNullOrEmpty(result.values[7]))
                ValidateLocalRun(6, true);
            SetCounterValues(result);
            // Compare canonical local representations after object transport, so JSON formatting
            // and Unity's inline-null representation cannot create false concurrent edits.
            string source = Encode(result);
            Snapshot normalized;
            try { normalized = Decode(source); }
            catch (FormatException)
            {
                // The normal path validates once. Inspect individual runs only after actual corruption.
                ValidateLocalRun(0, hadBattle); ValidateLocalRun(6, hadTutorial);
                source = Encode(result); normalized = Decode(source);
            }
            if (normalized.discardedSlots) BackupCorruption();
            normalized.requiresMigration |= recoveredLocal
                || (normalized.level_config_archive ?? string.Empty) != (store.GetString(cloudKey + "LevelConfig20261118.Source") ?? string.Empty);
            return normalized;
        }
        private static bool SameSnapshot(Snapshot a, Snapshot b)
            => a.account_id == b.account_id && a.values.SequenceEqual(b.values)
                && JsonUtility.ToJson(a.counters) == JsonUtility.ToJson(b.counters);

        private static bool IsEmpty(Snapshot snapshot) => snapshot.values.Where((v, i) => i != 2 && i != 3 && i != 4 && i != 8).All(string.IsNullOrEmpty)
            && new[] { 2, 3, 4, 8 }.All(i => RotationChallengeCounters.Number(snapshot.values[i]) == 0);
        private static string Encode(Snapshot snapshot, bool includeArchive = true)
            => EncodeObject(snapshot, includeArchive).ToString(Formatting.None);

        private static JObject EncodeObject(Snapshot snapshot, bool includeArchive)
        {
            RotationBattleSaveService.CloudSlot[] Slots(int start) => Enumerable.Range(0, 2)
                .Select(i => RotationBattleSaveService.ToCloudSlot(snapshot.values[start + i], i))
                .Where(slot => slot != null).ToArray();
            var profile = string.IsNullOrEmpty(snapshot.values[9]) ? null
                : JsonUtility.FromJson<LocalProfile>(snapshot.values[9]);
            var data = BackendJson.ParseObject(JsonUtility.ToJson(new Payload
            {
                schema_version = SchemaVersion, account_id = snapshot.account_id,
                battle = Slots(0), tutorial = Slots(6), counters = snapshot.counters,
                progress = new Progress
                {
                    best_score = RotationChallengeCounters.Number(snapshot.values[2]),
                    best_level = RotationChallengeCounters.Number(snapshot.values[3]),
                    total_challenges = snapshot.counters.Main, tutorial_challenges = snapshot.counters.Tutorial,
                    tutorial_completed = snapshot.values[5] == "done"
                },
                profile = new Profile { present = profile != null,
                    nickName = profile?.nickName ?? string.Empty, avatarUrl = profile?.avatarUrl ?? string.Empty }
            }));
            if (includeArchive) AppendArchive(data, snapshot);
            return data;
        }

        private static void AppendArchive(JObject data, Snapshot snapshot)
        {
            string archive = !string.IsNullOrEmpty(snapshot.level_config_archive) ? snapshot.level_config_archive : snapshot.legacy_payload;
            if (!string.IsNullOrEmpty(archive))
                data["level_config_archive"] = NormalizeWireObject(BackendJson.ParseObject(archive), snapshot.account_id, 1);
        }

        private void ConfirmObjectSchema()
        {
            if (store.GetString(cloudKey + "ConfirmedSchema4") == "done") return;
            store.SetString(cloudKey + "ConfirmedSchema3", "done");
            store.SetString(cloudKey + "ConfirmedSchema4", "done");
            store.Save();
        }

        // Only registered historical schemas may decode an archive string. Keep its business
        // fields unchanged; active run migration still belongs to the existing slot converter.
        private static JObject NormalizeWireObject(JObject data, string expectedAccount, int depth = 0)
        {
            if (depth > 8) throw new FormatException("Cloud archive nesting exceeds the supported limit; original retained.");
            var schemaToken = data["schema_version"];
            if (schemaToken?.Type != JTokenType.Integer || !int.TryParse(schemaToken.ToString(), out int schema)
                || schema < 2 || schema > SchemaVersion)
                throw new InvalidOperationException("存档版本不受支持，请更新客户端或恢复已登记版本；原数据保留。");
            if (data["account_id"]?.Type != JTokenType.String || (string)data["account_id"] != expectedAccount)
                throw new InvalidOperationException("Cloud save account mismatch; original data retained.");
            foreach (string section in new[] { "progress", "profile", "counters" })
                if (!(data[section] is JObject)) throw new FormatException("Missing cloud save object section: " + section);
            foreach (string section in new[] { "battle", "tutorial" })
            {
                if (!(data[section] is JArray slots)) throw new FormatException("Missing cloud save array section: " + section);
                foreach (var slot in slots)
                    if (slot.Type != JTokenType.Null && (!(slot is JObject)
                        || slot["state"] != null && slot["state"].Type != JTokenType.Null && !(slot["state"] is JObject)))
                        throw new FormatException("Cloud battle state must be a JSON object.");
            }
            JObject Archive(JToken token)
            {
                if (token == null || token.Type == JTokenType.Null) return null;
                if (token.Type == JTokenType.String && schema < SchemaVersion)
                {
                    string text = (string)token;
                    if (string.IsNullOrEmpty(text)) return null;
                    token = BackendJson.ParseObject(text);
                }
                if (!(token is JObject archive)) throw new FormatException("Cloud archive must be a JSON object.");
                return NormalizeWireObject(archive, expectedAccount, depth + 1);
            }
            var current = Archive(data["level_config_archive"]);
            var legacy = Archive(data["legacy_payload"]);
            data.Remove("legacy_payload");
            if (current != null || legacy != null) data["level_config_archive"] = current ?? legacy;
            else data.Remove("level_config_archive");
            return data;
        }
        private static void SetCounterValues(Snapshot snapshot)
        {
            snapshot.values[4] = snapshot.counters.Main.ToString(CultureInfo.InvariantCulture);
            snapshot.values[8] = snapshot.counters.Tutorial.ToString(CultureInfo.InvariantCulture);
        }
        private static bool IsInitialPlaceholder(string json) => json != null
            && Regex.IsMatch(json, "\\A\\s*\\{\\s*\"schema_version\"\\s*:\\s*0\\s*\\}\\s*\\z");

        private Snapshot Decode(string json)
        {
            var snapshot = new Snapshot { schema_version = SchemaVersion, account_id = account,
                values = keys.Select(k => string.Empty).ToArray() };
            if (string.IsNullOrWhiteSpace(json) || json.Trim() == "{}")
            {
                snapshot.counters = RotationChallengeCounters.Legacy("0", "0");
                snapshot.values[2] = snapshot.values[3] = "0";
                SetCounterValues(snapshot); return snapshot;
            }
            var data = BackendJson.ParseObject(json);
            snapshot.requiresArchiveRewrite = data["legacy_payload"] != null;
            data = NormalizeWireObject(data, account);
            var payload = JsonUtility.FromJson<Payload>(data.ToString(Formatting.None));
            snapshot.level_config_archive = data["level_config_archive"]?.ToString(Formatting.None);
            if (payload.account_id != account)
                throw new InvalidOperationException("Cloud save account mismatch; remote data retained.");
            if (payload.battle == null || payload.tutorial == null || payload.progress == null
                || payload.profile == null || payload.counters == null)
                throw new FormatException("Missing cloud save sections.");
            bool migratedRun = false;
            void Slots(RotationBattleSaveService.CloudSlot[] slots, int start)
            {
                if (migrate == null) throw new InvalidOperationException("存档迁移配置尚未准备好。");
                var original = slots;
                slots = migrate(slots, start == 6);
                bool converted = slots.Any(slot => !original.Any(old => old != null && old.slot == slot.slot
                    && old.configHash == slot.configHash && old.state?.version == slot.state.version));
                migratedRun |= converted;
                snapshot.discardedSlots |= slots.Length < original.Length;
                snapshot.requiresMigration |= original.Length != slots.Length || converted;
                if (slots.Length > 2) throw new FormatException("Too many cloud battle slots.");
                foreach (var slot in slots)
                {
                    string raw = RotationBattleSaveService.FromCloudSlot(slot);
                    if (!string.IsNullOrEmpty(snapshot.values[start + slot.slot]))
                        throw new FormatException("Duplicate cloud battle slot.");
                    snapshot.values[start + slot.slot] = raw;
                }
            }
            Slots(payload.battle, 0); Slots(payload.tutorial, 6);
            var progress = payload.progress;
            if (progress.best_score < 0 || progress.best_level < 0 || progress.total_challenges < 0 || progress.tutorial_challenges < 0)
                throw new FormatException("Invalid cloud progress.");
            snapshot.values[2] = progress.best_score.ToString(CultureInfo.InvariantCulture);
            snapshot.values[3] = progress.best_level.ToString(CultureInfo.InvariantCulture);
            foreach (int index in new[] { 0, 1 })
            {
                var slot = RotationBattleSaveService.ToCloudSlot(snapshot.values[index], index);
                if (slot != null)
                    snapshot.values[3] = Math.Max(RotationChallengeCounters.Number(snapshot.values[3]),
                        checked(slot.state.levelIndex + 1)).ToString(CultureInfo.InvariantCulture);
            }
            snapshot.values[5] = progress.tutorial_completed ? "done" : string.Empty;
            if (payload.profile.present)
                snapshot.values[9] = JsonUtility.ToJson(new LocalProfile
                { nickName = payload.profile.nickName ?? string.Empty, avatarUrl = payload.profile.avatarUrl ?? string.Empty });
            snapshot.counters = payload.counters;
            snapshot.counters.Validate();
            if (snapshot.counters.Main != progress.total_challenges || snapshot.counters.Tutorial != progress.tutorial_challenges)
                throw new FormatException("Cloud challenge counters do not match their totals.");
            SetCounterValues(snapshot);
            if (migratedRun || payload.schema_version == 2)
            {
                // Keep the latest source, not an expanding chain of migration histories.
                data.Remove("level_config_archive");
                snapshot.level_config_archive = data.ToString(Formatting.None);
            }
            return snapshot;
        }

        private void RecoverRestore()
        {
            string raw = store.GetString(restoreKey);
            if (string.IsNullOrEmpty(raw)) return;
            var journal = JsonUtility.FromJson<RestoreJournal>(raw);
            if (journal?.target == null || (journal.target.schema_version < 2 || journal.target.schema_version > SchemaVersion)
                || journal.target.account_id != account)
                throw new FormatException("Invalid cloud restore journal.");
            // Old journals use the same fixed positional layout. Encode then migrate all sections together.
            var target = Decode(Encode(journal.target));
            // Live metadata restoration can fail while gameplay continues. Preserve challenges
            // and records written since that attempt instead of replaying an older aggregate.
            if (!journal.includeRuns) target = Merge(Capture(), target, null, 0, out _);
            Restore(target, journal.includeRuns);
        }

        private void Restore(Snapshot snapshot, bool includeRuns)
        {
            EnsureAccount();
            store.SetString(restoreKey, JsonUtility.ToJson(new RestoreJournal { target = snapshot, includeRuns = includeRuns }));
            store.Save();
            for (int i = 0; i < keys.Length; i++)
                if (includeRuns || i != 0 && i != 1 && i != 6 && i != 7 && i != 9)
                    store.SetString(keys[i], snapshot.values[i]);
            if (includeRuns)
            {
                if (!string.IsNullOrEmpty(snapshot.level_config_archive))
                    store.SetString(cloudKey + "LevelConfig20261118.Source", snapshot.level_config_archive);
                store.SetString(cloudKey + "TargetsV2Committed", "done");
            }
            RotationChallengeCounters.WriteFields(store, root, snapshot.counters);
            store.Save();
            for (int i = 0; i < keys.Length; i++)
                if ((includeRuns || i != 0 && i != 1 && i != 6 && i != 7 && i != 9)
                    && store.GetString(keys[i]) != snapshot.values[i]) throw new IOException("存档回读校验失败，保留恢复日志。");
            store.SetString(restoreKey, string.Empty); store.Save();
        }
    }
}
