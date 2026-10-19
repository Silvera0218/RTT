using System;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation
{
    [DisallowMultipleComponent]
    public sealed class PopupView : MonoBehaviour, IUIViewLifecycle
    {
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text messageText;
        [SerializeField] private TMP_Text primaryText;
        [SerializeField] private TMP_Text secondaryText;
        [SerializeField] private Button primaryButton;
        [SerializeField] private Button secondaryButton;
        [SerializeField] private Button closeButton;
        private TaskCompletionSource<bool> pending;
        private readonly RotationResourceDiagnostics resources = new RotationResourceDiagnostics("UIPrefab/PopupView");

        public Task<bool> WaitForRetryAsync(string message, bool canEditAccount, CancellationToken token)
            => WaitForChoiceAsync("登录失败", message, "重试", canEditAccount ? "返回修改账号" : null, token);

        public async Task<bool> WaitForChoiceAsync(string title, string message, string primary, string secondary, CancellationToken token)
        {
            if (primaryButton == null) throw new InvalidOperationException("PopupView.primaryButton is required to offer retry/continue.");
            resources.Check(titleText, nameof(titleText)); resources.Check(messageText, nameof(messageText));
            resources.Check(primaryText, nameof(primaryText)); resources.Check(secondaryText, nameof(secondaryText));
            resources.Check(secondaryButton, nameof(secondaryButton)); resources.Check(closeButton, nameof(closeButton));
            token.ThrowIfCancellationRequested();
            if (pending != null) throw new InvalidOperationException("PopupView already has a pending choice.");
            if (titleText != null) titleText.text = title;
            if (messageText != null) messageText.text = message;
            if (primaryText != null) primaryText.text = primary;
            if (secondaryText != null) secondaryText.text = secondary ?? string.Empty;
            if (secondaryButton != null) secondaryButton.gameObject.SetActive(!string.IsNullOrEmpty(secondary));
            if (closeButton != null) closeButton.gameObject.SetActive(!string.IsNullOrEmpty(secondary));
            var completion = new TaskCompletionSource<bool>();
            pending = completion;
            primaryButton.onClick.AddListener(Retry);
            if (secondaryButton != null) secondaryButton.onClick.AddListener(Edit);
            if (closeButton != null) closeButton.onClick.AddListener(Edit);
            try
            {
                using (token.Register(() => completion.TrySetCanceled())) return await completion.Task;
            }
            finally
            {
                primaryButton.onClick.RemoveListener(Retry);
                if (secondaryButton != null) secondaryButton.onClick.RemoveListener(Edit);
                if (closeButton != null) closeButton.onClick.RemoveListener(Edit);
                pending = null;
            }
        }
        private void Retry() => pending?.TrySetResult(true);
        private void Edit() => pending?.TrySetResult(false);
        public void Unbind() => pending?.TrySetCanceled();
        private void OnDestroy() => Unbind();
    }
}
