using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Rotation.Battle
{
    [DisallowMultipleComponent]
    public sealed class RotationBattleCommandButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        [SerializeField] private RotationBattleCommand command;
        public RotationBattleCommand Command => command;
        public event Action<RotationBattleCommandButton, int> Pressed;
        public event Action<RotationBattleCommandButton> Released;
        private int? pointer;
        public void OnPointerDown(PointerEventData data)
        {
            if (pointer.HasValue || data.button != PointerEventData.InputButton.Left) return;
            pointer = data.pointerId; Pressed?.Invoke(this, data.pointerId);
        }
        public void OnPointerUp(PointerEventData data) { if (pointer == data.pointerId) ResetPress(); }
        public void OnPointerExit(PointerEventData data) { if (pointer == data.pointerId) ResetPress(); }
        public void ResetPress() { bool held = pointer.HasValue; pointer = null; if (held) Released?.Invoke(this); }
        private void OnDisable() => ResetPress();
    }
}
