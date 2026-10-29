using System;
using System.Collections.Generic;
using System.Linq;
using Rotation.Levels;

namespace Rotation.LevelEditor
{
    public static partial class RotationContourGenerator
    {
        [Serializable]
        public sealed class ImageOptions
        {
            public double Tolerance = 22, Span = 11, FillThreshold = .35, OffsetX, OffsetY;
            public bool AutoBackground = true, Invert, Outline, FilterNoise = true;
            public bool ExtractColors, FillEnclosedBackground;
            public int BackgroundR = 255, BackgroundG = 255, BackgroundB = 255, SampleResolution = 5;
            // 0 none, 1 union, 2 left, 3 right
            public int Symmetry;
        }
        public sealed class ImageResult
        {
            public RotationCell[] Cells = Array.Empty<RotationCell>();
            public RotationColorTarget[] ColorTargets = Array.Empty<RotationColorTarget>();
            public int BackgroundR, BackgroundG, BackgroundB, ForegroundPixels;
            public int MinX, MinY, Width, Height;
        }

        /// <summary>RGBA rows run top-to-bottom, as in Canvas ImageData. Does not depend on Texture2D readability.</summary>
        public static ImageResult ProcessImage(byte[] rgba, int width, int height, ImageOptions options = null)
        {
            if (rgba == null || width <= 0 || height <= 0 || (long)width * height * 4 != rgba.Length) throw new ArgumentException("RGBA图片尺寸无效");
            var o = options ?? new ImageOptions(); var result = new ImageResult { BackgroundR = o.BackgroundR, BackgroundG = o.BackgroundG, BackgroundB = o.BackgroundB };
            if (o.AutoBackground)
            {
                long r = 0, g = 0, b = 0; int samples = 0;
                Action<int, int> sample = (x, y) => { int k = (y * width + x) * 4; if (rgba[k + 3] < 50) return; r += rgba[k]; g += rgba[k + 1]; b += rgba[k + 2]; samples++; };
                for (int x = 0; x < width; x += Math.Max(1, width / 12)) { sample(x, 0); sample(x, height - 1); }
                for (int y = 0; y < height; y += Math.Max(1, height / 12)) { sample(0, y); sample(width - 1, y); }
                result.BackgroundR = samples == 0 ? 255 : Round((double)r / samples);
                result.BackgroundG = samples == 0 ? 255 : Round((double)g / samples);
                result.BackgroundB = samples == 0 ? 255 : Round((double)b / samples);
            }
            var fg = new bool[width * height]; int minX = width, maxX = -1, minY = height, maxY = -1;
            double maxDistance = o.Tolerance / 100 * 255;
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            {
                int k = (y * width + x) * 4; if (rgba[k + 3] < 50) continue;
                int dr = rgba[k] - result.BackgroundR, dg = rgba[k + 1] - result.BackgroundG, db = rgba[k + 2] - result.BackgroundB;
                bool foreground = Math.Sqrt(.299 * dr * dr + .587 * dg * dg + .114 * db * db) > maxDistance;
                if (o.Invert) foreground = !foreground;
                if (!foreground) continue;
                fg[y * width + x] = true; result.ForegroundPixels++;
                minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
            }
            if (maxX < minX) return result;
            result.MinX = minX; result.MinY = minY; result.Width = maxX - minX + 1; result.Height = maxY - minY + 1;
            double cx = minX + result.Width / 2d, cy = minY + result.Height / 2d;
            double scale = Math.Max(3, Math.Min(13, o.Span == 0 ? 11 : o.Span)) / Math.Max(result.Width, result.Height);
            int resolution = Math.Max(3, Math.Min(9, o.SampleResolution));
            var filled = new HashSet<RotationCell>();
            var colors = new Dictionary<RotationCell, string>();
            for (int y = -6; y <= 6; y++) for (int x = -6; x <= 6; x++)
            {
                if (x == 0 && y == 0) continue;
                double ix = cx + (x - o.OffsetX) / scale, iy = cy - (y - o.OffsetY) / scale; int hits = 0, count = 0;
                var votes = new Dictionary<string, int>(StringComparer.Ordinal);
                for (int sy = 0; sy < resolution; sy++)
                {
                    int py = Round(iy + ((sy + .5) / resolution - .5) / scale); if (py < 0 || py >= height) continue;
                    for (int sx = 0; sx < resolution; sx++)
                    {
                        int px = Round(ix + ((sx + .5) / resolution - .5) / scale); if (px < 0 || px >= width) continue;
                        count++; if (fg[py * width + px]) hits++;
                        int pixel = (py * width + px) * 4;
                        if (o.ExtractColors && fg[py * width + px] && rgba[pixel + 3] >= 50)
                        {
                            string color = ImageColorId(rgba[pixel], rgba[pixel + 1], rgba[pixel + 2]);
                            if (color != null) votes[color] = votes.TryGetValue(color, out int n) ? n + 1 : 1;
                        }
                    }
                }
                var cell = new RotationCell(x, y);
                if ((count == 0 ? 0 : (double)hits / count) >= (o.FillThreshold == 0 ? .35 : o.FillThreshold)) filled.Add(cell);
                if (votes.Count > 0)
                {
                    var dominant = votes.OrderByDescending(v => v.Value).ThenBy(v => v.Key, StringComparer.Ordinal).First();
                    if (dominant.Value >= hits * .35) colors[cell] = dominant.Key;
                }
            }
            // This option works on the sampled grid, closing bead holes/gaps while retaining the original default.
            if (o.FillEnclosedBackground) FillEnclosedCells(filled);
            var processed = filled;
            if (o.Outline) processed = new HashSet<RotationCell>(filled.Where(c => Directions.Any(d => !filled.Contains(Add(c, d)))));
            if (o.Symmetry != 0)
            {
                var symmetric = o.Symmetry == 1 ? new HashSet<RotationCell>(processed) : new HashSet<RotationCell>();
                foreach (var c in processed)
                {
                    if (o.Symmetry == 1 || o.Symmetry == 2 && c.x <= 0 || o.Symmetry == 3 && c.x >= 0)
                    { symmetric.Add(c); symmetric.Add(new RotationCell(-c.x, c.y)); }
                }
                processed = symmetric;
                if (o.ExtractColors)
                {
                    var mirrored = new Dictionary<RotationCell, string>(colors);
                    foreach (var c in symmetric)
                    {
                        var source = new RotationCell(o.Symmetry == 2 ? -Math.Abs(c.x) : Math.Abs(c.x), c.y);
                        if (o.Symmetry == 1) source = colors.ContainsKey(c) ? c : new RotationCell(-c.x, c.y);
                        if (colors.TryGetValue(source, out string color)) mirrored[c] = color;
                        else mirrored.Remove(c);
                    }
                    colors = mirrored;
                }
            }
            if (o.FilterNoise && processed.Count > 2)
            {
                var cleaned = new HashSet<RotationCell>();
                foreach (var c in processed)
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                        if ((dx != 0 || dy != 0) && processed.Contains(new RotationCell(c.x + dx, c.y + dy))) cleaned.Add(c);
                processed = cleaned;
            }
            result.Cells = Sanitize(processed);
            if (o.ExtractColors) result.ColorTargets = result.Cells.Where(colors.ContainsKey)
                .Select(c => new RotationColorTarget { x = c.x, y = c.y, color = colors[c] }).ToArray();
            return result;
        }

        /// <summary>Quantize image hues to the seven playable colors; neutral outlines and highlights are unrestricted.</summary>
        public static string ImageColorId(byte r, byte g, byte b)
        {
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), delta = max - min;
            if (max < 65 || delta / max < .22) return null;
            double hue = max == r ? (g - b) / delta : max == g ? 2 + (b - r) / delta : 4 + (r - g) / delta;
            hue = (hue * 60 + 360) % 360;
            if (hue < 15 || hue >= 300) return "Z";
            if (hue < 45) return "L";
            if (hue < 70) return "O";
            if (hue < 165) return "S";
            if (hue < 195) return "I";
            if (hue < 255) return "J";
            return "T";
        }

        private static void FillEnclosedCells(HashSet<RotationCell> cells)
        {
            var outside = new HashSet<RotationCell>(); var queue = new Queue<RotationCell>();
            void AddOutside(RotationCell c)
            {
                if (Math.Abs(c.x) > 6 || Math.Abs(c.y) > 6 || c.x == 0 && c.y == 0 || cells.Contains(c) || !outside.Add(c)) return;
                queue.Enqueue(c);
            }
            for (int i = -6; i <= 6; i++)
            {
                AddOutside(new RotationCell(i, -6)); AddOutside(new RotationCell(i, 6));
                AddOutside(new RotationCell(-6, i)); AddOutside(new RotationCell(6, i));
            }
            while (queue.Count != 0) { var c = queue.Dequeue(); foreach (var d in Directions) AddOutside(Add(c, d)); }
            for (int y = -6; y <= 6; y++) for (int x = -6; x <= 6; x++)
            {
                var c = new RotationCell(x, y); if ((x != 0 || y != 0) && !outside.Contains(c)) cells.Add(c);
            }
        }
    }
    internal static class RotationImageResampler
    {
        // Pixel-center bilinear sampling in premultiplied alpha, with top-down rows throughout.
        internal static byte[] Resize(byte[] source, int sw, int sh, int tw, int th)
        {
            if (source == null || sw <= 0 || sh <= 0 || tw <= 0 || th <= 0 || (long)sw * sh * 4 != source.Length) throw new ArgumentException("图片尺寸无效");
            if (sw == tw && sh == th) return (byte[])source.Clone();
            var result = new byte[checked(tw * th * 4)];
            for (int y = 0; y < th; y++) for (int x = 0; x < tw; x++)
            {
                double sx = (x + .5) * sw / tw - .5, sy = (y + .5) * sh / th - .5;
                int x0 = (int)Math.Floor(sx), y0 = (int)Math.Floor(sy); double fx = sx - x0, fy = sy - y0;
                double a = 0, r = 0, g = 0, b = 0;
                for (int dy = 0; dy < 2; dy++) for (int dx = 0; dx < 2; dx++)
                {
                    int px = Math.Max(0, Math.Min(sw - 1, x0 + dx)), py = Math.Max(0, Math.Min(sh - 1, y0 + dy));
                    int k = (py * sw + px) * 4; double weight = (dx == 0 ? 1 - fx : fx) * (dy == 0 ? 1 - fy : fy), alpha = source[k + 3] * weight;
                    a += alpha; r += source[k] * alpha; g += source[k + 1] * alpha; b += source[k + 2] * alpha;
                }
                int target = (y * tw + x) * 4;
                if (a > 0) { result[target] = Round(r / a); result[target + 1] = Round(g / a); result[target + 2] = Round(b / a); }
                result[target + 3] = Round(a);
            }
            return result;
        }
        private static byte Round(double value) => (byte)Math.Max(0, Math.Min(255, Math.Floor(value + .5)));
    }
}
