using System;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    /// <summary>One authored, reusable popup. All glyph slots belong to the prefab, never to an award.</summary>
    [DisallowMultipleComponent]
    public sealed class RotationScorePopup : MonoBehaviour
    {
        private const float DisplayScale = 1.5f;
        [Serializable]
        public sealed class NumberStrip
        {
            public RectTransform root;
            public Image[] glyphs;
            private readonly int[] digits = new int[11];
            public float Set(int value, Sprite[] sprites, float height)
            {
                int length = 0;
                do { digits[length++] = value % 10; value /= 10; } while (value > 0);
                float width = 0;
                for (int i = 0; i < glyphs.Length; i++)
                {
                    bool visible = i <= length;
                    var image = glyphs[i];
                    image.gameObject.SetActive(visible);
                    if (!visible) continue;
                    var sprite = sprites[i == 0 ? 10 : digits[length - i]];
                    float pixelScale = height / sprites[0].rect.height;
                    float w = sprite.rect.width * pixelScale;
                    image.sprite = sprite;
                    image.rectTransform.sizeDelta = new Vector2(w, sprite.rect.height * pixelScale);
                    image.rectTransform.anchoredPosition = new Vector2(width, 0);
                    width += w - height * .025f;
                }
                root.sizeDelta = new Vector2(width, height);
                return width;
            }
            public void Validate()
            {
                if (root == null || glyphs == null || glyphs.Length != 11) throw new InvalidOperationException("Score number requires eleven authored glyphs.");
                for (int i = 0; i < glyphs.Length; i++)
                    if (glyphs[i] == null || glyphs[i].raycastTarget || !glyphs[i].transform.IsChildOf(root))
                        throw new InvalidOperationException("Invalid score glyph binding.");
            }
        }
        [Serializable]
        public sealed class Tag
        {
            public RectTransform root;
            public CanvasGroup group;
            public Image label;
            public NumberStrip number;
            [NonSerialized] public Vector2 position;
            [NonSerialized] public float width, pulseAge;
            [NonSerialized] public int state;
        }
        [SerializeField] private RectTransform root, impact;
        [SerializeField] private CanvasGroup group, impactGroup;
        [SerializeField] private Image title;
        [SerializeField] private NumberStrip total;
        [SerializeField] private Tag[] tags;
        // Perfect, double, triple, blast, glass, tool, fallback; base, color, diamond, heavy, blast, double, triple.
        [SerializeField] private Sprite[] titles, labels, scoreDigits, bonusDigits;
        private readonly RotationScoreKind[] kinds = new RotationScoreKind[6];
        private readonly int[] points = new int[6];
        private Rect bounds;
        private Vector2 anchor;
        private float age, duration, unit, height, width;
        private int count, combo, award;
        private bool visible;

        public void ValidateBindings()
        {
            if (root != transform || impact == null || group == null || impactGroup == null || title == null || title.raycastTarget
                || tags == null || tags.Length != 6 || group.blocksRaycasts || group.interactable)
                throw new InvalidOperationException("Score popup authored bindings are incomplete.");
            CheckSprites(titles, 7); CheckSprites(labels, 7); CheckSprites(scoreDigits, 11); CheckSprites(bonusDigits, 11);
            total.Validate();
            for (int i = 0; i < tags.Length; i++)
            {
                var tag = tags[i];
                if (tag == null || tag.root == null || tag.group == null || tag.label == null || tag.label.raycastTarget)
                    throw new InvalidOperationException("Score popup tag is incomplete.");
                tag.number.Validate();
            }
        }
        private static void CheckSprites(Sprite[] sprites, int length)
        {
            if (sprites == null || sprites.Length != length) throw new InvalidOperationException("Score art array has the wrong size.");
            for (int i = 0; i < length; i++) if (sprites[i] == null) throw new InvalidOperationException("Score art sprite is missing.");
        }
        public void Prewarm()
        {
            // Force real geometry creation while the loading screen covers the battle. Alpha zero can
            // make Unity cull the graphics and defer their first mesh allocation until the first award.
            ValidateBindings(); gameObject.SetActive(true); group.alpha = impactGroup.alpha = 1;
            title.sprite = titles[0]; total.Set(int.MaxValue, scoreDigits, 64);
            for (int i = 0; i < tags.Length; i++)
            {
                tags[i].root.gameObject.SetActive(true); tags[i].group.alpha = 1; tags[i].label.sprite = labels[i];
                tags[i].number.Set(int.MaxValue, bonusDigits, 19);
            }
            Canvas.ForceUpdateCanvases(); Hide();
        }
        public void Show(RotationBattleEvent entry, Vector2 position, Rect safeBounds, float pixelsPerCssPixel)
        {
            anchor = position; age = -RotationClearFeedback.PopupDelay; count = 0; combo = Mathf.Clamp(entry.Combo, 1, 3); award = entry.Points;
            for (int i = 0; i < 6; i++)
            {
                int amount = entry.ScoreBreakdown.Points((RotationScoreKind)i);
                if (amount <= 0) continue;
                kinds[count] = (RotationScoreKind)i; points[count++] = amount;
            }
            int titleIndex = combo > 1 ? combo - 1 : entry.ClearSource == RotationClearSource.Blast ? 3
                : entry.ClearSource == RotationClearSource.Glass ? 4 : entry.ClearSource == RotationClearSource.Tool ? 5
                : entry.ClearSource == RotationClearSource.Fallback ? 6 : 0;
            title.sprite = titles[titleIndex]; title.enabled = true; duration = 1.65f + .25f * Mathf.Max(0, count - 1);
            for (int i = 0; i < tags.Length; i++)
            { tags[i].state = i == 0 ? 1 : 0; tags[i].pulseAge = 0; tags[i].root.gameObject.SetActive(i < count); }
            visible = true; gameObject.SetActive(true); root.SetAsLastSibling();
            SetBounds(safeBounds, pixelsPerCssPixel, true); Animate();
        }
        public void SetBounds(Rect safeBounds, float pixelsPerCssPixel, bool force = false)
        {
            if (!visible) return;
            bool layout = force || bounds.width != safeBounds.width || unit != pixelsPerCssPixel;
            bounds = safeBounds; unit = pixelsPerCssPixel;
            if (layout) Layout();
        }
        private void Layout()
        {
            width = Mathf.Max(1, Mathf.Min(270, bounds.width / Mathf.Max(.001f, unit * DisplayScale) / 1.28f));
            float numberHeight = combo >= 3 ? 64 : combo == 2 ? 58 : 50;
            float numberWidth = total.Set(award, scoreDigits, numberHeight);
            float scale = Mathf.Min(1, width / Mathf.Max(1, numberWidth));
            total.root.localScale = Vector3.one * scale;
            numberHeight *= scale;
            float titleHeight = combo > 1 ? 25 : 22;
            float titleWidth = titleHeight * title.sprite.rect.width / title.sprite.rect.height;
            float titleScale = Mathf.Min(1, width / titleWidth);
            title.rectTransform.sizeDelta = new Vector2(titleWidth * titleScale, titleHeight * titleScale);
            title.rectTransform.anchoredPosition = Vector2.zero;
            float header = titleHeight + 2 + numberHeight;
            impact.sizeDelta = new Vector2(width, header);
            impact.anchoredPosition = new Vector2(0, -header * .85f);
            total.root.anchoredPosition = new Vector2(0, -titleHeight - 2 - numberHeight * .5f);
            int first = 0, row = 0; float used = 0;
            for (int i = 0; i < count; i++)
            {
                var tag = tags[i]; int index = kinds[i] == RotationScoreKind.Combo ? combo == 2 ? 5 : 6 : (int)kinds[i];
                tag.label.sprite = labels[index];
                float labelWidth = 16 * tag.label.sprite.rect.width / tag.label.sprite.rect.height;
                float number = tag.number.Set(points[i], bonusDigits, 19);
                tag.width = labelWidth + 2 + number;
                // A very large breakdown value is kept intact and fitted as one unit.
                float fit = Mathf.Min(1, width / tag.width);
                tag.root.sizeDelta = new Vector2(tag.width, 22);
                tag.label.rectTransform.sizeDelta = new Vector2(labelWidth, 16);
                tag.label.rectTransform.anchoredPosition = Vector2.zero;
                tag.number.root.anchoredPosition = new Vector2(labelWidth + 2, 0);
                float itemWidth = tag.width * fit;
                if (used > 0 && used + 12 + itemWidth > width)
                { PlaceRow(first, i, used, row++, header); first = i; used = 0; }
                tag.width = itemWidth;
                tag.root.localScale = Vector3.one * fit;
                used += (used > 0 ? 12 : 0) + itemWidth;
            }
            if (count > 0) PlaceRow(first, count, used, row++, header);
            height = header + (count > 0 ? 3 + row * 25 : 0);
            root.sizeDelta = new Vector2(width, height);
        }
        private void PlaceRow(int first, int end, float used, int row, float header)
        {
            float x = -used * .5f;
            for (int i = first; i < end; i++)
            {
                var tag = tags[i];
                tag.position = new Vector2(x, -header - 3 - row * 25 - 11);
                tag.root.anchoredPosition = tag.position;
                x += tag.width + 12;
            }
        }
        public void Pulse(int index, bool hit)
        { if (!visible || index < 0 || index >= count) return; tags[index].state = hit ? 2 : 1; tags[index].pulseAge = 0; }
        public void Tick(float delta)
        {
            if (!visible) return;
            age += delta;
            if (age >= duration) { Hide(); return; }
            for (int i = 0; i < count; i++) tags[i].pulseAge += delta;
            Animate();
        }
        private void Animate()
        {
            if (age < 0) { group.alpha = 0; return; }
            group.alpha = Mathf.Clamp01((duration - age) / .32f);
            float fitUnit = Mathf.Min(unit * DisplayScale, bounds.height / Mathf.Max(1, height * 1.28f));
            root.localScale = Vector3.one * fitUnit;
            float half = width * fitUnit * .64f + 8 * unit;
            float x = bounds.width < half * 2 ? bounds.center.x : Mathf.Clamp(anchor.x, bounds.xMin + half, bounds.xMax - half);
            float minY = bounds.yMin, maxY = Mathf.Max(minY, bounds.yMax - height * fitUnit * 1.28f);
            float y = Mathf.Clamp(anchor.y + 12 * unit + Mathf.Max(0, age - .22f) * 24 * unit, minY, maxY);
            root.anchoredPosition = new Vector2(x, y);
            float t = Mathf.Clamp01(age / .48f); Vector2 stretch; float rotation;
            if (t < .3f) { float p = Ease(t / .3f); stretch = Vector2.Lerp(new Vector2(.3f, .45f), new Vector2(1.28f, 1.2f), p); rotation = Mathf.Lerp(-8, 4, p); }
            else if (t < .52f) { float p = Ease((t - .3f) / .22f); stretch = Vector2.Lerp(new Vector2(1.28f, 1.2f), new Vector2(.92f, 1.04f), p); rotation = Mathf.Lerp(4, -3, p); }
            else if (t < .76f) { float p = Ease((t - .52f) / .24f); stretch = Vector2.Lerp(new Vector2(.92f, 1.04f), new Vector2(1.06f, .98f), p); rotation = Mathf.Lerp(-3, 1, p); }
            else { float p = Ease((t - .76f) / .24f); stretch = Vector2.Lerp(new Vector2(1.06f, .98f), Vector2.one, p); rotation = Mathf.Lerp(1, 0, p); }
            impact.localScale = new Vector3(stretch.x, stretch.y, 1); impact.localRotation = Quaternion.Euler(0, 0, -rotation);
            impactGroup.alpha = Mathf.Clamp01(t / .3f);
            for (int i = 0; i < count; i++)
            {
                var tag = tags[i]; float target = tag.state == 0 ? .92f : tag.state == 1 ? 1.16f : 1.02f;
                float from = tag.state == 0 ? .92f : tag.state == 1 ? .92f : 1.16f;
                float pulse = Mathf.Lerp(from, target, Ease(Mathf.Clamp01(tag.pulseAge / .16f)));
                float fit = Mathf.Min(1, width / Mathf.Max(1, tag.root.sizeDelta.x));
                tag.root.localScale = Vector3.one * (fit * pulse);
                tag.root.anchoredPosition = tag.position + new Vector2(0, tag.state == 1 ? 2 : 0);
                tag.group.alpha = tag.state == 0 ? .78f : 1;
            }
        }
        private static float Ease(float t) => 1 - (1 - t) * (1 - t);
        public void Hide()
        { visible = false; group.alpha = 0; gameObject.SetActive(false); }
    }
}
