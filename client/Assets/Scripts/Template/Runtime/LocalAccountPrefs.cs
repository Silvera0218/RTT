using LocalPrefs = MiniGameKit.Core.PersistentPlayerPrefs;
using System.Globalization;
using System.Text;

namespace MiniGameKit
{
    /// <summary>
    /// 按账号隔离的本地存档键工具：把逻辑键包装成 "MiniGameKit.Accounts.{账号}.{键}"，
    /// 这样同一台设备切换账号时本地缓存互不覆盖。
    ///
    /// 登录成功后由上层调用 <see cref="SetAccount"/> 写入当前账号 id（通常是后端返回的 account_id）；
    /// 未登录时使用本地回退账号 "__local__"。本类不依赖任何具体网络实现。
    /// </summary>
    public static class LocalAccountPrefs
    {
        private const string AccountPrefix = "MiniGameKit.Accounts.";
        private const string LocalFallbackAccountKey = "__local__";
        private const string CurrentAccountPrefsKey = "MiniGameKit.CurrentAccountId";

        private static string currentAccountId;

        /// <summary>当前账号 id（未设置时读取上次持久化的值，仍为空则回退到本地账号）。</summary>
        public static string CurrentAccountName
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(currentAccountId))
                {
                    return currentAccountId;
                }

                string saved = LocalPrefs.GetString(CurrentAccountPrefsKey, string.Empty);
                return string.IsNullOrWhiteSpace(saved) ? LocalFallbackAccountKey : saved;
            }
        }

        public static string CurrentAccountKey => EscapeAccountName(CurrentAccountName);

        /// <summary>登录成功后设置当前账号 id（会持久化，下次启动自动沿用）。传空则回退本地账号。</summary>
        public static void SetAccount(string accountId)
        {
            string nextAccountId = string.IsNullOrWhiteSpace(accountId) ? LocalFallbackAccountKey : accountId.Trim();
            LocalPrefs.SetString(CurrentAccountPrefsKey, nextAccountId);
            currentAccountId = nextAccountId;
        }

        /// <summary>把逻辑键包装成当前账号专属的 PlayerPrefs 键。</summary>
        public static string AccountKey(string rawKey)
        {
            string key = string.IsNullOrWhiteSpace(rawKey) ? "Value" : rawKey.Trim();
            return AccountPrefix + CurrentAccountKey + "." + key;
        }

        private static string EscapeAccountName(string accountName)
        {
            string value = string.IsNullOrWhiteSpace(accountName) ? LocalFallbackAccountKey : accountName.Trim();
            StringBuilder builder = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (IsSafeAccountKeyChar(c))
                {
                    builder.Append(c);
                }
                else
                {
                    builder.Append("_u");
                    builder.Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
                }
            }

            return builder.Length > 0 ? builder.ToString() : LocalFallbackAccountKey;
        }

        private static bool IsSafeAccountKeyChar(char c)
        {
            return c >= 'a' && c <= 'z'
                || c >= 'A' && c <= 'Z'
                || c >= '0' && c <= '9'
                || c == '_'
                || c == '-';
        }
    }
}
