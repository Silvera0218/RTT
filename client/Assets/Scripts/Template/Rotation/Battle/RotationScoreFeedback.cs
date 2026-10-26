using System;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    /// <summary>Session-owned, bounded presentation pools. Score has already been awarded by the model.</summary>
    [DisallowMultipleComponent]
    public sealed class RotationScoreFeedback : MonoBehaviour
    {
        private const int ParticleCapacity = 1024, DecorationCapacity = 64, WaveLimit = 6;
        private const float WaveInterval = .26f;
        [SerializeField] private RotationScoreParticleGraphic particleGraphic;
        [SerializeField] private RotationScorePopup popup;
        [SerializeField] private RectTransform overlay, hudBottom, inventoryRail;
        [SerializeField] private Slider progress;
        [SerializeField] private Image progressFill;
        private struct Wave
        {
            internal RotationScoreKind Kind;
            internal int Points, Count, Arrived, Credited;
            internal bool Hit;
        }
        private readonly Wave[] waves = new Wave[WaveLimit];
        private readonly RotationScoreParticle[] particles = new RotationScoreParticle[ParticleCapacity + DecorationCapacity];
        private readonly Vector3[] corners = new Vector3[4];
        private Vector2[] starts;
        private Color32[] cellColors;
        private int[] diamondIndices, colorIndices;
        private int sourceCount, diamondCount, colorCount, count, scoreCount, decorationCount, waveCount, launched, goal, beforeScore, afterScore;
        private float elapsed, unit, cellSize;
        private double credited;
        private uint random = 0x81734a21u;
        private bool fullPlayed, prepared, burst;
        public bool IsBusy { get; private set; }

        public void ValidateBindings()
        {
            if (particleGraphic == null || popup == null || overlay == null || hudBottom == null || inventoryRail == null
                || progress == null || progressFill == null || progress.fillRect != progressFill.rectTransform
                || particleGraphic.raycastTarget || !particleGraphic.transform.IsChildOf(overlay) || !popup.transform.IsChildOf(overlay))
                throw new InvalidOperationException("Score feedback requires its authored popup, particle mesh, HUD and shared inventory rail.");
            popup.ValidateBindings();
        }
        public void BeginSession(int score, int scoreGoal, int boardCapacity)
        {
            ValidateBindings();
            int capacity = checked(boardCapacity + 4);
            if (starts == null || starts.Length < capacity)
            { starts = new Vector2[capacity]; cellColors = new Color32[capacity]; diamondIndices = new int[capacity]; colorIndices = new int[capacity]; }
            if (!prepared) { particleGraphic.Prepare(particles); popup.Prewarm(); prepared = true; }
            ResetDisplay(score, scoreGoal);
        }
        public void ResetDisplay(int score, int scoreGoal)
        {
            Cancel(); goal = Mathf.Max(1, scoreGoal); fullPlayed = score >= goal;
            progress.minValue = 0; progress.maxValue = goal;
            progress.SetValueWithoutNotify(Mathf.Clamp(score, 0, goal));
        }
        public void BeginClear(RotationBattleEvent entry, BoardPresenter board, RotationBattlePresentation presentation)
        {
            if (entry.Points <= 0) return;
            Cancel();
            beforeScore = entry.ScoreBefore; afterScore = entry.ScoreAfter; credited = 0;
            progress.SetValueWithoutNotify(Mathf.Clamp(beforeScore, 0, goal));
            unit = Mathf.Max(.01f, overlay.rect.width / 480f);
            cellSize = board.CellWorldSize / Mathf.Max(.001f, overlay.lossyScale.x);
            sourceCount = Mathf.Min(starts.Length, entry.Cells.Length); diamondCount = colorCount = 0;
            int anchorIndex = 0, newest = -1;
            for (int i = 0; i < sourceCount; i++)
            {
                var cell = entry.Cells[i];
                starts[i] = overlay.InverseTransformPoint(board.CellWorldPosition(cell.x, cell.y));
                cellColors[i] = CellColor(cell.color);
                if (cell.diamondMultiplier > 1) diamondIndices[diamondCount++] = i;
                if (entry.IsColorBonusCell(i)) colorIndices[colorCount++] = i;
                if (!cell.mirror && cell.id > newest) { newest = cell.id; anchorIndex = i; }
            }
            for (int i = 0; i < WaveLimit; i++)
            {
                int amount = entry.ScoreBreakdown.Points((RotationScoreKind)i);
                if (amount > 0) waves[waveCount++] = new Wave { Kind = (RotationScoreKind)i, Points = amount };
            }
            burst = entry.Combo > 1;
            var anchor = sourceCount > 0 ? starts[anchorIndex] : Vector2.zero;
            popup.Show(entry, anchor, SafeBounds(), unit);
            SpawnSparks(anchor + Vector2.up * (45 * unit), WaveColor(RotationScoreKind.Base), 8, .62f, 76 * unit, 46 * unit);
            IsBusy = true;
            LaunchDueWaves();
        }
        private Rect SafeBounds()
        {
            var rect = overlay.rect;
            float minX = rect.xMin + 8 * unit, maxX = rect.xMax - 8 * unit;
            float minY = rect.yMin + 110 * unit, maxY = rect.yMax - 24 * unit;
            hudBottom.GetWorldCorners(corners);
            maxY = Mathf.Min(maxY, overlay.InverseTransformPoint(corners[0]).y - 12 * unit);
            BoundRail(inventoryRail, ref maxX, ref minY);
            return Rect.MinMaxRect(minX, minY, Mathf.Max(minX + 1, maxX), Mathf.Max(minY + 1, maxY));
        }
        private void BoundRail(RectTransform rail, ref float right, ref float bottom)
        {
            if (!rail.gameObject.activeInHierarchy) return;
            rail.GetWorldCorners(corners);
            Vector2 a = overlay.InverseTransformPoint(corners[0]), b = overlay.InverseTransformPoint(corners[2]);
            // Respect the authored rail geometry when keeping score feedback clear of inventory.
            if (b.x - a.x > b.y - a.y && (a.y + b.y) * .5f < overlay.rect.center.y)
                bottom = Mathf.Max(bottom, b.y + 8 * unit);
            else right = Mathf.Min(right, a.x - 8 * unit);
        }
        private Vector2 Target()
        {
            progressFill.rectTransform.GetWorldCorners(corners);
            float amount = Mathf.Clamp01(progress.normalizedValue);
            Vector3 a, b;
            if (progress.direction == Slider.Direction.BottomToTop || progress.direction == Slider.Direction.TopToBottom)
            { a = (corners[0] + corners[3]) * .5f; b = (corners[1] + corners[2]) * .5f; }
            else { a = (corners[0] + corners[1]) * .5f; b = (corners[2] + corners[3]) * .5f; }
            if (progressFill.type != Image.Type.Filled) amount = 1;
            bool reverse = progress.direction == Slider.Direction.RightToLeft || progress.direction == Slider.Direction.TopToBottom;
            return overlay.InverseTransformPoint(Vector3.Lerp(a, b, reverse ? 1 - amount : amount));
        }
        private void LaunchDueWaves()
        {
            while (launched < waveCount && elapsed >= launched * WaveInterval)
            {
                int index = launched++; ref var wave = ref waves[index];
                popup.Pulse(index, false);
                int sources = wave.Kind == RotationScoreKind.Diamond && diamondCount > 0 ? diamondCount
                    : wave.Kind == RotationScoreKind.Color && colorCount > 0 ? colorCount : sourceCount;
                int minimum = wave.Kind == RotationScoreKind.Base ? burst ? 108 : 84 : burst ? 92 : 72;
                int desired = Mathf.Min(220, Mathf.Max(minimum, sources * (burst ? 15 : 12)));
                for (int j = 0; j < desired && sources > 0 && scoreCount < ParticleCapacity && count < particles.Length; j++)
                {
                    int source = wave.Kind == RotationScoreKind.Diamond && diamondCount > 0 ? diamondIndices[j % diamondCount]
                        : wave.Kind == RotationScoreKind.Color && colorCount > 0 ? colorIndices[j % colorCount] : j % sourceCount;
                    if (wave.Kind == RotationScoreKind.Diamond && diamondCount < sourceCount && j >= Mathf.Max(diamondCount, (desired * 72 + 50) / 100))
                        source = j % sourceCount;
                    float angle = Random01() * Mathf.PI * 2, speed = (.75f + Random01() * 2.95f) * cellSize;
                    Color32 tint = wave.Kind == RotationScoreKind.Base || wave.Kind == RotationScoreKind.Color && j % 3 != 0
                        || wave.Kind == RotationScoreKind.Combo && j % 2 != 0 || wave.Kind != RotationScoreKind.Color && wave.Kind != RotationScoreKind.Combo && j % 4 == 0
                        ? cellColors[source] : WaveColor(wave.Kind);
                    particles[count++] = new RotationScoreParticle
                    {
                        Start = starts[source] + new Vector2(Random01() - .5f, Random01() - .5f) * (cellSize * .6f),
                        Velocity = new Vector2(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed + cellSize * .65f),
                        InitialSize = (.19f + Random01() * .17f) * cellSize,
                        Life = .92f + Random01() * .16f, Age = Mathf.Max(0, elapsed - index * WaveInterval), Wave = index, Color = tint
                    };
                    wave.Count++; scoreCount++;
                }
                // A missing/exhausted visual pool must never block the settlement or lose display credit.
                if (wave.Count == 0) CreditWave(index, true);
            }
        }
        public void Tick(float delta)
        {
            if (!prepared || delta < 0 || float.IsNaN(delta) || float.IsInfinity(delta)) return;
            unit = Mathf.Max(.01f, overlay.rect.width / 480f);
            popup.SetBounds(SafeBounds(), unit); popup.Tick(delta);
            particleGraphic.TickImpacts(delta);
            if (!IsBusy && count == 0) return;
            elapsed += delta;
            Vector2 target = Target();
            for (int i = count - 1; i >= 0; i--)
            {
                ref var p = ref particles[i]; p.Age += delta;
                if (p.Age >= p.Life)
                {
                    int wave = p.Wave;
                    if (wave >= 0) { scoreCount--; waves[wave].Arrived++; CreditWave(wave, waves[wave].Arrived == waves[wave].Count); }
                    else decorationCount--;
                    particles[i] = particles[--count]; continue;
                }
                float t = p.Age / p.Life;
                if (p.Wave < 0)
                { p.Position = p.Start + p.Velocity * t; p.Size = p.InitialSize * (1 - .8f * t); p.Color.a = (byte)(255 * (1 - t)); continue; }
                float scatter = Mathf.Min(p.Age, .19f), converge = Mathf.Max(0, (t - .19f) / .81f), q = converge * converge;
                Vector2 origin = p.Start + p.Velocity * scatter;
                Vector2 control = new Vector2(origin.x + (target.x - origin.x) * .25f + (p.Velocity.x < 0 ? -22 : 22) * unit,
                    Mathf.Max(origin.y, target.y) + 35 * unit);
                p.Position = (1 - q) * (1 - q) * origin + 2 * (1 - q) * q * control + q * q * target;
                p.Size = p.InitialSize * (1 - converge * .35f);
                p.Color.a = (byte)(255 * Mathf.Min(1, t * 12 + .25f) * (1 - Mathf.Max(0, converge - .88f) / .12f));
            }
            if (IsBusy) { LaunchDueWaves(); DisplayCredit(); }
            bool complete = launched == waveCount;
            for (int i = 0; i < waveCount; i++) if (waves[i].Credited != waves[i].Points) complete = false;
            if (IsBusy && complete)
            {
                progress.SetValueWithoutNotify(Mathf.Clamp(afterScore, 0, goal));
                if (!fullPlayed && afterScore >= goal) { fullPlayed = true; RotationAudioService.Play(RotationSound.Full); }
                IsBusy = false;
            }
            particleGraphic.SetCount(count);
        }
        private void CreditWave(int index, bool finished)
        {
            ref var wave = ref waves[index];
            int next = finished ? wave.Points : (int)((long)wave.Points * wave.Arrived / Mathf.Max(1, wave.Count));
            credited += next - wave.Credited; wave.Credited = next;
            if (wave.Hit) return;
            DisplayCredit();
            wave.Hit = true; popup.Pulse(index, true);
            var color = WaveColor(wave.Kind); Vector2 target = Target();
            particleGraphic.Hit(index, target, color, unit);
            SpawnSparks(target, color, 8, .38f, 30 * unit, 24 * unit);
            RotationAudioService.Play(RotationSound.Absorb);
            if (index == 0) RotationAudioService.Play(RotationSound.Score);
        }
        private void DisplayCredit() => progress.SetValueWithoutNotify((float)Math.Min(goal, beforeScore + credited));
        private void SpawnSparks(Vector2 position, Color32 color, int amount, float life, float x, float y)
        {
            for (int i = 0; i < amount && decorationCount < DecorationCapacity && count < particles.Length; i++)
            {
                float angle = i * Mathf.PI * 2 / amount;
                particles[count++] = new RotationScoreParticle { Start = position, Position = position,
                    Velocity = new Vector2(Mathf.Cos(angle) * x, Mathf.Sin(angle) * y), InitialSize = 6 * unit,
                    Size = 6 * unit, Color = color, Life = life, Wave = -1 };
                decorationCount++;
            }
        }
        private float Random01() { random ^= random << 13; random ^= random >> 17; random ^= random << 5; return (random >> 8) * (1f / 16777216f); }
        private static Color32 WaveColor(RotationScoreKind kind)
        {
            switch (kind)
            {
                case RotationScoreKind.Color: return new Color32(196, 255, 23, 255);
                case RotationScoreKind.Diamond: return new Color32(100, 242, 255, 255);
                case RotationScoreKind.Heavy: return new Color32(158, 216, 255, 255);
                case RotationScoreKind.Blast: return new Color32(255, 155, 72, 255);
                case RotationScoreKind.Combo: return new Color32(255, 220, 74, 255);
                default: return new Color32(102, 220, 255, 255);
            }
        }
        internal static Color32 CellColor(string id)
        {
            switch (id)
            {
                case "I": return new Color32(56, 229, 255, 255);
                case "T": return new Color32(172, 74, 255, 255);
                case "L": return new Color32(255, 174, 50, 255);
                case "J": return new Color32(65, 110, 255, 255);
                case "S": return new Color32(139, 255, 57, 255);
                case "Z": return new Color32(255, 70, 159, 255);
                default: return new Color32(255, 220, 54, 255);
            }
        }
        public void Cancel()
        {
            if (IsBusy && progress != null) progress.SetValueWithoutNotify(Mathf.Clamp(afterScore, 0, goal));
            count = scoreCount = decorationCount = sourceCount = diamondCount = colorCount = waveCount = launched = 0;
            elapsed = 0; credited = 0; IsBusy = false;
            particleGraphic?.Clear(); popup?.Hide();
        }
        private void OnDisable() => Cancel();
    }
}
