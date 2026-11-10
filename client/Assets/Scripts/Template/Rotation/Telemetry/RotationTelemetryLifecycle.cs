using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Rotation.Telemetry
{
    public sealed class RotationTelemetryLifecycle : MonoBehaviour
    {
        private Action checkpoint;
        private Action<bool> visibility;
        private Action tick;
        private double nextCheckpoint;
        private bool stopped;
#if UNITY_WEBGL && !UNITY_EDITOR
        private delegate void VisibilityCallback(int hidden);
        private static readonly VisibilityCallback HostCallback = OnHostVisibility;
        private static RotationTelemetryLifecycle active;
        [DllImport("__Internal")] private static extern void RotationTelemetryListen(VisibilityCallback callback);
        [DllImport("__Internal")] private static extern void RotationTelemetryUnlisten();
        [AOT.MonoPInvokeCallback(typeof(VisibilityCallback))]
        private static void OnHostVisibility(int hidden)
        {
            if (active != null && !active.stopped) active.ApplyVisibility(hidden != 0);
        }
#endif
        public void Initialize(Action checkpoint, Action<bool> visibility, Action tick = null)
        {
            this.checkpoint = checkpoint;
            this.visibility = visibility;
            this.tick = tick;
#if UNITY_WEBGL && !UNITY_EDITOR
            active = this;
            RotationTelemetryListen(HostCallback);
#endif
        }
        private void ApplyVisibility(bool hidden)
        {
            try { visibility?.Invoke(hidden); }
            catch (Exception error) { Debug.LogWarning("[Rotation.Telemetry] Lifecycle save failed: " + error.GetType().Name); }
        }
        private void Update()
        {
            if (!stopped) tick?.Invoke();
            if (stopped || Time.realtimeSinceStartupAsDouble < nextCheckpoint) return;
            nextCheckpoint = Time.realtimeSinceStartupAsDouble + 15;
            try { checkpoint?.Invoke(); }
            catch (Exception error) { Debug.LogWarning("[Rotation.Telemetry] Periodic save failed: " + error.GetType().Name); }
        }
        public void Stop()
        {
            if (stopped) return;
            stopped = true;
#if UNITY_WEBGL && !UNITY_EDITOR
            if (active == this) { RotationTelemetryUnlisten(); active = null; }
#endif
            checkpoint = null; visibility = null; tick = null;
        }
        private void OnDestroy() => Stop();
    }
}
