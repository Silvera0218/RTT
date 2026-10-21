using System;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation
{
    [DisallowMultipleComponent]
    public sealed class RotationButtonSound : MonoBehaviour
    {
        [SerializeField] private Button button;
        public void ValidateBindings()
        {
            if (button == null || button.gameObject != gameObject)
                throw new InvalidOperationException("Button sound requires its serialized Button.");
        }
        private void OnEnable() { ValidateBindings(); button.onClick.AddListener(Play); }
        private void OnDisable() { if (button != null) button.onClick.RemoveListener(Play); }
        private void Play() => RotationAudioService.Play(RotationSound.Click);
    }
}
