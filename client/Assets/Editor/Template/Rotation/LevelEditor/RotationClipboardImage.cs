using System;
using System.Runtime.InteropServices;

namespace Rotation.LevelEditor
{
    /// <summary>Editor-only clipboard bridge. Never frees clipboard-owned handles or keeps them locked.</summary>
    internal static class RotationClipboardImage
    {
        internal sealed class Image
        {
            public byte[] Encoded, Rgba;
            public int Width, Height;
        }
        public static bool TryRead(out Image image, out string error)
        {
            image = null;
#if UNITY_EDITOR_WIN
            if (!OpenClipboard(IntPtr.Zero)) { error = "剪贴板暂时被占用，请稍后再次粘贴"; return false; }
            try
            {
                uint png = RegisterClipboardFormat("PNG");
                var bytes = Copy(png);
                if (bytes != null && bytes.Length >= 8 && bytes[0] == 137 && bytes[1] == 80 && bytes[2] == 78 && bytes[3] == 71)
                { image = new Image { Encoded = bytes }; error = null; return true; }
                foreach (uint format in new uint[] { 17, 8 })
                {
                    bytes = Copy(format);
                    if (bytes == null) continue;
                    try { image = DecodeDib(bytes); error = null; return true; }
                    catch (FormatException) { /* A second clipboard format may have a supported layout. */ }
                }
                error = "剪贴板没有支持的图片，请先截图，或选择/拖入PNG、JPG文件"; return false;
            }
            catch (Exception e) { error = "读取剪贴板图片失败：" + e.Message; return false; }
            finally { CloseClipboard(); }
#else
            error = "截图粘贴仅支持Windows Unity Editor，请选择或拖入PNG、JPG文件";
            return false;
#endif
        }

        // Uncompressed 24/32-bit DIB and RGB bitfields from common Windows screenshot tools.
        // Returns top-down RGBA, including DIB row padding and signed height handling.
        internal static Image DecodeDib(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 40) throw new FormatException("DIB头不完整");
            uint header = BitConverter.ToUInt32(bytes, 0);
            if (header < 40 || header > bytes.Length) throw new FormatException("不支持的DIB头");
            int width = BitConverter.ToInt32(bytes, 4), signedHeight = BitConverter.ToInt32(bytes, 8);
            ushort planes = BitConverter.ToUInt16(bytes, 12), bits = BitConverter.ToUInt16(bytes, 14);
            uint compression = BitConverter.ToUInt32(bytes, 16), usedColors = BitConverter.ToUInt32(bytes, 32);
            long height = Math.Abs((long)signedHeight);
            if (width <= 0 || height <= 0 || (long)width * height > 16777216 || planes != 1 || (bits != 24 && bits != 32) || (compression != 0 && compression != 3 && compression != 6))
                throw new FormatException("仅支持24/32位RGB截图");
            int offset = (int)header;
            uint red = 0x00ff0000, green = 0x0000ff00, blue = 0x000000ff, alpha = 0;
            if (header >= 56)
            { red = BitConverter.ToUInt32(bytes, 40); green = BitConverter.ToUInt32(bytes, 44); blue = BitConverter.ToUInt32(bytes, 48); alpha = BitConverter.ToUInt32(bytes, 52); }
            else if (compression == 3 || compression == 6)
            {
                int masks = compression == 6 ? 16 : 12;
                if ((long)offset + masks > bytes.Length) throw new FormatException("DIB掩码不完整");
                red = BitConverter.ToUInt32(bytes, offset); green = BitConverter.ToUInt32(bytes, offset + 4); blue = BitConverter.ToUInt32(bytes, offset + 8);
                if (masks == 16) alpha = BitConverter.ToUInt32(bytes, offset + 12);
                offset += masks;
            }
            if (compression == 0) { red = 0x00ff0000; green = 0x0000ff00; blue = 0x000000ff; }
            if (red == 0 || green == 0 || blue == 0 || (red & green) != 0 || (red & blue) != 0 || (green & blue) != 0)
                throw new FormatException("DIB颜色掩码无效");
            long start = offset + (long)usedColors * 4;
            long stride = ((long)width * bits + 31) / 32 * 4;
            if (start > bytes.Length || start + stride * height > bytes.Length) throw new FormatException("DIB像素数据不完整");
            var rgba = new byte[width * (int)height * 4];
            bool anyAlpha = false;
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            {
                int source = (int)(start + (signedHeight > 0 ? height - 1 - y : y) * stride + x * (bits / 8));
                uint pixel = bits == 32 ? BitConverter.ToUInt32(bytes, source) : (uint)(bytes[source] | bytes[source + 1] << 8 | bytes[source + 2] << 16);
                int target = (y * width + x) * 4;
                rgba[target] = Channel(pixel, red); rgba[target + 1] = Channel(pixel, green); rgba[target + 2] = Channel(pixel, blue);
                rgba[target + 3] = alpha != 0 ? Channel(pixel, alpha) : bits == 32 ? (byte)(pixel >> 24) : (byte)255;
                anyAlpha |= rgba[target + 3] != 0;
            }
            // BI_RGB screenshots often use an unused, entirely zero fourth byte.
            if (alpha == 0 && !anyAlpha) for (int i = 3; i < rgba.Length; i += 4) rgba[i] = 255;
            return new Image { Rgba = rgba, Width = width, Height = (int)height };
        }
        private static byte Channel(uint pixel, uint mask)
        {
            if (mask == 0) return 0;
            int shift = 0; while ((mask & 1) == 0) { mask >>= 1; shift++; }
            if ((mask & (mask + 1)) != 0) throw new FormatException("不支持的DIB颜色掩码");
            return (byte)((((pixel >> shift) & mask) * 255UL + mask / 2UL) / mask);
        }
#if UNITY_EDITOR_WIN
        private static byte[] Copy(uint format)
        {
            if (format == 0 || !IsClipboardFormatAvailable(format)) return null;
            IntPtr handle = GetClipboardData(format); if (handle == IntPtr.Zero) return null;
            ulong length = GlobalSize(handle).ToUInt64(); if (length == 0 || length > 134217728) return null;
            IntPtr pointer = GlobalLock(handle); if (pointer == IntPtr.Zero) return null;
            try { var bytes = new byte[(int)length]; Marshal.Copy(pointer, bytes, 0, bytes.Length); return bytes; }
            finally { GlobalUnlock(handle); }
        }
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseClipboard();
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsClipboardFormatAvailable(uint format);
        [DllImport("user32.dll")] private static extern IntPtr GetClipboardData(uint format);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterClipboardFormat(string name);
        [DllImport("kernel32.dll")] private static extern UIntPtr GlobalSize(IntPtr handle);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr handle);
        [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GlobalUnlock(IntPtr handle);
#endif
    }
}
