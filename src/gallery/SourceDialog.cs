using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Nut65Desk
{
    // Only the gallery owns the credentials. Never put a token into command arguments or the pet's settings.
    internal sealed class SourceDialog : Form
    {
        private readonly TextBox repo=new TextBox(),tag=new TextBox(),auth=new TextBox();
        private readonly CheckBox tokenMode=new CheckBox {Text="改用细粒度个人令牌",ForeColor=PaintKit.Dim};
        private readonly Label method=PaintKit.Label("GitHub App 的 Client ID"),msg=PaintKit.Label("",PaintKit.Small),
            code=PaintKit.Label("",PaintKit.Title);
        private readonly Button go,forget,cancel,device;
        private readonly GitHubSource source;
        private CancellationTokenSource pending;
        private readonly float factor;
        private int D(int n){return (int)Math.Round(n*factor);}
        private void Put(Control c,int x,int y,int w,int h)
        {
            c.SetBounds(D(x),D(y),D(w),D(h)); Controls.Add(c);
        }
        internal SourceDialog(GitHubSource github,float scale)
        {
            source=github;factor=scale;
            Text="GitHub 私有素材仓库";BackColor=PaintKit.Rail;ForeColor=PaintKit.Ink;
            AutoScaleMode=AutoScaleMode.None; Font=PaintKit.Normal;
            FormBorderStyle=FormBorderStyle.FixedDialog; MinimizeBox=MaximizeBox=false;
            StartPosition=FormStartPosition.CenterParent;ShowInTaskbar=false;
            ClientSize=new Size(D(512),D(484));
            Put(PaintKit.Label("连接 GitHub",PaintKit.Title),24,16,450,36);
            var hint=PaintKit.Label("只授权一个专用私库，仓库内容 Contents 设为只读。\n凭据由当前 Windows 账户加密保存。请勿输入 GitHub 密码。",PaintKit.Small);
            hint.ForeColor=PaintKit.Dim;Put(hint,24,56,464,51);
            Put(PaintKit.Label("仓库  owner/repo"),24,119,297,24);
            Put(PaintKit.Label("Release 标签"),343,119,148,24);
            Put(repo,24,148,304,30); Put(tag,343,148,145,30);
            repo.Text=source.Repository;tag.Text=source.Tag;
            Put(method,24,192,266,26);Put(tokenMode,306,192,187,26);
            Put(auth,24,224,464,30);
            foreach (var t in new[]{repo,tag,auth}) {t.BackColor=PaintKit.Tile;t.ForeColor=PaintKit.Ink;t.BorderStyle=BorderStyle.FixedSingle;}
            auth.Text=source.ClientId;
            tokenMode.CheckedChanged+=delegate {
                auth.Clear();auth.ClearUndo();auth.UseSystemPasswordChar=tokenMode.Checked;
                method.Text=tokenMode.Checked?"细粒度个人令牌":"GitHub App 的 Client ID";
                if(!tokenMode.Checked) auth.Text=source.ClientId;
                Instructions();
            };
            tokenMode.Checked=source.Repository!="" && source.ClientId=="";
            msg.ForeColor=PaintKit.Dim;Put(msg,24,265,464,65);Instructions();
            code.ForeColor=PaintKit.Mint;Put(code,24,334,227,41);
            device=PaintKit.Button("打开 GitHub 设备授权页",delegate {
                try {Process.Start(new ProcessStartInfo("https://github.com/login/device"){UseShellExecute=true});}
                catch(Exception){msg.Text="请用浏览器打开 https://github.com/login/device";}
            });
            Put(device,245,335,243,40);device.Visible=false;
            go=PaintKit.Button("连接并读取目录",delegate {SignIn();});
            go.BackColor=PaintKit.Mint;go.ForeColor=PaintKit.Page;
            cancel=PaintKit.Button("取消",delegate {Close();});
            forget=PaintKit.Button("断开并清除凭据",delegate {
                try {source.Forget(); DialogResult=DialogResult.Ignore;}
                catch(Exception) {msg.Text="无法清除凭据文件，请确认目录可写。";}
            });
            Put(forget,24,415,146,42);forget.Visible=source.HasSavedCredential;
            Put(cancel,221,415,91,42);Put(go,323,415,165,42);
            FormClosing+=delegate(object sender,FormClosingEventArgs e) {
                if (pending!=null) {pending.Cancel();e.Cancel=true;msg.Text="正在取消连接…";}
                else {auth.Clear();auth.ClearUndo();}
            };
            AcceptButton=go;CancelButton=cancel;
        }
        private void Instructions()
        {
            msg.Text=tokenMode.Checked?"仅接受限定到目标仓库的细粒度令牌。请直接粘贴，勿逐键输入。":
                "先安装已启用设备授权的 GitHub App，填写其公开 Client ID。\n点击连接后，请在 GitHub 的设备授权页面输入下方显示的短码。";
        }
        private async void SignIn()
        {
            if (pending!=null) return;
            string repository=repo.Text.Trim(),release=tag.Text.Trim(),client=tokenMode.Checked?"":auth.Text.Trim(),
                token=tokenMode.Checked?auth.Text.Trim():"";
            if (tokenMode.Checked) {auth.Clear();auth.ClearUndo();}
            go.Enabled=forget.Enabled=repo.Enabled=tag.Enabled=auth.Enabled=tokenMode.Enabled=false;
            msg.Text="正在检查私有仓库和访问权限…";
            pending=new CancellationTokenSource();
            var ct=pending.Token;
            bool done=false,cancelled=false;
            try
            {
                await Task.Run(()=>source.Connect(repository,release,client,token,value=>{
                    BeginInvoke((Action)delegate {
                        if (pending==null||ct.IsCancellationRequested) return;
                        code.Text=value; device.Visible=true;
                        msg.Text="请核对 GitHub 页面上的应用和权限，并输入下方设备码。\n仅在 github.com/login/device 使用。";
                    });
                },ct));
                done=true;
            }
            catch(OperationCanceledException) {cancelled=true;}
            catch(InvalidDataException e) {msg.Text=e.Message;}
            catch(Exception) {msg.Text="连接未完成，请检查 GitHub 授权、网络和本机存储。";}
            finally
            {
                pending.Dispose(); pending=null;code.Text="";device.Visible=false;
                go.Enabled=forget.Enabled=repo.Enabled=tag.Enabled=auth.Enabled=tokenMode.Enabled=true;
            }
            if (done) DialogResult=DialogResult.OK;
            else if (cancelled) DialogResult=DialogResult.Cancel;
        }
    }
}
