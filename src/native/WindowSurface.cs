using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

namespace Nut65Desk
{
    // Common premultiplied buffer, brightness transform and layered HWND for both display modes.
    internal abstract class WindowSurface : IDisposable
    {
        public readonly int Width, Height;
        protected readonly byte[] pixels;
        private byte[] adjustedPixels;
        private ushort[] gains;
        private int brightness = 100;
        private Dib source, preview;
        internal TypingPaws Paws;
        protected WindowSurface(int width, int height)
        {
            Width = width; Height = height;
            pixels = new byte[checked(width * height * 4)];
        }
        public abstract bool SetFrame(int key, int frame);
        protected virtual void PreparePixels() { }
        public int Brightness
        {
            get { return brightness; }
            set
            {
                if (value < 50 || value > 200) throw new ArgumentOutOfRangeException("value");
                if (value == brightness) return;
                if (value != 100)
                {
                    if (adjustedPixels == null) adjustedPixels = new byte[pixels.Length];
                    if (gains == null) gains = new ushort[256 * 256];
                    // A shared RGB gain retains hue. Roll off toward white to preserve highlights.
                    // For premultiplied RGB, peak / alpha is the original peak channel intensity.
                    int rolloff = Math.Max(0, value - 100);
                    for (int alpha = 1; alpha <= 255; alpha++)
                    {
                        int numerator = 256 * value * alpha;
                        for (int peak = 0; peak <= alpha; peak++)
                        {
                            int denominator = 100 * alpha + rolloff * peak;
                            gains[(alpha << 8) + peak] = (ushort)((numerator + denominator / 2) / denominator);
                        }
                    }
                    AdjustPixels(0, pixels.Length);
                }
                brightness = value;
            }
        }

        protected void AdjustPixels(int offset, int count)
        {
            int end = offset + count;
            for (int i = offset; i < end; i += 4)
            {
                int b = pixels[i], g = pixels[i + 1], r = pixels[i + 2], a = pixels[i + 3];
                int gain = gains[(a << 8) + Math.Max(r, Math.Max(g, b))];
                adjustedPixels[i]     = (byte)((b * gain + 128) >> 8);
                adjustedPixels[i + 1] = (byte)((g * gain + 128) >> 8);
                adjustedPixels[i + 2] = (byte)((r * gain + 128) >> 8);
                adjustedPixels[i + 3] = (byte)a;
            }
        }

        public void Present(IntPtr hwnd, Point location)
        {
            Present(hwnd, location, new Size(Width, Height));
        }

        // Only the currently visible frame needs to be resized during a drag.
        // Both DIBs contain premultiplied alpha, including the open key gaps.
        public void Present(IntPtr hwnd, Point location, Size size)
        {
            PreparePixels();
            if (source == null) source = new Dib(new Size(Width, Height));
            Marshal.Copy(brightness == 100 ? pixels : adjustedPixels, 0, source.Bits, pixels.Length);
            // Keep the keyboard and its idle/lighting caches clean. Composite on the presentation copy.
            if (Paws != null)
                using (var frame = source.AsBitmap()) Paws.Paint(frame);
            var displayed = source;
            if (size != source.Size)
            {
                if (preview == null || preview.Size != size)
                {
                    var replacement = new Dib(size);
                    if (preview != null) preview.Dispose();
                    preview = replacement;
                }
                using (var from = source.AsBitmap())
                using (var to = preview.AsBitmap())
                using (var g = Graphics.FromImage(to))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.InterpolationMode = InterpolationMode.Bilinear;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(from, new Rectangle(Point.Empty, size), 0, 0, Width, Height, GraphicsUnit.Pixel);
                }
                displayed = preview;
            }
            else if (preview != null) { preview.Dispose(); preview = null; }
            displayed.Present(hwnd, location);
        }

        public void Save(string path)
        {
            using (var image = Snapshot()) image.Save(path, ImageFormat.Png);
        }

        internal Bitmap Snapshot()
        {
            PreparePixels();
            var image = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            try
            {
                var rect = new Rectangle(0, 0, Width, Height);
                var data = image.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                try { Marshal.Copy(brightness == 100 ? pixels : adjustedPixels, 0, data.Scan0, pixels.Length); }
                finally { image.UnlockBits(data); }
                if (Paws != null) Paws.Paint(image);
                return image;
            }
            catch { image.Dispose(); throw; }
        }

        public void Dispose()
        {
            if (preview != null) preview.Dispose();
            if (source != null) source.Dispose();
            Paws = null;
        }

        internal sealed class Dib : IDisposable
        {
            public readonly Size Size;
            public readonly IntPtr DC, Bits;
            private IntPtr bitmap, previous;
            public Dib(Size size)
            {
                Size = size;
                DC = CreateCompatibleDC(IntPtr.Zero);
                var info = new BitmapInfo { size = 40, width = size.Width, height = -size.Height, planes = 1, bpp = 32 };
                if (DC != IntPtr.Zero) bitmap = CreateDIBSection(DC, ref info, 0, out Bits, IntPtr.Zero, 0);
                if (bitmap != IntPtr.Zero) previous = SelectObject(DC, bitmap);
                if (Bits == IntPtr.Zero || previous == IntPtr.Zero || previous == new IntPtr(-1))
                {
                    var error = new Win32Exception(Marshal.GetLastWin32Error());
                    if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
                    if (DC != IntPtr.Zero) DeleteDC(DC);
                    throw error;
                }
            }
            public Bitmap AsBitmap()
            {
                return new Bitmap(Size.Width, Size.Height, checked(Size.Width * 4), PixelFormat.Format32bppPArgb, Bits);
            }
            public void Present(IntPtr hwnd, Point location)
            {
                var size = Size;
                var src = Point.Empty;
                var blend = new BlendFunction { alpha = 255, format = 1 };
                if (!UpdateLayeredWindow(hwnd, IntPtr.Zero, ref location, ref size, DC, ref src, 0, ref blend, 2))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            public void Dispose()
            {
                if (bitmap == IntPtr.Zero) return;
                SelectObject(DC, previous);
                DeleteObject(bitmap);
                DeleteDC(DC);
                bitmap = IntPtr.Zero;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapInfo
        {
            public int size, width, height;
            public short planes, bpp;
            public int compression, imageSize, xppm, yppm, colorsUsed, importantColors;
            public int emptyColorTable;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BlendFunction { public byte op, flags, alpha, format; }
        [DllImport("gdi32.dll", SetLastError = true)] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll", SetLastError = true)] private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr screen, ref Point pos, ref Size size,
            IntPtr source, ref Point srcPos, uint keyColor, ref BlendFunction blend, uint flags);
    }
}
