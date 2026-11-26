using System;
using MiniGameKit;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation
{
    /// <summary>One static square mesh, animated from actual sound envelopes without rebuilding the Canvas.</summary>
    [AddComponentMenu("")]
    public sealed class RotationSoundReactiveGraphic : MaskableGraphic
    {
        private static readonly Color DefaultSkyTop = new Color(22f / 255f, 141f / 255f, 242f / 255f, 1);
        private static readonly Color DefaultSkyBottom = new Color(79f / 255f, 215f / 255f, 251f / 255f, 1);
        [SerializeField] private Color skyTop = DefaultSkyTop;
        [SerializeField] private Color skyBottom = DefaultSkyBottom;
        private const int Columns = 9, Rows = 14, VoiceCount = 8;
        private const float ColumnDelay = .035f;
        private static readonly int Levels0 = Shader.PropertyToID("_Levels0");
        private static readonly int Levels1 = Shader.PropertyToID("_Levels1");
        private static readonly int Levels2 = Shader.PropertyToID("_Levels2");
        private struct Voice
        {
            internal byte[] Envelope;
            internal double Start;
            internal float Gain, Pitch;
        }
        private readonly Voice[] voices = new Voice[VoiceCount];
        private readonly float[] levels = new float[Columns];
        private Material source, animated;
        private bool moving, paused, runtimeActive;
        private int activeSkyTheme;
        private string activeSkyTopColor = string.Empty, activeSkyBottomColor = string.Empty;
        private Color? themeTop, themeBottom;

        public void SetSkyTheme(int theme, string topColor = null, string bottomColor = null)
        {
            topColor = topColor ?? string.Empty;
            bottomColor = bottomColor ?? string.Empty;
            if (activeSkyTheme == theme && activeSkyTopColor == topColor && activeSkyBottomColor == bottomColor) return;
            bool custom = topColor.Length > 0 || bottomColor.Length > 0;
            Color top = default, bottom = default;
            if (custom && (!ColorUtility.TryParseHtmlString(topColor, out top) || !ColorUtility.TryParseHtmlString(bottomColor, out bottom)))
                throw new FormatException("背景渐变的上端和下端颜色无效。");
            activeSkyTheme = theme;
            activeSkyTopColor = topColor;
            activeSkyBottomColor = bottomColor;
            if (custom)
            {
                top.a = bottom.a = 1f;
                themeTop = top;
                themeBottom = bottom;
            }
            else if (theme >= 1 && theme <= 3)
            {
                GetSkyThemeColors(theme, out top, out bottom);
                themeTop = top;
                themeBottom = bottom;
            }
            else
            {
                themeTop = null;
                themeBottom = null;
            }
            SetVerticesDirty();
        }

        public static void GetSkyThemeColors(int theme, out Color top, out Color bottom)
        {
            switch (theme)
            {
                case 1:
                    top = new Color(11f / 255f, 148f / 255f, 144f / 255f, 1f);
                    bottom = new Color(96f / 255f, 228f / 255f, 196f / 255f, 1f);
                    break;
                case 2:
                    top = new Color(188f / 255f, 68f / 255f, 130f / 255f, 1f);
                    bottom = new Color(252f / 255f, 152f / 255f, 186f / 255f, 1f);
                    break;
                case 3:
                    top = new Color(64f / 255f, 44f / 255f, 156f / 255f, 1f);
                    bottom = new Color(152f / 255f, 108f / 255f, 246f / 255f, 1f);
                    break;
                default:
                    top = DefaultSkyTop;
                    bottom = DefaultSkyBottom;
                    break;
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            raycastTarget = false;
            // Prefab contents can be enabled even while the Editor is in Play mode.
            // Only scene instances belonging to the playing world may animate.
            runtimeActive = Application.IsPlaying(gameObject);
            paused = false;
            ResetMotion();
            if (runtimeActive) RuntimeAudio.OneShotPlayed += OnSoundPlayed;
        }

        protected override void OnDisable()
        {
            RuntimeAudio.OneShotPlayed -= OnSoundPlayed;
            runtimeActive = false;
            // Clear the renderer and stencil copy before destroying their source.
            base.OnDisable();
            ReleaseAnimatedMaterial();
            ResetMotion();
        }

        public override Material GetModifiedMaterial(Material baseMaterial)
        {
            if (!runtimeActive || !IsActive()) return base.GetModifiedMaterial(baseMaterial);
            if (animated == null || source != baseMaterial)
            {
                ReleaseAnimatedMaterial();
                source = baseMaterial;
                animated = new Material(baseMaterial) { hideFlags = HideFlags.DontSave };
                WriteLevels(animated);
            }
            // Never assign the temporary copy to material / m_Material: those are
            // serialized into the prefab. Keep normal UGUI stencil processing.
            return base.GetModifiedMaterial(animated);
        }

        private void ReleaseAnimatedMaterial()
        {
            StencilMaterial.Remove(m_MaskMaterial);
            m_MaskMaterial = null;
            if (animated != null)
            {
                if (Application.isPlaying) Destroy(animated); else DestroyImmediate(animated);
            }
            source = animated = null;
        }

        private void OnApplicationPause(bool value)
        {
            paused = value;
            if (value) ResetMotion();
        }

        private void OnSoundPlayed(AudioClip clip, float gain, float pitch)
        {
            if (!runtimeActive || paused || clip == null || gain <= 0 || pitch <= 0
                || !RotationSoundEnvelopeData.TryGet(clip.name, out var envelope)) return;
            int slot = 0;
            for (int i = 0; i < voices.Length; i++)
            {
                if (voices[i].Envelope == null) { slot = i; break; }
                if (voices[i].Start < voices[slot].Start) slot = i;
            }
            voices[slot] = new Voice { Envelope = envelope, Start = Time.unscaledTimeAsDouble, Gain = gain, Pitch = pitch };
            moving = true;
        }

        private void Update()
        {
            if (!moving || paused || animated == null) return;
            float master = RuntimeAudio.SoundEffectsOutputVolume;
            if (master <= 0) { ResetMotion(); return; }
            double now = Time.unscaledTimeAsDouble;
            bool active = false, changed = false, settling = false;
            for (int i = 0; i < voices.Length; i++)
            {
                var voice = voices[i];
                if (voice.Envelope == null) continue;
                if ((now - voice.Start - ColumnDelay * (Columns - 1)) * voice.Pitch
                    >= (float)voice.Envelope.Length / RotationSoundEnvelopeData.SampleRate)
                    voices[i].Envelope = null;
                else active = true;
            }
            for (int column = 0; column < Columns; column++)
            {
                float energy = 0;
                for (int i = 0; i < voices.Length; i++)
                {
                    var voice = voices[i];
                    if (voice.Envelope == null) continue;
                    float time = (float)(now - voice.Start - column * ColumnDelay) * voice.Pitch;
                    if (time < 0) continue;
                    float sample = time * RotationSoundEnvelopeData.SampleRate;
                    int index = (int)sample;
                    if (index >= voice.Envelope.Length) continue;
                    float a = voice.Envelope[index];
                    float b = index + 1 < voice.Envelope.Length ? voice.Envelope[index + 1] : 0;
                    float amplitude = Mathf.Lerp(a, b, sample - index) / 255f * voice.Gain;
                    energy += amplitude * amplitude;
                }
                float target = Mathf.Clamp01(Mathf.Sqrt(energy) * master * 5f);
                float next = Mathf.MoveTowards(levels[column], target,
                    Time.unscaledDeltaTime * (target > levels[column] ? 12f : 2.5f));
                changed |= next != levels[column];
                settling |= next > 0;
                levels[column] = next;
            }
            if (changed) UploadLevels();
            moving = active || settling;
        }

        private void ResetMotion()
        {
            for (int i = 0; i < voices.Length; i++) voices[i] = default;
            for (int i = 0; i < levels.Length; i++) levels[i] = 0;
            moving = false;
            UploadLevels();
        }

        private void UploadLevels()
        {
            if (animated == null) return;
            WriteLevels(animated);
            // UI masks can cache a stencil copy of the material.
            Material masked = materialForRendering;
            if (masked != animated) WriteLevels(masked);
        }

        private void WriteLevels(Material target)
        {
            Vector4 a = new Vector4(levels[0], levels[1], levels[2], levels[3]);
            Vector4 b = new Vector4(levels[4], levels[5], levels[6], levels[7]);
            Vector4 c = new Vector4(levels[8], 0, 0, 0);
            target.SetVector(Levels0, a); target.SetVector(Levels1, b); target.SetVector(Levels2, c);
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = rectTransform.rect;
            float split = Mathf.Lerp(rect.yMin, rect.yMax, .7f);
            AddSky(mesh, rect.xMin, rect.xMax, rect.yMin, split, (themeBottom ?? skyBottom) * color, (themeTop ?? skyTop) * color);
            AddSky(mesh, rect.xMin, rect.xMax, split, rect.yMax, (themeTop ?? skyTop) * color, (themeTop ?? skyTop) * color);
            float pitch = rect.width / Columns, size = pitch * .64f, half = size * .5f;
            float top = Mathf.Min(rect.height * .65f, pitch * Rows);
            float step = top / Rows;
            for (int row = 0; row < Rows; row++)
                for (int column = 0; column < Columns; column++)
                {
                    uint hash = (uint)(column * 73 + row * 151 + 19);
                    hash ^= hash << 13; hash ^= hash >> 17; hash ^= hash << 5;
                    if (hash % 100 > 72 - row * 3) continue;
                    float x = rect.xMin + (column + .3f) * pitch;
                    float y = rect.yMin + (row + .3f) * step;
                    Color tint = color;
                    tint.a *= Mathf.Lerp(.15f, .08f, (float)row / (Rows - 1));
                    Vector2 data = new Vector2(column, row);
                    int start = mesh.currentVertCount;
                    mesh.AddVert(new Vector3(x - half, y - half), tint, data);
                    mesh.AddVert(new Vector3(x - half, y + half), tint, data);
                    mesh.AddVert(new Vector3(x + half, y + half), tint, data);
                    mesh.AddVert(new Vector3(x + half, y - half), tint, data);
                    mesh.AddTriangle(start, start + 1, start + 2); mesh.AddTriangle(start, start + 2, start + 3);
                }
        }

        private static void AddSky(VertexHelper mesh, float left, float right, float bottom, float top, Color low, Color high)
        {
            int start = mesh.currentVertCount;
            Vector2 data = new Vector2(-1, 0);
            mesh.AddVert(new Vector3(left, bottom), low, data);
            mesh.AddVert(new Vector3(left, top), high, data);
            mesh.AddVert(new Vector3(right, top), high, data);
            mesh.AddVert(new Vector3(right, bottom), low, data);
            mesh.AddTriangle(start, start + 1, start + 2); mesh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
