using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace Rotation.Battle
{
    /// <summary>Normal UI Image for blocks; phase-aligned Tiled mesh with miter joins for outline strokes.</summary>
    [AddComponentMenu("")]
    public sealed class RotationCellImage : Image
    {
        private RotationOutlineSlice[] stroke;
        private float strokeLength, strokeWidth, strokePitch, strokePhase;
        private int strokeStartTurn, strokeEndTurn;
        private float revealStart, revealEnd = 1;
        public void SetReveal(float start, float end)
        {
            if (revealStart == start && revealEnd == end) return;
            revealStart = start; revealEnd = end; SetVerticesDirty();
        }
        public void SetStroke(float length, float width, float pitch, float phase, int startTurn, int endTurn)
        {
            if (stroke != null && strokeLength == length && strokeWidth == width && strokePitch == pitch
                && strokePhase == phase && strokeStartTurn == startTurn && strokeEndTurn == endTurn) return;
            stroke = RotationOutlineGeometry.BuildSlices(length, width, pitch, phase, startTurn, endTurn);
            strokeLength = length; strokeWidth = width; strokePitch = pitch; strokePhase = phase;
            strokeStartTurn = startTurn; strokeEndTurn = endTurn; SetVerticesDirty();
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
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
    }
}
