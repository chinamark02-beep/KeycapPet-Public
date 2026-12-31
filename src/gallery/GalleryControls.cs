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
        internal int EmptyTextTop {get{return Height<D(182)?Math.Max(0,(Height-D(80))/2):Math.Max(D(28),Height/2-D(82))+D(74);}}
        private int offset,overflow,hover=-1,drag=-1;
        protected int cols=1,gap,rowGap,width,height,top;
        protected abstract int CaptionHeight {get;}
        protected int D(double v){return (int)Math.Round(v*ScaleFactor);}
        protected TileGrid()
        {
            DoubleBuffered=true; TabStop=true; BackColor=PaintKit.Page;
            AccessibleName="键盘搭配列表";
            SetStyle(ControlStyles.StandardDoubleClick|ControlStyles.Selectable|ControlStyles.ResizeRedraw,true);
        }
        internal void Arrange(bool reset)
        {
            int room=Math.Max(1,Width-D(12));
            if(Compact)
            {
                cols=1;gap=rowGap=D(10);
                width=room;top=height=D(85);
            }
            else
            {
                ArrangeTiles(room);
                height=top+CaptionHeight;
            }
            overflow=Math.Max(0,((Items.Count+cols-1)/cols)*(height+rowGap)-rowGap-Height);
            SetOffset(reset?0:offset);
            hover=-1;Invalidate();
        }
        protected virtual void ArrangeTiles(int room)
        {
            gap=rowGap=D(18);
            cols=Math.Max(1,(room+gap)/D(277));
            width=Math.Max(1,(room+gap)/cols-gap);
            top=Math.Min(D(205),Math.Max(D(130),(int)(width*.56)));
            // Avoid showing a chopped-off title when a slightly tighter thumbnail fits a whole row.
            int roomY=Height+NoticeHeight+gap;
            int rows=(int)Math.Ceiling(roomY/(double)(top+CaptionHeight+gap));
            if(rows>0) {
                int fit=roomY/rows-gap-CaptionHeight;
                if(fit>=Math.Max(D(120),top*.75))top=Math.Min(top,fit);
            }
        }
        protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);Arrange(false);}
        private void SetOffset(int y)
        {
            y=Math.Max(0,Math.Min(overflow,y));
            if(y!=offset){CancelClick();offset=y;hover=-1;Invalidate();}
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
            return new Rectangle((i%cols)*(width+gap),i/cols*(height+rowGap)-offset,width,height);
        }
        private int Hit(Point pt)
        {
            if(!ClientRectangle.Contains(pt)||width<1||height<1)return -1;
            int col=pt.X/(width+gap),row=(pt.Y+offset)/(height+rowGap),i=row*cols+col;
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
            int i=Hit(e.Location);
            if(i<0 || e.Button!=MouseButtons.Left)CancelClick();
            if(e.Button==MouseButtons.Right && i>=0){Context(Items[i],e.Location);return;}
            if(e.Button!=MouseButtons.Left)return;
            if(overflow>0&&e.X>=Width-D(10))
            {
                var t=Thumb();
                if(e.Y>=t.Y && e.Y<t.Bottom){drag=e.Y-t.Y;Capture=true;}
                else SetOffset(offset+(e.Y<t.Y?-Height:Height));
                return;
            }
            if(i<0)return;
            ActivateItem(i,e.Location,e.Clicks);
        }
        protected virtual void ActivateItem(int index,Point point,int clicks) { SelectCard(Items[index]); }
        protected virtual void Context(T item,Point pt) {}
        protected virtual void CancelClick() {}
        protected override void OnLostFocus(EventArgs e){CancelClick();base.OnLostFocus(e);}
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
            base.OnKeyDown(e);CancelClick();
            int i=Items.IndexOf(Current);
            if(i<0)return;
            if(e.KeyCode==Keys.Apps || (e.Shift && e.KeyCode==Keys.F10))
            {
                Reveal();var rect=TileBounds(i);
                Context(Current,new Point(rect.Left+rect.Width/2,rect.Top+rect.Height/2));
                e.Handled=true;return;
            }
            if(e.KeyCode==Keys.Enter){SelectCard(Current);e.Handled=true;return;}
            if(e.KeyCode==Keys.Space){Space(Current);e.Handled=true;return;}
            int page=Math.Max(1,Height/(height+rowGap))*cols;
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
                if(Height>=D(182))
                {
                    int x=Width/2,y=EmptyTextTop-D(74);
                    PaintKit.Box(g,new Rectangle(x-D(31),y,D(62),D(62)),D(20),PaintKit.Tint,Color.Transparent);
                    PaintKit.Icon(g,Glyph.Keyboard,x-D(17),y+D(14),D(34),PaintKit.Accent);
                }
                PaintKit.Center(g,EmptyMessage??"没有匹配的素材",new Rectangle(0,EmptyTextTop,Width,D(30)),PaintKit.Strong,PaintKit.Dim);
                return;
            }
            for(int i=offset/(height+rowGap)*cols;i<Items.Count;i++)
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
        internal Action<Card> ToggleFavorite,QuickAction,Download;
        internal Action<Card,Point> ShowMenu;
        private readonly Timer clickDelay=new Timer();
        private Card pending;
        internal CardGrid()
        {
            BackColor=Color.White;
            AccessibleDescription="单击预览，双击应用或下载，右键管理搭配";
            clickDelay.Tick+=delegate {
                var card=pending;
                CancelClick();
                if(card!=null && Visible && Focused && Items.Contains(card))SelectCard(card);
            };
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing)clickDelay.Dispose();
            base.Dispose(disposing);
        }
        protected override void CancelClick(){clickDelay.Stop();pending=null;}
        protected override void Context(Card item,Point pt)
        {
            Current=item;Invalidate();ShowMenu(item,pt);
        }
        protected override int CaptionHeight {get{return D(58);}}
        protected override void ArrangeTiles(int room)
        {
            gap=D(48);
            cols=Math.Max(1,(room+gap)/D(348));
            width=Math.Max(1,(room+gap)/cols-gap);
            rowGap=D(36);
            top=(int)Math.Round(width*.461);
            // Keep captions on screen and avoid resizing the photos when a temporary notice appears.
            int area=Height+NoticeHeight;
            int rows=(int)Math.Round((area+rowGap)/(double)(top+CaptionHeight+rowGap));
            if(rows<2)
            {
                top=Math.Min(top,Math.Max(D(64),area-CaptionHeight));
                return;
            }
            int space=(area-rows*(top+CaptionHeight))/(rows-1);
            int chosen=Math.Max(D(25),Math.Min(D(50),space));
            int fit=(area-chosen*(rows-1))/rows-CaptionHeight;
            if(fit>=top*.68 && fit<=top*1.20){top=fit;rowGap=chosen;}
        }
        private int ListPhotoWidth {get{return D(width<D(500)?85:135);}}
        internal struct Caption
        {
            internal Rectangle Title,Description,Current,Action,Heart;
            internal Font Font;
        }
        // The same rectangles drive painting and hit testing, including for long catalog names.
        internal Caption CaptionFor(Rectangle r,Card p)
        {
            var c=new Caption();
            int y=Compact?r.Top+(height-D(48))/2:r.Top+top+D(5);
            int current=p.Local!=null && p.Id==Applied?D(68):0;
            int action=p.Local==null||p.Update?D(61):0;
            int badges=current+action;
            int heart=D(32);
            int x=Compact?r.Left+ListPhotoWidth+D(23):r.Left;
            int right=r.Right-D(Compact?14:4);
            int space=right-x-badges-heart-D(10);
            c.Font=PaintKit.Model;
            int measured=PaintKit.Measure(p.Menu.model,c.Font);
            if(measured>space)
            {
                c.Font=PaintKit.Strong;
                measured=PaintKit.Measure(p.Menu.model,c.Font);
            }
            int title=Math.Max(1,Math.Min(measured,space));
            if(!Compact)
            {
                // Keep the title steady when hovering. Only a saved favorite affects centering.
                int group=title+(badges==0?0:D(7)+badges)+(Favorite(p)?heart:0);
                x+=Math.Min((width-group)/2,space-title+D(4));
            }
            c.Title=new Rectangle(x,y,title,D(24));
            c.Description=new Rectangle(Compact?x:r.Left,y+D(25),Compact?right-x:width,D(21));
            int sx=Compact?right-badges:c.Title.Right+D(10);
            int sy=y-D(4),targetHeight=c.Description.Top-sy;
            if(current>0)c.Current=new Rectangle(sx,sy,current,targetHeight);
            if(action>0)c.Action=new Rectangle(sx+current,sy,action,targetHeight);
            int hx=Compact?sx-heart-D(4):badges==0?c.Title.Right+D(3):sx+badges;
            c.Heart=new Rectangle(hx,sy,heart,targetHeight);
            return c;
        }
        protected override void Space(Card item){ToggleFavorite(item);}
        protected override void ActivateItem(int i,Point point,int clicks)
        {
            Card p=Items[i],previous=pending;
            CancelClick();
            var caption=CaptionFor(TileBounds(i),p);
            if(caption.Heart.Contains(point))
            {
                if(clicks==1)ToggleFavorite(p);
                return;
            }
            Current=p;Invalidate();
            if(caption.Action.Contains(point))
            {
                if(clicks==1&&!Busy)Download(p);
                return;
            }
            if(clicks>=2)
            {
                if(!Busy && previous==p)QuickAction(p);
                return;
            }
            // A preview must not steal the second click of a system double-click.
            pending=p;
            clickDelay.Interval=SystemInformation.DoubleClickTime;
            clickDelay.Start();
        }
        protected override void PaintTile(Graphics g,Rectangle r,Card p,bool selected,bool hot)
        {
            var image=ImageFor(p);
            var photo=Compact?new Rectangle(r.Left+D(5),r.Top+D(8),ListPhotoWidth,height-D(16))
                             :new Rectangle(r.Left+D(2),r.Top+D(2),width-D(4),top-D(12));
            if(!Compact && photo.Width>photo.Height*2.46f)
                photo.Inflate(-(int)(photo.Width-photo.Height*2.46f)/2,0);
            if(hot){photo.Inflate(D(2),D(1));photo.Offset(0,-D(2));}
            if(image!=null)PaintKit.Fit(g,image,photo);
            else PaintKit.Icon(g,Glyph.Keyboard,photo.X+photo.Width/2-D(15),photo.Y+photo.Height/2-D(15),D(30),PaintKit.Muted);

            var c=CaptionFor(r,p);
            PaintKit.Line(g,p.Menu.model,c.Title,c.Font,selected||hot?PaintKit.Deep:PaintKit.Ink);
            if(Compact)PaintKit.Line(g,p.Description,c.Description,PaintKit.Normal,PaintKit.Dim);
            else PaintKit.Center(g,p.Description,c.Description,PaintKit.Normal,PaintKit.Dim);
            bool fav=Favorite(p);
            if(fav||hot||selected)
                PaintKit.Icon(g,Glyph.Heart,c.Heart.Left+D(7),c.Heart.Top+D(7),D(18),fav?PaintKit.Pink:PaintKit.Muted,fav);
            if(!c.Current.IsEmpty)
            {
                int cx=c.Current.Left+D(10),cy=c.Title.Top+c.Title.Height/2;
                using(var tint=new SolidBrush(PaintKit.Tint))g.FillEllipse(tint,cx-D(7),cy-D(7),D(14),D(14));
                using(var dot=new SolidBrush(PaintKit.Accent))g.FillEllipse(dot,cx-D(3.5),cy-D(3.5),D(7),D(7));
                var label=new Rectangle(c.Current.Left+D(21),c.Title.Top,c.Current.Width-D(21),c.Title.Height);
                PaintKit.Line(g,"使用中",label,PaintKit.Small,PaintKit.Deep);
            }
            if(!c.Action.IsEmpty)
            {
                var color=Busy?PaintKit.Muted:PaintKit.Deep;
                PaintKit.Icon(g,p.Update?Glyph.Refresh:Glyph.CloudDownload,c.Action.Left+D(3),c.Action.Top+D(6),D(20),color);
                var label=new Rectangle(c.Action.Left+D(27),c.Title.Top,c.Action.Width-D(27),c.Title.Height);
                PaintKit.Line(g,p.Update?"更新":"云端",label,PaintKit.Small,color);
            }
        }
    }
}
