using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Rotation.Telemetry
{
    /// <summary>Opt-in event diagnostics. Never logs signed envelopes, credentials or raw server replies.</summary>
    public sealed class RotationTelemetryDebugLog
    {
        private readonly Action<string> write;
        public RotationTelemetryDebugLog(Action<string> write) { this.write = write; }

        public void Event(string stage, RotationTelemetryEventData value)
        {
            try { Message(stage, "eventJson=" + RotationTelemetryPayloadBuilder.JsonObject(value.Properties)); }
            catch { /* Debug output must not change delivery behavior. */ }
        }

        public void Envelope(string stage, string encoded, string status = "")
        {
            try
            {
                // Decode only for diagnostics, including events recovered from a previous launch.
                var envelope = JsonUtility.FromJson<EnvelopeFields>(Encoding.UTF8.GetString(Convert.FromBase64String(encoded)));
                if (stage == "sending")
                {
                    Message("identity", RotationTelemetryPayloadBuilder.JsonObject(new Dictionary<string, object>
                    {
                        { "game_account_id", envelope.pfuid }, { "game_id", envelope.g },
                        { "platform_id", envelope.pfid }, { "channel_app_id", envelope.spfid },
                        { "log_id", JsonUtility.FromJson<EventFields>(envelope.eventJson).log_id }
                    }));
                    Message(stage, "eventJson=" + envelope.eventJson);
                }
                else
                {
                    var fields = JsonUtility.FromJson<EventFields>(envelope.eventJson);
                    Message(stage, RotationTelemetryPayloadBuilder.JsonObject(new Dictionary<string, object>
                    {
                        { "event_name", fields.event_name }, { "log_id", fields.log_id }, { "status", status }
                    }));
                }
            }
            catch { Message(stage, "event_decode_failed"); }
        }

        public void Message(string stage, string message)
        {
            try { write?.Invoke("[Rotation.Telemetry.Debug] stage=" + stage + " " + message); }
            catch { /* Logging is best effort. */ }
        }

        [Serializable] private sealed class EnvelopeFields { public string eventJson, pfuid, g, pfid, spfid; }
        [Serializable] private sealed class EventFields { public string event_name, log_id; }
    }
}
