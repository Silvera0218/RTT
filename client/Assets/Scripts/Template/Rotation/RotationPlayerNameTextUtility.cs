using System;
using System.Globalization;
using System.Text;

namespace Rotation
{
    /// <summary>Matches beetle's nickname presentation fallback without changing stored or reported names.</summary>
    internal static class RotationPlayerNameTextUtility
    {
        private const int MaxDisplayTextElements = 5;

        public static string FormatForDisplay(string nickname, Func<int, bool> supportsCodePoint)
        {
            if (supportsCodePoint == null) throw new ArgumentNullException(nameof(supportsCodePoint));
            string value = (nickname ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (value.Length == 0) return string.Empty;

            var builder = new StringBuilder();
            TextElementEnumerator elements = StringInfo.GetTextElementEnumerator(value);
            bool previousWasUnsupported = false, hasSupportedElement = false;
            int visibleCount = 0;
            while (visibleCount < MaxDisplayTextElements && elements.MoveNext())
            {
                string element = elements.GetTextElement();
                if (IsTextElementSupported(element, supportsCodePoint))
                {
                    builder.Append(element);
                    previousWasUnsupported = false;
                    hasSupportedElement = true;
                    visibleCount++;
                }
                else if (!previousWasUnsupported)
                {
                    builder.Append('？');
                    previousWasUnsupported = true;
                    visibleCount++;
                }
            }
            return hasSupportedElement ? builder.ToString() : "微信玩家";
        }

        private static bool IsTextElementSupported(string element, Func<int, bool> supportsCodePoint)
        {
            for (int index = 0; index < element.Length; index++)
            {
                char character = element[index];
                int codePoint;
                if (char.IsHighSurrogate(character))
                {
                    if (index + 1 >= element.Length || !char.IsLowSurrogate(element[index + 1])) return false;
                    codePoint = char.ConvertToUtf32(character, element[++index]);
                }
                else if (char.IsLowSurrogate(character)) return false;
                else codePoint = character;
                if (!supportsCodePoint(codePoint)) return false;
            }
            return true;
        }
    }
}
