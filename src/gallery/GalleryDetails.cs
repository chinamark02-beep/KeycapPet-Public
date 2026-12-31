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
        internal bool Borderless;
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
            var edge=input.Focused?PaintKit.Accent:Borderless?Color.Transparent:PaintKit.Edge;
            PaintKit.Box(g,new RectangleF(1,1,Width-2,Height-2),D(10),PaintKit.Page,edge,scale);
            PaintKit.Icon(g,Glyph.Search,D(12),(Height-D(18))/2,D(18),PaintKit.Dim);
            if(!input.Focused&&input.TextLength==0){
                bool shortcut=Width>D(290);
                PaintKit.Line(g,Width>D(225)?Hint:"搜索",new Rectangle(D(40),0,Width-D(shortcut?104:50),Height),PaintKit.Normal,PaintKit.Muted);
                if(shortcut)PaintKit.Line(g,"Ctrl  F",new Rectangle(Width-D(58),0,D(43),Height),PaintKit.Meta,PaintKit.Muted,true);
            }
            if(input.TextLength>0)PaintKit.Icon(g,Glyph.Close,Width-D(26),(Height-D(16))/2,D(16),PaintKit.Dim);
        }
    }
}
