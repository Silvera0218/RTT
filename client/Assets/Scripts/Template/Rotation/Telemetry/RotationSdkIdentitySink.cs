using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Rotation.Telemetry
{
    /// <summary>Wait for SDK identity without delaying game login or relabelling stored game accounts.</summary>
    public sealed class RotationSdkIdentitySink : IRotationTelemetrySink, IRotationTelemetrySessionSink, IDisposable
    {
        private readonly IRotationTelemetrySink inner;
        private readonly Func<Task<string>> resolveUserId;
        private readonly Action<string> diagnostic;
        private readonly RotationTelemetryDebugLog debugLog;
        private readonly Queue<Pending> pending = new Queue<Pending>();
        private RotationTelemetryEventData? checkpoint;
        private int generation;
        private string gameAccount, sdkUserId;
        private bool disposed, failed;

        public RotationSdkIdentitySink(IRotationTelemetrySink inner, Func<Task<string>> resolveUserId, Action<string> diagnostic,
            RotationTelemetryDebugLog debugLog = null)
        {
            this.inner = inner ?? throw new ArgumentNullException(nameof(inner));
            this.resolveUserId = resolveUserId ?? throw new ArgumentNullException(nameof(resolveUserId));
            this.diagnostic = diagnostic ?? throw new ArgumentNullException(nameof(diagnostic));
            this.debugLog = debugLog;
        }

        public void SetAccount(string accountId)
        {
            if (disposed) return;
            ClearAccount();
            if (string.IsNullOrWhiteSpace(accountId)) return;
            gameAccount = accountId;
            _ = ResolveAsync(generation);
        }

        private async Task ResolveAsync(int current)
        {
            try
            {
                string identity = await resolveUserId();
                if (disposed || current != generation) return;
                if (string.IsNullOrWhiteSpace(identity))
                {
                    Fail("SDK user identity unavailable; gateway events skipped for this account session.");
                    return;
                }
                // Match beetle: pfuid remains the game account; eventJson.player_id is SDK ui.
                inner.SetAccount(gameAccount);
                sdkUserId = identity.Trim();
                while (pending.Count > 0)
                {
                    Pending item = pending.Dequeue();
                    Send(item.Value, item.EndSession);
                }
                if (checkpoint.HasValue && inner is IRotationTelemetrySessionSink sessions)
                    sessions.CheckpointSession(WithIdentity(checkpoint.Value));
                checkpoint = null;
                inner.Flush();
            }
            catch (Exception error)
            {
                if (!disposed && current == generation)
                    Fail("SDK identity binding failed: " + error.GetType().Name);
            }
        }

        private void Fail(string message)
        {
            debugLog?.Message("identity_failed", "pending_events_discarded=" + pending.Count);
            failed = true; pending.Clear(); checkpoint = null; sdkUserId = null; inner.ClearAccount(); diagnostic(message);
        }

        public void ClearAccount()
        {
            generation++;
            gameAccount = sdkUserId = null; failed = false;
            pending.Clear(); checkpoint = null;
            inner.ClearAccount();
        }

        public void Track(RotationTelemetryEventData value) => Submit(value, false);
        public void EndSession(RotationTelemetryEventData value)
        { checkpoint = null; Submit(value, true); }

        private void Submit(RotationTelemetryEventData value, bool endSession)
        {
            if (disposed || failed || string.IsNullOrEmpty(gameAccount))
            { debugLog?.Event("skipped_identity_unavailable", value); return; }
            if (!string.IsNullOrEmpty(sdkUserId)) { Send(value, endSession); return; }
            if (pending.Count >= 128)
            { debugLog?.Event("skipped_identity_queue_full", value); diagnostic("Gateway identity queue is full; event skipped."); return; }
            pending.Enqueue(new Pending(Copy(value), endSession));
            debugLog?.Event("waiting_sdk_identity", value);
        }

        public void CheckpointSession(RotationTelemetryEventData value)
        {
            if (disposed || failed || string.IsNullOrEmpty(gameAccount)) return;
            if (!string.IsNullOrEmpty(sdkUserId))
            {
                if (inner is IRotationTelemetrySessionSink sessions) sessions.CheckpointSession(WithIdentity(value));
            }
            else checkpoint = Copy(value); // Only keep the most recent checkpoint while identity is pending.
        }

        private void Send(RotationTelemetryEventData value, bool endSession)
        {
            value = WithIdentity(value);
            if (endSession && inner is IRotationTelemetrySessionSink sessions) sessions.EndSession(value);
            else inner.Track(value);
        }

        private RotationTelemetryEventData WithIdentity(RotationTelemetryEventData value)
        {
            value = Copy(value);
            value.Properties["player_id"] = sdkUserId;
            return value;
        }
        private static RotationTelemetryEventData Copy(RotationTelemetryEventData value)
            => new RotationTelemetryEventData(value.EventName, new Dictionary<string, object>(value.Properties), value.EventTimeUtc);

        public void Flush() { if (!disposed) inner.Flush(); }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true; ClearAccount();
            if (inner is IDisposable disposable) disposable.Dispose();
        }
        private readonly struct Pending
        {
            public Pending(RotationTelemetryEventData value, bool endSession) { Value = value; EndSession = endSession; }
            public RotationTelemetryEventData Value { get; }
            public bool EndSession { get; }
        }
    }
}
