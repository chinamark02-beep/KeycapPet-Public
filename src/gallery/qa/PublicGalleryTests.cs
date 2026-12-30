using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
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
                        menu=new KeyboardMenuPath{model=id,color="White",keycaps="Test"} };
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
        private void CheckSizing()
        {
            foreach (var width in new[]{955,1000,1350})
            {
                ClientSize=new Size(D(width),D(590));
                Arrange();
                foreach (var b in new[]{downloadAll,sync,import})
                {
                    Size needed=TextRenderer.MeasureText(b.Text,b.Font);
                    Expect(b.Width>=needed.Width && b.Height>=needed.Height,"clipped text on "+b.Text);
                }
                Expect(publicSummary.Right<downloadAll.Left && heading.Right<import.Left && import.Right<sync.Left &&
                    downloadAll.Bottom<search.Top && filters.Last().Right<sort.Left,"controls overlap");
            }
        }
        private void CheckRefresh(TestFeed feed)
        {
            Scan(null);
            search.Text="No search match";
            flags[1]=true;
            feed.Offline=true;
            SelectPage(PublicPage);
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

            // Simulate a restart without an in-memory listing and without network access.
            shared=new Listing[0];
            feed.Offline=true;
            Reload();
            WaitFor(()=>publicRefresh==null);
            Expect(publicFailed && shared.Length==32 && grid.Items.Count==32,"read previous public catalog offline");
            feed.Offline=false;
            Reload();
            WaitFor(()=>publicRefresh==null);
            Expect(!publicFailed && sync.Enabled && downloadAll.Enabled,"recover from cached fallback");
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
            operation.Cancel();
            WaitFor(()=>!Busy);
            Expect(MissingPublic().Count()==29 && store.InstalledHash("test-02")==items[2].sha256 &&
                note.Text.Contains("取消"),"cancel keeps completed package");
            feed.Stall=null;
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
        internal static void CheckPublicGallery(string folder)
        {
            var feed=new TestFeed();
            var items=feed.Build(folder);
            string system=Path.Combine(folder,"builtin");
            var builtinStore=new PackageStore(null,system);
            builtinStore.Install(Path.Combine(folder,"test-00.zip"),"test-00",items[0].sha256,false,Artwork.Validate);
            using (var http=new HttpClient(feed))
            using (var gallery=new Gallery(system,folder,new GitHubSource(Path.Combine(folder,"Gallery"),http)))
            {
                gallery.store.Install(Path.Combine(folder,"test-01.zip"),"test-01",null,false,Artwork.Validate);
                gallery.CheckRefresh(feed);
                gallery.CheckBatch(feed,items);
                WaitFor(()=>!gallery.rendering);
                gallery.ClearImages();
            }
        }
    }
}
