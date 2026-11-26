using System;
using Rotation.Levels;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    // One cached perimeter table per intro. No temporary arrays or geometry generation while ticking.
    internal sealed class RotationOutlineReveal
    {
        internal const float Duration = .9f;
        private float[] starts = Array.Empty<float>();
        private float total, elapsed = Duration;
        private bool reverse;
        internal bool Active => elapsed < Duration;
        internal void Begin(RotationOutlineRun[] runs, bool clockwise)
        {
            if (starts.Length != runs.Length) starts = new float[runs.Length];
            total = 0;
            for (int i = 0; i < runs.Length; i++) { starts[i] = total; total += runs[i].Length; }
            reverse = clockwise; elapsed = total > 0 ? 0 : Duration;
        }
        internal bool Tick(float delta)
        {
            if (!Active || delta <= 0 || float.IsNaN(delta) || float.IsInfinity(delta)) return false;
            elapsed = Math.Min(Duration, elapsed + delta); return true;
        }
        internal void Finish() => elapsed = Duration;
        internal void Range(int index, float length, out float start, out float end)
        {
            if (!Active) { start = 0; end = 1; return; }
            float offset = reverse ? total - starts[index] - length : starts[index];
            float fraction = Math.Max(0, Math.Min(1, (total * elapsed / Duration - offset) / length));
            start = reverse ? 1 - fraction : 0; end = reverse ? 1 : fraction;
        }
    }

    /// <summary>Procedural red breathing contour &amp; sonar wave highlighting enclosed lethal target cavities before settlement.</summary>
    [AddComponentMenu("")]
    internal sealed class RotationDeadlockGlowGraphic : MaskableGraphic
    {
        private const int LutWidth = 256;
        private const int LutHeight = 96;
        private const int BreathRowStart = 4;
        private const int BreathRowSpan = 63;
        private const float RippleSampleV = 84f / LutHeight;
        private const float CornerRadius = .24f;
        private const float InnerWidth = .24f;
        private const float CoreU = InnerWidth / (InnerWidth + .42f);
        private const float RestingBreath = .68f;
        private const int ArcSteps = 8;

        private static readonly float[] ArcCos = new float[ArcSteps + 1];
        private static readonly float[] ArcSin = new float[ArcSteps + 1];
        private static Texture2D lutTexture;

        static RotationDeadlockGlowGraphic()
        {
            for (int i = 0; i <= ArcSteps; i++)
            {
                float angle = Mathf.PI * .5f * i / ArcSteps;
                ArcCos[i] = Mathf.Cos(angle);
                ArcSin[i] = Mathf.Sin(angle);
            }
        }

        private RotationCell[] cachedCells = Array.Empty<RotationCell>();
        private RotationOutlineRun[] cachedRuns = Array.Empty<RotationOutlineRun>();
        private Vector2 origin;
        private float cellSize;
        private float breath = RestingBreath;
        private float masterAlpha;
        private float rippleProgress = -1f;
        private int prewarmRuns;
        private bool hasVisibleMesh;

        public override Texture mainTexture => LutTexture;

        private static Texture2D LutTexture
        {
            get
            {
                if (lutTexture != null) return lutTexture;
                var pixels = new Color32[LutWidth * LutHeight];
                for (int y = 0; y < 72; y++)
                {
                    float b = Mathf.Clamp01((y - BreathRowStart) / (float)BreathRowSpan);
                    for (int x = 0; x < LutWidth; x++)
                        pixels[y * LutWidth + x] = EvalRibbonTexel(x / (float)(LutWidth - 1), b);
                }
                for (int x = 0; x < LutWidth; x++)
                {
                    var ripple = EvalRippleTexel(x / (float)(LutWidth - 1));
                    for (int y = 72; y < LutHeight; y++)
                        pixels[y * LutWidth + x] = ripple;
                }
                lutTexture = new Texture2D(LutWidth, LutHeight, TextureFormat.RGBA32, false)
                {
                    name = "RotationDeadlockGlowLut",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave
                };
                lutTexture.SetPixels32(pixels);
                lutTexture.Apply(false, true);
                return lutTexture;
            }
        }

        private static Color32 EvalRibbonTexel(float u, float b)
        {
            float d = u < CoreU ? (u - CoreU) / CoreU : (u - CoreU) / (1f - CoreU);
            float coreHot = Mathf.Exp(-(d / .068f) * (d / .068f));
            float rimBody = Mathf.Exp(-(d / .165f) * (d / .165f));
            float halo, haloStrength;
            if (d >= 0f)
            {
                float fade = Mathf.Pow(1f - Mathf.Clamp01(d), 1.6f);
                halo = Mathf.Exp(-(d / .48f) * (d / .48f)) * fade;
                haloStrength = Mathf.Lerp(.26f, .86f, b);
            }
            else
            {
                float ad = -d;
                float fade = Mathf.Pow(1f - Mathf.Clamp01(ad), 1.5f);
                halo = Mathf.Exp(-(ad / .68f) * (ad / .68f)) * fade;
                haloStrength = Mathf.Lerp(.32f, .88f, b);
            }
            float rimStrength = Mathf.Lerp(.72f, .99f, b);
            float hotStrength = Mathf.Lerp(.12f, .94f, Mathf.Pow(b, 1.25f));
            float alpha = Mathf.Clamp01(1f - (1f - halo * haloStrength) * (1f - rimBody * rimStrength));

            // Warm scarlet-vermilion palette avoids desaturating to dusty grey/violet over the sky-blue board.
            Color aura = Color.Lerp(new Color(.80f, .047f, .063f, 1f), new Color(1f, .094f, .071f, 1f), b);
            Color rim = Color.Lerp(new Color(.94f, .094f, .094f, 1f), new Color(1f, .212f, .149f, 1f), b);
            Color hot = Color.Lerp(new Color(1f, .58f, .52f, 1f), new Color(1f, .96f, .925f, 1f), b);

            float rimMix = Mathf.Clamp01(rimBody * rimStrength / Mathf.Max(.0001f, alpha));
            Color rgb = Color.Lerp(aura, rim, rimMix);
            rgb = Color.Lerp(rgb, hot, Mathf.Clamp01(coreHot * hotStrength));
            return new Color32(
                (byte)Mathf.RoundToInt(Mathf.Clamp01(rgb.r) * 255f),
                (byte)Mathf.RoundToInt(Mathf.Clamp01(rgb.g) * 255f),
                (byte)Mathf.RoundToInt(Mathf.Clamp01(rgb.b) * 255f),
                (byte)Mathf.RoundToInt(alpha * 255f));
        }

        private static Color32 EvalRippleTexel(float u)
        {
            float d = (u - .5f) * 2f;
            float fade = Mathf.Pow(1f - Mathf.Clamp01(Mathf.Abs(d)), 1.5f);
            float ring = Mathf.Exp(-(d / .46f) * (d / .46f)) * fade;
            float core = Mathf.Exp(-(d / .18f) * (d / .18f)) * fade;
            Color rgb = Color.Lerp(new Color(1f, .18f, .14f, 1f), new Color(1f, .88f, .83f, 1f), core);
            return new Color32(
                (byte)Mathf.RoundToInt(rgb.r * 255f),
                (byte)Mathf.RoundToInt(rgb.g * 255f),
                (byte)Mathf.RoundToInt(rgb.b * 255f),
                (byte)Mathf.RoundToInt(Mathf.Clamp01(ring) * 255f));
        }

        internal static void EnsureLutWarm() => _ = LutTexture;

        internal void Prewarm(int maxOutlineRuns)
        {
            _ = LutTexture;
            prewarmRuns = Mathf.Clamp(maxOutlineRuns, 8, 64);
            UpdateGeometry();
            prewarmRuns = 0;
            Clear();
        }

        internal void Clear()
        {
            cachedCells = Array.Empty<RotationCell>();
            cachedRuns = Array.Empty<RotationOutlineRun>();
            masterAlpha = 0f;
            rippleProgress = -1f;
            if (!hasVisibleMesh) return;
            hasVisibleMesh = false;
            SetVerticesDirty();
        }

        internal void Render(RotationCell[] enclosed, Vector2 boardOrigin, float pitch, bool animating, float progress)
        {
            if (enclosed == null || enclosed.Length == 0 || pitch <= .001f)
            {
                Clear();
                return;
            }
            bool changed = false;
            if (!SameCells(enclosed, cachedCells))
            {
                cachedCells = enclosed;
                cachedRuns = RotationOutlineGeometry.BuildRuns(enclosed);
                changed = true;
            }
            EvaluateTimeline(animating, Mathf.Clamp01(progress), out float nextBreath, out float nextAlpha, out float nextRipple);
            if (!changed
                && hasVisibleMesh
                && (boardOrigin - origin).sqrMagnitude < .0001f
                && Mathf.Abs(pitch - cellSize) < .0001f
                && Mathf.Abs(nextBreath - breath) < .0005f
                && Mathf.Abs(nextAlpha - masterAlpha) < .0005f
                && Mathf.Abs(nextRipple - rippleProgress) < .0005f)
                return;

            origin = boardOrigin;
            cellSize = pitch;
            breath = nextBreath;
            masterAlpha = nextAlpha;
            rippleProgress = nextRipple;
            hasVisibleMesh = true;
            SetVerticesDirty();
        }

        private static void EvaluateTimeline(bool animating, float p, out float breathValue, out float alphaValue, out float rippleValue)
        {
            if (!animating)
            {
                breathValue = RestingBreath;
                alphaValue = 1f;
                rippleValue = -1f;
                return;
            }
            alphaValue = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(p / .06f));
            rippleValue = p < .26f ? p / .26f : (p >= .36f && p < .60f ? (p - .36f) / .24f : -1f);

            // Three clear breathing pulses over 2.4s, settling seamlessly to RestingBreath at p = 1.
            if (p < .10f) breathValue = Mathf.SmoothStep(.24f, 1f, p / .10f);
            else if (p < .27f) breathValue = Mathf.SmoothStep(1f, .16f, (p - .10f) / .17f);
            else if (p < .44f) breathValue = Mathf.SmoothStep(.16f, 1f, (p - .27f) / .17f);
            else if (p < .61f) breathValue = Mathf.SmoothStep(1f, .16f, (p - .44f) / .17f);
            else if (p < .78f) breathValue = Mathf.SmoothStep(.16f, .98f, (p - .61f) / .17f);
            else breathValue = Mathf.SmoothStep(.98f, RestingBreath, (p - .78f) / .22f);
        }

        private static bool SameCells(RotationCell[] a, RotationCell[] b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (!a[i].Equals(b[i])) return false;
            return true;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (prewarmRuns > 0)
            {
                int quads = prewarmRuns * (3 + ArcSteps * 2);
                var zero = Vector2.zero;
                var clear = new Color32(0, 0, 0, 0);
                for (int i = 0; i < quads; i++)
                    AddQuad(mesh, zero, zero, zero, zero, clear, zero, zero, zero, zero);
                return;
            }
            if (!hasVisibleMesh || masterAlpha <= .001f || cachedRuns.Length == 0 || cellSize <= .001f) return;

            float vBreath = (BreathRowStart + .5f + BreathRowSpan * Mathf.Clamp01(breath)) / LutHeight;
            float outerWidth = Mathf.Lerp(.32f, .45f, breath);
            var mainColor = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(masterAlpha) * 255f));
            var uvInner = new Vector2(0f, vBreath);
            var uvCore = new Vector2(CoreU, vBreath);
            var uvOuter = new Vector2(1f, vBreath);

            for (int i = 0; i < cachedRuns.Length; i++)
                AppendRibbonRun(mesh, cachedRuns[i], outerWidth, mainColor, uvInner, uvCore, uvOuter);

            if (rippleProgress >= 0f && rippleProgress <= 1f)
            {
                float inv = 1f - rippleProgress;
                float ease = 1f - inv * inv * inv;
                float ringCenter = Mathf.Lerp(.03f, .40f, ease);
                float ringHalf = Mathf.Lerp(.075f, .040f, rippleProgress);
                float s0 = Mathf.Max(0f, ringCenter - ringHalf);
                float s1 = Mathf.Min(.47f, ringCenter + ringHalf);
                byte rippleAlpha = (byte)Mathf.RoundToInt(235f * Mathf.Pow(inv, 1.35f) * Mathf.Clamp01(masterAlpha));
                if (rippleAlpha > 1 && s1 - s0 > .004f)
                {
                    var rippleColor = new Color32(255, 255, 255, rippleAlpha);
                    var rUv0 = new Vector2(0f, RippleSampleV);
                    var rUv1 = new Vector2(1f, RippleSampleV);
                    for (int i = 0; i < cachedRuns.Length; i++)
                        AppendRippleRun(mesh, cachedRuns[i], s0, s1, rippleColor, rUv0, rUv1);
                }
            }
        }

        private Vector2 ToLocal(Vector2 grid) => origin + grid * cellSize;

        private void AppendRibbonRun(VertexHelper mesh, RotationOutlineRun run, float outerWidth,
            Color32 color, Vector2 uvInner, Vector2 uvCore, Vector2 uvOuter)
        {
            Vector2 start = new Vector2(run.Start.x * .5f, run.Start.y * .5f);
            Vector2 end = new Vector2(run.End.x * .5f, run.End.y * .5f);
            float length = run.Length;
            Vector2 tangent = new Vector2((end.x - start.x) / length, (end.y - start.y) / length);
            Vector2 inward = new Vector2(-tangent.y, tangent.x);
            Vector2 outward = -inward;

            float xBound0 = run.StartTurn > 0 ? CornerRadius : 0f;
            float xBound1 = length - (run.EndTurn > 0 ? CornerRadius : 0f);
            Vector2 b0 = start + tangent * xBound0;
            Vector2 b1 = start + tangent * xBound1;

            // 1. Straight inner band (s in [-InnerWidth, 0], u in [0, CoreU])
            AddQuad(mesh,
                ToLocal(b0 + inward * InnerWidth),
                ToLocal(b0),
                ToLocal(b1),
                ToLocal(b1 + inward * InnerWidth),
                color, uvInner, uvCore, uvCore, uvInner);

            // 2. Straight outer trapezoid (s in [0, +outerWidth], u in [CoreU, 1])
            float xOuter0 = run.StartTurn > 0 ? CornerRadius : outerWidth;
            float xOuter1 = length - (run.EndTurn > 0 ? CornerRadius : outerWidth);
            AddQuad(mesh,
                ToLocal(b0),
                ToLocal(start + tangent * xOuter0 + outward * outerWidth),
                ToLocal(start + tangent * xOuter1 + outward * outerWidth),
                ToLocal(b1),
                color, uvCore, uvOuter, uvOuter, uvCore);

            // 3. Corner join at run.End
            if (run.EndTurn > 0)
            {
                Vector2 center = end - tangent * CornerRadius + inward * CornerRadius;
                Vector2 centerLocal = ToLocal(center);
                float outerRadius = CornerRadius + outerWidth;
                Vector2 prevDir = outward;
                for (int step = 1; step <= ArcSteps; step++)
                {
                    Vector2 nextDir = outward * ArcCos[step] + tangent * ArcSin[step];
                    Vector2 c0 = ToLocal(center + prevDir * CornerRadius);
                    Vector2 c1 = ToLocal(center + nextDir * CornerRadius);
                    Vector2 o0 = ToLocal(center + prevDir * outerRadius);
                    Vector2 o1 = ToLocal(center + nextDir * outerRadius);
                    AddTriangle(mesh, centerLocal, c0, c1, color, uvInner, uvCore, uvCore);
                    AddQuad(mesh, c0, o0, o1, c1, color, uvCore, uvOuter, uvOuter, uvCore);
                    prevDir = nextDir;
                }
            }
            else if (run.EndTurn < 0)
            {
                Vector2 pivotLocal = ToLocal(end);
                Vector2 prevDir = inward;
                for (int step = 1; step <= ArcSteps; step++)
                {
                    Vector2 nextDir = inward * ArcCos[step] + tangent * ArcSin[step];
                    AddTriangle(mesh,
                        pivotLocal,
                        ToLocal(end + prevDir * InnerWidth),
                        ToLocal(end + nextDir * InnerWidth),
                        color, uvCore, uvInner, uvInner);
                    prevDir = nextDir;
                }
            }
        }

        private void AppendRippleRun(VertexHelper mesh, RotationOutlineRun run, float s0, float s1,
            Color32 color, Vector2 uv0, Vector2 uv1)
        {
            Vector2 start = new Vector2(run.Start.x * .5f, run.Start.y * .5f);
            Vector2 end = new Vector2(run.End.x * .5f, run.End.y * .5f);
            float length = run.Length;
            Vector2 tangent = new Vector2((end.x - start.x) / length, (end.y - start.y) / length);
            Vector2 inward = new Vector2(-tangent.y, tangent.x);
            Vector2 outward = -inward;

            float xIn0 = run.StartTurn > 0 ? CornerRadius : s0;
            float xIn1 = length - (run.EndTurn > 0 ? CornerRadius : s0);
            float xOut0 = run.StartTurn > 0 ? CornerRadius : s1;
            float xOut1 = length - (run.EndTurn > 0 ? CornerRadius : s1);

            AddQuad(mesh,
                ToLocal(start + tangent * xIn0 + outward * s0),
                ToLocal(start + tangent * xOut0 + outward * s1),
                ToLocal(start + tangent * xOut1 + outward * s1),
                ToLocal(start + tangent * xIn1 + outward * s0),
                color, uv0, uv1, uv1, uv0);

            if (run.EndTurn > 0)
            {
                Vector2 center = end - tangent * CornerRadius + inward * CornerRadius;
                float r0 = CornerRadius + s0;
                float r1 = CornerRadius + s1;
                Vector2 prevDir = outward;
                for (int step = 1; step <= ArcSteps; step++)
                {
                    Vector2 nextDir = outward * ArcCos[step] + tangent * ArcSin[step];
                    AddQuad(mesh,
                        ToLocal(center + prevDir * r0),
                        ToLocal(center + prevDir * r1),
                        ToLocal(center + nextDir * r1),
                        ToLocal(center + nextDir * r0),
                        color, uv0, uv1, uv1, uv0);
                    prevDir = nextDir;
                }
            }
        }

        private static void AddTriangle(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c,
            Color32 color, Vector2 uvA, Vector2 uvB, Vector2 uvC)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(a, color, uvA);
            mesh.AddVert(b, color, uvB);
            mesh.AddVert(c, color, uvC);
            mesh.AddTriangle(start, start + 1, start + 2);
        }

        private static void AddQuad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d,
            Color32 color, Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(a, color, uvA);
            mesh.AddVert(b, color, uvB);
            mesh.AddVert(c, color, uvC);
            mesh.AddVert(d, color, uvD);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
