using System;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    public enum PauseAction { Continue, ReturnHall, Close }

    [DisallowMultipleComponent]
    public sealed class PauseView : MonoBehaviour, IUIViewLifecycle
    {
        [SerializeField] private Button continueButton, returnButton, closeButton;
        [SerializeField] private Image mask;
        private TaskCompletionSource<PauseAction> pending;

        public void ValidateBindings()
        {
            if (continueButton == null || returnButton == null || closeButton == null || mask == null || !mask.raycastTarget)
                throw new InvalidOperationException("PauseView requires serialized buttons and input mask.");
            foreach (var button in new[] { continueButton, returnButton, closeButton })
                if (button.targetGraphic == null || !button.targetGraphic.raycastTarget)
                    throw new InvalidOperationException("PauseView button raycast missing: " + button.name);
            if (continueButton == returnButton || continueButton == closeButton || returnButton == closeButton)
                throw new InvalidOperationException("PauseView buttons must have distinct bindings.");
        }

        public async Task<PauseAction> WaitForActionAsync(CancellationToken token)
        {
            ValidateBindings(); token.ThrowIfCancellationRequested();
            if (pending != null) throw new InvalidOperationException("PauseView already has a pending action.");
            var request = new TaskCompletionSource<PauseAction>(); pending = request;
            continueButton.onClick.AddListener(Continue);
            returnButton.onClick.AddListener(Return);
            closeButton.onClick.AddListener(Close);
            try { using (token.Register(() => request.TrySetCanceled())) return await request.Task; }
            finally
            {
                continueButton.onClick.RemoveListener(Continue);
                returnButton.onClick.RemoveListener(Return);
                closeButton.onClick.RemoveListener(Close);
                pending = null;
            }
        }
        private void Continue() => pending?.TrySetResult(PauseAction.Continue);
        private void Return() => pending?.TrySetResult(PauseAction.ReturnHall);
        private void Close() => pending?.TrySetResult(PauseAction.Close);
        public void Unbind() => pending?.TrySetCanceled();
        private void OnDisable() => Unbind();
        private void OnDestroy() => Unbind();
    }
}
