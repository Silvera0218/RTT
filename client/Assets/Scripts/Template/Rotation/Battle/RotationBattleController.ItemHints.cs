namespace Rotation.Battle
{
    public sealed partial class RotationBattleController
    {
        private readonly RotationItemHintTiming itemHintTiming = new RotationItemHintTiming();
        private int shownRescueSlot = -1;
        private int itemHintFrame = -1;

        private void ResetItemHints()
        {
            shownRescueSlot = -1;
            itemHintTiming.Tick(-1, 0);
            view.SetItemHint(-1, 1);
            view.StopItemFeedback();
        }
        internal void SuspendItemHints() => ResetItemHints();
        private void TickItemHints(float delta)
        {
            if (itemHintFrame == source.FrameId) return;
            itemHintFrame = source.FrameId;
            if (!view.isActiveAndEnabled || loading || Paused || !applicationFocused || applicationPaused
                || itemAdPending || model.Status != RotationRunStatus.Playing)
            {
                ResetItemHints(); return;
            }
            view.TickItemFeedback(delta);
            // Reward flight/impact owns the icon transform until its final restore.
            // Keep quantity feedback ticking, but do not restart breathing during the flight.
            if (view.ItemReward.IsBusy)
            {
                shownRescueSlot = -1;
                itemHintTiming.Tick(-1, 0);
                view.SetItemHint(-1, 1);
                return;
            }
            int slot = model.RescueHintSlot;
            // Wait for a new settlement before revealing a hint, but keep an existing one
            // breathing through ordinary input and the next rapid descent.
            if (slot != shownRescueSlot && Busy) slot = -1;
            shownRescueSlot = slot;
            view.SetItemHint(slot, itemHintTiming.Tick(slot, delta));
        }
    }
}
