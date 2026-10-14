namespace MiniGameKit.Editor
{
    /// <summary>
    /// Restores editor-global state after an operation plan succeeds, fails, or is cancelled.
    /// </summary>
    public interface IEditorStateSnapshot
    {
        /// <summary>Restores captured editor-global state.</summary>
        void Restore();
    }
}
