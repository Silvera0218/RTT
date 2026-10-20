using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Rotation.Levels;
using UnityEngine;

namespace Rotation.Battle
{
    public interface IRotationBattleLocalStore
    {
        string Read(string key);
        void Write(string key, string value);
        void Flush();
    }

    public sealed class RotationBattlePrefsStore : IRotationBattleLocalStore
    {
        public string Read(string key) => PlayerPrefs.GetString(key, string.Empty);
        public void Write(string key, string value) => PlayerPrefs.SetString(key, value);
        public void Flush() => PlayerPrefs.Save();
    }

    public enum RotationSaveReadResult { Empty, Valid, Incompatible, Damaged }

    /// <summary>Account key is captured at session creation, never resolved again during a write.</summary>
    public sealed class RotationBattleSaveService
    {
        [Serializable]
        private sealed class Envelope
        {
            public int version;
            public long generation;
            public string configHash;
            public string payload;
            public string checksum;
        }
        private readonly IRotationBattleLocalStore store;
        private readonly string key;
        private readonly string configHash;
        private readonly RotationLevelDocument levels;
        private readonly RotationBattleRules rules;
        private readonly RotationItemCatalog catalog;
        public string LastError { get; private set; }
        public int BestTotalScore => int.TryParse(store.Read(key + "BestTotalScore"), NumberStyles.None,
            CultureInfo.InvariantCulture, out int score) ? Math.Max(0, score) : 0;

        public RotationBattleSaveService(IRotationBattleLocalStore store, string fixedAccountKey,
            RotationLevelDocument levels, RotationBattleRules rules, string ruleValues, RotationItemCatalog catalog = null)
        {
            this.store = store ?? throw new ArgumentNullException(nameof(store));
            key = fixedAccountKey + ".Rotation.1003.Battle.v1.";
            this.levels = levels.Clone(); this.rules = rules; this.catalog = catalog;
            configHash = Hash(RotationLevelJson.Serialize(levels) + "\n" + RotationBattleRules.Revision + "\n" + ruleValues);
        }
        public RotationSaveReadResult Read(out RotationRunState state)
        {
            state = null; LastError = null;
            try
            {
                var a = ReadSlot(0, out bool hasA); var b = ReadSlot(1, out bool hasB);
                var latest = a == null ? b : b == null || a.generation >= b.generation ? a : b;
                if (latest == null) return hasA || hasB ? RotationSaveReadResult.Damaged : RotationSaveReadResult.Empty;
                if (latest.version != 1 || latest.configHash != configHash) return RotationSaveReadResult.Incompatible;
                state = Decode(latest);
                if (UpdateBest(state.totalScore)) store.Flush();
                return RotationSaveReadResult.Valid;
            }
            catch (Exception error) { LastError = error.Message; state = null; return RotationSaveReadResult.Damaged; }
        }
        public bool Save(RotationRunState state)
        {
            LastError = null;
            try
            {
                new RotationBattleSimulation(levels, rules, state, catalog);
                var a = ReadSlot(0, out _); var b = ReadSlot(1, out _);
                int slot = a == null ? 0 : b == null ? 1 : a.generation <= b.generation ? 0 : 1;
                long generation = checked(Math.Max(a?.generation ?? 0, b?.generation ?? 0) + 1);
                var envelope = new Envelope { version = 1, generation = generation, configHash = configHash, payload = JsonUtility.ToJson(state) };
                envelope.checksum = Checksum(envelope);
                string encoded = JsonUtility.ToJson(envelope);
                // Decode and validate before touching either persisted slot.
                Decode(envelope);
                UpdateBest(state.totalScore);
                store.Write(key + slot, encoded); store.Flush();
                return true;
            }
            catch (Exception error) { LastError = error.Message; return false; }
        }
        private bool UpdateBest(int score)
        {
            if (score <= BestTotalScore) return false;
            store.Write(key + "BestTotalScore", score.ToString(CultureInfo.InvariantCulture));
            return true;
        }
        private Envelope ReadSlot(int slot, out bool present)
        {
            string raw = store.Read(key + slot); present = !string.IsNullOrEmpty(raw);
            if (!present) return null;
            try
            {
                if (raw.Length > 2 * 1024 * 1024) return null;
                var e = JsonUtility.FromJson<Envelope>(raw);
                if (e == null || e.generation <= 0 || string.IsNullOrEmpty(e.payload) || e.checksum != Checksum(e)) return null;
                // A valid checksum alone must not make a malformed state displace the other slot.
                if (e.version == 1 && e.configHash == configHash) Decode(e);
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
            return new RotationBattleSimulation(levels, rules, state, catalog).Snapshot;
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
