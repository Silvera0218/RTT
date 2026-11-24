using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    /// <summary>
    /// Seamless procedural liquid score bar fill drawn over the Slider's (hidden) filled Image:
    /// smooth rounded leading edge, no segment dividers or star clutter, continuously warming its
    /// flowing gradient as progress approaches completion.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class RotationScoreFlowGraphic : MaskableGraphic
    {
        private const int Slices = 28, Columns = Slices + 3;
        private const float IdleFlowSpeed = .15f, FullFlowSpeed = .34f, SweepPeriod = .36f;

        private static readonly Color32[] CoolStops =
        {
            new Color32(14, 204, 252, 255),
            new Color32(42, 234, 224, 255),
            new Color32(84, 246, 172, 255),
            new Color32(148, 244, 118, 255)
        };

        private static readonly Color32[] WarmStops =
        {
            new Color32(46, 238, 178, 255),
            new Color32(132, 244, 112, 255),
            new Color32(248, 214, 66, 255),
            new Color32(255, 178, 44, 255)
        };

        private static readonly Color32 Flash = new Color32(255, 255, 238, 255);
        private static Texture2D pill;
        private readonly float[] xs = new float[Columns], us = new float[Columns];
        private Image source;
        private float amount = -1, phase, impactAge = -1, impactPower, impactSeconds = 1, boost;
        private bool flowing;

        public override Texture mainTexture => Pill;

        public void Bind(Image fill)
        {
            source = fill;
            raycastTarget = false;
            amount = -1;
            SetVerticesDirty();
        }

        public void SetFlowing(bool value)
        {
            if (flowing == value) return;
            flowing = value;
            if (!value) { phase = 0; impactAge = -1; }
            SetVerticesDirty();
        }

        public void Impact(float power, float seconds)
        {
            impactAge = 0;
            impactPower = power;
            impactSeconds = Mathf.Max(.1f, seconds);
            flowing = true;
            SetVerticesDirty();
        }

        internal void Tick(float delta)
        {
            if (source == null || !isActiveAndEnabled || delta < 0 || float.IsNaN(delta) || float.IsInfinity(delta)) return;
            float value = Mathf.Clamp01(source.fillAmount);
            bool dirty = value != amount;
            amount = value;

            boost = 0;
            if (impactAge >= 0)
            {
                impactAge += delta;
                boost = Mathf.Clamp01((impactSeconds - impactAge) / (impactSeconds * .32f)) * impactPower;
                if (impactAge >= impactSeconds) { impactAge = -1; boost = 0; }
                dirty = true;
            }

            if (amount > .0001f)
            {
                float speed = (flowing ? FullFlowSpeed : IdleFlowSpeed + .10f * amount) + 1.5f * boost;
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
            float lift = .13f * boost;
            Band(vh, r, 0, 1, 0, center, lift);
            Band(vh, r, 0, .18f, 1, center, lift);
            Band(vh, r, .66f, .84f, 2, center, lift);
        }

        private void Band(VertexHelper vh, Rect r, float y0, float y1, int kind, float center, float lift)
        {
            int start = vh.currentVertCount;
            float warmth = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((amount - .25f) / .70f));
            for (int i = 0; i < Columns; i++)
            {
                float xn = xs[i] / r.width;
                Color32 c;
                if (kind == 1) c = new Color32(0, 20, 42, 54);
                else if (kind == 2) c = new Color32(255, 255, 255, 96);
                else
                {
                    Color32 cool = SampleStops(CoolStops, xn - phase);
                    Color32 warm = SampleStops(WarmStops, xn - phase);
                    c = Color32.Lerp(cool, warm, warmth);
                    if (lift > 0) c = Color32.Lerp(c, Flash, lift);
                    if (impactAge >= 0)
                    {
                        float d = (xn - center) / .14f;
                        c = Color32.Lerp(c, Flash, Mathf.Min(.82f, .75f * boost * Mathf.Exp(-d * d)));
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

        private static Color32 SampleStops(Color32[] stops, float s)
        {
            s = Mathf.Repeat(s, 2f); if (s > 1f) s = 2f - s;
            float f = s * (stops.Length - 1);
            int i = Mathf.Min(stops.Length - 2, (int)f);
            return Color32.Lerp(stops[i], stops[i + 1], f - i);
        }

        private static Texture2D Pill
        {
            get
            {
                if (pill != null) return pill;
                const int W = 96, H = 48; const float R = 24f;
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

    /// <summary>
    /// Clean, undivided frosted-ice double-ring empty capsule (calibrated for 86px outer / 68px inner height).
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class RotationScoreTrackGraphic : MaskableGraphic
    {
        private static Texture2D trackPill;
        public override Texture mainTexture => TrackPill;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = GetPixelAdjustedRect();
            if (r.width <= 0f || r.height <= 0f) return;

            float cap = Mathf.Min(r.height * .5f, r.width * .5f);
            int start = vh.currentVertCount;
            Color32 tint = color;
            float x0 = r.xMin, x1 = r.xMin + cap, x2 = r.xMax - cap, x3 = r.xMax;
            float y0 = r.yMin, y1 = r.yMax;
            vh.AddVert(new Vector3(x0, y0), tint, new Vector2(0f, 0f));
            vh.AddVert(new Vector3(x0, y1), tint, new Vector2(0f, 1f));
            vh.AddVert(new Vector3(x1, y0), tint, new Vector2(.25f, 0f));
            vh.AddVert(new Vector3(x1, y1), tint, new Vector2(.25f, 1f));
            vh.AddVert(new Vector3(x2, y0), tint, new Vector2(.75f, 0f));
            vh.AddVert(new Vector3(x2, y1), tint, new Vector2(.75f, 1f));
            vh.AddVert(new Vector3(x3, y0), tint, new Vector2(1f, 0f));
            vh.AddVert(new Vector3(x3, y1), tint, new Vector2(1f, 1f));
            for (int i = 0; i < 3; i++)
            {
                int a = start + i * 2;
                vh.AddTriangle(a, a + 1, a + 3);
                vh.AddTriangle(a, a + 3, a + 2);
            }
        }

        private static Texture2D TrackPill
        {
            get
            {
                if (trackPill != null) return trackPill;
                const int W = 256, H = 128;
                const float R = 64f, RingTexels = 4.6f, CollarTexels = 13.4f;
                trackPill = new Texture2D(W, H, TextureFormat.RGBA32, true)
                {
                    name = "RotationScoreFrostedIceTrack",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Trilinear,
                    hideFlags = HideFlags.DontSave
                };
                var pixels = new Color32[W * H];
                for (int y = 0; y < H; y++)
                {
                    float fy = y + .5f;
                    for (int x = 0; x < W; x++)
                    {
                        float fx = x + .5f;
                        float cx = Mathf.Clamp(fx, R, W - R);
                        float dOut = Mathf.Sqrt((fx - cx) * (fx - cx) + (fy - R) * (fy - R)) - R;

                        float covOuter = Mathf.Clamp01(.5f - dOut);
                        float covRingInner = Mathf.Clamp01(.5f - (dOut + RingTexels));
                        float ringA = (covOuter - covRingInner) * (244f / 255f);

                        float covBody = Mathf.Clamp01(.5f - (dOut + CollarTexels));
                        float bodyA = covBody * (136f / 255f);

                        float outA = ringA + bodyA * (1f - ringA);
                        if (outA <= .001f) continue;
                        float inv = 1f / outA;
                        float rr = (255f * ringA + 204f * bodyA * (1f - ringA)) * inv;
                        float gg = (255f * ringA + 226f * bodyA * (1f - ringA)) * inv;
                        float bb = (255f * ringA + 244f * bodyA * (1f - ringA)) * inv;
                        pixels[y * W + x] = new Color32(
                            (byte)Mathf.Clamp(Mathf.RoundToInt(rr), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(gg), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(bb), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(outA * 255f), 0, 255));
                    }
                }
                trackPill.SetPixels32(pixels);
                trackPill.Apply(true, true);
                return trackPill;
            }
        }
    }
}
