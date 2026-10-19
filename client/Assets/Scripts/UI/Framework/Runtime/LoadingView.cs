using System;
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
        private bool missingSliderReported;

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
