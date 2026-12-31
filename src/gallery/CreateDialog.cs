using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Nut65Desk
{
    internal sealed class CreateDialog : Form
    {
        private readonly string guide;
        private readonly float scale;
        private readonly Button copy,open;
        private readonly Label message;
        private int D(int n){return (int)Math.Round(n*scale);}
        private Label Line(string text,Font font,Color color,int y,int height)
        {
            var line=PaintKit.Label(text,font);
            line.ForeColor=color;
            line.SetBounds(D(28),D(y),ClientSize.Width-D(56),D(height));
            Controls.Add(line);return line;
        }

        internal CreateDialog(float dpi):this(dpi,AppDomain.CurrentDomain.BaseDirectory){}
        internal CreateDialog(float dpi,string root)
        {
            guide=Path.Combine(root,"CREATE.md");
            scale=dpi;
            AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            ShowInTaskbar=false;StartPosition=FormStartPosition.CenterParent;
            MinimizeBox=MaximizeBox=false;DoubleBuffered=true;
            BackColor=Color.White;ForeColor=PaintKit.Ink;Font=PaintKit.Normal;
            Text="添加搭配或制作新素材";
            ClientSize=new Size(D(502),D(324));
            Line("让 AI 帮你制作桌宠",PaintKit.Title,PaintKit.Ink,19,40);
            Line("把制作说明交给能读取本机文件的 AI，再告诉它你的想法。",PaintKit.Normal,PaintKit.Dim,60,29);
            Line("用现有素材搭配",PaintKit.Strong,PaintKit.Ink,105,24);
            Line("指定套件和键帽，让 AI 从线上素材库取用模型并渲染。",PaintKit.Normal,PaintKit.Dim,130,25);
            Line("制作新素材",PaintKit.Strong,PaintKit.Ink,166,24);
            Line("提供参考图或设计稿，建模后可将作品上传到你的仓库。",PaintKit.Normal,PaintKit.Dim,191,25);
            message=Line("安装目录中的 CREATE.md 包含制作步骤和技能用法。",PaintKit.Small,PaintKit.Dim,230,25);
            copy=PaintKit.Button("复制给 AI 的指令",CopyPrompt,Glyph.Copy,Style.Action);
            open=PaintKit.Button("打开说明",OpenGuide);
            copy.SetBounds(ClientSize.Width-D(194),D(263),D(166),D(38));
            open.SetBounds(copy.Left-D(12)-D(102),copy.Top,D(102),copy.Height);
            Controls.AddRange(new Control[]{open,copy});
            AcceptButton=copy;KeyPreview=true;
            KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Escape)Close();};
            Available();
        }
        internal string Prompt
        {
            get {return "请先读取我本机 KeycapPet 的制作说明文件「"+guide+
                "」，再按其中的技能和流程帮我制作搭配或新素材。先确认需求，生成本地预览和可导入的 ZIP。上传或公开作品前请征得我同意。我的需求是"; }
        }
        private bool Available()
        {
            if(File.Exists(guide))return true;
            message.Text="未找到 CREATE.md，请重新安装完整客户端。";
            message.ForeColor=PaintKit.Orange;open.Enabled=copy.Enabled=false;
            return false;
        }
        private void CopyPrompt(object sender,EventArgs e)
        {
            if(!Available())return;
            try
            {
                Clipboard.SetText(Prompt);
                message.ForeColor=PaintKit.Green;
                message.Text="已复制。在 AI 对话中粘贴，再补充你的需求。";
            }
            catch(ExternalException)
            {
                message.ForeColor=PaintKit.Orange;message.Text="剪贴板正忙，请重试或打开说明。";
            }
        }
        private void OpenGuide(object sender,EventArgs e)
        {
            if(!Available())return;
            try
            {
                Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"notepad.exe"),
                    "\""+guide+"\""){UseShellExecute=false});
            }
            catch(System.ComponentModel.Win32Exception)
            {
                message.ForeColor=PaintKit.Orange;message.Text="请从安装目录打开 CREATE.md，或复制指令。";
            }
        }
    }
}
