using System;
using System.Collections.Generic;
using UnityEngine;
using System.Text;

namespace Rotation.Telemetry
{
    public interface IRotationTelemetrySessionSink
    {
        void CheckpointSession(RotationTelemetryEventData snapshot);
        void EndSession(RotationTelemetryEventData snapshot);
    }

    // One persisted value commits the queue and unfinished session together. Envelopes
    // already contain the original account, timestamp and log_id; retries never rebuild them.
    public sealed class RotationTelemetryOutbox
    {
        private const int Capacity = 2048;
        [Serializable] private sealed class State
        {
            public List<string> pending = new List<string>();
            public string session;
        }
        private State state;
        private readonly Action<string> write;
        private readonly HashSet<string> identities = new HashSet<string>(StringComparer.Ordinal);
        [Serializable] private sealed class Envelope { public string eventJson; }
        [Serializable] private sealed class EventIdentity { public string log_id, event_name; }
        public int Count => state.pending.Count;
        public string Head => Count == 0 ? null : state.pending[0];

        public RotationTelemetryOutbox(string saved, Action<string> write)
        {
            this.write = write ?? throw new ArgumentNullException(nameof(write));
            state = string.IsNullOrEmpty(saved) ? new State() : JsonUtility.FromJson<State>(saved);
            if (state == null || state.pending == null || state.pending.Exists(string.IsNullOrEmpty))
                throw new FormatException("Invalid telemetry outbox.");
            var retained = Copy();
            int removed = retained.pending.RemoveAll(IsClientLogout);
            bool retiredSession = IsClientLogout(retained.session);
            if (retiredSession) retained.session = null;
            if (removed > 0 || retiredSession) Commit(retained);
            foreach (string data in state.pending) identities.Add(Identity(data));
            if (!string.IsNullOrEmpty(state.session))
            {
                var recovered = Copy();
                // Reserve one recovery entry even when the normal queue is full.
                string id = Identity(recovered.session);
                if (!identities.Contains(id)) recovered.pending.Add(recovered.session);
                recovered.session = null;
                Commit(recovered);
                identities.Add(id);
            }
        }

        public void Enqueue(string data)
        {
            if (string.IsNullOrEmpty(data)) throw new ArgumentException("Empty telemetry envelope.");
            if (IsClientLogout(data)) return;
            string id = Identity(data);
            if (identities.Contains(id)) return;
            if (Count >= Capacity) throw new InvalidOperationException("Telemetry outbox is full; existing events retained.");
            var next = Copy(); next.pending.Add(data); Commit(next);
            identities.Add(id);
        }
        public void Checkpoint(string data)
        {
            if (IsClientLogout(data)) return;
            var next = Copy(); next.session = data; Commit(next);
        }
        public void EndSession(string data)
        {
            if (IsClientLogout(data)) return;
            var next = Copy();
            string id = Identity(data);
            if (!identities.Contains(id)) next.pending.Add(data);
            next.session = null;
            Commit(next);
            identities.Add(id);
        }
        public void Acknowledge(string data)
        {
            if (Head != data) return;
            var next = Copy(); next.pending.RemoveAt(0); Commit(next);
            identities.Remove(Identity(data));
        }
        // A rejected event stays durable but cannot monopolize the sending slot.
        public void Defer(string data)
        {
            if (Head != data || Count < 2) return;
            var next = Copy(); next.pending.RemoveAt(0); next.pending.Add(data); Commit(next);
        }
        private State Copy() => new State { pending = new List<string>(state.pending), session = state.session };
        private static bool IsClientLogout(string data)
        {
            if (string.IsNullOrEmpty(data)) return false;
            try
            {
                var envelope = JsonUtility.FromJson<Envelope>(Encoding.UTF8.GetString(Convert.FromBase64String(data)));
                return JsonUtility.FromJson<EventIdentity>(envelope.eventJson)?.event_name == "role_logout";
            }
            catch { return false; } // Do not discard unidentifiable data as part of this migration.
        }
        private static string Identity(string data)
        {
            try
            {
                var envelope = JsonUtility.FromJson<Envelope>(Encoding.UTF8.GetString(Convert.FromBase64String(data)));
                string id = JsonUtility.FromJson<EventIdentity>(envelope.eventJson)?.log_id;
                if (!string.IsNullOrEmpty(id)) return "log:" + id;
            }
            catch { /* Keep legacy/unreadable envelopes available for diagnosis/retry. */ }
            return "data:" + data;
        }
        private void Commit(State next)
        {
            write(JsonUtility.ToJson(next));
            state = next;
        }
    }
}
