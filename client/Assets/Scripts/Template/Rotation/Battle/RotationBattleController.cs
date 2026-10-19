using System;
using System.Collections.Generic;
using MiniGameKit.Core.Input;
using MiniGameKit.UI;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Rotation.Battle
{
    public sealed class RotationBattleController : IDisposable
    {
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
        private readonly RotationBattleInputSource source;
        private readonly RotationDoubleTap doubleTap = new RotationDoubleTap();
        private readonly Queue<RotationBattleEvent> animationQueue = new Queue<RotationBattleEvent>();
        private RotationBattleEvent animation;
        private float animationTime, fallTime, repeatTime, clock;
        private RotationBattleCommandButton held;
        private bool disposed, notified;
        private int inputBoundary;
        public bool Paused { get; private set; }
        public RotationRunState Snapshot => model.Snapshot;
        public RotationSettlementData SettlementData => new RotationSettlementData(model.Snapshot, model.ClearReward, saves.BestTotalScore, rules.ReviveExtraDrops);
        public event Action PauseRequested;
        public event Action Settled;
        public RotationBattleController(BattleView view, EventSystem eventSystem, RotationBattleSimulation model,
            RotationBattleRules rules, RotationBattleSaveService saves)
        {
            this.view = view; this.model = model; this.rules = rules; this.saves = saves;
            view.ValidateRuntimeBindings(); var gestures = view.Presentation.Gestures;
            source = new RotationBattleInputSource(new UnityInputSource(new[] { KeyCode.LeftArrow, KeyCode.RightArrow, KeyCode.DownArrow, KeyCode.UpArrow, KeyCode.Space },
                gestures.EnableTouch, gestures.EnableMouse));
            input = new InputService(source, new BoardPointerBlocker(eventSystem, view.BoardArea), gestures.CreateSettings());
            view.Bind(this); view.Render(model); ClearInput();
        }
        public void Tick(float delta)
        {
            if (disposed) return;
            clock += delta;
            int boundary = inputBoundary;
            bool playing = model.Status == RotationRunStatus.Playing;
            var frame = input.Capture(!Paused && animation == null && animationQueue.Count == 0 && playing && held == null);
            if (Paused) return;
            if (animation != null || animationQueue.Count > 0)
            {
                if (animation == null) { animation = animationQueue.Dequeue(); animationTime = 0; }
                animationTime += delta;
                float progress = Mathf.Clamp01(animationTime / view.Presentation.Duration(animation.Kind));
                view.Render(model, animation, progress);
                if (progress >= 1) animation = null;
                if (animation == null && animationQueue.Count == 0) { view.Render(model); NotifySettlement(); }
                return;
            }
            if (!playing) { NotifySettlement(); return; }
            if (frame.HasGesture)
            {
                var gesture = frame.Gesture;
                if (gesture.Kind == InputGestureKind.Swipe)
                {
                    doubleTap.Reset();
                    switch (gesture.Direction)
                    {
                        case InputDirection.Left: Command(RotationBattleCommand.Left); break;
                        case InputDirection.Right: Command(RotationBattleCommand.Right); break;
                        case InputDirection.Up: Command(RotationBattleCommand.Rotate); break;
                    }
                }
                else if (doubleTap.Tap(clock, gesture.Position, view.Presentation.DoubleTapSeconds, view.Presentation.DoubleTapDistance))
                    Command(RotationBattleCommand.HardDrop);
            }
            if (boundary != inputBoundary) return;
            foreach (var pair in Keys)
                if (frame.IsKeyPressed(pair.key)) { Command(pair.command); break; }
            if (boundary != inputBoundary) return;
            if (held != null && (held.Command == RotationBattleCommand.Left || held.Command == RotationBattleCommand.Right || held.Command == RotationBattleCommand.Down))
            {
                repeatTime -= delta;
                if (repeatTime <= 0)
                {
                    var command = held.Command;
                    repeatTime += command == RotationBattleCommand.Down ? view.Presentation.DownRepeat : view.Presentation.MoveRepeat;
                    Command(command);
                }
            }
            if (boundary != inputBoundary) return;
            if (animation != null || animationQueue.Count > 0 || model.Status != RotationRunStatus.Playing) return;
            fallTime += delta;
            if (fallTime >= rules.FallSeconds) { fallTime = 0; Command(RotationBattleCommand.Down); }
        }
        public void Press(RotationBattleCommandButton button, int pointerId)
        {
            if (disposed || Paused || held != null || !source.CanPress(pointerId) || animation != null || animationQueue.Count > 0 || model.Status != RotationRunStatus.Playing) return;
            ClearInput(false);
            held = button; repeatTime = view.Presentation.HoldDelay;
            Command(button.Command);
        }
        public void Release(RotationBattleCommandButton button) { if (held == button) { held = null; repeatTime = 0; } }
        private void Command(RotationBattleCommand command)
        {
            if (Paused || animation != null || animationQueue.Count > 0 || model.Status != RotationRunStatus.Playing) return;
            int serial = model.PieceSerial;
            if (!model.Execute(command)) return;
            bool settled = serial != model.PieceSerial || model.Events.Count > 0;
            if (settled)
            {
                ClearInput(); Save(); fallTime = 0;
                foreach (var entry in model.Events) if (view.Presentation.Duration(entry.Kind) > 0) animationQueue.Enqueue(entry);
            }
            if (animationQueue.Count > 0)
            {
                animation = animationQueue.Dequeue(); animationTime = 0; view.Render(model, animation, 0);
            }
            else view.Render(model);
            if (settled && animation == null && animationQueue.Count == 0) NotifySettlement();
        }
        private void NotifySettlement()
        {
            if (model.Status == RotationRunStatus.Playing || notified) return;
            notified = true; ClearInput(); Settled?.Invoke();
        }
        public void Pause(bool showDialog)
        {
            if (disposed) return;
            bool changed = !Paused;
            Paused = true; animation = null; animationQueue.Clear(); ClearInput(); fallTime = 0;
            Save(); view.Render(model);
            if (changed && showDialog) PauseRequested?.Invoke();
        }
        public void Resume() { if (disposed) return; Paused = false; fallTime = 0; ClearInput(); view.Render(model); }
        public void AdvanceLevel()
        {
            if (!model.AdvanceLevel()) return;
            notified = false; Paused = false; fallTime = 0; ClearInput(); Save(); view.Render(model);
        }
        public bool TryRevive()
        {
            if (disposed || !model.TryRevive()) return false;
            ClearInput(); notified = false; fallTime = 0;
            animation = null; animationQueue.Clear();
            Save();
            foreach (var entry in model.Events) if (view.Presentation.Duration(entry.Kind) > 0) animationQueue.Enqueue(entry);
            // Flow closes the old settlement page before resuming and delivering a new settlement.
            Paused = true; view.Render(model); return true;
        }
        public void Save()
        { if (!saves.Save(model.Snapshot)) Debug.LogError("[Rotation.Battle.Save] " + saves.LastError); }
        private void ClearInput(bool resetButtons = true)
        { inputBoundary++; held = null; repeatTime = 0; doubleTap.Reset(); input.Reset(); if (resetButtons) view.ResetPresses(); }
        public void Dispose()
        {
            if (disposed) return;
            Save(); ClearInput(); disposed = true; animation = null; animationQueue.Clear();
            input.Dispose(); view.Unbind(); PauseRequested = null; Settled = null;
        }
    }
}
