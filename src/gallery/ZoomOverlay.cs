using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Nut65Desk
{
    internal sealed class ZoomOverlay : Control
    {
        private readonly float scale;
        private readonly string[] labels;
        private readonly Action<int> select;
        private readonly Control previousFocus;
        private Bitmap backdrop,background,photo,shadow;
        private RectangleF content;
        private Color matte;
        private bool loading;
        private int selected;
        private float zoom=1;
        // Normalized client coordinates keep the same framing on resize and image upgrades.
        private PointF center=new PointF(.5f,.5f);
        private Point last;
        private const int Outside=-1,Picture=-2,Dismiss=-3,None=-4;
        private int pressed=None,hover=None;
        private int D(int n){return (int)Math.Round(n*scale);}
        internal Bitmap Image {get{return photo;}}

        private ZoomOverlay(Form owner,float factor,string[] names,int index,Action<int> choose)
        {
            scale=factor;labels=names??new string[0];selected=index;select=choose;
            previousFocus=owner.ActiveControl;
            DoubleBuffered=true;Dock=DockStyle.Fill;
            SetStyle(ControlStyles.Opaque|ControlStyles.Selectable|ControlStyles.ResizeRedraw,true);
            AccessibleName="放大预览";
            AccessibleDescription="滚轮缩放，拖动平移，按 Esc 关闭"+(labels.Length>1?"，方向键切换视角":"");
        }

        // Ownership of each bitmap passes to the overlay, including late async results.
        internal static ZoomOverlay Open(Form owner,float scale,Bitmap image,string[] labels=null,
            int selected=0,Action<int> select=null)
        {
            var overlay=new ZoomOverlay(owner,scale,labels,selected,select);
            try
            {
                overlay.SetImage(image);
                overlay.loading=image==null;
                overlay.CaptureBackdrop(owner);
                owner.Controls.Add(overlay);
                overlay.BringToFront();overlay.Focus();
                return overlay;
            }
            catch{overlay.Dispose();throw;}
        }

        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hwnd,IntPtr dc,int flags);
        private void CaptureBackdrop(Form owner)
        {
            // Capture only our own client area, before adding this control. Store the
            // filtered reduction and interpolate it back to client size when painting.
            int w=owner.ClientSize.Width,h=owner.ClientSize.Height;
            if(w<1||h<1)return;
            using(var frame=new Bitmap(w,h,PixelFormat.Format24bppRgb))
            {
                using(var g=Graphics.FromImage(frame))
                {
                    var dc=g.GetHdc();
                    try{if(!PrintWindow(owner.Handle,dc,3))return;}
                    finally{g.ReleaseHdc(dc);}
                }
                backdrop=new Bitmap(Math.Max(1,w/D(6)),Math.Max(1,h/D(6)),PixelFormat.Format32bppArgb);
                using(var g=Graphics.FromImage(backdrop))
                using(var edges=new ImageAttributes())
                {
                    edges.SetWrapMode(WrapMode.TileFlipXY);
                    g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                    g.PixelOffsetMode=PixelOffsetMode.Half;
                    g.DrawImage(frame,new Rectangle(Point.Empty,backdrop.Size),0,0,w,h,GraphicsUnit.Pixel,edges);
                }
                Frost(backdrop);
            }
        }

        // Three separable passes approximate a wide Gaussian on a reduced client snapshot.
        // Restore some chroma after diffusion, then add cool translucent white glass.
        private static void Frost(Bitmap frame,bool silhouette=false)
        {
            int w=frame.Width,h=frame.Height;
            var data=frame.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
            try
            {
                var pixels=new byte[w*h*4];
                var tmp=new byte[pixels.Length];
                Marshal.Copy(data.Scan0,pixels,0,pixels.Length);
                for(int i=0;i<3;i++)
                {
                    BlurAxis(pixels,tmp,w,h,4,w*4,silhouette?1:5);
                    BlurAxis(tmp,pixels,h,w,w*4,4,silhouette?1:5);
                }
                for(int i=0;!silhouette&&i<pixels.Length;i+=4)
                {
                    double luma=pixels[i]*.072+pixels[i+1]*.715+pixels[i+2]*.213;
                    for(int c=0;c<3;c++)
                    {
                        double color=.71*luma+1.21*(pixels[i+c]-luma)+.29*(c==0?255:244);
                        pixels[i+c]=(byte)Math.Max(0,Math.Min(255,color+.5));
                    }
                }
                Marshal.Copy(pixels,0,data.Scan0,pixels.Length);
            }
            finally {frame.UnlockBits(data);}
        }
        private static void BlurAxis(byte[] source,byte[] dest,int length,int lines,int stride,int pitch,int radius)
        {
            for(int row=0;row<lines;row++)
                for(int channel=0;channel<4;channel++)
                {
                    int first=row*pitch+channel,sum=0;
                    for(int k=-radius;k<=radius;k++)
                        sum+=source[first+Math.Max(0,Math.Min(length-1,k))*stride];
                    for(int j=0;j<length;j++)
                    {
                        dest[first+j*stride]=(byte)((sum+radius)/(radius*2+1));
                        sum+=source[first+Math.Min(length-1,j+radius+1)*stride]
                             -source[first+Math.Max(0,j-radius)*stride];
                    }
                }
        }

        internal void SetImage(Bitmap image,bool reset=true)
        {
            if(IsDisposed||Disposing){if(image!=null)image.Dispose();return;}
            if(!reset&&photo!=null&&image==null)return;
            if(photo!=null&&photo!=image)photo.Dispose();
            if(shadow!=null){shadow.Dispose();shadow=null;}
            photo=image;loading=false;
            if(reset){zoom=1;center=new PointF(.5f,.5f);}
            if(photo!=null)
            {
                content=new Rectangle(Point.Empty,photo.Size);
                matte=photo.GetPixel(0,0);
                if(matte.A==255)
                {
                    // JPEG compression can leave a pale fringe along the outermost pixels.
                    int inset=Math.Min(photo.Width,photo.Height)/96;
                    content.Inflate(-inset,-inset);
                    matte=photo.GetPixel(2*inset,2*inset);
                }
                else
                {
                    // A small, low-pass copy of the alpha channel follows the actual silhouette.
                    float ratio=128f/Math.Max(photo.Width,photo.Height);
                    int w=Math.Max(1,(int)(photo.Width*ratio)),h=Math.Max(1,(int)(photo.Height*ratio));
                    shadow=new Bitmap(w+8,h+8);
                    using(var g=Graphics.FromImage(shadow))
                    using(var tint=new ImageAttributes())
                    {
                        tint.SetColorMatrix(new ColorMatrix{Matrix00=0,Matrix11=0,Matrix22=0,Matrix33=.26f});
                        g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                        g.DrawImage(photo,new Rectangle(4,4,w,h),0,0,photo.Width,photo.Height,GraphicsUnit.Pixel,tint);
                    }
                    // Baked views include different amounts of transparent padding.
                    // Measure the reduced alpha mask so each view fits by its visible keys.
                    int l=w,t=h,r=0,b=0;
                    for(int y=0;y<h;y++)for(int x=0;x<w;x++)
                    {
                        if(shadow.GetPixel(x+4,y+4).A<5)continue;
                        l=Math.Min(l,x);r=Math.Max(r,x+1);t=Math.Min(t,y);b=Math.Max(b,y+1);
                    }
                    Frost(shadow,true);
                    if(l<r&&t<b)content=RectangleF.FromLTRB(Math.Max(0,l-1)*photo.Width/(float)w,
                        Math.Max(0,t-1)*photo.Height/(float)h,Math.Min(w,r+1)*photo.Width/(float)w,
                        Math.Min(h,b+1)*photo.Height/(float)h);
                }
            }
            Invalidate();
        }

        internal void Close()
        {
            if(IsDisposed||Disposing)return;
            Dispose();
            if(previousFocus!=null&&previousFocus.CanFocus)previousFocus.Focus();
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing)
            {
                if(photo!=null)photo.Dispose();
                if(shadow!=null)shadow.Dispose();
                if(backdrop!=null)backdrop.Dispose();
                if(background!=null)background.Dispose();
                photo=shadow=backdrop=background=null;
            }
            base.Dispose(disposing);
        }

        private RectangleF ImageBounds
        {
            get
            {
                if(photo==null)return RectangleF.Empty;
                float room=Math.Max(1,Height-D(labels.Length>1?148:106));
                float fit=Math.Min(Width*.89f/content.Width,room/content.Height)*zoom;
                float w=fit*content.Width,h=fit*content.Height;
                return new RectangleF(center.X*Width-w/2,center.Y*Height-h/2,w,h);
            }
        }
        private Rectangle CloseBounds {get{return new Rectangle(Width-D(60),D(20),D(40),D(40));}}
        private Rectangle Picker
        {
            get
            {
                if(labels.Length<2||select==null)return Rectangle.Empty;
                int w=Math.Min(Width-D(24),D(68)*labels.Length+D(8));
                return new Rectangle((Width-w)/2,Height-D(66),w,D(42));
            }
        }
        private Rectangle Option(int i)
        {
            var r=Picker;
            int w=(r.Width-D(8))/labels.Length;
            return new Rectangle(r.X+D(4)+i*w,r.Y+D(4),w,r.Height-D(8));
        }

        private int Hit(Point p)
        {
            if(CloseBounds.Contains(p))return Dismiss;
            if(Picker.Contains(p))
            {
                for(int i=0;i<labels.Length;i++)if(Option(i).Contains(p))return i;
                return None;
            }
            var r=ImageBounds;
            if(!r.Contains(p))return Outside;
            int x=Math.Min(photo.Width-1,(int)(content.X+(p.X-r.X)*content.Width/r.Width));
            int y=Math.Min(photo.Height-1,(int)(content.Y+(p.Y-r.Y)*content.Height/r.Height));
            if(shadow!=null)return photo.GetPixel(x,y).A<16?Outside:Picture;
            // Only dismiss on exposed studio background, never on a similar-colored
            // key surrounded by other pixels.
            if(OnMatte(x,y))
            {
                int dx=x<photo.Width/2?-1:1,dy=y<photo.Height/2?-1:1;
                int i=x+dx,j=y+dy;
                while(content.Contains(i,y)&&OnMatte(i,y))i+=dx;
                if(!content.Contains(i,y))return Outside;
                while(content.Contains(x,j)&&OnMatte(x,j))j+=dy;
                if(!content.Contains(x,j))return Outside;
            }
            return Picture;
        }
        private bool OnMatte(int x,int y)
        {
            var c=photo.GetPixel(x,y);
            return Math.Abs(c.R-matte.R)<5&&Math.Abs(c.G-matte.G)<5&&Math.Abs(c.B-matte.B)<5;
        }

        private void Choose(int index)
        {
            if(index==selected||select==null)return;
            selected=index;
            SetImage(null);loading=true;
            select(index);
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
        {
            if(keyData==Keys.Escape){Close();return true;}
            if((keyData&Keys.KeyCode)==Keys.Tab||keyData==(Keys.Control|Keys.F))return true;
            if(keyData==Keys.Left||keyData==Keys.Right)
            {
                if(labels.Length>1)Choose((selected+(keyData==Keys.Right?1:-1)+labels.Length)%labels.Length);
                return true;
            }
            return base.ProcessCmdKey(ref msg,keyData);
        }

        private void MoveCenter(float x,float y)
        {
            var r=ImageBounds;
            // Keep a reachable piece of the image in the viewport, even at high zoom.
            float dx=Math.Max(0,r.Width/2-D(48)),dy=Math.Max(0,r.Height/2-D(48));
            center=new PointF(Math.Max(-dx,Math.Min(Width+dx,x))/Width,Math.Max(-dy,Math.Min(Height+dy,y))/Height);
            Invalidate();
        }
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if(photo!=null&&Width>0&&Height>0)MoveCenter(center.X*Width,center.Y*Height);
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if(photo==null||Width<1||Height<1)return;
            var handled=e as HandledMouseEventArgs;
            if(handled!=null)handled.Handled=true;
            float old=zoom;
            zoom=(float)Math.Max(.12,Math.Min(16,zoom*Math.Pow(1.16,e.Delta/120.0)));
            MoveCenter(e.X+(center.X*Width-e.X)*zoom/old,e.Y+(center.Y*Height-e.Y)*zoom/old);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if(e.Button!=MouseButtons.Left)return;
            Focus();last=e.Location;pressed=Hit(last);Capture=true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            // Dragging from the backdrop can recover a panned image. A click dismisses it.
            if(pressed==Outside&&photo!=null&&(Math.Abs(e.X-last.X)>D(4)||Math.Abs(e.Y-last.Y)>D(4)))
                pressed=Picture;
            if(pressed==Picture&&Width>0&&Height>0)
            {
                MoveCenter(center.X*Width+e.X-last.X,center.Y*Height+e.Y-last.Y);
                last=e.Location;
                return;
            }
            int target=Hit(e.Location);
            Cursor=target==Picture?Cursors.SizeAll:target==Dismiss||target>=0?Cursors.Hand:Cursors.Default;
            if(hover!=target){hover=target;Invalidate(CloseBounds);Invalidate(Picker);}
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover=None;Invalidate(CloseBounds);Invalidate(Picker);
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if(!Capture)pressed=None;
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if(e.Button!=MouseButtons.Left)return;
            int down=pressed;pressed=None;Capture=false;
            if(!ClientRectangle.Contains(e.Location)||down!=Hit(e.Location))return;
            if(down==Dismiss||down==Outside)Close();
            else if(down>=0)Choose(down);
        }

        private void PaintPhoto(Graphics g)
        {
            var r=ImageBounds;
            if(shadow!=null)
            {
                float fit=r.Width/content.Width;
                float padX=photo.Width*fit*4/(shadow.Width-8),padY=photo.Height*fit*4/(shadow.Height-8);
                g.DrawImage(shadow,r.X-content.X*fit-padX,r.Y-content.Y*fit+D(9)-padY,
                    photo.Width*fit+2*padX,photo.Height*fit+2*padY);
            }
            else if(!r.Contains(ClientRectangle))
            {
                // The showcase JPEGs already contain a light studio floor. Extend that
                // color past the edges, fading into the blur without keying out pale keys.
                var outer=RectangleF.Inflate(r,D(94),D(94));
                using(var path=new GraphicsPath())
                {
                    path.AddRectangle(outer);
                    using(var b=new PathGradientBrush(path))
                    {
                        b.CenterColor=matte;
                        b.SurroundColors=new[]{Color.FromArgb(0,matte)};
                        b.FocusScales=new PointF((r.Width+2)/outer.Width,(r.Height+2)/outer.Height);
                        g.FillRectangle(b,outer);
                    }
                }
            }
            // Draw just the visible source pixels, even when zoomed far in.
            var visible=Rectangle.Intersect(Rectangle.Round(r),ClientRectangle);
            if(visible.Width<1||visible.Height<1)return;
            float sx=content.Width/r.Width,sy=content.Height/r.Height;
            g.InterpolationMode=sx>1?InterpolationMode.HighQualityBicubic:InterpolationMode.Bilinear;
            using(var edges=new ImageAttributes())
            {
                edges.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(photo,visible,content.X+(visible.X-r.X)*sx,content.Y+(visible.Y-r.Y)*sy,
                    visible.Width*sx,visible.Height*sy,GraphicsUnit.Pixel,edges);
            }
        }
        private void PaintBackdrop(Graphics g)
        {
            // Cache the full-size blur so panning only needs a blit and the moving image.
            if(background==null||background.Size!=ClientSize)
            {
                if(background!=null)background.Dispose();
                background=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb);
                using(var layer=Graphics.FromImage(background))
                using(var light=new LinearGradientBrush(ClientRectangle,Color.FromArgb(55,255,255,255),
                    Color.FromArgb(28,194,202,228),68))
                {
                    layer.Clear(PaintKit.Page);
                    layer.PixelOffsetMode=PixelOffsetMode.Half;
                    layer.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    if(backdrop!=null)
                    using(var edges=new ImageAttributes())
                    {
                        edges.SetWrapMode(WrapMode.TileFlipXY);
                        layer.DrawImage(backdrop,ClientRectangle,0,0,backdrop.Width,backdrop.Height,GraphicsUnit.Pixel,edges);
                    }
                    layer.FillRectangle(light,ClientRectangle);
                }
            }
            g.DrawImageUnscaled(background,Point.Empty);
        }
        private void Glass(Graphics g,Rectangle r,bool hot)
        {
            float radius=r.Height/2f;
            for(int i=4;i>0;i--)
            {
                var shade=Rectangle.Inflate(r,D(i),D(i));
                shade.Offset(0,D(i));
                PaintKit.Box(g,shade,radius+D(i),Color.FromArgb(6,PaintKit.Ink),Color.Transparent);
            }
            using(var p=PaintKit.Path(r,radius))
            using(var film=new LinearGradientBrush(r,Color.FromArgb(hot?255:224,Color.White),
                Color.FromArgb(hot?241:190,234,237,249),85))
            using(var rim=new Pen(Color.FromArgb(213,Color.White),scale))
            {
                g.FillPath(film,p);
                g.DrawPath(rim,p);
            }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if(Width<1||Height<1)return;
            var g=e.Graphics;
            PaintBackdrop(g);
            g.InterpolationMode=InterpolationMode.Bilinear;g.PixelOffsetMode=PixelOffsetMode.Half;
            if(photo!=null)PaintPhoto(g);
            else PaintKit.Center(g,loading?"正在加载预览…":"无法加载预览",ClientRectangle,PaintKit.Normal,PaintKit.Ink);

            g.SmoothingMode=SmoothingMode.AntiAlias;
            var close=CloseBounds;
            Glass(g,close,hover==Dismiss);
            PaintKit.Icon(g,Glyph.Close,close.X+D(9),close.Y+D(9),D(22),PaintKit.Ink);
            var bar=Picker;
            if(bar.IsEmpty)return;
            Glass(g,bar,false);
            for(int i=0;i<labels.Length;i++)
            {
                var r=Option(i);
                if(i==selected||i==hover)
                    PaintKit.Box(g,r,r.Height/2f,Color.FromArgb(i==selected?255:116,Color.White),i==selected?Color.FromArgb(32,PaintKit.Muted):Color.Transparent);
                PaintKit.Center(g,labels[i],r,PaintKit.Small,i==selected?PaintKit.Deep:PaintKit.Ink);
            }
        }
    }
}
