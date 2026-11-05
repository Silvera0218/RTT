using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation
{
    [DisallowMultipleComponent]
    public sealed class SettingView : MonoBehaviour, IUIViewLifecycle
    {
        [SerializeField] private Button soundButton, planAButton, planBButton, confirmButton, closeButton;
        [SerializeField] private Button vibrationButton;
        [SerializeField] private TMP_Text vibrationText;
        [SerializeField] private Slider soundSlider;
        [SerializeField] private TMP_Text percentText;
        [SerializeField] private GameObject soundOn, soundOff;
        [SerializeField] private Image planAImage, planBImage, mask;
        private RotationLocalSettings draft;
        private Sprite selected, unselected;
        private TaskCompletionSource<RotationLocalSettings> pending;

        public void ValidateBindings()
        {
            if (soundSlider == null || soundSlider.fillRect == null || soundSlider.handleRect == null || percentText == null
                || soundOn == null || soundOff == null || soundOn == soundOff || planAImage == null || planBImage == null
                || planAImage == planBImage || vibrationText == null || mask == null || !mask.raycastTarget)
                throw new InvalidOperationException("SettingView requires serialized slider, icons, plan Images and input mask.");
            var buttons = new System.Collections.Generic.HashSet<Button>();
            foreach (var button in new[] { soundButton, planAButton, planBButton, confirmButton, closeButton, vibrationButton })
                if (button == null || !buttons.Add(button) || button.targetGraphic == null || !button.targetGraphic.raycastTarget)
                    throw new InvalidOperationException("SettingView button bindings or raycast targets are invalid.");
        }

        public async Task<RotationLocalSettings> WaitForSettingsAsync(RotationLocalSettings saved, RotationAtlasSprites sprites, CancellationToken token)
        {
            ValidateBindings(); token.ThrowIfCancellationRequested();
            if (pending != null) throw new InvalidOperationException("SettingView already has a pending request.");
            if (saved == null || !saved.IsValid) throw new ArgumentException("Invalid saved settings.", nameof(saved));
            selected = sprites.Get("Select"); unselected = sprites.Get("Unselect");
            if (selected == null || unselected == null) throw new InvalidOperationException("Setting selection sprites are missing.");
            draft = saved.Copy();
            soundSlider.minValue = 0; soundSlider.maxValue = 1; soundSlider.wholeNumbers = false;
            Render();
            var request = new TaskCompletionSource<RotationLocalSettings>(); pending = request;
            soundButton.onClick.AddListener(ToggleSound);
            vibrationButton.onClick.AddListener(ToggleVibration);
            planAButton.onClick.AddListener(SelectA); planBButton.onClick.AddListener(SelectB);
            confirmButton.onClick.AddListener(Confirm); closeButton.onClick.AddListener(Close);
            soundSlider.onValueChanged.AddListener(ChangeVolume);
            try { using (token.Register(() => request.TrySetCanceled())) return await request.Task; }
            finally
            {
                soundButton.onClick.RemoveListener(ToggleSound);
                vibrationButton.onClick.RemoveListener(ToggleVibration);
                planAButton.onClick.RemoveListener(SelectA); planBButton.onClick.RemoveListener(SelectB);
                confirmButton.onClick.RemoveListener(Confirm); closeButton.onClick.RemoveListener(Close);
                soundSlider.onValueChanged.RemoveListener(ChangeVolume);
                planAImage.sprite = planBImage.sprite = null;
                pending = null; draft = null; selected = unselected = null;
            }
        }
        private void ToggleSound() { draft.soundEnabled = !draft.soundEnabled; Render(); }
        private void ToggleVibration() { draft.vibrationDisabled = !draft.vibrationDisabled; Render(); }
        private void ChangeVolume(float value) { draft.SetSliderVolume(value); Render(); }
        private void SelectA() { draft.layout = BattleLayout.A; Render(); }
        private void SelectB() { draft.layout = BattleLayout.B; Render(); }
        private void Render()
        {
            float volume = draft.EffectiveSoundVolume;
            soundSlider.SetValueWithoutNotify(volume);
            percentText.text = Mathf.RoundToInt(volume * 100).ToString(CultureInfo.InvariantCulture) + "%";
            soundOn.SetActive(volume > 0); soundOff.SetActive(volume <= 0);
            vibrationText.text = draft.vibrationDisabled ? "震动：关" : "震动：开";
            planAImage.sprite = draft.layout == BattleLayout.A ? selected : unselected;
            planBImage.sprite = draft.layout == BattleLayout.B ? selected : unselected;
        }
        private void Confirm() => pending?.TrySetResult(draft.Copy());
        private void Close() => pending?.TrySetResult(null);
        public void Unbind() => pending?.TrySetCanceled();
        private void OnDisable() => Unbind();
        private void OnDestroy() => Unbind();
    }
}
