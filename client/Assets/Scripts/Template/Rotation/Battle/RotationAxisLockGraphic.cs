using System;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    /// <summary>
    /// Pure graphical, physicalized torque-lock indicator around the board shaft center:
    /// segmented metallic notch ring (remaining bright gold arcs vs. spent recessed slots),
    /// notch-break sparks, last-step pulse tremor, and unlock shockwave burst. Zero per-frame GC.
    /// </summary>
    [AddComponentMenu("")]
    internal sealed class RotationAxisLockGraphic : MaskableGraphic
    {
        private const int MaxSparks = 20;
        private const int MaxArcSubdivisions = 14;
        private const float StepShakeSeconds = 0.24f;
        private const float UnlockSeconds = 0.44f;

        private struct Spark
        {
            public bool Active;
            public float X, Y, Vx, Vy, Size, Age, Life, Angle;
            public Color Color;
        }

        private readonly Spark[] sparks = new Spark[MaxSparks];
        private Vector2 center;
        private float cellSize;
        private bool activeLocked;
        private bool hollowCenter;
        private int totalDrops;
        private int remainingDrops;

        private float animTime;
        private float stepShakeAge = StepShakeSeconds;
        private int flashSpentIndex = -1;
        private float unlockAge = UnlockSeconds;
        private bool hasUnlockVisual;
        private bool hasActiveSparks;
        private bool meshDirty;

        public bool IsAnimating => (activeLocked && remainingDrops == 1)
            || stepShakeAge < StepShakeSeconds
            || hasUnlockVisual
            || hasActiveSparks;

        public float UnlockProgress => hasUnlockVisual ? Mathf.Clamp01(unlockAge / UnlockSeconds) : 1f;
        public bool IsUnlockFlying => hasUnlockVisual;

        public void SyncState(Vector2 origin, float pitch, bool locked, bool hollow, int total, int remaining,
            bool triggerStepBreak, int brokenSegmentIndex, bool triggerUnlock)
        {
            bool changed = (center - origin).sqrMagnitude > 0.01f
                || Mathf.Abs(cellSize - pitch) > 0.01f
                || activeLocked != locked
                || hollowCenter != hollow
                || totalDrops != total
                || remainingDrops != remaining;

            center = origin;
            cellSize = pitch;
            activeLocked = locked;
            hollowCenter = hollow;
            totalDrops = Mathf.Max(0, total);
            remainingDrops = Mathf.Max(0, remaining);

            if (triggerStepBreak)
            {
                stepShakeAge = 0f;
                flashSpentIndex = brokenSegmentIndex;
                SpawnSegmentSparks(brokenSegmentIndex, Mathf.Max(1, totalDrops));
                changed = true;
            }

            if (triggerUnlock)
            {
                unlockAge = 0f;
                hasUnlockVisual = true;
                SpawnUnlockBurst();
                changed = true;
            }

            if (changed)
            {
                meshDirty = true;
                SetVerticesDirty();
            }
        }

        public bool Tick(float delta)
        {
            if (delta <= 0f) return false;
            float dt = Mathf.Min(delta, 0.05f);
            bool dirty = false;

            if (activeLocked && remainingDrops == 1)
            {
                animTime += dt;
                dirty = true;
            }

            if (stepShakeAge < StepShakeSeconds)
            {
                stepShakeAge = Mathf.Min(StepShakeSeconds, stepShakeAge + dt);
                if (stepShakeAge >= StepShakeSeconds) flashSpentIndex = -1;
                dirty = true;
            }

            if (hasUnlockVisual)
            {
                unlockAge = Mathf.Min(UnlockSeconds, unlockAge + dt);
                if (unlockAge >= UnlockSeconds) hasUnlockVisual = false;
                dirty = true;
            }

            if (hasActiveSparks)
            {
                bool any = false;
                float gravity = cellSize * 4.8f;
                for (int i = 0; i < MaxSparks; i++)
                {
                    if (!sparks[i].Active) continue;
                    sparks[i].Age += dt;
                    if (sparks[i].Age >= sparks[i].Life)
                    {
                        sparks[i].Active = false;
                        continue;
                    }
                    sparks[i].X += sparks[i].Vx * dt;
                    sparks[i].Y += sparks[i].Vy * dt;
                    sparks[i].Vy -= gravity * dt;
                    sparks[i].Angle += 320f * dt;
                    any = true;
                }
                hasActiveSparks = any;
                dirty = true;
            }

            if (dirty || meshDirty)
            {
                meshDirty = false;
                SetVerticesDirty();
                return true;
            }
            return false;
        }

        public void EvaluateLockImageTransform(out Vector2 position, out float size, out float angleDeg, out float alpha)
        {
            float baseScale = hollowCenter ? 0.60f : (totalDrops > 0 ? 0.66f : 0.84f);
            size = cellSize * baseScale;
            position = center;
            angleDeg = 0f;
            alpha = 1f;

            if (hasUnlockVisual)
            {
                float p = Mathf.Clamp01(unlockAge / UnlockSeconds);
                float easeOut = 1f - (1f - p) * (1f - p) * (1f - p);
                float arcY = Mathf.Sin(p * Mathf.PI) * cellSize * 0.62f + easeOut * cellSize * 0.24f;
                float driftX = easeOut * cellSize * 0.34f;
                position = center + new Vector2(driftX, arcY);
                size *= 1f + easeOut * 0.22f;
                angleDeg = -46f * easeOut;
                alpha = 1f - Mathf.SmoothStep(0.32f, 1f, p);
                return;
            }

            if (!activeLocked)
            {
                alpha = 0f;
                return;
            }

            // Crisp mechanical rattle & spring bounce when a step notch breaks
            if (stepShakeAge < StepShakeSeconds)
            {
                float t = stepShakeAge / StepShakeSeconds;
                float decay = (1f - t) * (1f - t);
                angleDeg += Mathf.Sin(t * Mathf.PI * 5f) * 12f * decay;
                position.x += Mathf.Sin(t * Mathf.PI * 5f) * cellSize * 0.045f * decay;
                float pop = t < 0.3f
                    ? Mathf.Lerp(1f, 0.88f, t / 0.3f)
                    : Mathf.Lerp(0.88f, 1f, (t - 0.3f) / 0.7f) + Mathf.Sin((t - 0.3f) * Mathf.PI) * 0.11f;
                size *= pop;
            }

            // Final-step imminent-unlock anticipation tremor (remaining == 1)
            if (remainingDrops == 1)
            {
                float pulse = Mathf.Sin(animTime * Mathf.PI * 2f * 2.1f);
                float jitter = Mathf.Sin(animTime * Mathf.PI * 2f * 7.5f);
                angleDeg += jitter * 4.2f;
                size *= 1f + (pulse * 0.5f + 0.5f) * 0.065f;
            }
        }

        public void Clear()
        {
            activeLocked = false;
            hollowCenter = false;
            totalDrops = remainingDrops = 0;
            stepShakeAge = StepShakeSeconds;
            flashSpentIndex = -1;
            unlockAge = UnlockSeconds;
            hasUnlockVisual = false;
            hasActiveSparks = false;
            for (int i = 0; i < MaxSparks; i++) sparks[i].Active = false;
            meshDirty = false;
            SetVerticesDirty();
        }

        private void SpawnSegmentSparks(int segIndex, int total)
        {
            if (cellSize <= 1f || total <= 0) return;
            float ringRadius = cellSize * (hollowCenter ? 0.40f : 0.445f);
            float stepDeg = 360f / total;
            float midDeg = 90f - (segIndex + 0.5f) * stepDeg;
            float midRad = midDeg * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Cos(midRad), Mathf.Sin(midRad));
            Vector2 origin = center + dir * ringRadius;

            for (int k = 0; k < 7; k++)
            {
                int slot = FindSparkSlot();
                float spread = (k - 3f) * 0.30f;
                float a = midRad + spread;
                float speed = cellSize * (1.8f + (k % 3) * 0.75f);
                sparks[slot] = new Spark
                {
                    Active = true,
                    X = origin.x + Mathf.Cos(a) * cellSize * 0.04f,
                    Y = origin.y + Mathf.Sin(a) * cellSize * 0.04f,
                    Vx = Mathf.Cos(a) * speed,
                    Vy = Mathf.Sin(a) * speed + cellSize * 0.85f,
                    Size = cellSize * (0.09f + (k % 2) * 0.04f),
                    Age = 0f,
                    Life = 0.28f + (k % 3) * 0.06f,
                    Angle = k * 37f,
                    Color = (k % 2 == 0) ? new Color(1f, 0.94f, 0.62f, 1f) : new Color(1f, 0.68f, 0.20f, 1f)
                };
            }
            hasActiveSparks = true;
        }

        private void SpawnUnlockBurst()
        {
            if (cellSize <= 1f) return;
            for (int k = 0; k < 14; k++)
            {
                int slot = FindSparkSlot();
                float a = (k / 14f) * Mathf.PI * 2f + 0.22f;
                float speed = cellSize * (2.3f + (k % 3) * 0.85f);
                sparks[slot] = new Spark
                {
                    Active = true,
                    X = center.x + Mathf.Cos(a) * cellSize * 0.22f,
                    Y = center.y + Mathf.Sin(a) * cellSize * 0.22f,
                    Vx = Mathf.Cos(a) * speed,
                    Vy = Mathf.Sin(a) * speed + cellSize * 0.9f,
                    Size = cellSize * (0.10f + (k % 3) * 0.03f),
                    Age = 0f,
                    Life = 0.34f + (k % 3) * 0.07f,
                    Angle = k * 29f,
                    Color = (k % 3 == 0) ? new Color(1f, 0.98f, 0.80f, 1f)
                        : (k % 3 == 1) ? new Color(1f, 0.80f, 0.28f, 1f)
                        : new Color(0.92f, 0.96f, 1f, 1f)
                };
            }
            hasActiveSparks = true;
        }

        private int FindSparkSlot()
        {
            for (int i = 0; i < MaxSparks; i++)
                if (!sparks[i].Active) return i;
            int oldest = 0;
            for (int i = 1; i < MaxSparks; i++)
                if (sparks[i].Age > sparks[oldest].Age) oldest = i;
            return oldest;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (cellSize <= 1f) return;

            // 1. Segmented physical notch ring around the padlock (counted locks only)
            if (activeLocked && totalDrops > 0 && remainingDrops > 0)
            {
                float outerR = cellSize * (hollowCenter ? 0.44f : 0.495f);
                float innerR = cellSize * (hollowCenter ? 0.33f : 0.375f);
                float trackPad = Mathf.Max(1.8f, cellSize * 0.026f);

                // High-contrast recessed dark iron bezel ring (keeps segments sharp against any neighbor block color)
                AddRingArc(vh, center, innerR - trackPad, outerR + trackPad, 0f, 360f, 36,
                    new Color(0.10f, 0.12f, 0.19f, 0.92f));

                int count = Mathf.Min(totalDrops, 12);
                float stepDeg = 360f / count;
                float gapDeg = Mathf.Clamp(stepDeg * 0.22f, 10f, 20f);
                float arcSpan = Mathf.Max(8f, stepDeg - gapDeg);
                float finalPulse = remainingDrops == 1 ? (Mathf.Sin(animTime * Mathf.PI * 2f * 2.1f) * 0.5f + 0.5f) : 0f;

                for (int i = 0; i < count; i++)
                {
                    float startDeg = 90f - i * stepDeg - gapDeg * 0.5f;
                    float endDeg = startDeg - arcSpan;
                    int segs = Mathf.Clamp(Mathf.CeilToInt(arcSpan / 9f), 3, MaxArcSubdivisions);

                    if (i < remainingDrops)
                    {
                        float boostR = remainingDrops == 1 ? cellSize * 0.018f * finalPulse : 0f;
                        Color bodyCol = remainingDrops == 1
                            ? Color.Lerp(new Color(1f, 0.78f, 0.22f, 1f), new Color(1f, 0.98f, 0.78f, 1f), finalPulse)
                            : new Color(1f, 0.80f, 0.24f, 1f);
                        AddRingArc(vh, center, innerR, outerR + boostR, startDeg, endDeg, segs, bodyCol);
                        // Bright specular ridge along inner-mid bevel of each active lock notch
                        float ridgeIn = Mathf.Lerp(innerR, outerR + boostR, 0.42f);
                        float ridgeOut = Mathf.Lerp(innerR, outerR + boostR, 0.78f);
                        AddRingArc(vh, center, ridgeIn, ridgeOut, startDeg - 1.5f, endDeg + 1.5f, segs,
                            new Color(1f, 0.98f, 0.84f, remainingDrops == 1 ? 0.90f : 0.72f));
                    }
                    else
                    {
                        // Spent notch: recessed dark socket; briefly flashes warm white right when broken
                        Color spentCol = new Color(0.24f, 0.28f, 0.37f, 0.78f);
                        if (i == flashSpentIndex && stepShakeAge < StepShakeSeconds)
                        {
                            float k = 1f - stepShakeAge / StepShakeSeconds;
                            spentCol = Color.Lerp(spentCol, new Color(1f, 0.96f, 0.78f, 1f), k * k);
                        }
                        AddRingArc(vh, center, innerR + 0.8f, outerR - 0.8f, startDeg, endDeg, segs, spentCol);
                    }
                }
            }

            // 2. Unlock shockwave ring expanding from shaft center when lock breaks
            if (hasUnlockVisual)
            {
                float p = Mathf.Clamp01(unlockAge / UnlockSeconds);
                float ease = 1f - (1f - p) * (1f - p) * (1f - p);
                float ringR = Mathf.Lerp(cellSize * 0.36f, cellSize * 1.48f, ease);
                float thick = Mathf.Lerp(cellSize * 0.14f, cellSize * 0.02f, p);
                float alpha = (1f - p) * (1f - p) * 0.92f;
                if (alpha > 0.01f)
                {
                    AddRingArc(vh, center, Mathf.Max(1f, ringR - thick), ringR, 0f, 360f, 32,
                        new Color(1f, 0.93f, 0.58f, alpha));
                }
            }

            // 3. Notch-break & unlock metallic spark motes
            if (hasActiveSparks)
            {
                for (int i = 0; i < MaxSparks; i++)
                {
                    if (!sparks[i].Active) continue;
                    ref Spark s = ref sparks[i];
                    float u = Mathf.Clamp01(s.Age / s.Life);
                    float a = 1f - u * u;
                    float sz = s.Size * (1f - u * 0.45f);
                    Color c = s.Color;
                    c.a *= a;
                    AddDiamond(vh, new Vector2(s.X, s.Y), sz, s.Angle, c);
                }
            }
        }

        private static void AddRingArc(VertexHelper vh, Vector2 origin, float innerRadius, float outerRadius,
            float startDeg, float endDeg, int segments, Color color)
        {
            if (segments < 1 || outerRadius <= innerRadius) return;
            Color32 c32 = color;
            int baseVert = vh.currentVertCount;
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                float rad = Mathf.Lerp(startDeg, endDeg, t) * Mathf.Deg2Rad;
                float cos = Mathf.Cos(rad), sin = Mathf.Sin(rad);
                vh.AddVert(new Vector3(origin.x + cos * innerRadius, origin.y + sin * innerRadius), c32, Vector2.zero);
                vh.AddVert(new Vector3(origin.x + cos * outerRadius, origin.y + sin * outerRadius), c32, Vector2.one);
            }
            for (int i = 0; i < segments; i++)
            {
                int idx = baseVert + i * 2;
                vh.AddTriangle(idx, idx + 1, idx + 3);
                vh.AddTriangle(idx, idx + 3, idx + 2);
            }
        }

        private static void AddDiamond(VertexHelper vh, Vector2 pos, float halfSize, float angleDeg, Color color)
        {
            if (halfSize <= 0.25f) return;
            Color32 c32 = color;
            float rad = angleDeg * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad), sin = Mathf.Sin(rad);
            int i = vh.currentVertCount;
            Vector2 rx = new Vector2(cos * halfSize, sin * halfSize);
            Vector2 ry = new Vector2(-sin * halfSize, cos * halfSize);
            vh.AddVert(pos - rx - ry, c32, Vector2.zero);
            vh.AddVert(pos - rx + ry, c32, Vector2.up);
            vh.AddVert(pos + rx + ry, c32, Vector2.one);
            vh.AddVert(pos + rx - ry, c32, Vector2.right);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i, i + 2, i + 3);
        }
    }
}
