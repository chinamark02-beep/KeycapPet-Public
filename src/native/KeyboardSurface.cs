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
    public sealed class KeySpec
    {
        public string code { get; set; }
        public int x { get; set; }
        public int y { get; set; }
        public int w { get; set; }
        public int h { get; set; }
    }

    public sealed class BoardLayout
    {
        public int width { get; set; }
        public int height { get; set; }
        public int frames { get; set; }
        public KeySpec[] keys { get; set; }
    }

    internal sealed class KeyboardArt : IDisposable
    {
        public readonly BoardLayout Layout;
        private readonly string assetDir;
        private readonly string renderer;
        private bool rendererUnavailable;
        private readonly Dictionary<string, VectorAtlas> atlases = new Dictionary<string, VectorAtlas>();

        public KeyboardArt(string assetDir, string rendererPath = null)
        {
            renderer = rendererPath ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "renderer", "resvg.exe");
            Layout = new JavaScriptSerializer().Deserialize<BoardLayout>(
                File.ReadAllText(Path.Combine(assetDir, "layout.json")));
            if (Layout == null || Layout.width <= 0 || Layout.height <= 0 ||
                Layout.frames < 2 || Layout.frames > 32 || Layout.keys == null || Layout.keys.Length == 0)
                throw new InvalidDataException("键盘布局尺寸或帧数无效。");
            HashSet<string> codes = new HashSet<string>(StringComparer.Ordinal);
            foreach (KeySpec key in Layout.keys)
            {
                if (key == null || String.IsNullOrEmpty(key.code) || !codes.Add(key.code) ||
                    key.x < 0 || key.y < 0 || key.w <= 0 || key.h <= 0 ||
                    (long)key.x + key.w > Layout.width || (long)key.y + key.h > Layout.height)
                    throw new InvalidDataException("键盘布局含有重复键位或越界区域。");
            }
            this.assetDir = assetDir;
        }

        private Bitmap RenderAtlas(string name, int width, int height)
        {
            string path = Path.Combine(assetDir, name);
            string png = path + ".png";
            if (!rendererUnavailable && File.Exists(renderer) && File.Exists(path + ".svg"))
            {
                try
                {
                    VectorAtlas atlas;
                    if (!atlases.TryGetValue(name, out atlas))
                    {
                        atlas = new VectorAtlas(path + ".svg", Layout, renderer);
                        atlases.Add(name, atlas);
                    }
                    return atlas.Render(width, checked(height * Layout.frames));
                }
                catch (Exception e)
                {
                    if (!File.Exists(png) || !(e is Win32Exception || e is IOException || e is TimeoutException ||
                        e is InvalidDataException || e is System.Xml.XmlException || e is ArgumentException)) throw;
                    if (e is Win32Exception) rendererUnavailable = true;
                }
            }
            if (!File.Exists(png)) throw new InvalidDataException("此键盘缺少可用的离线图集 " + name + ".png");
            using (var source = new Bitmap(png))
            {
                if (source.Width != Layout.width || source.Height != checked(Layout.height * Layout.frames))
                    throw new InvalidDataException("PNG 图集尺寸与键盘布局不匹配。");
                var result = new Bitmap(width, checked(height * Layout.frames), PixelFormat.Format32bppPArgb);
                try
                {
                    using (var g = Graphics.FromImage(result))
                    using (var edges = new ImageAttributes())
                    {
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        edges.SetWrapMode(WrapMode.TileFlipXY);
                        for (int i = 0; i < Layout.frames; i++)
                            g.DrawImage(source, new Rectangle(0, i * height, width, height),
                                0, i * Layout.height, Layout.width, Layout.height, GraphicsUnit.Pixel, edges);
                    }
                    return result;
                }
                catch { result.Dispose(); throw; }
            }
        }

        public byte[][] ScaleFrames(int width, int height, bool clearGaps, string effect)
        {
            var frames = new byte[Layout.frames][];
            using (var raster = RenderAtlas(Effects.Atlas(clearGaps, effect), width, height))
            {
                for (int f = 0; f < frames.Length; f++)
                {
                    var area = new Rectangle(0, f * height, width, height);
                    var data = raster.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                    try
                    {
                        frames[f] = new byte[checked(width * height * 4)];
                        if (data.Stride == width * 4)
                            Marshal.Copy(data.Scan0, frames[f], 0, frames[f].Length);
                        else
                            for (int y = 0; y < height; y++)
                                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), frames[f], y * width * 4, width * 4);
                    }
                    finally { raster.UnlockBits(data); }
                }
            }
            return frames;
        }

        public void Dispose() { }
    }

    internal sealed class KeyboardSurface : WindowSurface
    {
        private readonly byte[][] frames;
        private readonly Rectangle[] keyRects;
        private readonly int[] visibleFrames;

        public KeyboardSurface(KeyboardArt art, int width, bool clearGaps = true, string effect = "tone")
            : base(width, Math.Max(1, (int)Math.Round((double)width * art.Layout.height / art.Layout.width)))
        {
            frames = art.ScaleFrames(Width, Height, clearGaps, effect);
            Buffer.BlockCopy(frames[0], 0, pixels, 0, pixels.Length);
            keyRects = new Rectangle[art.Layout.keys.Length];
            visibleFrames = new int[keyRects.Length];
            for (int i = 0; i < keyRects.Length; i++)
            {
                KeySpec key = art.Layout.keys[i];
                keyRects[i] = Rectangle.FromLTRB(Scale(key.x, Width, art.Layout.width),
                    Scale(key.y, Height, art.Layout.height), Scale(key.x + key.w, Width, art.Layout.width),
                    Scale(key.y + key.h, Height, art.Layout.height));
            }
        }

        private static int Scale(int value, int output, int input)
        {
            return (int)Math.Round((double)value * output / input);
        }

        public override bool SetFrame(int key, int frame)
        {
            if (visibleFrames[key] == frame) return false;
            visibleFrames[key] = frame;
            Rectangle rect = keyRects[key];
            for (int y = rect.Top; y < rect.Bottom; y++)
            {
                int offset = 4 * (y * Width + rect.X);
                Buffer.BlockCopy(frames[frame], offset, pixels, offset, rect.Width * 4);
                if (Brightness != 100) AdjustPixels(offset, rect.Width * 4);
            }
            return true;
        }

    }
}
