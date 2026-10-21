using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace MiniGameKit.Editor.YooAsset.Publish
{
    public sealed class YooAssetPublishService
    {
        public const string VersionPointerObjectKey = "DefaultPackage.version";
        private static readonly string[] ExplicitlyExcludedNames =
        {
            ".report",
            ".diff.json",
            "buildlogtep.json",
            "link.xml",
            "README",
            ".tmp",
            ".temp",
        };

        public string ClientVersion => clientVersion;
        public string PointerKey => pointerKey;

        public static bool IsVersionPointerObjectKey(string key)
        {
            return key != null && key.IndexOf('/') < 0 && key.EndsWith(".version", StringComparison.Ordinal);
        }

        private readonly string clientVersion;
        private readonly string pointerKey;
        private readonly string configurationIdentity;
        private readonly IRemoteObjectStore objectStore;
        private readonly IPublishVerificationReader verificationReader;
        private readonly MiniGameKitYooAssetPublishSettings settings;
        private readonly object stateGate = new object();
        private YooAssetPublishState state = YooAssetPublishState.Idle;

        public YooAssetPublishService(
            IRemoteObjectStore objectStore,
            MiniGameKitYooAssetPublishSettings settings,
            IPublishVerificationReader verificationReader = null,
            string clientVersion = null)
        {
            this.objectStore = objectStore ?? throw new ArgumentNullException(nameof(objectStore));
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
            this.verificationReader = verificationReader ?? new ObjectStoreVerificationReader(objectStore);
            this.clientVersion = (clientVersion ?? string.Empty).Trim();
            pointerKey = this.clientVersion.Length == 0 ? VersionPointerObjectKey
                : settings.PackageName + "." + this.clientVersion + ".version";
            if (pointerKey.IndexOfAny(new[] { '/', '\\', '\r', '\n' }) >= 0)
                throw new ArgumentException("Invalid client version.", nameof(clientVersion));
            configurationIdentity = ConfigurationIdentity();
        }

        public YooAssetPublishState State
        {
            get { lock (stateGate) return state; }
        }

        public event Action<YooAssetPublishState> StateChanged;

        public async Task<PublishPlan> PlanAsync(YooAssetBuildCandidate candidate, CancellationToken token)
        {
            ValidateConfiguration();
            if (candidate == null)
                throw new ArgumentNullException(nameof(candidate));
            if (!Directory.Exists(candidate.OutputDirectory))
                throw new DirectoryNotFoundException(candidate.OutputDirectory);

            if (!string.IsNullOrEmpty(candidate.ClientVersion) && candidate.ClientVersion != clientVersion)
                throw new InvalidOperationException("Candidate belongs to another client version.");
            SetState(YooAssetPublishState.Planning);
            try
            {
                RemotePackageSnapshot remote = await objectStore.ListPackageAsync(token);
                string currentVersion = await ReadPointerAsync(remote, token);

                List<LocalPublishObject> upload = new List<LocalPublishObject>();
                List<LocalPublishObject> skipped = new List<LocalPublishObject>();
                List<LocalPublishObject> localObjects = await Task.Run(
                    () => EnumerateCandidateObjects(candidate).ToList(), token);
                foreach (LocalPublishObject local in localObjects)
                {
                    token.ThrowIfCancellationRequested();
                    if (!remote.Objects.TryGetValue(local.ObjectKey, out RemoteObjectInfo existing))
                    {
                        upload.Add(local);
                        continue;
                    }

                    if (local.IsBundle)
                    {
                        if (existing.Size == local.Size)
                            skipped.Add(local);
                        else
                            throw new InvalidOperationException(
                                "Hash-named bundle already exists with a different size: " + local.ObjectKey);
                        continue;
                    }

                    RemoteObjectInfo metadata = await objectStore.GetMetadataAsync(local.ObjectKey, token);
                    string remoteMd5 = NormalizeEtag(metadata?.Md5Hex ?? metadata?.ETag);
                    if (!string.Equals(remoteMd5, local.Md5Hex, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException(
                            "Versioned metadata already exists with different content; refusing overwrite: " +
                            local.ObjectKey);
                    }
                    skipped.Add(local);
                }

                PublishPlan plan = new PublishPlan
                {
                    Candidate = candidate,
                    ScopeIdentity = configurationIdentity,
                    ClientVersion = clientVersion,
                    PointerKey = pointerKey,
                    CurrentVersion = currentVersion,
                    UploadObjects = upload.ToArray(),
                    SkippedObjects = skipped.ToArray(),
                    UploadBytes = upload.Sum(item => item.Size),
                };
                SetState(YooAssetPublishState.Idle);
                return plan;
            }
            catch (OperationCanceledException)
            {
                SetState(YooAssetPublishState.Cancelled);
                throw;
            }
            catch
            {
                SetState(YooAssetPublishState.Failed);
                throw;
            }
        }

        public async Task<CandidateUploadResult> UploadCandidateAsync(
            PublishPlan plan,
            IProgress<PublishProgress> progress,
            CancellationToken token)
        {
            ValidatePlan(plan);
            if (plan == null || plan.Candidate == null)
                throw new ArgumentNullException(nameof(plan));

            SetState(YooAssetPublishState.Uploading);
            ReleaseRecord release = CreateReleaseRecord(plan);
            try
            {
                int completed = 0;
                long completedBytes = 0L;
                object progressGate = new object();
                using (SemaphoreSlim semaphore = new SemaphoreSlim(settings.Concurrency, settings.Concurrency))
                using (CancellationTokenSource failures = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    List<Task> tasks = new List<Task>();
                    foreach (LocalPublishObject item in plan.UploadObjects)
                    {
                        LocalPublishObject captured = item;
                        tasks.Add(Task.Run(async () =>
                        {
                            await semaphore.WaitAsync(failures.Token);
                            try
                            {
                                failures.Token.ThrowIfCancellationRequested();
                                await objectStore.PutFileAsync(ToUploadRequest(captured), failures.Token);
                                lock (progressGate)
                                {
                                    completed++;
                                    completedBytes += captured.Size;
                                    progress?.Report(new PublishProgress
                                    {
                                        State = YooAssetPublishState.Uploading,
                                        CurrentObject = captured.ObjectKey,
                                        CompletedObjects = completed,
                                        TotalObjects = plan.UploadObjects.Length,
                                        CompletedBytes = completedBytes,
                                        TotalBytes = plan.UploadBytes,
                                        Message = "Candidate objects",
                                    });
                                }
                            }
                            catch
                            {
                                failures.Cancel();
                                throw;
                            }
                            finally
                            {
                                semaphore.Release();
                            }
                        }, failures.Token));
                    }
                    await Task.WhenAll(tasks);
                }

                token.ThrowIfCancellationRequested();
                if (plan.UploadObjects.Length > 0)
                {
                    RemotePackageSnapshot uploadedSnapshot = await objectStore.ListPackageAsync(token);
                    VerifyUploadedObjects(
                        plan.UploadObjects,
                        uploadedSnapshot,
                        settings.MultipartThresholdBytes);
                }

                LocalPublishObject[] candidateObjects = plan.UploadObjects
                    .Concat(plan.SkippedObjects)
                    .OrderBy(item => item.ObjectKey, StringComparer.Ordinal)
                    .ToArray();
                await VerifyCandidateCdnObjectsAsync(candidateObjects, token);

                release.Status = "ReadyToPromote";
                string releaseKey = "releases/" + plan.Candidate.PackageVersion + ".json";
                await PutReleaseRecordAsync(releaseKey, release, token);
                RemotePackageSnapshot releaseSnapshot = await objectStore.ListPackageAsync(token);
                if (!releaseSnapshot.Objects.ContainsKey(releaseKey))
                    throw new InvalidOperationException("Release record verification failed: " + releaseKey);

                CandidateUploadResult result = new CandidateUploadResult
                {
                    Plan = plan,
                    Release = release,
                    ReleaseObjectKey = releaseKey,
                    Verified = true,
                };
                YooAssetReleaseHistory.Upsert(release);
                SetState(YooAssetPublishState.ReadyToPromote);
                return result;
            }
            catch (OperationCanceledException)
            {
                release.Status = "Cancelled";
                YooAssetReleaseHistory.Upsert(release);
                SetState(YooAssetPublishState.Cancelled);
                throw;
            }
            catch (Exception exception)
            {
                release.Status = "Failed";
                release.Error = exception.Message;
                YooAssetReleaseHistory.Upsert(release);
                SetState(YooAssetPublishState.Failed);
                throw;
            }
        }

        public async Task<PromotionResult> PromoteAsync(
            CandidateUploadResult upload,
            CancellationToken token)
        {
            if (upload == null || upload.Plan?.Candidate == null || !upload.Verified)
                throw new InvalidOperationException("A verified candidate upload is required before promotion.");

            ValidatePlan(upload.Plan);
            string previousVersion = upload.Plan.CurrentVersion ?? string.Empty;
            string packageVersion = upload.Plan.Candidate.PackageVersion;
            PromotionResult result = new PromotionResult
            {
                PreviousVersion = previousVersion,
                PackageVersion = packageVersion,
            };

            ValidateConfiguration();
            token.ThrowIfCancellationRequested();
            string latestVersion;
            try
            {
                latestVersion = (await objectStore.GetTextAsync(
                    pointerKey,
                    token)).Trim();
            }
            catch (FileNotFoundException)
            {
                latestVersion = string.Empty;
            }
            if (!string.Equals(latestVersion, previousVersion, StringComparison.Ordinal))
            {
                SetState(YooAssetPublishState.Failed);
                throw new InvalidOperationException(
                    "Remote version pointer changed after planning; create a new publish plan. " +
                    "planned=" + previousVersion + " current=" + latestVersion);
            }

            bool pointerWritten = false;
            SetState(YooAssetPublishState.Promoting);
            try
            {
                upload.Release.Status = "Promoting";
                await PutReleaseRecordAsync(upload.ReleaseObjectKey, upload.Release, token);
                ValidateConfiguration();
                await PutVersionPointerAsync(packageVersion, token);
                pointerWritten = true;
                SetState(YooAssetPublishState.Verifying);
                await VerifyPublishedVersionAsync(upload.Plan.Candidate, token);
                result.Succeeded = true;
                upload.Release.Status = "Succeeded";
                upload.Release.Error = string.Empty;
                await PutReleaseRecordAsync(upload.ReleaseObjectKey, upload.Release, token);
                // Keep the immutable publication rule observable even after final status persistence.
                // The pointer content is unchanged; this write only guarantees it is the last object mutation.
                await PutVersionPointerAsync(packageVersion, token);
                YooAssetReleaseHistory.Upsert(upload.Release);
                SetState(YooAssetPublishState.Succeeded);
                return result;
            }
            catch (OperationCanceledException)
            {
                upload.Release.Status = "Cancelled";
                try { await PutReleaseRecordAsync(upload.ReleaseObjectKey, upload.Release, CancellationToken.None); }
                catch { /* Pointer restoration remains the priority. */ }
                if (pointerWritten)
                {
                    await PutVersionPointerAsync(previousVersion, CancellationToken.None);
                    result.RestoredPreviousPointer = true;
                }
                YooAssetReleaseHistory.Upsert(upload.Release);
                SetState(YooAssetPublishState.Cancelled);
                throw;
            }
            catch (Exception exception)
            {
                result.Error = exception.Message;
                upload.Release.Status = "Failed";
                upload.Release.Error = exception.Message;
                try { await PutReleaseRecordAsync(upload.ReleaseObjectKey, upload.Release, CancellationToken.None); }
                catch { /* Preserve the original verification error. */ }
                if (pointerWritten)
                {
                    await PutVersionPointerAsync(previousVersion, CancellationToken.None);
                    result.RestoredPreviousPointer = true;
                }
                YooAssetReleaseHistory.Upsert(upload.Release);
                SetState(YooAssetPublishState.Failed);
                return result;
            }
        }

        public async Task<RollbackResult> RollbackAsync(
            string packageVersion,
            CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(packageVersion))
                throw new ArgumentException("Rollback version cannot be empty.", nameof(packageVersion));

            ValidateConfiguration();
            string target = packageVersion.Trim();
            RemotePackageSnapshot snapshot = await objectStore.ListPackageAsync(token);
            string manifestKey = "DefaultPackage_" + target + ".json";
            string releaseKey = "releases/" + target + ".json";
            if (!snapshot.Objects.ContainsKey(manifestKey))
                throw new InvalidOperationException("Rollback manifest is missing: " + manifestKey);
            if (!snapshot.Objects.ContainsKey(releaseKey))
                throw new InvalidOperationException("Rollback release record is missing: " + releaseKey);

            string releaseText = await objectStore.GetTextAsync(releaseKey, token);
            ReleaseRecord release = JsonUtility.FromJson<ReleaseRecord>(releaseText);
            if (release == null ||
                !string.Equals(release.PackageVersion, target, StringComparison.Ordinal) ||
                !string.Equals(release.Status, "Succeeded", StringComparison.Ordinal) ||
                release.Objects == null ||
                release.Objects.Length == 0)
            {
                throw new InvalidOperationException(
                    "Rollback release record is incomplete or not successful: " + releaseKey);
            }

            string manifestText = await objectStore.GetTextAsync(manifestKey, token);
            ManifestModel manifest = JsonUtility.FromJson<ManifestModel>(manifestText);
            if (manifest?.BundleList == null)
                throw new InvalidOperationException("Rollback manifest is invalid: " + manifestKey);
            ReleaseObjectRecord manifestRecord = release.Objects.FirstOrDefault(item =>
                string.Equals(item.ObjectKey, manifestKey, StringComparison.Ordinal));
            if (manifestRecord == null || manifestRecord.IsBundle)
                throw new InvalidOperationException("Rollback release record has no manifest: " + manifestKey);
            string manifestMd5 = ComputeHexMd5(Encoding.UTF8.GetBytes(manifestText));
            if (!string.Equals(manifestMd5, manifestRecord.Md5Hex, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(manifestMd5, release.ManifestMd5, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Rollback manifest checksum verification failed: " + manifestKey);
            }

            var requiredKeys = new HashSet<string>(StringComparer.Ordinal) { manifestKey };
            foreach (ManifestBundle bundle in manifest.BundleList)
            {
                string bundleKey = bundle.FileHash + ".bundle";
                if (string.IsNullOrWhiteSpace(bundle.FileHash))
                    throw new InvalidOperationException("Rollback bundle is missing: " + bundleKey);
                requiredKeys.Add(bundleKey);
            }

            foreach (string objectKey in requiredKeys)
            {
                ReleaseObjectRecord expected = release.Objects.FirstOrDefault(item =>
                    string.Equals(item.ObjectKey, objectKey, StringComparison.Ordinal));
                if (expected == null || !snapshot.Objects.TryGetValue(objectKey, out RemoteObjectInfo remote))
                    throw new InvalidOperationException("Rollback object is missing: " + objectKey);
                VerifyRemoteObject(expected.ObjectKey, expected.Size, expected.Md5Hex, remote, "OBS rollback");
                RemoteObjectInfo cdn = await verificationReader.GetMetadataAsync(objectKey, token);
                VerifyRemoteObject(expected.ObjectKey, expected.Size, expected.Md5Hex, cdn, "CDN rollback");
            }

            string previous = snapshot.CurrentVersion;
            if (string.IsNullOrWhiteSpace(previous))
                previous = (await objectStore.GetTextAsync(pointerKey, token)).Trim();
            RollbackResult result = new RollbackResult { PreviousVersion = previous, PackageVersion = target };
            try
            {
                await PutVersionPointerAsync(target, token);
                string readBack = (await verificationReader.ReadTextAsync(pointerKey, token)).Trim();
                if (!string.Equals(readBack, target, StringComparison.Ordinal))
                    throw new InvalidOperationException("Rollback pointer CDN verification failed.");
                string readBackManifest = await verificationReader.ReadTextAsync(manifestKey, token);
                string readBackManifestMd5 = ComputeHexMd5(Encoding.UTF8.GetBytes(readBackManifest));
                if (!string.Equals(
                        readBackManifestMd5,
                        manifestRecord.Md5Hex,
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Rollback manifest CDN checksum verification failed.");
                }
                result.Succeeded = true;
                SetState(YooAssetPublishState.Succeeded);
                return result;
            }
            catch (Exception exception)
            {
                result.Error = exception.Message;
                await PutVersionPointerAsync(previous ?? string.Empty, CancellationToken.None);
                SetState(YooAssetPublishState.Failed);
                return result;
            }
        }

        public async Task<FullUpdatePlan> CreateFullUpdatePlanAsync(
            YooAssetBuildCandidate candidate,
            CancellationToken token)
        {
            ValidateConfiguration();
            if (!(objectStore is IRemoteObjectMaintenance))
                throw new NotSupportedException("Object store does not support controlled cleanup.");
            if (clientVersion.Length == 0)
                throw new InvalidOperationException("Full update requires a client-scoped pointer.");
            if (candidate != null && !string.IsNullOrEmpty(candidate.ClientVersion) && candidate.ClientVersion != clientVersion)
                throw new InvalidOperationException("Full update candidate belongs to another client version.");
            if (candidate == null || string.IsNullOrWhiteSpace(candidate.PackageVersion)
                || !File.Exists(candidate.ManifestPath)
                || !string.Equals(Path.GetFileName(candidate.ManifestPath), ManifestKey(candidate.PackageVersion), StringComparison.Ordinal))
                throw new InvalidOperationException("A built candidate manifest is required for full update.");

            HashSet<string> candidateBundles = ParseManifestBundles(
                File.ReadAllText(candidate.ManifestPath), candidate.ManifestPath, candidate.PackageVersion);
            string candidatePrefix = "DefaultPackage_" + candidate.PackageVersion;
            if (!File.Exists(Path.Combine(candidate.OutputDirectory, candidatePrefix + ".hash"))
                || !File.Exists(Path.Combine(candidate.OutputDirectory, candidatePrefix + ".bytes")))
                throw new InvalidOperationException("Candidate version metadata is incomplete: " + candidatePrefix);
            foreach (string bundle in candidateBundles)
                if (!File.Exists(Path.Combine(candidate.OutputDirectory, bundle)))
                    throw new InvalidOperationException("Candidate bundle is missing: " + bundle);

            RemotePackageSnapshot snapshot = await ReadSnapshotAsync(token);
            string currentVersion = (snapshot.CurrentVersion ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(currentVersion)
                || string.Equals(currentVersion, candidate.PackageVersion, StringComparison.Ordinal))
                throw new InvalidOperationException(
                    "Full update requires an existing version-scoped pointer and a distinct candidate version: " +
                    pointerKey);
            Dictionary<string, string> pointerVersions = await ReadPointerVersionsAsync(snapshot, token);
            if (!pointerVersions.TryGetValue(pointerKey, out string scopedVersion)
                || !string.Equals(scopedVersion, currentVersion, StringComparison.Ordinal))
                throw new InvalidOperationException("Version-scoped pointer is missing or inconsistent: " + pointerKey);
            if (pointerVersions.Values.Count(value => string.Equals(value, currentVersion, StringComparison.Ordinal)) > 1)
                throw new InvalidOperationException(
                    "Full update cannot delete a version referenced by another client pointer: " + currentVersion);
            if (snapshot.Objects.ContainsKey(ManifestKey(candidate.PackageVersion)))
                throw new InvalidOperationException("Candidate version already exists remotely. Build a new candidate version.");

            string currentManifestKey = ManifestKey(currentVersion);
            if (!snapshot.Objects.ContainsKey(currentManifestKey))
                throw new InvalidOperationException("Current version manifest is missing: " + currentManifestKey);

            HashSet<string> currentBundles = await ReadManifestBundlesAsync(currentManifestKey, token);
            HashSet<string> otherBundles = new HashSet<string>(StringComparer.Ordinal);
            string fallbackVersion = string.Empty;
            foreach (string key in snapshot.Objects.Keys.OrderBy(value => value, StringComparer.Ordinal))
            {
                string version = VersionFromManifestKey(key);
                if (version == null || string.Equals(version, currentVersion, StringComparison.Ordinal))
                    continue;
                HashSet<string> bundles = await ReadManifestBundlesAsync(key, token);
                otherBundles.UnionWith(bundles);
                bool complete = snapshot.Objects.ContainsKey("DefaultPackage_" + version + ".hash")
                    && snapshot.Objects.ContainsKey("DefaultPackage_" + version + ".bytes")
                    && bundles.All(snapshot.Objects.ContainsKey);
                if (complete && string.CompareOrdinal(version, currentVersion) < 0
                    && string.CompareOrdinal(version, fallbackVersion) > 0)
                    fallbackVersion = version;
            }
            if (string.IsNullOrEmpty(fallbackVersion))
                throw new InvalidOperationException("Full update requires a complete older version for temporary rollback.");

            HashSet<string> deletions = new HashSet<string>(StringComparer.Ordinal);
            string versionPrefix = "DefaultPackage_" + currentVersion;
            foreach (string suffix in new[] { ".json", ".hash", ".bytes", ".preload.json" })
            {
                string key = versionPrefix + suffix;
                if (snapshot.Objects.ContainsKey(key))
                    deletions.Add(key);
            }
            foreach (string bundle in currentBundles)
                if (!otherBundles.Contains(bundle) && snapshot.Objects.ContainsKey(bundle))
                    deletions.Add(bundle);

            return new FullUpdatePlan
            {
                ScopeIdentity = configurationIdentity,
                Candidate = candidate,
                ClientVersion = clientVersion,
                PointerKey = pointerKey,
                CurrentVersion = currentVersion,
                FallbackVersion = fallbackVersion,
                ObjectPrefix = settings.ObjectPrefix,
                PointerStates = pointerVersions
                    .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .Select(pair => pair.Key + "=" + pair.Value)
                    .ToArray(),
                DeleteObjectKeys = deletions.OrderBy(value => value, StringComparer.Ordinal).ToArray(),
            };
        }

        public async Task DeleteCurrentVersionForFullUpdateAsync(
            FullUpdatePlan plan,
            IProgress<PublishProgress> progress,
            CancellationToken token)
        {
            if (plan?.Candidate == null || string.IsNullOrWhiteSpace(plan.CurrentVersion)
                || plan.ScopeIdentity != configurationIdentity
                || string.IsNullOrWhiteSpace(plan.FallbackVersion) || plan.DeleteObjectKeys == null
                || !string.Equals(plan.ClientVersion, clientVersion, StringComparison.Ordinal)
                || !string.Equals(plan.PointerKey, pointerKey, StringComparison.Ordinal)
                || !string.Equals(plan.ObjectPrefix, settings.ObjectPrefix, StringComparison.Ordinal))
                throw new ArgumentException("A validated full update plan is required.", nameof(plan));

            FullUpdatePlan refreshed = await CreateFullUpdatePlanAsync(plan.Candidate, token);
            if (!string.Equals(refreshed.CurrentVersion, plan.CurrentVersion, StringComparison.Ordinal)
                || !string.Equals(refreshed.FallbackVersion, plan.FallbackVersion, StringComparison.Ordinal)
                || !refreshed.PointerStates.SequenceEqual(plan.PointerStates)
                || !refreshed.DeleteObjectKeys.SequenceEqual(plan.DeleteObjectKeys))
                throw new InvalidOperationException("Remote package changed after full update planning. Build a new plan.");

            RollbackResult rollback = await RollbackAsync(plan.FallbackVersion, token);
            if (!rollback.Succeeded)
                throw new InvalidOperationException("Temporary rollback failed: " + rollback.Error);

            SetState(YooAssetPublishState.Deleting);
            try
            {
                for (int index = 0; index < plan.DeleteObjectKeys.Length; index++)
                {
                    token.ThrowIfCancellationRequested();
                    string key = plan.DeleteObjectKeys[index];
                    await ((IRemoteObjectMaintenance)objectStore).DeleteObjectAsync(key, token);
                    progress?.Report(new PublishProgress
                    {
                        State = YooAssetPublishState.Deleting,
                        CurrentObject = key,
                        CompletedObjects = index + 1,
                        TotalObjects = plan.DeleteObjectKeys.Length,
                        Message = "Current version cleanup",
                    });
                }
                RemotePackageSnapshot remaining = await ReadSnapshotAsync(token);
                if (!string.Equals(remaining.CurrentVersion, plan.FallbackVersion, StringComparison.Ordinal)
                    || plan.DeleteObjectKeys.Any(remaining.Objects.ContainsKey))
                    throw new InvalidOperationException("Full update deletion verification failed. Fallback version remains active.");
            }
            catch
            {
                SetState(YooAssetPublishState.Failed);
                throw;
            }
        }

        private async Task<Dictionary<string, string>> ReadPointerVersionsAsync(
            RemotePackageSnapshot snapshot,
            CancellationToken token)
        {
            Dictionary<string, string> versions = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string key in snapshot.Objects.Keys
                .Where(IsVersionPointerObjectKey)
                .OrderBy(value => value, StringComparer.Ordinal))
            {
                try
                {
                    string version = (await objectStore.GetTextAsync(key, token)).Trim();
                    if (!string.IsNullOrWhiteSpace(version))
                    {
                        if (!snapshot.Objects.ContainsKey(ManifestKey(version)))
                            throw new InvalidOperationException(
                                "Version pointer targets a missing manifest: " + key + " -> " + version);
                        versions[key] = version;
                    }
                }
                catch (FileNotFoundException)
                {
                    // The listing is eventually consistent; a missing pointer is not a reference.
                }
            }
            return versions;
        }

        private async Task<HashSet<string>> ReadManifestBundlesAsync(string manifestKey, CancellationToken token)
        {
            return ParseManifestBundles(await objectStore.GetTextAsync(manifestKey, token),
                manifestKey, VersionFromManifestKey(manifestKey));
        }

        private static HashSet<string> ParseManifestBundles(string text, string manifestKey, string expectedVersion)
        {
            ManifestModel manifest = JsonUtility.FromJson<ManifestModel>(text);
            if (manifest?.BundleList == null
                || !string.Equals(manifest.PackageVersion, expectedVersion, StringComparison.Ordinal))
                throw new InvalidOperationException("Package manifest is invalid: " + manifestKey);

            HashSet<string> bundles = new HashSet<string>(StringComparer.Ordinal);
            foreach (ManifestBundle bundle in manifest.BundleList)
            {
                string hash = bundle?.FileHash;
                if (hash == null || hash.Length != 32 || hash.Any(value => !Uri.IsHexDigit(value)))
                    throw new InvalidOperationException("Remote manifest has an invalid bundle hash: " + manifestKey);
                bundles.Add(hash + ".bundle");
            }
            return bundles;
        }

        private static string ManifestKey(string version)
        {
            return "DefaultPackage_" + version + ".json";
        }

        private static string VersionFromManifestKey(string key)
        {
            const string prefix = "DefaultPackage_";
            if (!key.StartsWith(prefix, StringComparison.Ordinal)
                || !key.EndsWith(".json", StringComparison.Ordinal)
                || key.EndsWith(".preload.json", StringComparison.Ordinal)
                || key.EndsWith(".diff.json", StringComparison.Ordinal)
                || key.IndexOf('/') >= 0)
                return null;
            return key.Substring(prefix.Length, key.Length - prefix.Length - ".json".Length);
        }

        private IEnumerable<LocalPublishObject> EnumerateCandidateObjects(YooAssetBuildCandidate candidate)
        {
            string versionPrefix = "DefaultPackage_" + candidate.PackageVersion;
            foreach (string path in Directory.GetFiles(candidate.OutputDirectory, "*", SearchOption.TopDirectoryOnly))
            {
                string name = Path.GetFileName(path);
                if (!IsAllowedCandidateFile(name, versionPrefix))
                    continue;
                yield return CreateLocalObject(path, name, name.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase));
            }
        }

        private static bool IsAllowedCandidateFile(string name, string versionPrefix)
        {
            for (int i = 0; i < ExplicitlyExcludedNames.Length; i++)
                if (name.IndexOf(ExplicitlyExcludedNames[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return false;
            if (IsVersionPointerObjectKey(name))
                return false;
            if (name.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase))
                return true;
            if (!name.StartsWith(versionPrefix, StringComparison.Ordinal))
                return false;
            return name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith(".hash", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith(".bytes", StringComparison.OrdinalIgnoreCase);
        }

        private static LocalPublishObject CreateLocalObject(string path, string key, bool bundle)
        {
            byte[] hash;
            using (MD5 md5 = MD5.Create())
            using (FileStream stream = File.OpenRead(path))
                hash = md5.ComputeHash(stream);
            return new LocalPublishObject
            {
                LocalPath = path,
                ObjectKey = key.Replace('\\', '/'),
                Size = new FileInfo(path).Length,
                Md5Hex = BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant(),
                Md5Base64 = Convert.ToBase64String(hash),
                CacheControl = bundle
                    ? "public,max-age=31536000,immutable"
                    : "public,max-age=31536000,immutable",
                ContentType = bundle ? "application/octet-stream" : GuessContentType(path),
                IsBundle = bundle,
            };
        }

        private RemoteUploadRequest ToUploadRequest(LocalPublishObject item)
        {
            return new RemoteUploadRequest
            {
                LocalPath = item.LocalPath,
                ObjectKey = item.ObjectKey,
                ContentLength = item.Size,
                ContentMd5 = item.Md5Base64,
                CacheControl = item.CacheControl,
                ContentType = item.ContentType,
                MultipartThresholdBytes = settings.MultipartThresholdBytes,
                PartSizeBytes = settings.MultipartPartSizeBytes,
                PartConcurrency = settings.MultipartConcurrency,
            };
        }

        private async Task PutVersionPointerAsync(string version, CancellationToken token)
        {
            await objectStore.PutTextAsync(new RemoteTextUploadRequest
            {
                ObjectKey = pointerKey,
                Text = version,
                ContentMd5 = ComputeBase64Md5(Encoding.UTF8.GetBytes(version)),
                CacheControl = "no-cache, no-store, must-revalidate",
            }, token);
        }

        private async Task PutReleaseRecordAsync(string key, ReleaseRecord release, CancellationToken token)
        {
            string json = JsonUtility.ToJson(release, true);
            await objectStore.PutTextAsync(new RemoteTextUploadRequest
            {
                ObjectKey = key,
                Text = json,
                ContentMd5 = ComputeBase64Md5(Encoding.UTF8.GetBytes(json)),
                CacheControl = "no-cache",
                ContentType = "application/json; charset=utf-8",
            }, token);
        }

        private static void VerifyUploadedObjects(
            IEnumerable<LocalPublishObject> uploadedObjects,
            RemotePackageSnapshot snapshot,
            long multipartThresholdBytes)
        {
            if (snapshot == null)
                throw new InvalidOperationException("OBS batch verification returned no package snapshot.");

            foreach (LocalPublishObject uploaded in uploadedObjects)
            {
                if (!snapshot.Objects.TryGetValue(uploaded.ObjectKey, out RemoteObjectInfo remote))
                {
                    throw new InvalidOperationException(
                        "OBS batch verification missing object: " + uploaded.ObjectKey);
                }
                if (remote.Size != uploaded.Size)
                {
                    throw new InvalidOperationException(
                        "OBS batch size verification failed: " + uploaded.ObjectKey);
                }
                if (uploaded.Size >= multipartThresholdBytes)
                    continue;

                string remoteMd5 = NormalizeEtag(remote.Md5Hex ?? remote.ETag);
                if (!string.IsNullOrEmpty(remoteMd5)
                    && !string.Equals(remoteMd5, uploaded.Md5Hex, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        "OBS batch MD5 verification failed: " + uploaded.ObjectKey);
                }
            }
        }

        private async Task VerifyCandidateCdnObjectsAsync(
            IEnumerable<LocalPublishObject> candidateObjects,
            CancellationToken token)
        {
            foreach (LocalPublishObject expected in candidateObjects)
            {
                token.ThrowIfCancellationRequested();
                RemoteObjectInfo remote = await verificationReader.GetMetadataAsync(
                    expected.ObjectKey,
                    token);
                VerifyRemoteObject(
                    expected.ObjectKey,
                    expected.Size,
                    expected.Md5Hex,
                    remote,
                    "CDN candidate");
            }
        }

        private static void VerifyRemoteObject(
            string objectKey,
            long expectedSize,
            string expectedMd5,
            RemoteObjectInfo remote,
            string stage)
        {
            if (remote == null)
                throw new InvalidOperationException(stage + " verification returned no metadata: " + objectKey);
            if (remote.Size >= 0L && remote.Size != expectedSize)
                throw new InvalidOperationException(stage + " size verification failed: " + objectKey);

            string remoteMd5 = NormalizeEtag(
                string.IsNullOrWhiteSpace(remote.Md5Hex) ? remote.ETag : remote.Md5Hex);
            bool hasComparableMd5 = remoteMd5.Length == 32 &&
                                    remoteMd5.All(character => Uri.IsHexDigit(character));
            if (hasComparableMd5 &&
                !string.Equals(remoteMd5, expectedMd5, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(stage + " checksum verification failed: " + objectKey);
            }
        }

        private async Task VerifyPublishedVersionAsync(YooAssetBuildCandidate candidate, CancellationToken token)
        {
            string pointer = (await verificationReader.ReadTextAsync(pointerKey, token)).Trim();
            if (!string.Equals(pointer, candidate.PackageVersion, StringComparison.Ordinal))
                throw new InvalidOperationException("CDN version pointer verification failed.");
            string manifestKey = Path.GetFileName(candidate.ManifestPath);
            string manifest = await verificationReader.ReadTextAsync(manifestKey, token);
            string manifestMd5 = ComputeHexMd5(Encoding.UTF8.GetBytes(manifest));
            if (!string.Equals(manifestMd5, candidate.ManifestMd5, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("CDN manifest MD5 verification failed.");

            if (!string.IsNullOrWhiteSpace(candidate.PreloadManifestPath))
            {
                string preloadManifestKey = Path.GetFileName(candidate.PreloadManifestPath);
                string preloadManifest = await verificationReader.ReadTextAsync(preloadManifestKey, token);
                string preloadManifestMd5 = ComputeHexMd5(Encoding.UTF8.GetBytes(preloadManifest));
                if (!string.Equals(
                    preloadManifestMd5,
                    candidate.PreloadManifestMd5,
                    StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("CDN preload manifest MD5 verification failed.");
                }
            }
        }

        private static ReleaseRecord CreateReleaseRecord(PublishPlan plan)
        {
            GetGitState(out string commit, out bool dirty);
            return new ReleaseRecord
            {
                ClientVersion = plan.ClientVersion,
                PointerKey = plan.PointerKey,
                PackageVersion = plan.Candidate.PackageVersion,
                Baseline = plan.CurrentVersion,
                GitCommit = commit,
                GitDirty = dirty,
                ManifestMd5 = plan.Candidate.ManifestMd5,
                BundleCount = plan.Candidate.BundleCount,
                UploadedCount = plan.UploadObjects.Length,
                SkippedCount = plan.SkippedObjects.Length,
                UploadedBytes = plan.UploadBytes,
                Timings = plan.Candidate.Timings,
                Objects = plan.UploadObjects
                    .Concat(plan.SkippedObjects)
                    .OrderBy(item => item.ObjectKey, StringComparer.Ordinal)
                    .Select(item => new ReleaseObjectRecord
                    {
                        ObjectKey = item.ObjectKey,
                        Size = item.Size,
                        Md5Hex = item.Md5Hex,
                        IsBundle = item.IsBundle,
                    })
                    .ToArray(),
                Operator = Environment.UserName,
                CreatedUtc = DateTime.UtcNow.ToString("o"),
                Status = "Uploading",
            };
        }

        private static void GetGitState(out string commit, out bool dirty)
        {
            commit = RunGit("rev-parse --short=12 HEAD").Trim();
            dirty = !string.IsNullOrWhiteSpace(RunGit("status --porcelain"));
        }

        private static string RunGit(string arguments)
        {
            try
            {
                ProcessStartInfo info = new ProcessStartInfo("git", arguments)
                {
                    WorkingDirectory = Directory.GetCurrentDirectory(),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                using (Process process = Process.Start(info))
                {
                    string output = process.StandardOutput.ReadToEnd();
                    process.WaitForExit(5000);
                    return process.ExitCode == 0 ? output : string.Empty;
                }
            }
            catch { return string.Empty; }
        }

        private static string NormalizeEtag(string value)
        {
            return (value ?? string.Empty).Trim().Trim('"').ToLowerInvariant();
        }

        private static string GuessContentType(string path)
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension == ".json") return "application/json";
            if (extension == ".hash" || extension == ".version") return "text/plain";
            return "application/octet-stream";
        }

        private static string ComputeHexMd5(byte[] bytes)
        {
            using (MD5 md5 = MD5.Create())
                return BitConverter.ToString(md5.ComputeHash(bytes)).Replace("-", string.Empty).ToLowerInvariant();
        }

        private static string ComputeBase64Md5(byte[] bytes)
        {
            using (MD5 md5 = MD5.Create())
                return Convert.ToBase64String(md5.ComputeHash(bytes));
        }

        private string ConfigurationIdentity() => settings.Endpoint + "|" + settings.BucketName + "|"
            + settings.ObjectPrefix + "|" + settings.CdnBaseUrl + "|" + settings.PackageName;

        private void ValidateConfiguration()
        {
            if (ConfigurationIdentity() != configurationIdentity)
                throw new InvalidOperationException("OBS/CDN configuration changed; recreate the publish operation.");
        }

        private void ValidatePlan(PublishPlan plan)
        {
            ValidateConfiguration();
            if (plan?.Candidate == null || plan.PointerKey != pointerKey || plan.ClientVersion != clientVersion
                || plan.ScopeIdentity != configurationIdentity)
                throw new InvalidOperationException("Publish plan belongs to another client version or is missing.");
        }

        private async Task<string> ReadPointerAsync(RemotePackageSnapshot snapshot, CancellationToken token)
        {
            if (!snapshot.Objects.ContainsKey(pointerKey)) return string.Empty;
            try { return (await objectStore.GetTextAsync(pointerKey, token)).Trim(); }
            catch (FileNotFoundException) { return string.Empty; }
        }

        private async Task<RemotePackageSnapshot> ReadSnapshotAsync(CancellationToken token)
        {
            ValidateConfiguration();
            var snapshot = await objectStore.ListPackageAsync(token);
            snapshot.CurrentVersion = await ReadPointerAsync(snapshot, token);
            return snapshot;
        }

        public async Task<string> ReadCurrentVersionAsync(CancellationToken token)
        {
            return (await ReadSnapshotAsync(token)).CurrentVersion;
        }

        public async Task<string> ReadManifestAsync(string version, CancellationToken token)
        {
            ValidateConfiguration();
            if (string.IsNullOrWhiteSpace(version) || version.Any(value => !(char.IsLetterOrDigit(value) || value == '-' || value == '_' || value == '.'))
                || version == "." || version == "..")
                throw new ArgumentException("Invalid resource version.", nameof(version));
            string key = ManifestKey(version);
            string text = await objectStore.GetTextAsync(key, token);
            ParseManifestBundles(text, key, version);
            return text;
        }

        private void SetState(YooAssetPublishState next)
        {
            lock (stateGate) state = next;
            StateChanged?.Invoke(next);
        }

        [Serializable]
        private sealed class ManifestModel
        {
            public string PackageVersion = string.Empty;
            public ManifestBundle[] BundleList = Array.Empty<ManifestBundle>();
        }

        [Serializable]
        private sealed class ManifestBundle
        {
            public string FileHash = string.Empty;
        }

        private sealed class ObjectStoreVerificationReader : IPublishVerificationReader
        {
            private readonly IRemoteObjectStore store;
            public ObjectStoreVerificationReader(IRemoteObjectStore store) { this.store = store; }
            public Task<string> ReadTextAsync(string relativeObjectKey, CancellationToken token)
            {
                return store.GetTextAsync(relativeObjectKey, token);
            }

            public Task<RemoteObjectInfo> GetMetadataAsync(
                string relativeObjectKey,
                CancellationToken token)
            {
                return store.GetMetadataAsync(relativeObjectKey, token);
            }
        }
    }
}
