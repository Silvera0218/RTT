using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace MiniGameKit.Editor
{
    public enum EEditorTransactionStatus
    {
        /// <summary>All operations and state restoration succeeded.</summary>
        Succeeded,
        /// <summary>One or more preflight issues prevented confirmation and execution.</summary>
        PreflightFailed,
        /// <summary>The user declined a destructive plan.</summary>
        Cancelled,
        /// <summary>Execution or state restoration failed.</summary>
        Failed,
    }

    /// <summary>
    /// Reports transaction outcome without hiding the first execution or recovery failure.
    /// </summary>
    public sealed class EditorTransactionResult
    {
        internal EditorTransactionResult(
            EEditorTransactionStatus status,
            PreflightResult preflight,
            Exception failure,
            IReadOnlyList<Exception> recoveryFailures)
        {
            Status = status;
            Preflight = preflight;
            Failure = failure;
            var failures = new List<Exception>(recoveryFailures ?? Array.Empty<Exception>());
            RecoveryFailures = new ReadOnlyCollection<Exception>(failures);
        }

        /// <summary>Gets the terminal status.</summary>
        public EEditorTransactionStatus Status { get; }

        /// <summary>Gets the complete preflight result.</summary>
        public PreflightResult Preflight { get; }

        /// <summary>Gets the first execution or restoration failure, if any.</summary>
        public Exception Failure { get; }

        /// <summary>Gets rollback and restoration failures in occurrence order.</summary>
        public IReadOnlyList<Exception> RecoveryFailures { get; }
    }
}
