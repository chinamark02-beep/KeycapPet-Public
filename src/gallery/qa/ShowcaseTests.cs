using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Nut65Desk
{
    // Isolate the real desktop pet and never write the user's preferences.
    internal static class GalleryLink
    {
        internal static void Mark(IntPtr hwnd,bool gallery,bool enabled){}
        internal static bool Activate(){throw new InvalidOperationException("unexpected desktop activation");}
        internal static int Send(string id,string view)
        {
            if(view!="active")throw new InvalidOperationException("unexpected change to the desktop");
            return 2;
        }
    }

    internal sealed class ShowcaseTests : HttpMessageHandler
    {
        internal byte[] feed,combos;
        internal int requests;
        internal bool unexpected;
        internal TaskCompletionSource<bool> pause;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage message,CancellationToken token)
        {
            string uri=message.RequestUri.AbsoluteUri;
            if(message.Headers.Authorization!=null||message.Method!=HttpMethod.Get)unexpected=true;
            byte[] data=null;
            if(uri==GitHubSource.PublicRoot+MaterialCatalog.FileName){requests++;data=feed;}
            else if(uri==GitHubSource.PublicRoot+"catalog.json")data=combos;
            else unexpected=true;
            var response=data==null?new HttpResponseMessage(HttpStatusCode.NotFound):
                new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(data)};
            var wait=pause;
            if(wait==null)return Task.FromResult(response);
            return wait.Task.ContinueWith(_=>response,token,TaskContinuationOptions.None,TaskScheduler.Default);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hwnd,IntPtr dc,int flags);

        internal static void Shot(Form f,string folder,string name)
        {
            if(folder=="-")return;
            f.Refresh();Application.DoEvents();
            using(var bitmap=new Bitmap(f.ClientSize.Width,f.ClientSize.Height,PixelFormat.Format24bppRgb))
            {
                using(var g=Graphics.FromImage(bitmap))
                {
                    var dc=g.GetHdc();
                    try{if(!PrintWindow(f.Handle,dc,3))throw new Exception("PrintWindow failed");}
                    finally{g.ReleaseHdc(dc);}
                }
                bitmap.Save(Path.Combine(folder,name+".png"),ImageFormat.Png);
            }
        }

        [STAThread] static int Main(string[] args)
        {
            try
            {
                if(args[4]=="system")GalleryProgram.SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                var fake=new ShowcaseTests();
                if(args[3]!="-")fake.combos=File.ReadAllBytes(args[3]);
                using(var http=new HttpClient(fake))
                using(var f=Gallery.TestInstance(Path.Combine(args[0],"assets","keyboards"),args[1],
                    new GitHubSource(Path.Combine(args[1],"Gallery"),http)))
                {
                    f.ShowInTaskbar=false;f.Opacity=0;
                    f.Load+=delegate{f.Location=new Point(-29000,-29000);};
                    Exception failure=null;
                    f.Shown+=delegate{
                        f.BeginInvoke((MethodInvoker)delegate{
                            try{f.CheckShowcase(args[0],args[2],fake);}
                            catch(Exception e){failure=e;}
                            finally{f.Close();}
                        });
                    };
                    Application.Run(f);
                    if(failure!=null)throw new Exception("Showcase check failed",failure);
                }
                return 0;
            }
            catch(Exception e){Console.Error.WriteLine(e);return 1;}
        }
    }

    internal sealed partial class Gallery
    {
        internal static Gallery TestInstance(string included,string root,GitHubSource source){return new Gallery(included,root,source);}
        private static void Check(bool ok,string reason){if(!ok)throw new Exception(reason);}
        private static void PumpUntil(Func<bool> ready)
        {
            var watch=Stopwatch.StartNew();
            do
            {
                Application.DoEvents();Thread.Sleep(12);
                if(watch.ElapsedMilliseconds>18000)throw new TimeoutException("gallery not ready");
            }while(!ready());
        }
        private void CheckHeader()
        {
            var shown=Controls.Cast<Control>().Where(c=>c.Visible&&c.Top<HeaderHeight&&c!=transfer&&c!=overlay).ToList();
            Check(shown.Contains(createButton),"missing add");
            foreach(var c in shown)
            {
                Check(c.Left>=0&&c.Right<=ClientSize.Width,"header offscreen "+c.Text);
                foreach(var other in shown)
                    if(c!=other)Check(!c.Bounds.IntersectsWith(other.Bounds),"header collision "+c.Text+" / "+other.Text);
            }
        }
        private void CheckPairViews(string shots,int width)
        {
            int cols=width==955?2:3;
            Check(grid.BackColor==Color.White && BackColor==Color.White,"pair gallery background");
            Check(grid.TileBounds(cols).Y>0 && grid.TileBounds(cols-1).Y==0 &&
                grid.TileBounds(cols*(cols==2?2:3)-1).Bottom<=grid.Height,"full rows at width "+width);
            var first=grid.Items.First();
            var applied=grid.Applied;
            var favorite=grid.Items.Skip(1).FirstOrDefault();
            var selected=grid.Current;
            try
            {
                grid.Applied=first.Id;
                if(favorite!=null)favorites.Add(favorite.Id);
                var heart=grid.CaptionFor(grid.TileBounds(0),first).Heart;
                typeof(CardGrid).GetMethod("OnMouseMove",BindingFlags.Instance|BindingFlags.NonPublic)
                    .Invoke(grid,new object[]{new MouseEventArgs(MouseButtons.None,0,heart.Left+D(16),heart.Top+D(16),0)});
                ShowcaseTests.Shot(this,shots,"pairs-hover-"+width);
                filterButton.PerformClick();
                Check(showFilters && grid.TileBounds(cols*2-1).Bottom<=grid.Height,"filter row clips gallery");
                ShowcaseTests.Shot(this,shots,"pairs-filters-"+width);
                rows.PerformClick();filterButton.PerformClick();
                Check(grid.Compact && !showFilters,"list view toggle");
                ShowcaseTests.Shot(this,shots,"pairs-list-"+width);
                filterButton.PerformClick();tiles.PerformClick();filterButton.PerformClick();
                Check(!grid.Compact && !showFilters,"grid view toggle");
                grid.Current=grid.Items.Last();grid.Reveal();
                grid.Refresh();PumpUntil(()=>!rendering);
                Check(grid.ClientRectangle.Contains(grid.TileBounds(grid.Items.Count-1)),"last pair not fully visible");
                ShowcaseTests.Shot(this,shots,"pairs-more-"+width);
            }
            finally
            {
                grid.Applied=applied;
                if(favorite!=null)favorites.Remove(favorite.Id);
                grid.Current=selected;grid.Arrange(true);
            }
        }
        private void CheckNarrowLayout(string shots)
        {
            // Simulate Windows constraining the client below the preferred minimum on a high-DPI screen.
            var minimum=MinimumSize;
            var original=ClientSize;
            int page=active;
            try
            {
                MinimumSize=Size.Empty;
                active=PublicPage;flags[0]=true;showFilters=true;
                foreach(int width in new[]{400,480,519,520,625,730,769,770,800,834,835,894,895,939})
                {
                    ClientSize=new Size(D(width),D(395));
                    Arrange();CheckHeader();
                    Check(query.Width>=D(96) && grid.Top>=HeaderHeight && grid.Bottom<=ClientSize.Height,
                        "search or grid clipped at "+width);
                    var controls=filters.Concat(new[]{models,colors,reset,sort,tiles,rows}).ToList();
                    foreach(var b in controls)
                    {
                        Check(b.Visible && b.Left>=0 && b.Right<=ClientSize.Width && b.Top>=HeaderHeight &&
                            b.Bottom<grid.Top,"filter clipped at "+width+" "+b.Text);
                        foreach(var other in controls)
                            if(other!=b)Check(!b.Bounds.IntersectsWith(other.Bounds),"filters collide at "+width);
                    }
                    Check(grid.TileBounds(0).Bottom<=grid.Height && grid.ClientRectangle.Contains(emptyAction.Bounds),
                        "first row or empty action clipped at "+width);
                    if(width==400||width==730||width==835)ShowcaseTests.Shot(this,shots,"narrow-"+width);
                    materialsPage.PerformClick();CheckHeader();
                    Check(assetQuery.Width>=D(96) && assets.Top>=HeaderHeight,"narrow material search "+width);
                    if(width==400||width==730)ShowcaseTests.Shot(this,shots,"narrow-materials-"+width);
                    pairPage.PerformClick();
                }
                Console.WriteLine("PASS narrow headers, search, filters and first row from 400 to 939 logical pixels");
            }
            finally
            {
                active=page;flags[0]=false;showFilters=false;
                MinimumSize=minimum;ClientSize=original;Arrange();
            }
        }
        private void CheckRefreshBar(ShowcaseTests fake,Button button)
        {
            // Keep the reply pending until the UI has displayed indeterminate progress.
            var wait=fake.pause=new TaskCompletionSource<bool>();
            try
            {
                button.PerformClick();
                Check(!button.Enabled && transfer.Visible && transfer.Percent==-1 &&
                    transfer.Width==ClientSize.Width && transfer.Bottom==HeaderHeight,
                    "missing refresh progress on "+button.Text);
                CheckHeader();
            }
            finally {wait.SetResult(true);fake.pause=null;}
            PumpUntil(()=>materialLoad==null && publicRefresh==null);
            Check(!transfer.Visible && button.Enabled,"progress not cleared after refresh");
        }
        private void CheckMaterialPhoto(string root,string shots,int width)
        {
            assets.Refresh();
            PumpUntil(()=>assets.Idle);
            var item=assets.Current;
            var previous=assets.TileBounds(assets.Items.IndexOf(item));
            var file=Path.Combine(root,"assets","hd",item.kind,item.id+".jpg");
            assets.SelectCard(item);
            PumpUntil(()=>overlay!=null && overlay.Image!=null);
            var photo=overlay;
            Check(photo.Visible && photo.Bounds==ClientRectangle && Controls.GetChildIndex(photo)==0 &&
                assets.Visible && assets.Current==item && onMaterials,"material preview must cover the client area");
            if(File.Exists(file))
            {
                Check(photo.Image.Size==new Size(1680,760),"missing high-resolution "+item.kind+" image");
                // A later feed can reuse an existing ID with a different thumbnail.
                using(var image=new Bitmap(32,16))
                using(var stream=new MemoryStream())
                {
                    image.Save(stream,ImageFormat.Jpeg);
                    var changed=new MaterialPreview{kind=item.kind,id=item.id,preview=Convert.ToBase64String(stream.ToArray())};
                    changed.Validate();
                    using(var actual=previews.MaterialImage(changed,1680))
                        Check(actual.Size==image.Size,"ignored a changed material thumbnail");
                }
            }
            else using(var thumbnail=item.Open())
                Check(photo.Image.Width>=thumbnail.Width,"preview is smaller than the source thumbnail");
            ShowcaseTests.Shot(this,shots,item.kind+"-preview-"+width);

            const BindingFlags access=BindingFlags.Instance|BindingFlags.NonPublic;
            var bounds=typeof(ZoomOverlay).GetProperty("ImageBounds",access);
            Func<RectangleF> imageArea=()=>(RectangleF)bounds.GetValue(photo,null);
            Action<string,MouseEventArgs> mouse=(method,e)=>
                typeof(ZoomOverlay).GetMethod(method,access).Invoke(photo,new object[]{e});
            int x=photo.Width/2,y=photo.Height/2;
            var original=imageArea();
            var wheel=new HandledMouseEventArgs(MouseButtons.None,0,x,y,120);
            mouse("OnMouseWheel",wheel);
            Check(wheel.Handled && imageArea().Width>original.Width && overlay==photo,"zoom over material photo");
            mouse("OnMouseWheel",new MouseEventArgs(MouseButtons.None,0,x,y,-120));
            Check(Math.Abs(original.Width-imageArea().Width)<1,"reverse zoom");
            var release=new MouseEventArgs(MouseButtons.Left,1,x+D(24),y+D(12),0);
            mouse("OnMouseDown",new MouseEventArgs(MouseButtons.Left,1,x,y,0));
            mouse("OnMouseMove",release);mouse("OnMouseUp",release);
            Check(overlay==photo && Math.Abs(imageArea().Left-original.Left-D(24))<1 &&
                Math.Abs(imageArea().Top-original.Top-D(12))<1,"drag moves the image without dismissing");
            var outside=new MouseEventArgs(MouseButtons.Left,1,2,2,0);
            mouse("OnMouseDown",outside);mouse("OnMouseUp",outside);
            Check(overlay==null && photo.IsDisposed && assets.Current==item &&
                assets.TileBounds(assets.Items.IndexOf(item))==previous,"click outside restores material selection");
        }
        internal void CheckShowcase(string root,string shots,ShowcaseTests fake)
        {
            PumpUntil(()=>publicRefresh==null&&grid.Items.Count>0&&!rendering);
            string activeId=grid.Current.Id;
            var initial=grid.Items.Count;
            var source=File.ReadAllBytes(InstalledShowcase);
            var catalog=MaterialCatalog.Parse(source);
            int boards=catalog.Count(c=>c.Keyboard),caps=catalog.Length-boards;
            Check(boards>0&&caps>0,"incomplete preview inventory");
            // An interrupted older installation must not hide a good bundled copy.
            File.WriteAllText(MaterialCache,"{");
            File.SetLastWriteTimeUtc(MaterialCache,DateTime.UtcNow.AddMinutes(5));
            foreach(int width in new[]{955,1240})
            {
                ClientSize=new Size(D(width),D(width==955?590:810));
                PumpUntil(()=>!rendering);
                CheckHeader();
                ShowcaseTests.Shot(this,shots,"pairs-"+width);
                CheckPairViews(shots,width);
                search.Text="Snow";
                materialsPage.PerformClick();
                PumpUntil(()=>materialLoad==null && assets.Idle);
                CheckHeader();
                Check(onMaterials&&overlay==null&&assets.Visible&&!grid.Visible&&!filterButton.Visible&&
                    BackColor==PaintKit.Page&&assets.BackColor==PaintKit.Page&&
                    assets.Items.Count==catalog.Length&&fake.requests==0,"offline read-only view");
                ShowcaseTests.Shot(this,shots,"materials-"+width);
                categories[1].PerformClick();
                Check(assets.Items.Count==boards&&assets.Items.All(c=>c.Keyboard),"keyboard filter");
                CheckMaterialPhoto(root,shots,width);
                categories[2].PerformClick();
                Check(assets.Items.Count==caps&&assets.Items.All(c=>!c.Keyboard),"keycap filter");
                CheckMaterialPhoto(root,shots,width);
                ShowcaseTests.Shot(this,shots,"caps-"+width);
                assetSearch.Text="蒸汽波";
                int matches=catalog.Count(c=>!c.Keyboard&&c.Search.Contains("蒸汽波"));
                Check(matches>0&&assets.Items.Count==matches&&assets.Items.All(c=>c.Search.Contains("蒸汽波")),"localized search");
                pairPage.PerformClick();
                Check(!onMaterials&&search.Text=="Snow"&&!assets.Visible&&grid.Visible,"independent searches");
                search.Clear();
                materialsPage.PerformClick();
                Check(assetSearch.Text=="蒸汽波"&&assets.Items.Count==matches,"restore search");
                assetSearch.Text="nonexistent-id";
                Check(assets.Items.Count==0,"empty view");
                assetSearch.Clear();categories[0].PerformClick();
                pairPage.PerformClick();
                PumpUntil(()=>!rendering);
                Check(grid.Items.Count==initial,"pair list changed");
                SelectItem(grid.Items.First(p=>p.Id==activeId));
                PumpUntil(()=>overlay!=null && overlay.Image!=null);
                Check(overlay.Bounds==ClientRectangle && Controls.GetChildIndex(overlay)==0 &&
                    grid.Visible && grid.Current.Id==activeId,"preview over the selected pair");
                ShowcaseTests.Shot(this,shots,"pair-preview-"+width);
                overlay.Close();
                Check(overlay==null && createButton.Visible && grid.Items.Count==initial &&
                    grid.Current.Id==activeId,"close restores pair list");
                CheckHeader();
            }
            CheckNarrowLayout(shots);
            var remote=grid.Items.FirstOrDefault(p=>p.Local==null &&
                File.Exists(Path.Combine(root,"assets","hd","combinations",p.Id+".png")));
            if(remote!=null)
            {
                SelectItem(remote);
                PumpUntil(()=>overlay!=null && overlay.Image!=null);
                Check(overlay.Image.Size==new Size(1680,720) && remote.Local==null && !fake.unexpected,
                    "remote preview should use the bundled image without a package download");
                ShowcaseTests.Shot(this,shots,"remote-preview");
                overlay.Close();
                var next=new Card{Remote=new Listing{id=remote.Id,capabilities=remote.Remote.capabilities,
                    sha256=new string('0',64),preview=remote.Remote.preview}};
                using(var image=previews.CardImage(next,next.DefaultView,1680))
                using(var fallback=next.Remote.Preview())
                    Check(image.Size==fallback.Size,"outdated HD image used for a different release package");
            }
            Console.WriteLine("PASS gallery {0}x: {1} cases / {2} sets, responsive navigation, search and zoom overlays",scale,boards,caps);
            CheckRefreshBar(fake,sync);
            materialsPage.PerformClick();
            assets.Current=assets.Items.Last();assets.Reveal();
            string selected=assets.Current.id;
            fake.feed=source;
            CheckRefreshBar(fake,refreshMaterials);
            Check(fake.requests==1&&!fake.unexpected&&File.ReadAllBytes(MaterialCache).SequenceEqual(source),"refresh not cached");
            Check(assets.Current.id==selected&&assets.Items.Contains(assets.Current),"refresh lost selection");
            fake.feed=new byte[]{123,125};
            refreshMaterials.PerformClick();PumpUntil(()=>materialLoad==null);
            Check(libraryNotice.Visible&&assets.Items.Count==catalog.Length&&File.ReadAllBytes(MaterialCache).SequenceEqual(source),"bad feed replaced cache");
            fake.feed=null;
            refreshMaterials.PerformClick();PumpUntil(()=>materialLoad==null);
            Check(!fake.unexpected&&fake.requests==3&&libraryNotice.Visible&&assets.Items.Count==catalog.Length,"offline fallback");
            // Simulate a later launch, with a newer preview feed already in the user profile.
            var updated=System.Text.Encoding.UTF8.GetString(source).Replace("\"name\":\"DP104\"","\"name\":\"DP104 cached\"");
            File.WriteAllText(MaterialCache,updated);
            pairPage.PerformClick();
            assets.ClearImages();
            catalogItems=new MaterialPreview[0];
            File.SetLastWriteTimeUtc(MaterialCache,DateTime.UtcNow.AddMinutes(5));
            materialsPage.PerformClick();
            PumpUntil(()=>materialLoad==null && assets.Idle);
            Check(fake.requests==3&&assets.Items.Count==catalog.Length&&!libraryNotice.Visible&&
                assets.Items.Any(p=>p.name=="DP104 cached"),"offline cached previews");
            Console.WriteLine("PASS anonymous updates, invalid data rejection, offline fallback, warm and cold caches");
            using(var dlg=new CreateDialog(scale,root))
            {
                dlg.ShowInTaskbar=false;dlg.Opacity=0;
                dlg.Load+=delegate{dlg.Location=new Point(-29000,-29000);};
                dlg.Show();PumpUntil(()=>dlg.Controls.Cast<Control>().All(c=>c.Visible&&c.IsHandleCreated));
                PumpUntil(()=>true);
                Check(dlg.Prompt.Contains(Path.Combine(root,"CREATE.md"))&&dlg.Controls.OfType<Button>().All(b=>b.Enabled),"guide not available");
                foreach(var label in dlg.Controls.OfType<Label>())
                    Check(PaintKit.Measure(label.Text,label.Font)<=label.Width,"clipped label "+label.Text);
                foreach(Control c in dlg.Controls)
                {
                    Check(dlg.ClientRectangle.Contains(c.Bounds),"clipped control "+c.Text);
                    foreach(Control other in dlg.Controls)
                        if(other!=c)Check(!c.Bounds.IntersectsWith(other.Bounds),"overlap "+c.Text+" / "+other.Text);
                }
                ShowcaseTests.Shot(dlg,shots,"create");
                if(shots!="-")
                    using(var bmp=new Bitmap(dlg.Width,dlg.Height))
                    {
                        dlg.DrawToBitmap(bmp,new Rectangle(Point.Empty,dlg.Size));
                        bmp.Save(Path.Combine(shots,"create-dialog.png"),ImageFormat.Png);
                    }
                dlg.Close();
            }
            using(var dlg=new CreateDialog(scale,data))
                Check(dlg.Controls.OfType<Button>().All(b=>!b.Enabled),"missing guide");
            Console.WriteLine("PASS creator guide, prompt, missing guide");
        }
    }
}
