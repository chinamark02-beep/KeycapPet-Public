using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace Nut65Desk
{
    internal sealed class TransferBar : Control
    {
        private readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=32};
        private int phase;
        internal int Percent {get;private set;}
        internal TransferBar()
        {
            DoubleBuffered=true;Visible=false;TabStop=false;
            SetStyle(ControlStyles.Selectable,false);
            AccessibleName="传输进度";AccessibleRole=AccessibleRole.ProgressBar;
            timer.Tick+=delegate{phase=(phase+2)%150;Invalidate();};
        }
        internal void Display(bool active,int percent)
        {
            Percent=percent;
            Visible=active;
            timer.Enabled=active&&percent<0;
            AccessibleDescription=percent<0?"正在连接":percent+"%";
            if(active)Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(PaintKit.Tint);
            int x=Percent<0?(phase-35)*Width/100:0;
            int w=Percent<0?Width/3:Math.Max(Height,Width*Percent/100);
            using(var brush=new SolidBrush(PaintKit.Accent))e.Graphics.FillRectangle(brush,x,0,w,Height);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing)timer.Dispose();
            base.Dispose(disposing);
        }
    }

    internal sealed partial class Gallery
    {
        private int publicPercent=-1,materialPercent=-1,operationPercent=-1;
        private Action<int> CatalogProgress(CancellationTokenSource request,bool material)
        {
            // Created on the UI thread. Discard callbacks after cancellation, tab changes or retries.
            IProgress<int> relay=new Progress<int>(n=>{
                if(IsDisposed||(material?materialLoad:publicRefresh)!=request)return;
                if(material)materialPercent=n;else publicPercent=n;
                RefreshProgress();
            });
            return relay.Report;
        }
        private void RefreshProgress()
        {
            bool showMaterials=materialLoad!=null && (onMaterials||publicRefresh==null);
            int percent=Busy?operationPercent:showMaterials?materialPercent:publicPercent;
            transfer.Display(Busy||materialLoad!=null||publicRefresh!=null,percent);
            if(Busy)
            {
                cancel.Text=percent<0?"取消":percent+"%";
                Hint(cancel,note.Text+"  ·  点击取消");
            }
        }
    }
}
