using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Ads;
using MiniGameKit.Core.Input;
using MiniGameKit.UI;
using Rotation.Telemetry;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Rotation.Battle
{
    public sealed partial class RotationBattleController : IDisposable
    {
        private const float TutorialTransitionSeconds = 2f;
        private const float DeadlockRevealSeconds = 2.4f;
        private static readonly (KeyCode key, RotationBattleCommand command)[] Keys =
        { (KeyCode.LeftArrow, RotationBattleCommand.Left), (KeyCode.RightArrow, RotationBattleCommand.Right),
            (KeyCode.DownArrow, RotationBattleCommand.Down), (KeyCode.UpArrow, RotationBattleCommand.Rotate), (KeyCode.Space, RotationBattleCommand.HardDrop) };
        private sealed class BoardPointerBlocker : IPointerBlocker
        {
            private readonly UguiPointerBlocker ui;
            private readonly RectTransform area;
            public BoardPointerBlocker(EventSystem system, RectTransform area) { ui = new UguiPointerBlocker(system); this.area = area; }
            public bool IsBlocked(int pointerId, Vector2 point) => !RectTransformUtility.RectangleContainsScreenPoint(area, point, null) || ui.IsBlocked(pointerId, point);
        }
        private readonly BattleView view;
        private readonly RotationBattleSimulation model;
        private readonly RotationBattleRules rules;
        private readonly RotationBattleSaveService saves;
        private readonly InputService input;
        private readonly RotationInputBlocker inputBlocker;
        private readonly RotationBattleInputSource source;
        private readonly Queue<RotationBattleEvent> animationQueue = new Queue<RotationBattleEvent>();
        private RotationBattleEvent animation;
        private RotationBattleEvent pendingClearEffect;
        private float animationTime, fallTime, repeatTime;
        private float animationDuration;
        private readonly RotationBattleButtonInput buttons = new RotationBattleButtonInput();
        private bool pauseRequested;
        private int requestedItems;
        private bool batchingCommands, commandRenderPending;
        private KeyCode? heldKey;
        private int pressFrame = -1;
        private readonly RotationFallMotion fall;
        private readonly RotationLandingMotion landing;
        private readonly RotationTurnMotion turn;
        private readonly RotationBattleVisualFrame visual = new RotationBattleVisualFrame();
        private readonly Func<bool> moveDown;
        private bool loading;
        private bool Busy => loading || fall.Rapid || animation != null || animationQueue.Count > 0 || view.ScoreFeedback.IsBusy || view.ItemReward.IsBusy;
        private int presentationFrame = -1;
        private int deadlockFrame = -1;
        private bool presentationMoving, presentationWasBusy;
        private float presentationDelta;
        private bool disposed, notified;
        private readonly CancellationTokenSource itemLifetime = new CancellationTokenSource();
        private readonly RotationReviveAdAdapter itemAds;
        private readonly RotationItemAdRetry itemAdRetry = new RotationItemAdRetry();
        private bool itemAdPending => itemAdRetry.Pending;
        private readonly Func<CancellationToken, Task<bool>> chooseItemAdRetry;
        private bool applicationFocused = true, applicationPaused, applicationSuspended, skipTutorialResumeDelta;
        private bool tutorialTransitionStarted;
        private float tutorialTransitionTime;
        private RotationTutorialStep lastTutorialStep;
        private int inputBoundary;
        private bool layoutDirty;
        private int renderedFrame = -1;
        internal void InvalidateLayout() => layoutDirty = true;
        public bool Paused { get; private set; }
        public bool HasPendingMotion => Busy;
        public bool IsTutorial => model.IsTutorial;
        public bool ItemsEnabled => model.ItemsEnabled;
        public bool CanCompleteTutorial => !disposed && IsTutorial && model.TutorialStep == RotationTutorialStep.Done
            && tutorialTransitionStarted && tutorialTransitionTime >= TutorialTransitionSeconds && !Paused && !Busy;
        public RotationRunState Snapshot => model.Snapshot;
        public int Goal => model.Goal;
        public RotationSettlementData SettlementData => new RotationSettlementData(model.Snapshot, model.Goal);
        public int RevivesNumber => model.LevelRevives;
        public int AdCounts => model.ChallengeAdCounts;
        public void CountAdvertisement() { if (!disposed) { model.CountAdvertisement(); Save(); } }
        public event Action PauseRequested;
        public event Action Settled;
        public event Action TutorialCompleted;
        public event Action<int> ItemUsed;
        public event Action<int, int> AdvertisementPlayed;
        public event Action<int> AdvertisementRequested;
        public event Action<int> AdvertisementPlacementShown;
        private int itemAdPlacementVisibleMask;
        public void ObserveItemAdPlacement(int visibleMask)
        {
            if (disposed || loading || Paused || model.Status != RotationRunStatus.Playing) visibleMask = 0;
            int entered = visibleMask & ~itemAdPlacementVisibleMask;
            itemAdPlacementVisibleMask = visibleMask;
            for (int slot = 0; slot < 3; slot++)
            {
                if ((entered & (1 << slot)) == 0) continue;
                int triggerId = RotationTelemetryAdTriggerIds.ForItem(model.Items.AtSlot(slot)?.Id);
                if (triggerId == 0) continue;
                try { AdvertisementPlacementShown?.Invoke(triggerId); }
                catch (Exception error) { Debug.LogWarning("[Rotation.Item.Ad.Telemetry] " + error.GetType().Name); }
            }
        }
        public event Action<RotationTutorialStep> TutorialStepCompleted;
        internal event Action<int> OnboardingStepCompleted;
        private bool onboardingRotationPending;
        public event Action<int> LevelAdvanced;
        public void RequestTutorialCompletion() { if (CanCompleteTutorial) { ClearInput(); TutorialCompleted?.Invoke(); } }
        public RotationItemCatalog Items => model.Items;
        public bool HasItemAdRetry(string id) => ItemsEnabled && itemAdRetry.HasCredit(id);
        public bool CanUseItem(int index) => !disposed && ItemsEnabled && !Paused && !Busy && !itemAdRetry.Pending
            && model.CanApplyItem(model.Items.AtSlot(index)?.Id);
        public void UseItem(int index)
        {
            if (disposed || loading || Paused || index < 0 || index >= 3) return;
            AdvancePresentation(Time.unscaledDeltaTime);
            if (CanUseItem(index)) requestedItems |= 1 << index;
        }
        public void RequestPause()
        {
            if (!disposed && !loading && !IsTutorial) pauseRequested = true;
        }
        public bool TryUseItem(int index)
        {
            if (!CanUseItem(index)) return false;
            string id = model.Items.AtSlot(index).Id;
            if (itemAdRetry.HasCredit(id) || model.ItemCount(id) == 0)
            {
                if (itemAdRetry.HasCredit(id) || itemAds != null) { ClearInput(); _ = UseItemAdAsync(id); }
                return false;
            }
            ClearInput();
            return ApplyItem(id, true);
        }
        private bool ApplyItem(string id, bool consumeFree)
        {
            string next = model.PresentationState.next;
            string nextColor = model.PresentationState.nextColor;
            if (!SaveItemEffect(id, consumeFree)) return false;
            PresentItemEffect(id, next, nextColor);
            return true;
        }
        private bool SaveItemEffect(string id, bool consumeFree)
        {
            var previous = model.Snapshot;
            if (!model.TryApplyItem(id, consumeFree)) return false;
            if (!saves.Save(model.Snapshot))
            {
                model.RestoreItemOperation(previous);
                Debug.LogError("[Rotation.Item.Save] " + saves.LastError);
                Render(); return false;
            }
            // Coaching is presentation state: do not dismiss it when the item save rolled back.
            model.MarkOnboardingItemUsed(id);
            return true;
        }
        private void PresentItemEffect(string id, string next, string nextColor)
        {
            RotationAudioService.Play(RotationSound.Item);
            if (model.Items.Get(id)?.Effect == RotationItemEffect.Swap) RotationAudioService.Play(RotationSound.Collect);
            fall.Reset(); ClearInput(); fallTime = 0; QueueAnimations(next, nextColor); Render();
            view.PlayItemUsed(id);
            if (int.TryParse(id, out int itemId) && itemId > 0) ItemUsed?.Invoke(itemId);
            if (model.IsOnboardingProtected && id == RotationBattleSimulation.OnboardingItem(model.PresentationState.levelIndex))
                OnboardingStepCompleted?.Invoke(103 + model.PresentationState.levelIndex);
            if (!Busy) NotifySettlement();
        }
        private async Task UseItemAdAsync(string id)
        {
            var token = itemLifetime.Token;
            try
            {
                Pause(false);
                string next = model.PresentationState.next;
                string nextColor = model.PresentationState.nextColor;
                await itemAdRetry.RunAsync(id, adToken => WatchItemAdAsync(id, adToken), WaitForItemForegroundAsync,
                    () => !disposed && model.CanApplyItem(id), () => SaveItemEffect(id, false),
                    () => PresentItemEffect(id, next, nextColor),
                    chooseItemAdRetry ?? (_ => Task.FromResult(false)), token);
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { Debug.LogError("[Rotation.Item.Ad] " + error); }
            finally
            {
                if (!disposed)
                {
                    if (applicationFocused && !applicationPaused) Resume();
                    else PauseRequested?.Invoke();
                }
            }
        }
        private async Task<bool> WatchItemAdAsync(string itemId, CancellationToken token)
        {
            int triggerId = RotationTelemetryAdTriggerIds.ForItem(itemId);
            try { if (triggerId > 0) AdvertisementRequested?.Invoke(triggerId); }
            catch (Exception error) { Debug.LogWarning("[Rotation.Item.Ad.Telemetry] " + error.GetType().Name); }
            var result = await itemAds.ShowAsync(token);
            if (result == RewardedAdResult.Completed) CountAdvertisement();
            // Telemetry must not prevent granting an already completed ad.
            try { if (triggerId > 0) AdvertisementPlayed?.Invoke(triggerId, ToPlayResult(result)); }
            catch (Exception error) { Debug.LogError("[Rotation.Item.Ad.Telemetry] " + error); }
            if (result != RewardedAdResult.Completed) Debug.LogWarning("[Rotation.Item.Ad] " + result);
            return result == RewardedAdResult.Completed;
        }
        private async Task WaitForItemForegroundAsync(CancellationToken token)
        {
            // Match SettleView: resume on Unity's loop without a managed thread timer.
            while (!applicationFocused || applicationPaused)
            {
                token.ThrowIfCancellationRequested();
                await Task.Yield();
            }
            token.ThrowIfCancellationRequested();
        }
        public RotationBattleController(BattleView view, EventSystem eventSystem, RotationBattleSimulation model,
            RotationBattleRules rules, RotationBattleSaveService saves, BattleLayout layout = BattleLayout.A,
            RotationReviveAdAdapter itemAds = null, Func<CancellationToken, Task<bool>> chooseItemAdRetry = null,
            bool prepareForLoading = false)
        {
            loading = prepareForLoading;
            this.view = view; this.model = model; this.rules = rules; this.saves = saves; this.itemAds = itemAds;
            this.chooseItemAdRetry = chooseItemAdRetry;
            lastTutorialStep = model.TutorialStep;
            moveDown = model.TryMoveActiveDown;
            view.ValidateRuntimeBindings(); var gestures = view.Presentation.Gestures;
            fall = new RotationFallMotion(view.Presentation.Motion);
            landing = new RotationLandingMotion(view.Presentation.Motion);
            turn = new RotationTurnMotion(view.Presentation.Motion); visual.Landing = landing;
            inputBlocker = new RotationInputBlocker(new BoardPointerBlocker(eventSystem, view.BoardArea));
            float gesturePixelScale = Mathf.Max(.5f, Screen.width / 1080f);
            source = new RotationBattleInputSource(new UnityInputSource(new[] { KeyCode.LeftArrow, KeyCode.RightArrow, KeyCode.DownArrow, KeyCode.UpArrow, KeyCode.Space },
                gestures.EnableTouch, gestures.EnableMouse), inputBlocker, view.Presentation.WheelZoomStep);
            input = new InputService(source, inputBlocker, gestures.CreateSettings(gesturePixelScale));
            try
            {
                using (var measurement = MiniGameKit.Core.LoadingOperation.Measure("BattleBind"))
                { view.Bind(this, layout); measurement.Complete(); }
                using (var measurement = MiniGameKit.Core.LoadingOperation.Measure("BattlePrewarm"))
                { view.Prewarm(model); measurement.Complete(); }
                using (var measurement = MiniGameKit.Core.LoadingOperation.Measure("BattleFirstRender"))
                { Render(); measurement.Complete(); }
                ClearInput();
            }
            catch
            {
                // Construction failure must release bindings without saving an unpresented run.
                disposed = true;
                itemLifetime.Cancel(); itemLifetime.Dispose();
                input.Dispose(); view.Unbind();
                throw;
            }
            if (IsTutorial) SetApplicationFocus(Application.isFocused);
        }
        public void Tick(float delta)
        {
            TickBattle(delta);
            if (!disposed && ItemsEnabled) TickItemHints(delta);
        }
        private void TickBattle(float delta)
        {
            if (disposed) return;
            if (loading) { if (layoutDirty) Render(); return; }
            if (pauseRequested) { pauseRequested = false; Pause(true); return; }
            int boundary = inputBoundary;
            if (Paused) { inputBlocker.Capture(input, false); return; }
            AdvancePresentation(delta);
            if (disposed) return;
            if (Paused || boundary != inputBoundary) { inputBlocker.Capture(input, false); return; }
            // A usable item takes precedence over this frame's normal controls. If several
            // slots are clicked together, the first slot wins, independent of callback order.
            int items = requestedItems; requestedItems = 0;
            for (int slot = 0; slot < 3; slot++)
            {
                if ((items & (1 << slot)) == 0) continue;
                TryUseItem(slot);
                if (Paused || boundary != inputBoundary) return;
            }
            // Only advance once per rendered frame, after outstanding presentation has finished.
            // Pending analysis does not block input; model mutations invalidate its snapshot.
            if (!Busy && deadlockFrame != source.FrameId)
            {
                deadlockFrame = source.FrameId;
                if (model.AdvanceDeadlockCheck())
                {
                    fall.Reset(); ClearInput(); fallTime = 0; Save();
                    QueueAnimations(model.PresentationState.next, model.PresentationState.nextColor);
                    Render(); if (!Busy) NotifySettlement(); return;
                }
            }
            // Time spent resolving the previous action must not become a repeat/fall step on unlock.
            delta = presentationWasBusy ? 0 : presentationDelta;
            bool moving = presentationMoving;
            bool playing = model.Status == RotationRunStatus.Playing;
            bool gesturesEnabled = !Paused && !Busy && playing && !buttons.HasHeld && !buttons.HasPending;
            var frame = inputBlocker.Capture(input, gesturesEnabled);
            if (Paused) return;
            if (source.SuppressSinglePointer || source.ZoomFactor != 1)
            {
                ClearInput(); frame = inputBlocker.Capture(input, false); boundary = inputBoundary;
                if (playing && view.AdjustZoom(source.ZoomFactor)) layoutDirty = true;
            }
            if (Busy)
            {
                if ((moving || layoutDirty) && renderedFrame != source.FrameId) Render();
                else view.RefreshParticles();
                return;
            }
            if (!playing)
            {
                if ((moving || layoutDirty) && renderedFrame != source.FrameId) Render();
                else view.RefreshParticles();
                if (IsTutorial && tutorialTransitionStarted && !Busy) tutorialTransitionTime += Math.Max(0, delta);
                NotifySettlement(); return;
            }
            bool buttonPress = buttons.HasPending;
            buttons.Consume(out var buttonMove, out bool buttonRotate, out bool buttonDrop);
            bool buttonAction = buttonPress || buttonMove.HasValue;
            if (buttonAction)
            {
                heldKey = null; input.Reset(); frame = frame.WithoutGesture();
                pressFrame = source.FrameId;
                DispatchButtons(buttonMove, buttonRotate, buttonDrop, boundary);
                if (boundary != inputBoundary) return;
            }
            var gestureCommand = RotationBattleGesture.Command(frame);
            bool freshKey = false;
            foreach (var pair in Keys)
                if (!buttonAction && frame.IsKeyPressed(pair.key))
                {
                    input.Reset(); gestureCommand = null;
                    freshKey = true;
                    heldKey = null;
                    if (Repeats(pair.command)) { heldKey = pair.key; buttons.Clear(); repeatTime = view.Presentation.HoldDelay; }
                    Command(pair.command); break;
                }
            if (boundary != inputBoundary) return;
            if (heldKey.HasValue && !source.IsKeyHeld(heldKey.Value)) { heldKey = null; repeatTime = 0; }
            RotationBattleCommand? repeating = buttons.HeldCommand;
            if (heldKey.HasValue) foreach (var pair in Keys) if (pair.key == heldKey.Value) repeating = pair.command;
            if (!freshKey && source.FrameId != pressFrame && repeating.HasValue)
            {
                repeatTime -= delta;
                if (repeatTime <= 0)
                {
                    input.Reset(); gestureCommand = null;
                    var command = repeating.Value;
                    repeatTime += command == RotationBattleCommand.Down ? view.Presentation.DownRepeat : view.Presentation.MoveRepeat;
                    Command(command);
                }
            }
            if (boundary != inputBoundary) return;
            if (Busy || model.Status != RotationRunStatus.Playing) return;
            // One gesture per contact; keyboard/button commands cancel that contact before it can act later.
            if (gestureCommand.HasValue) Command(gestureCommand.Value);
            if (boundary != inputBoundary) return;
            if (!IsTutorial)
            {
                fallTime += delta;
                if (fallTime >= model.EffectiveFallSeconds) { fallTime = 0; Command(RotationBattleCommand.Down, false); }
            }
            if ((moving || layoutDirty) && renderedFrame != source.FrameId) Render();
            else view.RefreshParticles();
        }
        private void AdvancePresentation(float delta)
        {
            // UI pointer callbacks precede BattleView.LateUpdate. Both paths share exactly one advance.
            if (presentationFrame == source.FrameId) return;
            presentationFrame = source.FrameId;
            if (skipTutorialResumeDelta) { skipTutorialResumeDelta = false; delta = 0; }
            presentationDelta = delta;
            presentationWasBusy = Busy;
            bool rewarding = view.ItemReward.IsBusy;
            if (ItemsEnabled && view.ItemReward.Tick(delta)) { layoutDirty = true; view.ItemRewardArrived(); }
            if (rewarding && !view.ItemReward.IsBusy) layoutDirty = true;
            view.ScoreFeedback.Tick(delta);
            view.Effects.RefreshScore();
            presentationMoving = view.TickProjection(delta) || landing.Active || fall.Soft;
            landing.Tick(delta); fall.TickSoft(delta);
            if (rewarding) { fallTime = 0; return; }
            if (fall.Rapid)
            {
                int distance = fall.GridDistance;
                if (fall.TickRapid(delta, moveDown))
                {
                    view.CaptureFall(model, fall.OffsetY);
                    ExecuteCommand(RotationBattleCommand.HardDrop, false, distance);
                }
                Render(); return;
            }
            if (animation == null && animationQueue.Count == 0) return;
            if (animation == null) BeginNextAnimation();
            if (animation != null)
            {
                animationTime += delta;
                // Present the impact once even when a long frame crosses the entire anticipation.
                if (pendingClearEffect != null) animationTime = Math.Min(animationTime, RotationClearFeedback.Anticipation);
                bool done = animation.Kind == RotationBattleEventKind.Rotate ? turn.Tick(delta) : animationTime >= animationDuration;
                visual.TurnDegrees = turn.Degrees;
                if (done && (animation.Kind != RotationBattleEventKind.Clear || pendingClearEffect == null && !view.ScoreFeedback.IsBusy))
                {
                    if (animation.Kind == RotationBattleEventKind.Rotate) view.CompleteAxisTurn();
                    animation = null; BeginNextAnimation();
                }
            }
            Render();
        }
        internal void SetLoading(bool value)
        {
            loading = value;
            ClearInput();
            fallTime = 0;
            if (!value)
            {
                SynchronizeApplicationState();
                if (!Paused) Render();
            }
        }
        public void Press(RotationBattleCommandButton button, int pointerId)
        {
            if (disposed || loading || Paused) return;
            int boundary = inputBoundary;
            AdvancePresentation(Time.unscaledDeltaTime);
            if (disposed || Paused || boundary != inputBoundary) return;
            if (button == null || disposed || Paused || !source.CanPress(pointerId) || Busy || model.Status != RotationRunStatus.Playing) return;
            input.Reset();
            buttons.Press(button, source.FrameId);
        }
        public void Release(RotationBattleCommandButton button) => buttons.Release(button);
        private void DispatchButtons(RotationBattleCommand? move, bool rotate, bool drop, int boundary)
        {
            batchingCommands = true;
            try
            {
                if (move.HasValue) { repeatTime = view.Presentation.HoldDelay; Command(move.Value); }
                if (boundary == inputBoundary && rotate) Command(RotationBattleCommand.Rotate);
                if (boundary == inputBoundary && drop) Command(RotationBattleCommand.HardDrop);
            }
            finally
            {
                batchingCommands = false;
                if (commandRenderPending && !disposed) Render();
            }
        }
        private static bool Repeats(RotationBattleCommand command) => command == RotationBattleCommand.Left || command == RotationBattleCommand.Right || command == RotationBattleCommand.Down;
        private void Command(RotationBattleCommand command, bool playDownSound = true)
        {
            if (Paused || Busy || model.Status != RotationRunStatus.Playing) return;
            if (IsTutorial)
            {
                if (command == RotationBattleCommand.Down || command == RotationBattleCommand.Rotate) return;
            }
            if (command == RotationBattleCommand.Left || command == RotationBattleCommand.Right || command == RotationBattleCommand.Rotate) fall.Reset();
            if (command == RotationBattleCommand.HardDrop)
            {
                int distance = model.DropDistance();
                ClearInput(); fallTime = 0;
                if (fall.BeginRapid(distance))
                {
                    float tDist = Mathf.Clamp01(distance / 11f);
                    RotationAudioService.Play(RotationSound.Drop, Mathf.Lerp(.82f, 1f, tDist), Mathf.Lerp(1.06f, .92f, tDist));
                    Render();
                    return;
                }
                ExecuteCommand(command, false, distance); return;
            }
            ExecuteCommand(command, playDownSound, 0);
        }
        private void ExecuteCommand(RotationBattleCommand command, bool playDownSound, int distance)
        {
            string next = model.PresentationState.next;
            string nextColor = model.PresentationState.nextColor;
            int serial = model.PieceSerial;
            if (!model.Execute(command)) return;
            if (IsTutorial && command == RotationBattleCommand.HardDrop)
                foreach (var entry in model.Events)
                    if (entry.Kind == RotationBattleEventKind.TutorialRetry) view.ShowTutorialInputRetry();
            if (command == RotationBattleCommand.Left || command == RotationBattleCommand.Right)
                RotationAudioService.Play(RotationSound.Move);
            else if (command == RotationBattleCommand.Rotate)
            {
                RotationAudioService.Play(RotationSound.Rotate);
                if (model.IsOnboardingProtected && model.PresentationState.levelIndex == 0)
                    onboardingRotationPending = true;
            }
            else if (command == RotationBattleCommand.Down && playDownSound && serial == model.PieceSerial && model.Events.Count == 0)
                RotationAudioService.Play(RotationSound.Down);
            bool settled = serial != model.PieceSerial || model.Events.Count > 0;
            if (settled)
            {
                fall.Reset(); ClearInput(); bool saved = SaveBattleState(); fallTime = 0;
                if (saved && model.IsOnboardingProtected && model.PresentationState.levelIndex == 1)
                    foreach (var entry in model.Events)
                        if (entry.Kind == RotationBattleEventKind.Rotate) { OnboardingStepCompleted?.Invoke(104); break; }
                foreach (var entry in model.Events) if (entry.Kind == RotationBattleEventKind.Lock)
                {
                    landing.Begin(entry.Cells, distance);
                    view.PlayLandingParticles(entry, distance);
                }
                QueueAnimations(next, nextColor);
            }
            else if (command == RotationBattleCommand.Down)
            {
                fall.BeginSoft(); fallTime = 0;
            }
            // Intermediate move/rotate poses are not visible within a single frame. Settlements
            // still render immediately, before effects and settlement callbacks need their anchors.
            if (batchingCommands && !settled) commandRenderPending = true;
            else Render();
            if (settled && !Busy) NotifySettlement();
        }
        private void QueueAnimations(string nextPreview, string color)
        {
            foreach (var entry in model.Events) animationQueue.Enqueue(entry);
            if (animationQueue.Count == 0) return;
            visual.Resolving = true; visual.NextPreview = nextPreview;
            visual.NextPreviewColor = color; BeginNextAnimation();
        }
        private void BeginNextAnimation()
        {
            visual.Compact = null; visual.TurnDegrees = 0;
            animation = null;
            while (animationQueue.Count > 0)
            {
                var entry = animationQueue.Dequeue();
                if (entry.Kind != RotationBattleEventKind.Clear) PlayEventSound(entry);
                float duration = entry.Kind == RotationBattleEventKind.Phase ? .74f
                    : entry.Kind == RotationBattleEventKind.Lose && entry.EnclosedCells.Length > 0 ? DeadlockRevealSeconds
                    : entry.Kind == RotationBattleEventKind.Clear && entry.ChainWave > 0 ? Mathf.Max(.25f, view.Presentation.Duration(entry.Kind) * .80f)
                    : view.Presentation.Duration(entry.Kind);
                if (duration <= 0) continue;
                animation = entry; animationTime = 0; animationDuration = duration; break;
            }
            if (animation == null) { visual.Resolving = false; return; }
            if (animation.Kind == RotationBattleEventKind.Phase)
            {
                view.PlayPhaseEffects(animation);
                if (applicationFocused && !applicationPaused && !Paused && !disposed)
                    RotationHapticsService.PlayClear(false);
            }
            if (animation.Kind == RotationBattleEventKind.Rotate)
            {
                turn.Begin(animation.Direction, animationDuration);
                if (applicationFocused && !applicationPaused && !Paused && !disposed)
                {
                    bool successful = RotationAxisFeedback.HasDirectClear(animationQueue.Count > 0 ? animationQueue.Peek() : null);
                    view.BeginAxisTurn(successful);
                    RotationHapticsService.PlayAxisStarted(successful);
                }
                else view.CancelAxisFeedback();
            }
            if (animation.Kind == RotationBattleEventKind.Compact)
            {
                visual.Compact = new RotationCompactTimeline(animation);
                animationDuration = Math.Max(animationDuration, visual.Compact.Steps * view.Presentation.Motion.compactStepSeconds);
            }
            if (animation.Kind == RotationBattleEventKind.Clear) pendingClearEffect = animation;
        }
        private void PlayEventSound(RotationBattleEvent entry)
        {
            switch (entry.Effect)
            {
                case RotationItemEffect.Trim:
                case RotationItemEffect.Bomb:
                case RotationItemEffect.Blast: RotationAudioService.Play(RotationSound.Blast); break;
                case RotationItemEffect.Heavy: RotationAudioService.Play(RotationSound.Heavy); break;
                case RotationItemEffect.Diamond:
                case RotationItemEffect.Column: RotationAudioService.Play(RotationSound.Color); break;
            }
            switch (entry.Kind)
            {
                case RotationBattleEventKind.Lock:
                    bool inBasin = false;
                    if (entry.Target != null && entry.Cells != null)
                    {
                        for (int i = 0; i < entry.Cells.Length && !inBasin; i++)
                        {
                            var c = entry.Cells[i];
                            for (int j = 0; j < entry.Target.Length; j++)
                                if (entry.Target[j].x == c.x && entry.Target[j].y == c.y) { inBasin = true; break; }
                        }
                    }
                    RotationAudioService.Play(RotationSound.Land, inBasin ? 1f : .74f, inBasin ? 1f : 1.12f);
                    break;
                case RotationBattleEventKind.Compact:
                    RotationAudioService.Play(RotationSound.Gather, .92f, 1f);
                    break;
                case RotationBattleEventKind.Miss:
                    if (applicationFocused && !applicationPaused && !Paused) RotationHapticsService.PlayMiss();
                    RotationAudioService.Play(RotationSound.Miss); break;
                case RotationBattleEventKind.Rotate: RotationAudioService.Play(RotationSound.Turn); break;
                case RotationBattleEventKind.Clear:
                    if (entry.Cells.Length > 0)
                        RotationAudioService.Play((RotationSound)((int)RotationSound.Clear1 + Math.Max(0, Math.Min(3, entry.Combo - 1))));
                    break;
                case RotationBattleEventKind.Phase: RotationAudioService.Play(RotationSound.Phase); break;
            }
        }
        private void Render()
        {
            commandRenderPending = false;
            visual.ActiveOffsetY = fall.OffsetY;
            visual.ClearElapsed = animation?.Kind == RotationBattleEventKind.Clear ? animationTime : 0;
            view.Render(model, animation, animation == null ? 1 : Mathf.Clamp01(animationTime / animationDuration), visual);
            view.FollowClearEffects();
            if (model.TutorialStep != lastTutorialStep)
            {
                var previousStep = lastTutorialStep;
                lastTutorialStep = model.TutorialStep;
                // Report the step just completed, never the newly entered step.
                // The constructor anchors lastTutorialStep to the loaded save, so restoring
                // Rotate, Fill or Done does not count as a new completion.
                if ((previousStep == RotationTutorialStep.Rotate && lastTutorialStep == RotationTutorialStep.Fill)
                    || (previousStep == RotationTutorialStep.Fill && lastTutorialStep == RotationTutorialStep.Done))
                    TutorialStepCompleted?.Invoke(previousStep);
            }
            renderedFrame = source.FrameId; layoutDirty = false;
            if (pendingClearEffect != null && animationTime >= RotationClearFeedback.Anticipation && !Paused && !loading)
            {
                var entry = pendingClearEffect; pendingClearEffect = null;
                view.PlayClearEffects(entry);
                PlayEventSound(entry);
                if (applicationFocused && !applicationPaused && !disposed)
                    RotationHapticsService.PlayClear(RotationClearFeedback.Strong(entry.Cells.Length, entry.Combo));
            }
        }
        private void ResetMotion()
        {
            ResetItemHints();
            fall.Reset(); landing.Reset(); animation = null; animationQueue.Clear();
            view.Effects.CancelClear();
            view.ResetFallEffects();
            pendingClearEffect = null;
            view.ScoreFeedback.Cancel();
            view.ItemReward.Cancel();
            visual.ActiveOffsetY = visual.TurnDegrees = 0; visual.Compact = null; visual.Resolving = visual.FreezeProjection = false;
        }
        private void NotifySettlement()
        {
            // Wait for the board's event sequence before showing settlement.
            if (model.Status == RotationRunStatus.Playing || notified || Busy) return;
            if (IsTutorial)
            {
                if (Paused || model.TutorialStep != RotationTutorialStep.Done) return;
                if (!tutorialTransitionStarted)
                {
                    tutorialTransitionStarted = true; tutorialTransitionTime = 0; return;
                }
                if (!CanCompleteTutorial) return;
                notified = true; RequestTutorialCompletion(); return;
            }
            RotationAudioService.Play(model.Status == RotationRunStatus.Lost ? RotationSound.Fail : RotationSound.Win);
            notified = true; ClearInput(); Settled?.Invoke();
        }
        public void Pause(bool showDialog)
        {
            if (disposed || loading || IsTutorial && showDialog) return;
            view.CancelAxisFeedback();
            ResetItemHints();
            bool changed = !Paused;
            source.CancelZoomGesture();
            Paused = true; ClearInput(); fallTime = 0;
            view.Effects.SetPaused(true);
            Save(); Render();
            if (changed && showDialog) PauseRequested?.Invoke();
        }
        public void SetApplicationFocus(bool focused) { applicationFocused = focused; SynchronizeApplicationState(); }
        public void SetApplicationPaused(bool paused) { applicationPaused = paused; SynchronizeApplicationState(); }
        private void SynchronizeApplicationState()
        {
            if (disposed || loading) return;
            bool active = applicationFocused && !applicationPaused;
            if (!IsTutorial) { if (!active) Pause(true); return; }
            if (!active && !Paused) { applicationSuspended = true; Pause(false); }
            else if (active && applicationSuspended) Resume();
        }
        public void Resume()
        {
            if (disposed || itemAdPending) return;
            if (IsTutorial && (!applicationFocused || applicationPaused)) { applicationSuspended = true; return; }
            if (IsTutorial) skipTutorialResumeDelta = true;
            source.CancelZoomGesture();
            applicationSuspended = false; Paused = false; view.Effects.SetPaused(false); fallTime = 0; ClearInput(); Render();
        }
        public bool TryRetryCurrentLevel(out string error)
        {
            error = null;
            if (disposed || loading || itemAdPending || model.IsTutorial || model.Status != RotationRunStatus.Lost)
            { error = "当前无法重新开始，请稍后重试。"; return false; }
            var candidate = model.BuildRetryCurrentLevelState();
            if (!saves.Save(candidate)) { error = "本关重开未能保存：" + saves.LastError; return false; }
            model.CommitRetryCurrentLevel(candidate);
            itemAdRetry.Clear(); ResetMotion(); ResetItemHints(); ClearInput();
            notified = false; fallTime = 0; Paused = true;
            view.ScoreFeedback.ResetDisplay(0, model.Goal);
            view.Effects.Bind(); view.Effects.SetPaused(true);
            Render(); RotationAudioService.Play(RotationSound.Phase);
            return true;
        }
        public void AdvanceLevel(bool pauseAfterAdvance = false)
        {
            if (itemAdRetry.Pending) return;
            var previous = model.Snapshot;
            if (!model.AdvanceLevel(out string rewardId)) return;
            if (!saves.Save(model.Snapshot))
            {
                model.RestoreItemOperation(previous);
                Debug.LogError("[Rotation.Item.Reward.Save] " + saves.LastError);
                throw new InvalidOperationException("下一关及道具奖励未能保存，请继续原轮重试。");
            }
            itemAdRetry.Clear();
            ResetMotion(); view.ScoreFeedback.ResetDisplay(model.PresentationState.targetProgress, model.Goal);
            RotationAudioService.Play(RotationSound.Phase);
            notified = false; Paused = pauseAfterAdvance; fallTime = 0; ClearInput();
            view.Effects.Bind(); view.Effects.SetPaused(pauseAfterAdvance);
            view.PlayItemReward(rewardId); Render();
            LevelAdvanced?.Invoke(model.Snapshot.levelIndex + 1);
        }
        internal bool TrySaveRevive()
        {
            if (disposed) return false;
            if (saves.TrySaveRevive(model)) return true;
            Debug.LogError("[Rotation.Revive.Save] " + saves.LastError);
            return false;
        }
        internal void PresentRevive()
        {
            ClearInput(); notified = false; fallTime = 0;
            ResetMotion();
            int displayScore = model.PresentationState.targetProgress;
            foreach (var entry in model.Events) if (entry.Kind == RotationBattleEventKind.Clear) { displayScore = entry.ScoreBefore; break; }
            view.ScoreFeedback.ResetDisplay(displayScore, model.Goal);
            RotationAudioService.Play(RotationSound.Revive);
            QueueAnimations(model.PresentationState.next, model.PresentationState.nextColor);
            // Flow closes the old settlement page before resuming and delivering a new settlement.
            Paused = true; Render();
        }
        public void Save() => SaveBattleState();
        private bool SaveBattleState()
        {
            if (saves.Save(model.Snapshot))
            {
                if (onboardingRotationPending)
                {
                    onboardingRotationPending = false;
                    OnboardingStepCompleted?.Invoke(103);
                }
                return true;
            }
            Debug.LogError("[Rotation.Battle.Save] " + saves.LastError);
            return false;
        }
        private void ClearInput(bool resetButtons = true)
        {
            inputBoundary++; buttons.Clear(); requestedItems = 0; pauseRequested = false;
            heldKey = null; pressFrame = -1; repeatTime = 0; input.Reset();
            if (resetButtons) view.ResetPresses();
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            itemLifetime.Cancel();
            itemAdRetry.Clear();
            if (!loading) Save();
            model.CancelDeadlockCheck();
            ClearInput(); ResetMotion();
            itemLifetime.Dispose();
            input.Dispose(); view.Unbind(); PauseRequested = null; Settled = null; TutorialCompleted = null;
            ItemUsed = null; AdvertisementPlayed = null; AdvertisementRequested = null; TutorialStepCompleted = null;
            OnboardingStepCompleted = null; LevelAdvanced = null;
            AdvertisementPlacementShown = null;
        }

        private static int ToPlayResult(RewardedAdResult result)
        {
            switch (result)
            {
                case RewardedAdResult.Completed: return 1;
                case RewardedAdResult.Skipped: return 0;
                default: return 2;
            }
        }
    }
}
