using System;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGameKit
{
    public sealed class PooledFrameEffect : MonoBehaviour
    {
        private enum PlaybackMode
        {
            None,
            Once,
            Loop,
            EnterLoop,
        }

        private const float DefaultFramesPerSecond = 18f;

        private SpriteRenderer spriteRenderer;
        private Image image;
        private Action<PooledFrameEffect> releaseCallback;
        private Sprite[] frames = Array.Empty<Sprite>();
        private Sprite[] loopFrames = Array.Empty<Sprite>();
        private Sprite[] exitFrames = Array.Empty<Sprite>();
        private PlaybackMode mode;
        private int frameIndex;
        private float frameAccumulator;
        private float framesPerSecond = DefaultFramesPerSecond;
        private bool useUnscaledTime;
        private bool holdLastFrame;

        public void Configure(Action<PooledFrameEffect> onRelease, bool ui)
        {
            releaseCallback = onRelease;
            if (ui)
            {
                EnsureImage();
                if (spriteRenderer != null)
                {
                    spriteRenderer.enabled = false;
                }
            }
            else
            {
                EnsureSpriteRenderer();
                if (image != null)
                {
                    image.enabled = false;
                }
            }
        }

        public void PlayOnce(Sprite[] nextFrames, float fps = DefaultFramesPerSecond, bool unscaledTime = false)
        {
            PlayOnce(nextFrames, fps, unscaledTime, false);
        }

        public void PlayOnce(Sprite[] nextFrames, float fps, bool unscaledTime, bool keepLastFrame)
        {
            StartPlayback(nextFrames, Array.Empty<Sprite>(), Array.Empty<Sprite>(), PlaybackMode.Once, fps, unscaledTime, keepLastFrame);
        }

        public void PlayLoop(Sprite[] nextFrames, float fps = DefaultFramesPerSecond, bool unscaledTime = false)
        {
            StartPlayback(nextFrames, Array.Empty<Sprite>(), Array.Empty<Sprite>(), PlaybackMode.Loop, fps, unscaledTime, false);
        }

        public void PlayPhased(Sprite[] enterFrames, Sprite[] nextLoopFrames, Sprite[] nextExitFrames, float fps = DefaultFramesPerSecond, bool unscaledTime = false)
        {
            StartPlayback(enterFrames, nextLoopFrames, nextExitFrames, PlaybackMode.EnterLoop, fps, unscaledTime, false);
        }

        public void StopWithExit()
        {
            if (exitFrames != null && exitFrames.Length > 0)
            {
                StartPlayback(exitFrames, Array.Empty<Sprite>(), Array.Empty<Sprite>(), PlaybackMode.Once, framesPerSecond, useUnscaledTime, false);
                return;
            }

            ReleaseNow();
        }

        public void ReleaseNow()
        {
            mode = PlaybackMode.None;
            frames = Array.Empty<Sprite>();
            loopFrames = Array.Empty<Sprite>();
            exitFrames = Array.Empty<Sprite>();
            holdLastFrame = false;
            SetVisible(false);
            releaseCallback?.Invoke(this);
        }

        private void Update()
        {
            Tick(useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime);
        }

        private void StartPlayback(Sprite[] nextFrames, Sprite[] nextLoopFrames, Sprite[] nextExitFrames, PlaybackMode nextMode, float fps, bool unscaledTime, bool keepLastFrame)
        {
            frames = nextFrames ?? Array.Empty<Sprite>();
            loopFrames = nextLoopFrames ?? Array.Empty<Sprite>();
            exitFrames = nextExitFrames ?? Array.Empty<Sprite>();
            mode = nextMode;
            frameIndex = 0;
            frameAccumulator = 0f;
            framesPerSecond = Mathf.Max(1f, fps);
            useUnscaledTime = unscaledTime;
            holdLastFrame = keepLastFrame && nextMode == PlaybackMode.Once;

            if (frames.Length <= 0)
            {
                if (mode == PlaybackMode.EnterLoop && loopFrames.Length > 0)
                {
                    frames = loopFrames;
                    mode = PlaybackMode.Loop;
                }
                else
                {
                    ReleaseNow();
                    return;
                }
            }

            SetVisible(true);
            ApplyFrame(frames[0]);
        }

        private void Tick(float deltaTime)
        {
            if (mode == PlaybackMode.None || frames == null || frames.Length <= 0)
            {
                return;
            }

            frameAccumulator += Mathf.Max(0f, deltaTime) * framesPerSecond;
            int frameSteps = Mathf.FloorToInt(frameAccumulator);
            if (frameSteps <= 0)
            {
                return;
            }

            frameAccumulator -= frameSteps;
            frameIndex += frameSteps;
            if (mode == PlaybackMode.Loop)
            {
                frameIndex %= frames.Length;
                ApplyFrame(frames[frameIndex]);
                return;
            }

            if (frameIndex < frames.Length)
            {
                ApplyFrame(frames[frameIndex]);
                return;
            }

            if (mode == PlaybackMode.EnterLoop && loopFrames != null && loopFrames.Length > 0)
            {
                frames = loopFrames;
                mode = PlaybackMode.Loop;
                frameIndex %= frames.Length;
                ApplyFrame(frames[frameIndex]);
                return;
            }

            if (mode == PlaybackMode.Once && holdLastFrame)
            {
                frameIndex = frames.Length - 1;
                frameAccumulator = 0f;
                mode = PlaybackMode.None;
                ApplyFrame(frames[frameIndex]);
                return;
            }

            ReleaseNow();
        }

        private void EnsureSpriteRenderer()
        {
            if (spriteRenderer == null)
            {
                spriteRenderer = GetComponent<SpriteRenderer>();
            }

            if (spriteRenderer == null)
            {
                spriteRenderer = gameObject.AddComponent<SpriteRenderer>();
            }
        }

        private void EnsureImage()
        {
            if (image == null)
            {
                image = GetComponent<Image>();
            }

            if (image == null)
            {
                image = gameObject.AddComponent<Image>();
            }

            image.preserveAspect = true;
            image.raycastTarget = false;
        }

        private void ApplyFrame(Sprite sprite)
        {
            if (spriteRenderer != null && spriteRenderer.enabled)
            {
                spriteRenderer.sprite = sprite;
            }

            if (image != null && image.enabled)
            {
                image.sprite = sprite;
            }
        }

        private void SetVisible(bool visible)
        {
            if (spriteRenderer != null)
            {
                spriteRenderer.enabled = visible && image == null;
            }

            if (image != null)
            {
                image.enabled = visible;
            }
        }
    }
}
