using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Rotation.Telemetry
{
    /// <summary>Wait for SDK identity without delaying game login or relabelling stored game accounts.</summary>
    public sealed class RotationSdkIdentitySink : IRotationTelemetrySink, IRotationTelemetrySessionSink, IDisposable
    {
        private readonly IRotationTelemetrySink inner;
        private readonly Func<Task<string>> resolveUserId;
        private readonly Action<string> diagnostic;
        private readonly RotationTelemetryDebugLog debugLog;
        private readonly Func<string, RotationTelemetryPendingStore> openStore;
        private RotationTelemetryPendingStore pending;
        private int generation;
        private string gameAccount, sdkUserId;
        private bool disposed, resolving, draining;
        private double nextResolve;

        public RotationSdkIdentitySink(IRotationTelemetrySink inner, Func<Task<string>> resolveUserId, Action<string> diagnostic,
            RotationTelemetryDebugLog debugLog = null, Func<string, RotationTelemetryPendingStore> openStore = null)
        {
            this.inner = inner ?? throw new ArgumentNullException(nameof(inner));
            this.resolveUserId = resolveUserId ?? throw new ArgumentNullException(nameof(resolveUserId));
            this.diagnostic = diagnostic ?? throw new ArgumentNullException(nameof(diagnostic));
            this.debugLog = debugLog;
            this.openStore = openStore ?? (_ => new RotationTelemetryPendingStore(null, _json => { }));
        }

        public void SetAccount(string accountId)
        {
            if (disposed) return;
            ClearAccount();
            if (string.IsNullOrWhiteSpace(accountId)) return;
            gameAccount = accountId;
            OpenPendingStore();
            resolving = true;
            _ = ResolveAsync(generation);
        }

        private void OpenPendingStore()
        {
            if (pending != null) return;
            pending = openStore(gameAccount);
            debugLog?.Message("identity_pending_recovered", "count=" + pending.Count);
        }

        private async Task ResolveAsync(int current)
        {
            try
            {
                string identity = await resolveUserId();
                if (disposed || current != generation) return;
                if (string.IsNullOrWhiteSpace(identity))
                {
                    Fail("SDK user identity unavailable; gateway events retained for recovery.");
                    return;
                }
                // Match beetle: pfuid remains the game account; eventJson.player_id is SDK ui.
                inner.SetAccount(gameAccount);
                sdkUserId = identity.Trim();
                await DrainAsync(current);
                if (disposed || current != generation) return;
                inner.Flush();
            }
            catch (Exception error)
            {
                if (!disposed && current == generation)
                    Fail("SDK identity binding failed: " + error.GetType().Name);
            }
            finally { if (current == generation) resolving = false; }
        }

        private void Fail(string message)
        {
            debugLog?.Message("identity_pending", "retained_events=" + (pending?.Count ?? 0));
            nextResolve = Time.realtimeSinceStartupAsDouble + 30;
            sdkUserId = null; inner.ClearAccount(); diagnostic(message);
        }

        public void ClearAccount()
        {
            generation++;
            gameAccount = sdkUserId = null; resolving = draining = false; nextResolve = 0;
            pending = null;
            inner.ClearAccount();
        }

        public void Track(RotationTelemetryEventData value) => Submit(value, false);
        public void EndSession(RotationTelemetryEventData value)
        { Submit(value, true); }

        private void Submit(RotationTelemetryEventData value, bool endSession)
        {
            if (disposed || pending == null || string.IsNullOrEmpty(gameAccount))
                throw new InvalidOperationException("Telemetry identity store is unavailable.");
            // Persist before handing off. A failed handoff never consumes this entry.
            pending.Enqueue(value, endSession);
            debugLog?.Event("identity_persisted", value);
            TryDrain();
        }

        public void CheckpointSession(RotationTelemetryEventData value)
        {
            if (disposed || pending == null || string.IsNullOrEmpty(gameAccount)) return;
            if (!string.IsNullOrEmpty(sdkUserId) && !draining && pending.Count == 0)
            {
                if (inner is IRotationTelemetrySessionSink sessions)
                {
                    try { sessions.CheckpointSession(WithIdentity(value)); pending.ClearCheckpoint(); }
                    catch { pending.Checkpoint(value); throw; }
                }
            }
            else pending.Checkpoint(value);
        }

        private async Task DrainAsync(int current)
        {
            if (draining) return;
            draining = true;
            var store = pending;
            try
            {
                int batch = 0;
                while (!disposed && current == generation && store.Count > 0)
                {
                    var entry = store.Head;
                    Send(entry.ToEvent(), entry.endSession);
                    store.RemoveHead();
                    // Large recovered queues must not monopolize the Unity frame.
                    if (++batch % 8 == 0) await Task.Yield();
                }
                if (!disposed && current == generation && inner is IRotationTelemetrySessionSink sessions)
                    store.TransferCheckpoint(value => sessions.CheckpointSession(WithIdentity(value)));
            }
            finally { if (current == generation) draining = false; }
        }
        private void TryDrain()
        {
            if (string.IsNullOrEmpty(sdkUserId) || pending == null) return;
            _ = DrainSafelyAsync(generation);
        }
        private async Task DrainSafelyAsync(int current)
        {
            try { await DrainAsync(current); }
            catch (Exception error) { diagnostic("Telemetry handoff retained for retry: " + error.GetType().Name); }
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

        public void Flush()
        {
            if (disposed) return;
            if (pending == null && !string.IsNullOrEmpty(gameAccount) && Time.realtimeSinceStartupAsDouble >= nextResolve)
            {
                try { OpenPendingStore(); }
                catch (Exception error)
                {
                    nextResolve = Time.realtimeSinceStartupAsDouble + 30;
                    diagnostic("Telemetry identity store opening retained for retry: " + error.GetType().Name);
                }
            }
            if (pending != null && string.IsNullOrEmpty(sdkUserId) && !resolving
                && Time.realtimeSinceStartupAsDouble >= nextResolve)
            { resolving = true; _ = ResolveAsync(generation); }
            TryDrain();
            inner.Flush();
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true; ClearAccount();
            if (inner is IDisposable disposable) disposable.Dispose();
        }
    }
}
