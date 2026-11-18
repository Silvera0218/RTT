using System;
using System.Collections.Generic;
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

    /// <summary>Collects UI edges until LateUpdate so callback order cannot choose the game result.</summary>
    internal sealed class RotationBattleButtonInput
    {
        // Reserve the command slots while loading instead of growing on the first multi-button press.
        private readonly Dictionary<RotationBattleCommandButton, int> holds = new Dictionary<RotationBattleCommandButton, int>(5);
        private int pressed;
        public RotationBattleCommand? HeldCommand { get; private set; }
        public bool HasHeld => holds.Count > 0;
        public bool HasPending => pressed != 0;

        public void Press(RotationBattleCommandButton button, int frame)
        {
            if (holds.ContainsKey(button)) return;
            holds.Add(button, frame);
            pressed |= Bit(button.Command);
        }
        public void Release(RotationBattleCommandButton button) => holds.Remove(button);
        public void Clear() { holds.Clear(); pressed = 0; HeldCommand = null; }

        public void Consume(out RotationBattleCommand? move, out bool rotate, out bool drop)
        {
            var previous = HeldCommand;
            bool left = WasPressed(RotationBattleCommand.Left), right = WasPressed(RotationBattleCommand.Right);
            // Truly simultaneous opposites preserve the old direction, or remain neutral.
            move = left && right ? Horizontal(previous) : left ? RotationBattleCommand.Left
                : right ? RotationBattleCommand.Right : (RotationBattleCommand?)null;
            var held = SelectHeld(move ?? previous);
            if (!left && !right)
            {
                if (WasPressed(RotationBattleCommand.Down) && !Horizontal(held).HasValue) move = RotationBattleCommand.Down;
                else if (held != previous) move = held;
            }
            HeldCommand = held;
            rotate = WasPressed(RotationBattleCommand.Rotate);
            drop = WasPressed(RotationBattleCommand.HardDrop);
            pressed = 0;
        }
        private RotationBattleCommand? SelectHeld(RotationBattleCommand? preferred)
        {
            int left = -1, right = -1;
            bool down = false;
            foreach (var hold in holds)
            {
                switch (hold.Key.Command)
                {
                    case RotationBattleCommand.Left: left = Math.Max(left, hold.Value); break;
                    case RotationBattleCommand.Right: right = Math.Max(right, hold.Value); break;
                    case RotationBattleCommand.Down: down = true; break;
                }
            }
            if (left >= 0 || right >= 0)
            {
                if (left == right) return Horizontal(preferred);
                return left > right ? RotationBattleCommand.Left : RotationBattleCommand.Right;
            }
            return down ? RotationBattleCommand.Down : (RotationBattleCommand?)null;
        }
        private bool WasPressed(RotationBattleCommand command) => (pressed & Bit(command)) != 0;
        private static int Bit(RotationBattleCommand command) => 1 << (int)command;
        private static RotationBattleCommand? Horizontal(RotationBattleCommand? command)
            => command == RotationBattleCommand.Left || command == RotationBattleCommand.Right ? command : null;
    }
}
