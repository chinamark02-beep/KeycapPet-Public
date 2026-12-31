using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Nut65Desk
{
    internal sealed class MaterialGrid : TileGrid<MaterialPreview>
    {
        private readonly Dictionary<MaterialPreview,Bitmap> images=new Dictionary<MaterialPreview,Bitmap>();
        internal bool Idle {get{return loading.Count==0;}}
        internal PreviewLibrary Library;
        private readonly HashSet<MaterialPreview> loading=new HashSet<MaterialPreview>();
        private readonly SemaphoreSlim limit=new SemaphoreSlim(2);
        private async void Fetch(MaterialPreview p)
        {
            if(!loading.Add(p))return;
            await limit.WaitAsync();
            try
            {
                if(IsDisposed||!Items.Contains(p))return;
                Bitmap bitmap;
                try {bitmap=await Task.Run(()=>Library.MaterialImage(p,920));}
                catch(Exception)
                {
                    if(!IsDisposed && Items.Contains(p))images[p]=null;
                    return;
                }
                if(IsDisposed||!Items.Contains(p)){bitmap.Dispose();return;}
                if(images.Count>=48)
                {
                    var old=images.Keys.First();
                    if(images[old]!=null)images[old].Dispose();
                    images.Remove(old);
                }
                images.Add(p,bitmap);
                Invalidate(TileBounds(Items.IndexOf(p)));
            }
            finally {loading.Remove(p);limit.Release();}
        }
        protected override int CaptionHeight { get {return D(49);} }
        internal void ClearImages()
        {
            foreach(var bmp in images.Values)if(bmp!=null)bmp.Dispose();
            images.Clear();
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing)ClearImages();
            base.Dispose(disposing);
        }
        protected override void PaintTile(Graphics g,Rectangle r,MaterialPreview p,bool selected,bool hot)
        {
            Bitmap image;
            if(!images.TryGetValue(p,out image))Fetch(p);
            var area=new RectangleF(r.X+ScaleFactor,r.Y+ScaleFactor,width-2*ScaleFactor,height-2*ScaleFactor);
            using(var path=PaintKit.Path(area,D(13)))
            {
                g.FillPath(Brushes.White,path);
                var clip=g.Save();
                g.SetClip(path,CombineMode.Intersect);
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                var stage=new Rectangle(r.Left,r.Top,width,top);
                if(image!=null)
                {
                    using(var b=new SolidBrush(image.GetPixel(image.Height/48,image.Height/48)))g.FillRectangle(b,stage);
                    float fit=Math.Min((float)width/image.Width,(float)top/image.Height);
                    int w=(int)(fit*image.Width),h=(int)(fit*image.Height);
                    using(var edges=new System.Drawing.Imaging.ImageAttributes())
                    {
                        edges.SetWrapMode(WrapMode.TileFlipXY);
                        g.PixelOffsetMode=PixelOffsetMode.Half;
                        g.DrawImage(image,new Rectangle(stage.X+(width-w)/2,stage.Y+(top-h)/2,w,h),
                            0,0,image.Width,image.Height,GraphicsUnit.Pixel,edges);
                    }
                }
                else g.FillRectangle(Brushes.WhiteSmoke,stage);
                if(hot||selected)
                {
                    PaintKit.Box(g,new Rectangle(r.Right-D(40),r.Top+D(9),D(30),D(30)),D(8),Color.FromArgb(224,Color.White),Color.Transparent);
                    PaintKit.Icon(g,Glyph.Expand,r.Right-D(33),r.Top+D(16),D(16),PaintKit.Deep);
                }
                g.Restore(clip);
                using(var pen=new Pen(selected?PaintKit.Accent:hot?PaintKit.Hex(0xaaa2e6):PaintKit.Edge,ScaleFactor*(selected?2:1)))
                    g.DrawPath(pen,path);
            }
            int x=r.Left+D(16),y=r.Top+top;
            var font=PaintKit.Measure(p.name,PaintKit.Model)>width-D(32)?PaintKit.Strong:PaintKit.Model;
            PaintKit.Line(g,p.name,new Rectangle(x,y,width-D(32),CaptionHeight),font,PaintKit.Ink);
        }
    }

    internal sealed partial class Gallery
    {
        private readonly TextBox assetSearch=new TextBox();
        private readonly MaterialGrid assets=new MaterialGrid{AccessibleName="素材预览，仅供浏览"};
        private readonly List<Button> categories=new List<Button>();
        private readonly Label libraryNotice=PaintKit.Label("",PaintKit.Small);
        private SearchBox assetQuery;
        private Button pairPage,materialsPage,createButton,refreshMaterials;
        private bool onMaterials;
        private int assetCategory;
        private MaterialPreview[] catalogItems=new MaterialPreview[0];
        private CancellationTokenSource materialLoad;
        private string MaterialCache {get{return Path.Combine(data,MaterialCatalog.FileName);}}
        private string InstalledShowcase {get{return Path.Combine(Path.GetDirectoryName(builtin),MaterialCatalog.FileName);}}

        private void InitShowcase()
        {
            pairPage=PaintKit.Button("搭配",delegate{Navigate(false);},Glyph.None,Style.Segment);
            materialsPage=PaintKit.Button("素材",delegate{Navigate(true);},Glyph.None,Style.Segment);
            pairPage.BackColor=materialsPage.BackColor=PaintKit.SegmentTrack;
            pairPage.Font=materialsPage.Font=PaintKit.Strong;
            PaintKit.On(pairPage,true);
            createButton=PaintKit.Button("",delegate{using(var dialog=new CreateDialog(scale))dialog.ShowDialog(this);},Glyph.Plus,Style.Action);
            Hint(createButton,"添加搭配或制作新素材");
            refreshMaterials=PaintKit.Button("刷新",delegate{LoadMaterials(true);},Glyph.Refresh);
            Hint(refreshMaterials,"刷新公共素材预览");
            createButton.BackColor=refreshMaterials.BackColor=PaintKit.Rail;
            assetSearch.AccessibleName="搜索键盘套件或键帽";
            assetQuery=new SearchBox(assetSearch,scale){Hint=assetSearch.AccessibleName};
            assetSearch.TextChanged+=delegate{FilterMaterials(true);};
            assets.ScaleFactor=scale;assets.Library=previews;
            assets.SelectCard=Enlarge;
            libraryNotice.ForeColor=PaintKit.Dim;
            Add(this,pairPage,materialsPage,createButton,refreshMaterials,assetQuery,assets,libraryNotice);
            foreach(string title in new[]{"全部","键盘套件","键帽"})
            {
                int n=categories.Count;
                var b=PaintKit.Button(title,delegate{ChooseCategory(n);},Glyph.None,Style.Tab);
                b.Font=PaintKit.Strong;b.BackColor=PaintKit.Rail;
                categories.Add(b);Controls.Add(b);
            }
            PaintKit.On(categories[0],true);
        }

        private void Navigate(bool materials)
        {
            if(onMaterials==materials)return;
            onMaterials=materials;
            PaintKit.On(pairPage,!materials);PaintKit.On(materialsPage,materials);
            Arrange();
            if(materials)
            {
                if(catalogItems.Length==0)LoadMaterials(false);
                assets.Focus();
            }
            else grid.Focus();
        }

        private void ChooseCategory(int category)
        {
            assetCategory=category;
            for(int i=0;i<categories.Count;i++)PaintKit.On(categories[i],i==category);
            FilterMaterials(true);
        }

        private void FilterMaterials(bool reset)
        {
            var words=assetSearch.Text.Split(new[]{' ','　'},StringSplitOptions.RemoveEmptyEntries);
            assets.Items=catalogItems.Where(p=>(assetCategory==0||p.Keyboard==(assetCategory==1))&&
                words.All(s=>p.Search.IndexOf(s,StringComparison.OrdinalIgnoreCase)>=0)).ToList();
            var current=assets.Current;
            assets.Current=reset||current==null?assets.Items.FirstOrDefault():
                assets.Items.FirstOrDefault(p=>p.kind==current.kind&&p.id==current.id)??assets.Items.FirstOrDefault();
            assets.EmptyMessage=catalogItems.Length!=0?"没有符合条件的素材":materialLoad!=null?"正在读取预览…":"暂无预览，请刷新素材库";
            assets.Arrange(reset);
        }

        private int ArrangePages(int pad,int head,int right,int y,int btn,bool small)
        {
            int x=pad+D(small?48:53),w=D(small?60:68);
            pairPage.Visible=materialsPage.Visible=true;
            pairPage.SetBounds(x,y+D(3),w,btn-D(6));
            materialsPage.SetBounds(pairPage.Right+D(2),pairPage.Top,w,pairPage.Height);
            createButton.SetBounds(right-btn,y,btn,btn);
            createButton.BringToFront();
            foreach(var b in categories)b.Visible=onMaterials;
            assetQuery.Visible=assets.Visible=onMaterials;
            refreshMaterials.Visible=onMaterials&&!Busy;
            libraryNotice.Visible=onMaterials&&libraryNotice.Text.Length>0;
            return materialsPage.Right+D(small?16:25);
        }
        private void ArrangeShowcase(int pad,int head,int bottom,int btn,int w,bool small)
        {
            int x=materialsPage.Right+D(small?16:25),y=(head-btn)/2;
            for(int i=0;i<categories.Count;i++)
            {
                var b=categories[i];
                b.SetBounds(x,0,D(i==0?64:i==1?111:87),head-D(1));x=b.Right+D(small?2:9);
            }
            refreshMaterials.SetBounds(createButton.Left-D(93),y,D(83),btn);
            if(Busy)cancel.Bounds=refreshMaterials.Bounds;
            int size=Math.Max(D(60),Math.Min(D(335),refreshMaterials.Left-x-D(29)));
            assetQuery.SetBounds(refreshMaterials.Left-D(12)-size,y,size,btn);
            int top=head+D(ClientSize.Height<D(680)?16:23);
            libraryNotice.SetBounds(pad,bottom-D(42),w-2*pad,D(35));
            if(libraryNotice.Visible)bottom-=D(45);
            assets.SetBounds(pad,top,w-pad*2+D(12),Math.Max(D(80),bottom-top-D(13)));
        }
        private void DisposeShowcase()
        {
            if(materialLoad!=null)materialLoad.Cancel();
        }
        private async void LoadMaterials(bool online)
        {
            if(materialLoad!=null)return;
            var request=materialLoad=new CancellationTokenSource();
            materialPercent=-1;
            var progress=CatalogProgress(request,true);
            string shipped=InstalledShowcase,cache=MaterialCache;
            refreshMaterials.Enabled=false;
            refreshMaterials.Text=online?"刷新中":"刷新";
            libraryNotice.Text="";
            FilterMaterials(false);Arrange();
            try
            {
                var items=await Task.Run(delegate
                {
                    if(!online)
                    {
                        // A client upgrade may ship more recent previews than the last refresh.
                        var local=File.GetLastWriteTimeUtc(cache)>File.GetLastWriteTimeUtc(shipped)
                            ?new[]{cache,shipped}:new[]{shipped,cache};
                        foreach(var file in local)
                        {
                            var fallback=MaterialCatalog.Read(file);
                            if(fallback!=null)return fallback;
                        }
                    }
                    var bytes=github.ReadMaterialCatalog(request.Token,progress);
                    var result=MaterialCatalog.Parse(bytes);
                    request.Token.ThrowIfCancellationRequested();
                    var temp=cache+"."+Guid.NewGuid().ToString("N")+".tmp";
                    try
                    {
                        File.WriteAllBytes(temp,bytes);
                        request.Token.ThrowIfCancellationRequested();
                        if(File.Exists(cache))File.Replace(temp,cache,null);
                        else File.Move(temp,cache);
                    }
                    catch(IOException){}
                    catch(UnauthorizedAccessException){}
                    finally {try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
                    return result;
                });
                if(IsDisposed||request.IsCancellationRequested)return;
                assets.ClearImages();
                catalogItems=items;
                categories[1].Text="键盘套件 "+items.Count(p=>p.Keyboard);
                categories[2].Text="键帽 "+items.Count(p=>!p.Keyboard);
            }
            catch(Exception)
            {
                if(!IsDisposed && !request.IsCancellationRequested)
                    libraryNotice.Text=catalogItems.Length==0?"无法载入素材，请检查网络后刷新。":"暂时无法更新，继续显示本机预览。";
            }
            finally
            {
                materialLoad=null;request.Dispose();
                if(!IsDisposed)
                {
                    refreshMaterials.Enabled=true;refreshMaterials.Text="刷新";
                    FilterMaterials(false);Arrange();
                }
            }
        }

        private void Enlarge(MaterialPreview item)
        {
            assets.Current=item;
            OpenPreview(null,0,i=>LoadPreview(()=>previews.MaterialImage(item,1680)));
        }
    }
}
