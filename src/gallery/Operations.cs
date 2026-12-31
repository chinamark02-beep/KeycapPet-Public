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
        private CancellationTokenSource publicRefresh;
        private bool publicFailed;
        private bool Busy { get {return operation!=null;} }

        private void ClearImages()
        {
            waiting.Clear();
            foreach (var image in thumbs.Values) if (image!=null) image.Dispose();
            thumbs.Clear();ShowHero(null);
        }
        // Keep completed images across local rescans and remote catalog updates.
        private void ReuseThumbnails()
        {
            waiting.Clear();
            var current=all.ToDictionary(c=>c.Id,StringComparer.OrdinalIgnoreCase);
            var previous=thumbs.ToArray();
            thumbs.Clear();
            foreach(var entry in previous)
            {
                if(entry.Value==null)continue;
                Card next;
                var old=entry.Key;
                if(current.TryGetValue(old.Id,out next) && old.SamePreview(next))
                    thumbs.Add(next,entry.Value);
                else entry.Value.Dispose();
            }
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
                    var preview=p.Remote;
                    bool installedPreview=p.Managed && !p.Update && preview!=null;
                    Bitmap image=null;
                    try
                    {
                        image=await Task.Run(()=>{
                            if (p.Local==null || installedPreview) return preview.Preview();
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
                    thumbs.Add(p,image);
                    int index=grid.Items.IndexOf(p);
                    if(index>=0)grid.Invalidate(grid.TileBounds(index));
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
            catch (Exception) { if (!IsDisposed && id==revision && !Busy) Status("预览失败，请检查图集和安装目录。"); }
            finally {previewLock.Release();}
        }
        private void Zoom()
        {
            if (hero.Image==null || grid.Current==null) return;
            var desktop=Screen.FromControl(this).WorkingArea;
            using (var copy=new Bitmap(hero.Image))
            using (var modal=new Form{Text=grid.Current.Menu.model+" · "+grid.Current.Description+"   "+Angle(view),
                StartPosition=FormStartPosition.CenterParent, BackColor=PaintKit.Page,ShowInTaskbar=false,KeyPreview=true,
                ClientSize=new Size(desktop.Width-D(60),desktop.Height-D(90))})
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
            remove.Text="移除";
            Hint(remove, p!=null && p.Id==grid.Applied?"请先切换到其他键盘":"移除已安装的素材");
            primary.Enabled=secondary.Enabled=import.Enabled=connect.Enabled=!Busy;
            sync.Enabled=!Busy && publicRefresh==null;
            sync.Text=publicRefresh!=null?"刷新中":publicFailed&&ShowPublic?"重试":"刷新";
            Hint(sync,publicFailed&&ShowPublic&&shared.Length>0?"正在使用上次的公共目录，点击重试":"刷新"+SourceName);
            grid.Busy=Busy;grid.Invalidate();
            openPublic.Enabled=openPrivate.Enabled=!Busy;
            openPublic.Text=active==PublicPage?"返回全部素材":"公共素材";
            openPrivate.Visible=github.Connected;
            openPrivate.Text=active==PrivatePage?"返回全部素材":"我的私库";
            connect.Text=github.HasSavedCredential?"管理私库连接…":"连接私库…";
            downloadAll.Visible=ShowPublic;
            UpdatePublicActions();
            ((GalleryButton)primary).Mark=local?Glyph.Desktop:Glyph.Download;
            primary.Text=p==null?"":local?"应用到桌面":"下载并安装   "+p.Size;
            if(p!=null && p.Update)secondary.Text="下载更新  "+p.Size;
        }
        private IEnumerable<Card> MissingPublic()
        {
            // Work from the whole public catalog, independent of search and filters.
            return all.Where(c=>!usingPrivate && c.Remote!=null && c.Local==null);
        }
        private bool CanRetry
        {
            get {return (active==PublicPage&&shared.Length==0)||(active==PrivatePage&&personal.Length==0)||
                (active==0&&all.Count==0);}
        }
        private void UpdatePublicActions()
        {
            int missing=MissingPublic().Count();
            bool loading=publicRefresh!=null;
            downloadAll.Text=missing>0?"下载全部公共素材（"+missing+" 套）":shared.Length>0?"公共素材已全部安装":"下载全部公共素材";
            downloadAll.Enabled=ShowPublic && !Busy && !loading && missing>0;
            bool retry=CanRetry;
            bool pending=loading && ShowPublic && shared.Length==0 && grid.Items.Count==0;
            grid.EmptyMessage=pending?"正在读取公共素材…":retry&&usingPrivate?(Busy?"正在读取私库…":"私库暂无素材"):retry?(publicFailed?"无法连接公共素材库，请检查网络":"公共目录暂时为空"):
                HasFilters?"没有符合条件的素材":active==2?"还没有收藏的搭配":active==PrivatePage?"私库暂无素材":"这里还没有素材";
            emptyAction.Visible=grid.Items.Count==0 && !pending && !Busy;
            emptyAction.Text=retry?"重试":HasFilters?"清除筛选":"浏览全部素材";
            if(grid.Items.Count==0)grid.Invalidate();
        }
        private void Status(string text)
        {
            bool resize=(note.Text.Length==0)!=(text.Length==0);
            note.Text=text;tip.SetToolTip(note,text);
            noticeTimer.Stop();
            if(!Busy&&text.Length>0)noticeTimer.Start();
            if(resize)Arrange();
        }
        private void Report(string text,CancellationToken ct)
        {
            if (!IsDisposed) BeginInvoke((Action)delegate {
                if (Busy && operation.Token==ct && !ct.IsCancellationRequested) Status(text);
            });
        }
        private static string Friendly(Exception error)
        {
            if (error is InvalidDataException || error is IOException) return error.Message;
            if (error is UnauthorizedAccessException) return "没有目录访问权限，请检查本地素材文件。";
            return "未能完成操作，请检查网络、目录和素材包格式。";
        }
        private void Work(string text,Func<CancellationToken,string> execute,string success,bool focus=false)
        {
            Work(text,execute,id=>{
                if (focus) ResetFilters();
                Scan(focus?id:null,!focus);
                if(focus)grid.Reveal();
                Status(success);
            });
        }
        private async void Work(string text,Func<CancellationToken,string> execute,Action<string> complete)
        {
            if (Busy) return;
            StopPublicRefresh();
            operation=new CancellationTokenSource();
            var ct=operation.Token;
            cancel.Enabled=true; UpdateActions();Arrange();Status(text);
            try
            {
                string result=await Task.Run(()=>execute(ct));
                complete(result);
            }
            catch (OperationCanceledException) {Status("已取消。");}
            catch (Exception e)
            {
                Status("操作未完成。");
                if(!closeWhenReady) MessageBox.Show(this,Friendly(e),"素材库",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
            finally
            {
                operation.Dispose();operation=null; UpdateActions();Status(note.Text);Arrange(); grid.Invalidate();
                if (closeWhenReady) Close();
            }
        }
        private void StopPublicRefresh()
        {
            var pending=publicRefresh;
            publicRefresh=null;
            if (pending!=null) pending.Cancel();
        }
        private async void RefreshPublic()
        {
            if (Busy || usingPrivate || publicRefresh!=null) return;
            var request=new CancellationTokenSource();
            publicRefresh=request;
            publicFailed=false;
            UpdateActions(); Status("");
            try
            {
                if (shared.Length==0)
                {
                    var saved=await Task.Run(()=>PublicCatalogCache.Read(data));
                    if (publicRefresh!=request || IsDisposed || usingPrivate) return;
                    if (saved!=null && saved.Length>0) ApplyPublicCatalog(saved);
                }
                Listing[] next=await Task.Run(()=>PublicCatalogCache.Refresh(github,data,request.Token));
                if (publicRefresh!=request || IsDisposed || usingPrivate) return;
                ApplyPublicCatalog(next);
                if(next.Length==0)Status("公共素材目录为空，请稍后刷新。");
            }
            catch (Exception)
            {
                if (publicRefresh==request && !IsDisposed) {
                    publicFailed=true;
                    // With a usable cache the retry button is enough. A transient footer would crop the last row.
                    if(shared.Length==0)Status("无法刷新公共素材，请检查网络后重试。也可导入 ZIP。");
                }
            }
            finally
            {
                if (publicRefresh==request) {
                    publicRefresh=null;
                    if (!IsDisposed) UpdateActions();
                }
                request.Dispose();
            }
        }
        private void SelectPage(int page)
        {
            if (page>=PublicPage && Busy) return;
            if (page==PrivatePage && !github.Connected) {Connection();return;}
            ClearSearch();active=page;inspecting=false;showFilters=false;
            if (page>=PublicPage && usingPrivate!=(page==PrivatePage))
            {
                StopPublicRefresh();
                usingPrivate=page==PrivatePage;
                Scan(null);Status("当前来源 · "+SourceName);
            }
            else Filter(true);
            if (page>=PublicPage && remote.Length==0 && publicRefresh==null) Reload();
        }
        private void Connection()
        {
            if (Busy) return;
            using (var prompt=new SourceDialog(github,scale))
            {
                var result=prompt.ShowDialog(this);
                if (result==DialogResult.OK || result==DialogResult.Ignore)
                {
                    StopPublicRefresh();
                    personal=new Listing[0];
                    usingPrivate=result==DialogResult.OK;
                    inspecting=false;ResetFilters(); active=usingPrivate?PrivatePage:PublicPage; Scan(null);
                    if (usingPrivate || shared.Length==0) Reload();
                    else Status("已清除私库凭据，已切回公共素材。");
                }
            }
        }
        private void Reload()
        {
            if (Busy || publicRefresh!=null) return;
            if (!usingPrivate)
            {
                if (ShowPublic) ClearSearch();
                Scan(null,true); RefreshPublic(); return;
            }
            if (!github.Connected)
            {
                Scan(null);
                if (active==PrivatePage) Connection();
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
                },"已导入素材。",true);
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
            bool fromPrivate=usingPrivate;
            if (p.Update && MessageBox.Show(this,"将用"+SourceName+"版本 "+p.Remote.version+" 替换本机的 "+p.Menu.model+" · "+p.Description+"。是否继续？",
                "更新素材",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK) return;
            Work("正在读取"+SourceName+"…",ct=>InstallDownload(p,fromPrivate,"",ct),
                "已安装。");
        }
        private string InstallDownload(Card p,bool fromPrivate,string position,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if(p.Update) EnsureIdle(p);
            string path=Path.Combine(data,Guid.NewGuid().ToString("N")+".zip");
            try
            {
                Action<int> progress=n=>Report(position+"下载 "+n+"%  ·  "+p.Remote.name,ct);
                if (fromPrivate) github.Download(p.Remote.id,p.Remote.size,path,progress,ct);
                else github.DownloadPublic(p.Remote.id,p.Remote.size,path,progress,ct);
                Report(position+"正在校验 SHA-256 和各视角图集…",ct);
                return store.Install(path,p.Id,p.Remote.sha256,p.Update,dir=>{
                    ct.ThrowIfCancellationRequested();
                    Artwork.Validate(dir);ct.ThrowIfCancellationRequested();
                    if(p.Update) EnsureIdle(p);
                }).id;
            }
            finally {try {File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }
        private void DownloadAll()
        {
            if (!ShowPublic || Busy || publicRefresh!=null) return;
            var items=MissingPublic().ToArray();
            if (items.Length==0) return;
            string size=(items.Sum(c=>c.Remote.size)/1048576.0).ToString("N1")+" MiB";
            string prompt="下载并安装全部缺少的 "+items.Length+" 套公共素材（约 "+size+"）？"+
                "\n\n包含筛选范围外的素材，跳过本机已有的搭配。取消后会保留已完成的安装。";
            if (MessageBox.Show(this,prompt,"下载全部公共素材",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2)!=DialogResult.OK) return;
            DownloadMissing(items);
        }
        private void DownloadMissing(Card[] items)
        {
            Work("正在下载公共素材…",ct=>InstallMissing(items,ct),summary=>{
                // Re-scan even after cancellation or partial failure so retry only fetches the remainder.
                Scan(null,true); Status(summary);
            });
        }
        private string InstallMissing(Card[] items,CancellationToken ct)
        {
            int installed=0,failed=0;
            string reason=null;
            for (int i=0;i<items.Length && !ct.IsCancellationRequested;i++)
            {
                var p=items[i];
                string position=(i+1)+"/"+items.Length+"  ";
                try
                {
                    Report(position+"正在连接…  "+p.Remote.name,ct);
                    InstallDownload(p,false,position,ct);
                    installed++;
                }
                catch (Exception e)
                {
                    if (ct.IsCancellationRequested) break;
                    failed++;
                    if (reason==null) reason=p.Menu.model+" · "+Friendly(e);
                }
            }
            string done="已安装 "+installed+" 套";
            if (ct.IsCancellationRequested) return "已取消，"+done+"。点「下载全部」继续。";
            if (failed>0) return done+"，失败 "+failed+" 套。点「下载全部」重试。"+reason;
            return done+"公共素材，选中后可应用到桌面。";
        }
        private void Uninstall()
        {
            var p=grid.Current;
            if(Busy||p==null||!p.Managed) return;
            if(MessageBox.Show(this,"仅移除本机的 "+p.Menu.model+" · "+p.Description+"，保留线上附件。继续吗？",
                "移除素材",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK) return;
            Work("正在检查本地文件…",ct=>{EnsureIdle(p);ct.ThrowIfCancellationRequested();store.Remove(p.Id);return null;},id=>{
                inspecting=false;Scan(null,true);Status("已从本机移除。");
            });
        }
    }
}
