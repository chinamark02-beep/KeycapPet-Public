using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

namespace Nut65Desk
{
    public sealed class BakedKeySpec
    {
        public string code { get; set; }
        // Atlas x/y/width/height, followed by x/y in the full board image.
        public int[][] frames { get; set; }
    }

    public sealed class BakedPanelSpec
    {
        public int x { get; set; }
        public int y { get; set; }
        public int width { get; set; }
        public int height { get; set; }
        // Complete case patches, stacked vertically in panel.png.
        public string[] codes { get; set; }
    }

    public sealed class BakedViewSpec
    {
        public int version { get; set; }
        public int width { get; set; }
        public int height { get; set; }
        public BakedKeySpec[] keys { get; set; }
        public BakedPanelSpec panel { get; set; }
        // Optional RGBA tint on neutral travel frames. None keeps legacy amber.
        public int[] pressTint { get; set; }
        internal string Folder, Id;
        internal bool SupportsPaws;
        internal bool AllowAmbient = true;
        internal bool AllowRed = true;
        internal bool AllowRipple = true;

        internal static BakedViewSpec Read(string folder, string id)
        {
            var spec = new JavaScriptSerializer().Deserialize<BakedViewSpec>(
                File.ReadAllText(Path.Combine(folder, "view.json")));
            if (spec == null || spec.version != 1 || spec.width < 1 || spec.height < 1 ||
                (long)spec.width * spec.height > 33554432 || spec.keys == null || spec.keys.Length == 0 ||
                (spec.pressTint != null && (spec.pressTint.Length != 4 ||
                !Array.TrueForAll(spec.pressTint, c => c >= 0 && c <= 255))))
                throw new InvalidDataException("固定视角的画布或资源版本无效。");
            spec.Folder = folder;
            spec.Id = id;
            return spec;
        }
        internal int HeightFor(int widthInPixels)
        {
            return Math.Max(1, (int)Math.Round((double)widthInPixels * height / width));
        }
    }

    internal sealed class BakedSurface : WindowSurface
    {
        private sealed class Sprite
        {
            internal Rectangle Rect;
            internal byte[] Bytes, RedBytes;
            internal byte[] Transfer;
        }
        private sealed class Layer
        {
            internal Sprite[] Frames;
            internal int Current;
            internal int Index;
        }
        private readonly Layer[] ordered, keyMap;
        private readonly Sprite[] panelFrames;
        private Sprite activePanel;
        private readonly byte[] backdrop, redBackdrop;
        private bool useRedPair;
        private readonly int travelFrames;
        private Rectangle dirty;
        private readonly BakedAmbient ambient;
        private readonly BakedLeds leds;
        private readonly bool allowRainbow, allowRed, allowRipple;
        private bool capMaskDirty = true;
        private int pressedCaps;
        private byte[] idleBase;
        private bool lastWasIdle;
        internal static bool HasRedPair(string folder)
        {
            return File.Exists(Path.Combine(folder,"red-case.png")) && File.Exists(Path.Combine(folder,"red-atlas.png"));
        }
        internal bool SupportsAmbient { get { return ambient != null || leds != null || redBackdrop != null; } }
        internal bool HasLightPixels { get { return ambient != null || redBackdrop != null || (leds != null && leds.HasPixels); } }
        internal bool SupportsLight(string mode)
        {
            return mode == AmbientLights.Off ||
                (mode == AmbientLights.Red && allowRed && SupportsAmbient) ||
                (mode == AmbientLights.Ripple && allowRipple && leds != null) ||
                (mode == AmbientLights.Rainbow && allowRainbow && (ambient != null || leds != null));
        }
        internal bool LightMoving { get { return (ambient != null && ambient.Flowing) || (leds != null && leds.Flowing); } }
        internal bool TriggerLight(string code,double seconds)
        {
            return leds != null && allowRipple && leds.Trigger(code,seconds);
        }
        internal void ClearPulses() { if (leds != null) leds.Clear(); }

        internal bool SetAmbient(string mode, double seconds)
        {
            if (!SupportsLight(mode)) mode = AmbientLights.Off;
            bool redPair = mode == AmbientLights.Red && redBackdrop != null;
            if (redPair) mode = AmbientLights.Off; // the paired bake already includes the LED light
            bool changed = leds != null ? leds.Set(mode,seconds) : ambient != null && ambient.Set(mode,seconds);
            if (!changed && redPair == useRedPair) return false;
            useRedPair = redPair;
            dirty = new Rectangle(0, 0, Width, Height);
            return true;
        }

        internal BakedSurface(BoardLayout layout, BakedViewSpec spec, int width, string effect)
            : base(width, spec.HeightFor(width))
        {
            if (spec.keys.Length != layout.keys.Length)
                throw new InvalidDataException("固定视角的按键数与配列不符。");
            var indices = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < layout.keys.Length; i++) indices.Add(layout.keys[i].code, i);
            if (spec.panel != null) panelFrames = LoadPanel(spec, indices);
            travelFrames = layout.frames;
            ordered = new Layer[spec.keys.Length];
            keyMap = new Layer[spec.keys.Length];
            allowRainbow = spec.AllowAmbient;
            allowRed = spec.AllowRed;
            allowRipple = spec.AllowRipple;
            bool pair = allowRed && HasRedPair(spec.Folder);
            bool needMap = allowRainbow || (allowRed && !pair);
            bool hasLeds = (needMap || allowRipple) && BakedLeds.Available(spec.Folder);
            bool hasAmbient = !hasLeds && needMap && BakedAmbient.Available(spec);
            using (var bg = new Bitmap(Path.Combine(spec.Folder, hasAmbient ? "ambient-case.png" : "case.png")))
            using (var atlas = ReadAtlas(Path.Combine(spec.Folder, "atlas.png")))
            using (var transfer = hasLeds ? ReadAtlas(Path.Combine(spec.Folder, "led-atlas.png")) : null)
            using (var redAtlas = pair ? ReadAtlas(Path.Combine(spec.Folder, "red-atlas.png")) : null)
            {
                if (bg.Width != spec.width || bg.Height != spec.height)
                    throw new InvalidDataException("固定视角底图尺寸不匹配。");
                backdrop = Scaled(bg, new Rectangle(Point.Empty, bg.Size), new Size(Width, Height));
                if (pair)
                {
                    using (var redBg = new Bitmap(Path.Combine(spec.Folder, "red-case.png")))
                    {
                        if (redBg.Size != bg.Size || redAtlas.Size != atlas.Size)
                            throw new InvalidDataException("常亮红光底图或行程图集尺寸不匹配。");
                        redBackdrop = Scaled(redBg,new Rectangle(Point.Empty,redBg.Size),new Size(Width,Height));
                    }
                }
                if (hasAmbient) ambient = new BakedAmbient(spec, Width, Height, backdrop);
                if (hasLeds)
                {
                    if (transfer.Size != atlas.Size) throw new InvalidDataException("键帽灯层与行程图集尺寸不符。");
                    leds = new BakedLeds(layout,spec,Width,Height);
                }
                for (int i = 0; i < ordered.Length; i++)
                {
                    var key = spec.keys[i];
                    int k;
                    if (key == null || key.code == null || !indices.TryGetValue(key.code, out k) ||
                        keyMap[k] != null || key.frames == null || key.frames.Length > 32)
                        throw new InvalidDataException("固定视角中有重复或无效的按键。");
                    var layer = new Layer { Frames = new Sprite[travelFrames], Index = k };
                    ordered[i] = keyMap[k] = layer;
                    for (int f = 0; f < travelFrames && key.frames.Length > 0; f++)
                    {
                        double depth = (double)f / (travelFrames - 1);
                        var coords = key.frames[(int)Math.Round(depth * (key.frames.Length - 1))];
                        if (coords == null || coords.Length != 6)
                            throw new InvalidDataException("固定视角的帧坐标无效。");
                        int x=coords[0], y=coords[1], w=coords[2], h=coords[3], dx=coords[4], dy=coords[5];
                        if (w == 0 && h == 0) continue; // surface hidden at this depth
                        if (w <= 0 || h <= 0 || x < 0 || y < 0 || (long)x+w > atlas.Width || (long)y+h > atlas.Height ||
                            dx < -w || dy < -h || dx > spec.width || dy > spec.height || w > spec.width || h > spec.height)
                            throw new InvalidDataException("固定视角的帧超出图集或画布范围。");
                        var dest = Rectangle.FromLTRB(Scale(dx, Width, spec.width), Scale(dy,Height,spec.height),
                            Scale(dx+w,Width,spec.width), Scale(dy+h,Height,spec.height));
                        if (dest.Width < 1 || dest.Height < 1) continue;
                        var data = Scaled(atlas, new Rectangle(x,y,w,h), dest.Size);
                        if (hasAmbient) ambient.Grade(data, key.code);
                        ApplyFinish(data, depth, effect, spec.pressTint);
                        var sprite = new Sprite { Rect = dest, Bytes = data };
                        if (pair)
                        {
                            sprite.RedBytes = Scaled(redAtlas,new Rectangle(x,y,w,h),dest.Size);
                            ApplyFinish(sprite.RedBytes, depth, effect, spec.pressTint);
                        }
                        if (hasLeds)
                        {
                            var rgb = Scaled(transfer,new Rectangle(x,y,w,h),dest.Size);
                            sprite.Transfer = new byte[rgb.Length/4];
                            for (int j=0; j<sprite.Transfer.Length; j++)
                            {
                                sprite.Transfer[j] = rgb[j*4];
                                if (rgb[j*4] != 0 && data[j*4+3] != 0) leds.HasCapLight = true;
                            }
                        }
                        layer.Frames[f] = sprite;
                    }
                }
            }
            dirty = new Rectangle(0, 0, Width, Height);
        }

        private Sprite[] LoadPanel(BakedViewSpec spec, Dictionary<string,int> indices)
        {
            var p = spec.panel;
            if (p.width < 1 || p.height < 1 || p.x < 0 || p.y < 0 ||
                (long)p.x + p.width > spec.width || (long)p.y + p.height > spec.height ||
                p.codes == null || p.codes.Length == 0 || p.codes.Length > indices.Count)
                throw new InvalidDataException("点阵区域超出画布或帧数不符。");
            var bounds = Rectangle.FromLTRB(Scale(p.x,Width,spec.width), Scale(p.y,Height,spec.height),
                Scale(p.x+p.width,Width,spec.width), Scale(p.y+p.height,Height,spec.height));
            if ((long)bounds.Width * bounds.Height * p.codes.Length > 33554432)
                throw new InvalidDataException("缩放后的点阵图集过大。");
            var result = new Sprite[indices.Count];
            using (var strip = ReadAtlas(Path.Combine(spec.Folder, "panel.png")))
            {
                if (strip.Width != p.width || strip.Height != (long)p.height * p.codes.Length)
                    throw new InvalidDataException("点阵图集尺寸与清单不符。");
                for (int i=0; i<p.codes.Length; i++)
                {
                    int key;
                    if (p.codes[i]==null || !indices.TryGetValue(p.codes[i],out key) || result[key]!=null)
                        throw new InvalidDataException("点阵图集中有重复或未知的键位。");
                    var region = new Rectangle(0,i*p.height,p.width,p.height);
                    result[key] = new Sprite { Rect = bounds,
                        Bytes = bounds.Width > 0 && bounds.Height > 0 ? Scaled(strip,region,bounds.Size) : null };
                }
            }
            return bounds.Width > 0 && bounds.Height > 0 ? result : null;
        }

        private static int Scale(int coordinate, int target, int source)
        {
            return (int)Math.Round((double)coordinate * target / source);
        }

        // GDI+ may restart a PNG decoder for each subimage Clone. Materialize
        // the atlas once before reading hundreds of key frames from it.
        private static Bitmap ReadAtlas(string path)
        {
            using (var encoded = new Bitmap(path))
            {
                if ((long)encoded.Width * encoded.Height > 33554432)
                    throw new InvalidDataException("固定视角图集尺寸过大。");
                var decoded = new Bitmap(encoded.Width, encoded.Height, PixelFormat.Format32bppPArgb);
                try
                {
                    using (var g = Graphics.FromImage(decoded))
                    {
                        g.CompositingMode = CompositingMode.SourceCopy;
                        // Atlas rectangles are in device pixels. DrawImageUnscaled can
                        // apply the source PNG print density (e.g. 25.4 dpi).
                        g.DrawImage(encoded, new Rectangle(0, 0, decoded.Width, decoded.Height),
                            0, 0, encoded.Width, encoded.Height, GraphicsUnit.Pixel);
                    }
                    return decoded;
                }
                catch { decoded.Dispose(); throw; }
            }
        }

        internal static byte[] Scaled(Bitmap atlas, Rectangle area, Size size)
        {
            using (var tile = atlas.Clone(area, PixelFormat.Format32bppPArgb))
            using (var rendered = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(rendered))
                using (var edges = new ImageAttributes())
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    edges.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(tile, new Rectangle(Point.Empty,size), 0,0,tile.Width,tile.Height,GraphicsUnit.Pixel,edges);
                }
                var data = rendered.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                try
                {
                    var bytes = new byte[checked(size.Width * size.Height * 4)];
                    Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
                    return bytes;
                }
                finally { rendered.UnlockBits(data); }
            }
        }

        private static void ApplyFinish(byte[] p, double depth, string effect, int[] tint)
        {
            if (effect == "opacity")
            {
                int alpha = (int)Math.Round(255 * (.55 + .45 * depth));
                if (alpha == 255) return;
                for (int i = 0; i < p.Length; i++) p[i] = (byte)((p[i]*alpha + 127)/255);
                return;
            }
            if (depth == 0) return;
            if (effect == "color")
            {
                if (tint != null)
                {
                    // Fade out the tint on neutral white print. Preserve PArgb
                    // edges and some of the baked shading below the clear cap.
                    for (int i=0; i<p.Length; i+=4)
                    {
                        int a=p[i+3];
                        if (a==0) continue;
                        int white=Math.Min(p[i],Math.Min(p[i+1],p[i+2]))*255/a;
                        double mask=Math.Min(1,Math.Max(0,(242-white)/24.0));
                        int amount=(int)Math.Round(tint[3]*depth*mask);
                        for (int c=0; c<3; c++)
                            p[i+c]=(byte)(((255-amount)*p[i+c]+amount*tint[2-c]*a/255+127)/255);
                    }
                    return;
                }
                int blend = (int)Math.Round(195 * depth);
                for (int i=0; i<p.Length; i+=4)
                {
                    int a=p[i+3], keep=255-blend;
                    p[i]=(byte)((keep*p[i] + blend*46*a/255 + 127)/255);
                    p[i+1]=(byte)((keep*p[i+1] + blend*173*a/255 + 127)/255);
                    p[i+2]=(byte)((keep*p[i+2] + blend*250*a/255 + 127)/255);
                }
            }
            else
            {
                int gain = (int)Math.Round(255*(1-.135*depth));
                for (int i=0; i<p.Length; i+=4)
                    for (int c=0; c<3; c++) p[i+c]=(byte)((p[i+c]*gain+127)/255);
            }
        }

        private void Invalidate(Sprite sprite)
        {
            if (sprite != null)
                dirty = dirty.IsEmpty ? sprite.Rect : Rectangle.Union(dirty,sprite.Rect);
        }
        public override bool SetFrame(int key, int frame)
        {
            var layer = keyMap[key];
            if (layer.Current == frame) return false;
            var old = layer.Frames[layer.Current];
            var next = layer.Frames[frame];
            if (layer.Current == 0) pressedCaps++;
            if (frame == 0) pressedCaps--;
            bool panelChanged = false;
            if (panelFrames != null && panelFrames[key] != null)
            {
                // Only switch when the key first moves. A held key must not
                // overwrite a newer press as it descends or returns.
                if (layer.Current == 0)
                {
                    activePanel = panelFrames[key];
                    panelChanged = true;
                }
                else if (frame == 0 && activePanel == panelFrames[key])
                {
                    activePanel = null;
                    panelChanged = true;
                }
                if (panelChanged) Invalidate(panelFrames[key]);
            }
            layer.Current = frame;
            Invalidate(old); Invalidate(next);
            if (ambient != null && !capMaskDirty)
                capMaskDirty = (old != null && ambient.HaloBounds.IntersectsWith(old.Rect)) ||
                               (next != null && ambient.HaloBounds.IntersectsWith(next.Rect));
            return panelChanged || old != null || next != null;
        }

        protected override void PreparePixels()
        {
            var area = Rectangle.Intersect(dirty, new Rectangle(0,0,Width,Height));
            dirty = Rectangle.Empty;
            if (area.Width <= 0 || area.Height <= 0) return;
            bool lit = ambient != null && ambient.Enabled;
            bool ledLit = leds != null && leds.Active;
            if (lit || ledLit) area = new Rectangle(0, 0, Width, Height);
            bool idle = lit && pressedCaps == 0;
            if (lit && capMaskDirty)
            {
                ambient.ResetCapMask();
                foreach (var layer in ordered)
                {
                    var cap = layer.Frames[layer.Current];
                    if (cap != null) ambient.IncludeCap(cap.Rect, cap.Bytes);
                }
                capMaskDirty = false;
            }
            if (idle && idleBase != null)
            {
                if (!lastWasIdle) Buffer.BlockCopy(idleBase,0,pixels,0,pixels.Length);
                ambient.PaintIdle(pixels,backdrop,idleBase);
                if (Brightness != 100) AdjustPixels(0,pixels.Length);
                lastWasIdle = true;
                return;
            }
            lastWasIdle = false;
            for (int y=area.Top; y<area.Bottom; y++)
            {
                int offset=4*(y*Width+area.Left);
                Buffer.BlockCopy(useRedPair ? redBackdrop : backdrop,offset,pixels,offset,4*area.Width);
            }
            if (lit && !idle) ambient.PaintPlate(pixels);
            if (ledLit) leds.PaintPlate(pixels);
            // This patch belongs behind the caps. Composite only damaged
            // scanlines so an unrelated key cannot erase a cap over the display.
            if (activePanel != null)
            {
                var bounds = activePanel.Rect;
                var visible = Rectangle.Intersect(area,bounds);
                for (int y=visible.Top; y<visible.Bottom; y++)
                {
                    int src = 4*((y-bounds.Top)*bounds.Width+visible.Left-bounds.Left);
                    Buffer.BlockCopy(activePanel.Bytes,src,pixels,4*(y*Width+visible.Left),4*visible.Width);
                }
            }
            // Record the rest pose's coverage on the first illuminated frame.
            byte[] restCoverage = idle ? new byte[Width*Height] : null;
            // Rebuild only the damaged area, always in the model's occlusion order.
            // Thus a foreground cap cannot be erased by the return of a rear cap.
            foreach (var layer in ordered)
            {
                var sprite=layer.Frames[layer.Current];
                if (sprite==null) continue;
                var source=useRedPair ? sprite.RedBytes : sprite.Bytes;
                var part=Rectangle.Intersect(sprite.Rect,area);
                for (int y=part.Top; y<part.Bottom; y++)
                {
                    int from=4*((y-sprite.Rect.Top)*sprite.Rect.Width+part.Left-sprite.Rect.Left);
                    int to=4*(y*Width+part.Left);
                    for (int x=part.Left; x<part.Right; x++, from+=4, to+=4)
                    {
                        int a=source[from+3];
                        if (a==0) continue;
                        if (restCoverage != null)
                            restCoverage[to/4]=(byte)(a+((255-a)*restCoverage[to/4]+127)/255);
                        if (a==255)
                        {
                            pixels[to]=source[from]; pixels[to+1]=source[from+1];
                            pixels[to+2]=source[from+2]; pixels[to+3]=255;
                        }
                        else for (int c=0; c<4; c++)
                            pixels[to+c]=(byte)Math.Min(255,source[from+c]+((255-a)*pixels[to+c]+127)/255);
                        if (ledLit && sprite.Transfer[from/4] != 0)
                            leds.Paint(layer.Index,sprite.Transfer[from/4],source,from,pixels,to);
                    }
                }
            }
            if (idle)
            {
                idleBase=(byte[])pixels.Clone();
                ambient.PrimeIdle(restCoverage);
                ambient.PaintIdle(pixels,backdrop,idleBase);
                lastWasIdle = true;
            }
            else if (lit) ambient.PaintReflections(pixels);
            if (Brightness != 100)
                for (int y=area.Top; y<area.Bottom; y++) AdjustPixels(4*(y*Width+area.Left),4*area.Width);
        }
    }
}
