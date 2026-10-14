using UnityEngine;
using UnityEngine.UI;

namespace MiniGameKit.Wechat
{
    public static class WechatUIFontApplier
    {
        public static void ApplyFont(GameObject root, Font font)
        {
            if (root == null || font == null)
            {
                return;
            }

            Text[] texts = root.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                texts[i].font = font;
            }
        }

        public static void TryApplyWechatSystemFont(MonoBehaviour owner, string fallbackFontUrl)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (owner == null)
            {
                return;
            }

            if (!IsHttpUrl(fallbackFontUrl))
            {
                return;
            }

            // WX.GetWXFont needs a valid remote fallback font URL in devtools and old runtimes.
            WeChatWASM.WX.GetWXFont(fallbackFontUrl, font =>
            {
                if (owner == null || font == null)
                {
                    return;
                }

                ApplyFont(owner.gameObject, font);
            });
#endif
        }

        private static bool IsHttpUrl(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            return value.StartsWith("https://", System.StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("http://", System.StringComparison.OrdinalIgnoreCase);
        }
    }
}
