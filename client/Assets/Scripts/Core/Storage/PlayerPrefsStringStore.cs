using UnityEngine;

namespace MiniGameKit.Core
{
    /// <summary>
    /// Adapts Unity <see cref="PlayerPrefs"/> to the framework string-store contract.
    /// Payload meaning and key ownership remain with the consuming application module.
    /// </summary>
    public sealed class PlayerPrefsStringStore : IStringStore
    {
        /// <inheritdoc />
        public bool HasKey(string key) => PlayerPrefs.HasKey(key);

        /// <inheritdoc />
        public string GetString(string key) => PlayerPrefs.GetString(key);

        /// <inheritdoc />
        public void SetString(string key, string value) => PlayerPrefs.SetString(key, value);

        /// <inheritdoc />
        public void Save() => PlayerPrefs.Save();
    }
}
