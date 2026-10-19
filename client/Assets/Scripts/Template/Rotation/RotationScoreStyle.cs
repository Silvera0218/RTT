using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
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
            if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
            string digits = value.ToString(CultureInfo.InvariantCulture);
            var text = new StringBuilder(digits.Length * 25);
            for (int i = 0; i < digits.Length; i++)
                text.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(digitColors[i % digitColors.Length].color))
                    .Append('>').Append(digits[i]).Append("</color>");
            return text.ToString();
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
