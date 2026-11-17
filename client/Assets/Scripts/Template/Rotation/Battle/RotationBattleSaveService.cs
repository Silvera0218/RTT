using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Rotation.Levels;
using MiniGameKit.Core;
using UnityEngine;

namespace Rotation.Battle
{
    public enum RotationSaveReadResult { Empty, Valid, Incompatible, Damaged }

    /// <summary>Account key is captured at session creation, never resolved again during a write.</summary>
    public sealed class RotationBattleSaveService
    {
        private const int MaximumSlotLength = 2 * 1024 * 1024;
        [Serializable]
        private sealed class Envelope
        {
            public int version;
            public long generation;
            public string configHash;
            public string payload;
            public string checksum;
        }
        // Cloud transport uses an object, while local rotating slots retain their checksum envelope.
        [Serializable]
        internal sealed class CloudSlot
        {
            public int slot;
            public int version;
            public long generation;
            public string configHash;
            public RotationRunState state;
        }

        internal static CloudSlot ToCloudSlot(string raw, int slot)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            if (raw.Length > MaximumSlotLength) throw new FormatException("Local battle slot is too large.");
            var envelope = JsonUtility.FromJson<Envelope>(raw);
            if (envelope != null && envelope.version > 1) throw new InvalidOperationException("存档封装来自更新客户端，禁止覆盖。");
            if (envelope == null || envelope.version != 1 || envelope.generation <= 0
                || string.IsNullOrEmpty(envelope.configHash) || string.IsNullOrEmpty(envelope.payload)
                || envelope.checksum != Checksum(envelope))
                throw new FormatException("Local battle slot checksum or metadata is invalid.");
            var state = JsonUtility.FromJson<RotationRunState>(envelope.payload);
            if (state != null && state.version > 2) throw new InvalidOperationException("存档来自更新客户端，禁止覆盖。");
            if (state == null || (state.version != 1 && state.version != 2)) throw new FormatException("Invalid battle state.");
            // The typed wire state omits retired fields. Apply the existing local piece
            // conversion before those flags disappear, including the failed piece used by revive.
            MigrateLegacyBlocks(state, JsonUtility.FromJson<LegacyBlocks>(envelope.payload));
            return new CloudSlot { slot = slot, version = envelope.version, generation = envelope.generation,
                configHash = envelope.configHash, state = state };
        }

        internal static string FromCloudSlot(CloudSlot slot)
        {
            if (slot?.state != null && slot.state.version > 2) throw new InvalidOperationException("存档来自更新客户端，禁止覆盖。");
            if (slot == null || slot.slot < 0 || slot.slot > 1 || slot.version != 1 || slot.generation <= 0
                || string.IsNullOrEmpty(slot.configHash) || slot.state == null || (slot.state.version != 1 && slot.state.version != 2))
                throw new FormatException("Invalid cloud battle slot.");
            var envelope = new Envelope { version = slot.version, generation = slot.generation,
                configHash = slot.configHash, payload = JsonUtility.ToJson(slot.state) };
            envelope.checksum = Checksum(envelope);
            string raw = JsonUtility.ToJson(envelope);
            if (raw.Length > MaximumSlotLength) throw new FormatException("Cloud battle slot is too large.");
            return raw;
        }
        // Read-only v5 compatibility data. These retired fields never enter the live model or new saves.
        [Serializable]
        private sealed class LegacyPiece { public bool giant; }
        [Serializable]
        private sealed class LegacyBlocks
        {
            public bool nextGiant;
            public LegacyPiece current, failedPiece;
        }
        private sealed class SlotValidation
        {
            internal readonly string Raw;
            internal readonly Envelope Envelope;
            internal SlotValidation(string raw, Envelope envelope) { Raw = raw; Envelope = envelope; }
        }
        // Per-service account/config scope. Cache metadata only; never retain a caller's mutable state.
        private readonly SlotValidation[] slotValidation = new SlotValidation[2];
        private readonly IStringStore store;
        private readonly string key;
        private readonly string metadataRoot;
        private readonly string legacyHash, previousLegacyHash;
        private readonly string tutorialCompletedKey;
        private readonly bool tutorial;
        private readonly string configHash;
        private readonly RotationBattleSimulation validator;
        private bool writeBlocked;
        public string LastError { get; private set; }
        public bool TutorialCompleted => store.GetString(tutorialCompletedKey) == "done";
        public int BestTotalScore => int.TryParse(store.GetString(metadataRoot + "BestTotalScore"), NumberStyles.None,
            CultureInfo.InvariantCulture, out int score) ? Math.Max(0, score) : 0;
        public int BestLevel => int.TryParse(store.GetString(metadataRoot + "BestLevel"), NumberStyles.None,
            CultureInfo.InvariantCulture, out int level) ? Math.Max(0, level) : 0;
        public int TotalChallenges => int.TryParse(store.GetString(metadataRoot + (tutorial ? "TutorialV1.TotalChallenges" : "TotalChallenges")), NumberStyles.None,
            CultureInfo.InvariantCulture, out int count) ? Math.Max(0, count) : 0;

        public RotationBattleSaveService(IStringStore store, string fixedAccountKey,
            RotationLevelDocument levels, RotationBattleRules rules, string ruleValues, RotationItemCatalog catalog = null, bool tutorial = false)
        {
            this.store = store ?? throw new ArgumentNullException(nameof(store));
            metadataRoot = fixedAccountKey + ".Rotation.1003.Battle.v1.";
            key = metadataRoot;
            tutorialCompletedKey = key + "TutorialCompletedV1";
            this.tutorial = tutorial;
            key += tutorial ? "TutorialV1." : "TargetsV2.";
            validator = RotationBattleSimulation.CreateSaveValidator(levels.Clone(), rules, catalog);
            string levelValues = RotationLevelJson.Serialize(levels);
            legacyHash = Hash(levelValues + "\n" + "v5-ordinary-6" + "\n" + ruleValues);
            previousLegacyHash = Hash(levelValues + "\n" + "v5-ordinary-5" + "\n" + ruleValues);
            configHash = Hash(levelValues + "\n" + RotationBattleRules.Revision + "\n" + ruleValues);

        }
        // Called on immutable decoded snapshots, including acknowledged baselines. No store writes here.
        internal CloudSlot[] UpgradeSlots(CloudSlot[] slots)
        {
            if (slots == null || slots.Length > 2) throw new FormatException("Invalid battle slots.");
            if (slots.Length == 0) return slots;
            var seen = new System.Collections.Generic.HashSet<int>();
            CloudSlot latest = null;
            var valid = new System.Collections.Generic.List<CloudSlot>(2);
            foreach (var slot in slots)
            {
                if (slot == null || !seen.Add(slot.slot)) throw new FormatException("Missing or duplicate battle slot.");
                if (slot.state != null && slot.state.version > 2) throw new InvalidOperationException("存档来自更新客户端，禁止覆盖。");
                if (slot.state?.version == 1 && slot.configHash != legacyHash && slot.configHash != previousLegacyHash)
                    throw new InvalidOperationException("旧存档规则未登记，原数据保留；需要对应规则的迁移映射。");
                if (slot.state?.version == 2 && slot.configHash != configHash)
                    throw new InvalidOperationException("存档配置不兼容，原数据保留。");
                try
                {
                    FromCloudSlot(slot); NormalizePieces(slot.state);
                    if (slot.state.version == 1) validator.ValidateLegacyState(slot.state);
                    else validator.ValidateState(slot.state);
                    if (tutorial != (slot.state.tutorialStep != RotationTutorialStep.None)) throw new FormatException("引导与正式存档混用");
                    valid.Add(slot);
                }
                catch (FormatException) { continue; }
                // A new rules run cannot be demoted by an old device's larger local generation.
                if (latest == null || slot.state.version > latest.state.version
                    || slot.state.version == latest.state.version && (slot.generation > latest.generation
                        || slot.generation == latest.generation && slot.slot == 0)) latest = slot;
            }
            if (latest == null) throw new FormatException("没有有效战斗槽位，原数据保留，不能初始化新玩家。");
            if (latest.state.version == 2) return valid.Where(x => x.state.version == 2).ToArray();
            var migrated = validator.MigrateLegacyState(latest.state);
            // One selected run is converted once. The two new slots are redundant copies, not two rewards.
            return new[] {
                new CloudSlot { slot = 0, version = 1, generation = 1, configHash = configHash, state = migrated },
                new CloudSlot { slot = 1, version = 1, generation = 2, configHash = configHash, state = migrated.Clone() }
            };
        }
        private static void NormalizePieces(RotationRunState state)
        {
            if (state.status != RotationRunStatus.Playing && IsEmptyPiece(state.current)) state.current = null;
            if (IsEmptyPiece(state.failedPiece)) state.failedPiece = null;
        }
        public RotationSaveReadResult Read(out RotationRunState state)
        {
            state = null; LastError = null;
            try
            {
                var a = ReadSlot(0, out bool hasA, out var stateA); var b = ReadSlot(1, out bool hasB, out var stateB);
                var latest = a == null ? b : b == null || a.generation >= b.generation ? a : b;
                if (latest == null) return hasA || hasB ? RotationSaveReadResult.Damaged : RotationSaveReadResult.Empty;
                if (latest.version != 1 || !IsSupportedConfigHash(latest.configHash)) return RotationSaveReadResult.Incompatible;
                state = ReferenceEquals(latest, a) ? stateA : stateB;
                if (!tutorial && UpdateBest(0, state.levelIndex + 1)) store.Save();
                return RotationSaveReadResult.Valid;
            }
            // A storage outage is not corrupt game data. Let the caller retry loading
            // instead of offering to replace a save that could not actually be read.
            catch (IOException error) { InvalidateSlotValidation(); LastError = error.Message; state = null; throw; }
            catch (Exception error) { InvalidateSlotValidation(); LastError = error.Message; state = null; return RotationSaveReadResult.Damaged; }
        }
        public bool Save(RotationRunState state)
        {
            LastError = null;
            string previousRaw = null, previousBestLevel = null; int writtenSlot = -1;
            bool wroteBestLevel = false;
            try
            {
                if (writeBlocked) throw new IOException("存储恢复失败，请重新登录读取存档。");
                validator.ValidateState(state);
                if (tutorial != (state.tutorialStep != RotationTutorialStep.None)) throw new FormatException("战斗与引导存档不可混用");
                var a = ReadSlot(0, out _, out _, reuseValidation: true);
                var b = ReadSlot(1, out _, out _, reuseValidation: true);
                int slot = a == null ? 0 : b == null ? 1 : a.generation <= b.generation ? 0 : 1;
                long generation = checked(Math.Max(a?.generation ?? 0, b?.generation ?? 0) + 1);
                var envelope = new Envelope { version = 1, generation = generation, configHash = configHash, payload = JsonUtility.ToJson(state) };
                envelope.checksum = Checksum(envelope);
                string encoded = JsonUtility.ToJson(envelope);
                // Decode and validate before touching either persisted slot.
                Decode(envelope);
                // Capture both old values before the first mutation, including metadata writes that throw.
                previousRaw = store.GetString(key + slot);
                if (!tutorial)
                {
                    previousBestLevel = store.GetString(metadataRoot + "BestLevel");
                    int oldBest = int.TryParse(previousBestLevel, NumberStyles.None, CultureInfo.InvariantCulture, out int value)
                        ? Math.Max(0, value) : 0;
                    if (state.levelIndex + 1 > oldBest)
                    {
                        wroteBestLevel = true;
                        store.SetString(metadataRoot + "BestLevel", (state.levelIndex + 1).ToString(CultureInfo.InvariantCulture));
                    }
                }
                writtenSlot = slot;
                store.SetString(key + slot, encoded); store.Save();
                // A failed write/flush must never publish a successful generation into the cache.
                slotValidation[slot] = encoded.Length <= MaximumSlotLength ? new SlotValidation(encoded, envelope) : null;
                return true;
            }
            catch (Exception error)
            {
                InvalidateSlotValidation(); LastError = error.Message;
                // Attempt both restores even if one fails; never leave a false best level after a rejected save.
                if (writtenSlot >= 0)
                    try { store.SetString(key + writtenSlot, previousRaw ?? string.Empty); }
                    catch (Exception recovery) { LastError += "；恢复原槽位失败：" + recovery.Message; writeBlocked = true; }
                if (wroteBestLevel)
                    try { store.SetString(metadataRoot + "BestLevel", previousBestLevel ?? string.Empty); }
                    catch (Exception recovery) { LastError += "；恢复最高关卡失败：" + recovery.Message; writeBlocked = true; }
                if (writtenSlot >= 0 || wroteBestLevel)
                    try { store.Save(); }
                    catch (Exception recovery) { LastError += "；保存恢复结果失败：" + recovery.Message; writeBlocked = true; }
                return false;
            }
        }
        internal bool TrySaveRevive(RotationBattleSimulation model)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            if (model.IsTutorial || model.Status != RotationRunStatus.Lost)
            { LastError = "当前无法复活。"; return false; }
            var previous = model.Snapshot;
            bool committed = false;
            try
            {
                if (!model.TryRevive()) return false;
                committed = Save(model.Snapshot);
                return committed;
            }
            finally
            {
                // Roll back board, objective progress, RNG, budget and events before any retry/presentation.
                if (!committed) model.RestoreItemOperation(previous);
            }
        }
        public bool MarkTutorialCompleted()
        {
            LastError = null;
            try { store.SetString(tutorialCompletedKey, "done"); store.Save(); return true; }
            catch (Exception error) { LastError = error.Message; return false; }
        }
        public int BeginChallenge()
        {
            string root = metadataRoot;
            return RotationChallengeCounters.Increment(store, root, tutorial);
        }
        private bool UpdateBest(int score, int level)
        {
            bool changed = false;
            if (level > BestLevel)
            {
                store.SetString(metadataRoot + "BestLevel", level.ToString(CultureInfo.InvariantCulture));
                changed = true;
            }
            return changed;
        }
        private bool IsSupportedConfigHash(string value) => value == configHash;
        private void InvalidateSlotValidation() => Array.Clear(slotValidation, 0, slotValidation.Length);
        private Envelope ReadSlot(int slot, out bool present, out RotationRunState decoded, bool reuseValidation = false)
        {
            decoded = null;
            string raw = store.GetString(key + slot); present = !string.IsNullOrEmpty(raw);
            var cached = slotValidation[slot];
            if (present && raw.Length <= MaximumSlotLength && reuseValidation && cached != null
                && string.Equals(raw, cached.Raw, StringComparison.Ordinal)) return cached.Envelope;
            slotValidation[slot] = null;
            if (!present) return null;
            try
            {
                if (raw.Length > MaximumSlotLength) return null;
                var e = JsonUtility.FromJson<Envelope>(raw);
                if (e == null || e.generation <= 0 || string.IsNullOrEmpty(e.payload) || e.checksum != Checksum(e)) return null;
                // A valid checksum alone must not make a malformed state displace the other slot.
                if (e.version == 1 && IsSupportedConfigHash(e.configHash)) decoded = Decode(e);
                slotValidation[slot] = new SlotValidation(raw, e);
                return e;
            }
            catch (Exception) { return null; }
        }
        private RotationRunState Decode(Envelope envelope)
        {
            var state = JsonUtility.FromJson<RotationRunState>(envelope.payload);
            // Unity inline class serialization cannot preserve null: an absent current piece can
            // round-trip as an empty RotationPiece. Normalize only this exact terminal placeholder;
            // a real residual piece or a missing Playing piece must still fail model validation.
            if (state != null && state.status != RotationRunStatus.Playing && IsEmptyPiece(state.current))
                state.current = null;
            if (state != null && IsEmptyPiece(state.failedPiece)) state.failedPiece = null;
            state = validator.ValidateAndNormalize(state);
            if (tutorial != (state.tutorialStep != RotationTutorialStep.None)) throw new FormatException("战斗与引导存档不可混用");
            return state;
        }
        private static void MigrateLegacyBlocks(RotationRunState state, LegacyBlocks legacy)
        {
            if (state == null || legacy == null) throw new FormatException("旧存档状态无效");
            bool active = legacy.current?.giant == true, failed = legacy.failedPiece?.giant == true;
            if ((legacy.nextGiant || active || failed)
                && (state.tutorialStep != RotationTutorialStep.None || state.levelIndex < 5 || state.levelIndex >= 10))
                throw new FormatException("旧存档方块关卡无效");
            if (legacy.nextGiant)
            {
                if ((state.next != "T" && state.next != "O") || !RotationShapes.IsType(state.nextColor))
                    throw new FormatException("旧存档预告方块无效");
                state.nextColor = null;
            }
            if (active) ShrinkLegacyPiece(state.current);
            if (failed) ShrinkLegacyPiece(state.failedPiece);
            // Settled tiles keep their IDs, coordinates, colours and effects. Retired group IDs
            // are ignored during JSON decoding, so no occupied tile or earned progress is lost.
        }
        private static void ShrinkLegacyPiece(RotationPiece piece)
        {
            if (piece == null || (piece.type != "T" && piece.type != "O") || piece.shape == null
                || piece.shape.Length != 16 || !RotationShapes.IsType(piece.color))
                throw new FormatException("旧存档方块形状无效");
            var occupied = new System.Collections.Generic.HashSet<RotationCell>(piece.shape);
            if (occupied.Count != 16) throw new FormatException("旧存档方块重复");
            var normal = RotationShapes.Get(piece.type);
            var expanded = normal.SelectMany(c => new[] {
                new RotationCell(c.x * 2, c.y * 2), new RotationCell(c.x * 2 + 1, c.y * 2),
                new RotationCell(c.x * 2, c.y * 2 + 1), new RotationCell(c.x * 2 + 1, c.y * 2 + 1)
            }).ToArray();
            for (int turn = 0; turn < 4; turn++)
            {
                if (occupied.SetEquals(expanded))
                {
                    // A subset of the old footprint cannot introduce a collision at resume.
                    if (!normal.All(occupied.Contains)) throw new FormatException("旧存档方块无法安全转换");
                    piece.shape = normal;
                    return;
                }
                normal = RotationShapes.Clockwise(normal);
                expanded = RotationShapes.Clockwise(expanded);
            }
            throw new FormatException("旧存档方块旋转无效");
        }
        private static bool IsEmptyPiece(RotationPiece piece) => piece != null
            && string.IsNullOrEmpty(piece.type) && string.IsNullOrEmpty(piece.color) && string.IsNullOrEmpty(piece.effectId)
            && piece.x == 0 && piece.y == 0 && (piece.shape == null || piece.shape.Length == 0);
        private static string Checksum(Envelope e) => Hash(e.version.ToString(CultureInfo.InvariantCulture) + ":"
            + e.generation.ToString(CultureInfo.InvariantCulture) + ":" + e.configHash + ":" + e.payload);
        private static string Hash(string text)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "").ToLowerInvariant();
        }
    }
}
