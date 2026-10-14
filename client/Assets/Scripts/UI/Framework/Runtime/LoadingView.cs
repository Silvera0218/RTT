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

        public void SetProgress(float progress, string status)
        {
            if (progressSlider == null)
                throw new InvalidOperationException("LoadingView is missing its progress Slider reference.");
            if (statusText == null)
                throw new InvalidOperationException("LoadingView is missing its status TMP reference.");

            progressSlider.value = Mathf.Clamp01(progress);
            statusText.text = status ?? string.Empty;
        }

        public void Unbind()
        {
        }
    }
}
