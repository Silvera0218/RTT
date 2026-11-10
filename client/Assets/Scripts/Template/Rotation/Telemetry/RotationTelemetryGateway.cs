using LocalPrefs = MiniGameKit.Core.PersistentPlayerPrefs;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace Rotation.Telemetry
{
    public readonly struct RotationTelemetryGatewayEnvelope
    {
        public RotationTelemetryGatewayEnvelope(string data, string eventJson) { Data = data; EventJson = eventJson; }
        public string Data { get; }
        public string EventJson { get; }
    }

    public static class RotationTelemetryPayloadBuilder
    {
        public static RotationTelemetryGatewayEnvelope Build(RotationTelemetryGatewayConfiguration config,
            string accountId, RotationTelemetryEventData telemetryEvent, string lifeId, string timestamp, string deviceId)
        {
            if (!config.IsEnabled) throw new InvalidOperationException("Telemetry gateway is disabled.");
            if (!config.TryValidate(out string error)) throw new InvalidOperationException(error);
            string eventJson = JsonObject(telemetryEvent.Properties);
            var fields = new SortedDictionary<string, string>(StringComparer.Ordinal)
            {
                { "g", config.MiddlewareAppId.ToString(CultureInfo.InvariantCulture) },
                { "pfid", config.PlatformChannelId.ToString(CultureInfo.InvariantCulture) },
                { "cid", config.AdvertisingChannelId.ToString(CultureInfo.InvariantCulture) },
                { "sid", config.AdvertisingSubChannelId.ToString(CultureInfo.InvariantCulture) },
                { "spfid", config.ChannelAppId }, { "lifeid", lifeId }, { "pfuid", accountId },
                { "bn", config.ProductionBatch }, { "v", config.MiddlewareVersion }, { "ts", timestamp },
                { "dn", deviceId ?? string.Empty }, { "eventJson", eventJson },
                { "cpRoleId", StringValue(telemetryEvent.Properties, "role_cp_id") },
                { "roleName", StringValue(telemetryEvent.Properties, "role_name") },
                { "roleLevel", config.RoleLevel.ToString(CultureInfo.InvariantCulture) },
                { "roleVipLevel", config.RoleVipLevel.ToString(CultureInfo.InvariantCulture) }, { "combatPower", "0" },
                { "cpServerId", config.ServerId.ToString(CultureInfo.InvariantCulture) }, { "cpServername", config.ServerName },
            };
            string signatureSource = string.Empty;
            foreach (KeyValuePair<string, string> pair in fields)
            {
                if (signatureSource.Length > 0) signatureSource += "&";
                signatureSource += pair.Key + "=" + (pair.Value ?? string.Empty);
            }
            fields.Add("sn", Md5Upper(signatureSource + config.GameKey));
            string outer = JsonObject(fields);
            return new RotationTelemetryGatewayEnvelope(Convert.ToBase64String(Encoding.UTF8.GetBytes(outer)), eventJson);
        }

        public static string CreateLifeId(string deviceId, int middlewareAppId, string timestamp)
            => Md5Upper((deviceId ?? string.Empty) + middlewareAppId.ToString(CultureInfo.InvariantCulture) + (timestamp ?? string.Empty));

        private static string StringValue(IReadOnlyDictionary<string, object> values, string key)
        {
            return values != null && values.TryGetValue(key, out object value) ? Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty : string.Empty;
        }

        internal static string JsonObject(IEnumerable<KeyValuePair<string, object>> values)
        {
            var ordered = new SortedDictionary<string, object>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, object> pair in values) ordered[pair.Key] = pair.Value;
            StringBuilder result = new StringBuilder("{"); bool first = true;
            foreach (KeyValuePair<string, object> pair in ordered)
            {
                if (!first) result.Append(','); first = false;
                result.Append(JsonString(pair.Key)).Append(':').Append(JsonValue(pair.Value));
            }
            return result.Append('}').ToString();
        }

        private static string JsonObject(IEnumerable<KeyValuePair<string, string>> values)
        {
            StringBuilder result = new StringBuilder("{"); bool first = true;
            foreach (KeyValuePair<string, string> pair in values)
            {
                if (!first) result.Append(','); first = false;
                result.Append(JsonString(pair.Key)).Append(':').Append(JsonString(pair.Value));
            }
            return result.Append('}').ToString();
        }

        private static string JsonValue(object value)
        {
            if (value == null) return "null";
            if (value is string text) return JsonString(text);
            if (value is bool boolean) return boolean ? "true" : "false";
            if (value is DateTime time) return JsonString((time.Kind == DateTimeKind.Unspecified ? time : time.ToUniversalTime()).ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture));
            if (value is DateTimeOffset offset) return JsonString(offset.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture));
            if (value is IDictionary dictionary)
            {
                var map = new SortedDictionary<string, object>(StringComparer.Ordinal);
                foreach (DictionaryEntry item in dictionary) map[Convert.ToString(item.Key, CultureInfo.InvariantCulture)] = item.Value;
                return JsonObject(map);
            }
            if (value is IEnumerable enumerable && !(value is byte[]))
            {
                StringBuilder array = new StringBuilder("["); bool first = true;
                foreach (object item in enumerable) { if (!first) array.Append(','); first = false; array.Append(JsonValue(item)); }
                return array.Append(']').ToString();
            }
            if (value.GetType().IsEnum) return Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
            if (value is IFormattable formattable) return formattable.ToString(null, CultureInfo.InvariantCulture);
            return JsonString(Convert.ToString(value, CultureInfo.InvariantCulture));
        }

        private static string JsonString(string value)
        {
            if (value == null) return "null";
            StringBuilder result = new StringBuilder(value.Length + 2).Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': result.Append("\\\""); break;
                    case '\\': result.Append("\\\\"); break;
                    case '\b': result.Append("\\b"); break;
                    case '\f': result.Append("\\f"); break;
                    case '\n': result.Append("\\n"); break;
                    case '\r': result.Append("\\r"); break;
                    case '\t': result.Append("\\t"); break;
                    default:
                        if (c < ' ') result.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else result.Append(c);
                        break;
                }
            }
            return result.Append('"').ToString();
        }

        private static string Md5Upper(string value)
        {
            using (MD5 md5 = MD5.Create())
            {
                byte[] digest = md5.ComputeHash(Encoding.UTF8.GetBytes(value ?? string.Empty));
                StringBuilder result = new StringBuilder(digest.Length * 2);
                for (int i = 0; i < digest.Length; i++) result.Append(digest[i].ToString("X2", CultureInfo.InvariantCulture));
                return result.ToString();
            }
        }
    }

    public sealed class RotationTelemetryGatewaySink : IRotationTelemetrySink, IRotationTelemetrySessionSink, IDisposable
    {
        private readonly RotationTelemetryGatewayConfiguration config;
        private RotationTelemetryOutbox outbox;
        private readonly string storageKey;
        private readonly string deviceId;
        private readonly string lifeId;
        private readonly Action<string> diagnostic;
        private readonly RotationTelemetryDebugLog debugLog;
        private string accountId = string.Empty;
        private bool sending;
        private bool disposed;
        private double nextAttempt;
        private int failures;
        private UnityWebRequest activeRequest;
        [Serializable] private sealed class Reply { public int code; }

        public RotationTelemetryGatewaySink(RotationTelemetryGatewayConfiguration config, Action<string> diagnostic,
            RotationTelemetryDebugLog debugLog = null)
        {
            this.config = config ?? throw new ArgumentNullException(nameof(config));
            this.diagnostic = diagnostic ?? throw new ArgumentNullException(nameof(diagnostic));
            this.debugLog = debugLog;
            deviceId = string.IsNullOrWhiteSpace(UnityEngine.SystemInfo.deviceUniqueIdentifier) ? Guid.NewGuid().ToString("N") : UnityEngine.SystemInfo.deviceUniqueIdentifier;
            lifeId = RotationTelemetryPayloadBuilder.CreateLifeId(deviceId, config.MiddlewareAppId, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
            storageKey = "Rotation.Telemetry.Outbox.v1." + RotationTelemetryPayloadBuilder.CreateLifeId(
                config.Endpoint + "|" + config.PlatformChannelId + "|" + config.ChannelAppId, config.MiddlewareAppId, "outbox");
            // A temporary read failure must not permanently replace this sink with a
            // disabled sink. Track/Flush will retry opening the same untouched store.
            try { OpenOutbox(); }
            catch (Exception error) { diagnostic("Telemetry outbox opening deferred: " + error.GetType().Name); }
        }

        private void OpenOutbox()
        {
            if (outbox != null) return;
            outbox = new RotationTelemetryOutbox(LocalPrefs.GetString(storageKey, string.Empty), json =>
            { LocalPrefs.SetString(storageKey, json); LocalPrefs.Save(); });
            debugLog?.Message("outbox_opened", "pending=" + outbox.Count + " endpoint=" + config.Endpoint
                + " game=" + config.MiddlewareAppId + " platform=" + config.PlatformChannelId);
        }

        public void SetAccount(string value) { accountId = value == null ? string.Empty : value.Trim(); }
        public void ClearAccount() { accountId = string.Empty; }
        public void Track(RotationTelemetryEventData telemetryEvent)
        {
            if (disposed || string.IsNullOrWhiteSpace(accountId))
                throw new InvalidOperationException("Telemetry gateway account unavailable.");
            OpenOutbox();
            RotationTelemetryGatewayEnvelope envelope = RotationTelemetryPayloadBuilder.Build(config, accountId, telemetryEvent, lifeId,
                new DateTimeOffset(telemetryEvent.EventTimeUtc).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), deviceId);
            outbox.Enqueue(envelope.Data);
            debugLog?.Event("queued", telemetryEvent);
            StartWorker();
        }
        private string BuildEnvelope(RotationTelemetryEventData value) => RotationTelemetryPayloadBuilder.Build(config,
            accountId, value, lifeId, new DateTimeOffset(value.EventTimeUtc).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), deviceId).Data;
        public void CheckpointSession(RotationTelemetryEventData snapshot)
        {
            if (disposed || string.IsNullOrWhiteSpace(accountId)) return;
            OpenOutbox(); outbox.Checkpoint(BuildEnvelope(snapshot));
        }
        public void EndSession(RotationTelemetryEventData snapshot)
        {
            if (disposed || string.IsNullOrWhiteSpace(accountId)) return;
            OpenOutbox();
            outbox.EndSession(BuildEnvelope(snapshot));
            StartWorker();
        }
        public void Flush() { StartWorker(); }
        public void Dispose() { disposed = true; activeRequest?.Abort(); }

        private void StartWorker()
        {
            if (disposed || sending || Time.realtimeSinceStartupAsDouble < nextAttempt) return;
            try { OpenOutbox(); }
            catch (Exception error)
            {
                nextAttempt = Time.realtimeSinceStartupAsDouble + 30;
                diagnostic("Telemetry outbox opening retained for retry: " + error.GetType().Name);
                return;
            }
            if (outbox.Count == 0) return;
            sending = true;
            _ = ProcessQueueAsync();
        }

        private async Task ProcessQueueAsync()
        {
            bool deferred = false;
            try
            {
                // Visit each queued event at most once per pass, including rejected ones.
                int remaining = Math.Min(32, outbox.Count);
                while (!disposed && outbox.Count > 0 && remaining-- > 0)
                {
                    string data = outbox.Head;
                    debugLog?.Envelope("sending", data);
                    bool accepted = false;
                    bool responseReceived = false;
                    try
                    {
                        using (var request = UnityWebRequest.Post(config.Endpoint, new Dictionary<string, string> { { "data", data } }))
                        {
                            activeRequest = request;
                            request.timeout = 15;
                            request.downloadHandler = new DownloadHandlerBuffer();
                            var operation = request.SendWebRequest();
                            while (!operation.isDone && !disposed) await Task.Yield();
                            if (disposed) return;
                            responseReceived = request.result == UnityWebRequest.Result.Success;
                            int? code = request.result == UnityWebRequest.Result.Success
                                ? JsonUtility.FromJson<Reply>(request.downloadHandler.text)?.code : null;
                            accepted = request.result == UnityWebRequest.Result.Success && code == 200;
                            debugLog?.Envelope(accepted ? "accepted" : "retry_pending", data,
                                "http=" + request.responseCode + " result=" + request.result + " code=" + (code?.ToString() ?? "unavailable"));
                        }
                        if (accepted) outbox.Acknowledge(data);
                    }
                    catch (Exception exception)
                    {
                        debugLog?.Envelope("retry_pending", data, exception.GetType().Name);
                        diagnostic("Rotation telemetry retained for retry: " + exception.GetType().Name); accepted = false;
                    }
                    finally { activeRequest = null; }
                    if (!accepted)
                    {
                        deferred = true;
                        outbox.Defer(data);
                        diagnostic("Rotation telemetry not acknowledged; persisted event retained for retry.");
                        if (!responseReceived) break;
                    }
                }
            }
            catch (Exception error)
            {
                deferred = true;
                diagnostic("Telemetry queue retained: " + error.GetType().Name);
            }
            finally
            {
                if (deferred)
                {
                    failures = Math.Min(4, failures + 1);
                    nextAttempt = Time.realtimeSinceStartupAsDouble + 15 * (1 << (failures - 1));
                }
                else { failures = 0; nextAttempt = 0; }
                sending = false;
                if (!deferred && !disposed) StartWorker();
            }
        }
    }

    public sealed class RotationDisabledTelemetrySink : IRotationTelemetrySink
    {
        public void SetAccount(string accountId) { }
        public void ClearAccount() { }
        public void Track(RotationTelemetryEventData telemetryEvent) { }
        public void Flush() { }
    }
}
