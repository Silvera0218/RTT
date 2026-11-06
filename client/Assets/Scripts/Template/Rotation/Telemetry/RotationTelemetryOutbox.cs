using System;
using System.Collections.Generic;
using UnityEngine;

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
        public int Count => state.pending.Count;
        public string Head => Count == 0 ? null : state.pending[0];

        public RotationTelemetryOutbox(string saved, Action<string> write)
        {
            this.write = write ?? throw new ArgumentNullException(nameof(write));
            state = string.IsNullOrEmpty(saved) ? new State() : JsonUtility.FromJson<State>(saved);
            if (state == null || state.pending == null || state.pending.Exists(string.IsNullOrEmpty))
                throw new FormatException("Invalid telemetry outbox.");
            if (!string.IsNullOrEmpty(state.session))
            {
                var recovered = Copy();
                // Reserve one recovery entry even when the normal queue is full.
                if (!recovered.pending.Contains(recovered.session)) recovered.pending.Add(recovered.session);
                recovered.session = null;
                Commit(recovered);
            }
        }

        public void Enqueue(string data)
        {
            if (string.IsNullOrEmpty(data)) throw new ArgumentException("Empty telemetry envelope.");
            if (state.pending.Contains(data)) return;
            if (Count >= Capacity) throw new InvalidOperationException("Telemetry outbox is full; existing events retained.");
            var next = Copy(); next.pending.Add(data); Commit(next);
        }
        public void Checkpoint(string data)
        {
            var next = Copy(); next.session = data; Commit(next);
        }
        public void EndSession(string data)
        {
            var next = Copy();
            if (!next.pending.Contains(data)) next.pending.Add(data);
            next.session = null;
            Commit(next);
        }
        public void Acknowledge(string data)
        {
            if (Head != data) return;
            var next = Copy(); next.pending.RemoveAt(0); Commit(next);
        }
        private State Copy() => new State { pending = new List<string>(state.pending), session = state.session };
        private void Commit(State next)
        {
            write(JsonUtility.ToJson(next));
            state = next;
        }
    }
}
