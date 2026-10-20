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
            foreach (var slice in stroke)
            {
                int first = mesh.currentVertCount;
                void Vertex(float x, float y, float u)
                {
                    mesh.AddVert(new Vector3(rect.xMin + x, rect.center.y + y), color,
                        new Vector2(Mathf.Lerp(uv.x, uv.z, u), Mathf.Lerp(uv.y, uv.w, y / rect.height + .5f)));
                }
                Vertex(slice.X0, slice.Bottom0, slice.U0); Vertex(slice.X0, slice.Top0, slice.U0);
                Vertex(slice.X1, slice.Top1, slice.U1); Vertex(slice.X1, slice.Bottom1, slice.U1);
                mesh.AddTriangle(first, first + 1, first + 2); mesh.AddTriangle(first + 2, first + 3, first);
            }
        }
    }
}
