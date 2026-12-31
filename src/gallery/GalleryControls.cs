using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Nut65Desk
{
    // Virtualize the list and grid together so both views share focus, previews and selection.
    internal abstract class TileGrid<T> : Control where T : class
    {
        internal List<T> Items=new List<T>();
        internal T Current;
        internal string Applied,EmptyMessage;
        internal Action<T> SelectCard;
        internal float ScaleFactor=1;
        internal bool Compact,Busy;
        internal int NoticeHeight;
        private int cols=1,gap,offset,overflow,hover=-1,drag=-1;
        protected int width,height,top;
        protected virtual int CaptionHeight {get{return D(80);}}
        protected int D(double v){return (int)Math.Round(v*ScaleFactor);}
        protected TileGrid()
        {
            DoubleBuffered=true; TabStop=true; BackColor=PaintKit.Page;
            AccessibleName="键盘搭配列表";
            SetStyle(ControlStyles.Selectable|ControlStyles.ResizeRedraw,true);
        }
        internal void Arrange(bool reset)
        {
            int room=Math.Max(1,Width-D(12));
            gap=D(Compact?10:18);
            cols=Compact?1:Math.Max(1,(room+gap)/D(277));
            width=Math.Max(1,(room+gap)/cols-gap);
            top=Math.Min(D(205),Math.Max(D(130),(int)(width*.56)));
            // Avoid showing a chopped-off title when a slightly tighter thumbnail fits a whole row.
            int roomY=Height+NoticeHeight+gap;
            int rows=(int)Math.Ceiling(roomY/(double)(top+CaptionHeight+gap));
            if(rows>0) {
                int fit=roomY/rows-gap-CaptionHeight;
                if(fit>=Math.Max(D(120),top*.75))top=Math.Min(top,fit);
            }
            height=Compact?D(85):top+CaptionHeight;
            overflow=Math.Max(0,((Items.Count+cols-1)/cols)*(height+gap)-gap-Height);
            SetOffset(reset?0:offset);
            hover=-1;Invalidate();
        }
        protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);Arrange(false);}
        private void SetOffset(int y)
        {
            y=Math.Max(0,Math.Min(overflow,y));
            if(y!=offset){offset=y;hover=-1;Invalidate();}
        }
        private Rectangle Thumb()
        {
            int len=Math.Min(Height,Math.Max(D(34),(int)((long)Height*Height/Math.Max(1,Height+overflow))));
            return new Rectangle(Width-D(6),(int)((long)offset*(Height-len)/Math.Max(1,overflow)),D(5),len);
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int lines=SystemInformation.MouseWheelScrollLines;
            int unit=lines<0?Height:Math.Max(1,lines)*D(35);
            SetOffset(offset-e.Delta*unit/120);
        }
        internal Rectangle TileBounds(int i)
        {
            return new Rectangle((i%cols)*(width+gap),i/cols*(height+gap)-offset,width,height);
        }
        private int Hit(Point pt)
        {
            if(pt.X<0||pt.Y<0||width<1||height<1)return -1;
            int col=pt.X/(width+gap),row=(pt.Y+offset)/(height+gap),i=row*cols+col;
            return col<cols && i<Items.Count && TileBounds(i).Contains(pt)?i:-1;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if(drag>=0){SetOffset((int)((long)(e.Y-drag)*overflow/Math.Max(1,Height-Thumb().Height)));return;}
            int i=Hit(e.Location);
            Cursor=i>=0||Thumb().Contains(e.Location)&&overflow>0?Cursors.Hand:Cursors.Default;
            if(hover!=i){hover=i;Invalidate();}
        }
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=-1;Invalidate();}
        protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture)drag=-1;}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);drag=-1;Capture=false;}
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);Focus();
            if(e.Button!=MouseButtons.Left)return;
            if(overflow>0&&e.X>=Width-D(10))
            {
                var t=Thumb();
                if(e.Y>=t.Y && e.Y<t.Bottom){drag=e.Y-t.Y;Capture=true;}
                else SetOffset(offset+(e.Y<t.Y?-Height:Height));
                return;
            }
            int i=Hit(e.Location);
            if(i<0)return;
            ActivateItem(i,e.Location);
        }
        protected virtual void ActivateItem(int index,Point point) { SelectCard(Items[index]); }
        protected virtual void Space(T item) { SelectCard(item); }
        protected abstract void PaintTile(Graphics g, Rectangle r,T p,bool selected,bool hot);
        protected override bool IsInputKey(Keys k)
        {
            return k==Keys.Left||k==Keys.Right||k==Keys.Up||k==Keys.Down||k==Keys.Home||
                k==Keys.End||k==Keys.PageUp||k==Keys.PageDown||base.IsInputKey(k);
        }
        internal void Reveal()
        {
            int i=Items.IndexOf(Current);
            if(i<0)return;
            var r=TileBounds(i);
            if(r.Top<0)SetOffset(offset+r.Top);
            else if(r.Bottom>Height)SetOffset(offset+r.Bottom-Height);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int i=Items.IndexOf(Current);
            if(i<0)return;
            if(e.KeyCode==Keys.Enter){SelectCard(Current);e.Handled=true;return;}
            if(e.KeyCode==Keys.Space){Space(Current);e.Handled=true;return;}
            int page=Math.Max(1,Height/(height+gap))*cols;
            int next;
            switch(e.KeyCode){
                case Keys.Home:next=0;break;
                case Keys.End:next=Items.Count-1;break;
                case Keys.PageDown:next=i+page;break;
                case Keys.PageUp:next=i-page;break;
                case Keys.Left:next=i-1;break;
                case Keys.Right:next=i+1;break;
                case Keys.Up:next=i-cols;break;
                case Keys.Down:next=i+cols;break;
                default:return;
            }
            Current=Items[Math.Max(0,Math.Min(Items.Count-1,next))];Reveal();Invalidate();e.Handled=true;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            if(width<2||top<2)return;
            if(Items.Count==0)
            {
                int x=Width/2,y=Math.Max(D(28),Height/2-D(82));
                PaintKit.Box(g,new Rectangle(x-D(31),y,D(62),D(62)),D(20),PaintKit.Tint,Color.Transparent);
                PaintKit.Icon(g,Glyph.Keyboard,x-D(17),y+D(14),D(34),PaintKit.Accent);
                PaintKit.Center(g,EmptyMessage??"没有匹配的素材",new Rectangle(0,y+D(74),Width,D(30)),PaintKit.Strong,PaintKit.Dim);
                return;
            }
            for(int i=offset/(height+gap)*cols;i<Items.Count;i++)
            {
                Rectangle r=TileBounds(i);
                if(r.Top>=Height)break;
                if(!r.IntersectsWith(e.ClipRectangle))continue;
                var p=Items[i]; bool selected=Focused&&ShowFocusCues&&p==Current,hot=i==hover;
                PaintTile(g,r,p,selected,hot);
            }
            if(overflow>0)PaintKit.Box(g,Thumb(),D(3),PaintKit.Hex(0xc9ccd9),Color.Transparent);
        }
    }

    internal sealed class CardGrid : TileGrid<Card>
    {
        internal Func<Card,Bitmap> ImageFor;
        internal Func<Card,bool> Favorite;
        internal Action<Card> ToggleFavorite,QuickAction;
        private Rectangle FavoriteBounds(Rectangle r)
        {
            return new Rectangle(r.Right-D(42),r.Y+(Compact?(height-D(32))/2:D(8)),D(32),D(32));
        }
        private Rectangle ActionBounds(Rectangle r)
        {
            int w=D(68),h=D(33);
            return new Rectangle(r.Right-w-D(Compact?58:15),Compact?r.Top+(height-h)/2:r.Top+top+D(9),w,h);
        }
        protected override void Space(Card item){ToggleFavorite(item);}
        protected override void ActivateItem(int i,Point point)
        {
            if(FavoriteBounds(TileBounds(i)).Contains(point))ToggleFavorite(Items[i]);
            else if(ActionBounds(TileBounds(i)).Contains(point)&&!(Items[i].Local!=null&&Items[i].Id==Applied))
            {
                if(!Busy)QuickAction(Items[i]);
            }
            else SelectCard(Items[i]);
        }
        protected override void PaintTile(Graphics g,Rectangle r,Card p,bool selected,bool hot)
        {
            var area=new RectangleF(r.X+ScaleFactor,r.Y+ScaleFactor,width-2*ScaleFactor,height-2*ScaleFactor);
            var image=ImageFor(p);
            using(var path=PaintKit.Path(area,D(13)))
            {
                g.FillPath(Brushes.White,path);
                var clip=g.Save();g.SetClip(path,CombineMode.Intersect);
                var stage=Compact?new Rectangle(r.Left,r.Top,D(135),height):new Rectangle(r.Left,r.Top,width,top);
                PaintKit.Stage(g,stage,image,false);
                var photo=stage;
                photo.Inflate(-D(Compact?9:17),-D(Compact?8:13));
                if(!Compact){photo.Y+=D(14);photo.Height-=D(14);}
                if(image!=null)PaintKit.Fit(g,image,photo);
                else PaintKit.Icon(g,Glyph.Keyboard,photo.X+photo.Width/2-D(15),photo.Y+photo.Height/2-D(15),D(30),PaintKit.Muted);
                g.Restore(clip);
                using(var pen=new Pen(selected?PaintKit.Accent:hot?PaintKit.Hex(0xaaa2e6):PaintKit.Edge,ScaleFactor*(selected?2:1)))
                    g.DrawPath(pen,path);
            }
            bool fav=Favorite(p);
            var heart=FavoriteBounds(r);
            if(fav||hot)PaintKit.Box(g,Rectangle.Inflate(heart,-D(2),-D(2)),D(14),Color.FromArgb(215,Color.White),Color.Transparent);
            PaintKit.Icon(g,Glyph.Heart,heart.X+D(7),heart.Y+D(7),D(18),fav?PaintKit.Pink:PaintKit.Muted,fav);
            var action=ActionBounds(r);
            bool applied=p.Local!=null&&p.Id==Applied;
            var fg=applied?PaintKit.Green:Busy?PaintKit.Muted:PaintKit.Deep;
            var bg=applied?PaintKit.Hex(0xe3f5ed):Busy?PaintKit.Soft:hot?PaintKit.Hex(0xe8e4ff):PaintKit.Hex(0xf2f0ff);
            PaintKit.Box(g,action,D(9),bg,Color.Transparent);
            if(applied)PaintKit.Center(g,"使用中",action,PaintKit.Small,fg);
            else
            {
                PaintKit.Icon(g,p.Local==null?Glyph.Download:Glyph.Desktop,action.Left+D(9),action.Top+D(9),D(15),fg);
                PaintKit.Line(g,p.Local==null?"下载":"使用",new Rectangle(action.X+D(29),action.Y,D(37),action.Height),PaintKit.Small,fg);
            }
            int x=r.Left+D(Compact?154:17),y=Compact?r.Top+(height-D(53))/2:r.Top+top+D(11);
            int right=action.Left-D(8);
            PaintKit.Line(g,p.Menu.model,new Rectangle(x,y,right-x,D(28)),PaintKit.Model,PaintKit.Ink);
            PaintKit.Line(g,p.Description,new Rectangle(x,y+D(30),(Compact?right:r.Right-D(12))-x,D(23)),PaintKit.Normal,PaintKit.Dim);
        }
    }
}
