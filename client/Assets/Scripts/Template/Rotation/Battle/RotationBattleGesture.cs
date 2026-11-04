using MiniGameKit.Core.Input;

namespace Rotation.Battle
{
    /// <summary>Maps one already-qualified contact to one action, without timers or another input sample.</summary>
    internal static class RotationBattleGesture
    {
        public static RotationBattleCommand? Command(InputFrame frame)
        {
            if (!frame.HasGesture) return null;
            if (frame.Gesture.Kind == InputGestureKind.Tap) return RotationBattleCommand.Rotate;
            if (frame.Gesture.Kind != InputGestureKind.Swipe) return null;
            switch (frame.Gesture.Direction)
            {
                case InputDirection.Left: return RotationBattleCommand.Left;
                case InputDirection.Right: return RotationBattleCommand.Right;
                case InputDirection.Down: return RotationBattleCommand.HardDrop;
                default: return null;
            }
        }
    }
}
