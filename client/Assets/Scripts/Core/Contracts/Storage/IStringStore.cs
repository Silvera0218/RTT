namespace MiniGameKit.Core
{
    /// <summary>
    /// Provides a minimal persistence boundary for string payloads addressed by string keys.
    /// The caller owns key naming, payload schemas, serialization, and recovery policy.
    /// </summary>
    public interface IStringStore
    {
        /// <summary>Returns whether a value has been persisted for <paramref name="key"/>.</summary>
        bool HasKey(string key);

        /// <summary>Reads the persisted string associated with <paramref name="key"/>.</summary>
        string GetString(string key);

        /// <summary>Stages or writes a string value for <paramref name="key"/>.</summary>
        void SetString(string key, string value);

        /// <summary>Flushes pending writes according to the backing store contract.</summary>
        void Save();
    }
}
