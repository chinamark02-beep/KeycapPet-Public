using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

namespace Nut65Desk
{
    public sealed class LedPosition
    {
        public string code { get; set; }
        public double x { get; set; }
        public double z { get; set; }
    }

    public sealed class LedProfile
    {
        public int version { get; set; }
        public LedPosition[] keys { get; set; }
        public double speedMmPerSecond { get; set; }
        public double attack { get; set; }
        public double hold { get; set; }
        public double decay { get; set; }
        public AmbientTrack rainbow { get; set; }
        public int[] haloRgb { get; set; }
        public int[] coreRgb { get; set; }
        public double rainbowWhite { get; set; }
    }

    // One switch LED drives both the fixed well and the moving cap in the
    // current camera. All time and distance calculations stay in board space.
    internal sealed class BakedLeds
    {
        struct Press { internal int Index; internal double Time; }
        struct PlatePixel { internal int Offset, Key, Weight; }
        struct Color { internal int B, G, R, Gain; }
        readonly LedProfile profile;
        readonly List<Press> waves = new List<Press>();
        readonly Dictionary<string,int> indices = new Dictionary<string,int>(StringComparer.Ordinal);
        readonly double[,] delays;
        readonly double lifetime;
        readonly Color[] colors;
        readonly List<PlatePixel> plate = new List<PlatePixel>();
        string mode = AmbientLights.Off;
        double lastFrame = -1;
        bool pending;
        internal bool Active { get; private set; }
        // A view from below can hide every emitter, including the moving caps.
        // Keep the profile available for validation without scheduling idle redraws.
        internal bool HasCapLight { get; set; }
        internal bool HasPixels { get { return plate.Count != 0 || HasCapLight; } }
        internal bool Flowing { get { return HasPixels && (mode == AmbientLights.Rainbow || waves.Count != 0); } }

        internal static bool Available(string folder)
        {
            return File.Exists(Path.Combine(Path.GetDirectoryName(folder),"leds.json")) &&
                File.Exists(Path.Combine(folder,"led-plate.png")) && File.Exists(Path.Combine(folder,"led-atlas.png"));
        }

        static bool Finite(double v) { return !Double.IsNaN(v) && !Double.IsInfinity(v); }
        static bool Rgb(int[] v) { return v != null && v.Length == 3 && Array.TrueForAll(v, c => c >= 0 && c <= 255); }
        static double Clamp(double v) { return Math.Min(1, Math.Max(0, v)); }

        internal BakedLeds(BoardLayout layout, BakedViewSpec spec, int width, int height)
        {
            profile = new JavaScriptSerializer().Deserialize<LedProfile>(
                File.ReadAllText(Path.Combine(Path.GetDirectoryName(spec.Folder),"leds.json")));
            int count = layout.keys.Length;
            if (profile == null || profile.version != 1 || profile.keys == null || profile.keys.Length != count ||
                count > 255 || !(profile.speedMmPerSecond > 0) || !Finite(profile.speedMmPerSecond) ||
                !Finite(profile.attack) || profile.attack <= 0 || !Finite(profile.hold) || profile.hold < 0 ||
                !Finite(profile.decay) || profile.decay <= 0 || !Rgb(profile.coreRgb) || !Rgb(profile.haloRgb) ||
                !Finite(profile.rainbowWhite) || profile.rainbowWhite < 0 || profile.rainbowWhite > 1 ||
                profile.rainbow == null || profile.rainbow.palette == null || profile.rainbow.palette.Length < 2 ||
                !Array.TrueForAll(profile.rainbow.palette,Rgb) || !Finite(profile.rainbow.phase) ||
                !Finite(profile.rainbow.speed) || !Finite(profile.rainbow.xCycles))
                throw new InvalidDataException("键盘 LED 灯位或传播参数无效。");
            for (int i = 0; i < count; i++)
            {
                var key = profile.keys[i];
                if (key == null || key.code != layout.keys[i].code || !Finite(key.x) || !Finite(key.z))
                    throw new InvalidDataException("LED 灯位与物理布局不符。");
                indices.Add(key.code, i);
            }
            colors = new Color[count*256];
            delays = new double[count,count];
            double maxDelay = 0;
            for (int i = 0; i < count; i++)
                for (int j = 0; j < count; j++)
                {
                    var a = profile.keys[i]; var b = profile.keys[j];
                    double d = (Math.Abs(a.x-b.x)+Math.Abs(a.z-b.z))/profile.speedMmPerSecond;
                    delays[i,j] = d;
                    maxDelay = Math.Max(maxDelay,d);
                }
            lifetime = maxDelay + profile.attack + profile.hold + profile.decay;
            using (var mask = new Bitmap(Path.Combine(spec.Folder,"led-plate.png")))
            {
                if (mask.Width != spec.width || mask.Height != spec.height)
                    throw new InvalidDataException("LED 井底遮罩尺寸不符。");
                // GDI+ interpolates even a 1:1 bicubic blit on some surfaces.
                // These are IDs, not colours. Read the decoded samples directly.
                var pixels = new byte[checked(mask.Width*mask.Height*4)];
                var raw = mask.LockBits(new Rectangle(Point.Empty,mask.Size), ImageLockMode.ReadOnly,
                    PixelFormat.Format32bppArgb);
                try
                {
                    for (int y=0; y<mask.Height; y++)
                        Marshal.Copy(IntPtr.Add(raw.Scan0,y*raw.Stride),pixels,y*mask.Width*4,mask.Width*4);
                }
                finally { mask.UnlockBits(raw); }
                // Red stores the one-based LED index; interpolate only emitter
                // intensities, never the index of two adjacent lights.
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        int sx = Math.Min(mask.Width-1,(int)((x+.5)*mask.Width/width));
                        int sy = Math.Min(mask.Height-1,(int)((y+.5)*mask.Height/height));
                        int from = 4*(sy*mask.Width+sx);
                        int key = pixels[from+2]-1, weight = pixels[from+1];
                        if (weight == 0 || pixels[from+3]==0) continue;
                        if (key < 0 || key >= count) throw new InvalidDataException("井底遮罩包含未知灯位。");
                        plate.Add(new PlatePixel { Offset = 4*(y*width+x), Key = key, Weight = weight });
                    }
            }
        }

        internal bool Trigger(string code, double seconds)
        {
            int index;
            if (!indices.TryGetValue(code,out index)) return false;
            if (!HasPixels) return true;
            waves.RemoveAll(p => seconds-p.Time >= lifetime);
            if (waves.Count == 128) waves.RemoveAt(0);
            waves.Add(new Press { Index = index, Time = seconds });
            pending = true;
            return true;
        }

        internal void Clear() { waves.Clear(); pending = true; }

        internal bool Set(string next, double seconds)
        {
            bool switched = next != mode;
            if (switched && next != AmbientLights.Ripple) waves.Clear();
            bool wasActive = Active;
            mode = next;
            waves.RemoveAll(p => seconds-p.Time >= lifetime);
            // A static colour uses the same per-emitter transfer maps as the
            // animated modes, including the current key travel, but no clock.
            bool red = mode == AmbientLights.Red;
            Active = red ? HasPixels : Flowing;
            double frame = Math.Floor(seconds*40);
            if (!Active) { pending = false; return wasActive; }
            if (!switched && (red || (!pending && lastFrame == frame))) return false;
            pending = false; lastFrame = frame;
            for (int i = 0; i < profile.keys.Length; i++)
            {
                bool ripple = mode == AmbientLights.Ripple;
                double strength = ripple ? Envelope(i,seconds) : 1;
                Color hue = red ? new Color { R = 255, G = 12, B = 6 } : ripple ? new Color() : Rainbow(i,seconds);
                for (int w = 0; w < 256; w++)
                {
                    Color tint = hue;
                    int gain = (int)Math.Round(w*strength);
                    if (ripple && gain > 0)
                    {
                        tint.R = SpillColor(0,gain); tint.G = SpillColor(1,gain); tint.B = SpillColor(2,gain);
                    }
                    else if (mode == AmbientLights.Rainbow && profile.rainbowWhite > 0)
                    {
                        // A bright diffuser has a lighter core than its halo.
                        double lift=profile.rainbowWhite*gain*gain/65025.0;
                        tint.R+=(int)Math.Round((255-hue.R)*lift);
                        tint.G+=(int)Math.Round((255-hue.G)*lift);
                        tint.B+=(int)Math.Round((255-hue.B)*lift);
                    }
                    tint.Gain = gain;
                    colors[i*256+w] = tint;
                }
            }
            return true;
        }

        int SpillColor(int c, int gain)
        {
            return profile.haloRgb[c] + ((profile.coreRgb[c]-profile.haloRgb[c])*gain)/255;
        }

        double Envelope(int key,double seconds)
        {
            double remaining = 1;
            foreach (var pulse in waves)
            {
                double age = seconds-pulse.Time-delays[pulse.Index,key];
                if (age < 0) continue;
                double level = age < profile.attack ? age/profile.attack :
                    Clamp(1-(age-profile.attack-profile.hold)/profile.decay);
                remaining *= 1-level;
            }
            return 1-remaining;
        }

        Color Rainbow(int index,double seconds)
        {
            var track = profile.rainbow;
            double phase = track.phase + profile.keys[index].x*track.xCycles + seconds*track.speed;
            double pos = (phase-Math.Floor(phase))*track.palette.Length;
            int n = (int)pos;
            var a = track.palette[n]; var b = track.palette[(n+1)%track.palette.Length];
            double f = pos-n;
            return new Color { R = Channel(a[0],b[0],f), G = Channel(a[1],b[1],f), B = Channel(a[2],b[2],f) };
        }

        static int Channel(int a,int b,double f)
        {
            // The sampled Kick75 palette was recorded through its diffuser.
            return (int)Math.Round(255*Clamp((a+(b-a)*f-22)/180));
        }

        internal void PaintPlate(byte[] pixels)
        {
            foreach (var p in plate) Paint(p.Key,p.Weight,pixels,p.Offset,pixels,p.Offset);
        }

        internal void Paint(int key,int weight,byte[] source,int from,byte[] pixels,int to)
        {
            var color = colors[key*256+weight];
            if (color.Gain == 0) return;
            int alpha = source[from+3];
            pixels[to] = Blend(pixels[to],source[from],color.B,alpha,color.Gain);
            pixels[to+1] = Blend(pixels[to+1],source[from+1],color.G,alpha,color.Gain);
            pixels[to+2] = Blend(pixels[to+2],source[from+2],color.R,alpha,color.Gain);
        }

        static byte Blend(int current,int original,int target,int alpha,int gain)
        {
            return (byte)Math.Min(255,Math.Max(0,current+((target*alpha/255-original)*gain)/255));
        }
    }
}
