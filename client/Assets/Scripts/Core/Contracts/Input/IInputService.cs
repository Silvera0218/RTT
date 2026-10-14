using System;

namespace MiniGameKit.Core.Input
{
    /// <summary>Main-thread shared input owner; repeated captures in one source frame are cached.</summary>
    public interface IInputService : IDisposable
    {
        /// <summary>Disabling gestures clears pointer recognition but preserves keyboard edges.
        /// Once disabled, gestures remain disabled for the rest of this source frame.</summary>
        InputFrame Capture(bool gesturesEnabled);

        /// <summary>Suppress current pointers and held keys until a fresh press after reset.
        /// Safe to call after disposal during owner lifecycle cleanup.</summary>
        void Reset();
    }
}
