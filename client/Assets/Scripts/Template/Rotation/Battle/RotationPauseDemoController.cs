using System;
using System.Collections.Generic;
using Rotation.Levels;

namespace Rotation.Battle
{
    /// <summary>One presenter/pool per pause session; clips are built lazily, reused, and bounded by catalog IDs.</summary>
    public sealed class RotationPauseDemoController : IDisposable
    {
        private const float PlaybackSpeed = .5f;
        private readonly BoardPresenter board;
        private readonly RotationLevelDocument levels;
        private readonly RotationBattleRules rules;
        private readonly RotationItemCatalog items;
        private readonly RotationBattlePresentation presentation;
        private readonly int stage;
        private readonly Dictionary<string, RotationPauseDemoClip> clips = new Dictionary<string, RotationPauseDemoClip>();
        private readonly RotationTurnMotion turn;
        private readonly RotationBattleVisualFrame visual = new RotationBattleVisualFrame();
        private RotationPauseDemoClip clip;
        private int index;
        private float elapsed;
        private bool dirty;
        public string Caption { get; private set; }
        public RotationPauseDemoController(BoardPresenter board, RotationLevelDocument levels, RotationBattleRules rules,
            RotationItemCatalog items, RotationBattlePresentation presentation, int stage)
        {
            this.board = board; this.levels = levels; this.rules = rules; this.items = items;
            this.presentation = presentation; this.stage = stage; turn = new RotationTurnMotion(presentation.Motion);
        }
        public void Select(RotationPauseEntry entry)
        {
            Stop();
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            string id = entry.Id;
            if (entry.Block == RotationPauseBlock.None && !RotationPauseDemoScene.RequiresBoardDemo(entry.Item)) return;
            if (!clips.TryGetValue(id, out var next))
            {
                next = RotationPauseDemoScene.Build(entry, stage, levels, rules, items, presentation.Motion, presentation.Duration);
                clips.Add(id, next);
            }
            clip = next; index = 0;
            foreach (var step in clip.Steps) board.Prewarm(step.Frame);
            visual.FreezeProjection = true; visual.Radius = clip.Radius; visual.MinY = clip.MinY; visual.MaxY = clip.MaxY;
            BeginStep(); Tick(0);
        }
        private void BeginStep()
        {
            elapsed = 0; dirty = true;
            var step = clip.Steps[index]; Caption = step.Caption;
            visual.Compact = step.Compact; visual.ActiveOffsetY = visual.TurnDegrees = 0;
            if (step.Frame.Animation?.Kind == RotationBattleEventKind.Rotate)
                turn.Begin(step.Frame.Animation.Direction, step.Seconds);
        }
        public void Tick(float delta)
        {
            if (clip == null) return;
            delta = Math.Max(0, delta) * PlaybackSpeed;
            var step = clip.Steps[index];
            elapsed += delta;
            if (elapsed >= step.Seconds)
            { index = (index + 1) % clip.Steps.Length; BeginStep(); step = clip.Steps[index]; delta = 0; }
            float progress = Math.Min(1, elapsed / step.Seconds);
            bool moving = step.FallDistance > 0 || step.Frame.Animation != null;
            if (!dirty && !moving) return;
            visual.ActiveOffsetY = step.FallDistance * (1 - RotationMotionSettings.FallProgress(progress));
            if (step.Frame.Animation?.Kind == RotationBattleEventKind.Rotate) turn.Tick(delta);
            visual.TurnDegrees = turn.Degrees;
            board.Render(step.Frame, progress, visual); dirty = false;
        }
        public void Stop() { clip = null; Caption = null; board.Clear(); }
        public void Invalidate() { dirty = true; }
        public void Dispose() { Stop(); clips.Clear(); board.Dispose(); }
    }
}
