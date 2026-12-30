using System;
using System.Collections.Generic;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Reflection;

[assembly: AssemblyTitle("KeycapPet 素材库")]
[assembly: AssemblyVersion("1.16.3.0")]

namespace Nut65Desk
{
    internal static class GalleryProgram
    {
        [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();
        [STAThread] private static void Main()
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool first;
            using (var mutex=new Mutex(true,@"Local\KeycapPet.Gallery.1",out first))
            {
                if (!first) { GalleryLink.Activate(); return; }
                try
                {
                    string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KeycapPet");
                    string built=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","keyboards");
                    using (var form=new Gallery(built,root)) Application.Run(form);
                }
                catch (Exception) { MessageBox.Show("无法启动素材库，请确认本地应用目录可读写，或重新安装。","KeycapPet"); }
            }
        }
    }

    internal sealed partial class Gallery : Form
    {
        private readonly string builtin, user, data, prefs, likes;
        private readonly PackageStore store;
        private readonly GitHubSource github;
        private readonly float scale;
        private readonly Panel rail=new Panel(),detail=new Panel{AutoScroll=true};
        private readonly CardGrid grid=new CardGrid();
        private readonly Label brand=PaintKit.Label("KeycapPet",PaintKit.Title), heading=PaintKit.Label("全部素材",PaintKit.Title),
            counts=PaintKit.Label("",PaintKit.Small), note=PaintKit.Label("",PaintKit.Small),
            publicSummary=PaintKit.Label("",PaintKit.Normal),
            sourceInfo=PaintKit.Label("",PaintKit.Small), modelTitle=PaintKit.Label("按型号浏览",PaintKit.Small),
            modelName=PaintKit.Label("",PaintKit.Title), caption=PaintKit.Label(""),
            detailTitle=PaintKit.Label("素材预览",PaintKit.Strong), specs=PaintKit.Label("",PaintKit.Small);
        private readonly TextBox search=new TextBox();
        private readonly PictureBox hero=new PictureBox{SizeMode=PictureBoxSizeMode.Zoom,Cursor=Cursors.Hand};
        private readonly Panel models=new Panel {AutoScroll=true};
        private readonly List<Button> tabs=new List<Button>(),filters=new List<Button>(),angles=new List<Button>();
        private readonly Button import,connect,sync,downloadAll,primary,secondary,remove,star,reset,sort,cancel;
        private readonly HashSet<string> favorites=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private List<Card> all=new List<Card>();
        private Listing[] shared=new Listing[0], personal=new Listing[0];
        private bool usingPrivate;
        private Listing[] remote {
            get { return usingPrivate ? personal : shared; }
            set { if (usingPrivate) personal=value; else shared=value; }
        }
        private string SourceName { get { return usingPrivate ? "私库" : "公共素材"; } }
        private bool ShowPublic { get { return !usingPrivate && (active==0 || active==PublicPage); } }
        private int active;
        private string board="",view="left";
        private int ordering;
        private static readonly string[] sorts={"推荐","按型号","按键数"};
        private static readonly string[] showcase={"mint68"};
        private readonly bool[] flags=new bool[3];
        private const int PublicPage=3, PrivatePage=4;
        private static readonly string[] pages={"全部素材","已安装","我的收藏","公共素材","我的私库"};
        private static readonly string[] views={"left","typing","top","front","rear","2d"};
        private static readonly string[] labels={"左前斜","打字","俯视","前斜","后斜","2D"};
        private int D(double x) { return (int)Math.Round(x*scale); }
        private bool IsFavorite(Card p) {return favorites.Contains(p.Id);}
        private static void Add(Control parent,params Control[] children) {parent.Controls.AddRange(children);}
        internal Gallery(string included, string root) : this(included,root,null) { }
        private Gallery(string included, string root, GitHubSource source)
        {
            builtin=included; user=Path.Combine(root,"Keyboards"); data=Path.Combine(root,"Gallery");
            prefs=Path.Combine(root,"settings.json"); likes=Path.Combine(data,"favorites.txt");
            Directory.CreateDirectory(data);
            store=new PackageStore(builtin,user);
            github=source??new GitHubSource(data);
            usingPrivate=github.Connected;
            if (File.Exists(likes)) foreach (var s in File.ReadAllLines(likes)) favorites.Add(s);
            AutoScaleMode=AutoScaleMode.None;
            using(var g=CreateGraphics()) scale=g.DpiX/96f;
            Font=PaintKit.Normal; ForeColor=PaintKit.Ink; BackColor=PaintKit.Page;
            Text="KeycapPet  ·  素材库"; Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            StartPosition=FormStartPosition.CenterScreen;
            var screen=Screen.FromPoint(Cursor.Position).WorkingArea;
            MinimumSize=new Size(Math.Min(screen.Width,D(955)),Math.Min(screen.Height,D(590)));
            ClientSize=new Size(Math.Min(D(1350),screen.Width-D(48)),Math.Min(D(850),screen.Height-D(80)));
            rail.BackColor=detail.BackColor=PaintKit.Rail;
            brand.ForeColor=PaintKit.Mint;
            note.ForeColor=counts.ForeColor=modelTitle.ForeColor=sourceInfo.ForeColor=caption.ForeColor=specs.ForeColor=PaintKit.Dim;
            import=PaintKit.Button("导入 ZIP",delegate { Import(); });
            connect=PaintKit.Button("连接我的私库",delegate { Connection(); });
            sync=PaintKit.Button("刷新",delegate { Reload(); });
            downloadAll=PaintKit.Button("下载全部",delegate { DownloadAll(); });
            downloadAll.Font=PaintKit.Strong;
            cancel=PaintKit.Button("取消",delegate {
                if (operation==null) return;
                cancel.Enabled=false; operation.Cancel(); Status("正在取消…");
            });
            reset=PaintKit.Button("重置",delegate { ResetFilters(); });
            sort=PaintKit.Button(sorts[0],delegate {ordering=(ordering+1)%sorts.Length;sort.Text=sorts[ordering]; Filter(true);});
            primary=PaintKit.Button("应用到桌面",delegate {Primary();});
            primary.ForeColor=PaintKit.Page; primary.BackColor=PaintKit.Mint; primary.Font=PaintKit.Strong;
            secondary=PaintKit.Button("下载更新",delegate {Download(grid.Current);});
            remove=PaintKit.Button("移除",delegate {Uninstall();});
            star=PaintKit.Button("收藏",delegate {if (grid.Current!=null) Toggle(grid.Current);});
            hero.BackColor=PaintKit.Hex(0x282f38);
            hero.Click+=delegate { Zoom(); };
            search.BorderStyle=BorderStyle.FixedSingle; search.Font=PaintKit.Strong;
            search.BackColor=PaintKit.Tile; search.ForeColor=PaintKit.Ink; search.AccessibleName="搜索型号、配色或键帽";
            search.TextChanged+=delegate {Filter(true);};
            grid.ScaleFactor=scale;
            grid.ImageFor=Thumbnail; grid.SelectCard=SelectItem; grid.ToggleFavorite=Toggle; grid.Favorite=IsFavorite;
            Add(this,rail,detail,grid,search,heading,counts,sort,reset,sync,import,note,cancel,publicSummary,downloadAll);
            Add(rail,brand,modelTitle,models,sourceInfo,connect);
            Add(detail,detailTitle,star,hero,modelName,caption,specs,primary,secondary,remove);
            for (int i=0;i<pages.Length;i++)
            {
                int j=i;
                var b=PaintKit.Button(pages[i],delegate { SelectPage(j); });
                tabs.Add(b);rail.Controls.Add(b);
            }
            foreach (string tag in new[]{"2D","猫爪","RGB"})
            {
                int i=filters.Count;
                var b=PaintKit.Button(tag,delegate {flags[i]=!flags[i];Filter(true);});
                filters.Add(b);Controls.Add(b);
            }
            for (int i=0;i<views.Length;i++)
            {
                int j=i;
                var b=PaintKit.Button(labels[i],delegate {view=views[j];Details();});
                b.Font=PaintKit.Small; angles.Add(b);detail.Controls.Add(b);
            }
            Resize+=delegate {Arrange();};
            KeyPreview=true;
            KeyDown+=delegate(object sender, KeyEventArgs e) {
                if (e.Control && e.KeyCode==Keys.F) {search.Focus(); search.SelectAll();e.SuppressKeyPress=true;}
                if (e.KeyCode==Keys.Escape && !Busy) ResetFilters();
            };
            Shown+=delegate {
                GalleryLink.Mark(Handle,true,true);
                SendMessage(search.Handle,0x1501,IntPtr.Zero,"搜索键盘、配色或键帽…");
                Scan(null);
                Status("选择「公共素材」可免登录下载。按 Ctrl + F 搜索。");
                if (!usingPrivate && (all.Count==0 || all.Any(c=>c.BuiltIn && c.Id=="mint68"))) RefreshPublic();
            };
            Activated+=delegate { if (all.Count>0 && !Busy) { ReadCurrent(); grid.Invalidate(); UpdateActions(); } };
            FormClosing+=delegate(object sender,FormClosingEventArgs e) {
                if (Busy && e.CloseReason==CloseReason.UserClosing)
                { e.Cancel=true; closeWhenReady=true; operation.Cancel(); Status("正在安全结束操作…"); }
            };
            FormClosed+=delegate {StopPublicRefresh();GalleryLink.Mark(Handle,true,false); ClearImages();};
            Arrange();
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr w,string text);

        private void Arrange()
        {
            int w=ClientSize.Width, h=ClientSize.Height;
            int a=D(182),b=Math.Max(D(302),Math.Min(D(418),(int)(w*.276)));
            b=Math.Max(D(235),Math.Min(b,w-a-D(396)));
            int x=a+D(18),m=w-x-b-D(12);
            rail.SetBounds(0,0,a,h);detail.SetBounds(w-b,0,b,h);
            brand.SetBounds(D(18),D(14),a-D(25),D(42));
            for(int i=0;i<tabs.Count;i++) tabs[i].SetBounds(D(10),D(72+40*i),a-D(20),D(35));
            modelTitle.SetBounds(D(17),D(281),a-D(24),D(24));
            models.SetBounds(D(10),D(312),a-D(14),Math.Max(1,h-D(418)));
            sourceInfo.SetBounds(D(13),h-D(95),a-D(26),D(42));
            connect.SetBounds(D(10),h-D(49),a-D(20),D(36));
            int refreshWidth=D(ShowPublic?116:64), offset=D(ShowPublic?46:0);
            heading.SetBounds(x,D(12),m-D(126)-refreshWidth,D(40));
            sync.SetBounds(x+m-D(14)-refreshWidth,D(16),refreshWidth,D(33));
            import.SetBounds(sync.Left-D(102),D(16),D(94),D(33));
            publicSummary.Visible=downloadAll.Visible=ShowPublic;
            publicSummary.SetBounds(x,D(61),m-D(182),D(35));
            downloadAll.SetBounds(x+m-D(172),D(61),D(158),D(35));
            search.SetBounds(x,D(65)+offset,m-D(14),D(30));
            for (int i=0;i<filters.Count;i++) filters[i].SetBounds(x+D(i*66),D(106)+offset,D(60),D(31));
            sort.SetBounds(x+m-D(157),D(106)+offset,D(78),D(31));reset.SetBounds(x+m-D(73),D(106)+offset,D(59),D(31));
            grid.SetBounds(x,D(154)+offset,m,h-D(194)-offset);
            counts.SetBounds(x,h-D(37),D(66),D(31));
            note.SetBounds(x+D(65),h-D(37),m-D(Busy?149:80),D(31));
            cancel.SetBounds(x+m-D(78),h-D(36),D(64),D(30));cancel.Visible=Busy;
            ArrangeDetail();
        }

        private void ArrangeDetail()
        {
            detail.AutoScrollPosition=Point.Empty;
            int l=D(16),w=detail.Width-l*2-SystemInformation.VerticalScrollBarWidth;
            int y=D(63),heroH=Math.Max(D(133),Math.Min((int)(w*.64),ClientSize.Height-D(465)));
            detailTitle.SetBounds(l,D(14),w-D(92),D(36)); star.SetBounds(l+w-D(84),D(15),D(84),D(32));
            hero.SetBounds(l,y,w,heroH);y+=heroH+D(9);
            var p=grid.Current;
            var visible=Enumerable.Range(0,6).Where(i=>p!=null && p.Local!=null && (i==5?p.Flat:p.Views.Contains(views[i]))).ToArray();
            for(int i=0;i<angles.Count;i++)
            {
                int j=Array.IndexOf(visible,i);
                angles[i].Visible=j>=0;
                if (j>=0) angles[i].SetBounds(l+w*j/visible.Length,y,w*(j+1)/visible.Length-w*j/visible.Length-D(2),D(32));
            }
            if (visible.Length>0) y+=D(42);
            modelName.SetBounds(l,y,w,D(35)); caption.SetBounds(l,y+D(37),w,D(42));
            caption.TextAlign=ContentAlignment.TopLeft;
            specs.SetBounds(l,y+D(84),w,D(146)); specs.TextAlign=ContentAlignment.TopLeft;
            y+=D(241); primary.SetBounds(l,y,w,D(43));
            bool update=p!=null && p.Update;
            secondary.SetBounds(l,y+D(53),w-D(84),D(35));
            remove.SetBounds(update?l+w-D(76):l,y+D(53),update?D(76):w,D(35));
            detail.AutoScrollMinSize=new Size(0,y+D(p!=null && p.Managed?102:58));
        }

        private void ReadCurrent()
        {
            string id=File.Exists(prefs)?Preferences.Read(prefs).keyboard:"";
            if (all.Any(c=>c.Id=="mint68" && c.BuiltIn) && GalleryLink.Send("mint68","active")==1)
                id="mint68";
            grid.Applied=id;
        }
        private void Scan(string selected)
        {
            all=Card.Merge(builtin,user,store,remote);
            ReadCurrent();
            if (selected==null && grid.Current==null) selected=grid.Applied;
            grid.Current=all.FirstOrDefault(c=>String.Equals(c.Id,selected ?? (grid.Current==null?"":grid.Current.Id),StringComparison.OrdinalIgnoreCase));
            if (grid.Current==null) grid.Current=all.FirstOrDefault(c=>c.Id=="mint68");
            if (board!=""&&!all.Any(p=>p.Menu.model==board)) board="";
            ClearImages();
            while(models.Controls.Count>0) models.Controls[0].Dispose();
            foreach (string model in all.Select(p=>p.Menu.model).Distinct())
            {
                string name=model;
                var b=PaintKit.Button(name,delegate {board=board==name?"":name;Filter(true);});
                b.SetBounds(0,D(36*models.Controls.Count),D(147),D(32));b.Font=PaintKit.Small;
                b.TextAlign=ContentAlignment.MiddleLeft;b.Padding=new Padding(D(8),0,0,0);
                b.AutoEllipsis=true; models.Controls.Add(b);
            }
            Filter(true);
        }
        private void ResetFilters()
        {
            active=0;board="";ordering=0;sort.Text=sorts[0];Array.Clear(flags,0,flags.Length);search.Clear();Filter(true);
        }
        private bool InTab(Card p,int t)
        { return t==0 || (t==1?p.Local!=null:t==2?IsFavorite(p):p.Remote!=null); }
        private void Filter(bool resetScroll)
        {
            var words=search.Text.Trim().Split(new[]{' ','　'},StringSplitOptions.RemoveEmptyEntries);
            var items=all.Where(p=>InTab(p,active) && (board==""||p.Menu.model==board) &&
                (!flags[0] || p.Flat) && (!flags[1] || p.Paws.Length>0) &&
                (!flags[2] || p.Lights.Any(l=>l=="rainbow"||l=="ripple")) &&
                words.All(s=>p.Search.IndexOf(s,StringComparison.OrdinalIgnoreCase)>=0));
            if (ordering==2) items=items.OrderBy(p=>p.Keys);
            if (ordering==0) items=items.OrderBy(p=>{
                int i=Array.IndexOf(showcase,p.Id);
                return p.Update?-2:p.Local==null?-1:i>=0?i:showcase.Length;
            });
            grid.Items=items.ToList();
            if (!grid.Items.Contains(grid.Current)) grid.Current=grid.Items.FirstOrDefault();
            heading.Text=board==""?pages[active]:board;
            counts.Text=grid.Items.Count+" 套";
            for(int i=0;i<tabs.Count;i++)
            {
                PaintKit.On(tabs[i],i==active);
                int n=i==PublicPage ? shared.Length : i==PrivatePage ? personal.Length : all.Count(p=>InTab(p,i));
                tabs[i].Text=pages[i]+(i>=PublicPage && n==0 ? "" : "   "+n);
            }
            foreach(Button b in models.Controls) { PaintKit.On(b,b.Text==board); if (b.Text!=board) b.BackColor=PaintKit.Rail; }
            for(int i=0;i<flags.Length;i++) PaintKit.On(filters[i],flags[i]);
            if (downloadAll.Visible!=ShowPublic) Arrange();
            grid.Arrange(resetScroll);Details();
            if (!Busy) foreach(var card in grid.Items.Take(12)) Thumbnail(card);
        }
        private void Toggle(Card p)
        {
            if (!favorites.Remove(p.Id)) favorites.Add(p.Id);
            try {File.WriteAllLines(likes,favorites.OrderBy(x=>x));}
            catch(IOException) {Status("收藏未能保存到磁盘。");}
            catch(UnauthorizedAccessException) {Status("没有权限写入收藏。");}
            Filter(false);
        }
        private void SelectItem(Card p) {grid.Current=p;grid.Invalidate();Details();}
        private static string Angle(string id)
        { int i=Array.IndexOf(views,id); return i<0?id:labels[i]; }
        private void Details()
        {
            Card p=grid.Current;
            ArrangeDetail();UpdateActions();
            if (p==null)
            {
                modelName.Text=caption.Text="";specs.Text="选择一套素材查看详情。";
                ShowHero(null); return;
            }
            if (p.Local==null || !(view=="2d"?p.Flat:p.Views.Contains(view))) view=p.DefaultView;
            for (int i=0;i<angles.Count;i++) PaintKit.On(angles[i],view==views[i]);
            star.Text=IsFavorite(p)?"已收藏":"收藏"; PaintKit.On(star,IsFavorite(p));
            modelName.Text=p.Menu.model;caption.Text=p.Description;
            string light=String.Join(" · ",p.Lights.Where(l=>l!="off").Select(l=>l=="red"?"红光":l=="ripple"?"涟漪":"幻彩"));
            string effects=String.Join(" · ",p.EffectsList.Select(v=>Effects.Names[Array.IndexOf(Effects.Ids,v)]));
            specs.Text=p.Keys+" 键    "+(p.Flat?"2D    ":"")+(p.Views.Length>0?"3D · "+p.Views.Length+" 个视角":"")+
                "\n\n猫爪    "+(p.Paws.Length>0?String.Join(" · ",p.Paws.Select(Angle)):"无")+
                "\n灯光    "+(light==""?"无":light)+"\n按压    "+effects+"\n\n"+
                (p.Remote==null?p.Info+"素材":p.Local==null?SourceName+"  v"+p.Remote.version+"  ·  安装后可切换视角":
                 p.Managed?(p.Update?SourceName+"有不同版本  v"+p.Remote.version:"与"+SourceName+"版本一致"):p.Info+"优先，保留同编号素材");
            LoadHero(p,view);
        }
    }
}
