using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace Nut65Desk
{
    internal enum Glyph
    {
        None, Grid, List, Heart, Cloud, Refresh, Download, Search,
        Close, Down, Sort, Expand, Palette, Paw, Sun, Layers, Desktop, Keyboard, Sliders, Trash, More, Back, Plus, Copy
    }
    internal enum Style { Outline, Action, Soft, Tab, Choice, Quiet, Segment }

    internal static class PaintKit
    {
        internal static Color Hex(int n) { return Color.FromArgb(255,(n>>16)&255,(n>>8)&255,n&255); }
        internal static readonly Color Page=Hex(0xf5f6fa), Rail=Color.White, Tile=Color.White,
            Edge=Hex(0xe2e4ed), Ink=Hex(0x1b1c2d), Dim=Hex(0x656b80), Muted=Hex(0x777d90), SegmentTrack=Hex(0xe9ebf2),
            Accent=Hex(0x634ee9), Tint=Hex(0xeeeafe), Deep=Hex(0x5440cf), Soft=Hex(0xf0f1f6),
            Green=Hex(0x0a8066), Pink=Hex(0xe45575), Orange=Hex(0xb15a13);
        internal static readonly Font Normal=FontOf(9.8f), Strong=FontOf(10,true), Small=FontOf(8.9f),
            Meta=FontOf(8.5f), Title=FontOf(15,true),
            Model=new Font("Segoe UI",12,FontStyle.Bold),
            ModelBig=new Font("Segoe UI",16.5f,FontStyle.Bold);
        private static Font FontOf(float size,bool bold=false)
        { return new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Point); }

        internal static GraphicsPath Path(RectangleF r,float radius)
        {
            GraphicsPath path=new GraphicsPath();
            float d=Math.Min(Math.Min(r.Width,r.Height),radius*2);
            if(d<=1) {path.AddRectangle(r);return path;}
            path.AddArc(r.Left,r.Top,d,d,180,90);path.AddArc(r.Right-d,r.Top,d,d,270,90);
            path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
            path.CloseFigure();return path;
        }
        internal static void Box(Graphics g,RectangleF r,float radius,Color fill,Color edge,float stroke=1)
        {
            if(r.Width<=1||r.Height<=1)return;
            using(var path=Path(r,radius))
            {
                if(fill.A>0)using(var b=new SolidBrush(fill))g.FillPath(b,path);
                if(edge.A>0)using(var p=new Pen(edge,stroke))g.DrawPath(p,path);
            }
        }
        internal static void Line(Graphics g,string text,Rectangle r,Font font,Color color,bool right=false)
        {
            if(r.Width<1||r.Height<1||String.IsNullOrEmpty(text))return;
            TextRenderer.DrawText(g,text,font,r,color,TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|
                TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding|
                (right?TextFormatFlags.Right:TextFormatFlags.Left));
        }
        internal static void Center(Graphics g,string text,Rectangle r,Font font,Color color)
        {
            TextRenderer.DrawText(g,text,font,r,color,TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|
                TextFormatFlags.HorizontalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding);
        }
        internal static int Measure(string text,Font font)
        {
            return TextRenderer.MeasureText(text,font,Size.Empty,TextFormatFlags.SingleLine|
                TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding).Width;
        }

        // All interface icons use a common stroke and 24-unit coordinate space.
        internal static void Icon(Graphics g,Glyph kind,float x,float y,float size,Color color,bool filled=false)
        {
            if(kind==Glyph.None||size<=0)return;
            GraphicsState state=g.Save();
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TranslateTransform(x,y);g.ScaleTransform(size/24f,size/24f);
            using(var p=new Pen(color,1.8f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
            using(var b=new SolidBrush(color))
            {
                Action<float[]> line=delegate(float[] v) {
                    var pts=new PointF[v.Length/2];for(int i=0;i<pts.Length;i++)pts[i]=new PointF(v[2*i],v[2*i+1]);
                    g.DrawLines(p,pts);
                };
                switch(kind)
                {
                    case Glyph.Plus:
                        p.Width=2.4f;g.DrawLine(p,12,3,12,21);g.DrawLine(p,3,12,21,12);break;
                    case Glyph.Copy:
                        g.DrawRectangle(p,8,8,12,13);line(new float[]{5,16,3,16,3,3,15,3,15,5});break;
                    case Glyph.More:for(int i=5;i<=19;i+=7)g.FillEllipse(b,i-1.65f,10.35f,3.3f,3.3f);break;
                    case Glyph.Back:line(new float[]{11,4,3,12,11,20});g.DrawLine(p,4,12,21,12);break;
                    case Glyph.Grid:
                        for(int i=0;i<4;i++)Box(g,new RectangleF(3+10.5f*(i%2),3+10.5f*(i/2),7.5f,7.5f),1.8f,
                            filled?color:Color.Transparent,color,1.8f);break;
                    case Glyph.List:
                        for(int i=5;i<=19;i+=7){g.FillEllipse(b,2,i-1.5f,3,3);g.DrawLine(p,9,i,21,i);}break;
                    case Glyph.Heart:
                        using(var h=new GraphicsPath()){
                            h.AddBezier(12,21,7,17,2,13,2,8.5f);
                            h.AddBezier(2,8.5f,2,2,9,1.5f,12,6);
                            h.AddBezier(12,6,15,1.5f,22,2,22,8.5f);
                            h.AddBezier(22,8.5f,22,13,17,17,12,21);
                            h.CloseFigure();if(filled)g.FillPath(b,h);g.DrawPath(p,h);
                        }break;
                    case Glyph.Cloud:
                        g.DrawBezier(p,7,19,0,19,0,10,5,10);g.DrawBezier(p,5,10,6,1,18,2,18,10);
                        g.DrawBezier(p,18,10,24,10,24,19,17,19);g.DrawLine(p,7,19,17,19);break;
                    case Glyph.Download:
                        line(new float[]{3,15,3,20,21,20,21,15});
                        g.DrawLine(p,12,3,12,15);
                        line(new float[]{7,10,12,15,17,10});break;
                    case Glyph.Refresh:
                        g.DrawArc(p,3.5f,3.5f,17,17,201,137);g.DrawArc(p,3.5f,3.5f,17,17,21,137);
                        line(new float[]{20.5f,3.5f,20.5f,9,15,9});line(new float[]{3.5f,20.5f,3.5f,15,9,15});break;
                    case Glyph.Search:g.DrawEllipse(p,3,3,13.7f,13.7f);g.DrawLine(p,15,15,21,21);break;
                    case Glyph.Close:g.DrawLine(p,6,6,18,18);g.DrawLine(p,18,6,6,18);break;
                    case Glyph.Down:line(new float[]{6,9,12,15,18,9});break;
                    case Glyph.Sort:
                        g.DrawLine(p,3,6,15,6);g.DrawLine(p,3,12,12,12);g.DrawLine(p,3,18,9,18);
                        line(new float[]{14,15,18,19,22,15});g.DrawLine(p,18,5,18,19);break;
                    case Glyph.Expand:
                        line(new float[]{4,10,4,4,10,4});line(new float[]{14,4,20,4,20,10});
                        line(new float[]{4,14,4,20,10,20});line(new float[]{14,20,20,20,20,14});break;
                    case Glyph.Palette:
                        g.DrawBezier(p,12,21,1,21,-2,5,10,3);g.DrawBezier(p,10,3,22,1,26,16,16,15);
                        g.DrawBezier(p,16,15,11,15,18,21,12,21);
                        foreach(var pt in new[]{new Point(7,12),new Point(10,8),new Point(15,8),new Point(18,11)})
                            g.FillEllipse(b,pt.X-1.3f,pt.Y-1.3f,2.6f,2.6f);break;
                    case Glyph.Paw:
                        g.FillEllipse(b,2,8,4,5.5f);g.FillEllipse(b,7,3,4.2f,6);g.FillEllipse(b,13,3,4.2f,6);g.FillEllipse(b,18,8,4,5.5f);
                        using(var h=new GraphicsPath()){
                            h.AddBezier(5,17,10,8,14,8,19,17);h.AddBezier(19,17,22,24,15,20,12,20);
                            h.AddBezier(12,20,9,20,2,24,5,17);g.FillPath(b,h);
                        }break;
                    case Glyph.Sun:
                        g.DrawEllipse(p,7.5f,7.5f,9,9);
                        g.TranslateTransform(12,12);
                        for(int i=0;i<8;i++){g.DrawLine(p,0,-8,0,-10);g.RotateTransform(45);}break;
                    case Glyph.Layers:
                        line(new float[]{2,8,12,3,22,8,12,13,2,8});
                        line(new float[]{3,13,12,17.5f,21,13});line(new float[]{3,17,12,21.5f,21,17});break;
                    case Glyph.Desktop:
                        Box(g,new RectangleF(2,4,20,13),2,Color.Transparent,color,1.8f);g.DrawLine(p,8,21,16,21);g.DrawLine(p,12,17,12,21);break;
                    case Glyph.Keyboard:
                        Box(g,new RectangleF(1.5f,5,21,14),2.5f,Color.Transparent,color,1.8f);
                        for(int i=0;i<10;i++)g.FillEllipse(b,4.2f+i%5*3.4f,8+i/5*3.4f,1.9f,1.9f);g.DrawLine(p,8,16,16,16);break;
                    case Glyph.Sliders:
                        g.DrawLine(p,3,7,7,7);g.DrawLine(p,12,7,21,7);g.DrawEllipse(p,7,4.6f,5,5);
                        g.DrawLine(p,3,17,12,17);g.DrawLine(p,17,17,21,17);g.DrawEllipse(p,12,14.5f,5,5);break;
                    case Glyph.Trash:
                        g.DrawLine(p,3,6,21,6);g.DrawLine(p,9,3,15,3);line(new float[]{5,6,7,21,17,21,19,6});
                        g.DrawLine(p,10,10,10,17);g.DrawLine(p,14,10,14,17);break;
                }
            }
            g.Restore(state);
        }

        internal static Button Button(string text,EventHandler click,Glyph icon=Glyph.None,Style style=Style.Outline)
        {
            var b=new GalleryButton { Text=text, Mark=icon, Kind=style };
            b.Click+=click;
            return b;
        }
        internal static void On(Button b,bool active)
        {
            var control=(GalleryButton)b;
            if(control.Active==active)return;
            control.Active=active;control.Invalidate();
        }
        internal static Label Label(string text,Font font=null)
        {
            return new Label { Text=text,Font=font??Normal,ForeColor=Ink,AutoEllipsis=true,
                TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false,BackColor=Color.Transparent };
        }
        internal static Color Blend(Color c,Color to,double amount)
        {
            return Color.FromArgb((int)(c.R+(to.R-c.R)*amount),(int)(c.G+(to.G-c.G)*amount),(int)(c.B+(to.B-c.B)*amount));
        }

        // Tint each preview from the keyboard pixels. The off-screen bitmap is small,
        // and the weak reference lets its tint expire with the thumbnail.
        private sealed class Swatch
        {
            internal Color Tone;
            internal Rectangle Content;
            internal Swatch(Image image)
            {
                using(var sample=new Bitmap(96,60))
                using(var g=Graphics.FromImage(sample))
                {
                    g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                    g.DrawImage(image,0,0,96,60);
                    double red=0,green=0,blue=0,total=0;
                    int l=96,r=0,t=60,b=0;
                    for(int y=0;y<60;y++)for(int x=0;x<96;x++)
                    {
                        var c=sample.GetPixel(x,y);
                        if(c.A>=16){l=Math.Min(x,l);r=Math.Max(x+1,r);t=Math.Min(y,t);b=Math.Max(y+1,b);}
                        if(c.A<156)continue;
                        double weight=.08+Math.Pow(c.GetSaturation(),2);
                        red+=c.R*weight;green+=c.G*weight;blue+=c.B*weight;total+=weight;
                    }
                    Content=l>=r||t>=b?new Rectangle(0,0,image.Width,image.Height):Rectangle.FromLTRB(
                        Math.Max(0,l-1)*image.Width/96,Math.Max(0,t-1)*image.Height/60,
                        Math.Min(96,r+1)*image.Width/96,Math.Min(60,b+1)*image.Height/60);
                    Tone=total<1?Dim:Color.FromArgb((int)(red/total),(int)(green/total),(int)(blue/total));
                }
            }
        }
        private static readonly ConditionalWeakTable<Image,Swatch> tones=new ConditionalWeakTable<Image,Swatch>();
        internal static Color Tone(Image i)
        {return i==null?Dim:tones.GetValue(i,x=>new Swatch(x)).Tone;}
        internal static void Stage(Graphics g,Rectangle r,Image image,bool full)
        {
            if(r.Width<2||r.Height<2)return;
            var tone=Tone(image);
            bool light=tone.GetBrightness()>.70;
            var a=Blend(Hex(0xf8f9fd),tone,light?.23:.044);
            var z=Blend(Hex(light?0xbcc0d0:0xe8e9f4),tone,light?.29:.14);
            using(var b=new LinearGradientBrush(r,a,z,75))g.FillRectangle(b,r);
            if(!full)return;
            int step=Math.Max(11,r.Width/20);
            using(var brush=new SolidBrush(Color.FromArgb(22,Ink)))
                for(int i=r.X+step/2;i<r.Right;i+=step)for(int j=r.Y+step/2;j<r.Bottom;j+=step)
                    g.FillEllipse(brush,i,j,step*.095f,step*.095f);
        }
        internal static void Fit(Graphics g,Image img,Rectangle r)
        {
            if(img==null||r.Width<1||r.Height<1)return;
            var src=tones.GetValue(img,x=>new Swatch(x)).Content;
            float size=Math.Min(r.Width/(float)src.Width,r.Height/(float)src.Height);
            int w=Math.Max(1,(int)(src.Width*size)),h=Math.Max(1,(int)(src.Height*size));
            var dst=new Rectangle(r.X+(r.Width-w)/2,r.Y+(r.Height-h)/2,w,h);
            var state=g.Save();
            using(var shadow=new GraphicsPath())
            {
                shadow.AddEllipse(dst.Left,dst.Bottom-h*.32f,w,Math.Max(1,h*.48f));
                using(var b=new PathGradientBrush(shadow))
                {
                    b.CenterColor=Color.FromArgb(62,24,28,46);
                    b.SurroundColors=new[]{Color.Transparent};
                    g.FillPath(b,shadow);
                }
            }
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            g.DrawImage(img,dst,src,GraphicsUnit.Pixel);
            g.Restore(state);
        }
    }

    internal sealed class GalleryButton : Button
    {
        internal Glyph Mark;
        internal Style Kind;
        internal bool Active,Chevron;
        private bool hot,down;
        internal GalleryButton()
        {
            FlatStyle=FlatStyle.Flat; FlatAppearance.BorderSize=0;
            Font=PaintKit.Normal; UseMnemonic=false;Cursor=Cursors.Hand; Margin=Padding.Empty;
            UseVisualStyleBackColor=false;
            SetStyle(ControlStyles.UserPaint|ControlStyles.DoubleBuffer|ControlStyles.ResizeRedraw,true);
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);down=hot=false;Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);down=true;Invalidate();}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);down=false;Invalidate();}
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            // ButtonBase skips the background pass. Cover the reused buffer, including the rounded corners.
            using(var background=new SolidBrush(BackColor))g.FillRectangle(background,ClientRectangle);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var s=g.DpiX/96f;
            bool tab=Kind==Style.Tab;
            bool outline=Kind==Style.Outline||Kind==Style.Choice;
            bool main=Kind==Style.Action;
            Color fill=main?PaintKit.Accent:Kind==Style.Soft?PaintKit.Tint:outline?Color.White:Color.Transparent;
            Color edge=outline?PaintKit.Edge:Color.Transparent;
            Color fg=main?Color.White:Kind==Style.Soft?PaintKit.Deep:
                Kind==Style.Quiet||tab||Kind==Style.Segment?PaintKit.Dim:PaintKit.Ink;
            if(Active)
            {
                fill=tab?Color.Transparent:Kind==Style.Segment?Color.White:PaintKit.Tint;
                fg=Mark==Glyph.Heart?PaintKit.Pink:PaintKit.Deep;
                if(Kind==Style.Choice)edge=PaintKit.Hex(0xbab1ff);
            }
            if((hot||down)&&Enabled)
            {
                if(!Active||down)fill=main?PaintKit.Deep:down?PaintKit.Hex(0xe3defe):PaintKit.Soft;
                if(outline)edge=PaintKit.Hex(0xbab4e1);
                if(!main)fg=Mark==Glyph.Heart?PaintKit.Pink:PaintKit.Deep;
            }
            if(!Enabled){fill=PaintKit.Soft;fg=PaintKit.Muted;edge=Color.Transparent;}
            var rect=new RectangleF(.65f*s,.65f*s,Width-1.3f*s,Height-1.3f*s);
            PaintKit.Box(g,rect,(Kind==Style.Segment?6:8)*s,fill,edge,s);
            if(Focused&&ShowFocusCues)
            {
                rect.Inflate(-2*s,-2*s);
                PaintKit.Box(g,rect,5*s,Color.Transparent,main?Color.White:PaintKit.Accent,s);
            }
            if(tab && Active)PaintKit.Box(g,new RectangleF(Width*.23f,Height-4*s,Width*.54f,3*s),1.5f*s,PaintKit.Accent,Color.Transparent);
            int icon=Mark==Glyph.None?0:(int)((Mark==Glyph.Plus?21:17)*s);
            int gap=icon==0||Text.Length==0?0:(int)(7*s);
            int right=(int)(5*s),tail=Chevron?(int)(19*s):0;
            var font=Active&&tab?PaintKit.Strong:Font;
            int tw=Text.Length==0?0:PaintKit.Measure(Text,font);
            int left=Math.Max((int)(4*s),(Width-icon-gap-tw-tail)/2);
            if(icon>0)
            {
                PaintKit.Icon(g,Mark,left,(Height-icon)/2f,icon,fg,
                    Active&&(Mark==Glyph.Heart||Mark==Glyph.Grid));left+=icon+gap;
            }
            PaintKit.Line(g,Text,new Rectangle(left,0,Width-left-right-tail,Height),font,fg);
            if(Chevron)PaintKit.Icon(g,Glyph.Down,Math.Min(left+tw+4*s,Width-right-14*s),(Height-14*s)/2,14*s,fg);
        }
    }

    internal sealed class PreviewBox : PictureBox
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            float s=g.DpiX/96;
            using(var path=PaintKit.Path(new RectangleF(0,0,Width-1,Height-1),12*s))
            {
                var clip=g.Save();g.SetClip(path,CombineMode.Intersect);
                PaintKit.Stage(g,ClientRectangle,Image,true);
                var area=ClientRectangle;area.Inflate(-Width/16,-Math.Max((int)(26*s),Height/10));
                PaintKit.Fit(g,Image,area);g.Restore(clip);
            }
            if(Image!=null)
            {
                PaintKit.Box(g,new RectangleF(Width-37*s,9*s,28*s,28*s),7*s,Color.FromArgb(223,Color.White),Color.Transparent);
                PaintKit.Icon(g,Glyph.Expand,Width-31*s,15*s,16*s,PaintKit.Ink);
            }
        }
    }
}
