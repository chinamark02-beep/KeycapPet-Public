using System;
using System.Drawing;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Nut65Desk
{
    internal sealed partial class Gallery
    {
        private readonly Dictionary<Card,Bitmap> thumbs=new Dictionary<Card,Bitmap>();
        private readonly Queue<Card> waiting=new Queue<Card>();
        private bool rendering, closeWhenReady;
        private int revision;
        private CancellationTokenSource operation;
        private bool Busy { get {return operation!=null;} }

        private void ClearImages()
        {
            waiting.Clear();
            foreach (var image in thumbs.Values) if (image!=null) image.Dispose();
            thumbs.Clear();ShowHero(null);
        }
        private Bitmap Thumbnail(Card p)
        {
            Bitmap image;
            if (thumbs.TryGetValue(p,out image)) return image;
            if (!waiting.Contains(p)) waiting.Enqueue(p);
            if (!rendering && !Busy) RenderCards();
            return null;
        }
        private async void RenderCards()
        {
            rendering=true;
            try
            {
                await Task.Yield();
                while (!Busy && !IsDisposed && waiting.Count>0)
                {
                    var p=waiting.Dequeue();
                    if (thumbs.ContainsKey(p)|| !grid.Items.Contains(p)) continue;
                    Bitmap image=null;
                    try
                    {
                        image=await Task.Run(()=>{
                            if (p.Local==null) return p.Remote.Preview();
                            if (p.BuiltIn)
                            {
                                var path=Path.Combine(Path.GetDirectoryName(builtin),"previews",p.Id+".png");
                                if (File.Exists(path))
                                    try { using(var img=Image.FromFile(path)) return new Bitmap(img); }
                                    catch(Exception) { } // The main program can still render from the package.
                            }
                            return Artwork.Render(p.Local,p.DefaultView,460);
                        });
                    }
                    catch (Exception) { }
                    if (IsDisposed || !all.Contains(p)) { if (image!=null) image.Dispose(); continue; }
                    if (thumbs.Count>=80)
                    {
                        var expired=thumbs.Keys.First();
                        if (thumbs[expired]!=null) thumbs[expired].Dispose();
                        thumbs.Remove(expired);
                    }
                    thumbs.Add(p,image);grid.Invalidate();
                }
            }
            finally { rendering=false; }
        }
        private void ShowHero(Bitmap image)
        {
            revision++;
            var previous=hero.Image;
            hero.Image=image;
            if (previous!=null) previous.Dispose();
        }
        private readonly SemaphoreSlim previewLock=new SemaphoreSlim(1,1);
        private async void LoadHero(Card card,string angle)
        {
            ShowHero(null);
            int id=revision;
            await previewLock.WaitAsync();
            try
            {
                if (id!=revision || IsDisposed) return;
                var image=await Task.Run(()=>card.Local==null?card.Remote.Preview():Artwork.Render(card.Local,angle,1080));
                if (id!=revision || IsDisposed) image.Dispose();
                else ShowHero(image);
            }
            catch (Exception) { if (!IsDisposed && id==revision) Status("预览失败，请检查图集和安装目录。"); }
            finally {previewLock.Release();}
        }
        private void Zoom()
        {
            if (hero.Image==null || grid.Current==null) return;
            using (var copy=new Bitmap(hero.Image))
            using (var modal=new Form{Text=grid.Current.Menu.model+" · "+grid.Current.Description+"   "+Angle(view),
                StartPosition=FormStartPosition.CenterParent, BackColor=PaintKit.Page,ShowInTaskbar=false,KeyPreview=true,
                ClientSize=new Size(Math.Min(D(1050),Width-D(24)),Math.Min(D(570),Height-D(34)))})
            {
                var picture=new PictureBox{Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,Image=copy,Cursor=Cursors.Hand};
                modal.Controls.Add(picture);
                modal.KeyDown+=delegate(object sender,KeyEventArgs e){ if(e.KeyCode==Keys.Escape) modal.Close(); };
                picture.Click+=delegate {modal.Close();};
                modal.ShowDialog(this);
            }
        }
        private void UpdateActions()
        {
            var p=grid.Current;
            bool local=p!=null && p.Local!=null;
            primary.Visible=star.Visible=p!=null; hero.Visible=p!=null;
            secondary.Visible=p!=null && p.Update;
            remove.Visible=p!=null && p.Managed;
            remove.Enabled=!Busy && p!=null && p.Id!=grid.Applied;
            remove.Text=remove.Enabled?"移除":"使用中";
            primary.Enabled=secondary.Enabled=import.Enabled=sync.Enabled=connect.Enabled=!Busy;
            primary.Text=p==null?"":local?"应用到桌面":"下载并安装  "+p.Size;
            if (p!=null && p.Update) secondary.Text="下载更新  "+p.Size;
            sourceInfo.Text=github.Connected?github.Repository+"\n"+(remote.Length>0?"只读 · "+remote.Length+" 套":"点刷新读取目录"):
                github.Repository!=""?"授权已过期":"GitHub 私有仓库\n尚未连接";
            connect.Text=github.Repository!=""?"管理连接":"连接 GitHub";
        }
        private void Status(string text) { note.Text=text; }
        private void Report(string text)
        {
            if (!IsDisposed) BeginInvoke((Action)delegate { if (Busy) Status(text); });
        }
        private static string Friendly(Exception error)
        {
            if (error is InvalidDataException || error is IOException) return error.Message;
            if (error is UnauthorizedAccessException) return "没有目录访问权限，请检查本地素材文件。";
            return "未能完成操作，请检查网络、目录和素材包格式。";
        }
        private async void Work(string text,Func<CancellationToken,string> execute,string success,bool focus=false)
        {
            if (Busy) return;
            operation=new CancellationTokenSource();
            var ct=operation.Token;
            UpdateActions();Arrange();Status(text);
            try
            {
                string id=await Task.Run(()=>execute(ct));
                if (focus) ResetFilters();
                Scan(id); Status(success);
            }
            catch (OperationCanceledException) {Status("已取消。");}
            catch (Exception e)
            {
                Status("操作未完成。");
                if(!closeWhenReady) MessageBox.Show(this,Friendly(e),"素材库",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
            finally
            {
                operation.Dispose();operation=null; UpdateActions();Arrange(); grid.Invalidate();
                if (closeWhenReady) Close();
            }
        }
        private void Connection()
        {
            if (Busy) return;
            using (var prompt=new SourceDialog(github,scale))
            {
                var result=prompt.ShowDialog(this);
                if (result==DialogResult.OK || result==DialogResult.Ignore)
                {
                    remote=new Listing[0]; Scan(null);
                    if (result==DialogResult.Ignore) {ResetFilters(); Status("本机凭据已清除，已安装键盘仍可离线使用。"); return;}
                    ResetFilters(); active=3; Filter(true);Reload();
                }
            }
        }
        private void Reload()
        {
            if (Busy) return;
            if (!github.Connected)
            {
                Scan(null);
                if (active==3) Connection();
                else Status("本地素材已刷新。");
                return;
            }
            Work("正在读取私库目录…",ct=>{
                byte[] json=github.ReadCatalog(ct);
                Listing[] next;
                try {next=Catalog.Parse(json);}
                catch(Exception) { throw new InvalidDataException("素材目录或缩略图无效，请检查 catalog.json。"); }
                ct.ThrowIfCancellationRequested();
                remote=next; return null;
            },"本地素材和私库目录已刷新。");
        }
        private void Primary()
        {
            var p=grid.Current;
            if (Busy||p==null) return;
            if (p.Local==null) {Download(p);return;}
            string target=view;
            Work("正在切换桌宠…",ct=>{
                int result=GalleryLink.Send(p.Id,target);
                if (result!=1) throw new IOException(result==-1?"桌宠响应超时，请检查当前视角。":"切换失败，请确认桌宠正在运行，并检查该搭配的素材。");
                return p.Id;
            },"已应用 "+p.Menu.model+" · "+Angle(target));
        }
        private void Import()
        {
            using(var dialog=new OpenFileDialog { Title="导入可信的键盘包", Filter="KeycapPet ZIP 文件|*.zip", CheckFileExists=true, RestoreDirectory=true })
            {
                if (dialog.ShowDialog(this)!=DialogResult.OK) return;
                string zip=dialog.FileName;
                Work("正在检查素材包和渲染各视角…",ct=>{
                    ct.ThrowIfCancellationRequested();
                    return store.Install(zip,null,null,false,dir=>{Artwork.Validate(dir);ct.ThrowIfCancellationRequested();}).id;
                },"已导入。预览后点击「应用到桌面」。",true);
            }
        }
        private void EnsureIdle(Card p)
        {
            int current=GalleryLink.Send(p.Id,"active");
            if (current!=2) throw new IOException(current==1?"请先切换到另一套键盘，再更新或移除。":"请先打开桌宠，确认该素材没有正在使用。");
        }
        private void Download(Card p)
        {
            if (Busy || p==null || p.Remote==null || (p.Local!=null && !p.Update)) return;
            if (p.Update && MessageBox.Show(this,"将用私库版本 "+p.Remote.version+" 替换本机的 "+p.Menu.model+" · "+p.Description+"。是否继续？",
                "更新素材",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK) return;
            Work("正在连接私库…",ct=>{
                if(p.Update) EnsureIdle(p);
                string path=Path.Combine(data,Guid.NewGuid().ToString("N")+".zip");
                try
                {
                    github.Download(p.Id,p.Remote.size,path,n=>Report("下载 "+p.Remote.name+"   "+n+"%"),ct);
                    Report("正在检查 SHA-256 和各视角图集…");
                    return store.Install(path,p.Id,p.Remote.sha256,p.Update,dir=>{
                        Artwork.Validate(dir);ct.ThrowIfCancellationRequested();
                        if(p.Update) EnsureIdle(p);
                    }).id;
                }
                finally {try {File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}}
            },"已安装，点击「应用到桌面」即可使用。",true);
        }
        private void Uninstall()
        {
            var p=grid.Current;
            if(Busy||p==null||!p.Managed) return;
            if(MessageBox.Show(this,"仅移除本机的 "+p.Menu.model+" · "+p.Description+"，保留私库附件。继续吗？",
                "移除素材",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK) return;
            Work("正在检查本地文件…",ct=>{EnsureIdle(p);ct.ThrowIfCancellationRequested();store.Remove(p.Id);return null;},"已从本机移除。");
        }
    }
}
