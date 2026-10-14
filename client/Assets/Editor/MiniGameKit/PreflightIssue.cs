using System;

namespace MiniGameKit.Editor
{
    /// <summary>
    /// Describes one stable preflight failure or warning.
    /// </summary>
    public sealed class PreflightIssue
    {
        /// <summary>Creates an issue with a stable ID and user-facing message.</summary>
        public PreflightIssue(string id, string message)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("A stable issue ID is required.", nameof(id));
            if (string.IsNullOrWhiteSpace(message))
                throw new ArgumentException("An issue message is required.", nameof(message));

            Id = id;
            Message = message;
        }

        /// <summary>Gets the stable machine-readable issue ID.</summary>
        public string Id { get; }

        /// <summary>Gets the user-facing failure description.</summary>
        public string Message { get; }
    }
}
