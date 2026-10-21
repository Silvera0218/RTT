using System;
using System.Collections.Generic;
using Rotation.Battle;
using TMPro;
using UnityEngine;

namespace Rotation
{
    [Serializable]
    public sealed class RotationScoreDigitColor
    {
        public string blockId;
        public Color color = Color.white;
    }

    /// <summary>Shared digit colours and outline material, without dependencies on battle sprites.</summary>
    [CreateAssetMenu(menuName = "MiniGameKit/Rotation/Score Style", fileName = "RotationScoreStyle")]
    public sealed class RotationScoreStyle : ScriptableObject
    {
        [SerializeField] private RotationScoreDigitColor[] digitColors;
        [SerializeField] private Material material;
        public Material Material => material;

        public string Format(int value)
        {
            var buffer = new char[240];
            return new string(buffer, 0, Format(value, buffer));
        }
        internal int Format(int value, char[] buffer)
        {
            if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
            int divisor = 1, written = 0, digit = 0;
            while (value / divisor >= 10) divisor *= 10;
            do
            {
                foreach (char c in "<color=#") buffer[written++] = c;
                Color32 color = digitColors[digit++ % digitColors.Length].color;
                const string hex = "0123456789ABCDEF";
                buffer[written++] = hex[color.r >> 4]; buffer[written++] = hex[color.r & 15];
                buffer[written++] = hex[color.g >> 4]; buffer[written++] = hex[color.g & 15];
                buffer[written++] = hex[color.b >> 4]; buffer[written++] = hex[color.b & 15];
                buffer[written++] = '>'; buffer[written++] = (char)('0' + value / divisor);
                foreach (char c in "</color>") buffer[written++] = c;
                value %= divisor; divisor /= 10;
            } while (divisor > 0);
            return written;
        }
        internal static void SetNumber(TMP_Text text, int value, char[] buffer)
        {
            uint remaining = value < 0 ? (uint)-(long)value : (uint)value;
            int start = buffer.Length;
            do { buffer[--start] = (char)('0' + remaining % 10); remaining /= 10; } while (remaining != 0);
            if (value < 0) buffer[--start] = '-';
            text.SetCharArray(buffer, start, buffer.Length - start);
        }

        public void Apply(TMP_Text text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            text.richText = true;
            text.overrideColorTags = false;
            text.enableVertexGradient = false;
            text.color = Color.white;
            text.fontSharedMaterial = material;
        }

        public void Validate()
        {
            if (material == null || digitColors == null || digitColors.Length != 7)
                throw new InvalidOperationException("Rotation score style is incomplete.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var binding in digitColors)
                if (binding == null || !RotationShapes.IsType(binding.blockId) || !ids.Add(binding.blockId))
                    throw new InvalidOperationException("Rotation score colour mapping is invalid.");
        }
    }
}
