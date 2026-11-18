using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    internal struct RotationScoreParticle
    {
        internal Vector2 Start, Velocity, Position;
        internal Color32 Color;
        internal float Age, Life, InitialSize, Size, Angle;
        internal int Wave;
    }

    /// <summary>One UI mesh for the bounded particle pool, without per-particle GameObjects.</summary>
    [AddComponentMenu("")]
    public sealed class RotationScoreParticleGraphic : MaskableGraphic
    {
        private RotationScoreParticle[] particles;
        private int count;
        private bool prewarming;
        private Vector2 clearCenter;
        private float clearRadius, clearAge = -1;
        private bool strongClear;
        private const int ClearRingSegments = 48;
        private const float ClearRingSeconds = .3f;
        // Slots 0-5: score waves; slot 6: score overflow.
        internal const int ImpactSlots = 7, OverflowSlot = 6;
        private readonly Vector2[] impacts = new Vector2[ImpactSlots];
        private readonly float[] impactAges = new float[ImpactSlots];
        private readonly Color32[] impactColors = new Color32[ImpactSlots];
        private readonly float[] impactUnits = new float[ImpactSlots];
        private const int DotResolution = 64;
        private const float DotScale = 1f; // the pop tile fills its quad, like the original square flecks
        private static Texture2D dotTexture;
        public override Texture mainTexture => DotTexture;
        /// <summary>
        /// Pop-art square tile: thick dark comic outline, flat fill, hard bottom-right shade band and a top-left glint.
        /// Greyscale, tinted by vertex colour; fill sits below white so the glint can read brighter.
        /// </summary>
        private static Texture2D DotTexture
        {
            get
            {
                if (dotTexture != null) return dotTexture;
                var pixels = new Color32[DotResolution * DotResolution];
                float half = DotResolution * .5f, extent = half - 1.5f, corner = DotResolution * .09f;
                float outline = DotResolution * .095f, band = DotResolution * .13f;
                for (int y = 0; y < DotResolution; y++)
                    for (int x = 0; x < DotResolution; x++)
                    {
                        float dx = x + .5f - half, dy = y + .5f - half;
                        // Rounded-square distance (negative inside).
                        float qx = Mathf.Abs(dx) - (extent - corner), qy = Mathf.Abs(dy) - (extent - corner);
                        float d = Mathf.Sqrt(Mathf.Max(qx, 0) * Mathf.Max(qx, 0) + Mathf.Max(qy, 0) * Mathf.Max(qy, 0))
                            + Mathf.Min(Mathf.Max(qx, qy), 0) - corner;
                        float alpha = Mathf.Clamp01(.5f - d);
                        float inner = extent - outline; // inner face half-size
                        float value = .95f;
                        // Hard L-shaped shade on the bottom and right inner edges (texture y grows upward).
                        if (dx > inner - band || dy < -(inner - band)) value = .7f;
                        // Top-left glint: a small bright tile plus a short highlight bar.
                        float gx = dx + inner * .52f, gy = dy - inner * .52f;
                        if (Mathf.Abs(gx) < band * .5f && Mathf.Abs(gy) < band * .5f) value = 1f;
                        else if (gy > -band * .25f && gy < band * .25f && gx > band * .5f && gx < band * 1.6f) value = .97f;
                        value = Mathf.Lerp(value, .3f, Mathf.Clamp01(d + outline + .5f));
                        byte v = (byte)Mathf.RoundToInt(value * 255f);
                        pixels[y * DotResolution + x] = new Color32(v, v, v, (byte)Mathf.RoundToInt(alpha * 255f));
                    }
                dotTexture = new Texture2D(DotResolution, DotResolution, TextureFormat.RGBA32, true)
                { name = "RotationScorePopTile", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
                // Mips keep the 10-20 px on-screen dots from shimmering; the whole chain is ~21 KB, built once.
                dotTexture.SetPixels32(pixels); dotTexture.Apply(true, true);
                return dotTexture;
            }
        }
        internal void Prepare(RotationScoreParticle[] buffer)
        {
            particles = buffer; prewarming = true;
            // Grow Unity's reusable VertexHelper/mesh buffers during loading, at the maximum mesh size.
            UpdateGeometry(); prewarming = false; Clear();
        }
        internal void SetCount(int value) { count = value; SetVerticesDirty(); }
        internal void SetClearImpact(Vector2 center, float radius, float age, bool strong)
        {
            // Expired rings share the inactive state: clear their mesh once, then stop invalidating it.
            if (age >= ClearRingSeconds) age = -1;
            if (age < 0 && clearAge < 0) return;
            clearCenter = center; clearRadius = radius; clearAge = age; strongClear = strong;
            SetVerticesDirty();
        }
        internal void Hit(int wave, Vector2 position, Color32 color, float unit)
        { impacts[wave] = position; impactColors[wave] = color; impactUnits[wave] = unit; impactAges[wave] = .001f; }
        internal void TickImpacts(float delta)
        {
            bool dirty = false;
            for (int i = 0; i < ImpactSlots; i++) if (impactAges[i] > 0)
            { impactAges[i] += delta; if (impactAges[i] >= .36f) impactAges[i] = 0; dirty = true; }
            if (dirty) SetVerticesDirty();
        }
        internal void Clear()
        { count = 0; clearAge = -1; for (int i = 0; i < ImpactSlots; i++) impactAges[i] = 0; SetVerticesDirty(); }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            int n = prewarming ? (particles != null ? particles.Length : 1120) : count;
            for (int i = 0; i < n; i++)
            {
                var p = !prewarming && particles != null ? particles[i] : default;
                float r = p.Size * .5f * DotScale;
                if (p.Angle == 0)
                    Dot(mesh, p.Position + new Vector2(-r, -r), p.Position + new Vector2(-r, r),
                        p.Position + new Vector2(r, r), p.Position + new Vector2(r, -r), p.Color);
                else
                {
                    float a = p.Angle * Mathf.Deg2Rad;
                    var u = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                    var v = new Vector2(-u.y, u.x);
                    Dot(mesh, p.Position-u-v, p.Position-u+v, p.Position+u+v, p.Position+u-v, p.Color);
                }
            }
            for (int i = 0; i < ImpactSlots; i++)
            {
                if (!prewarming && impactAges[i] <= 0) continue;
                float t = impactAges[i] / .36f;
                // Halftone ring: twelve dots that shrink as the ring expands.
                float r = Mathf.Lerp(5, 34, 1 - (1 - t) * (1 - t)) * impactUnits[i];
                float dot = Mathf.Lerp(4.2f, 1.4f, t) * impactUnits[i];
                var c = impactColors[i]; c.a = (byte)(255 * (1 - t));
                for (int j = 0; j < 12; j++)
                {
                    float a = j * Mathf.PI / 6;
                    var centre = impacts[i] + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                    float s = (j & 1) == 0 ? dot : dot * .65f;
                    Dot(mesh, centre + new Vector2(-s, -s), centre + new Vector2(-s, s), centre + new Vector2(s, s), centre + new Vector2(s, -s), c);
                }
            }
            if (prewarming || clearAge >= 0 && clearAge < ClearRingSeconds)
            {
                // One regional impact, independent of the number of per-cell Spine instances.
                float t = Mathf.Clamp01(clearAge / ClearRingSeconds), unit = clearRadius / 3f;
                for (int ring = 0; ring < 2; ring++)
                {
                    float radius = clearRadius * (.35f + t * (ring == 0 ? 1.05f : .75f));
                    float width = Mathf.Max(.1f, unit * .10f * (1 - t));
                    var tint = new Color32(210, 255, 250, (byte)(255 * (1 - t) * (ring == 0 ? .8f : .35f) * (strongClear ? 1 : .65f)));
                    for (int i = 0; i < ClearRingSegments; i++)
                    {
                        float a = i * Mathf.PI * 2 / ClearRingSegments, b = (i + 1) * Mathf.PI * 2 / ClearRingSegments;
                        var u = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); var v = new Vector2(Mathf.Cos(b), Mathf.Sin(b));
                        Quad(mesh, clearCenter + u * (radius - width), clearCenter + u * (radius + width),
                            clearCenter + v * (radius + width), clearCenter + v * (radius - width), tint);
                    }
                }
            }
        }
        private static void Dot(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 color)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(a, color, new Vector2(0, 0)); mesh.AddVert(b, color, new Vector2(0, 1));
            mesh.AddVert(c, color, new Vector2(1, 1)); mesh.AddVert(d, color, new Vector2(1, 0));
            mesh.AddTriangle(start, start + 1, start + 2); mesh.AddTriangle(start, start + 2, start + 3);
        }
        /// <summary>Solid quad sampling the dot's opaque centre (impact rings).</summary>
        private static void Quad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 color)
        {
            int start = mesh.currentVertCount; var centre = new Vector2(.5f, .5f);
            mesh.AddVert(a, color, centre); mesh.AddVert(b, color, centre);
            mesh.AddVert(c, color, centre); mesh.AddVert(d, color, centre);
            mesh.AddTriangle(start, start + 1, start + 2); mesh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
