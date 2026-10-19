using MiniGameKit.Core.Input;

namespace Rotation.Battle
{
    /// <summary>A single pointer owns both UI commands and board gestures until release, including presses over HUD.</summary>
    public sealed class RotationBattleInputSource : IInputSource
    {
        private readonly IInputSource source;
        private readonly PointerSample[] pointer = new PointerSample[1];
        private KeySample[] keys;
        private InputSourceFrame frame;
        private int capturedFrame;
        private bool captured, ownsPointer, releaseNextFrame;
        private int primaryId;
        private PointerDevice primaryDevice;
        public int FrameId => source.FrameId;
        public RotationBattleInputSource(IInputSource source) { this.source = source; }
        public bool CanPress(int id) { Capture(); return ownsPointer && primaryId == id; }
        public bool IsKeyHeld(UnityEngine.KeyCode key)
        {
            var sampled = Capture();
            for (int i = 0; i < sampled.KeyCount; i++)
                if (sampled.GetKey(i).Key == key) return sampled.GetKey(i).IsHeld;
            return false;
        }
        public InputSourceFrame Capture()
        {
            if (captured && capturedFrame == FrameId) return frame;
            if (releaseNextFrame) { ownsPointer = false; releaseNextFrame = false; }
            var raw = source.Capture();
            if (keys == null || keys.Length != raw.KeyCount) keys = new KeySample[raw.KeyCount];
            for (int i = 0; i < keys.Length; i++) keys[i] = raw.GetKey(i);
            bool touch = false;
            for (int i = 0; i < raw.PointerCount; i++) if (raw.GetPointer(i).Device == PointerDevice.Touch) touch = true;
            if (ownsPointer && primaryDevice == PointerDevice.Mouse && touch) ownsPointer = false;
            if (!ownsPointer)
                for (int i = 0; i < raw.PointerCount; i++)
                {
                    var sample = raw.GetPointer(i);
                    if (sample.Phase != PointerPhase.Began || touch && sample.Device == PointerDevice.Mouse) continue;
                    primaryId = sample.PointerId; primaryDevice = sample.Device; ownsPointer = true; break;
                }
            int count = 0;
            if (ownsPointer)
            {
                for (int i = 0; i < raw.PointerCount; i++)
                {
                    var sample = raw.GetPointer(i);
                    if (sample.PointerId != primaryId || sample.Device != primaryDevice) continue;
                    pointer[0] = sample; count = 1;
                    releaseNextFrame = sample.Phase == PointerPhase.Ended || sample.Phase == PointerPhase.Canceled;
                    break;
                }
                if (count == 0) ownsPointer = false;
            }
            captured = true; capturedFrame = FrameId;
            return frame = new InputSourceFrame(raw.Time, raw.ScreenWidth, pointer, count, keys, keys.Length);
        }
    }
}
