namespace MiniGameKit.Core.Input
{
    /// <summary>Main-thread polling backend. FrameId identifies the current engine frame.
    /// The caller owns this source; InputService does not dispose externally supplied dependencies.</summary>
    public interface IInputSource
    {
        /// <summary>Current engine frame identifier; reading it must not poll or allocate input buffers.</summary>
        int FrameId { get; }
        /// <summary>Samples pointers, registered keys and unscaled time into source-owned reusable buffers.</summary>
        InputSourceFrame Capture();
    }
}
