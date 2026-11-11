using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Rotation.Telemetry
{
    // Unsigned snapshots wait for SDK identity. Storage is scoped to the game account
    // and gateway configuration; never bind an old account's events to a new SDK user.
    public sealed class RotationTelemetryPendingStore
    {
        [Serializable] public sealed class Field
        {
            public string key, kind, value;
        }
        [Serializable] public sealed class Entry
        {
            public string name, utc;
            public bool endSession;
            public List<Field> fields = new List<Field>();

            public RotationTelemetryEventData ToEvent()
            {
                var values = new Dictionary<string, object>(StringComparer.Ordinal);
                foreach (var field in fields)
                {
                    object value;
                    switch (field.kind)
                    {
                        case "null": value = null; break;
                        case "bool": value = bool.Parse(field.value); break;
                        case "int": value = long.Parse(field.value, CultureInfo.InvariantCulture); break;
                        case "number": value = double.Parse(field.value, CultureInfo.InvariantCulture); break;
                        case "date": value = DateTime.Parse(field.value, CultureInfo.InvariantCulture,
                            DateTimeStyles.RoundtripKind); break;
                        case "string": value = field.value; break;
                        default: throw new FormatException("Unknown telemetry field type.");
                    }
                    values.Add(field.key, value);
                }
                return new RotationTelemetryEventData(name, values,
                    DateTime.Parse(utc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));
            }

            public static Entry FromEvent(RotationTelemetryEventData value, bool endSession)
            {
                var entry = new Entry { name = value.EventName, utc = value.EventTimeUtc.ToString("O"), endSession = endSession };
                foreach (var pair in value.Properties)
                {
                    var field = new Field { key = pair.Key };
                    object item = pair.Value;
                    if (item == null) field.kind = "null";
                    else if (item is string text) { field.kind = "string"; field.value = text; }
                    else if (item is DateTime date) { field.kind = "date"; field.value = date.ToString("O"); }
                    else if (item is bool flag) { field.kind = "bool"; field.value = flag.ToString(); }
                    else if (item is int || item is long || item is short || item is byte)
                    { field.kind = "int"; field.value = Convert.ToString(item, CultureInfo.InvariantCulture); }
                    else if (item is float || item is double || item is decimal)
                    { field.kind = "number"; field.value = Convert.ToString(item, CultureInfo.InvariantCulture); }
                    else throw new ArgumentException("Unsupported telemetry snapshot field type.");
                    entry.fields.Add(field);
                }
                return entry;
            }
        }
        [Serializable] private sealed class State
        {
            public List<Entry> pending = new List<Entry>();
            public Entry checkpoint;
        }
        private State state;
        private readonly Action<string> write;
        public int Count => state.pending.Count;
        public Entry Head => Count == 0 ? null : state.pending[0];

        public RotationTelemetryPendingStore(string saved, Action<string> write)
        {
            this.write = write ?? throw new ArgumentNullException(nameof(write));
            state = string.IsNullOrEmpty(saved) ? new State() : JsonUtility.FromJson<State>(saved);
            if (state?.pending == null) throw new FormatException("Invalid pending telemetry store.");
            // Retire legacy client logout before parsing it: only the server reports
            // session closure. Keep every other event's original payload and identity.
            var retained = Copy();
            int removed = retained.pending.RemoveAll(entry => entry != null && entry.name == "role_logout");
            bool retiredCheckpoint = retained.checkpoint != null && retained.checkpoint.name == "role_logout";
            if (retiredCheckpoint) retained.checkpoint = null;
            if (removed > 0 || retiredCheckpoint) Commit(retained);
            foreach (var entry in state.pending) entry.ToEvent();
            // Unity serializes inline class nulls as objects with default fields.
            // A cleared checkpoint can therefore reload with utc=""; it is not an
            // event and must not reach DateTime.Parse. Only accept the entirely
            // empty sentinel, leaving malformed real events untouched for diagnosis.
            if (IsEmptyCheckpoint(state.checkpoint)) state.checkpoint = null;
            if (state.checkpoint != null)
            {
                state.checkpoint.ToEvent();
                var next = Copy(); next.pending.Add(next.checkpoint); next.checkpoint = null; Commit(next);
            }
        }

        private static bool IsEmptyCheckpoint(Entry entry) => entry != null
            && string.IsNullOrEmpty(entry.name) && string.IsNullOrEmpty(entry.utc)
            && !entry.endSession && (entry.fields == null || entry.fields.Count == 0);

        public void Enqueue(RotationTelemetryEventData value, bool endSession)
        {
            if (value.EventName == "role_logout") return;
            string logId = value.Properties.TryGetValue("log_id", out var id) ? id as string : null;
            if (!string.IsNullOrEmpty(logId) && state.pending.Exists(entry => entry.fields.Exists(
                field => field.key == "log_id" && field.value == logId))) return;
            if (Count >= 2048) throw new InvalidOperationException("Pending telemetry store is full; stored events retained.");
            var next = Copy(); next.pending.Add(Entry.FromEvent(value, endSession));
            if (endSession) next.checkpoint = null;
            Commit(next);
        }
        public void Checkpoint(RotationTelemetryEventData value)
        { if (value.EventName == "role_logout") return; var next = Copy(); next.checkpoint = Entry.FromEvent(value, true); Commit(next); }
        public void RemoveHead()
        { if (Count == 0) return; var next = Copy(); next.pending.RemoveAt(0); Commit(next); }
        public void ClearCheckpoint()
        { if (state.checkpoint == null) return; var next = Copy(); next.checkpoint = null; Commit(next); }
        public void TransferCheckpoint(Action<RotationTelemetryEventData> accept)
        {
            if (state.checkpoint == null) return;
            accept(state.checkpoint.ToEvent());
            ClearCheckpoint();
        }
        private State Copy() => new State { pending = new List<Entry>(state.pending), checkpoint = state.checkpoint };
        private void Commit(State next) { write(JsonUtility.ToJson(next)); state = next; }
    }
}
