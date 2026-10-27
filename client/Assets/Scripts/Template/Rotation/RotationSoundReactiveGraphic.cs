using MiniGameKit;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation
{
    /// <summary>One static square mesh, animated from actual sound envelopes without rebuilding the Canvas.</summary>
    [AddComponentMenu("")]
    public sealed class RotationSoundReactiveGraphic : MaskableGraphic
    {
        [SerializeField] private Color skyTop = new Color(22f / 255f, 141f / 255f, 242f / 255f, 1);
        [SerializeField] private Color skyBottom = new Color(79f / 255f, 215f / 255f, 251f / 255f, 1);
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
        private Material original, animated;
        private bool moving, paused;

        protected override void OnEnable()
        {
            base.OnEnable();
            raycastTarget = false;
            original = material;
            animated = new Material(original) { hideFlags = HideFlags.DontSave };
            material = animated;
            ResetMotion();
            RuntimeAudio.OneShotPlayed += OnSoundPlayed;
        }

        protected override void OnDisable()
        {
            RuntimeAudio.OneShotPlayed -= OnSoundPlayed;
            if (animated != null)
            {
                material = original;
                if (Application.isPlaying) Destroy(animated); else DestroyImmediate(animated);
            }
            original = animated = null;
            ResetMotion();
            base.OnDisable();
        }

        private void OnApplicationPause(bool value)
        {
            paused = value;
            if (value) ResetMotion();
        }

        private void OnSoundPlayed(AudioClip clip, float gain, float pitch)
        {
            if (paused || clip == null || gain <= 0 || pitch <= 0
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
            Vector4 a = new Vector4(levels[0], levels[1], levels[2], levels[3]);
            Vector4 b = new Vector4(levels[4], levels[5], levels[6], levels[7]);
            Vector4 c = new Vector4(levels[8], 0, 0, 0);
            animated.SetVector(Levels0, a); animated.SetVector(Levels1, b); animated.SetVector(Levels2, c);
            // UI masks can cache a stencil copy of the material.
            Material masked = materialForRendering;
            if (masked == animated) return;
            masked.SetVector(Levels0, a); masked.SetVector(Levels1, b); masked.SetVector(Levels2, c);
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = rectTransform.rect;
            float split = Mathf.Lerp(rect.yMin, rect.yMax, .7f);
            AddSky(mesh, rect.xMin, rect.xMax, rect.yMin, split, skyBottom * color, skyTop * color);
            AddSky(mesh, rect.xMin, rect.xMax, split, rect.yMax, skyTop * color, skyTop * color);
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
