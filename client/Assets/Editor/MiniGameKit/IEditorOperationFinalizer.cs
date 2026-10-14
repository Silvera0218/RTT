namespace MiniGameKit.Editor
{
    /// <summary>
    /// Optional success-only cleanup invoked after every operation and the editor snapshot restore.
    /// It is intended for deleting rollback backups that must remain available through the plan.
    /// </summary>
    public interface IEditorOperationFinalizer
    {
        /// <summary>Releases recovery artifacts after the complete transaction succeeds.</summary>
        void FinalizeSuccess();
    }
}
