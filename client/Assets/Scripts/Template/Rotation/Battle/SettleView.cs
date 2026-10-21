using System;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Ads;
using MiniGameKit.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    [DisallowMultipleComponent]
    public sealed class SettleView : MonoBehaviour, IUIViewLifecycle
    {
        [SerializeField] private GameObject successPanel, failPanel;
        [SerializeField] private RotationSettlementEffects effects;
        public RotationSettlementEffects Effects => effects;
        [SerializeField] private Button nextLevelButton, returnButton, failReturnButton, restartButton, adButton;
        [SerializeField] private TMP_Text coinCount, reasonText, currentScore, historyScore, currentLevel, extraCount;
        [SerializeField] private Image background;
        [SerializeField] private GameObject[] coinDisplays;
        [SerializeField] private UISafeAreaAdapter safeArea;
        [SerializeField] private RewardedAdSettings adSettings;
        private readonly CancellationTokenSource closed = new CancellationTokenSource();
        private TaskCompletionSource<SettleAction> pending;
        private bool focused, paused, busy;
        public CancellationToken ClosedToken => closed.Token;
        public RewardedAdSettings AdSettings => adSettings;
        public bool IsForeground => focused && !paused && isActiveAndEnabled;

        private void Awake() { focused = Application.isFocused; }
        public void ValidateBindings()
        {
            if (effects == null) throw new InvalidOperationException("Settlement effect presenter is missing.");
            effects.ValidateBindings();
            if (successPanel == null || failPanel == null || background == null || safeArea == null
                || nextLevelButton == null || returnButton == null || failReturnButton == null || restartButton == null || adButton == null
                || coinCount == null || reasonText == null || currentScore == null || historyScore == null || currentLevel == null || extraCount == null)
                throw new InvalidOperationException("SettleView has missing serialized bindings. Run Rotation/Settlement/Rebind Prefab.");
            foreach (var button in new[] { nextLevelButton, returnButton, failReturnButton, restartButton, adButton })
                if (button.targetGraphic == null || !button.targetGraphic.raycastTarget)
                    throw new InvalidOperationException("SettleView button target graphic missing: " + button.name);
            if (!background.raycastTarget) throw new InvalidOperationException("SettleView background must intercept input.");
        }
        public void Render(RotationSettlementData data)
        {
            ValidateBindings(); successPanel.SetActive(false); failPanel.SetActive(false);
            if (coinDisplays != null) foreach (var display in coinDisplays) if (display != null) display.SetActive(data.ShowCoins);
            coinCount.gameObject.SetActive(data.ShowCoins);
            coinCount.text = "+" + data.Coins; reasonText.text = data.Reason;
            currentScore.text = data.TotalScore.ToString(); historyScore.text = data.BestScore.ToString();
            currentLevel.text = data.Level.ToString(); extraCount.text = "+" + data.ExtraDrops;
            nextLevelButton.gameObject.SetActive(data.CanAdvance);
            SetBusy(false); successPanel.SetActive(data.Success); failPanel.SetActive(!data.Success);
            effects.Render(data.Success);
        }
        public void SetBusy(bool value)
        { busy = value; failReturnButton.interactable = restartButton.interactable = adButton.interactable = !value; }
        public async Task<SettleAction> WaitForActionAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (pending != null) throw new InvalidOperationException("SettleView already awaits a choice.");
            var completion = new TaskCompletionSource<SettleAction>(); pending = completion;
            nextLevelButton.onClick.AddListener(Next); returnButton.onClick.AddListener(Return);
            failReturnButton.onClick.AddListener(Return);
            restartButton.onClick.AddListener(Restart); adButton.onClick.AddListener(Revive);
            try
            {
                using (token.Register(() => completion.TrySetCanceled())) return await completion.Task;
            }
            finally
            {
                nextLevelButton.onClick.RemoveListener(Next); returnButton.onClick.RemoveListener(Return);
                failReturnButton.onClick.RemoveListener(Return);
                restartButton.onClick.RemoveListener(Restart); adButton.onClick.RemoveListener(Revive); pending = null;
            }
        }
        public async Task WaitForForegroundAsync(CancellationToken token)
        {
            while (!IsForeground) { token.ThrowIfCancellationRequested(); await Task.Yield(); }
            token.ThrowIfCancellationRequested();
        }
        private void Next() { if (!busy) pending?.TrySetResult(SettleAction.NextLevel); }
        private void Return() { if (!busy) pending?.TrySetResult(SettleAction.ReturnHall); }
        private void Restart() { if (!busy) pending?.TrySetResult(SettleAction.Restart); }
        private void Revive()
        {
            if (busy || pending == null) return;
            SetBusy(true); pending.TrySetResult(SettleAction.Revive);
        }
        private void OnApplicationFocus(bool value) { focused = value; }
        private void OnApplicationPause(bool value) { paused = value; }
        public void Unbind() { effects?.Unbind(); if (!closed.IsCancellationRequested) closed.Cancel(); pending?.TrySetCanceled(); }
        private void OnDisable() => Unbind();
        private void OnDestroy() { Unbind(); closed.Dispose(); }
    }
}
