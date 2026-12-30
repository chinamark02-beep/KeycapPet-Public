using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Nut65Desk
{
    internal static class PaintKit
    {
        internal static Color Hex(int n) { return Color.FromArgb(255,(n>>16)&255,(n>>8)&255,n&255); }
        internal static readonly Color Page=Hex(0x121518), Rail=Hex(0x191d21), Tile=Hex(0x21262d), Edge=Hex(0x363d45),
            Ink=Hex(0xf2f5f7), Dim=Hex(0xa7b2c0), Mint=Hex(0x94e6c5), Moss=Hex(0x244039);
        internal static readonly Font Normal=FontOf(9.5f), Strong=FontOf(10,true), Small=FontOf(8.6f),
            Title=FontOf(14,true), Symbol=FontOf(15,false,"Segoe UI Symbol");
        private static Font FontOf(float size,bool bold=false,string name="Microsoft YaHei UI")
        { return new Font(name,size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Point); }

        internal static void Fit(Graphics g, Image img, Rectangle r)
        {
            if (img==null || r.Width<=0 || r.Height<=0) return;
            float scale=Math.Min(r.Width/(float)img.Width,r.Height/(float)img.Height);
            int w=(int)(img.Width*scale),h=(int)(img.Height*scale);
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            g.DrawImage(img,r.X+(r.Width-w)/2,r.Y+(r.Height-h)/2,w,h);
        }
        internal static void Line(Graphics g, string text, Rectangle r, Font font, Color color, bool right=false)
        {
            TextRenderer.DrawText(g,text,font,r,color,TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|
                TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding|
                (right?TextFormatFlags.Right:TextFormatFlags.Left));
        }
        internal static Button Button(string text, EventHandler click)
        {
            var b=new Button { Text=text, UseMnemonic=false, Font=Normal, FlatStyle=FlatStyle.Flat,
                ForeColor=Ink, BackColor=Tile, Cursor=Cursors.Hand,Margin=Padding.Empty };
            b.FlatAppearance.BorderSize=0;
            b.Click+=click;
            return b;
        }
        internal static void On(Button b, bool active)
        {
            b.ForeColor=active?Mint:Dim; b.BackColor=active?Moss:Tile;
        }
        internal static Label Label(string text,Font font=null)
        {
            return new Label { Text=text, Font=font??Normal, ForeColor=Ink, AutoEllipsis=true,
                TextAlign=ContentAlignment.MiddleLeft, UseMnemonic=false, BackColor=Color.Transparent };
        }
    }

    internal sealed class CardGrid : ScrollableControl
    {
        internal List<Card> Items = new List<Card>();
        internal Card Current;
        internal string Applied;
        internal string EmptyMessage;
        internal Func<Card,Bitmap> ImageFor;
        internal Func<Card,bool> Favorite;
        internal Action<Card> SelectCard, ToggleFavorite;
        internal float ScaleFactor=1;
        private int cols, width, height, gap, top;
        private int D(int value) { return (int)Math.Round(value*ScaleFactor); }
        internal CardGrid()
        {
            DoubleBuffered=true;
            AutoScroll=true;
            TabStop=true;
            BackColor=PaintKit.Page;
            AccessibleName="键盘搭配列表";
            SetStyle(ControlStyles.Selectable|ControlStyles.ResizeRedraw,true);
        }
        internal void Arrange(bool reset)
        {
            if (reset) AutoScrollPosition=Point.Empty;
            int available=Math.Max(1,Width-SystemInformation.VerticalScrollBarWidth);
            gap=D(12);
            cols=Math.Max(1,(available+gap)/D(211));
            width=Math.Max(1,(available+gap)/cols-gap);
            top=Math.Min(D(175),(int)(width*.56));
            height=top+D(88);
            AutoScrollMinSize=new Size(0,((Items.Count+cols-1)/cols)*(height+gap));
            Invalidate();
        }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Arrange(false); }
        protected override void OnScroll(ScrollEventArgs e) { base.OnScroll(e); Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(); }
        private Rectangle TileBounds(int i)
        {
            return new Rectangle((i%cols)*(width+gap),i/cols*(height+gap)+AutoScrollPosition.Y,width,height);
        }
        private int Hit(Point p)
        {
            if (p.X<0||p.Y<0||width<1||cols<1) return -1;
            int col=p.X/(width+gap), row=(p.Y-AutoScrollPosition.Y)/(height+gap);
            int i=row*cols+col;
            return col<cols && i>=0 && i<Items.Count && TileBounds(i).Contains(p)?i:-1;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        { base.OnMouseMove(e); Cursor=Hit(e.Location)>=0 ? Cursors.Hand:Cursors.Default; }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e); Focus();
            if (e.Button!=MouseButtons.Left) return;
            int i=Hit(e.Location);
            if (i<0) return;
            Rectangle r=TileBounds(i);
            if (e.X>r.Right-D(42) && e.Y<r.Top+D(42)) ToggleFavorite(Items[i]);
            else SelectCard(Items[i]);
        }
        protected override bool IsInputKey(Keys k)
        {
            return k==Keys.Left || k==Keys.Right || k==Keys.Up || k==Keys.Down || base.IsInputKey(k);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int i=Items.IndexOf(Current);
            if (i<0) return;
            if (e.KeyCode==Keys.Space) { ToggleFavorite(Current); e.Handled=true; return; }
            int d=e.KeyCode==Keys.Left?-1:e.KeyCode==Keys.Right?1:e.KeyCode==Keys.Up?-cols:e.KeyCode==Keys.Down?cols:0;
            if (d==0 || i+d<0 || i+d>=Items.Count) return;
            var r=TileBounds(i+d);
            if (r.Y<0 || r.Bottom>ClientSize.Height)
                AutoScrollPosition=new Point(0,-AutoScrollPosition.Y+(r.Y<0?r.Y:r.Bottom-ClientSize.Height));
            SelectCard(Items[i+d]); e.Handled=true;
        }
        private static readonly int[] hues={0x564246,0x3f505e,0x544f39,0x51464e,0x454955,0x384e5c,0x434e4f};
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            if (Items.Count==0)
            {
                PaintKit.Line(g,EmptyMessage??"没有匹配的素材，请尝试其他筛选条件。",new Rectangle(0,D(40),Width,D(40)),PaintKit.Normal,PaintKit.Dim);
                return;
            }
            for (int i=0;i<Items.Count;i++)
            {
                Rectangle r=TileBounds(i);
                if (!r.IntersectsWith(e.ClipRectangle) || width<2 || top<2) continue;
                var p=Items[i];
                using(var b=new SolidBrush(PaintKit.Tile)) g.FillRectangle(b,r);
                var area=new Rectangle(r.X,r.Y,width,top);
                int hue=p.Id.Sum(c=>(int)c)%hues.Length;
                using (var shade=new LinearGradientBrush(area,PaintKit.Hex(hues[hue]),PaintKit.Hex(0x292e35),65f))
                    g.FillRectangle(shade,area);
                int x=r.X+D(12),y=r.Y+top;
                var image=ImageFor(p);
                var bounds=new Rectangle(r.X+D(5),r.Y+D(14),width-D(10),top-D(20));
                if (image==null)
                    PaintKit.Line(g,"· · ·",new Rectangle(r.X+width/2-D(12),r.Y,D(55),top),PaintKit.Strong,PaintKit.Dim);
                else PaintKit.Fit(g,image,bounds);
                bool fav=Favorite(p);
                PaintKit.Line(g,fav?"♥":"♡",new Rectangle(r.Right-D(34),r.Y+D(2),D(32),D(32)),PaintKit.Symbol,
                    fav?PaintKit.Hex(0xff929a):PaintKit.Ink);
                string tag=p.Id==Applied?"使用中":p.Update?"可更新":p.Local==null?"云端":"";
                if (tag.Length>0)
                {
                    var badge=new Rectangle(r.X+D(8),r.Y+D(7),D(54),D(22));
                    using(var b=new SolidBrush(PaintKit.Rail))g.FillRectangle(b,badge);
                    TextRenderer.DrawText(g,tag,PaintKit.Small,badge,PaintKit.Mint,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
                }
                PaintKit.Line(g,p.Menu.model,new Rectangle(x,y+D(7),width-D(24),D(24)),PaintKit.Strong,PaintKit.Ink);
                PaintKit.Line(g,p.Description,new Rectangle(x,y+D(31),width-D(24),D(22)),PaintKit.Small,PaintKit.Dim);
                string badges=p.Keys+" 键"+(p.Paws.Length>0?" · 猫爪":"")+(p.Lights.Length>1?" · 灯光":"");
                PaintKit.Line(g,badges,new Rectangle(x,y+D(58),width-D(88),D(21)),PaintKit.Small,PaintKit.Dim);
                PaintKit.Line(g,p.Info,new Rectangle(r.Right-D(96),y+D(58),D(84),D(21)),PaintKit.Small,PaintKit.Dim,true);
                using (var pen=new Pen(p==Current?PaintKit.Mint:PaintKit.Edge,p==Current?2:1))
                    g.DrawRectangle(pen,r.X+1,r.Y+1,width-2,height-2);
            }
        }
    }
}
