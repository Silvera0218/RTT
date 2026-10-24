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
    public sealed class LoginView : MonoBehaviour, IUIViewLifecycle
    {
        [SerializeField] private TMP_InputField accountInput;
        [SerializeField] private Button loginButton;
        private TaskCompletionSource<string> pending;

        public async Task<string> WaitForAccountAsync(string previous, CancellationToken token)
        {
            if (accountInput == null || loginButton == null) throw new InvalidOperationException("LoginView bindings are missing.");
            if (pending != null) throw new InvalidOperationException("LoginView is already waiting.");
            token.ThrowIfCancellationRequested();
            accountInput.text = previous ?? string.Empty;
            accountInput.interactable = true;
            var completion = new TaskCompletionSource<string>();
            pending = completion;
            loginButton.onClick.AddListener(Submit);
            accountInput.onValueChanged.AddListener(OnValueChanged);
            OnValueChanged(accountInput.text);
            try
            {
                using (token.Register(() => completion.TrySetCanceled())) return await completion.Task;
            }
            finally
            {
                // Cancellation can resume after the view's controls have been destroyed.
                // Use Unity's null check so cleanup preserves the original cancellation.
                if (loginButton != null)
                {
                    loginButton.onClick.RemoveListener(Submit);
                    loginButton.interactable = false;
                }
                if (accountInput != null)
                {
                    accountInput.onValueChanged.RemoveListener(OnValueChanged);
                    accountInput.interactable = false;
                }
                pending = null;
            }
        }

        private void OnValueChanged(string value) => loginButton.interactable = !string.IsNullOrWhiteSpace(value);
        private void Submit()
        {
            string account = accountInput.text.Trim();
            if (account.Length == 0) return;
            loginButton.interactable = false;
            pending?.TrySetResult(account);
        }
        public void Unbind() => pending?.TrySetCanceled();
        private void OnDestroy() => Unbind();
    }
}
