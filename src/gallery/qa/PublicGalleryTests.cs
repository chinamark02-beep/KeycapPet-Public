using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Nut65Desk
{
    // Test-PublicGallery.ps1 compiles this into a fresh temporary directory.
    // No windows are shown. All profiles and packages stay in the test directory.
    internal static class PublicGalleryTests
    {
        [STAThread] private static int Main()
        {
            try
            {
                GalleryProgram.SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Gallery.CheckPublicGallery(AppDomain.CurrentDomain.BaseDirectory);
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
    }

    internal sealed partial class Gallery
    {
        private sealed class TestFeed : HttpMessageHandler
        {
            internal readonly Dictionary<string,byte[]> Files=new Dictionary<string,byte[]>();
            internal readonly List<string> Requests=new List<string>();
            internal string Corrupt, Stall;
            internal bool Offline, UnexpectedRequest;
            internal volatile bool Waiting;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                if (request.Method!=HttpMethod.Get || request.Headers.Authorization!=null ||
                    !request.RequestUri.AbsoluteUri.StartsWith(GitHubSource.PublicRoot,StringComparison.Ordinal) ||
                    request.Headers.CacheControl==null || !request.Headers.CacheControl.NoCache)
                    UnexpectedRequest=true;
                string name=Path.GetFileName(request.RequestUri.AbsolutePath);
                Requests.Add(name);
                if (Offline) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
                if (name==Stall)
                {
                    var reply=new TaskCompletionSource<HttpResponseMessage>();
                    token.Register(()=>reply.TrySetCanceled());
                    Waiting=true;
                    return reply.Task;
                }
                byte[] data=Files[name];
                if (name==Corrupt) { data=(byte[])data.Clone(); data[8]^=16; }
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(data)});
            }

            internal Listing[] Build(string folder)
            {
                var json=new JavaScriptSerializer();
                var items=new Listing[32];
                var caps=new KeyboardCapabilities { modes=new[]{"2d"},views=new string[0],
                    effects=new[]{"color"},lighting=new[]{"off"} };
                byte[] png;
                using (var bitmap=new Bitmap(100,160))
                using (var stream=new MemoryStream())
                {
                    bitmap.Save(stream,ImageFormat.Png);
                    png=stream.ToArray();
                }
                for (int i=0;i<items.Length;i++)
                {
                    string id="test-"+i.ToString("D2");
                    var package=new KeyboardPackage { formatVersion=1,id=id,name="Sample "+id,capabilities=caps,
                        menu=new KeyboardMenuPath{model=i==3?"test-02":id,color=i==3?"Yellow":"White",keycaps="Test"} };
                    var layout=new { width=100,height=80,frames=2,keys=new[]{new{code="KeyA",x=0,y=0,w=10,h=10}} };
                    string path=Path.Combine(folder,id+".zip");
                    using (var file=File.Open(path,FileMode.CreateNew))
                    using (var zip=new ZipArchive(file,ZipArchiveMode.Create))
                    {
                        using (var w=new StreamWriter(zip.CreateEntry("keyboard.json").Open())) w.Write(json.Serialize(package));
                        using (var w=new StreamWriter(zip.CreateEntry("layout.json").Open())) w.Write(json.Serialize(layout));
                        foreach (string name in new[]{"atlas.png","atlas-dark.png"})
                            using (var dst=zip.CreateEntry(name).Open()) dst.Write(png,0,png.Length);
                    }
                    var bytes=Files[id+".zip"]=File.ReadAllBytes(path);
                    items[i]=new Listing { id=id,name=package.name,version="1",keys=1,size=bytes.Length,
                        sha256=PackageStore.Digest(path),menu=package.menu,capabilities=caps,preview=Convert.ToBase64String(png) };
                }
                items[1].sha256=new string('0',64); // The installed copy must be skipped even with an update available.
                Files["catalog.json"]=Encoding.UTF8.GetBytes(json.Serialize(new Catalog{formatVersion=1,items=items}));
                return items;
            }
        }

        private static void Expect(bool ok,string step)
        {
            if (!ok) throw new Exception("Failed: "+step);
        }
        private static void WaitFor(Func<bool> ready)
        {
            var elapsed=System.Diagnostics.Stopwatch.StartNew();
            do
            {
                Application.DoEvents();
                Thread.Sleep(5);
                if (elapsed.Elapsed.TotalSeconds>30) throw new TimeoutException("Gallery operation timed out");
            } while (!ready());
        }
        private void CheckOpening()
        {
            var area=Screen.FromHandle(Handle).WorkingArea;
            Expect(area.Contains(Bounds) && Math.Abs(Left-area.Left-(area.Width-Width)/2)<=1 &&
                Math.Abs(Top-area.Top-(area.Height-Height)/2)<=1,"centered in the working area on first open");
            Expect(grid.Items.Count==0 && grid.EmptyMessage=="正在读取素材…","loading before first scan");
            // A hidden form makes all its children report Visible=false, even a visible empty action.
            grid.Controls.Remove(emptyAction);
            try {Expect(!emptyAction.Visible,"no empty action before first scan");}
            finally {grid.Controls.Add(emptyAction);}
            Console.WriteLine("PASS centered opening and initial loading state");
        }
        private void PaintButton(Button button,Bitmap target,Color previous)
        {
            target.SetResolution(96*scale,96*scale);
            using(var g=Graphics.FromImage(target))
            using(var e=new PaintEventArgs(g,button.ClientRectangle))
            {
                // ButtonBase is opaque. Simulate a reused buffer without clearing it to the parent color.
                g.Clear(previous);
                InvokePaint(button,e);
            }
        }
        private void CheckButtonPaint(Button button,Color background)
        {
            string name=button.Text.Length>0?button.Text:button.AccessibleName;
            int w=button.ClientSize.Width,h=button.ClientSize.Height;
            using(var first=new Bitmap(w,h,PixelFormat.Format32bppRgb))
            using(var second=new Bitmap(w,h,PixelFormat.Format32bppRgb))
            {
                PaintButton(button,first,PaintKit.Accent);
                PaintButton(button,second,Color.Black);
                for(int y=0;y<h;y++)
                for(int x=0;x<w;x++)
                {
                    int pixel=first.GetPixel(x,y).ToArgb();
                    if(pixel!=second.GetPixel(x,y).ToArgb())
                        throw new Exception("Previous paint visible on "+name+" at "+x+","+y);
                    if((x==0||x==w-1)&&(y==0||y==h-1))
                        Expect(pixel==background.ToArgb(),"wrong background at corner of "+name);
                }
            }
        }
        private void CardMouseDown(Point pt, MouseButtons button, int clicks)
        {
            typeof(CardGrid).GetMethod("OnMouseDown",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(grid,new object[]{new MouseEventArgs(button,clicks,pt.X,pt.Y,0)});
        }
        private void CheckCardGestures()
        {
            // Exercise the actual hit tests without sending commands to the desktop pet.
            var quick=grid.QuickAction;
            var download=grid.Download;
            var toggle=grid.ToggleFavorite;
            var show=grid.ShowMenu;
            var applied=grid.Applied;
            var actions=new List<string>();
            try
            {
                grid.QuickAction=p=>actions.Add("quick "+p.Id);
                grid.Download=p=>actions.Add("download "+p.Id);
                grid.ToggleFavorite=p=>actions.Add("favorite "+p.Id);
                grid.ShowMenu=(p,pt)=>actions.Add("menu "+p.Id);
                grid.Applied="test-01"; // An applied keyboard can also have an update.
                foreach(bool compact in new[]{false,true})
                {
                    SetCompact(compact);
                    foreach(string id in new[]{"test-00","test-01","test-02"})
                    {
                        var p=grid.Items.Single(c=>c.Id==id);
                        grid.Current=p;
                        grid.Reveal();
                        var r=grid.TileBounds(grid.Items.IndexOf(p));
                        var center=new Point(r.Left+r.Width/2,r.Top+r.Height/2);
                        actions.Clear();
                        CardMouseDown(center,MouseButtons.Left,1);
                        Expect(actions.Count==0 && overlay==null,"missing double-click grace period");
                        CardMouseDown(center,MouseButtons.Left,2);
                        Expect(actions.Single()=="quick "+id && overlay==null,"one action per double click");
                        CardMouseDown(center,MouseButtons.Right,1);
                        Expect(actions.Count==2 && actions.Last()=="menu "+id && overlay==null,"right click opens only the card menu");
                        var caption=grid.CaptionFor(r,p);
                        var heart=new Point(caption.Heart.Left+D(16),caption.Heart.Top+D(16));
                        CardMouseDown(heart,MouseButtons.Left,1);
                        CardMouseDown(heart,MouseButtons.Left,2);
                        Expect(actions.Count==3 && actions.Last()=="favorite "+id && overlay==null,"favorite target toggles once");
                        if(id==grid.Applied)
                        {
                            Expect(!caption.Current.IsEmpty,"missing current badge");
                            CardMouseDown(new Point(caption.Current.Left+D(10),caption.Current.Top+D(16)),MouseButtons.Left,1);
                            Expect(actions.Count==3,"current indicator is not the update button");
                        }
                        if(p.Local==null || p.Update)
                        {
                            var icon=new Point(caption.Action.Left+D(13),caption.Action.Top+D(16));
                            CardMouseDown(icon,MouseButtons.Left,1);
                            CardMouseDown(icon,MouseButtons.Left,2);
                            Expect(actions.Count==4 && actions.Last()=="download "+id && overlay==null,
                                "download or update icon bypasses preview and never applies");
                            CardMouseDown(new Point(caption.Action.Left+D(39),icon.Y),MouseButtons.Left,1);
                            Expect(actions.Count==5 && actions.Last()=="download "+id,"download or update text is clickable");
                        }
                        using(var options=CardMenu(p))
                        {
                            var labels=options.Items.OfType<ToolStripMenuItem>().Select(m=>m.Text).ToArray();
                            Expect(labels.Any(t=>t.Contains("信息")),"card information");
                            Expect(labels.Any(t=>t.Contains("更新"))==p.Update,"update visibility");
                            Expect(labels.Any(t=>t.Contains("移除"))==p.Managed,"remove visibility");
                        }
                    }
                }
            }
            finally
            {
                grid.QuickAction=quick;grid.Download=download;grid.ShowMenu=show;
                grid.ToggleFavorite=toggle;grid.Applied=applied;
                SetCompact(false);
            }
            Console.WriteLine("PASS delayed preview, double click, favorite, update, download and context actions in both layouts");
        }
        private void CheckCaptions()
        {
            var menu=new KeyboardMenuPath{model=new string('长',80),color=new string('红',80),keycaps=new string('蓝',100)};
            var test=new Card{Local=new KeyboardPackage{id="long",menu=menu},Update=true};
            var applied=grid.Applied;
            try
            {
                grid.Applied=test.Id;
                foreach(bool compact in new[]{true,false})
                foreach(bool favorite in new[]{true,false})
                {
                    SetCompact(compact);
                    if(favorite)favorites.Add(test.Id);else favorites.Remove(test.Id);
                    var r=grid.TileBounds(0);
                    var caption=grid.CaptionFor(r,test);
                    var parts=new[]{caption.Title,caption.Current,caption.Action,caption.Heart,caption.Description};
                    for(int i=0;i<parts.Length;i++)
                    {
                        Expect(r.Contains(parts[i]) && parts[i].Width>0,"clipped long title or action");
                        for(int j=0;j<i;j++)Expect(!parts[j].IntersectsWith(parts[i]),"caption overlaps an action");
                    }
                    Expect(caption.Current.Width-D(21)>=PaintKit.Measure("使用中",PaintKit.Small) &&
                        caption.Action.Width-D(27)>=PaintKit.Measure("更新",PaintKit.Small),"clipped badge text");
                }
            }
            finally{favorites.Remove(test.Id);grid.Applied=applied;SetCompact(false);}
        }
        private void CheckSizing()
        {
            Expect(overlay==null && !showFilters && grid.Items.Count==32,"start in the flat gallery");
            Expect(grid.Items.Take(31).Select(c=>c.Menu.model).Distinct().Count()==31,"different models first");
            foreach(var width in new[]{955,1000,1040,1100,1240,1350,1420})
            {
                ClientSize=new Size(D(width),D(590));
                showFilters=true;
                Arrange();
                int columns=width<1040?2:width<1420?3:4;
                Expect(grid.TileBounds(columns-1).Y==grid.TileBounds(0).Y &&
                    grid.TileBounds(columns).Y>grid.TileBounds(0).Y,"column count at width "+width);
                Expect(grid.TileBounds(2*columns-1).Bottom<=grid.Height,"two full rows with filters at width "+width);
                CheckCaptions();
                foreach(var b in new[]{sync,filterButton,models,colors,sort})
                {
                    var needed=TextRenderer.MeasureText(b.Text,b.Font);
                    Expect(b.Width>=needed.Width+D(26) && b.Height>=needed.Height,"clipped button "+b.Text);
                }
                Expect(tabs.Last().Right<query.Left && query.Right<filterButton.Left &&
                    filterButton.Right<sync.Left && sync.Right<more.Left && more.Right<ClientSize.Width,"main toolbar overlap");
                Expect(query.Bottom<models.Top && models.Right<colors.Left && colors.Right<filters.First().Left &&
                    filters.Last().Right<reset.Left && reset.Right<sort.Left && rows.Bottom<grid.Top,"filters overlap");
                if(width==1240)
                {
                    foreach(var b in tabs.Concat(new[]{filterButton,sync,more,cancel}))CheckButtonPaint(b,Color.White);
                    foreach(var b in filters.Concat(new[]{models,colors,sort,reset,emptyAction}))
                        CheckButtonPaint(b,Color.White);
                    foreach(var b in new[]{tiles,rows})CheckButtonPaint(b,PaintKit.Hex(0xe9ebf2));
                }
                var selected=grid.Items.Single(c=>c.Id=="test-01");
                SetCompact(true);SelectItem(selected);
                WaitFor(()=>overlay!=null && overlay.Image!=null);
                var opened=overlay;
                Expect(Controls.GetChildIndex(opened)==0 && grid.Current==selected,"preview above gallery");
                opened.Close();
                Expect(opened.IsDisposed && overlay==null && grid.Compact && grid.Current==selected,
                    "return to same selection");
                SetCompact(false);
            }
            CheckCardGestures();
            SelectPage(2);
            Expect(grid.Items.Count==0 && overlay==null,"empty favorites");
            SelectPage(PublicPage);
            board="test-02";finish="Yellow";Filter(true);
            Expect(grid.Items.Single().Id=="test-03" && HasFilters,"filter by model and color");
            Toggle(grid.Current);SelectPage(2);
            Expect(grid.Items.Single().Id=="test-03" && !HasFilters,"favorites reset unrelated filters");
            SelectItem(grid.Current);
            overlay.Close();
            grid.ToggleFavorite(grid.Current);
            Expect(grid.Items.Count==0 && overlay==null,"remove last favorite after closing preview");
            SelectPage(PublicPage);
            Console.WriteLine("PASS gallery layout, button paint, filters, grid/list, previews and empty favorites");
        }
        private void CheckSingle(TestFeed feed)
        {
            search.Text="test";flags[0]=true;Filter(true);
            grid.Current=grid.Items.Single(c=>c.Id=="test-21");
            grid.Reveal();
            int index=grid.Items.IndexOf(grid.Current);
            var before=grid.TileBounds(index);
            string[] order=grid.Items.Select(c=>c.Id).ToArray();
            Expect(grid.TileBounds(0).Y<0 && before.Bottom<=grid.Height,"scrolled to non-first item");
            int n=feed.Requests.Count;
            var point=new Point(before.Left+before.Width/2,before.Top+before.Height/2);
            CardMouseDown(point,MouseButtons.Left,1);
            CardMouseDown(point,MouseButtons.Left,2);
            WaitFor(()=>!Busy);
            Expect(feed.Requests.Count==n+1 && feed.Requests.Last()=="test-21.zip","only download tapped package");
            Expect(overlay==null && grid.Current.Local!=null && grid.Current.Id=="test-21" &&
                search.Text=="test" && flags[0] && active==PublicPage,"download in place");
            Expect(grid.TileBounds(index)==before && order.SequenceEqual(grid.Items.Select(c=>c.Id)),"no jump after download");
            grid.SelectCard(grid.Current);
            WaitFor(()=>overlay!=null && overlay.Image!=null);
            overlay.Close();
            Expect(grid.TileBounds(index)==before && overlay==null,"scroll preserved after preview");
            Status("");ClearSearch();Filter(true);
            Console.WriteLine("PASS single download preserves search, order and scroll position");
        }
        private void CheckCachedPreviews(TestFeed feed)
        {
            // Open a local preview while the disk cache is still pending.
            SelectPage(0);
            shared=new Listing[0];
            Scan(null);
            var local=grid.Items.Single(c=>c.Id=="test-01");
            SelectItem(local);
            Thumbnail(local);
            WaitFor(()=>!rendering && overlay!=null && overlay.Image!=null);
            var localImage=Thumbnail(local);
            var localPreview=overlay.Image;
            Expect(localImage!=null && local.Remote==null,"local preview before cached catalog");
            feed.Offline=true;
            RefreshPublic();
            WaitFor(()=>publicRefresh==null);
            Expect(publicFailed && shared.Length==32 && grid.Items.Count==32,"read previous public catalog offline");
            Expect(note.Text.Length==0 && sync.Text=="重试","offline cache should not push a footer over the last row");
            Expect(overlay!=null && grid.Current==local && local.Update && overlay.Image==localPreview &&
                Thumbnail(local)==localImage,"cache hit kept local card, thumbnail and open preview");
            overlay.Close();
            SelectPage(PublicPage);
            var cards=new[]{"test-00","test-01","test-02"}.Select(id=>grid.Items.Single(c=>c.Id==id)).ToArray();
            Expect(cards[0].BuiltIn && cards[1].Managed && cards[2].Local==null,"cached catalog merged with local packages");
            foreach(var card in cards)Thumbnail(card);
            WaitFor(()=>!rendering);
            var images=cards.Select(Thumbnail).ToArray();
            Expect(images.All(image=>image!=null),"cached previews available offline");

            feed.Offline=false;
            foreach(var selected in cards.Skip(1))
            {
                SelectItem(selected);
                WaitFor(()=>overlay!=null && overlay.Image!=null);
                var preview=overlay.Image;
                int before=feed.Requests.Count;
                RefreshPublic();
                WaitFor(()=>publicRefresh==null);
                Expect(!publicFailed && feed.Requests.Count==before+1 && feed.Requests.Last()=="catalog.json",
                    "background refresh completed");
                Expect(overlay!=null && grid.Current==selected && overlay.Image==preview && preview.Width>0,
                    "open preview preserved for "+selected.Id);
                for(int i=0;i<cards.Length;i++)
                    Expect(grid.Items.Contains(cards[i]) && Thumbnail(cards[i])==images[i] && images[i].Width>0,
                        "background refresh kept card and thumbnail for "+cards[i].Id);
                overlay.Close();
            }
            Reload();
            WaitFor(()=>publicRefresh==null);
            Expect(!publicFailed && sync.Enabled && downloadAll.Enabled,"recover from cached fallback");
            for(int i=0;i<cards.Length;i++)
            {
                var next=grid.Items.Single(c=>c.Id==cards[i].Id);
                Expect(Thumbnail(next)==images[i] && images[i].Width>0,"manual reload kept thumbnail for "+next.Id);
            }
            var original=shared;
            var old=all.Single(c=>c.Id=="test-02");
            var retained=all.Single(c=>c.Id=="test-01");
            var version=old.Remote;
            var changed=new Listing{id=version.id,menu=version.menu,capabilities=version.capabilities,
                name=version.name,version=version.version,size=version.size,keys=version.keys,
                sha256=version.sha256,preview=version.preview+"\n"};
            ApplyPublicCatalog(new[]{changed});
            Expect(grid.Items.Single()!=old && !thumbs.ContainsKey(old),"replace changed preview");
            Expect(all.Count==3 && all.Contains(retained) && retained.Remote==null && !retained.Update,
                "remove withdrawn remote listings, keep local files");
            ApplyPublicCatalog(original);
            Expect(grid.Items.Count==32 && retained.Update,"restore available updates");
            Console.WriteLine("PASS cached previews, background refresh with open preview, manual reload and catalog changes");
        }
        private void CheckRefresh(TestFeed feed)
        {
            Scan(null);
            search.Text="No search match";
            flags[1]=true;
            feed.Offline=true;
            SelectPage(PublicPage);
            Expect(grid.EmptyMessage=="正在读取公共素材…","wait for public catalog before showing empty results");
            WaitFor(()=>publicRefresh==null);
            Expect(publicFailed && sync.Enabled && !downloadAll.Enabled && grid.EmptyMessage!=null,"first launch offline");
            feed.Offline=false;
            Reload();
            WaitFor(()=>publicRefresh==null);
            Expect(grid.Items.Count==32 && shared.Length==32 && MissingPublic().Count()==30 && downloadAll.Enabled,"retry");
            Expect(all.Single(c=>c.Id=="test-00").BuiltIn && all.Single(c=>c.Id=="test-01").Update,"local priority");
            CheckSizing();
            search.Text="No search match";
            Reload();
            WaitFor(()=>publicRefresh==null);
            Expect(grid.Items.Count==32 && MissingPublic().Count()==30 && !publicFailed,"repeat refresh");
            Expect(feed.Requests.Count==3 && feed.Requests.All(n=>n=="catalog.json"),"no automatic ZIP download");

            CheckCachedPreviews(feed);
            Console.WriteLine("PASS public refresh, offline cache, retries, local priority, layout and no automatic ZIPs");
        }
        private void CheckBatch(TestFeed feed,Listing[] items)
        {
            string oldHash=store.InstalledHash("test-01");
            search.Text="test-08";
            Expect(grid.Items.Count==1 && MissingPublic().Count()==30,"batch includes filtered items");
            feed.Stall="test-03.zip";
            DownloadMissing(MissingPublic().ToArray());
            WaitFor(()=>feed.Waiting && note.Text.Contains("2/30"));
            Expect(!downloadAll.Enabled && !sync.Enabled && !connect.Enabled,"concurrent edits blocked");
            Expect(cancel.Enabled && cancel.Bounds==sync.Bounds && transfer.Percent>0 && transfer.Percent<100,
                "in-place cancel and partial batch progress");
            // PerformClick ignores a hidden form. Raise the same Click event without displaying it.
            typeof(Button).GetMethod("OnClick",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(cancel,new object[]{EventArgs.Empty});
            WaitFor(()=>!Busy);
            Expect(MissingPublic().Count()==29 && store.InstalledHash("test-02")==items[2].sha256 &&
                note.Text.Contains("取消"),"cancel keeps completed package");
            feed.Stall=null;
            CheckSingle(feed);
            feed.Corrupt="test-05.zip";
            DownloadMissing(MissingPublic().ToArray());
            WaitFor(()=>!Busy);
            Expect(MissingPublic().Single().Id=="test-05" && note.Text.Contains("SHA-256"),"reject changed ZIP and continue");
            feed.Corrupt=null;
            DownloadMissing(MissingPublic().ToArray());
            WaitFor(()=>!Busy);
            Expect(!MissingPublic().Any() && !downloadAll.Enabled && all.Count(c=>c.Local!=null)==32,"finished");
            Expect(!feed.Requests.Contains("test-00.zip") && !feed.Requests.Contains("test-01.zip") &&
                store.InstalledHash("test-01")==oldHash,"preserved installed and built-in packages");
            foreach (var item in items.Skip(2))
            {
                int wanted=item.id=="test-03" || item.id=="test-05"?2:1;
                Expect(feed.Requests.Count(n=>n==item.id+".zip")==wanted,"retry count for "+item.id);
            }
            Expect(!feed.UnexpectedRequest && Directory.GetFiles(data,"*.zip").Length==0,"anonymous transfer and cleanup");
            usingPrivate=true;
            personal=items.Take(1).ToArray();
            Scan(null);
            Expect(!ShowPublic && !downloadAll.Enabled && !MissingPublic().Any(),"private library isolation");
            Console.WriteLine("PASS progress, cancel, resume, SHA-256 rejection, retry only remaining items and cleanup");
        }
        private static void CheckOldCatalog(string folder, Listing sample, string builtins)
        {
            var json=new JavaScriptSerializer();
            var retired=new[]{"dp104-blue-bird","EVO75-ICE-CALKIS","qk100mk2-ancore-light"};
            var kept=new[]{"dp104-blue","evo75-ice","evo75-basalt","evo75-basalt-hx20-alpha","qk100mk2-pink","evo80-ancore-light"};
            var listings=retired.Concat(kept).Select(id=>{
                var entry=json.Deserialize<Listing>(json.Serialize(sample));
                entry.id=id;return entry;
            }).ToArray();
            var bytes=Encoding.UTF8.GetBytes(json.Serialize(new Catalog{formatVersion=1,items=listings}));
            Expect(Catalog.Parse(bytes).Select(p=>p.id).SequenceEqual(kept),"old catalog excludes retired IDs only");
            string oldFolder=Path.Combine(folder,"previous-version");
            foreach(string id in retired)
            {
                string directory=Path.Combine(oldFolder,id);
                Directory.CreateDirectory(directory);
                foreach(string file in Directory.GetFiles(Path.Combine(builtins,"test-00")))
                {
                    string dest=Path.Combine(directory,Path.GetFileName(file));
                    if(Path.GetFileName(file)=="keyboard.json")File.WriteAllText(dest,File.ReadAllText(file).Replace("test-00",id));
                    else File.Copy(file,dest);
                }
                Expect(KeyboardLibrary.ReadPackage(directory)!=null,"valid legacy package");
            }
            Expect(new KeyboardLibrary(builtins,oldFolder).Scan().Single().id=="test-00","exclude previously installed retired IDs");
            Console.WriteLine("PASS legacy listing and folder isolation, original sets and gray HX20 remain available");
        }
        internal static void CheckPublicGallery(string folder)
        {
            var feed=new TestFeed();
            var items=feed.Build(folder);
            string system=Path.Combine(folder,"builtin");
            var builtinStore=new PackageStore(null,system);
            builtinStore.Install(Path.Combine(folder,"test-00.zip"),"test-00",items[0].sha256,false,Artwork.Validate);
            CheckOldCatalog(folder,items[0],system);
            using (var http=new HttpClient(feed))
            using (var gallery=new Gallery(system,folder,new GitHubSource(Path.Combine(folder,"Gallery"),http)))
            {
                gallery.CheckOpening();
                gallery.store.Install(Path.Combine(folder,"test-01.zip"),"test-01",null,false,Artwork.Validate);
                gallery.CheckRefresh(feed);
                gallery.CheckBatch(feed,items);
                WaitFor(()=>!gallery.rendering);
                gallery.ClearImages();
            }
        }
    }
}
