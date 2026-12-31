using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Nut65Desk
{
    // A preview has no keyboard package, installation path, action URL or executable content.
    internal sealed class MaterialPreview
    {
        public string id {get;set;}
        public string kind {get;set;}
        public string source {get;set;}
        public string name {get;set;}
        public int count {get;set;}
        public string preview {get;set;}
        internal bool Keyboard {get {return kind=="keyboards";}}
        internal string TypeName {get {return Keyboard?"键盘套件":"键帽";}}
        internal string PreviewHash { get; private set; }
        internal string Search {get {return String.Join(" ",name,source,id,TypeName);}}
        private byte[] bytes;

        internal void Validate()
        {
            if(preview==null||preview.Length>512*1024)throw new InvalidDataException();
            bytes=Convert.FromBase64String(preview);
            using(var hash=System.Security.Cryptography.SHA256.Create())
                PreviewHash=BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
            preview=null;
            // Bound the decoded size before handing untrusted JPEG bytes to GDI+.
            if(bytes.Length<16||bytes[0]!=255||bytes[1]!=216)throw new InvalidDataException();
            int p=2;
            while(p+10<bytes.Length && bytes[p++]==255)
            {
                int marker=bytes[p++],len=bytes[p]*256+bytes[p+1];
                if(len<2||p+len>bytes.Length)break;
                if(marker==192||marker==194)
                {
                    int h=bytes[p+3]*256+bytes[p+4],w=bytes[p+5]*256+bytes[p+6];
                    if(len<8||w<1||w>1200||h<1||h>640)break;
                    using(var image=Open())if(image.Width==w&&image.Height==h)return;
                    break;
                }
                if(marker==218||marker==217)break;
                p+=len;
            }
            throw new InvalidDataException("预览图格式或尺寸无效。");
        }

        internal Bitmap Open()
        {
            using(var stream=new MemoryStream(bytes,false))
            using(var image=Image.FromStream(stream,false,true))
            {
                if(!image.RawFormat.Equals(ImageFormat.Jpeg))throw new InvalidDataException();
                return new Bitmap(image);
            }
        }
    }

    internal sealed class MaterialCatalog
    {
        internal const string FileName="showcase-v1.json";
        internal const int Limit=24*1024*1024;
        public int formatVersion {get;set;}
        public MaterialPreview[] items {get;set;}

        internal static MaterialPreview[] Parse(byte[] bytes)
        {
            if(bytes.Length>Limit)throw new InvalidDataException();
            var reader=new JavaScriptSerializer{MaxJsonLength=Limit,RecursionLimit=8};
            var catalog=reader.Deserialize<MaterialCatalog>(new UTF8Encoding(false,true).GetString(bytes).TrimStart('\uFEFF'));
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if(catalog==null||catalog.formatVersion!=1||catalog.items==null||catalog.items.Length==0||
                catalog.items.Length>512)throw new InvalidDataException();
            foreach(var item in catalog.items)
            {
                if(item==null||(!item.Keyboard&&item.kind!="keycaps")||
                    !Regex.IsMatch(item.id??"",@"\A[a-z0-9][a-z0-9_-]{0,79}\z")||
                    !seen.Add(item.kind+"/"+item.id)||!ValidText(item.name)||!ValidText(item.source)||
                    item.count<0||item.count>2048)throw new InvalidDataException("素材预览目录无效。");
                item.Validate();
            }
            return catalog.items;
        }

        private static bool ValidText(string s)
        {
            return !String.IsNullOrWhiteSpace(s)&&s.Length<=120&&!s.Any(Char.IsControl);
        }

        internal static MaterialPreview[] Read(string path)
        {
            try
            {
                using(var stream=File.OpenRead(path))
                {
                    if(stream.Length>Limit)return null;
                    using(var reader=new BinaryReader(stream))return Parse(reader.ReadBytes((int)stream.Length));
                }
            }
            catch(Exception){return null;}
        }
    }
}
