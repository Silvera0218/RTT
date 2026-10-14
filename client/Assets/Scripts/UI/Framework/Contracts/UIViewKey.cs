using System;
using UnityEngine;

namespace MiniGameKit.UI
{
    /// <summary>
    /// Stable, game-agnostic identifier for a configured UI view.
    /// </summary>
    [Serializable]
    public struct UIViewKey : IEquatable<UIViewKey>
    {
        [SerializeField] private string value;

        /// <summary>
        /// Creates a canonical UI key by rejecting empty input and trimming incidental whitespace.
        /// </summary>
        public UIViewKey(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("UI view key must not be empty.", nameof(value));
            }

            this.value = value.Trim();
        }

        /// <summary>Gets the canonical serialized key value.</summary>
        public string Value => value ?? string.Empty;

        /// <summary>Gets whether this is the default, unusable key.</summary>
        public bool IsEmpty => string.IsNullOrWhiteSpace(value);

        /// <summary>Validates values supplied by public callers and Unity serialization.</summary>
        public void Validate(string parameterName)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("UI view key must not be empty.", parameterName);
            }

            if (!string.Equals(value, value.Trim(), StringComparison.Ordinal))
            {
                throw new ArgumentException("UI view key must not contain leading or trailing whitespace.", parameterName);
            }
        }

        /// <inheritdoc />
        public bool Equals(UIViewKey other)
        {
            return string.Equals(value, other.value, StringComparison.Ordinal);
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is UIViewKey other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return StringComparer.Ordinal.GetHashCode(value ?? string.Empty);
        }

        /// <inheritdoc />
        public override string ToString()
        {
            return Value;
        }

        public static bool operator ==(UIViewKey left, UIViewKey right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(UIViewKey left, UIViewKey right)
        {
            return !left.Equals(right);
        }
    }
}
