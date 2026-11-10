using LocalPrefs = MiniGameKit.Core.PersistentPlayerPrefs;

namespace MiniGameKit.Core
{
    /// <summary>
    /// Adapts <see cref="LocalPrefs"/> to the framework string-store contract.
    /// Payload meaning and key ownership remain with the consuming application module.
    /// </summary>
    public sealed class PlayerPrefsStringStore : IStringStore
    {
        /// <inheritdoc />
        public bool HasKey(string key) => LocalPrefs.HasKey(key);

        /// <inheritdoc />
        public string GetString(string key) => LocalPrefs.GetString(key);

        /// <inheritdoc />
        public void SetString(string key, string value) => LocalPrefs.SetString(key, value);

        /// <inheritdoc />
        public void Save() => LocalPrefs.Save();
    }
}
