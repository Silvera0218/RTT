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
        private readonly Vector2[] impacts = new Vector2[6];
        private readonly float[] impactAges = new float[6];
        private readonly Color32[] impactColors = new Color32[6];
        private readonly float[] impactUnits = new float[6];
        internal void Prepare(RotationScoreParticle[] buffer)
        {
            particles = buffer; prewarming = true;
            // Grow Unity's reusable VertexHelper/mesh buffers during loading, at the maximum mesh size.
            UpdateGeometry(); prewarming = false; Clear();
        }
        internal void SetCount(int value) { count = value; SetVerticesDirty(); }
        internal void Hit(int wave, Vector2 position, Color32 color, float unit)
        { impacts[wave] = position; impactColors[wave] = color; impactUnits[wave] = unit; impactAges[wave] = .001f; }
        internal void TickImpacts(float delta)
        {
            bool dirty = false;
            for (int i = 0; i < 6; i++) if (impactAges[i] > 0)
            { impactAges[i] += delta; if (impactAges[i] >= .36f) impactAges[i] = 0; dirty = true; }
            if (dirty) SetVerticesDirty();
        }
        internal void Clear()
        { count = 0; for (int i = 0; i < 6; i++) impactAges[i] = 0; SetVerticesDirty(); }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            int n = prewarming ? 1088 : count;
            for (int i = 0; i < n; i++)
            {
                var p = !prewarming && particles != null ? particles[i] : default;
                float r = p.Size * .5f;
                if (p.Angle == 0)
                    Quad(mesh, p.Position + new Vector2(-r, -r), p.Position + new Vector2(-r, r),
                        p.Position + new Vector2(r, r), p.Position + new Vector2(r, -r), p.Color);
                else
                {
                    float a = p.Angle * Mathf.Deg2Rad;
                    var u = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                    var v = new Vector2(-u.y, u.x);
                    Quad(mesh, p.Position-u-v, p.Position-u+v, p.Position+u+v, p.Position+u-v, p.Color);
                }
            }
            for (int i = 0; i < 6; i++)
            {
                if (!prewarming && impactAges[i] <= 0) continue;
                float t = impactAges[i] / .36f;
                float r = Mathf.Lerp(5, 34, 1 - (1 - t) * (1 - t)) * impactUnits[i];
                float thickness = 1.5f * impactUnits[i];
                var c = impactColors[i]; c.a = (byte)(255 * (1 - t));
                for (int j = 0; j < 16; j++)
                {
                    float a = j * Mathf.PI / 8, b = (j + 1) * Mathf.PI / 8;
                    Vector2 u = new Vector2(Mathf.Cos(a), Mathf.Sin(a)), v = new Vector2(Mathf.Cos(b), Mathf.Sin(b));
                    Quad(mesh, impacts[i] + u * (r - thickness), impacts[i] + u * (r + thickness),
                        impacts[i] + v * (r + thickness), impacts[i] + v * (r - thickness), c);
                }
            }
        }
        private static void Quad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 color)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(a, color, Vector2.zero); mesh.AddVert(b, color, Vector2.zero);
            mesh.AddVert(c, color, Vector2.zero); mesh.AddVert(d, color, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2); mesh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
