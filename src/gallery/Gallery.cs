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
[assembly: AssemblyVersion("1.19.0.0")]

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
        private readonly PreviewLibrary previews;
        private ZoomOverlay overlay;
        private readonly TransferBar transfer=new TransferBar();
        private readonly CardGrid grid=new CardGrid();
        private readonly Label note=PaintKit.Label("",PaintKit.Small);
        private readonly TextBox search=new TextBox();
        private readonly SearchBox query;
        private readonly ToolTip tip=new ToolTip{InitialDelay=400,ReshowDelay=120,AutoPopDelay=7000};
        private readonly List<Button> tabs=new List<Button>(),filters=new List<Button>();
        private readonly Button sync,reset,sort,cancel,models,colors,tiles,rows,
            emptyAction,more,filterButton;
        private readonly ContextMenuStrip menu=new ContextMenuStrip{ShowImageMargin=false,Font=PaintKit.Normal};
        private readonly ToolStripMenuItem downloadAll=new ToolStripMenuItem(),import=new ToolStripMenuItem("导入 ZIP…"),
            connect=new ToolStripMenuItem(),openPublic=new ToolStripMenuItem("公共素材"),openPrivate=new ToolStripMenuItem("我的私库");
        private bool showFilters;
        private readonly System.Windows.Forms.Timer noticeTimer=new System.Windows.Forms.Timer{Interval=6000};
        private string finish="";
        private bool modifying,arranging;
        private string viewCard;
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
            previews=new PreviewLibrary(builtin);
            github=source??new GitHubSource(data);
            usingPrivate=github.Connected;
            if (File.Exists(likes)) foreach (var s in File.ReadAllLines(likes)) favorites.Add(s);
            AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;
            using(var g=CreateGraphics()) scale=g.DpiX/96f;
            Font=PaintKit.Normal; ForeColor=PaintKit.Ink; BackColor=Color.White;
            Text="KeycapPet  ·  素材库"; Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            // CreateGraphics above has already created the handle, so CenterScreen would leave Windows' cascade position.
            StartPosition=FormStartPosition.Manual;
            var screen=Screen.FromPoint(Cursor.Position).WorkingArea;
            MinimumSize=new Size(Math.Min(screen.Width,D(955)),Math.Min(screen.Height,D(590)));
            ClientSize=new Size(Math.Min(D(1240),screen.Width-D(48)),Math.Min(D(820),screen.Height-D(80)));
            Location=new Point(screen.Left+Math.Max(0,(screen.Width-Width)/2),
                screen.Top+Math.Max(0,(screen.Height-Height)/2));
            note.ForeColor=PaintKit.Dim;
            sync=PaintKit.Button("刷新",delegate {Reload();},Glyph.Refresh,Style.Toolbar);
            more=PaintKit.Button("",delegate {menu.Show(more,new Point(more.Width,more.Height+D(6)),ToolStripDropDownDirection.BelowLeft);},Glyph.More,Style.Toolbar);
            Hint(more,"更多操作 · 下载全部、导入 ZIP、素材来源");
            filterButton=PaintKit.Button("筛选",delegate {showFilters=!showFilters;Arrange();},Glyph.Sliders,Style.Toolbar);
            Hint(filterButton,"筛选搭配");
            menu.Items.AddRange(new ToolStripItem[]{downloadAll,import,new ToolStripSeparator(),openPublic,openPrivate,connect});
            downloadAll.Click+=delegate {DownloadAll();};
            import.Click+=delegate {Import();};
            openPublic.Click+=delegate {SelectPage(active==PublicPage?0:PublicPage);};
            openPrivate.Click+=delegate {SelectPage(active==PrivatePage?0:PrivatePage);};
            connect.Click+=delegate {Connection();};
            cancel=PaintKit.Button("取消",delegate {
                if (operation==null) return;
                cancel.Enabled=false;operation.Cancel();Status("正在取消…");
            },Glyph.Close,Style.Toolbar);
            Hint(cancel,"取消操作");
            reset=PaintKit.Button("重置",delegate {ClearSearch();Filter(true);},Glyph.None,Style.Quiet);
            sort=PaintKit.Button(sorts[0],delegate {ChooseOrder();},Glyph.Sort,Style.Quiet);
            Hint(sort,"选择排序");
            models=PaintKit.Button("全部型号",delegate {ChooseModel();},Glyph.Keyboard,Style.Choice);
            colors=PaintKit.Button("全部配色",delegate {ChooseFinish();},Glyph.Palette,Style.Choice);
            ((GalleryButton)models).Chevron=((GalleryButton)sort).Chevron=((GalleryButton)colors).Chevron=true;
            tiles=PaintKit.Button("",delegate {SetCompact(false);},Glyph.Grid,Style.Segment);
            rows=PaintKit.Button("",delegate {SetCompact(true);},Glyph.List,Style.Segment);
            PaintKit.On(tiles,true);Hint(tiles,"网格视图");Hint(rows,"列表视图");
            emptyAction=PaintKit.Button("浏览全部素材",delegate {
                if(CanRetry){Reload();return;}
                if(HasFilters){ClearSearch();Filter(true);}else ResetFilters();
            },Glyph.None,Style.Soft);
            search.AccessibleName="搜索型号、配色或键帽";
            query=new SearchBox(search,scale){Borderless=true};
            search.TextChanged+=delegate {if(!modifying)Filter(true);};
            grid.ScaleFactor=scale;
            grid.ImageFor=Thumbnail;grid.SelectCard=SelectItem;grid.ToggleFavorite=Toggle;grid.Favorite=IsFavorite;
            grid.QuickAction=QuickAction;grid.Download=Download;grid.ShowMenu=OpenCardMenu;
            Add(this,transfer,grid,query,sort,reset,sync,note,cancel,models,colors,tiles,rows,more,filterButton);
            grid.Controls.Add(emptyAction);
            InitShowcase();
            for(int i=0;i<3;i++)
            {
                int j=i;
                var b=PaintKit.Button(pages[i],delegate {SelectPage(j);},Glyph.None,Style.Tab);
                b.Font=PaintKit.Strong;
                tabs.Add(b);Controls.Add(b);
            }
            // The header and view selector sit on painted surfaces that differ from the form background.
            foreach(var button in tabs.Concat(new[]{sync,more,filterButton,cancel}))button.BackColor=PaintKit.Rail;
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
            noticeTimer.Tick+=delegate {noticeTimer.Stop();if(!Busy)Status("");};
            Resize+=delegate {Arrange();};
            KeyPreview=true;
            KeyDown+=delegate(object sender,KeyEventArgs e) {
                if(overlay!=null)
                {
                    if(e.KeyCode==Keys.Escape){overlay.Close();e.SuppressKeyPress=true;}
                    return;
                }
                if(e.Control&&e.KeyCode==Keys.F)
                {
                    var editor=onMaterials?assetSearch:search;
                    editor.Focus();editor.SelectAll();e.SuppressKeyPress=true;
                }
                if(e.KeyCode==Keys.Escape&&!menu.Visible)
                {
                    if(onMaterials){if(assetSearch.TextLength>0)assetSearch.Clear();else if(assetCategory!=0)ChooseCategory(0);}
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

        // Windows may constrain the initial window below its preferred minimum at high DPI.
        private bool WrapHeader {get{return ClientSize.Width<D(onMaterials?770:895);}}
        private int SidePadding {get{return D(ClientSize.Width<D(520)?12:ClientSize.Width<D(1100)?20:30);}}
        private int NavigationHeight {get{return D(WrapHeader?56:ClientSize.Height<D(680)?68:78);}}
        private int TabTop {get{return WrapHeader?NavigationHeight:0;}}
        private int HeaderHeight {get{return WrapHeader?NavigationHeight+D(46):NavigationHeight;}}
        private void ArrangeSearch(SearchBox box,int left,int neighbor,int spacing,int btn)
        {
            int right=WrapHeader?ClientSize.Width-SidePadding:neighbor-D(12);
            int size=Math.Max(1,Math.Min(D(335),right-left-D(WrapHeader?8:spacing)));
            int y=WrapHeader?HeaderHeight-D(45):(NavigationHeight-btn)/2;
            box.SetBounds(right-size,y,size,btn);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if(scale==0)return;
            var g=e.Graphics;
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int h=HeaderHeight,x=SidePadding,y=(NavigationHeight-D(34))/2;
            g.FillRectangle(Brushes.White,0,0,ClientSize.Width,h);
            if(onMaterials)using(var pen=new Pen(PaintKit.Edge))g.DrawLine(pen,0,h-1,ClientSize.Width,h-1);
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
                bool small=w<D(1100),low=h<D(680),icons=w<D(520);
                int head=HeaderHeight,pad=SidePadding,btn=D(38),y=(NavigationHeight-btn)/2;
                int right=w-pad;
                bool status=!onMaterials&&!Busy&&note.Text.Length>0;
                note.Visible=status;
                note.SetBounds(pad,h-D(42),w-2*pad,D(35));
                int bottom=h-(status?D(48):0);
                bool pairing=!onMaterials;
                BackColor=pairing?Color.White:PaintKit.Page;
                foreach(Control c in new Control[]{more,filterButton,query,grid})c.Visible=pairing;
                sync.Visible=pairing&&!Busy;
                cancel.Visible=Busy;
                int left=ArrangePages(pad,head,right,y,btn,small);
                if(WrapHeader)left=pad;
                for(int i=0;i<tabs.Count;i++)
                {
                    var tab=tabs[i];
                    tab.Text=i==0&&active>=PublicPage?pages[active]:pages[i];
                    tab.Visible=pairing;
                    int size=D(i==0&&active>=PublicPage?99:i==1?82:64);
                    tab.SetBounds(left,TabTop,size,head-TabTop-D(1));left+=size+D(small?2:9);
                }
                more.SetBounds(createButton.Left-D(10)-btn,y,btn,btn);
                int syncWidth=icons?btn:D(83);
                sync.SetBounds(more.Left-D(10)-syncWidth,y,syncWidth,btn);
                cancel.Bounds=sync.Bounds;
                int n=(board!=""?1:0)+(finish!=""?1:0)+flags.Count(b=>b);
                filterButton.Text=n>0?"筛选 "+n:"筛选";
                PaintKit.On(filterButton,showFilters||n>0);
                int filterWidth=icons?btn:D(n>0?96:83);
                filterButton.SetBounds(sync.Left-D(10)-filterWidth,y,filterWidth,btn);
                if(pairing)ArrangeSearch(query,left,filterButton.Left,small?8:17,btn);
                y=head+D(WrapHeader?10:low?16:23);
                foreach(Control c in new Control[]{models,colors,sort,rows,tiles})c.Visible=showFilters&&pairing;
                foreach(var b in filters)b.Visible=showFilters&&pairing;
                reset.Visible=showFilters&&pairing&&HasFilters;
                if(showFilters&&pairing)
                {
                    rows.SetBounds(right-D(36),y+D(2),D(33),D(30));
                    tiles.SetBounds(rows.Left-D(35),rows.Top,D(33),D(30));
                    bool wrapFilters=w<D(835);
                    int sortWidth=D(icons?36:120);
                    sort.SetBounds(tiles.Left-D(14)-sortWidth,y-D(1),sortWidth,D(36));
                    int space=(sort.Left-pad-D(wrapFilters?22:338))/2;
                    models.SetBounds(pad,y,Math.Min(space,Math.Max(D(132),PaintKit.Measure(models.Text,models.Font)+D(67))),D(35));
                    colors.SetBounds(models.Right+D(8),y,Math.Min(space,Math.Max(D(132),PaintKit.Measure(colors.Text,colors.Font)+D(67))),D(35));
                    left=colors.Right+D(8);
                    if(wrapFilters){left=pad;y=colors.Bottom+D(8);}
                    for(int i=0;i<filters.Count;i++)
                    {
                        filters[i].SetBounds(left,y,D(i==0?65:76),D(35));
                        left=filters[i].Right+D(8);
                    }
                    reset.SetBounds(left,y,D(53),D(35));
                    y=reset.Bottom+D(WrapHeader?10:low?13:19);
                }
                if(!showFilters&&!WrapHeader)y+=D(9);
                grid.NoticeHeight=h-bottom;
                grid.SetBounds(pad,y,w-pad*2+D(12),Math.Max(D(80),bottom-y-D(13)));
                emptyAction.SetBounds((grid.Width-D(148))/2,grid.EmptyTextTop+D(42),D(148),D(37));
                if(onMaterials)ArrangeShowcase(pad,head,bottom,btn,w,small);
                transfer.SetBounds(0,head-D(4),w,D(4));
                RefreshProgress();
                if(overlay!=null)overlay.BringToFront();
                Invalidate();
            }
            finally{ResumeLayout();arranging=false;}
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
                grid.Current=grid.Items.FirstOrDefault();
            }
            for(int i=0;i<tabs.Count;i++)PaintKit.On(tabs[i],active==i||(i==0&&active>=PublicPage));
            models.Text=board==""?"全部型号":board;Hint(models,models.Text);PaintKit.On(models,board!="");
            colors.Text=finish==""?"全部配色":finish;
            Hint(colors,colors.Text);PaintKit.On(colors,finish!="");
            for(int i=0;i<flags.Length;i++)PaintKit.On(filters[i],flags[i]);
            grid.Arrange(resetScroll);UpdateActions();Arrange();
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
            if(overlay!=null)return;
            grid.Current=p;
            var options=Enumerable.Range(0,views.Length).Where(i=>CanView(p,i)).Select(i=>views[i]).ToArray();
            if(viewCard!=p.Id||!options.Contains(view))view=p.DefaultView;
            viewCard=p.Id;
            var names=options.Select(Angle).ToArray();
            OpenPreview(names,Math.Max(0,Array.IndexOf(options,view)),i=>{
                if(options.Length>0)view=options[i];
                string angle=view;
                LoadPreview(()=>previews.CardImage(p,angle,1680));
            });
        }
        private void QuickAction(Card p)
        {
            if(Busy||overlay!=null)return;
            grid.Current=p;
            if(viewCard!=p.Id||!(view=="2d"?p.Flat:p.Views.Contains(view)))view=p.DefaultView;
            viewCard=p.Id;
            Primary();
        }
        private static string Angle(string id)
        { int i=Array.IndexOf(views,id); return i<0?id:labels[i]; }
        private void OpenCardMenu(Card p,Point pt)
        {
            var popup=CardMenu(p);
            popup.Closed+=delegate {if(IsHandleCreated)BeginInvoke((Action)delegate {popup.Dispose();});else popup.Dispose();};
            popup.Show(grid,pt);
        }
        private ContextMenuStrip CardMenu(Card p)
        {
            var popup=new ContextMenuStrip{Font=PaintKit.Normal,ShowImageMargin=false};
            popup.Items.Add("放大预览",null,delegate {SelectItem(p);});
            popup.Items.Add(p.Local==null?"下载  "+p.Size:"应用到桌面",null,delegate {QuickAction(p);}).Enabled=!Busy;
            popup.Items.Add(IsFavorite(p)?"取消收藏":"收藏",null,delegate {Toggle(p);});
            var info=new ToolStripMenuItem("搭配信息");
            popup.Items.Add(info);
            string light=String.Join(" · ",p.Lights.Where(l=>l!="off").Select(l=>l=="red"?"红光":l=="ripple"?"涟漪":"幻彩"));
            string effects=String.Join(" · ",p.EffectsList.Select(v=>Effects.Names[Array.IndexOf(Effects.Ids,v)]));
            string source=p.Remote==null?p.Info+"素材":p.Local==null||p.Managed?
                SourceName+(p.Update?"可更新至 ":"  ")+"v"+p.Remote.version:p.Info+"素材优先";
            string anglesText=String.Join(" · ",p.Views.Select(Angle).Concat(p.Flat?new[]{"2D"}:new string[0]));
            foreach(var text in new[]{p.Menu.model+" · "+p.Keys+" 键",p.Description,"视角  "+anglesText,
                "猫爪  "+(p.Paws.Length>0?String.Join(" · ",p.Paws.Select(Angle)):"无"),
                "灯光  "+(light==""?"无":light),"按键效果  "+(effects==""?"无":effects),source})
                info.DropDownItems.Add(MenuLabel(text)).Enabled=false;
            if(p.Managed||p.Update)popup.Items.Add(new ToolStripSeparator());
            if(p.Update)popup.Items.Add("下载更新  "+p.Size,null,delegate{Download(p);}).Enabled=!Busy;
            if(p.Managed)popup.Items.Add("从本机移除",null,delegate{grid.Current=p;Uninstall();}).Enabled=!Busy&&p.Id!=grid.Applied;
            return popup;
        }
    }
}
