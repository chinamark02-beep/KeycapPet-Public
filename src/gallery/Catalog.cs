using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Nut65Desk
{
    // Release metadata is untrusted. Never use it as a path, URL, or command line.
    public sealed class Catalog
    {
        internal const int ByteLimit = 12 * 1024 * 1024;
        public int formatVersion { get; set; }
        public Listing[] items { get; set; }

        internal static Listing[] Parse(byte[] data)
        {
            if (data.Length > ByteLimit) throw new InvalidDataException("素材目录超过 12 MiB。");
            var reader = new JavaScriptSerializer { MaxJsonLength = ByteLimit, RecursionLimit = 24 };
            var catalog = reader.Deserialize<Catalog>(new UTF8Encoding(false, true).GetString(data).TrimStart('\uFEFF'));
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (catalog == null || catalog.formatVersion != 1 || catalog.items == null || catalog.items.Length > 256)
                throw new InvalidDataException("素材目录版本不支持，或条目数超过 256。");
            foreach (var p in catalog.items)
            {
                if (p == null || !Regex.IsMatch(p.id ?? "", @"\A[A-Za-z0-9][A-Za-z0-9_-]{0,63}\z") ||
                    !ids.Add(p.id) || !Text(p.name, 180) || !Text(p.version, 40) ||
                    p.menu == null || !Text(p.menu.model,80) || !Text(p.menu.color,80) || !Text(p.menu.keycaps,100) ||
                    p.keys < 1 || p.keys > 512 || p.size < 1 || p.size > 256L*1024*1024 ||
                    !Regex.IsMatch(p.sha256 ?? "", @"\A[A-Fa-f0-9]{64}\z") || !ValidCapabilities(p.capabilities))
                    throw new InvalidDataException("素材目录含有重复编号或无效条目。");
                using (var image = p.Preview()) { }
            }
            return catalog.items.Where(p=>!KeyboardLibrary.IsArchived(p.id)).ToArray();
        }

        private static bool Text(string s, int n)
        {
            return !String.IsNullOrWhiteSpace(s) && s.Length <= n && !s.Any(Char.IsControl);
        }
        private static bool Options(string[] values, string[] known, bool empty)
        {
            return values != null && (empty || values.Length != 0) && values.Length <= known.Length &&
                values.All(v => known.Contains(v)) && values.Distinct().Count() == values.Length;
        }
        private static bool ValidCapabilities(KeyboardCapabilities c)
        {
            return c != null && Options(c.modes,new[]{"2d","3d"},false) &&
                Options(c.views,PetViews.Ids,true) && c.modes.Contains("3d") == (c.views.Length > 0) &&
                Options(c.pawViews ?? new string[0], c.views, true) &&
                Options(c.lighting,new[]{"off","rainbow","red","ripple"},false) &&
                Options(c.effects,Effects.Ids,false);
        }
    }

    public sealed class Listing
    {
        public string id {get;set;}
        public string name {get;set;}
        public string version {get;set;}
        public KeyboardMenuPath menu {get;set;}
        public KeyboardCapabilities capabilities {get;set;}
        public int keys {get;set;}
        public long size {get;set;}
        public string sha256 {get;set;}
        public string preview {get;set;}

        internal Bitmap Preview()
        {
            if (String.IsNullOrEmpty(preview) || preview.Length > 450000) throw new InvalidDataException("缺少缩略图或图片太大。");
            byte[] b = Convert.FromBase64String(preview);
            if (b.Length < 32 || b.Length > 320*1024 || BitConverter.ToUInt64(b,0) != 0x0a1a0a0d474e5089UL ||
                Encoding.ASCII.GetString(b,12,4) != "IHDR" || b[16] + b[17] + b[20] + b[21] != 0 ||
                b[18]*256+b[19] > 960 || b[22]*256+b[23] > 960) throw new InvalidDataException("缩略图必须是小尺寸 PNG。");
            using (var stream = new MemoryStream(b,false))
            using (var image = Image.FromStream(stream,false,true)) return new Bitmap(image);
        }
    }

    internal sealed class Card
    {
        internal KeyboardPackage Local;
        internal Listing Remote;
        internal bool BuiltIn, Update;
        private string installedHash;
        internal bool Managed { get { return installedHash!=null; } }
        internal int Keys;
        internal string Id { get { return Local != null ? Local.id : Remote.id; } }
        internal KeyboardMenuPath Menu { get { return Local != null ? Local.menu : Remote.menu; } }
        internal string Description { get { return Menu.color + " · " + Menu.keycaps; } }
        internal string Search { get { return Id+" "+Menu.model+" "+Description+" "+Keys+" 键"; } }
        internal string[] Views { get { return Local == null ? Remote.capabilities.views : Local.Views; } }
        internal bool Flat { get { return Local == null ? Remote.capabilities.modes.Contains("2d") : Local.Has2D; } }
        internal string[] Paws { get { var c = Local == null ? Remote.capabilities : Local.capabilities;
            return c == null || c.pawViews == null ? new string[0] : c.pawViews.Intersect(Views).ToArray(); } }
        internal string[] Lights { get { return Local == null ? Remote.capabilities.lighting : Local.Lights; } }
        internal string[] EffectsList { get { return Local == null ? Remote.capabilities.effects : Local.SupportedEffects; } }
        internal string DefaultView { get { return Views.Contains("left") ? "left" : Views.FirstOrDefault() ?? "2d"; } }
        internal string Info { get { return BuiltIn ? "内置" : Managed ? "已安装" : Local != null ? "本地" : Size; } }
        internal string Size { get { return Remote == null ? "" : (Remote.size/1048576.0).ToString("0.0")+" MiB"; } }

        internal static List<Card> Merge(string builtin, string user, PackageStore store, Listing[] remote)
        {
            var locals = new List<Card>();
            foreach (var pkg in new KeyboardLibrary(builtin,user).Scan())
            {
                int n = 0;
                try { using(var art = new KeyboardArt(pkg.Folder)) n = art.Layout.keys.Length; }
                catch (Exception) { continue; }
                bool included = String.Equals(Path.GetDirectoryName(pkg.Folder), builtin, StringComparison.OrdinalIgnoreCase);
                locals.Add(new Card { Local=pkg, Keys=n, BuiltIn=included,
                    installedHash=included?null:store.InstalledHash(pkg.id) });
            }
            return WithListings(locals,remote);
        }

        internal bool SamePreview(Card next)
        {
            if (this==next) return true;
            if (Local==null) return next.Local==null && Remote.sha256==next.Remote.sha256 && Remote.preview==next.Remote.preview;
            return next.Local!=null && (BuiltIn && next.BuiltIn || Managed && installedHash==next.installedHash);
        }

        // A catalog response changes availability, not the files on disk. Keep cards with ongoing image loads.
        internal static List<Card> WithListings(List<Card> current, Listing[] remote)
        {
            var byId = new Dictionary<string,Card>(StringComparer.OrdinalIgnoreCase);
            var previous = new Dictionary<string,Card>(StringComparer.OrdinalIgnoreCase);
            foreach(var card in current)
            {
                if(card.Local==null) { previous[card.Id]=card; continue; }
                card.Remote=null;
                card.Update=false;
                byId[card.Id]=card;
            }
            foreach (var entry in remote)
            {
                Card card;
                if (!byId.TryGetValue(entry.id,out card))
                {
                    var next=new Card{ Keys=entry.keys, Remote=entry };
                    if(!previous.TryGetValue(entry.id,out card) || !card.SamePreview(next))
                        card=next;
                    card.Keys=entry.keys;
                    byId.Add(entry.id,card);
                }
                card.Remote=entry;
                card.Update = card.Managed && !String.Equals(card.installedHash,entry.sha256,StringComparison.OrdinalIgnoreCase);
            }
            return byId.Values.OrderBy(p=>p.Menu.model,StringComparer.CurrentCultureIgnoreCase).ThenBy(p=>p.Description).ToList();
        }
    }

    internal static class Artwork
    {
        internal static Bitmap Render(KeyboardPackage p, string view, int width, string effect = null, bool clear = true)
        {
            using (var art = new KeyboardArt(p.Folder))
            {
                effect = effect ?? p.EffectFor("color");
                if (view == "2d")
                {
                    if (!p.Has2D || art.Layout.height > 4L*art.Layout.width) throw new InvalidDataException("二维图集比例无效。");
                    using (var flat = new KeyboardSurface(art,width,clear,effect)) return flat.Snapshot();
                }
                if (!p.Views.Contains(view)) throw new InvalidDataException("不支持该视角。");
                var spec = BakedViewSpec.Read(Path.Combine(p.Folder,"baked",view),view);
                spec.SupportsPaws = false; // Preview is always the resting keyboard.
                if (spec.height > 4L*spec.width) throw new InvalidDataException("视角比例无效。");
                spec.AllowAmbient = p.Lights.Contains(AmbientLights.Rainbow);
                spec.AllowRed = p.Lights.Contains(AmbientLights.Red);
                spec.AllowRipple = p.Lights.Contains(AmbientLights.Ripple);
                using (var frame = new BakedSurface(art.Layout, spec, width, effect)) return frame.Snapshot();
            }
        }
        internal static void Validate(string path)
        {
            var p = KeyboardLibrary.ReadPackage(path);
            if (p == null) throw new InvalidDataException("素材包无法载入。");
            foreach (var v in p.Views) using (var image = Render(p,v,480)) { }
            if (p.Has2D) foreach (var e in p.SupportedEffects)
                foreach (bool clear in new[]{false,true}) using (var image = Render(p,"2d",360,e,clear)) { }
        }
    }
}
