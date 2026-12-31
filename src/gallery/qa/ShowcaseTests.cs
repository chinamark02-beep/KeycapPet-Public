using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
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
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage message,CancellationToken token)
        {
            string uri=message.RequestUri.AbsoluteUri;
            if(message.Headers.Authorization!=null||message.Method!=HttpMethod.Get)unexpected=true;
            byte[] data=null;
            if(uri==GitHubSource.PublicRoot+MaterialCatalog.FileName){requests++;data=feed;}
            else if(uri==GitHubSource.PublicRoot+"catalog.json")data=combos;
            else unexpected=true;
            return Task.FromResult(data==null?new HttpResponseMessage(HttpStatusCode.NotFound):
                new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(data)});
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
            var shown=Controls.Cast<Control>().Where(c=>c.Visible&&c.Top<HeaderHeight&&c!=detail).ToList();
            Check(shown.Contains(createButton),"missing add");
            foreach(var c in shown)
            {
                Check(c.Left>=0&&c.Right<=ClientSize.Width,"header offscreen "+c.Text);
                foreach(var other in shown)
                    if(c!=other)Check(!c.Bounds.IntersectsWith(other.Bounds),"header collision "+c.Text+" / "+other.Text);
            }
        }
        internal void CheckShowcase(string root,string shots,ShowcaseTests fake)
        {
            PumpUntil(()=>publicRefresh==null&&grid.Items.Count>0);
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
                PumpUntil(()=>true);
                CheckHeader();
                ShowcaseTests.Shot(this,shots,"pairs-"+width);
                search.Text="Snow";
                materialsPage.PerformClick();
                PumpUntil(()=>materialLoad==null);
                CheckHeader();
                Check(onMaterials&&!inspecting&&assets.Visible&&!grid.Visible&&!filterButton.Visible&&
                    !detail.Visible&&assets.Items.Count==catalog.Length&&fake.requests==0,"offline read-only view");
                ShowcaseTests.Shot(this,shots,"materials-"+width);
                categories[1].PerformClick();
                Check(assets.Items.Count==boards&&assets.Items.All(c=>c.Keyboard),"keyboard filter");
                categories[2].PerformClick();
                Check(assets.Items.Count==caps&&assets.Items.All(c=>!c.Keyboard),"keycap filter");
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
                Check(grid.Items.Count==initial,"pair list changed");
                SelectItem(grid.Items.First(p=>p.Id==activeId));
                Check(createButton.Visible&&Controls.GetChildIndex(createButton)<Controls.GetChildIndex(detail),"add obscured");
                Check(!detail.Controls.Cast<Control>().Any(c=>c.Visible&&c.Bounds.IntersectsWith(createButton.Bounds)),"detail overlap");
                PumpUntil(()=>hero.Image!=null);
                ShowcaseTests.Shot(this,shots,"detail-"+width);
                CloseDetails();
            }
            Console.WriteLine("PASS gallery {0}x: {1} cases / {2} sets, responsive navigation, search, details",scale,boards,caps);
            materialsPage.PerformClick();
            assets.Current=assets.Items.Last();assets.Reveal();
            string selected=assets.Current.id;
            fake.feed=source;
            refreshMaterials.PerformClick();PumpUntil(()=>materialLoad==null);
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
            PumpUntil(()=>materialLoad==null);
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
