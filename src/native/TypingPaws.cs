using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Drawing.Imaging;
using System.IO;

namespace Nut65Desk
{
    // The two supported cameras use a 1680 x 720 bake. Each cel is an
    // entire foreleg from the same side. Mirroring happens at the final draw.
    internal sealed class TypingPaws
    {
        internal const int ReferenceWidth = 1680, ReferenceHeight = 720;
        private const int Columns = 32, Rows = 142;
        private enum Pose { Relaxed, Pressed }
        private readonly Sprite[] poses = new Sprite[2];
        private readonly Sprite shadow;
        private readonly Painter painter;
        private readonly Dictionary<string, PointF> targets = new Dictionary<string, PointF>(StringComparer.Ordinal);
        private readonly Arm left, right;
        private readonly float scale;
        // Hand assignment belongs to the physical key, not its screen coordinate.
        // This keeps B/Y, 6/7 and F6/F7 on the same hands across all cameras.
        private static readonly HashSet<string> LeftKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "Escape","F1","F2","F3","F4","F5","F6",
            "Backquote","Digit1","Digit2","Digit3","Digit4","Digit5","Digit6",
            "Tab","KeyQ","KeyW","KeyE","KeyR","KeyT",
            "CapsLock","KeyA","KeyS","KeyD","KeyF","KeyG",
            "ShiftLeft","KeyZ","KeyX","KeyC","KeyV","KeyB",
            "ControlLeft","MetaLeft","AltLeft"
        };

        internal static bool Available(BakedViewSpec spec)
        {
            if (spec==null || !spec.SupportsPaws || (spec.Id!="typing" && spec.Id!="left") ||
                spec.width!=ReferenceWidth || spec.height!=ReferenceHeight) return false;
            var f = Array.Find(spec.keys,k=>k.code=="KeyF");
            var j = Array.Find(spec.keys,k=>k.code=="KeyJ");
            return f!=null && j!=null && f.frames.Length!=0 && j.frames.Length!=0 &&
                PressedCenter(f).X<PressedCenter(j).X;
        }

        private static PointF PressedCenter(BakedKeySpec key)
        {
            int[] r = key.frames[key.frames.Length-1];
            return new PointF(r[4]+r[2]*.5f, r[5]+r[3]*.5f);
        }

        internal TypingPaws(BakedViewSpec spec, int width)
        {
            scale = width / (float)ReferenceWidth;
            bool typing = spec.Id == "typing";
            // Three key pitches between F and J. Keep each arm anchored to its own
            // home key so a navigation cluster or a missing F-row cannot shift it.
            // Offsets and pixel sizes are relative to the approved Kick75 poses.
            var f = PressedCenter(Array.Find(spec.keys, k=>k.code=="KeyF"));
            var j = PressedCenter(Array.Find(spec.keys, k=>k.code=="KeyJ"));
            float ratio = (j.X-f.X)/(typing ? 263f : 207f);
            float angle = typing ? 0 : 16.25f;
            float cell = ratio*(typing ? 6.35f : 5.55f);
            var leftHome = new PointF(f.X+ratio*(typing ? -21.5f : 9), f.Y+ratio*(typing ? 70.5f : 57.5f));
            var rightHome = new PointF(j.X+ratio*(typing ? 67.5f : 77), j.Y+ratio*(typing ? 70.5f : 57));
            left = new Arm(false, leftHome, angle, cell);
            right = new Arm(true, rightHome, angle, cell);
            foreach (var key in spec.keys)
            {
                if (key.frames.Length == 0) continue;
                int[] r = key.frames[key.frames.Length-1];
                if (r[2] == 0 || r[3] == 0) continue;
                PointF point = PressedCenter(key);
                // Aim at the pressed key surface. Space is struck with the right paw.
                bool space = key.code == "Space";
                if (space) point.X += ratio*(typing ? 124 : 97);
                else if (!typing) point.X += ratio*(point.X<(f.X+j.X)*.5f ? 7 : 8);
                point.Y += ratio*(space ? -5 : 5);
                targets.Add(key.code,point);
            }
            painter = new Painter(width);
            using (var stream = typeof(TypingPaws).Assembly.GetManifestResourceStream("Nut65Desk.PawPoses"))
            using (var atlas = new Bitmap(stream))
            {
                if (atlas.Width != Columns || atlas.Height != Rows*poses.Length)
                    throw new InvalidDataException("猫爪素材尺寸不匹配。");
                for (int i=0; i<poses.Length; i++)
                {
                    var cel = poses[i] = new Sprite(Rows);
                    for (int y=0; y<Rows; y++)
                    for (int x=0; x<Columns; x++)
                    {
                        Color color = atlas.GetPixel(x,y+i*Rows);
                        if (color.A!=0) cel.Put(x,y,color.ToArgb());
                    }
                }
                shadow = ContactShadow(atlas);
            }
        }

        // A soft, short projection of the paw silhouette. The shadow separates
        // from the toes on lift and converges with them as the key bottoms out.
        private static Sprite ContactShadow(Bitmap atlas)
        {
            var result = new Sprite(32);
            for (int y=0; y<result.Height; y++)
            for (int x=3; x<Columns-3; x++)
            {
                int weight = 0;
                for (int dy=-3; dy<=3; dy++)
                for (int dx=-3; dx<=3; dx++)
                    if (y+dy>=4 && atlas.GetPixel(x+dx,y+dy-4).A!=0)
                        weight += (4-Math.Abs(dx))*(4-Math.Abs(dy));
                int opacity = Math.Min(16,32-y)*weight*108/(16*256);
                result.Put(x,y,opacity<<24);
            }
            return result;
        }

        internal double Input(string code, bool down, double now)
        {
            PointF point;
            if (!targets.TryGetValue(code,out point)) return 0;
            Arm arm = LeftKeys.Contains(code) ? left : right;
            if (down) (arm==left ? right : left).Typing(now);
            return arm.Input(code,point,down,now);
        }

        internal void Clear() { left.Reset(); right.Reset(); }
        internal bool Update(double now) { return left.Update(now) | right.Update(now); }
        internal bool Moving { get { return left.Moving || right.Moving; } }
        internal PointF Tip(bool rightSide) { return (rightSide ? right : left).Tip; }

        internal void Paint(Bitmap frame)
        {
            var bits = frame.LockBits(new Rectangle(Point.Empty,frame.Size),
                ImageLockMode.ReadWrite,PixelFormat.Format32bppPArgb);
            try
            {
                left.Draw(painter,bits,scale,shadow,true);
                right.Draw(painter,bits,scale,shadow,true);
                Arm first = left.Tip.Y < right.Tip.Y ? left : right;
                Arm last = first == left ? right : left;
                first.Draw(painter,bits,scale,poses[(int)first.Cel],false);
                last.Draw(painter,bits,scale,poses[(int)last.Cel],false);
            }
            finally { frame.UnlockBits(bits); }
        }

        // The native pixel grid is the only source. Filter across each cell
        // boundary over one screen pixel so rotations stay sharp at any size.
        // Transparent padding lets us read all four neighbours at the edges.
        private sealed class Sprite
        {
            internal const int Stride = Columns+2;
            internal readonly int Height;
            internal readonly int[] Pixels;
            internal Sprite(int height)
            {
                Height = height;
                Pixels = new int[Stride*(height+2)];
            }

            internal void Put(int x,int y,int argb)
            {
                Pixels[(y+1)*Stride+x+1] = argb;
            }
        }

        private sealed class Painter
        {
            private readonly int[] row;
            private readonly int[] weights = new int[256];
            internal Painter(int width) { row = new int[width]; }

            // Parallel interpolation of premultiplied red/blue and alpha/green.
            private static int Mix(int a,int b,int weight)
            {
                const uint mask = 0x00FF00FF;
                uint u = (uint)a, v = (uint)b, t = (uint)weight, s = 256-t;
                uint rb = ((u&mask)*s + (v&mask)*t) >> 8;
                uint ag = ((u>>8)&mask)*s + ((v>>8)&mask)*t;
                return (int)((rb&mask) | (ag&~mask));
            }

            internal void Draw(BitmapData dst,Sprite sprite,int side,float angle,float pitch,
                               int cx,int cy,bool projection)
            {
                double radians = angle*Math.PI/180;
                double cos = Math.Cos(radians), sin = Math.Sin(radians);
                int cosine = (int)Math.Round(cos/pitch*65536);
                int sine = (int)Math.Round(sin/pitch*65536);
                int du = side*cosine, dv = -side*sine;
                double filter = projection ? 1 : Math.Max(1,pitch);
                for (int i=0; i<256; i++)
                    weights[i] = (int)Math.Max(0,Math.Min(256,128+(i-128)*filter));
                int y0 = Math.Max(0,cy-(int)Math.Ceiling(pitch*(1+Math.Abs(sin)*Columns)));
                int y1 = Math.Min(dst.Height,cy+(int)Math.Ceiling(pitch*(sprite.Height+1+Math.Abs(sin)*Columns)));
                // Inverse rotation along scan lines, with identical sample
                // centres for corresponding left and right pixels.
                for (int y=y0; y<y1; y++)
                {
                    double dy = y+.5-cy;
                    double center = cx-side*dy*sin/cos;
                    int x0 = Math.Max(0,(int)Math.Floor(center-17*pitch/cos));
                    int x1 = Math.Min(dst.Width,(int)Math.Ceiling(center+17*pitch/cos));
                    int count = x1-x0;
                    if (count<=0) continue;
                    // Anchor both axes at the toe, independent of the clipped
                    // left edge. Half-pixel positions share the same rounding.
                    int dx2 = side*(2*(x0-cx)+1), dy2 = 2*(y-cy)+1;
                    int u = (16<<16) + ((dx2*cosine+dy2*sine)>>1);
                    int v = (1<<15) + ((-dx2*sine+dy2*cosine)>>1);
                    IntPtr address = IntPtr.Add(dst.Scan0,y*dst.Stride+4*x0);
                    Marshal.Copy(address,row,0,count);
                    for (int x=0; x<count; x++,u+=du,v+=dv)
                    {
                        if ((uint)(u>>16)>Columns || (uint)(v>>16)>sprite.Height) continue;
                        int p = (v>>16)*Sprite.Stride + (u>>16);
                        int a = sprite.Pixels[p], b = sprite.Pixels[p+1];
                        int c = sprite.Pixels[p+Sprite.Stride], d = sprite.Pixels[p+Sprite.Stride+1];
                        if ((a|b|c|d)==0) continue;
                        int fx = weights[(u>>8)&255], fy = weights[(v>>8)&255];
                        int source = Mix(Mix(a,b,fx),Mix(c,d,fx),fy);
                        int alpha = (int)((uint)source>>24);
                        if (projection)
                        {
                            // Darken existing surfaces only. Gaps stay transparent.
                            row[x] = (row[x]&unchecked((int)0xff000000)) | (Mix(row[x],0,alpha)&0xffffff);
                        }
                        else if (alpha==255) row[x] = source;
                        else row[x] = source + Mix(row[x],0,alpha+(alpha>>7));
                    }
                    Marshal.Copy(row,0,address,count);
                }
            }
        }


        private sealed class Arm
        {
            private struct Stroke
            {
                internal readonly string Code;
                internal readonly PointF Point;
                internal Stroke(string code, PointF point) { Code = code; Point = point; }
            }
            // One straight limb per pose. The small increase in width at the
            // elbow is in the artwork. The joint never tilts independently.
            private enum Phase { Idle, Strike, Hover, Return }
            private const float Splay = 10.5f;
            private readonly float cellSize;
            private const float KeyDrop = 6, Clearance = 4;
            private readonly float restAngle;
            private const float PivotY = ReferenceHeight+28;
            private const double ReleaseMs = 64, IdleMs = 300;
            private readonly List<Stroke> held = new List<Stroke>();
            private readonly int side;
            private readonly PointF rest;
            private Stroke current, next;
            private PointF from;
            private readonly double pivotX;
            private float lift, initialLift, angle, planeY, fromPlaneY;
            private double start, touch, leave, idleUntil;
            private Phase phase;
            internal Pose Cel { get; private set; }
            internal PointF Tip { get; private set; }
            internal bool Moving { get; private set; }

            internal Arm(bool right, PointF home, float boardAngle, float cellSize)
            {
                side = right ? 1 : -1;
                rest = home;
                this.cellSize = cellSize;
                // Mirror only the paw art and splay, preserving the camera direction.
                restAngle = -Splay-side*boardAngle;
                pivotX = rest.X-side*(PivotY-rest.Y)*Math.Tan(restAngle*Math.PI/180);
                Reset();
            }

            internal void Reset()
            {
                held.Clear();
                current = next = new Stroke();
                Tip = rest;
                phase = Phase.Idle;
                Moving = false;
                Cel = Pose.Relaxed;
                angle = restAngle;
                planeY = rest.Y;
                lift = Clearance;
            }

            private static double Travel(PointF a,PointF b)
            {
                double dx = a.X-b.X, dy = a.Y-b.Y;
                return Math.Sqrt(dx*dx+dy*dy);
            }

            private static double Approach(double length) { return Math.Min(134,40+length*.24); }

            private float Aim(float x)
            {
                // Use the hand's position on the keyboard plane, independent
                // of toe lift. At the outer modifiers the shoulder may follow
                // the reach instead of forcing the foreleg almost horizontal.
                double direction = Math.Atan2(side*(x-pivotX),PivotY-planeY)*180/Math.PI;
                return (float)Math.Max(-39,Math.Min(39,direction));
            }

            // Keep the other paw over its last key during alternating typing.
            internal void Typing(double now)
            {
                if (phase==Phase.Hover && now<idleUntil) idleUntil = now+IdleMs;
            }

            internal double Input(string code, PointF target, bool down, double now)
            {
                int index = held.FindIndex(k => k.Code == code);
                if ((index>=0)==down) return 0;
                if (Moving) Update(now);
                if (!down)
                {
                    held.RemoveAt(index);
                    if (phase==Phase.Strike && current.Code==code && now>=leave)
                        FinishStrike(now);
                    return 0;
                }
                var shot = new Stroke(code,target);
                held.Add(shot);
                // Preserve the impact already in progress. A burst can replace
                // the next destination, but cannot build an unbounded queue.
                if (phase==Phase.Strike && now<leave)
                {
                    next = shot;
                    return leave-now+Approach(Travel(current.Point,target));
                }
                Begin(shot,now);
                return touch-now;
            }

            private void Begin(Stroke shot,double now)
            {
                next = new Stroke();
                from = Tip;
                initialLift = lift;
                fromPlaneY = planeY;
                current = shot;
                double distance = Travel(from,shot.Point);
                start = now;
                if (shot.Code==null)
                {
                    phase = Phase.Return;
                    touch = start+148+Math.Min(162,distance*.39);
                }
                else
                {
                    phase = Phase.Strike;
                    touch = start+Approach(distance);
                    leave = touch+KeyTravel.PawPressMs+KeyTravel.PawHoldMs;
                }
                Moving = true;
            }

            private void FinishStrike(double now)
            {
                Tip = current.Point;
                planeY = current.Point.Y;
                angle = Aim(Tip.X);
                lift = 0;
                Cel = Pose.Pressed;
                if (next.Code!=null) Begin(next,now);
                else if (held.Count!=0)
                {
                    Stroke last = held[held.Count-1];
                    if (last.Code!=current.Code) Begin(last,now);
                    else Moving = false;
                }
                else
                {
                    // Release over the key. Only an actual pause starts the
                    // slower journey home, and a new down interrupts it in place.
                    phase = Phase.Hover;
                    start = now;
                    idleUntil = now+IdleMs;
                    Moving = true;
                }
            }

            private static float Smooth(double t)
            {
                t = Math.Max(0,Math.Min(1,t));
                return (float)(t*t*(3-2*t));
            }

            private void Sample(double now)
            {
                PointF aim = current.Point;
                if (phase==Phase.Hover)
                {
                    float release = Smooth((now-start)/ReleaseMs);
                    Tip = new PointF(aim.X,aim.Y-(KeyDrop+Clearance)*release);
                    lift = Clearance*release;
                    Cel = release<.35f ? Pose.Pressed : Pose.Relaxed;
                    return;
                }
                double t = (now-start)/(touch-start);
                float u = Smooth(t);
                float x = from.X+(aim.X-from.X)*u;
                float y = from.Y+(aim.Y-from.Y)*u;
                planeY = fromPlaneY+(aim.Y-fromPlaneY)*u;
                angle = Aim(x);
                if (phase==Phase.Return)
                {
                    Tip = new PointF(x,y);
                    lift = Clearance;
                    Cel = Pose.Relaxed;
                    return;
                }
                // Stay close to the key plane. The only vertical excursion is
                // releasing the previous key, clearing the tops and pressing.
                float pressure = KeyTravel.PawDepth(now-touch);
                float up = Smooth(t/.46);
                float down = Smooth((t-.64)/.36);
                lift = (initialLift+(Clearance-initialLift)*up)*(1-down);
                float separation = (KeyDrop+Clearance)*(1-initialLift/Clearance);
                float offset = separation*(up-u)+(KeyDrop+Clearance)*u-Clearance*down-KeyDrop*pressure;
                Tip = new PointF(x,y-offset);
                Cel = pressure>=.55f || (initialLift<1 && up<.35f) ? Pose.Pressed : Pose.Relaxed;
            }

            internal bool Update(double now)
            {
                if (!Moving) return false;
                PointF was = Tip;
                Pose pose = Cel;
                float oldAngle = angle, oldLift = lift;
                // Carry time across the boundaries, even after a skipped display tick.
                while (Moving && phase==Phase.Strike && now>=leave) FinishStrike(leave);
                if (phase==Phase.Hover && now>=idleUntil)
                {
                    Sample(idleUntil);
                    Begin(new Stroke(null,rest),idleUntil);
                }
                if (phase==Phase.Return && now>=touch)
                {
                    Reset();
                    return true;
                }
                if (Moving) Sample(now);
                return Tip!=was || Cel!=pose || angle!=oldAngle || lift!=oldLift;
            }

            internal void Draw(Painter painter,BitmapData bits,float scale,Sprite image,bool projection)
            {
                float pitch = cellSize*scale;
                painter.Draw(bits,image,side,angle,pitch,
                    (int)Math.Round((Tip.X+(projection ? 4 : 0))*scale),
                    (int)Math.Round((Tip.Y+(projection ? lift*1.6f-7 : 0))*scale-(projection ? 4*pitch : 0)),projection);
            }
        }
    }
}
