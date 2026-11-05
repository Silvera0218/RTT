using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGameKit.UI
{
    [DisallowMultipleComponent]
    public sealed class LoadingView : MonoBehaviour, IUIViewLifecycle
    {
        [SerializeField] private Slider progressSlider = null;
        [SerializeField] private TMP_Text statusText = null;
        [SerializeField] private GameObject failurePanel = null;
        [SerializeField] private TMP_Text failureText = null;
        [SerializeField] private Button retryButton = null;
        [SerializeField] private Button editAccountButton = null;
        private readonly List<TaskCompletionSource<bool>> presentationWaiters = new List<TaskCompletionSource<bool>>();
        private TaskCompletionSource<bool> retryCompletion;
        private bool missingSliderReported;

        public void ValidateStartupBindings()
        {
            if (progressSlider == null || failurePanel == null || failureText == null
                || retryButton == null || editAccountButton == null)
                throw new InvalidOperationException("Built-in LoadingView is missing its progress or recovery bindings.");
        }

        public void Show()
        {
            if (!gameObject.activeSelf) SetProgress(0f, string.Empty);
            gameObject.SetActive(true);
            if (failurePanel != null) failurePanel.SetActive(false);
        }

        public async Task<bool> WaitForRetryAsync(string title, string message, bool canEditAccount, CancellationToken token)
        {
            ValidateStartupBindings();
            token.ThrowIfCancellationRequested();
            if (retryCompletion != null) throw new InvalidOperationException("LoadingView already has a pending retry.");
            Show();
            failureText.text = title + "\n\n" + message;
            failurePanel.SetActive(true);
            editAccountButton.gameObject.SetActive(canEditAccount);
            var completion = new TaskCompletionSource<bool>();
            retryCompletion = completion;
            retryButton.onClick.AddListener(Retry);
            editAccountButton.onClick.AddListener(EditAccount);
            try
            {
                using (token.Register(() => completion.TrySetCanceled())) return await completion.Task;
            }
            finally
            {
                if (retryButton != null) retryButton.onClick.RemoveListener(Retry);
                if (editAccountButton != null) editAccountButton.onClick.RemoveListener(EditAccount);
                retryCompletion = null;
                if (failurePanel != null) failurePanel.SetActive(false);
            }
        }

        public async Task WaitForPresentationAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!isActiveAndEnabled) return;
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            presentationWaiters.Add(completion);
            Coroutine routine = StartCoroutine(WaitForPresentation(completion));
            try
            {
                using (token.Register(() => completion.TrySetCanceled()))
                    await MiniGameKit.Core.LoadingOperation.WaitAsync(completion.Task, "FirstPresentation", token, 15);
            }
            finally
            {
                if (this != null && routine != null) StopCoroutine(routine);
                completion.TrySetCanceled();
                presentationWaiters.Remove(completion);
            }
        }

        private static IEnumerator WaitForPresentation(TaskCompletionSource<bool> completion)
        {
            // EndOfFrame can stop in editor/batch views. Two player-loop turns give Canvas a render
            // opportunity without making startup depend on that special yield instruction.
            Canvas.ForceUpdateCanvases();
            yield return null;
            yield return null;
            completion.TrySetResult(true);
        }

        private void Retry() => retryCompletion?.TrySetResult(true);
        private void EditAccount() => retryCompletion?.TrySetResult(false);

        private void OnDisable()
        {
            retryCompletion?.TrySetCanceled();
            foreach (var waiter in presentationWaiters.ToArray()) waiter.TrySetCanceled();
        }

        public void SetProgress(float progress, string status)
        {
            if (progressSlider == null)
            {
                if (!missingSliderReported) { missingSliderReported = true; Debug.LogError("[UI.Resource] LoadingView/progressSlider is missing; progress bar skipped.", this); }
            }
            else progressSlider.SetValueWithoutNotify(Mathf.Clamp01(progress));
            // Product loading art can intentionally contain only the progress bar.
            if (statusText != null) statusText.text = status ?? string.Empty;
        }

        public void Unbind()
        {
        }
    }
}
