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
        private static Material softHaloMaterial;
        private Material materialBeforeHalo;
        private SpawnFragment[] fragments;
        private int fragmentStart;
        // Load once before scenes, including when pool templates are inactive during prewarm.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void PrepareHalo()
        {
            if (softHaloMaterial == null)
                softHaloMaterial = Resources.Load<Material>("UI/RotationSoftHalo");
        }
        public override Texture mainTexture => halo && softHaloMaterial != null
            ? softHaloMaterial.mainTexture : base.mainTexture;
        internal void SetFragments(SpawnFragment[] values, int start = 0)
        {
            if (fragments == null && values == null) return;
            fragments = values; fragmentStart = start; SetVerticesDirty();
        }
        internal void SetHalo(bool value)
        {
            if (halo == value) return;
            if (value)
            {
                PrepareHalo();
                if (softHaloMaterial == null || softHaloMaterial.mainTexture == null)
                    throw new System.InvalidOperationException("Rotation soft halo material or texture is missing.");
                materialBeforeHalo = material;
                material = softHaloMaterial;
            }
            else
            {
                // The pool may already have assigned the next cell's material.
                if (material == softHaloMaterial) material = materialBeforeHalo;
                materialBeforeHalo = null;
            }
            halo = value; SetVerticesDirty();
            SetMaterialDirty();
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
        private void PopulateHalo(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            // RGB encodes centre whitening; alpha encodes the original radial falloff.
            // Stretch the quad to preserve the existing elliptical glow and pulse bounds.
            mesh.AddVert(new Vector3(rect.xMin, rect.yMin), color, new Vector2(0, 0));
            mesh.AddVert(new Vector3(rect.xMin, rect.yMax), color, new Vector2(0, 1));
            mesh.AddVert(new Vector3(rect.xMax, rect.yMax), color, new Vector2(1, 1));
            mesh.AddVert(new Vector3(rect.xMax, rect.yMin), color, new Vector2(1, 0));
            mesh.AddTriangle(0, 1, 2); mesh.AddTriangle(2, 3, 0);
        }
    }
}
