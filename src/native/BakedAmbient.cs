using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Web.Script.Serialization;

namespace Nut65Desk
{
    public sealed class WindowLightSample
    {
        public int[] pool { get; set; }
        public int[] spill { get; set; }
        public int whiteArea { get; set; }
        public double t { get; set; }
    }
    public sealed class AmbientTrack
    {
        public int version { get; set; }
        public double phase { get; set; }
        public double xCycles { get; set; }
        public double speed { get; set; }
        public double duration { get; set; }
        public int[][] palette { get; set; }
        public WindowLightSample[] zones { get; set; }
    }
    public sealed class AmbientCamera
    {
        public int version { get; set; }
        public double[] pixelToLamp { get; set; }
        public Dictionary<string,string> capGroups { get; set; }
        public Dictionary<string,double[]> studio { get; set; }
        public Dictionary<string,double[]> room { get; set; }
    }

    // Every light sample is anchored to the plate in physical millimetres. The
    // rasterized masks belong to a specific camera and stop at opaque casework.
    internal sealed class BakedAmbient
    {
        struct Gap { public int Index, Phase; public byte B,G,R; }
        struct Lens { public int Index; public byte Pool, Core, Saturation, Distance; }
        struct Spill { public int Index; public byte Weight; }
        struct IdlePixel { public int Index; public byte Exposed; }
        readonly Gap[] gaps;
        readonly Lens[] lens;
        readonly Spill[] spill;
        readonly AmbientTrack track;
        const int RedOffset = 1024*3;
        readonly byte[] palette = new byte[RedOffset+3];
        readonly int[] pool=new int[3], edge=new int[3], diffuser=new int[3], reflection=new int[3];
        readonly byte[] falloff=new byte[256];
        readonly Dictionary<string,byte[]> capTables = new Dictionary<string,byte[]>();
        readonly AmbientCamera camera;
        readonly int width;
        readonly int framesPerSecond;
        readonly byte[] capAlpha;
        Gap[] idleGaps, idleMatrix;
        Lens[] idleLens;
        IdlePixel[] idlePixels;
        int shift;
        double frame = -1;
        internal bool Enabled { get; private set; }
        internal bool Flowing { get; private set; }
        internal readonly Rectangle HaloBounds;

        static int Byte(double v) { return Math.Max(0,Math.Min(255,(int)Math.Round(v))); }
        static double Clamp(double v) { return Math.Max(0,Math.Min(1,v)); }
        static double Linear(double v)
        {
            v=Clamp(v/255);
            return v<=.04045 ? v/12.92 : Math.Pow((v+.055)/1.055,2.4);
        }
        static byte Studio(double studio, double room)
        {
            double v=.88*Linear(studio)+.12*Linear(room);
            return (byte)Byte(255*(v<=.0031308 ? 12.92*v : 1.055*Math.Pow(v,1/2.4)-.055));
        }
        static T Read<T>(string path)
        {
            return new JavaScriptSerializer().Deserialize<T>(File.ReadAllText(path));
        }
        static bool Finite(double value) { return !Double.IsNaN(value) && !Double.IsInfinity(value); }
        static bool Color(int[] a)
        {
            return a!=null && a.Length==3 && Array.TrueForAll(a,x=>x>=0 && x<=255);
        }
        static bool Color(double[] a)
        {
            return a!=null && a.Length==3 && Array.TrueForAll(a,x=>Finite(x) && x>=0 && x<=255);
        }
        static void Validate(AmbientTrack track,AmbientCamera camera,BakedViewSpec spec)
        {
            if(camera==null || camera.version!=1 || camera.pixelToLamp==null || camera.pixelToLamp.Length!=9 ||
               !Array.TrueForAll(camera.pixelToLamp,Finite) || camera.studio==null || camera.room==null || camera.capGroups==null ||
               track==null || track.version!=1 || !Finite(track.phase) || !Finite(track.xCycles) || !Finite(track.speed) ||
               !Finite(track.duration) || track.duration<=0 || track.palette==null || track.palette.Length<2 ||
               !Array.TrueForAll(track.palette,Color) || track.zones==null || track.zones.Length<2)
                throw new InvalidDataException("固定视角灯效的颜色或时序格式无效。");
            double previous=-1;
            foreach(var z in track.zones)
            {
                if(z==null || !Finite(z.t) || z.t<0 || z.t<=previous || z.t>track.duration ||
                   z.whiteArea<0 || !Color(z.pool) || !Color(z.spill))
                    throw new InvalidDataException("独立灯窗的颜色或采样时间无效。");
                previous=z.t;
            }
            if(track.zones[0].t!=0 || camera.studio.Count!=camera.room.Count)
                throw new InvalidDataException("固定视角灯效缺少起始帧或材质色组。");
            foreach(var pair in camera.studio)
            {
                double[] target;
                if(!Color(pair.Value) || !camera.room.TryGetValue(pair.Key,out target) || !Color(target))
                    throw new InvalidDataException("固定视角灯效的键帽材质颜色无效。");
            }
            foreach(var key in spec.keys)
            {
                string group;
                if(key==null || key.code==null || !camera.capGroups.TryGetValue(key.code,out group) ||
                   group==null || !camera.studio.ContainsKey(group))
                    throw new InvalidDataException("固定视角灯效缺少键帽材质。");
            }
        }
        internal static bool Available(BakedViewSpec spec)
        {
            if(!File.Exists(Path.Combine(spec.Folder,"ambient.json")))return false;
            if(!(File.Exists(Path.Combine(spec.Folder,"ambient.png"))
                && File.Exists(Path.Combine(spec.Folder,"ambient-case.png"))
                && File.Exists(Path.Combine(Path.GetDirectoryName(spec.Folder),"ambient.json"))))
                throw new InvalidDataException("固定视角缺少已声明的灯效资源。");
            return true;
        }
        internal BakedAmbient(BakedViewSpec spec, int width, int height, byte[] backdrop)
        {
            this.width=width;
            // The lighting changes on a two-second cycle. At unusually large
            // desktop sizes reduce only LED refresh, keeping key travel and
            // the absolute-time phase independent of this sampling rate.
            framesPerSecond=width>2000 ? 15 : width>1500 ? 24 : 30;
            camera=Read<AmbientCamera>(Path.Combine(spec.Folder,"ambient.json"));
            track=Read<AmbientTrack>(Path.Combine(Path.GetDirectoryName(spec.Folder),"ambient.json"));
            Validate(track,camera,spec);
            foreach(var pair in camera.studio)
            {
                var lut=new byte[768];
                for(int c=0;c<3;c++)
                {
                    double target=camera.room[pair.Key][2-c], source=pair.Value[2-c];
                    double slope=Math.Max(.40,Math.Min(1.12,(target+12)/(source+12)));
                    for(int i=0;i<256;i++)lut[256*c+i]=Studio(i,target+(i-source)*slope);
                }
                capTables.Add(pair.Key,lut);
            }
            for(int i=0;i<1024;i++)
            {
                double f=i*track.palette.Length/1024.0;int n=(int)f;
                for(int c=0;c<3;c++)
                {
                    double v=Mix(track.palette[n][2-c],track.palette[(n+1)%track.palette.Length][2-c],f-n);
                    int floor=c==0?32:34;
                    palette[i*3+c]=(byte)Byte(255*Clamp((v-floor)/(255-floor)));
                }
            }
            palette[RedOffset]=6;palette[RedOffset+1]=12;palette[RedOffset+2]=255;
            byte[] field,halo;
            using(var map=new Bitmap(Path.Combine(spec.Folder,"ambient.png")))
            {
                if(map.Width!=spec.width/2 || map.Height!=spec.height)
                    throw new InvalidDataException("灯效图与相机尺寸不符。");
                int h=map.Height/2;
                field=BakedSurface.Scaled(map,new Rectangle(0,0,map.Width,h),new Size(width,height));
                halo=BakedSurface.Scaled(map,new Rectangle(0,h,map.Width,h),new Size(width,height));
            }
            var gs=new List<Gap>();var ls=new List<Lens>();var ss=new List<Spill>();
            var p=camera.pixelToLamp;
            int left=width,top=height,right=-1,bottom=-1;
            for(int y=0;y<height;y++)for(int x=0;x<width;x++)
            {
                int i=4*(y*width+x),alpha=backdrop[i+3];
                if(alpha==0)continue;
                int w=field[i+2],b=field[i+1],core=field[i];
                if(w!=0 || b!=0 || core!=0)
                {
                    double sx=(x+.5)*spec.width/width,sy=(y+.5)*spec.height/height;
                    double denominator=p[6]*sx+p[7]*sy+p[8];
                    double mm=(p[0]*sx+p[1]*sy+p[2])/denominator;
                    if(w!=0)
                    {
                        double coverage=Math.Min(1,w*1.22/255);
                        gs.Add(new Gap{Index=i,Phase=((int)Math.Round(1024*(track.phase+track.xCycles*mm)))&1023,
                            B=(byte)Byte(coverage*(alpha-backdrop[i])),G=(byte)Byte(coverage*(alpha-backdrop[i+1])),
                            R=(byte)Byte(coverage*(alpha-backdrop[i+2]))});
                    }
                    if(b!=0 || core!=0)
                    {
                        double dx=mm-152.14,dz=(p[3]*sx+p[4]*sy+p[5])/denominator-32.81;
                        double a=Math.Max(0,-dx-1.55)/4.2,h=Math.Max(0,dx-1.6)/2.2,v=Math.Max(0,Math.Abs(dz)-5)/3.3;
                        double weight=Math.Min(1,b*1.25/255);
                        ls.Add(new Lens{Index=i,Pool=(byte)Byte(weight*255),Core=(byte)Byte(core*1.1),
                            Saturation=(byte)Byte(255*Clamp((weight-.46)/.45)),
                            Distance=(byte)(weight>.025 ? Byte(32*Math.Sqrt(a*a+h*h+v*v)):255)});
                    }
                }
                int spillWeight=Byte(halo[i]*.42);
                if(spillWeight>0)
                {
                    ss.Add(new Spill{Index=i,Weight=(byte)spillWeight});
                    left=Math.Min(left,x);right=Math.Max(right,x);top=Math.Min(top,y);bottom=Math.Max(bottom,y);
                }
            }
            gaps=gs.ToArray();lens=ls.ToArray();spill=ss.ToArray();
            HaloBounds=right<0?Rectangle.Empty:Rectangle.FromLTRB(left,top,right+1,bottom+1);
            capAlpha=new byte[HaloBounds.Width*HaloBounds.Height];
        }
        internal void Grade(byte[] sprite,string code)
        {
            var lut=capTables[camera.capGroups[code]];
            for(int i=0;i<sprite.Length;i+=4)
            {
                int a=sprite[i+3];if(a==0)continue;
                if(a==255)
                {
                    sprite[i]=lut[sprite[i]];sprite[i+1]=lut[256+sprite[i+1]];sprite[i+2]=lut[512+sprite[i+2]];
                }
                else for(int c=0;c<3;c++)
                    sprite[i+c]=(byte)((a*lut[c*256+Math.Min(255,(255*sprite[i+c]+a/2)/a)]+127)/255);
            }
        }
        internal bool Set(string mode,double seconds)
        {
            bool flowing=mode==AmbientLights.Rainbow,enabled=flowing || mode==AmbientLights.Red;
            double next=flowing ? Math.Floor(Math.Max(0,seconds)*framesPerSecond) : 0;
            if(Enabled==enabled && Flowing==flowing && (!enabled || next==frame))return false;
            Enabled=enabled;Flowing=flowing;frame=next;
            if(!enabled)return true;
            if(!flowing)
            {
                // The separate diffuser keeps its own core and reflections.
                // Do not sample its recorded colour sequence in static mode.
                SetFalloff(.46);
                for(int c=0;c<3;c++)
                {
                    int v=palette[RedOffset+c];
                    reflection[c]=v;edge[c]=Byte(8+.68*v);
                    pool[c]=Byte(16+.9*v);diffuser[c]=Byte(52+.8*v);
                }
                return true;
            }
            double t=frame/framesPerSecond;
            shift=(int)Math.Round((t*track.speed%1)*1024);
            double duration=track.duration,local=t%(duration+1),fade=Clamp(local-duration);
            fade=fade*fade*(3-2*fade);
            int j=0;
            while(j+2<track.zones.Length && track.zones[j+1].t<=local)j++;
            var za=track.zones[j];var zb=track.zones[j+1];var start=track.zones[0];
            double fraction=Clamp((local-za.t)/(zb.t-za.t));
            double area=Mix(Mix(za.whiteArea,zb.whiteArea,fraction),start.whiteArea,fade);
            double spread=.40+.15*Clamp((Math.Sqrt(area)-20)/35);
            SetFalloff(spread);
            int peak=1;
            for(int c=0;c<3;c++)
            {
                int k=2-c;
                pool[c]=Byte(Mix(Mix(za.pool[k],zb.pool[k],fraction),start.pool[k],fade));peak=Math.Max(peak,pool[c]);
                reflection[c]=Byte(Mix(Mix(za.spill[k],zb.spill[k],fraction),start.spill[k],fade));edge[c]=Byte(30+.75*reflection[c]);
            }
            for(int c=0;c<3;c++){diffuser[c]=Byte(195+36.0*pool[c]/peak);pool[c]=Byte(30+.75*pool[c]);}
            return true;
        }
        void SetFalloff(double spread)
        {
            for(int i=0;i<256;i++)falloff[i]=(byte)Byte(255*Math.Exp(-.5*Math.Pow(i/(32*spread),2)));
        }
        int ColorOffset(int phase) { return Flowing ? ((phase+shift)&1023)*3 : RedOffset; }
        static double Mix(double a,double b,double fraction){return a+(b-a)*fraction;}

        // Runs after restoring the case pixels; the subsequent sprite composite
        // provides exact occlusion for movement, multiple held keys and opacity.
        internal void PaintPlate(byte[] target) { PaintPlate(target,gaps,lens); }
        void PaintPlate(byte[] target,Gap[] visibleGaps,Lens[] visibleLens)
        {
            foreach(var g in visibleGaps)
            {
                int i=g.Index,k=ColorOffset(g.Phase);
                target[i]+=(byte)((g.B*palette[k]+127)/255);
                target[i+1]+=(byte)((g.G*palette[k+1]+127)/255);
                target[i+2]+=(byte)((g.R*palette[k+2]+127)/255);
            }
            foreach(var l in visibleLens)
            {
                int i=l.Index,core=(245*Math.Max(l.Core,falloff[l.Distance])+127)/255;
                int halo=(110*(255-core)*l.Pool+32512)/65025;
                int keep=255-core-halo,a=target[i+3];
                for(int c=0;c<3;c++)
                {
                    int rgb=((255-l.Saturation)*edge[c]+l.Saturation*pool[c]+127)/255;
                    target[i+c]=(byte)((keep*target[i+c]+(a*(halo*rgb+core*diffuser[c])+127)/255+127)/255);
                }
            }
        }
        // At rest only a small fraction of the underlying plate can be seen.
        // Cache those offsets once; every dropped tick and key release still
        // evaluates the same physical phase, without replaying all cap sprites.
        internal void PrimeIdle(byte[] coverage)
        {
            idleLens=Array.FindAll(lens,l=>coverage[l.Index/4]!=255);
            var indices=new HashSet<int>();
            foreach(var l in idleLens)indices.Add(l.Index);
            foreach(var s in spill)if(coverage[s.Index/4]!=0)indices.Add(s.Index);
            var plain=new List<Gap>();var overlap=new List<Gap>();
            foreach(var sample in gaps)
            {
                int exposed=255-coverage[sample.Index/4];
                if(exposed==0)continue;
                if(indices.Contains(sample.Index)){overlap.Add(sample);continue;}
                var g=sample;
                g.B=(byte)((g.B*exposed+127)/255);
                g.G=(byte)((g.G*exposed+127)/255);
                g.R=(byte)((g.R*exposed+127)/255);
                if((g.B|g.G|g.R)!=0)plain.Add(g);
            }
            idleMatrix=plain.ToArray();idleGaps=overlap.ToArray();
            var ordered=new List<int>(indices);
            ordered.Sort();
            idlePixels=ordered.ConvertAll(i=>new IdlePixel{Index=i,Exposed=(byte)(255-coverage[i/4])}).ToArray();
        }
        internal void PaintIdle(byte[] pixels,byte[] backdrop,byte[] rest)
        {
            foreach(var g in idleMatrix)
            {
                int i=g.Index,k=ColorOffset(g.Phase);
                pixels[i]=(byte)Math.Min(rest[i+3],rest[i]+(g.B*palette[k]+127)/255);
                pixels[i+1]=(byte)Math.Min(rest[i+3],rest[i+1]+(g.G*palette[k+1]+127)/255);
                pixels[i+2]=(byte)Math.Min(rest[i+3],rest[i+2]+(g.R*palette[k+2]+127)/255);
            }
            foreach(var p in idlePixels)
            {
                int i=p.Index;
                pixels[i]=backdrop[i];pixels[i+1]=backdrop[i+1];pixels[i+2]=backdrop[i+2];pixels[i+3]=backdrop[i+3];
            }
            PaintPlate(pixels,idleGaps,idleLens);
            foreach(var p in idlePixels)
            {
                int i=p.Index;
                for(int c=0;c<3;c++)
                {
                    int delta=(pixels[i+c]-backdrop[i+c])*p.Exposed;
                    pixels[i+c]=(byte)Math.Min(rest[i+3],Math.Max(0,rest[i+c]+(delta+(delta<0?-127:127))/255));
                }
                pixels[i+3]=rest[i+3];
            }
            PaintReflections(pixels);
        }
        internal void ResetCapMask(){ Array.Clear(capAlpha,0,capAlpha.Length); }
        internal void IncludeCap(Rectangle rect,byte[] sprite)
        {
            var part=Rectangle.Intersect(rect,HaloBounds);
            for(int y=part.Top;y<part.Bottom;y++)
            {
                int at=(y-HaloBounds.Y)*HaloBounds.Width+part.X-HaloBounds.X;
                int src=4*((y-rect.Y)*rect.Width+part.X-rect.X)+3;
                for(int x=part.X;x<part.Right;x++,at++,src+=4)
                {
                    int a=sprite[src];capAlpha[at]=(byte)(a+((255-a)*capAlpha[at]+127)/255);
                }
            }
        }
        internal void PaintReflections(byte[] target)
        {
            foreach(var s in spill)
            {
                int i=s.Index,n=i/4;
                int coverage=capAlpha[(n/width-HaloBounds.Y)*HaloBounds.Width+n%width-HaloBounds.X];
                int a=(coverage*s.Weight+127)/255;if(a==0)continue;
                int alpha=target[i+3];
                for(int c=0;c<3;c++)
                    target[i+c]=(byte)(((255-a)*target[i+c]+a*reflection[c]*alpha/255+127)/255);
            }
        }
    }
}
