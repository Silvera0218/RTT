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
        private sealed class IncompatibleSaveException : Exception
        {
            internal IncompatibleSaveException() : base("本地存档包含未支持的版本或规则，已保留原数据，禁止覆盖。") { }
        }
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
        private readonly RotationBattleRules rules;
        private readonly RotationItemCatalog catalog;
        private readonly string key;
        private readonly string metadataRoot;
        private readonly string legacyHash, previousLegacyHash;
        private readonly string tutorialCompletedKey;
        private readonly bool tutorial;
        private readonly string configHash;
        private readonly RotationBattleSimulation validator;
        private readonly RotationBattleSimulation previousValidator;
        private readonly RotationLevelDocument previousLevels, currentLevels;
        private readonly RotationLevelDocument migrationLevels;
        private readonly string previousConfigHash, previousV1Hash, previousV1OlderHash;
        private readonly RotationBattleSimulation ordinary4Validator;
        private readonly RotationLevelDocument ordinary4Levels;
        // 8b67208: v4 predates the frozen 2026-11-18 source; its patterns must be validated separately.
        private const string Ordinary4LevelHash = "fae5521c87e29c084bab7c52cb64dc9c78540aa7bc81a2cdaa87cce0d7f5e095";
        private const string Ordinary4ConfigHash = "ce3c31fbcfe9cfac41e11e3db52fbe998ea7a75f1f19e8986a295861952d89bd";
        // 01c1577 / 48da80e (ordinary-1) and 23a309d (ordinary-3) share the original
        // levels. Their old DTO omitted axis fields; do not derive their wire hashes
        // with today's serializer. Retired coin constants affect only ordinary-1's hash.
        private const string EarlyOrdinary1ConfigHash = "ec64fd58053b114fac454ecc683f02691c94aa5ec9f94534beaf8757a6323d13";
        private const string EarlyOrdinary3ConfigHash = "ad9b1c85b57ecbbe79f4ccebda46d89b15b1282abe2eea015e88ad630a0f545c";
        private const string EarlyCanonicalConfigHash = "12d7ff49f78bbd61e61a09d0482783d8bf01e110d5257d674502914447cc0298";
        private readonly RotationBattleSimulation earlyLegacyValidator;
        private readonly RotationLevelDocument earlyLegacyLevels;
        private readonly RotationBattleSimulation ordinary5Validator;
        private readonly RotationLevelDocument ordinary5Levels;
        // cfab925: v5 has multiple historical level configurations; register this exact pair only.
        private const string Ordinary5LevelHash = "7bf2dea6835d097a3ad72813a2582ade75605866d83dda8ec87490ae2cf81145";
        private const string Ordinary5ConfigHash = "91c26c113e8d29c9e04cfce4e79bc28591ffcf3cef1e111a92a3841cb3c3ddef";
        // Exact source/destination documents for the reviewed 2026-11-18 level update.
        // Hash gameplay JSON with historical formatting and no custom background colors.
        // Compact/escaped JSON from a test serializer is not the persisted configHash format.
        private const string PreviousLevelHash = "e4abb76995e91a3da3a06fe4ea46a6f35d4373862c7250156b7481506aeb0550";
        private const string UpdatedLevelHash = "6685752ef43b4fcfdcaa9a762fe92a545b05f3dd8ba4b1bde0ff659aaf299c14";
        private const string OnboardingLevelHash = "6f8d473080bf47dd86d97bb27644b412cfe4604e5ca776e835ef3d58eeab1c3c";
        private const string SinglePhaseLevelHash = "79378fde61c0c0150326fd3e32ac932a1e6f81f10f2338ee8e66ead019b5bf1c";
        private const string ShortOnboardingLevelHash = "5db255ac225a83ef28aa60f669d1cde53eb9360d6351db79c492eb33b51f5e43";
        private const string CrateMineFixLevelHash = "b13a0518b5ac96d9cb90f32701c75049b5f035078b4185bbd837fb62eea06806";
        private const string FortyLevelHash = "9e2dbd77aa050c6f4bc756f5e7be1250266efca639248fe0e953a8477c1dbb3a";
        private const string TunedFortyLevelHash = "8666224e4a3014d6771b6d1656ab7226ccb388e267c54ba401d3ae4c719f2acd";
        private const string MultiStageFortyLevelHash = "db8cdb7c19e00421d738c99ffb8a16a271b037edaf86f3981cd6f16521ef0b6a";
        private const string MidgameRedesignFortyLevelHash = "07bb4f80c9162d4e2549c63349937d28cf8fd637fb749bdf2648d52aaa03ec94";
        private const string ContourRedesignFortyLevelHash = "ff342ef85a76a50a44bcd1dac6e54428de055bf41d2bc3f101f647f43cdb462d";
        private const string BeforeMineTuningLevelHash = "ac1fc6c07cde41536515f476daabb3cf6a0473e2cc40d0def38ab97bb5b1a982";
        private readonly RotationBattleSaveService beforeMineTuning;
        private readonly RotationBattleSaveService beforeContourRedesign;
        private readonly RotationBattleSaveService beforeMidgameRedesign;
        private readonly RotationBattleSaveService beforeMultiStage;
        private readonly RotationBattleSaveService beforeTuning;
        private readonly RotationBattleSaveService twentyLevelSource;
        private readonly RotationBattleSaveService preCrateMineFixSource;
        private readonly RotationBattleSaveService preShortOnboardingSource;
        private readonly RotationBattleSaveService preSinglePhaseSource;
        private readonly RotationBattleSaveService preOnboardingSource;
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
            RotationLevelDocument levels, RotationBattleRules rules, string ruleValues, RotationItemCatalog catalog = null, bool tutorial = false,
            RotationLevelDocument previousLevels = null, RotationLevelDocument ordinary4Levels = null,
            RotationLevelDocument ordinary5Levels = null, RotationLevelDocument preOnboardingLevels = null,
            RotationLevelDocument preSinglePhaseLevels = null, RotationLevelDocument preShortOnboardingLevels = null,
            RotationLevelDocument preCrateMineFixLevels = null, RotationLevelDocument originalAfterHours = null,
            RotationLevelDocument originalSingle16To40 = null, RotationLevelDocument originalMidgame1To15 = null,
            RotationLevelDocument preContourRedesign40 = null, RotationLevelDocument preMineTuning40 = null,
            RotationLevelDocument earlyLegacyLevels = null)
        {
            this.store = store ?? throw new ArgumentNullException(nameof(store));
            this.rules = rules; this.catalog = catalog;
            metadataRoot = fixedAccountKey + ".Rotation.1003.Battle.v1.";
            key = metadataRoot;
            tutorialCompletedKey = key + "TutorialCompletedV1";
            this.tutorial = tutorial;
            key += tutorial ? "TutorialV1." : "TargetsV2.";
            migrationLevels = levels.Clone();
            validator = RotationBattleSimulation.CreateSaveValidator(migrationLevels, rules, catalog);
            string levelValues = RotationLevelJson.SerializeForGameplay(migrationLevels);
            string levelHash = Hash(levelValues);
            legacyHash = Hash(levelValues + "\n" + "v5-ordinary-6" + "\n" + ruleValues);
            previousLegacyHash = Hash(levelValues + "\n" + "v5-ordinary-5" + "\n" + ruleValues);
            configHash = Hash(levelValues + "\n" + RotationBattleRules.Revision + "\n" + ruleValues);
            if (preMineTuning40 != null)
            {
                if (levelHash != ContourRedesignFortyLevelHash
                    || Hash(RotationLevelJson.SerializeForGameplay(preMineTuning40)) != BeforeMineTuningLevelHash)
                    throw new FormatException("雷区调整配置与登记版本不符。");
                beforeMineTuning = new RotationBattleSaveService(store, fixedAccountKey, preMineTuning40, rules, ruleValues,
                    catalog, tutorial, previousLevels, ordinary4Levels, ordinary5Levels, preOnboardingLevels,
                    preSinglePhaseLevels, preShortOnboardingLevels, preCrateMineFixLevels, originalAfterHours,
                    originalSingle16To40, originalMidgame1To15, preContourRedesign40, earlyLegacyLevels: earlyLegacyLevels);
            }
            else if (preContourRedesign40 != null)
            {
                if (levelHash != ContourRedesignFortyLevelHash && levelHash != BeforeMineTuningLevelHash
                    || preContourRedesign40.levels == null
                    || preContourRedesign40.levels.Length != 40
                    || Hash(RotationLevelJson.SerializeForGameplay(preContourRedesign40)) != MidgameRedesignFortyLevelHash)
                    throw new FormatException("全40关轮廓焕新配置与登记版本不符。");
                beforeContourRedesign = new RotationBattleSaveService(store, fixedAccountKey, preContourRedesign40, rules, ruleValues,
                    catalog, tutorial, previousLevels, ordinary4Levels, ordinary5Levels, preOnboardingLevels,
                    preSinglePhaseLevels, preShortOnboardingLevels, preCrateMineFixLevels, originalAfterHours,
                    originalSingle16To40, originalMidgame1To15, earlyLegacyLevels: earlyLegacyLevels);
            }
            else if (originalMidgame1To15 != null)
            {
                if (levelHash != MidgameRedesignFortyLevelHash || originalMidgame1To15.levels.Length != 15)
                    throw new FormatException("前中期节奏改版1～15关配置与登记版本不符。");
                var previous = new RotationLevelDocument
                {
                    version = levels.version,
                    levels = originalMidgame1To15.levels.Concat(levels.levels.Skip(15)).ToArray()
                };
                beforeMidgameRedesign = new RotationBattleSaveService(store, fixedAccountKey, previous, rules, ruleValues,
                    catalog, tutorial, previousLevels, ordinary4Levels, ordinary5Levels, preOnboardingLevels,
                    preSinglePhaseLevels, preShortOnboardingLevels, preCrateMineFixLevels, originalAfterHours, originalSingle16To40, earlyLegacyLevels: earlyLegacyLevels);
            }
            else if (originalSingle16To40 != null)
            {
                if (levelHash != MultiStageFortyLevelHash || originalSingle16To40.levels.Length != 25)
                    throw new FormatException("多阶段16～40关配置与登记版本不符。");
                var previous = new RotationLevelDocument
                {
                    version = levels.version,
                    levels = levels.levels.Take(15).Concat(originalSingle16To40.levels).ToArray()
                };
                beforeMultiStage = new RotationBattleSaveService(store, fixedAccountKey, previous, rules, ruleValues,
                    catalog, tutorial, previousLevels, ordinary4Levels, ordinary5Levels, preOnboardingLevels,
                    preSinglePhaseLevels, preShortOnboardingLevels, preCrateMineFixLevels, originalAfterHours, earlyLegacyLevels: earlyLegacyLevels);
            }
            else if (originalAfterHours != null)
            {
                if (levelHash != TunedFortyLevelHash || originalAfterHours.levels.Length != 20)
                    throw new FormatException("续篇调难配置与登记版本不符。");
                var previous = new RotationLevelDocument { version = levels.version,
                    levels = levels.levels.Take(20).Concat(originalAfterHours.levels).ToArray() };
                beforeTuning = new RotationBattleSaveService(store, fixedAccountKey, previous, rules, ruleValues,
                    catalog, tutorial, previousLevels, ordinary4Levels, ordinary5Levels, preOnboardingLevels,
                    preSinglePhaseLevels, preShortOnboardingLevels, preCrateMineFixLevels, earlyLegacyLevels: earlyLegacyLevels);
            }
            else if (preCrateMineFixLevels != null && levelHash == FortyLevelHash)
            {
                // The first twenty levels are the previous release. Its constructor checks their registered hash.
                var prefix = new RotationLevelDocument { version = levels.version, levels = levels.levels.Take(20).ToArray() };
                twentyLevelSource = new RotationBattleSaveService(store, fixedAccountKey, prefix, rules, ruleValues,
                    catalog, tutorial, previousLevels, ordinary4Levels, ordinary5Levels, preOnboardingLevels,
                    preSinglePhaseLevels, preShortOnboardingLevels, preCrateMineFixLevels, earlyLegacyLevels: earlyLegacyLevels);
            }
            else if (preCrateMineFixLevels != null)
            {
                if (levelHash != CrateMineFixLevelHash
                    || Hash(RotationLevelJson.SerializeForGameplay(preCrateMineFixLevels)) != ShortOnboardingLevelHash)
                    throw new FormatException("木箱与引爆雷布局修复迁移的源或目标配置未登记，原存档保留。");
                currentLevels = migrationLevels;
                preCrateMineFixSource = new RotationBattleSaveService(store, fixedAccountKey, preCrateMineFixLevels,
                    rules, ruleValues, catalog, tutorial, previousLevels, ordinary4Levels, ordinary5Levels,
                    preOnboardingLevels, preSinglePhaseLevels, preShortOnboardingLevels, earlyLegacyLevels: earlyLegacyLevels);
            }
            else if (preShortOnboardingLevels != null)
            {
                if (levelHash != ShortOnboardingLevelHash
                    || Hash(RotationLevelJson.SerializeForGameplay(preShortOnboardingLevels)) != SinglePhaseLevelHash)
                    throw new FormatException("教学关卡精简迁移的源或目标配置未登记，原存档保留。");
                currentLevels = migrationLevels;
                preShortOnboardingSource = new RotationBattleSaveService(store, fixedAccountKey, preShortOnboardingLevels,
                    rules, ruleValues, catalog, tutorial, previousLevels, ordinary4Levels, ordinary5Levels,
                    preOnboardingLevels, preSinglePhaseLevels, earlyLegacyLevels: earlyLegacyLevels);
            }
            else if (preSinglePhaseLevels != null)
            {
                if (levelHash != SinglePhaseLevelHash
                    || Hash(RotationLevelJson.SerializeForGameplay(preSinglePhaseLevels)) != OnboardingLevelHash)
                    throw new FormatException("单阶段关卡迁移的源或目标配置未登记，原存档保留。");
                currentLevels = migrationLevels;
                preSinglePhaseSource = new RotationBattleSaveService(store, fixedAccountKey, preSinglePhaseLevels,
                    rules, ruleValues, catalog, tutorial, previousLevels, ordinary4Levels, ordinary5Levels, preOnboardingLevels, earlyLegacyLevels: earlyLegacyLevels);
            }
            else if (preOnboardingLevels != null)
            {
                if (levelHash != OnboardingLevelHash
                    || Hash(RotationLevelJson.SerializeForGameplay(preOnboardingLevels)) != UpdatedLevelHash)
                    throw new FormatException("前五关迁移的源或目标配置未登记，原存档保留。");
                currentLevels = migrationLevels;
                // Historical v1/v2 sources keep their existing validators and conversion rules.
                // This source service never writes: the cloud coordinator commits one final result.
                preOnboardingSource = new RotationBattleSaveService(store, fixedAccountKey, preOnboardingLevels,
                    rules, ruleValues, catalog, tutorial, previousLevels, ordinary4Levels, ordinary5Levels, earlyLegacyLevels: earlyLegacyLevels);
            }
            if (previousLevels != null && levelHash == UpdatedLevelHash)
            {
                string previousValues = RotationLevelJson.SerializeForGameplay(previousLevels);
                if (Hash(previousValues) != PreviousLevelHash) throw new FormatException("历史关卡迁移资源不匹配。");
                this.previousLevels = previousLevels.Clone(); currentLevels = migrationLevels;
                previousValidator = RotationBattleSimulation.CreateSaveValidator(this.previousLevels, rules, catalog);
                previousConfigHash = Hash(previousValues + "\n" + RotationBattleRules.Revision + "\n" + ruleValues);
                previousV1Hash = Hash(previousValues + "\n" + "v5-ordinary-6" + "\n" + ruleValues);
                previousV1OlderHash = Hash(previousValues + "\n" + "v5-ordinary-5" + "\n" + ruleValues);
            }
            if (ordinary4Levels != null && levelHash == UpdatedLevelHash)
            {
                string ordinary4Values = RotationLevelJson.SerializeForGameplay(ordinary4Levels);
                if (Hash(ordinary4Values) != Ordinary4LevelHash) throw new FormatException("v4 历史关卡迁移资源不匹配。");
                // Reuse today's rules/catalog only for the reviewed, identical historical constants.
                if (Hash(ordinary4Values + "\nv5-ordinary-4\n" + ruleValues) == Ordinary4ConfigHash)
                {
                    this.ordinary4Levels = ordinary4Levels.Clone(); currentLevels = migrationLevels;
                    ordinary4Validator = RotationBattleSimulation.CreateSaveValidator(this.ordinary4Levels, rules, catalog);
                }
            }
            if (ordinary5Levels != null && levelHash == UpdatedLevelHash)
            {
                string ordinary5Values = RotationLevelJson.SerializeForGameplay(ordinary5Levels);
                if (Hash(ordinary5Values) != Ordinary5LevelHash) throw new FormatException("cfab925 历史关卡迁移资源不匹配。");
                if (Hash(ordinary5Values + "\nv5-ordinary-5\n" + ruleValues) == Ordinary5ConfigHash)
                {
                    this.ordinary5Levels = ordinary5Levels.Clone(); currentLevels = migrationLevels;
                    ordinary5Validator = RotationBattleSimulation.CreateSaveValidator(this.ordinary5Levels, rules, catalog);
                }
            }
            if (earlyLegacyLevels != null && levelHash == UpdatedLevelHash)
            {
                // All surviving rule constants are identical to ordinary-3. The exact
                // canonical fingerprint checks both the frozen levels and those constants.
                if (Hash(RotationLevelJson.SerializeForGameplay(earlyLegacyLevels) + "\nv5-ordinary-3\n" + ruleValues)
                    != EarlyCanonicalConfigHash)
                    throw new FormatException("早期关卡迁移配置或规则与登记版本不符。");
                this.earlyLegacyLevels = earlyLegacyLevels.Clone(); currentLevels = migrationLevels;
                earlyLegacyValidator = RotationBattleSimulation.CreateSaveValidator(this.earlyLegacyLevels, rules, catalog);
            }
        }
        // Only the private, validated configuration snapshots and immutable hashes are shared.
        // Validators and all account/slot/write state remain separate. Nothing is cached globally.
        internal RotationBattleSaveService CreateTutorialService()
        {
            if (tutorial) throw new InvalidOperationException("Create the tutorial service from the formal save service.");
            return new RotationBattleSaveService(this);
        }

        private RotationBattleSaveService(RotationBattleSaveService source)
        {
            store = source.store; rules = source.rules; catalog = source.catalog;
            metadataRoot = source.metadataRoot; tutorialCompletedKey = source.tutorialCompletedKey;
            tutorial = true; key = metadataRoot + "TutorialV1.";
            migrationLevels = source.migrationLevels; currentLevels = source.currentLevels;
            previousLevels = source.previousLevels; ordinary4Levels = source.ordinary4Levels;
            ordinary5Levels = source.ordinary5Levels; earlyLegacyLevels = source.earlyLegacyLevels;
            configHash = source.configHash; legacyHash = source.legacyHash; previousLegacyHash = source.previousLegacyHash;
            previousConfigHash = source.previousConfigHash; previousV1Hash = source.previousV1Hash;
            previousV1OlderHash = source.previousV1OlderHash;
            RotationBattleSimulation Validator(RotationLevelDocument document) => document == null ? null
                : RotationBattleSimulation.CreateSaveValidator(document, rules, catalog);
            validator = Validator(migrationLevels); previousValidator = Validator(previousLevels);
            ordinary4Validator = Validator(ordinary4Levels); ordinary5Validator = Validator(ordinary5Levels);
            earlyLegacyValidator = Validator(earlyLegacyLevels);
            RotationBattleSaveService Tutorial(RotationBattleSaveService service) => service == null ? null
                : new RotationBattleSaveService(service);
            beforeMineTuning = Tutorial(source.beforeMineTuning);
            beforeContourRedesign = Tutorial(source.beforeContourRedesign);
            beforeMidgameRedesign = Tutorial(source.beforeMidgameRedesign);
            beforeMultiStage = Tutorial(source.beforeMultiStage); beforeTuning = Tutorial(source.beforeTuning);
            twentyLevelSource = Tutorial(source.twentyLevelSource);
            preCrateMineFixSource = Tutorial(source.preCrateMineFixSource);
            preShortOnboardingSource = Tutorial(source.preShortOnboardingSource);
            preSinglePhaseSource = Tutorial(source.preSinglePhaseSource);
            preOnboardingSource = Tutorial(source.preOnboardingSource);
        }
        // Called on immutable decoded snapshots, including acknowledged baselines. No store writes here.
        internal CloudSlot[] UpgradeSlots(CloudSlot[] slots)
            => beforeMineTuning != null ? UpgradeChainedSlots(slots, beforeMineTuning, MigrateMineTuningState)
                : beforeContourRedesign != null ? UpgradeChainedSlots(slots, beforeContourRedesign, MigrateContourRedesignState)
                : beforeMidgameRedesign != null ? UpgradeChainedSlots(slots, beforeMidgameRedesign, MigrateMidgameRedesignState)
                : beforeMultiStage != null ? UpgradeChainedSlots(slots, beforeMultiStage, MigrateMultiStageState)
                : beforeTuning != null ? UpgradeChainedSlots(slots, beforeTuning, MigrateTunedAfterHours)
                : twentyLevelSource != null ? UpgradeChainedSlots(slots, twentyLevelSource, validator.MigrateAppendedLevels)
                : preCrateMineFixSource != null ? UpgradeChainedSlots(slots, preCrateMineFixSource, MigrateCrateMineFixState)
                : preShortOnboardingSource != null ? UpgradeChainedSlots(slots, preShortOnboardingSource, MigrateShortOnboardingState)
                : preSinglePhaseSource != null ? UpgradeChainedSlots(slots, preSinglePhaseSource, MigrateSinglePhaseState)
                : preOnboardingSource == null ? UpgradeSlotsCore(slots) : UpgradeOnboardingSlots(slots);

        private CloudSlot[] UpgradeChainedSlots(CloudSlot[] slots, RotationBattleSaveService sourceService,
            Func<RotationRunState, RotationRunState> migrate)
        {
            if (slots == null || slots.Length > 2) throw new FormatException("Invalid battle slots.");
            if (slots.Length == 0) return slots;
            var seen = new System.Collections.Generic.HashSet<int>();
            foreach (var slot in slots)
                if (slot == null || !seen.Add(slot.slot)) throw new FormatException("Missing or duplicate battle slot.");
            CloudSlot[] ValidateCurrent(CloudSlot[] group)
            {
                if (group.Length == 0) return Array.Empty<CloudSlot>();
                try { return UpgradeSlotsCore(group); }
                catch (FormatException) { return Array.Empty<CloudSlot>(); }
            }
            CloudSlot[] ValidatePrevious(CloudSlot[] group)
            {
                if (group.Length == 0) return Array.Empty<CloudSlot>();
                try { return sourceService.UpgradeSlots(group); }
                catch (FormatException) { return Array.Empty<CloudSlot>(); }
            }
            var current = ValidateCurrent(slots.Where(s => s.configHash == configHash).ToArray());
            var previous = ValidatePrevious(slots.Where(s => s.configHash != configHash).ToArray());
            if (current.Length > 0) return current;
            if (previous.Length == 0) throw new FormatException("没有有效战斗槽位，原数据保留，不能初始化新玩家。");
            var latest = previous.OrderByDescending(s => s.generation).ThenBy(s => s.slot).First();
            var migrated = migrate(latest.state);
            return new[] {
                new CloudSlot { slot = 0, version = 1, generation = checked(latest.generation + 1), configHash = configHash, state = migrated },
                new CloudSlot { slot = 1, version = 1, generation = checked(latest.generation + 2), configHash = configHash, state = migrated.Clone() }
            };
        }

        private RotationRunState MigrateMineTuningState(RotationRunState source)
        {
            if (tutorial) return source.Clone();
            var previous = beforeMineTuning.migrationLevels.levels[source.levelIndex];
            var current = migrationLevels.levels[source.levelIndex];
            // Compare complete gameplay definitions, never infer compatibility from level numbers.
            string Definition(RotationLevelConfig level) => RotationLevelJson.SerializeForGameplay(
                new RotationLevelDocument { version = 1, levels = new[] { level } });
            if (Definition(previous) == Definition(current))
            {
                var unchanged = source.Clone();
                validator.ValidateState(unchanged);
                return unchanged;
            }
            return MigrateContourRedesignState(source);
        }

        private RotationRunState MigrateContourRedesignState(RotationRunState source)
        {
            var result = source.Clone();
            if (!tutorial && source.levelIndex >= 1)
            {
                if (source.status == RotationRunStatus.Won
                    || (source.status == RotationRunStatus.LevelComplete && source.levelIndex + 1 >= 40))
                {
                    result = validator.BuildLevelStart(source, Math.Min(source.levelIndex, 39), false);
                    result.totalScore = source.totalScore;
                    result.status = RotationRunStatus.Won;
                    result.current = null;
                    result.legacyVictory = true;
                }
                else
                {
                    bool advance = source.status == RotationRunStatus.LevelComplete;
                    result = validator.BuildLevelStart(source, source.levelIndex + (advance ? 1 : 0), advance);
                    result.totalScore = source.totalScore;
                }
            }
            validator.ValidateState(result);
            return result;
        }

        private RotationRunState MigrateMidgameRedesignState(RotationRunState source)
        {
            var result = source.Clone();
            bool modifiedLevel = !tutorial && (source.levelIndex == 0 || source.levelIndex >= 5 && source.levelIndex <= 13);
            if (modifiedLevel)
            {
                if (source.status == RotationRunStatus.Won)
                {
                    result = validator.BuildLevelStart(source, source.levelIndex, false);
                    result.totalScore = source.totalScore;
                    result.status = RotationRunStatus.Won;
                    result.current = null;
                    result.legacyVictory = true;
                }
                else
                {
                    bool advance = source.status == RotationRunStatus.LevelComplete;
                    result = validator.BuildLevelStart(source, source.levelIndex + (advance ? 1 : 0), advance);
                    result.totalScore = source.totalScore;
                }
            }
            validator.ValidateState(result);
            return result;
        }

        private RotationRunState MigrateMultiStageState(RotationRunState source)
        {
            var result = source.Clone();
            if (!tutorial && source.levelIndex >= 15)
            {
                if (source.status == RotationRunStatus.Won)
                {
                    result = validator.BuildLevelStart(source, source.levelIndex, false);
                    result.totalScore = source.totalScore;
                    result.status = RotationRunStatus.Won;
                    result.current = null;
                    result.legacyVictory = true;
                }
                else
                {
                    bool advance = source.status == RotationRunStatus.LevelComplete;
                    result = validator.BuildLevelStart(source, source.levelIndex + (advance ? 1 : 0), advance);
                    result.totalScore = source.totalScore;
                }
            }
            validator.ValidateState(result);
            return result;
        }

        private RotationRunState MigrateTunedAfterHours(RotationRunState source)
        {
            var result = source.Clone();
            if (!tutorial && source.levelIndex >= 20)
            {
                bool advance = source.status == RotationRunStatus.LevelComplete;
                result = validator.BuildLevelStart(source, source.levelIndex + (advance ? 1 : 0), advance);
                result.totalScore = source.totalScore;
                if (source.status == RotationRunStatus.Won)
                {
                    result.status = RotationRunStatus.Won;
                    result.current = null;
                    result.legacyVictory = true;
                }
            }
            validator.ValidateState(result);
            return result;
        }

        private RotationRunState MigrateCrateMineFixState(RotationRunState source)
        {
            var result = source.Clone();
            bool modifiedLevel = !tutorial && (source.levelIndex == 12 || source.levelIndex == 13
                || source.levelIndex == 14 || source.levelIndex == 15
                || source.levelIndex == 18 || source.levelIndex == 19);
            if (modifiedLevel)
            {
                if (source.status == RotationRunStatus.Won)
                {
                    result = validator.BuildLevelStart(source, source.levelIndex, false);
                    result.current = null;
                    result.status = RotationRunStatus.Won;
                    result.legacyVictory = true;
                }
                else
                {
                    bool advance = source.status == RotationRunStatus.LevelComplete;
                    result = validator.BuildLevelStart(source, source.levelIndex + (advance ? 1 : 0), advance);
                }
            }
            result.totalScore = source.totalScore;
            validator.ValidateState(result);
            return result;
        }

        private RotationRunState MigrateShortOnboardingState(RotationRunState source)
        {
            var result = source.Clone();
            if (!tutorial && source.levelIndex >= 2 && source.levelIndex <= 4 && source.phaseIndex == 1)
            {
                // Reaching the removed phase proves the remaining first phase was completed.
                // Keep inventory/random/counters; grant the next-level reward only on normal advance.
                var phase = currentLevels.levels[source.levelIndex].phases[0];
                result.phaseIndex = 0; result.phaseId = phase.id;
                result.clearedTargetIndices = Enumerable.Range(0, phase.cells.Length).ToList();
                result.targetProgress = phase.cells.Length;
                result.status = RotationRunStatus.LevelComplete;
                result.current = result.failedPiece = null;
                result.board.Clear(); result.triggeredMines.Clear(); result.activeLasers?.Clear(); result.phaseStartDrops = 0; result.reason = null;
            }
            validator.ValidateState(result);
            return result;
        }

        private RotationRunState MigrateSinglePhaseState(RotationRunState source)
        {
            var result = source.Clone();
            if (!tutorial && source.levelIndex >= RotationBattleSimulation.OnboardingLevelCount)
            {
                if (source.status == RotationRunStatus.Won)
                {
                    result = validator.BuildLevelStart(source, source.levelIndex, false);
                    result.current = null;
                    result.status = RotationRunStatus.Won;
                    result.legacyVictory = true;
                }
                else
                {
                    bool advance = source.status == RotationRunStatus.LevelComplete;
                    result = validator.BuildLevelStart(source, source.levelIndex + (advance ? 1 : 0), advance);
                }
            }
            result.totalScore = source.totalScore;
            validator.ValidateState(result);
            return result;
        }

        private CloudSlot[] UpgradeOnboardingSlots(CloudSlot[] slots)
        {
            if (slots == null || slots.Length > 2) throw new FormatException("Invalid battle slots.");
            if (slots.Length == 0) return slots;
            var seen = new System.Collections.Generic.HashSet<int>();
            foreach (var slot in slots)
                if (slot == null || !seen.Add(slot.slot)) throw new FormatException("Missing or duplicate battle slot.");
            // Validate both groups even if a new slot exists. Unknown configurations/future versions
            // are never treated as damaged slots and never silently discarded.
            CloudSlot[] ValidateGroup(CloudSlot[] group, RotationBattleSaveService service)
            {
                if (group.Length == 0) return Array.Empty<CloudSlot>();
                try { return service.UpgradeSlotsCore(group); }
                catch (FormatException) { return Array.Empty<CloudSlot>(); }
            }
            var current = ValidateGroup(slots.Where(s => s.configHash == configHash).ToArray(), this);
            var previous = ValidateGroup(slots.Where(s => s.configHash != configHash).ToArray(), preOnboardingSource);
            if (current.Length > 0) return current;
            if (previous.Length == 0) throw new FormatException("没有有效战斗槽位，原数据保留，不能初始化新玩家。");
            var latest = previous.OrderByDescending(s => s.generation).ThenBy(s => s.slot).First();
            var migrated = MigrateOnboardingState(latest.state);
            return new[] {
                new CloudSlot { slot = 0, version = 1, generation = checked(latest.generation + 1), configHash = configHash, state = migrated },
                new CloudSlot { slot = 1, version = 1, generation = checked(latest.generation + 2), configHash = configHash, state = migrated.Clone() }
            };
        }

        private RotationRunState MigrateOnboardingState(RotationRunState source)
        {
            var result = source.Clone();
            if (!tutorial && source.levelIndex < RotationBattleSimulation.OnboardingLevelCount)
            {
                // Exact documents above register these ordinal identities, despite renamed level IDs.
                // square-ring -> square-ring; diamond -> onboard-torque; wide-rectangle -> onboard-bomb;
                // cross-star -> onboard-trim; rounded-ring -> onboard-spread.
                bool advance = source.status == RotationRunStatus.LevelComplete;
                result = validator.BuildLevelStart(source, source.levelIndex + (advance ? 1 : 0), advance);
            }
            // Level 6 onward and the separate level-zero tutorial retain their complete state.
            result.totalScore = source.totalScore;
            validator.ValidateState(result);
            return result;
        }

        private CloudSlot[] UpgradeSlotsCore(CloudSlot[] slots)
        {
            if (slots == null || slots.Length > 2) throw new FormatException("Invalid battle slots.");
            if (slots.Length == 0) return slots;
            var seen = new System.Collections.Generic.HashSet<int>();
            CloudSlot latest = null;
            var valid = new System.Collections.Generic.List<CloudSlot>(2);
            foreach (var slot in slots)
            {
                if (slot == null || !seen.Add(slot.slot)) throw new FormatException("Missing or duplicate battle slot.");
                if (slot.version > 1) throw new InvalidOperationException("存档封装来自更新客户端，禁止覆盖。");
                if (slot.state != null && slot.state.version > 2) throw new InvalidOperationException("存档来自更新客户端，禁止覆盖。");
                bool previousConfig = previousValidator != null && (slot.state?.version == 2 ? slot.configHash == previousConfigHash
                    : slot.configHash == previousV1Hash || slot.configHash == previousV1OlderHash);
                bool ordinary4Config = IsOrdinary4(slot);
                bool ordinary5Config = IsOrdinary5(slot);
                bool earlyLegacyConfig = IsEarlyLegacy(slot);
                var sourceValidator = earlyLegacyConfig ? earlyLegacyValidator : ordinary5Config ? ordinary5Validator
                    : ordinary4Config ? ordinary4Validator : previousConfig ? previousValidator : validator;
                if (slot.state?.version == 1 && !previousConfig && !ordinary4Config && !ordinary5Config && !earlyLegacyConfig
                    && slot.configHash != legacyHash && slot.configHash != previousLegacyHash)
                    throw new InvalidOperationException("旧存档规则未登记，原数据保留；需要对应规则的迁移映射。" + MigrationDiagnostic(slot));
                if (slot.state?.version == 2 && !previousConfig && slot.configHash != configHash)
                    throw new InvalidOperationException("存档配置不兼容，原数据保留。");
                try
                {
                    FromCloudSlot(slot);
                    // Do not normalize a caller's source snapshot in place: it is also the backup.
                    var normalized = JsonUtility.FromJson<RotationRunState>(JsonUtility.ToJson(slot.state)); NormalizePieces(normalized);
                    // v4 recorded every board turn, even for rotationally invariant shafts.
                    // Only that redundant orientation is retired; oriented shafts and invalid values stay checked.
                    if (ordinary4Config && normalized.tutorialStep == RotationTutorialStep.None
                        && normalized.levelIndex >= 0 && normalized.levelIndex < ordinary4Levels.levels.Length
                        && normalized.axisTurns >= 0 && normalized.axisTurns <= 3
                        && !ordinary4Levels.levels[normalized.levelIndex].AxisNeedsOrientation) normalized.axisTurns = 0;
                    if (normalized.version == 1) sourceValidator.ValidateLegacyState(normalized);
                    else sourceValidator.ValidateState(normalized);
                    if (tutorial != (slot.state.tutorialStep != RotationTutorialStep.None)) throw new FormatException("引导与正式存档混用");
                    valid.Add(new CloudSlot { slot = slot.slot, version = slot.version, generation = slot.generation,
                        configHash = slot.configHash, state = normalized });
                }
                catch (FormatException) { continue; }
                // A new rules run cannot be demoted by an old device's larger local generation.
                var candidate = valid[valid.Count - 1];
                if (latest == null || ConfigRank(candidate) > ConfigRank(latest)
                    || ConfigRank(candidate) == ConfigRank(latest) && (candidate.generation > latest.generation
                        || candidate.generation == latest.generation && candidate.slot == 0)) latest = candidate;
            }
            if (latest == null) throw new FormatException("没有有效战斗槽位，原数据保留，不能初始化新玩家。");
            if (ConfigRank(latest) == 2) return valid.Where(x => ConfigRank(x) == 2).ToArray();
            bool fromPrevious = previousValidator != null && (latest.configHash == previousConfigHash
                || latest.configHash == previousV1Hash || latest.configHash == previousV1OlderHash);
            bool fromOrdinary4 = IsOrdinary4(latest);
            bool fromOrdinary5 = IsOrdinary5(latest);
            bool fromEarlyLegacy = IsEarlyLegacy(latest);
            var migrationValidator = fromEarlyLegacy ? earlyLegacyValidator : fromOrdinary5 ? ordinary5Validator
                : fromOrdinary4 ? ordinary4Validator : fromPrevious ? previousValidator : validator;
            var migrated = latest.state.version == 1
                ? migrationValidator.MigrateLegacyState(latest.state) : latest.state.Clone();
            if (fromEarlyLegacy || fromOrdinary5 || fromOrdinary4 || fromPrevious)
                migrated = MigrateLevelConfig(migrated, fromEarlyLegacy ? earlyLegacyLevels : fromOrdinary5 ? ordinary5Levels : fromOrdinary4 ? ordinary4Levels : previousLevels);
            long generation = latest.state.version == 1 ? 0 : latest.generation;
            // One selected run is converted once. The two new slots are redundant copies, not two rewards.
            return new[] {
                new CloudSlot { slot = 0, version = 1, generation = checked(generation + 1), configHash = configHash, state = migrated },
                new CloudSlot { slot = 1, version = 1, generation = checked(generation + 2), configHash = configHash, state = migrated.Clone() }
            };
        }
        private bool IsEarlyLegacy(CloudSlot slot) => earlyLegacyValidator != null && slot.state?.version == 1
            && (slot.configHash == EarlyOrdinary1ConfigHash || slot.configHash == EarlyOrdinary3ConfigHash);
        private bool IsOrdinary4(CloudSlot slot) => ordinary4Validator != null
            && slot.state?.version == 1 && slot.configHash == Ordinary4ConfigHash;
        private bool IsOrdinary5(CloudSlot slot) => ordinary5Validator != null
            && slot.state?.version == 1 && slot.configHash == Ordinary5ConfigHash;
        // Log only structural metadata and hashes, never account identities or save contents.
        private string MigrationDiagnostic(CloudSlot slot)
        {
            string source = slot.configHash;
            if (source == null || source.Length != 64 || !source.All(Uri.IsHexDigit)) source = "invalid";
            return " [state=" + slot.state?.version + ", slot=" + slot.slot + ", tutorial=" + tutorial
                + ", sourceConfig=" + source + ", targetConfig=" + configHash
                + ", previous=" + (previousValidator != null) + ", ordinary4=" + (ordinary4Validator != null)
                + ", cfab925=" + (ordinary5Validator != null) + ", early=" + (earlyLegacyValidator != null) + "]";
        }
        private int ConfigRank(CloudSlot slot) => slot.state.version == 1 ? 0 : slot.configHash == configHash ? 2 : 1;
        private RotationRunState MigrateLevelConfig(RotationRunState source, RotationLevelDocument sourceLevels)
        {
            var oldLevel = sourceLevels.levels[source.levelIndex];
            var level = currentLevels.levels[source.levelIndex];
            if (oldLevel.id != level.id) throw new FormatException("关卡身份未登记迁移。");
            bool unchanged = RotationLevelJson.SerializeForGameplay(new RotationLevelDocument { levels = new[] { oldLevel } })
                == RotationLevelJson.SerializeForGameplay(new RotationLevelDocument { levels = new[] { level } });
            if (tutorial || unchanged) { validator.ValidateState(source); return source; }
            bool advance = source.status == RotationRunStatus.LevelComplete;
            var result = validator.BuildLevelStart(source, source.levelIndex + (advance ? 1 : 0), advance);
            if (source.status == RotationRunStatus.Won)
            { result.current = null; result.status = RotationRunStatus.Won; result.legacyVictory = true; }
            result.totalScore = source.totalScore;
            validator.ValidateState(result);
            return result;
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
                state = ReferenceEquals(latest, a) ? stateA : stateB;
                if (!tutorial && UpdateBest(0, state.levelIndex + 1)) store.Save();
                return RotationSaveReadResult.Valid;
            }
            // A storage outage is not corrupt game data. Let the caller retry loading
            // instead of offering to replace a save that could not actually be read.
            catch (IncompatibleSaveException error) { InvalidateSlotValidation(); LastError = error.Message; return RotationSaveReadResult.Incompatible; }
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
                if (!model.TryRevive() || model.Status == RotationRunStatus.Lost)
                { LastError = "复活后仍无法继续，已保留原对局和本次广告资格。"; return false; }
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
        internal bool IsSupportedConfigHash(string value) => value == configHash;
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
                if (e.version != 1 || !IsSupportedConfigHash(e.configHash)) throw new IncompatibleSaveException();
                decoded = Decode(e);
                slotValidation[slot] = new SlotValidation(raw, e);
                return e;
            }
            catch (IncompatibleSaveException) { throw; }
            catch (Exception) { return null; }
        }
        private RotationRunState Decode(Envelope envelope)
        {
            var state = JsonUtility.FromJson<RotationRunState>(envelope.payload);
            if (state != null && state.version > 2) throw new IncompatibleSaveException();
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
