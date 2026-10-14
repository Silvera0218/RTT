using System;
using System.Collections.Generic;

namespace MiniGameKit.Editor
{
    /// <summary>
    /// Executes preflighted plans, rolls back attempted operations, and always restores snapshots.
    /// </summary>
    public sealed class EditorTransactionExecutor
    {
        /// <summary>
        /// Runs complete preflight, obtains confirmation when destructive, executes, rolls back
        /// attempted operations on failure, and restores the captured state on every execution path.
        /// </summary>
        public EditorTransactionResult Execute(
            EditorOperationPlan plan,
            Func<EditorOperationPlan, bool> confirm)
        {
            if (plan == null)
                throw new ArgumentNullException(nameof(plan));
            if (confirm == null)
                throw new ArgumentNullException(nameof(confirm));

            PreflightResult preflight = RunPreflight(plan);
            if (!preflight.IsSuccess)
                return Result(EEditorTransactionStatus.PreflightFailed, preflight, null, Array.Empty<Exception>());
            if (plan.RequiresConfirmation && !confirm(plan))
                return Result(EEditorTransactionStatus.Cancelled, preflight, null, Array.Empty<Exception>());

            return ExecuteConfirmed(plan, preflight);
        }

        private static PreflightResult RunPreflight(EditorOperationPlan plan)
        {
            var results = new PreflightResult[plan.Operations.Count];
            for (int index = 0; index < plan.Operations.Count; index++)
                results[index] = RunOperationPreflight(plan.Operations[index]);
            return PreflightResult.Combine(results);
        }

        private static PreflightResult RunOperationPreflight(IEditorOperation operation)
        {
            try
            {
                return operation.Preflight()
                    ?? PreflightResult.Failure(operation.Id + ".preflight.null", "Preflight returned null.");
            }
            catch (Exception exception)
            {
                return PreflightResult.Failure(
                    operation.Id + ".preflight.exception",
                    exception.GetType().Name + ": " + exception.Message);
            }
        }

        private static EditorTransactionResult ExecuteConfirmed(
            EditorOperationPlan plan,
            PreflightResult preflight)
        {
            IEditorStateSnapshot snapshot = null;
            var attempted = new List<IEditorOperation>(plan.Operations.Count);
            var recoveryFailures = new List<Exception>();
            Exception failure = null;

            try
            {
                snapshot = plan.CaptureState();
                ExecuteOperations(plan, attempted);
            }
            catch (Exception exception)
            {
                failure = exception;
                Rollback(attempted, recoveryFailures);
            }
            finally
            {
                Restore(snapshot, recoveryFailures, ref failure);
            }

            if (failure == null)
                FinalizeSuccessfulOperations(plan, recoveryFailures, ref failure);

            return failure == null
                ? Result(EEditorTransactionStatus.Succeeded, preflight, null, recoveryFailures)
                : Result(EEditorTransactionStatus.Failed, preflight, failure, recoveryFailures);
        }

        private static void ExecuteOperations(
            EditorOperationPlan plan,
            ICollection<IEditorOperation> attempted)
        {
            for (int index = 0; index < plan.Operations.Count; index++)
            {
                IEditorOperation operation = plan.Operations[index];
                attempted.Add(operation);
                operation.Execute();
            }
        }

        private static void Rollback(
            IList<IEditorOperation> attempted,
            ICollection<Exception> recoveryFailures)
        {
            for (int index = attempted.Count - 1; index >= 0; index--)
            {
                try
                {
                    attempted[index].Rollback();
                }
                catch (Exception exception)
                {
                    recoveryFailures.Add(exception);
                }
            }
        }

        private static void Restore(
            IEditorStateSnapshot snapshot,
            ICollection<Exception> recoveryFailures,
            ref Exception failure)
        {
            if (snapshot == null)
                return;

            try
            {
                snapshot.Restore();
            }
            catch (Exception exception)
            {
                recoveryFailures.Add(exception);
                if (failure == null)
                    failure = exception;
            }
        }

        private static void FinalizeSuccessfulOperations(
            EditorOperationPlan plan,
            ICollection<Exception> recoveryFailures,
            ref Exception failure)
        {
            for (int index = 0; index < plan.Operations.Count; index++)
            {
                if (!(plan.Operations[index] is IEditorOperationFinalizer finalizer))
                    continue;
                try
                {
                    finalizer.FinalizeSuccess();
                }
                catch (Exception exception)
                {
                    recoveryFailures.Add(exception);
                    if (failure == null)
                        failure = exception;
                }
            }
        }

        private static EditorTransactionResult Result(
            EEditorTransactionStatus status,
            PreflightResult preflight,
            Exception failure,
            IReadOnlyList<Exception> recoveryFailures)
        {
            return new EditorTransactionResult(status, preflight, failure, recoveryFailures);
        }
    }
}
