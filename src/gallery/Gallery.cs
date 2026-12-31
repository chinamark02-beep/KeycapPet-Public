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
[assembly: AssemblyVersion("1.17.1.0")]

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
        private readonly Panel detail=new Panel();
        private readonly CardGrid grid=new CardGrid();
        private readonly Label note=PaintKit.Label("",PaintKit.Small),modelName=PaintKit.Label("",PaintKit.ModelBig),
            caption=PaintKit.Label("");
        private readonly TextBox search=new TextBox();
        private readonly SearchBox query;
        private readonly PreviewBox hero=new PreviewBox{Cursor=Cursors.Hand,AccessibleName="放大键盘预览"};
        private readonly PropertiesTable specs=new PropertiesTable();
        private readonly ToolTip tip=new ToolTip{InitialDelay=400,ReshowDelay=120,AutoPopDelay=7000};
        private readonly List<Button> tabs=new List<Button>(),filters=new List<Button>(),angles=new List<Button>();
        private readonly Button sync,primary,secondary,remove,star,reset,sort,cancel,models,colors,tiles,rows,
            emptyAction,more,filterButton,back,info;
        private readonly ContextMenuStrip menu=new ContextMenuStrip{ShowImageMargin=false,Font=PaintKit.Normal};
        private readonly ToolStripMenuItem downloadAll=new ToolStripMenuItem(),import=new ToolStripMenuItem("导入 ZIP…"),
            connect=new ToolStripMenuItem(),openPublic=new ToolStripMenuItem("公共素材"),openPrivate=new ToolStripMenuItem("我的私库");
        private bool inspecting,showFilters,showInfo;
        private readonly System.Windows.Forms.Timer noticeTimer=new System.Windows.Forms.Timer{Interval=6000};
        private string finish="";
        private bool modifying,arranging;
        private Card displayed;
        private string displayedView;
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
        private static readonly string[] sorts={"推荐排序","按型号","按键数"};
        private static readonly string[] showcase={"mint68","evo80-ancore-light","kick75","matrix-plato-s2-sunflower",
            "qk60he","evo75-basalt-hx20-alpha","matrix-plato-s2-sea","dp104-blue","qk100mk2-silver","nut65cu"};
        private readonly bool[] flags=new bool[3];
        private const int PublicPage=3, PrivatePage=4;
        private static readonly string[] pages={"全部","已安装","收藏","公共素材","我的私库"};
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
            AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;
            using(var g=CreateGraphics()) scale=g.DpiX/96f;
            Font=PaintKit.Normal; ForeColor=PaintKit.Ink; BackColor=PaintKit.Page;
            Text="KeycapPet  ·  素材库"; Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            // CreateGraphics above has already created the handle, so CenterScreen would leave Windows' cascade position.
            StartPosition=FormStartPosition.Manual;
            var screen=Screen.FromPoint(Cursor.Position).WorkingArea;
            MinimumSize=new Size(Math.Min(screen.Width,D(955)),Math.Min(screen.Height,D(590)));
            ClientSize=new Size(Math.Min(D(1240),screen.Width-D(48)),Math.Min(D(820),screen.Height-D(80)));
            Location=new Point(screen.Left+Math.Max(0,(screen.Width-Width)/2),
                screen.Top+Math.Max(0,(screen.Height-Height)/2));
            detail.BackColor=PaintKit.Rail;
            note.ForeColor=caption.ForeColor=PaintKit.Dim;
            sync=PaintKit.Button("刷新",delegate {Reload();},Glyph.Refresh);
            more=PaintKit.Button("",delegate {menu.Show(more,new Point(more.Width,more.Height+D(6)),ToolStripDropDownDirection.BelowLeft);},Glyph.More);
            Hint(more,"更多操作 · 下载全部、导入 ZIP、素材来源");
            filterButton=PaintKit.Button("筛选",delegate {showFilters=!showFilters;Arrange();},Glyph.Sliders);
            menu.Items.AddRange(new ToolStripItem[]{downloadAll,import,new ToolStripSeparator(),openPublic,openPrivate,connect});
            downloadAll.Click+=delegate {DownloadAll();};
            import.Click+=delegate {Import();};
            openPublic.Click+=delegate {SelectPage(active==PublicPage?0:PublicPage);};
            openPrivate.Click+=delegate {SelectPage(active==PrivatePage?0:PrivatePage);};
            connect.Click+=delegate {Connection();};
            back=PaintKit.Button("返回",delegate {CloseDetails();},Glyph.Back,Style.Quiet);
            info=PaintKit.Button("素材信息",delegate {showInfo=!showInfo;Arrange();},Glyph.None,Style.Quiet);
            ((GalleryButton)info).Chevron=true;
            cancel=PaintKit.Button("取消",delegate {
                if (operation==null) return;
                cancel.Enabled=false;operation.Cancel();Status("正在取消…");
            },Glyph.Close);
            reset=PaintKit.Button("重置",delegate {ClearSearch();Filter(true);},Glyph.None,Style.Quiet);
            sort=PaintKit.Button(sorts[0],delegate {ChooseOrder();},Glyph.Sort,Style.Quiet);
            models=PaintKit.Button("全部型号",delegate {ChooseModel();},Glyph.Keyboard,Style.Choice);
            colors=PaintKit.Button("全部配色",delegate {ChooseFinish();},Glyph.Palette,Style.Choice);
            ((GalleryButton)models).Chevron=((GalleryButton)sort).Chevron=((GalleryButton)colors).Chevron=true;
            tiles=PaintKit.Button("",delegate {SetCompact(false);},Glyph.Grid,Style.Segment);
            rows=PaintKit.Button("",delegate {SetCompact(true);},Glyph.List,Style.Segment);
            PaintKit.On(tiles,true);Hint(tiles,"网格视图");Hint(rows,"列表视图");
            primary=PaintKit.Button("应用到桌面",delegate {Primary();},Glyph.Desktop,Style.Action);
            primary.Font=PaintKit.Strong;
            secondary=PaintKit.Button("下载更新",delegate {Download(grid.Current);},Glyph.Refresh);
            remove=PaintKit.Button("移除",delegate {Uninstall();},Glyph.Trash,Style.Quiet);
            star=PaintKit.Button("",delegate {if(grid.Current!=null)Toggle(grid.Current);},Glyph.Heart,Style.Quiet);
            emptyAction=PaintKit.Button("浏览全部素材",delegate {
                if(CanRetry){Reload();return;}
                if(HasFilters){ClearSearch();Filter(true);}else ResetFilters();
            },Glyph.None,Style.Soft);
            hero.BackColor=PaintKit.Rail;
            hero.Click+=delegate {Zoom();};
            tip.SetToolTip(hero,"点击放大预览");
            search.AccessibleName="搜索型号、配色或键帽";
            query=new SearchBox(search,scale);
            search.TextChanged+=delegate {if(!modifying)Filter(true);};
            grid.ScaleFactor=scale;
            grid.ImageFor=Thumbnail;grid.SelectCard=SelectItem;grid.ToggleFavorite=Toggle;grid.Favorite=IsFavorite;
            grid.QuickAction=QuickAction;
            Add(this,grid,query,sort,reset,sync,note,cancel,models,colors,tiles,rows,more,filterButton);
            grid.Controls.Add(emptyAction);
            InitShowcase();
            Add(detail,back,star,hero,modelName,caption,specs,primary,secondary,remove,info);
            for(int i=0;i<3;i++)
            {
                int j=i;
                var b=PaintKit.Button(pages[i],delegate {SelectPage(j);},Glyph.None,Style.Tab);
                b.Font=PaintKit.Strong;
                tabs.Add(b);Controls.Add(b);
            }
            // The header and view selector sit on painted surfaces that differ from the form background.
            foreach(var button in tabs.Concat(new[]{sync,more,filterButton}))button.BackColor=PaintKit.Rail;
            tiles.BackColor=rows.BackColor=PaintKit.SegmentTrack;
            PaintKit.On(tabs[0],true);
            grid.EmptyMessage="正在读取素材…";
            emptyAction.Visible=false;
            var marks=new[]{Glyph.Layers,Glyph.Paw,Glyph.Sun};
            foreach(string tag in new[]{"2D","猫爪","灯光"})
            {
                int i=filters.Count;
                var b=PaintKit.Button(tag,delegate {flags[i]=!flags[i];Filter(true);},marks[i],Style.Choice);
                filters.Add(b);Controls.Add(b);
            }
            for(int i=0;i<views.Length;i++)
            {
                int j=i;
                var b=PaintKit.Button(labels[i],delegate {view=views[j];Details();},Glyph.None,Style.Choice);
                b.Font=PaintKit.Small;angles.Add(b);detail.Controls.Add(b);
            }
            Controls.Add(detail);detail.BringToFront();
            noticeTimer.Tick+=delegate {noticeTimer.Stop();if(!Busy)Status("");};
            Resize+=delegate {Arrange();};
            KeyPreview=true;
            KeyDown+=delegate(object sender,KeyEventArgs e) {
                if(!inspecting&&e.Control&&e.KeyCode==Keys.F)
                {
                    var editor=onMaterials?assetSearch:search;
                    editor.Focus();editor.SelectAll();e.SuppressKeyPress=true;
                }
                if(e.KeyCode==Keys.Escape&&!menu.Visible)
                {
                    if(onMaterials){if(assetSearch.TextLength>0)assetSearch.Clear();else if(assetCategory!=0)ChooseCategory(0);}
                    else if(inspecting)CloseDetails();
                    else if(HasFilters){ClearSearch();Filter(true);}
                    else if(showFilters){showFilters=false;Arrange();}
                    e.SuppressKeyPress=true;
                }
            };
            Shown+=delegate {
                GalleryLink.Mark(Handle,true,true);
                Scan(null);
                if(!usingPrivate&&(all.Count==0||all.Any(c=>c.BuiltIn&&c.Id=="mint68")))RefreshPublic();
                grid.Focus();
            };
            Activated+=delegate {if(all.Count>0&&!Busy){ReadCurrent();grid.Invalidate();UpdateActions();}};
            FormClosing+=delegate(object sender,FormClosingEventArgs e) {
                if(Busy && e.CloseReason==CloseReason.UserClosing)
                {e.Cancel=true;closeWhenReady=true;operation.Cancel();Status("正在安全结束操作…");}
            };
            FormClosed+=delegate {StopPublicRefresh();GalleryLink.Mark(Handle,true,false);ClearImages();};
            Disposed+=delegate {DisposeShowcase();tip.Dispose();menu.Dispose();noticeTimer.Dispose();};
            Arrange();
        }

        private void Hint(Button button,string title)
        {
            button.AccessibleName=title;
            tip.SetToolTip(button,title);
        }
        private void SetCompact(bool value)
        {
            grid.Compact=value;PaintKit.On(tiles,!value);PaintKit.On(rows,value);
            grid.Arrange(false);grid.Reveal();Invalidate();
        }
        private void Choices(Button anchor,string[] choices,int selected,Action<int> choose)
        {
            var popup=new ContextMenuStrip{Font=PaintKit.Normal,ShowImageMargin=false,ShowCheckMargin=true};
            for(int i=0;i<choices.Length;i++){
                int j=i;
                popup.Items.Add(new ToolStripMenuItem(MenuLabel(choices[i]),null,delegate {choose(j);}){Checked=i==selected});
            }
            popup.Closed+=delegate {if(IsHandleCreated)BeginInvoke((Action)delegate {popup.Dispose();});else popup.Dispose();};
            popup.Show(anchor,0,anchor.Height+D(4));
        }
        private static string MenuLabel(string s){return s.Replace("&","&&");}
        private void ChooseOrder()
        {
            Choices(sort,sorts,ordering,i=>{ordering=i;sort.Text=sorts[i];Filter(true);});
        }
        private void ChooseModel()
        {
            var options=new[]{"全部型号"}.Concat(all.Where(c=>InTab(c,active))
                .Select(c=>c.Menu.model).Distinct().OrderBy(c=>c)).ToArray();
            Choices(models,options,Math.Max(0,Array.IndexOf(options,board)),i=>{
                board=i==0?"":options[i];finish="";Filter(true);
            });
        }
        private void ChooseFinish()
        {
            var options=new[]{"全部配色"}.Concat(all.Where(c=>InTab(c,active)&&(board==""||board==c.Menu.model))
                .Select(c=>c.Menu.color).Distinct().OrderBy(c=>c)).ToArray();
            Choices(colors,options,Math.Max(0,Array.IndexOf(options,finish)),i=>{finish=i==0?"":options[i];Filter(true);});
        }

        private int HeaderHeight {get{return D(ClientSize.Height<D(680)?68:78);}}
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if(inspecting||scale==0)return;
            var g=e.Graphics;
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int h=HeaderHeight,x=D(ClientSize.Width<D(1100)?20:30),y=(h-D(34))/2;
            g.FillRectangle(Brushes.White,0,0,ClientSize.Width,h);
            using(var pen=new Pen(PaintKit.Edge))g.DrawLine(pen,0,h-1,ClientSize.Width,h-1);
            PaintKit.Box(g,new Rectangle(x,y+D(3),D(34),D(32)),D(10),PaintKit.Deep,Color.Transparent);
            PaintKit.Box(g,new Rectangle(x+D(1),y,D(32),D(31)),D(9),PaintKit.Accent,Color.Transparent);
            PaintKit.Icon(g,Glyph.Paw,x+D(6),y+D(4),D(22),Color.White,true);
            PaintKit.Box(g,Rectangle.Inflate(Rectangle.Union(pairPage.Bounds,materialsPage.Bounds),D(3),D(3)),
                D(10),PaintKit.SegmentTrack,Color.Transparent);
            if(showFilters&&!onMaterials)
                PaintKit.Box(g,Rectangle.Inflate(Rectangle.Union(tiles.Bounds,rows.Bounds),D(3),D(3)),
                    D(9),PaintKit.SegmentTrack,Color.Transparent);
        }
        private void Arrange()
        {
            if(arranging||IsDisposed||WindowState==FormWindowState.Minimized)return;
            arranging=true;SuspendLayout();
            try
            {
                int w=ClientSize.Width,h=ClientSize.Height;
                bool small=w<D(1100),low=h<D(680);
                int head=HeaderHeight,pad=D(small?20:30),btn=D(38),y=(head-btn)/2;
                int right=w-pad;
                bool status=!onMaterials&&(Busy||note.Text.Length>0);
                note.Visible=status;cancel.Visible=!onMaterials&&Busy;
                cancel.SetBounds(right-D(80),h-D(41),D(80),D(33));
                note.SetBounds(pad,h-D(42),w-2*pad-(Busy?D(92):0),D(35));
                int bottom=h-(status?D(48):0);
                bool pairing=!inspecting&&!onMaterials;
                foreach(Control c in new Control[]{sync,more,filterButton,query,grid})c.Visible=pairing;
                int left=ArrangePages(pad,head,right,y,btn,small);
                for(int i=0;i<tabs.Count;i++)
                {
                    var tab=tabs[i];
                    tab.Text=i==0&&active>=PublicPage?pages[active]:pages[i];
                    tab.Visible=pairing;
                    int size=D(i==0&&active>=PublicPage?99:i==1?82:64);
                    tab.SetBounds(left,0,size,head-D(1));left+=size+D(small?2:9);
                }
                more.SetBounds(createButton.Left-D(10)-btn,y,btn,btn);
                sync.SetBounds(more.Left-D(93),y,D(83),btn);
                int n=(board!=""?1:0)+(finish!=""?1:0)+flags.Count(b=>b);
                filterButton.Text=n>0?"筛选 "+n:"筛选";
                PaintKit.On(filterButton,showFilters||n>0);
                int filterWidth=D(n>0?96:83);
                filterButton.SetBounds(sync.Left-D(10)-filterWidth,y,filterWidth,btn);
                int searchWidth=Math.Max(D(60),Math.Min(D(335),filterButton.Left-left-D(small?20:29)));
                query.SetBounds(filterButton.Left-D(12)-searchWidth,y,searchWidth,btn);
                y=head+D(low?16:23);
                foreach(Control c in new Control[]{models,colors,sort,rows,tiles})c.Visible=showFilters&&pairing;
                foreach(var b in filters)b.Visible=showFilters&&pairing;
                reset.Visible=showFilters&&pairing&&HasFilters;
                if(showFilters&&pairing)
                {
                    rows.SetBounds(right-D(36),y+D(2),D(33),D(30));
                    tiles.SetBounds(rows.Left-D(35),rows.Top,D(33),D(30));
                    sort.SetBounds(tiles.Left-D(134),y-D(1),D(120),D(36));
                    int space=(sort.Left-pad-D(338))/2;
                    models.SetBounds(pad,y,Math.Min(space,Math.Max(D(132),PaintKit.Measure(models.Text,models.Font)+D(67))),D(35));
                    colors.SetBounds(models.Right+D(8),y,Math.Min(space,Math.Max(D(132),PaintKit.Measure(colors.Text,colors.Font)+D(67))),D(35));
                    left=colors.Right+D(8);
                    for(int i=0;i<filters.Count;i++)
                    {
                        filters[i].SetBounds(left,y,D(i==0?65:76),D(35));
                        left=filters[i].Right+D(8);
                    }
                    reset.SetBounds(left,y,D(53),D(35));
                    y=colors.Bottom+D(low?13:19);
                }
                grid.NoticeHeight=h-bottom;
                grid.SetBounds(pad,y,w-pad*2+D(12),Math.Max(D(80),bottom-y-D(13)));
                emptyAction.SetBounds((grid.Width-D(148))/2,Math.Max(D(28),grid.Height/2-D(82))+D(116),D(148),D(37));
                if(onMaterials)ArrangeShowcase(pad,head,bottom,btn,w,small);
                detail.Visible=inspecting;
                if(inspecting)ArrangeDetail(w,bottom,pad);
                Invalidate();
            }
            finally{ResumeLayout();arranging=false;}
        }
        private void ArrangeDetail(int w,int h,int pad)
        {
            var card=grid.Current;
            detail.SuspendLayout();
            detail.SetBounds(0,0,w,h);
            int right=w-pad,head=D(95),rowY=h-D(61);
            back.SetBounds(pad-D(6),D(26),D(76),D(40));
            int actionWidth=card.Local==null?D(213):D(153);
            primary.SetBounds(right-actionWidth-D(55),D(25),actionWidth,D(44));
            secondary.SetBounds(primary.Left-D(181),D(25),D(171),D(44));
            star.SetBounds((card.Update?secondary.Left:primary.Left)-D(56),D(25),D(43),D(44));
            int x=back.Right+D(18),width=star.Left-x-D(12);
            modelName.SetBounds(x,D(12),width,D(35));
            caption.SetBounds(x,D(47),width,D(42));
            caption.TextAlign=ContentAlignment.TopLeft;
            int infoRow=D(h<D(510)?22:26);
            int infoWidth=Math.Min(w-pad*2,D(545));
            int infoHeight=showInfo?specs.Measure(infoWidth,infoRow)+D(20):0;
            info.Text=showInfo?"收起信息":"素材信息";
            ((GalleryButton)info).Chevron=!showInfo;
            specs.Visible=showInfo;PaintKit.On(info,showInfo);
            if(showInfo){
                specs.SetBounds((w-infoWidth)/2,h-infoHeight,infoWidth,infoHeight);
                rowY-=infoHeight;
            }
            hero.SetBounds(pad,head,w-2*pad,Math.Max(D(50),rowY-D(19)-head));
            int left=pad;
            int n=Enumerable.Range(0,views.Length).Count(i=>CanView(card,i));
            for(int i=0;i<angles.Count;i++)
            {
                var b=angles[i];
                b.Visible=n>1&&CanView(card,i);
                if(n<=1||!CanView(card,i))continue;
                b.SetBounds(left,rowY,D(77),D(37));left=b.Right+D(7);
            }
            info.SetBounds(right-D(107),rowY,D(107),D(37));
            remove.SetBounds(info.Left-D(88),rowY,D(78),D(37));
            detail.ResumeLayout();
        }
        private static bool CanView(Card card,int i)
        {
            return card.Local!=null && (views[i]=="2d"?card.Flat:card.Views.Contains(views[i]));
        }

        private void ReadCurrent()
        {
            string id=File.Exists(prefs)?Preferences.Read(prefs).keyboard:"";
            if (all.Any(c=>c.Id=="mint68" && c.BuiltIn) && GalleryLink.Send("mint68","active")==1)
                id="mint68";
            grid.Applied=id;
        }
        private void Scan(string selected,bool preserve=false)
        {
            all=Card.Merge(builtin,user,store,remote);
            ReadCurrent();
            BindCards(selected,preserve);
        }
        private void ApplyPublicCatalog(Listing[] listings)
        {
            shared=listings;
            all=Card.WithListings(all,listings);
            BindCards(null,true);
        }
        private void BindCards(string selected,bool preserve)
        {
            string id=selected??(grid.Current==null?grid.Applied:grid.Current.Id);
            grid.Current=all.FirstOrDefault(c=>String.Equals(c.Id,id,StringComparison.OrdinalIgnoreCase));
            if(!all.Any(p=>p.Menu.model==board))board="";
            if(!all.Any(p=>p.Menu.color==finish))finish="";
            if(preserve)ReuseThumbnails();else ClearImages();
            Filter(!preserve);
        }
        private bool HasFilters
        {get{return board!=""||finish!=""||flags.Any(v=>v)||search.Text.Trim().Length>0;}}
        private void ClearSearch()
        {
            modifying=true;
            try{board=finish="";Array.Clear(flags,0,flags.Length);search.Clear();}
            finally{modifying=false;}
        }
        private void ResetFilters()
        {
            active=0;ordering=0;sort.Text=sorts[0];ClearSearch();Filter(true);
        }
        private bool InTab(Card p,int t)
        { return t==0 || (t==1?p.Local!=null:t==2?IsFavorite(p):p.Remote!=null); }
        private static int Rank(Card p)
        {
            int n=Array.IndexOf(showcase,p.Id);
            return n<0?showcase.Length:n;
        }
        // Give each model a first showing before presenting alternate colors and keycaps.
        private IEnumerable<Card> Recommended(IEnumerable<Card> items)
        {
            return items.GroupBy(p=>p.Menu.model)
                .SelectMany(g=>g.OrderByDescending(p=>p.Id==grid.Applied).ThenByDescending(p=>p.Local!=null)
                    .ThenBy(Rank).Select((card,index)=>new{card,index}))
                .OrderBy(p=>p.index).ThenByDescending(p=>p.card.Id==grid.Applied)
                .ThenByDescending(p=>p.card.Local!=null).ThenBy(p=>Rank(p.card)).Select(p=>p.card);
        }
        private void Filter(bool resetScroll)
        {
            var words=search.Text.Trim().Split(new[]{' ','　'},StringSplitOptions.RemoveEmptyEntries);
            var source=all.Where(p=>InTab(p,active)).ToList();
            var items=source.Where(p=>(board==""||p.Menu.model==board) && (finish==""||p.Menu.color==finish) &&
                (!flags[0]||p.Flat) && (!flags[1]||p.Paws.Length>0) && (!flags[2]||p.Lights.Any(l=>l!="off")) &&
                words.All(s=>p.Search.IndexOf(s,StringComparison.OrdinalIgnoreCase)>=0));
            if(ordering==2)items=items.OrderBy(p=>p.Keys);
            if(ordering==0)items=Recommended(items);
            if(!resetScroll && ordering==0)
            {
                // Keep the user's reading position even after a download changes the recommended order.
                var previous=grid.Items.Select((c,i)=>new{c.Id,i}).ToDictionary(c=>c.Id,c=>c.i,StringComparer.OrdinalIgnoreCase);
                items=items.OrderBy(c=>{int index;return previous.TryGetValue(c.Id,out index)?index:Int32.MaxValue;});
            }
            grid.Items=items.ToList();
            if(!grid.Items.Contains(grid.Current))
            {
                inspecting=false;
                grid.Current=grid.Items.FirstOrDefault();
            }
            for(int i=0;i<tabs.Count;i++)PaintKit.On(tabs[i],active==i||(i==0&&active>=PublicPage));
            models.Text=board==""?"全部型号":board;Hint(models,models.Text);PaintKit.On(models,board!="");
            colors.Text=finish==""?"全部配色":finish;
            Hint(colors,colors.Text);PaintKit.On(colors,finish!="");
            for(int i=0;i<flags.Length;i++)PaintKit.On(filters[i],flags[i]);
            grid.Arrange(resetScroll);Details();
            if(!Busy)foreach(var card in grid.Items.Take(12))Thumbnail(card);
        }
        private void Toggle(Card p)
        {
            if (!favorites.Remove(p.Id)) favorites.Add(p.Id);
            try {File.WriteAllLines(likes,favorites.OrderBy(x=>x));}
            catch(IOException) {Status("收藏未能保存到磁盘。");}
            catch(UnauthorizedAccessException) {Status("没有权限写入收藏。");}
            Filter(false);
        }
        private void SelectItem(Card p)
        {
            grid.Current=p;inspecting=true;showInfo=false;view=p.DefaultView;
            Details();back.Focus();
        }
        private void CloseDetails()
        {
            inspecting=false;showInfo=false;
            Details();grid.Focus();
        }
        private void QuickAction(Card p)
        {
            if(Busy)return;
            grid.Current=p;view=p.DefaultView;
            UpdateActions();Primary();
        }
        private static string Angle(string id)
        { int i=Array.IndexOf(views,id); return i<0?id:labels[i]; }
        private void Details()
        {
            Card p=grid.Current;
            UpdateActions();
            if(!inspecting||p==null)
            {
                inspecting=false;
                if(displayed!=null){displayed=null;ShowHero(null);}
                Arrange();return;
            }
            if(p.Local==null || !(view=="2d"?p.Flat:p.Views.Contains(view)))view=p.DefaultView;
            for(int i=0;i<angles.Count;i++)PaintKit.On(angles[i],view==views[i]);
            Hint(star,IsFavorite(p)?"取消收藏":"收藏搭配");PaintKit.On(star,IsFavorite(p));
            modelName.Text=p.Menu.model;caption.Text=p.Description;
            tip.SetToolTip(caption,caption.Text);tip.SetToolTip(modelName,modelName.Text);
            string light=String.Join(" · ",p.Lights.Where(l=>l!="off").Select(l=>l=="red"?"红光":l=="ripple"?"涟漪":"幻彩"));
            string effects=String.Join(" · ",p.EffectsList.Select(v=>Effects.Names[Array.IndexOf(Effects.Ids,v)]));
            string source=p.Remote==null?p.Info+"素材":p.Local==null||p.Managed?
                SourceName+(p.Update?"可更新至 ":"  ")+"v"+p.Remote.version:p.Info+"素材优先";
            string anglesText=String.Join(" · ",p.Views.Select(Angle).Concat(p.Flat?new[]{"2D"}:new string[0]));
            specs.Configure(p.Keys+" 键",anglesText,p.Paws.Length>0?String.Join(" · ",p.Paws.Select(Angle)):"无",
                light==""?"无":light,effects==""?"无":effects,source);
            Arrange();
            if(displayed!=p||displayedView!=view)
            {
                displayed=p;displayedView=view;LoadHero(p,view);
            }
        }
    }
}
