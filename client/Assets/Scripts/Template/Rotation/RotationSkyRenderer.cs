using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation
{
    /// <summary>Renders an HTML background into a small, smoothly filtered buffer while its page is visible.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Image))]
    public sealed class RotationSkyRenderer : MonoBehaviour
    {
        [SerializeField] private Image image;
        [SerializeField] private Material backgroundMaterial;
        [SerializeField] private Material displayMaterial;
        [SerializeField] private bool renderStars;
        [SerializeField, Range(128, 1024)] private int maximumDimension = 512;
        [SerializeField, Range(10, 60)] private int framesPerSecond = 30;

        private static readonly int SkyTexture = Shader.PropertyToID("_SkyTex");
        private static readonly int Resolution = Shader.PropertyToID("_Resolution");
        private static readonly int MotionTime = Shader.PropertyToID("_MotionTime");
        private static readonly int SkyYaw = Shader.PropertyToID("_SkyYaw");
        private static readonly int SkyProjection = Shader.PropertyToID("_SkyProjection");
        private static readonly int StarOpacity = Shader.PropertyToID("_StarOpacity");
        private Material field, display, previousMaterial;
        private RenderTexture target;
        private double nextFrame, starReadyTime;
        private float fieldOfView, yawSpeed;
        private Coroutine starWarmup;
        private static Mesh starMesh;
        private static float starFieldOfView, starSaturation;
        private static bool starGamma;

        private void OnEnable()
        {
            if (image == null || backgroundMaterial == null || displayMaterial == null)
                throw new InvalidOperationException("RotationSkyRenderer requires its Image, background and display materials.");
            field = new Material(backgroundMaterial) { hideFlags = HideFlags.DontSave };
            if (renderStars)
            {
                fieldOfView = field.GetFloat("_FieldOfView");
                yawSpeed = field.GetFloat("_RotationSpeed");
                float saturation = field.GetFloat("_Saturation");
                bool gamma = QualitySettings.activeColorSpace == ColorSpace.Gamma;
                if (starMesh != null && (!Mathf.Approximately(starFieldOfView, fieldOfView)
                    || !Mathf.Approximately(starSaturation, saturation) || starGamma != gamma))
                { Dispose(starMesh); starMesh = null; }
                starReadyTime = Time.unscaledTimeAsDouble - .25;
                if (starMesh == null) starWarmup = StartCoroutine(BuildStars(fieldOfView, saturation, gamma));
                float brightness = field.GetFloat("_Brightness");
                field.SetVector("_BaseLinear", SkyColor(field.GetColor("_Base").linear, saturation, brightness));
                field.SetVector("_BlueLinear", SkyColor(field.GetColor("_Blue").linear, saturation, brightness));
                field.SetVector("_CloudLinear", SkyColor(field.GetColor("_Cloud").linear, saturation, brightness));
                field.SetVector("_GreenLinear", SkyColor(new Color(.4f,.72f,.26f), saturation, brightness));
            }
            display = new Material(displayMaterial) { hideFlags = HideFlags.DontSave };
            previousMaterial = image.material;
            image.material = display;
            nextFrame = 0f;
        }

        private void LateUpdate()
        {
            if (!image.isActiveAndEnabled || image.canvasRenderer.cull
                || image.canvasRenderer.GetInheritedAlpha() <= 0f) return;
            int screenWidth = Mathf.Max(1, Screen.width), screenHeight = Mathf.Max(1, Screen.height);
            float scale = Mathf.Min(1f, (float)maximumDimension / Mathf.Max(screenWidth, screenHeight));
            int width = Mathf.Max(1, Mathf.RoundToInt(screenWidth * scale));
            int height = Mathf.Max(1, Mathf.RoundToInt(screenHeight * scale));
            bool resized = target == null || target.width != width || target.height != height;
            if (resized)
            {
                ReleaseTarget();
                target = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
                {
                    name = "Rotation HTML Background",
                    hideFlags = HideFlags.DontSave,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    useMipMap = false,
                    autoGenerateMips = false,
                    antiAliasing = 1
                };
                target.Create();
                display.SetTexture(SkyTexture, target);
                // StencilMaterial may cache its own copy of the display material.
                image.materialForRendering.SetTexture(SkyTexture, target);
                image.SetMaterialDirty();
                field.SetVector(Resolution, new Vector4(screenWidth, screenHeight, 0f, 0f));
                if (renderStars)
                {
                    float tangent = Mathf.Tan(fieldOfView * Mathf.Deg2Rad * .5f);
                    float horizontal = tangent * screenWidth / screenHeight;
                    field.SetVector(SkyProjection, new Vector4(1f / horizontal, 1f / tangent, horizontal, tangent));
                }
            }
            double now = Time.unscaledTimeAsDouble;
            // Keep a fixed cadence instead of moving the deadline to each rounded display frame.
            // A short tolerance absorbs clock rounding without alternating two/three-frame gaps.
            if (!resized && now + .0001 < nextFrame) return;
            double interval = 1d / framesPerSecond;
            nextFrame = resized || now - nextFrame > interval ? now + interval : nextFrame + interval;
            field.SetFloat(MotionTime, (float)now);
            if (renderStars)
            {
                double angle = now * yawSpeed;
                field.SetVector(SkyYaw, new Vector4((float)Math.Sin(angle), (float)Math.Cos(angle), 0, 0));
                field.SetFloat(StarOpacity, Mathf.Clamp01((float)((now - starReadyTime) / .25)));
            }
            RenderTexture previousTarget = RenderTexture.active;
            try
            {
                Graphics.Blit(null, target, field, 0);
                if (renderStars && starMesh != null)
                {
                    Graphics.SetRenderTarget(target);
                    if (field.SetPass(1)) Graphics.DrawMeshNow(starMesh, Matrix4x4.identity);
                }
            }
            finally { RenderTexture.active = previousTarget; }
        }

        private void OnDisable()
        {
            if (starWarmup != null) { StopCoroutine(starWarmup); starWarmup = null; }
            if (image != null && image.material == display) image.material = previousMaterial;
            ReleaseTarget();
            Dispose(field);
            Dispose(display);
            field = display = previousMaterial = null;
        }

        private void ReleaseTarget()
        {
            if (target == null) return;
            target.Release();
            Dispose(target);
            target = null;
        }

        private static void Dispose(UnityEngine.Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) Destroy(value);
            else DestroyImmediate(value);
        }

        private void OnApplicationQuit()
        {
            Dispose(starMesh);
            starMesh = null;
        }

        // The camera only yaws: stars beyond its vertical field of view can never be visible.
        // Keep the original lattice/hash for every retained star. Spread first-time work over frames.
        private IEnumerator BuildStars(float fov, float saturation, bool gamma)
        {
            double limit = Math.Min(89, fov * .5 + 2) / 180;
            int firstRow = Math.Max(0, (int)Math.Ceiling((.5 - limit) * 128 - .5));
            int lastRow = Math.Min(127, (int)Math.Floor((.5 + limit) * 128 - .5));
            int capacity = (lastRow - firstRow + 1) * 256 / 10 + 64;
            var positions = new List<Vector3>(capacity * 4);
            var corners = new List<Vector2>(capacity * 4);
            var sizes = new List<Vector2>(capacity * 4);
            var phases = new List<Vector2>(capacity * 4);
            var colors = new List<Color32>(capacity * 4);
            var triangles = new List<int>(capacity * 6);
            Color32 blue = StarColor(new Color(.65f,.94f,1f), saturation, gamma);
            Color32 white = StarColor(Color.white, saturation, gamma);
            Color32 lime = StarColor(new Color(.68f,1f,.09f), saturation, gamma);
            var quad = new[] { new Vector2(-.5f,-.5f), new Vector2(.5f,-.5f),
                new Vector2(.5f,.5f), new Vector2(-.5f,.5f) };
            for (int row = firstRow; row <= lastRow; row++)
            {
                for (int column = 0; column < 256; column++)
                {
                    double seed = StarHash(column, row);
                    if (seed < .91) continue;
                    double kind = StarHash(column + 83, row + 83);
                    Color32 color = kind >= .94 ? lime : kind >= .65 ? white : blue;
                    double longitude = (column + .5) / 256 * Math.PI * 2 - Math.PI;
                    double latitude = (row + .5) / 128 * Math.PI - Math.PI / 2;
                    double latitudeCos = Math.Cos(latitude);
                    var center = new Vector3((float)(Math.Sin(longitude) * latitudeCos * 5),
                        (float)(Math.Sin(latitude) * 5), (float)(-Math.Cos(longitude) * latitudeCos * 5));
                    float size = (float)(20 * Math.PI / 256 * (kind >= .88 ? .3 : .15));
                    var phase = new Vector2((float)(seed * 71), (float)(.65 + StarHash(column + 41, row + 41) * .8));
                    int first = positions.Count;
                    for (int corner = 0; corner < 4; corner++)
                    {
                        positions.Add(center); corners.Add(quad[corner]);
                        sizes.Add(new Vector2(size * (float)latitudeCos, size));
                        phases.Add(phase); colors.Add(color);
                    }
                    triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);
                    triangles.Add(first); triangles.Add(first + 2); triangles.Add(first + 3);
                }
                if ((row - firstRow + 1) % 4 == 0) yield return null;
            }
            var mesh = new Mesh { name = "Rotation HTML Stars", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(positions); mesh.SetUVs(0, corners); mesh.SetUVs(1, sizes);
            mesh.SetUVs(2, phases); mesh.SetColors(colors); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds(); mesh.UploadMeshData(true);
            starFieldOfView = fov; starSaturation = saturation; starGamma = gamma;
            starMesh = mesh;
            starReadyTime = Time.unscaledTimeAsDouble;
            starWarmup = null;
        }

        private static Color SkyColor(Color linear, float saturation, float brightness)
        {
            float gray = linear.r * .2126f + linear.g * .7152f + linear.b * .0722f;
            return new Color(Mathf.Lerp(gray, linear.r, saturation) * brightness,
                Mathf.Lerp(gray, linear.g, saturation) * brightness,
                Mathf.Lerp(gray, linear.b, saturation) * brightness, 1f);
        }

        private static Color32 StarColor(Color linear, float saturation, bool gamma)
        {
            Color color = SkyColor(linear, saturation, 1f);
            return gamma ? color.gamma : color;
        }

        private static double StarHash(double x, double y)
        {
            double a = Fraction(x * .1031), b = Fraction(y * .103), c = Fraction(x * .0973);
            double offset = a * (b + 33.33) + b * (a + 33.33) + c * (c + 33.33);
            a += offset; b += offset; c += offset;
            return Fraction((a + b) * c);
        }

        private static double Fraction(double value) { return value - Math.Floor(value); }
    }
}
