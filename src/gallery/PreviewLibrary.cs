using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Nut65Desk
{
    // The optional offline pack is keyed by content. Reused IDs must not show obsolete artwork.
    internal sealed class PreviewLibrary
    {
        private readonly string root;
        private readonly Dictionary<string,string> index=new Dictionary<string,string>(StringComparer.Ordinal);
        internal PreviewLibrary(string builtin)
        {
            root=Path.Combine(Path.GetDirectoryName(builtin),"hd");
            var file=Path.Combine(root,"index.txt");
            try
            {
                if(!File.Exists(file)||new FileInfo(file).Length>262144)return;
                foreach(string line in File.ReadAllLines(file))
                {
                    var pair=line.Split('\t');
                    if(pair.Length==2 && pair[1].Length==64)index[pair[0]]=pair[1];
                }
            }
            catch(IOException){index.Clear();}
            catch(UnauthorizedAccessException){index.Clear();}
        }
        private Bitmap Open(string kind,string id,string fingerprint,int width)
        {
            string expected;
            if(!index.TryGetValue(kind+"/"+id,out expected)||
                !String.Equals(expected,fingerprint,StringComparison.OrdinalIgnoreCase)||
                !System.Text.RegularExpressions.Regex.IsMatch(id,@"\A[a-z0-9][a-z0-9_-]{0,79}\z"))return null;
            bool pairing=kind=="combinations";
            string path=Path.Combine(root,kind,id+(pairing?".png":".jpg"));
            try
            {
                var file=new FileInfo(path);
                if(!file.Exists||file.Length>2*1024*1024)return null;
                using(var src=Image.FromFile(path))
                {
                    if(src.Width!=1680||src.Height!=(pairing?720:760))return null;
                    width=Math.Min(width,src.Width);
                    var target=new Bitmap(width,(int)Math.Round(src.Height*width/(double)src.Width),PixelFormat.Format32bppPArgb);
                    try
                    {
                        using(var g=Graphics.FromImage(target))
                        using(var edges=new ImageAttributes())
                        {
                            g.CompositingMode=CompositingMode.SourceCopy;
                            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode=PixelOffsetMode.Half;
                            edges.SetWrapMode(WrapMode.TileFlipXY);
                            g.DrawImage(src,new Rectangle(Point.Empty,target.Size),0,0,src.Width,src.Height,GraphicsUnit.Pixel,edges);
                        }
                        return target;
                    }
                    catch{target.Dispose();throw;}
                }
            }
            catch(Exception){return null;} // Optional artwork can always fall back to the catalog or package.
        }
        internal Bitmap CardImage(Card card,string angle,int width)
        {
            if(card.Remote!=null && angle==card.DefaultView && (card.Local==null || card.Managed && !card.Update))
            {
                var hd=Open("combinations",card.Id,card.Remote.sha256,width);
                if(hd!=null)return hd;
            }
            return card.Local==null?card.Remote.Preview():Artwork.Render(card.Local,angle,width);
        }
        internal Bitmap MaterialImage(MaterialPreview item,int width)
        {
            return Open(item.kind,item.id,item.PreviewHash,width)??item.Open();
        }
    }

    internal sealed partial class Gallery
    {
        private readonly SemaphoreSlim previewLock=new SemaphoreSlim(1,1);
        private void OpenPreview(string[] names,int selected,Action<int> load)
        {
            if(overlay!=null)return;
            overlay=ZoomOverlay.Open(this,scale,null,names,selected,load);
            overlay.Disposed+=delegate {revision++;overlay=null;};
            load(selected);
        }
        private async void LoadPreview(Func<Bitmap> render)
        {
            int id=++revision;
            await previewLock.WaitAsync().ConfigureAwait(false);
            Bitmap image=null;
            try
            {
                if(id!=revision||IsDisposed)return;
                image=await Task.Run(render).ConfigureAwait(false);
            }
            catch(Exception){} // A null image displays the error inside the overlay.
            finally{previewLock.Release();}
            // WinForms hosts can replace the current synchronization context. Never let
            // a worker dispose or write a bitmap being measured or painted on the UI thread.
            try
            {
                BeginInvoke((Action)delegate{
                    if(id==revision && overlay!=null && !IsDisposed)overlay.SetImage(image);
                    else if(image!=null)image.Dispose();
                });
            }
            catch(InvalidOperationException){if(image!=null)image.Dispose();}
        }
    }
}
