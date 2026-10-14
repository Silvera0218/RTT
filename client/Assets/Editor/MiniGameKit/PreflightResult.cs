using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace MiniGameKit.Editor
{
    /// <summary>
    /// Immutable result of validating an operation before confirmation or mutation.
    /// </summary>
    public sealed class PreflightResult
    {
        private static readonly PreflightIssue[] EmptyIssues = Array.Empty<PreflightIssue>();
        private readonly PreflightIssue[] issues;
        private readonly ReadOnlyCollection<PreflightIssue> readOnlyIssues;

        private PreflightResult(PreflightIssue[] issues)
        {
            this.issues = issues;
            readOnlyIssues = Array.AsReadOnly(issues);
        }

        /// <summary>Gets whether no blocking issues were found.</summary>
        public bool IsSuccess => issues.Length == 0;

        /// <summary>Gets an immutable snapshot of all issues.</summary>
        public IReadOnlyList<PreflightIssue> Issues => readOnlyIssues;

        /// <summary>Creates a successful result.</summary>
        public static PreflightResult Success()
        {
            return new PreflightResult(EmptyIssues);
        }

        /// <summary>Creates a failed result containing one issue.</summary>
        public static PreflightResult Failure(string id, string message)
        {
            return new PreflightResult(new[] { new PreflightIssue(id, message) });
        }

        /// <summary>Combines all issues from a sequence of results.</summary>
        public static PreflightResult Combine(IEnumerable<PreflightResult> results)
        {
            if (results == null)
                throw new ArgumentNullException(nameof(results));

            var combined = new List<PreflightIssue>();
            foreach (PreflightResult result in results)
            {
                if (result == null)
                    throw new ArgumentException("Preflight results cannot contain null.", nameof(results));
                combined.AddRange(result.issues);
            }

            return combined.Count == 0
                ? Success()
                : new PreflightResult(combined.ToArray());
        }
    }
}
