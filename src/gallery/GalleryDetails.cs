using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Nut65Desk
{
    internal sealed class SearchBox : Panel
    {
        private readonly TextBox input;
        internal string Hint="搜索键盘、配色或键帽";
        private readonly float scale;
        private int D(int n){return (int)Math.Round(n*scale);}
        internal SearchBox(TextBox editor,float factor)
        {
            DoubleBuffered=true;BackColor=Color.White;
            scale=factor;input=editor;
            input.BackColor=PaintKit.Page;input.ForeColor=PaintKit.Ink;input.Font=PaintKit.Normal;
            input.BorderStyle=BorderStyle.None;
            Controls.Add(input);
            input.GotFocus+=RefreshInput;input.LostFocus+=RefreshInput;input.TextChanged+=RefreshInput;
            RefreshInput(this,EventArgs.Empty);
        }
        private void RefreshInput(object sender,EventArgs e)
        {
            // Use a drawn hint when empty, so the placeholder also shows on older Windows themes.
            input.SetBounds(D(38),(Height-input.PreferredHeight)/2,
                input.Focused||input.TextLength>0?Math.Max(1,Width-D(75)):1,input.PreferredHeight);
            Invalidate();
        }
        protected override void OnSizeChanged(EventArgs e)
        {base.OnSizeChanged(e);if(input!=null)RefreshInput(this,e);}
        protected override void OnMouseMove(MouseEventArgs e)
        {base.OnMouseMove(e);Cursor=e.X>Width-D(33)&&input.TextLength>0?Cursors.Hand:Cursors.IBeam;}
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if(e.Button==MouseButtons.Left && e.X>Width-D(33))input.Clear();
            input.Focus();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            PaintKit.Box(g,new RectangleF(1,1,Width-2,Height-2),D(10),PaintKit.Page,input.Focused?PaintKit.Accent:PaintKit.Edge,scale);
            PaintKit.Icon(g,Glyph.Search,D(12),(Height-D(18))/2,D(18),PaintKit.Dim);
            if(!input.Focused&&input.TextLength==0){
                bool shortcut=Width>D(290);
                PaintKit.Line(g,Width>D(225)?Hint:"搜索",new Rectangle(D(40),0,Width-D(shortcut?104:50),Height),PaintKit.Normal,PaintKit.Muted);
                if(shortcut)PaintKit.Line(g,"Ctrl  F",new Rectangle(Width-D(58),0,D(43),Height),PaintKit.Meta,PaintKit.Muted,true);
            }
            if(input.TextLength>0)PaintKit.Icon(g,Glyph.Close,Width-D(26),(Height-D(16))/2,D(16),PaintKit.Dim);
        }
    }

    internal sealed class PropertiesTable : Control
    {
        private static readonly string[] names={"配列","视角","猫爪","灯光","按压","来源"};
        private static readonly Glyph[] icons={Glyph.Keyboard,Glyph.Layers,Glyph.Paw,Glyph.Sun,Glyph.Desktop,Glyph.Cloud};
        private string[] values=new string[0];
        private int row;
        internal PropertiesTable()
        {
            DoubleBuffered=true;BackColor=Color.White;
            SetStyle(ControlStyles.ResizeRedraw,true);
        }
        internal void Configure(params string[] content)
        {
            values=content;
            var lines=new string[values.Length];
            for(int i=0;i<values.Length;i++)lines[i]=names[i]+" "+values[i];
            AccessibleName=String.Join("，",lines);Invalidate();
        }
        internal int Measure(int width,int line)
        {
            row=line;
            int h=0;
            foreach(var value in values)h+=HeightFor(value,width);
            return h;
        }
        private int HeightFor(string value,int width)
        {
            int w=Math.Max(1,width-PaintKit.Measure("配列",PaintKit.Small)-row);
            return Math.Max(row,TextRenderer.MeasureText(value,PaintKit.Small,new Size(w,Int32.MaxValue),
                TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.WordBreak).Height+row/4);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if(row==0)return;
            var g=e.Graphics;float s=g.DpiX/96f;
            using(var p=new Pen(PaintKit.Edge))g.DrawLine(p,0,0,Width,0);
            int y=(int)(12*s);
            for(int i=0;i<values.Length;i++)
            {
                int h=HeightFor(values[i],Width),size=(int)(16*s);
                PaintKit.Icon(g,icons[i],0,y+(h-size)/2,size,PaintKit.Muted);
                PaintKit.Line(g,names[i],new Rectangle((int)(23*s),y,(int)(42*s),h),PaintKit.Small,PaintKit.Dim);
                var r=new Rectangle((int)(63*s),y,Math.Max(1,Width-(int)(63*s)),h);
                TextRenderer.DrawText(g,values[i],PaintKit.Small,r,PaintKit.Ink,TextFormatFlags.NoPadding|
                    TextFormatFlags.NoPrefix|TextFormatFlags.WordBreak|TextFormatFlags.VerticalCenter|TextFormatFlags.Right);
                y+=h;
            }
        }
    }
}
