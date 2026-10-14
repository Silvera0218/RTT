using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace MiniGameKit.Editor
{
    /// <summary>
    /// Immutable, user-reviewable description of an editor transaction.
    /// </summary>
    public sealed class EditorOperationPlan
    {
        private readonly IEditorOperation[] operations;
        private readonly ReadOnlyCollection<IEditorOperation> readOnlyOperations;
        private readonly Func<IEditorStateSnapshot> captureState;

        /// <summary>Creates an immutable operation plan and state-capture boundary.</summary>
        public EditorOperationPlan(
            string id,
            string title,
            string impactSummary,
            IEnumerable<IEditorOperation> operations,
            Func<IEditorStateSnapshot> captureState)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("A stable plan ID is required.", nameof(id));
            if (string.IsNullOrWhiteSpace(title))
                throw new ArgumentException("A plan title is required.", nameof(title));
            if (string.IsNullOrWhiteSpace(impactSummary))
                throw new ArgumentException("An impact summary is required.", nameof(impactSummary));
            if (operations == null)
                throw new ArgumentNullException(nameof(operations));

            Id = id;
            Title = title;
            ImpactSummary = impactSummary;
            this.operations = new List<IEditorOperation>(operations).ToArray();
            if (this.operations.Length == 0)
                throw new ArgumentException("A plan requires at least one operation.", nameof(operations));
            for (int index = 0; index < this.operations.Length; index++)
            {
                if (this.operations[index] == null)
                    throw new ArgumentException("Operations cannot contain null.", nameof(operations));
            }

            readOnlyOperations = Array.AsReadOnly(this.operations);
            this.captureState = captureState ?? throw new ArgumentNullException(nameof(captureState));
        }

        /// <summary>Gets the stable plan ID.</summary>
        public string Id { get; }

        /// <summary>Gets the user-facing plan title.</summary>
        public string Title { get; }

        /// <summary>Gets the immutable impact summary shown before confirmation.</summary>
        public string ImpactSummary { get; }

        /// <summary>Gets the immutable ordered operation list.</summary>
        public IReadOnlyList<IEditorOperation> Operations => readOnlyOperations;

        /// <summary>Gets whether any operation requires destructive-action confirmation.</summary>
        public bool RequiresConfirmation
        {
            get
            {
                for (int index = 0; index < operations.Length; index++)
                {
                    if (operations[index].IsDestructive)
                        return true;
                }

                return false;
            }
        }

        internal IEditorStateSnapshot CaptureState()
        {
            IEditorStateSnapshot snapshot = captureState();
            return snapshot ?? throw new InvalidOperationException("The state snapshot factory returned null.");
        }
    }
}
