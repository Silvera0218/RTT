using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    /// <summary>
    /// Procedural score bar fill drawn over the Slider's (hidden) filled Image: a pill with a rounded leading edge,
    /// a slowly drifting cyan-green-gold gradient and highlight/shade bands. A full bar flows faster,
    /// with repeated bright sweeps during the overflow burst.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class RotationScoreFlowGraphic : MaskableGraphic
    {
        private const int Slices = 24, Columns = Slices + 3;
        private const float IdleFlowSpeed = .14f, FullFlowSpeed = .32f, SweepPeriod = .36f;
        private static readonly Color32[] Stops =
        {
            new Color32(1, 241, 226, 255), new Color32(50, 245, 182, 255), new Color32(100, 249, 138, 255),
            new Color32(174, 231, 95, 255), new Color32(254, 208, 52, 255)
        };
        private static readonly Color32 Flash = new Color32(255, 255, 236, 255);
        private static Texture2D pill;
        private readonly float[] xs = new float[Columns], us = new float[Columns];
        private Image source;
        private float amount = -1, phase, impactAge = -1, impactPower, impactSeconds = 1, boost;
        private bool flowing;

        public override Texture mainTexture => Pill;
        public void Bind(Image fill) { source = fill; raycastTarget = false; amount = -1; SetVerticesDirty(); }
        /// <summary>Selects the faster flow used by a full bar.</summary>
        public void SetFlowing(bool value)
        {
            if (flowing == value) return;
            flowing = value; if (!value) { phase = 0; impactAge = -1; }
            SetVerticesDirty();
        }
        /// <summary>Sustained burst: fast rightward stream plus a bright sweep every <see cref="SweepPeriod"/> seconds.</summary>
        public void Impact(float power, float seconds)
        { impactAge = 0; impactPower = power; impactSeconds = Mathf.Max(.1f, seconds); flowing = true; SetVerticesDirty(); }

        // Advanced only by the battle presentation clock; paused time is never accumulated.
        internal void Tick(float delta)
        {
            if (source == null || !isActiveAndEnabled || delta < 0 || float.IsNaN(delta) || float.IsInfinity(delta)) return;
            float value = Mathf.Clamp01(source.fillAmount);
            bool dirty = value != amount; amount = value;
            boost = 0;
            if (impactAge >= 0)
            {
                impactAge += delta;
                boost = Mathf.Clamp01((impactSeconds - impactAge) / (impactSeconds * .3f)) * impactPower;
                if (impactAge >= impactSeconds) { impactAge = -1; boost = 0; }
                dirty = true;
            }
            // Phase increases => colours travel towards the bar's right end.
            if (amount > .0001f)
            {
                float speed = flowing ? FullFlowSpeed + 1.6f * boost : IdleFlowSpeed;
                phase = Mathf.Repeat(phase + delta * speed, 2f);
                dirty = true;
            }
            else phase = 0;
            if (dirty) SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (amount <= .0001f) return;
            var r = GetPixelAdjustedRect();
            if (r.width <= 0 || r.height <= 0) return;
            float h = r.height, cap = Mathf.Min(h * .5f, r.width * .5f), w = Mathf.Max(cap * 2, r.width * amount);
            xs[0] = 0; us[0] = 0; xs[1] = cap; us[1] = .25f;
            for (int i = 1; i < Slices; i++) { xs[i + 1] = cap + (w - cap * 2) * i / Slices; us[i + 1] = .25f + .5f * i / Slices; }
            xs[Columns - 2] = w - cap; us[Columns - 2] = .75f; xs[Columns - 1] = w; us[Columns - 1] = 1;
            float center = impactAge >= 0 ? -.2f + Mathf.Repeat(impactAge, SweepPeriod) / SweepPeriod * 1.5f : 0;
            float lift = .12f * boost, t = 0;
            // Body, bottom shade, top highlight; all sample the pill mask so the rounded ends clip every band.
            Band(vh, r, 0, 1, 0, center, t, lift);
            Band(vh, r, 0, .18f, 1, center, t, lift);
            Band(vh, r, .64f, .82f, 2, center, t, lift);
        }
        private void Band(VertexHelper vh, Rect r, float y0, float y1, int kind, float center, float t, float lift)
        {
            int start = vh.currentVertCount;
            for (int i = 0; i < Columns; i++)
            {
                float xn = xs[i] / r.width;
                Color32 c;
                if (kind == 1) c = new Color32(0, 0, 0, 52);
                else if (kind == 2) c = new Color32(255, 255, 255, 100);
                else
                {
                    c = Palette(xn - phase);
                    if (lift > 0) c = Color32.Lerp(c, Flash, lift);
                    if (impactAge >= 0)
                    {
                        float d = (xn - center) / .14f;
                        c = Color32.Lerp(c, Flash, Mathf.Min(.8f, .75f * boost * Mathf.Exp(-d * d)));
                    }
                }
                float x = r.xMin + xs[i];
                vh.AddVert(new Vector3(x, r.yMin + y0 * r.height), c, new Vector2(us[i], y0));
                vh.AddVert(new Vector3(x, r.yMin + y1 * r.height), c, new Vector2(us[i], y1));
            }
            for (int i = 0; i < Columns - 1; i++)
            {
                int a = start + i * 2;
                vh.AddTriangle(a, a + 1, a + 3); vh.AddTriangle(a, a + 3, a + 2);
            }
        }
        /// <summary>Mirrored (ping-pong) gradient so the flow loops seamlessly; s in [0,1] is the authored left-to-right look.</summary>
        private static Color32 Palette(float s)
        {
            s = Mathf.Repeat(s, 2f); if (s > 1) s = 2 - s;
            float f = s * (Stops.Length - 1); int i = Mathf.Min(Stops.Length - 2, (int)f);
            return Color32.Lerp(Stops[i], Stops[i + 1], f - i);
        }
        private static Texture2D Pill
        {
            get
            {
                if (pill != null) return pill;
                const int W = 64, H = 32; const float R = 16;
                pill = new Texture2D(W, H, TextureFormat.RGBA32, false)
                { name = "RotationScoreFlowPill", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
                var pixels = new Color32[W * H];
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        float px = x + .5f, py = y + .5f, cx = Mathf.Clamp(px, R, W - R);
                        float d = Mathf.Sqrt((px - cx) * (px - cx) + (py - R) * (py - R));
                        pixels[y * W + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(R - .5f - d + .5f)));
                    }
                pill.SetPixels32(pixels); pill.Apply(false, true);
                return pill;
            }
        }
    }
}
