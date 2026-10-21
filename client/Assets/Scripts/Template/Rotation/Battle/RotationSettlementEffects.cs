using System;
using MiniGameKit.Effects;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    [DisallowMultipleComponent]
    public sealed class RotationSettlementEffects : MonoBehaviour
    {
        [SerializeField] private RectTransform successAnchor, failAnchor;
        [SerializeField] private Graphic[] successArtwork, failArtwork;
        private IUIEffectService service;
        private bool rendered;
        private bool focused = true, applicationPaused;
        private void Awake() { focused = Application.isFocused; }
        public void ValidateBindings()
        {
            if (successAnchor == null || failAnchor == null) throw new InvalidOperationException("Settlement effect anchors are missing.");
        }
        public void Bind(IUIEffectService owner) { Unbind(); service = owner; }
        public void Render(bool success)
        {
            ValidateBindings();
            if (rendered || service == null) return;
            var anchor = success ? successAnchor : failAnchor;
            rendered = service.TryPlay(success ? RotationEffects.Success : RotationEffects.Fail,
                new UIEffectRequest(anchor, Vector2.zero, anchor.rect.size, this), out _);
            if (rendered) SetArtwork(success ? successArtwork : failArtwork, false);
            SynchronizePause();
        }
        private static void SetArtwork(Graphic[] artwork, bool enabled)
        { if (artwork != null) foreach (var graphic in artwork) if (graphic != null) graphic.enabled = enabled; }
        public void Unbind()
        { service?.ReturnOwner(this); service = null; rendered = false; SetArtwork(successArtwork, true); SetArtwork(failArtwork, true); }
        private void SynchronizePause() { service?.SetOwnerPaused(this, !focused || applicationPaused); }
        private void OnApplicationFocus(bool value) { focused = value; SynchronizePause(); }
        private void OnApplicationPause(bool value) { applicationPaused = value; SynchronizePause(); }
        private void OnDisable() { Unbind(); }
    }
}
