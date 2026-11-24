using System;
using System.Collections.Generic;
using Rotation.Levels;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    internal struct RotationPhaseBubbleItem
    {
        public float X;
        public float Y;
        public float HueKind; // 0 = cyan laser/ice, 1 = amber crate/block, 2 = cross laser, 3 = coral mine
        public float Seed;
    }

    /// <summary>Single-quad 2D SDF metaball &amp; pop-ring overlay for phase brick emergence.</summary>
    [AddComponentMenu("")]
    internal sealed class RotationPhaseBubbleGraphic : MaskableGraphic
    {
        public const int MaxBubbles = 16;
        private static readonly int BoardOriginPitchId = Shader.PropertyToID("_BoardOriginPitch");
        private static readonly int BubbleCountId = Shader.PropertyToID("_BubbleCount");
        private static readonly int BubblesId = Shader.PropertyToID("_Bubbles");
        private static readonly int BubbleSatsId = Shader.PropertyToID("_BubbleSats");
        private static readonly int BubbleStyleId = Shader.PropertyToID("_BubbleStyle");

        private static Material sharedSource;
        private Material runtimeMaterial;
        private readonly Vector4[] bubbles = new Vector4[MaxBubbles];
        private readonly Vector4[] sats = new Vector4[MaxBubbles];
        private readonly Vector4[] styles = new Vector4[MaxBubbles];
        private Vector2 quadMin, quadMax;
        private bool active;

        private void EnsureMaterial()
        {
            if (runtimeMaterial != null) return;
            if (sharedSource == null)
                sharedSource = Resources.Load<Material>("UI/RotationPhaseBubble");
            if (sharedSource != null)
            {
                runtimeMaterial = new Material(sharedSource) { hideFlags = HideFlags.HideAndDontSave };
                material = runtimeMaterial;
            }
        }

        public static void EvaluateBrickPop(int order, float progress, out float yOffset, out float scale, out Vector2 squash, out float alpha)
        {
            float delay = Mathf.Min(.24f, order * .042f);
            float localT = Mathf.Clamp01((progress - delay) / Mathf.Max(.2f, 1f - delay));
            if (localT <= .12f)
            {
                yOffset = -.22f;
                scale = 0f;
                squash = Vector2.one;
                alpha = 0f;
                return;
            }
            alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((localT - .12f) / .24f));
            float riseT = Mathf.Clamp01((localT - .12f) / .42f);
            yOffset = -.22f * (1f - Mathf.SmoothStep(0f, 1f, riseT));
            if (localT < .52f)
            {
                float swell = Mathf.Clamp01((localT - .12f) / .40f);
                scale = Mathf.SmoothStep(0f, 1.15f, swell);
                float stretch = .11f * Mathf.Sin(swell * Mathf.PI);
                squash = new Vector2(1f - stretch * .65f, 1f + stretch);
            }
            else
            {
                float settle = Mathf.Clamp01((localT - .52f) / .48f);
                float damp = Mathf.Exp(-5.5f * settle);
                scale = 1f + .15f * damp * Mathf.Cos(settle * Mathf.PI * 2.2f);
                float wobble = .10f * damp * Mathf.Sin(settle * Mathf.PI * 3.0f);
                squash = new Vector2(1f + wobble, 1f - wobble);
            }
        }

        public void Clear()
        {
            if (!active) return;
            active = false;
            ApplyUniforms(Vector2.zero, 1f, 0f, 0);
            SetVerticesDirty();
        }

        public void Render(IReadOnlyList<RotationPhaseBubbleItem> items, Vector2 origin, float pitch, float progress)
        {
            if (items == null || items.Count == 0 || progress <= 0f || progress >= 1f || pitch <= 1f)
            {
                Clear();
                return;
            }
            EnsureMaterial();
            if (runtimeMaterial == null) return;

            int count = Mathf.Min(MaxBubbles, items.Count);
            float minX = float.PositiveInfinity, minY = float.PositiveInfinity;
            float maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
            int liveCount = 0;

            for (int i = 0; i < count; i++)
            {
                var item = items[i];
                float delay = Mathf.Min(.24f, i * .042f);
                float localT = Mathf.Clamp01((progress - delay) / Mathf.Max(.2f, 1f - delay));
                if (localT <= .001f) continue;

                float buoyancy = -.30f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(localT / .52f)));
                float gx = item.X;
                float gy = item.Y + buoyancy;

                float halfSize = 0f;
                float roundness = 0f;
                float satRadius = 0f;
                float bubbleOpacity = 0f;

                if (localT < .74f)
                {
                    if (localT < .38f)
                        halfSize = Mathf.SmoothStep(.06f, .60f, localT / .38f);
                    else
                        halfSize = Mathf.Lerp(.60f, .46f, Mathf.Clamp01((localT - .38f) / .36f));

                    float boxMorph = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((localT - .26f) / .34f));
                    roundness = Mathf.Lerp(halfSize, halfSize * .22f, boxMorph);
                    bubbleOpacity = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(localT / .12f))
                        * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((localT - .46f) / .26f)));
                    satRadius = halfSize * .36f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((localT - .06f) / .48f)));
                }

                float angle1 = item.Seed * 6.2831853f + localT * 2.4f;
                float angle2 = angle1 + 2.35f - localT * 1.6f;
                float satDist1 = (.62f - .44f * Mathf.Clamp01(localT / .50f));
                float satDist2 = (.52f - .36f * Mathf.Clamp01(localT / .52f));
                Vector2 sat1 = new Vector2(Mathf.Cos(angle1) * satDist1 * .65f, -Mathf.Abs(Mathf.Sin(angle1)) * satDist1 - .08f);
                Vector2 sat2 = new Vector2(Mathf.Cos(angle2) * satDist2 * .75f, Mathf.Sin(angle2) * satDist2 * .55f + .10f);

                float popT = Mathf.Clamp01((localT - .48f) / .46f);
                float popRing = popT > 0f && popT < 1f ? Mathf.Lerp(.44f, 1.16f, 1f - (1f - popT) * (1f - popT)) : 0f;

                if (bubbleOpacity <= .005f && popRing <= .005f) continue;

                bubbles[liveCount] = new Vector4(gx, gy, halfSize, roundness);
                sats[liveCount] = new Vector4(sat1.x, sat1.y, sat2.x, sat2.y);
                styles[liveCount] = new Vector4(satRadius, popRing, bubbleOpacity, item.HueKind);
                liveCount++;

                minX = Mathf.Min(minX, gx - 1.65f);
                maxX = Mathf.Max(maxX, gx + 1.65f);
                minY = Mathf.Min(minY, gy - 1.65f);
                maxY = Mathf.Max(maxY, gy + 1.65f);
            }

            if (liveCount == 0)
            {
                Clear();
                return;
            }

            for (int i = liveCount; i < MaxBubbles; i++)
            {
                bubbles[i] = Vector4.zero;
                sats[i] = Vector4.zero;
                styles[i] = Vector4.zero;
            }

            quadMin = origin + new Vector2(minX, minY) * pitch;
            quadMax = origin + new Vector2(maxX, maxY) * pitch;
            active = true;

            float globalAlpha = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((progress - .90f) / .10f));
            ApplyUniforms(origin, pitch, globalAlpha, liveCount);
            SetVerticesDirty();
        }

        private void ApplyUniforms(Vector2 origin, float pitch, float globalAlpha, int count)
        {
            void Write(Material mat)
            {
                if (mat == null) return;
                mat.SetVector(BoardOriginPitchId, new Vector4(origin.x, origin.y, pitch, globalAlpha));
                mat.SetInt(BubbleCountId, count);
                mat.SetVectorArray(BubblesId, bubbles);
                mat.SetVectorArray(BubbleSatsId, sats);
                mat.SetVectorArray(BubbleStyleId, styles);
            }
            Write(runtimeMaterial);
            var rendered = materialForRendering;
            if (rendered != null && !ReferenceEquals(rendered, runtimeMaterial))
                Write(rendered);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (!active) return;
            var col = (Color32)color;
            vh.AddVert(new Vector3(quadMin.x, quadMin.y, 0f), col, new Vector2(0f, 0f));
            vh.AddVert(new Vector3(quadMin.x, quadMax.y, 0f), col, new Vector2(0f, 1f));
            vh.AddVert(new Vector3(quadMax.x, quadMax.y, 0f), col, new Vector2(1f, 1f));
            vh.AddVert(new Vector3(quadMax.x, quadMin.y, 0f), col, new Vector2(1f, 0f));
            vh.AddTriangle(0, 1, 2);
            vh.AddTriangle(2, 3, 0);
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (runtimeMaterial != null)
            {
                if (Application.isPlaying) Destroy(runtimeMaterial);
                else DestroyImmediate(runtimeMaterial);
                runtimeMaterial = null;
            }
        }
    }
}
