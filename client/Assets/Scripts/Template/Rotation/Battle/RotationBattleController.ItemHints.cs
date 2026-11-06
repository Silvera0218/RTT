namespace Rotation.Battle
{
    public sealed partial class RotationBattleController
    {
        private readonly RotationItemHintTiming itemHintTiming = new RotationItemHintTiming();
        private RotationBattleSimulation.ItemHintAnalysis itemHintAnalysis;
        private int itemHintFrame = -1;
        private uint displayedHintRevision;
        private bool itemHintDisabled;
        private bool hintEligibilityReady;
        private uint hintEligibilityRevision;
        private int hintOwnedMask;

        private void InterruptItemHint(bool resetIdle = true)
        {
            if (resetIdle) itemHintTiming.Interrupt();
            else itemHintTiming.Suspend();
            view.SetItemHint(-1, 1);
        }
        private void ResetItemHints()
        {
            InterruptItemHint(); itemHintAnalysis?.Cancel(); view.StopItemFeedback();
        }
        internal void SuspendItemHints() => ResetItemHints();
        private void TickItemHints(float delta)
        {
            if (itemHintFrame == source.FrameId) return;
            itemHintFrame = source.FrameId;
            bool visible = view.isActiveAndEnabled;
            bool available = visible && !loading && !Paused && ItemsEnabled && applicationFocused && !applicationPaused
                && !itemAdPending && model.Status == RotationRunStatus.Playing;
            if (!available)
            {
                ResetItemHints(); return;
            }
            source.Capture(); // Reuses this frame's raw input, including touches blocked by UI.
            bool interacting = source.HasActivity || held != null || heldKey.HasValue;
            bool settling = Busy || view.Effects.IsHpLossPlaying;
            // Acquisition pop is independent of the hint and never participates in Busy/settlement.
            view.TickItemFeedback(delta);
            // Automatic settlement is not player input. Hide stale advice while it runs,
            // but retain idle time; the revision check re-evaluates the resulting board.
            if (settling) itemHintTiming.Suspend();
            // Ordinary descent, trails and projection easing do not change a tool's outcome.
            // They must not keep optional advice from starting or freeze its visual phase.
            itemHintTiming.Tick(delta, true, interacting, settling);
            if (interacting) itemHintAnalysis?.Cancel();
            if (itemHintTiming.ActiveSlot >= 0 && displayedHintRevision != model.ItemHintBoardRevision) itemHintTiming.Suspend();
            if (itemHintTiming.Ready && !settling && !interacting && !model.HasPendingDeadlock && !itemHintDisabled)
            {
                // Avoid snapshots and trial simulations entirely when no owned tool is usable.
                if (!hintEligibilityReady || hintEligibilityRevision != model.ItemHintBoardRevision)
                {
                    hintOwnedMask = 0;
                    for (int i = 0; i < 3; i++) if (model.CanUseItemAt(i)) hintOwnedMask |= 1 << i;
                    hintEligibilityRevision = model.ItemHintBoardRevision; hintEligibilityReady = true;
                }
                int owned = hintOwnedMask;
                if (owned != 0)
                {
                    try
                    {
                        if (itemHintAnalysis == null) itemHintAnalysis = new RotationBattleSimulation.ItemHintAnalysis(model);
                        if (itemHintAnalysis.Advance(out int candidates))
                        {
                            itemHintTiming.Start(candidates & owned);
                            displayedHintRevision = model.ItemHintBoardRevision;
                        }
                    }
                    catch (System.Exception error)
                    {
                        // Optional advice must never stop input, falling, saving or death checks.
                        itemHintDisabled = true; itemHintAnalysis?.Cancel(); itemHintTiming.Stop();
                        UnityEngine.Debug.LogWarning("[Rotation.Item.Hint] 提示试算已停用：" + error.Message);
                    }
                }
                else itemHintTiming.Start(0); // Discard any suspended advice when inventory is no longer usable.
            }
            view.SetItemHint(itemHintTiming.ActiveSlot, itemHintTiming.Scale);
        }
    }
}
