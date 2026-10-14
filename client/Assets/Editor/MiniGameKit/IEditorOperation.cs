namespace MiniGameKit.Editor
{
    /// <summary>
    /// One reversible operation in an editor transaction.
    /// </summary>
    public interface IEditorOperation
    {
        /// <summary>Gets the stable operation ID.</summary>
        string Id { get; }

        /// <summary>Gets the user-facing impact summary.</summary>
        string Summary { get; }

        /// <summary>Gets whether the operation deletes or overwrites persistent state.</summary>
        bool IsDestructive { get; }

        /// <summary>Checks all prerequisites without mutating editor or file-system state.</summary>
        PreflightResult Preflight();

        /// <summary>Executes the operation after preflight and confirmation.</summary>
        void Execute();

        /// <summary>Reverts any partial or complete effects produced by Execute.</summary>
        void Rollback();
    }
}
