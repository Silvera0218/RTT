using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace Rotation.Battle
{
    internal struct SpawnFragment
    {
        public Vector2 Offset;
        public float Alpha;
    }
    /// <summary>Normal UI Image for blocks; phase-aligned Tiled mesh with miter joins for outline strokes.</summary>
    [AddComponentMenu("")]
    public sealed class RotationCellImage : Image
    {
        private List<RotationOutlineSlice> stroke;
        private List<float> strokeCuts;
        private float strokeLength, strokeWidth, strokePitch, strokePhase;
        private int strokeStartTurn, strokeEndTurn;
        private float revealStart, revealEnd = 1;
        private bool halo;
        private SpawnFragment[] fragments;
        private int fragmentStart;
        internal void SetFragments(SpawnFragment[] values, int start = 0)
        {
            if (fragments == null && values == null) return;
            fragments = values; fragmentStart = start; SetVerticesDirty();
        }
        internal void SetHalo(bool value)
        {
            if (halo == value) return;
            halo = value; SetVerticesDirty();
        }
        public void SetReveal(float start, float end)
        {
            if (revealStart == start && revealEnd == end) return;
            revealStart = start; revealEnd = end; SetVerticesDirty();
        }
        public void SetStroke(float length, float width, float pitch, float phase, int startTurn, int endTurn)
        {
            if (stroke != null && strokeLength == length && strokeWidth == width && strokePitch == pitch
                && strokePhase == phase && strokeStartTurn == startTurn && strokeEndTurn == endTurn) return;
            // Most pooled images never draw outlines. Allocate buffers only when first used for a stroke.
            if (stroke == null) { stroke = new List<RotationOutlineSlice>(); strokeCuts = new List<float>(); }
            RotationOutlineGeometry.BuildSlices(length, width, pitch, phase, startTurn, endTurn, strokeCuts, stroke);
            strokeLength = length; strokeWidth = width; strokePitch = pitch; strokePhase = phase;
            strokeStartTurn = startTurn; strokeEndTurn = endTurn; SetVerticesDirty();
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            if (halo) { PopulateHalo(mesh); return; }
            if (fragments != null)
            {
                base.OnPopulateMesh(mesh);
                if (mesh.currentVertCount == 4) PopulateFragments(mesh);
                return;
            }
            if (type != Type.Tiled || stroke == null || sprite == null) { base.OnPopulateMesh(mesh); return; }
            mesh.Clear(); var uv = DataUtility.GetOuterUV(sprite); var rect = rectTransform.rect;
            if (revealStart >= revealEnd) return;
            float lower = revealStart <= 0 ? float.NegativeInfinity : revealStart * strokeLength;
            float upper = revealEnd >= 1 ? float.PositiveInfinity : revealEnd * strokeLength;
            foreach (var slice in stroke)
            {
                float x0 = Mathf.Max(slice.X0, lower), x1 = Mathf.Min(slice.X1, upper);
                if (x0 >= x1) continue;
                float t0 = (x0 - slice.X0) / (slice.X1 - slice.X0), t1 = (x1 - slice.X0) / (slice.X1 - slice.X0);
                int first = mesh.currentVertCount;
                void Vertex(float x, float y, float u)
                {
                    mesh.AddVert(new Vector3(rect.xMin + x, rect.center.y + y), color,
                        new Vector2(Mathf.Lerp(uv.x, uv.z, u), Mathf.Lerp(uv.y, uv.w, y / rect.height + .5f)));
                }
                Vertex(x0, Mathf.Lerp(slice.Bottom0, slice.Bottom1, t0), Mathf.Lerp(slice.U0, slice.U1, t0));
                Vertex(x0, Mathf.Lerp(slice.Top0, slice.Top1, t0), Mathf.Lerp(slice.U0, slice.U1, t0));
                Vertex(x1, Mathf.Lerp(slice.Top0, slice.Top1, t1), Mathf.Lerp(slice.U0, slice.U1, t1));
                Vertex(x1, Mathf.Lerp(slice.Bottom0, slice.Bottom1, t1), Mathf.Lerp(slice.U0, slice.U1, t1));
                mesh.AddTriangle(first, first + 1, first + 2); mesh.AddTriangle(first + 2, first + 3, first);
            }
        }
        private void PopulateFragments(VertexHelper mesh)
        {
            // Slice the already fitted sprite quad, preserving its padding, atlas UVs and highlights.
            var origin = new UIVertex(); var top = new UIVertex(); var right = new UIVertex();
            mesh.PopulateUIVertex(ref origin, 0); mesh.PopulateUIVertex(ref top, 1); mesh.PopulateUIVertex(ref right, 3);
            mesh.Clear();
            for (int y = 0; y < 3; y++) for (int x = 0; x < 3; x++)
            {
                var fragment = fragments[fragmentStart + 3 * y + x];
                if (fragment.Alpha <= 0) continue;
                int n = mesh.currentVertCount;
                void Vertex(float u, float v)
                {
                    var point = origin;
                    point.position += (right.position - origin.position) * u + (top.position - origin.position) * v + (Vector3)fragment.Offset;
                    point.uv0 += (right.uv0 - origin.uv0) * u + (top.uv0 - origin.uv0) * v;
                    var tint = point.color; tint.a = (byte)Mathf.RoundToInt(tint.a * fragment.Alpha); point.color = tint;
                    mesh.AddVert(point);
                }
                Vertex(x / 3f, y / 3f); Vertex(x / 3f, (y + 1) / 3f);
                Vertex((x + 1) / 3f, (y + 1) / 3f); Vertex((x + 1) / 3f, y / 3f);
                mesh.AddTriangle(n, n + 1, n + 2); mesh.AddTriangle(n + 2, n + 3, n);
            }
        }
        private static readonly Vector2[] HaloCircle = MakeCircle();
        private static Vector2[] MakeCircle()
        {
            var circle = new Vector2[40];
            for (int i = 0; i < circle.Length; i++)
            {
                float angle = -2 * Mathf.PI * i / circle.Length;
                circle[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            }
            return circle;
        }
        private void PopulateHalo(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            var tint = color;
            var core = Color.Lerp(tint, Color.white, .92f); core.a = tint.a;
            mesh.AddVert(rect.center, core, Vector2.zero);
            const int rings = 12;
            int sides = HaloCircle.Length;
            for (int ring = 1; ring <= rings; ring++)
            {
                float r = ring / (float)rings;
                var shade = Color.Lerp(core, tint, Mathf.SmoothStep(0, 1, r * 1.6f));
                float falloff = 1 - r * r;
                shade.a = tint.a * falloff * falloff * falloff;
                int first = mesh.currentVertCount;
                for (int i = 0; i < sides; i++)
                    mesh.AddVert(rect.center + Vector2.Scale(rect.size, HaloCircle[i]) * (.5f * r), shade, Vector2.zero);
                for (int i = 0; i < sides; i++)
                {
                    int a = first + i, b = first + (i + 1) % sides;
                    if (ring == 1) mesh.AddTriangle(0, a, b);
                    else { mesh.AddTriangle(a - sides, a, b); mesh.AddTriangle(a - sides, b, b - sides); }
                }
            }
        }
    }
}
