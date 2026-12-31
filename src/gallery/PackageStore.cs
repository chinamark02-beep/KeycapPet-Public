using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace Nut65Desk
{
    // All writers use the same on-disk lock. A staged or retired folder is never
    // an immediate child of Keyboards, so the running pet cannot discover it.
    internal sealed class PackageStore
    {
        private const int MiB = 1024 * 1024, MaxEntries = 256;
        private const string Receipt = ".keycappet-install";
        private const string Pending = "rollback-";
        private const StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;
        private readonly string builtin, root, work;

        internal PackageStore(string builtInRoot, string userRoot)
        {
            builtin = String.IsNullOrEmpty(builtInRoot) ? null : Path.GetFullPath(builtInRoot);
            root = Path.GetFullPath(userRoot);
            work = Path.Combine(root, ".gallery");
            // A crash between the two renames can leave the old keyboard hidden.
            // A second gallery instance may already be writing, so recovery is
            // also retried with the lock at the start of each write.
            try
            {
                if (Directory.Exists(work))
                    using (StartWrite()) { }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static bool Reserved(string name)
        {
            return Regex.IsMatch(name.Split('.')[0].TrimEnd(' ').ToUpperInvariant(),
                @"\A(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])\z");
        }

        private static bool ValidId(string id)
        {
            return id != null && Regex.IsMatch(id, @"\A[A-Za-z0-9][A-Za-z0-9_-]{0,63}\z") && !Reserved(id);
        }

        private static string Hash(Stream stream)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        internal static string Digest(string path)
        {
            using (var stream = File.OpenRead(path)) return Hash(stream);
        }

        private static FileAttributes Attributes(string path)
        {
            var attrs = File.GetAttributes(path);
            if ((attrs & FileAttributes.ReparsePoint) != 0)
                throw new IOException("键盘目录中含有符号链接或重解析点，已停止操作。");
            return attrs;
        }

        private static bool Exists(string path)
        {
            try { Attributes(path); return true; }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }

        private static void EnsureDirectory(string path)
        {
            if (!Exists(path)) Directory.CreateDirectory(path);
            if ((Attributes(path) & FileAttributes.Directory) == 0)
                throw new IOException("键盘目录已被文件占用。");
        }

        private FileStream StartWrite()
        {
            for (var p = Directory.GetParent(root); p != null; p = p.Parent) Exists(p.FullName);
            EnsureDirectory(root);
            EnsureDirectory(work);
            var handle = new FileStream(Path.Combine(work, "write.lock"), FileMode.CreateNew,
                FileAccess.Write, FileShare.None, 4096, FileOptions.DeleteOnClose);
            try
            {
                foreach (string backup in Directory.EnumerateDirectories(work, Pending + "*"))
                {
                    string id = Path.GetFileName(backup).Substring(Pending.Length);
                    if (!ValidId(id) || BuiltIn(id)) continue;
                    string destination = Path.Combine(root, id);
                    if (Exists(destination)) continue;
                    VerifyManaged(backup, id);
                    Directory.Move(backup, destination);
                }
                return handle;
            }
            catch { handle.Dispose(); throw; }
        }

        private bool BuiltIn(string id)
        {
            return builtin != null && Exists(Path.Combine(builtin, id));
        }

        private static bool Allowed(string path, bool directory)
        {
            string[] parts = path.Split('/');
            if (path.Length > 140 || parts.Length > 4 || parts.Any(s =>
                !Regex.IsMatch(s, @"\A[A-Za-z0-9_-][A-Za-z0-9 ._-]{0,79}\z") ||
                s.EndsWith(".") || s.EndsWith(" ") || Reserved(s))) return false;

            if (parts[0] == "licenses")
                return directory || (parts.Length > 1 && (path.EndsWith(".txt", IgnoreCase) ||
                    path.EndsWith(".md", IgnoreCase) || parts.Last() == "LICENSE"));
            if (directory) return path == "baked" ||
                (parts.Length == 2 && parts[0] == "baked" && PetViews.Ids.Contains(parts[1]));
            if (parts.Length == 1)
                return path == "keyboard.json" || path == "layout.json" || path == "keyboard.svg" ||
                    Regex.IsMatch(path, @"\Aatlas(-dark)?(-tone|-opacity)?\.(png|svg)\z");
            if (parts.Length == 2) return path == "baked/leds.json" || path == "baked/ambient.json";
            return parts.Length == 3 && parts[0] == "baked" && PetViews.Ids.Contains(parts[1]) &&
                Regex.IsMatch(parts[2], @"\A((view|ambient)\.json|(case|atlas|panel|led-plate|led-atlas|ambient|ambient-case|red-case|red-atlas)\.png)\z");
        }

        private static void CheckLength(string name, long size, ref long total)
        {
            int limit = name.EndsWith(".png") ? 64 : name.EndsWith(".svg") ? 8 : 2;
            total += size;
            if (size <= 0 || size > limit * MiB || total > 512L * MiB)
                throw new InvalidDataException("键盘包中有空文件，或解压后的资源过大。");
        }

        // Bound central-directory allocation *before* ZipArchive.Entries materializes it.
        // Runtime packs are small enough to fit the ordinary, single-volume ZIP format.
        private static void CheckZip(Stream stream)
        {
            int length = (int)Math.Min(stream.Length, 65535 + 22);
            stream.Position = stream.Length - length;
            byte[] tail = new BinaryReader(stream).ReadBytes(length);
            for (int i = length - 22; i >= 0; i--)
            {
                if (BitConverter.ToUInt32(tail, i) != 0x06054b50) continue;
                long size = BitConverter.ToUInt32(tail, i + 12);
                long offset = BitConverter.ToUInt32(tail, i + 16);
                if (BitConverter.ToUInt32(tail, i + 4) == 0 &&
                    BitConverter.ToUInt16(tail, i + 8) == BitConverter.ToUInt16(tail, i + 10) &&
                    BitConverter.ToUInt16(tail, i + 10) <= MaxEntries && size <= 256 * 1024 &&
                    offset + size == stream.Length - length + i &&
                    i + 22 + BitConverter.ToUInt16(tail, i + 20) == length) return;
                break;
            }
            throw new InvalidDataException("ZIP 目录损坏、格式不支持或文件数量超过 256。");
        }

        private static string Extract(Stream stream, string stage, List<string> created)
        {
            CheckZip(stream);
            stream.Position = 0;
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read, true))
            {
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var entries = zip.Entries;
                var manifests = entries.Select(e => e.FullName.Replace('\\', '/'))
                    .Where(n => n == "keyboard.json" || n.EndsWith("/keyboard.json", StringComparison.Ordinal)).ToArray();
                if (entries.Count > MaxEntries || manifests.Length != 1)
                    throw new InvalidDataException("ZIP 须包含一个且仅一个 keyboard.json。");
                var parts = manifests[0].Split('/');
                if (parts.Length > 2 || (parts.Length == 2 && !ValidId(parts[0])))
                    throw new InvalidDataException("请将清单放在 ZIP 根目录或与键盘 ID 同名的一级目录中。");
                string prefix = parts.Length == 1 ? "" : parts[0] + "/";
                long total = 0;
                byte[] buffer = new byte[81920];
                foreach (var entry in entries)
                {
                    string raw = entry.FullName.Replace('\\', '/');
                    bool dir = raw.EndsWith("/", StringComparison.Ordinal);
                    int type = (entry.ExternalAttributes >> 16) & 0xf000;
                    if (!raw.StartsWith(prefix, StringComparison.Ordinal) || !names.Add(raw) ||
                        (type != 0 && type != (dir ? 0x4000 : 0x8000)) ||
                        (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0 || (dir && entry.Length != 0))
                        throw new InvalidDataException("ZIP 包含链接、重复路径或无效目录。");
                    if (dir && raw == prefix) continue;
                    string name = raw.Substring(prefix.Length);
                    if (dir) name = name.Substring(0, name.Length - 1);
                    if (!Allowed(name, dir))
                        throw new InvalidDataException("ZIP 含有不支持的文件或不安全的路径。请仅放入键盘运行资源及许可文本。");
                    if (dir) continue;
                    CheckLength(name, entry.Length, ref total);
                    string path = Path.Combine(stage, name);
                    string parent = stage;
                    string[] levels = name.Split('/');
                    for (int i = 0; i < levels.Length - 1; i++)
                    {
                        parent = Path.Combine(parent, levels[i]);
                        if (!Exists(parent)) created.Add(String.Join("/", levels, 0, i + 1) + "/");
                        EnsureDirectory(parent);
                    }
                    using (Stream input = entry.Open())
                    using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        created.Add(name);
                        long remaining = entry.Length;
                        int bytes;
                        while ((bytes = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            remaining -= bytes;
                            if (remaining < 0) throw new InvalidDataException("ZIP 解压长度与目录不一致。");
                            output.Write(buffer, 0, bytes);
                        }
                        if (remaining != 0) throw new InvalidDataException("ZIP 中的资源不完整。");
                    }
                    if (name.EndsWith(".svg")) CheckSvg(path);
                    if (name.EndsWith(".png")) CheckPng(path);
                }
                return prefix.TrimEnd('/');
            }
        }

        private static void CheckPng(string path)
        {
            using (var reader = new BinaryReader(File.OpenRead(path)))
            {
                byte[] png = reader.ReadBytes(24);
                if (png.Length != 24 || BitConverter.ToUInt64(png, 0) != 0x0a1a0a0d474e5089UL ||
                    BitConverter.ToUInt64(png, 8) != 0x524448490d000000UL)
                    throw new InvalidDataException("PNG 文件头无效。");
                Array.Reverse(png, 16, 8);
                long width = BitConverter.ToUInt32(png, 20), height = BitConverter.ToUInt32(png, 16);
                if (width < 1 || height < 1 || width > 32767 || height > 32767 || width * height > 33554432)
                    throw new InvalidDataException("PNG 尺寸超出键盘图集限制。");
            }
        }

        private static void CheckSvg(string path)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using (var xml = XmlReader.Create(path, settings))
            {
                while (xml.Read())
                {
                    if (xml.NodeType == XmlNodeType.ProcessingInstruction || xml.Depth > 96)
                        throw new InvalidDataException("SVG 含有处理指令或层级过深。");
                    if (xml.NodeType != XmlNodeType.Element) continue;
                    string node = xml.LocalName.ToLowerInvariant();
                    if ((xml.Depth == 0 && node != "svg") || node == "script" || node == "style" ||
                        node == "foreignobject" || node == "set" || node.StartsWith("animate"))
                        throw new InvalidDataException("仅支持静态、内嵌的键盘 SVG。");
                    while (xml.MoveToNextAttribute())
                    {
                        string attr = xml.LocalName.ToLowerInvariant();
                        string value = xml.Value.Trim();
                        if (attr.StartsWith("on") || attr == "base" || attr == "src" || attr == "style" ||
                            (attr == "href" && !value.StartsWith("#")) ||
                            (value.IndexOf("url(", IgnoreCase) >= 0 && !Regex.IsMatch(value, @"\Aurl\(#[A-Za-z0-9_.:-]+\)\z")))
                            throw new InvalidDataException("SVG 含有外部引用或不支持的动态属性。");
                    }
                }
            }
        }

        private static bool Selection(string[] declared, string[] available)
        {
            return declared == null || (declared.Distinct().Count() == declared.Length &&
                declared.All(s => available.Contains(s)));
        }

        private static KeyboardPackage Inspect(string stage, string prefix, string expectedId)
        {
            var item = KeyboardLibrary.ReadPackage(stage);
            if (item == null || !ValidId(item.id) || item.name.Length > 180 || item.name.Any(Char.IsControl) ||
                (prefix != "" && !prefix.Equals(item.id, IgnoreCase)) ||
                (expectedId != null && !expectedId.Equals(item.id, IgnoreCase)))
                throw new InvalidDataException("键盘清单、ID、版本或资源不符合要求。请确认下载的键盘与所选项一致。");
            if (KeyboardLibrary.IsArchived(item.id))
                throw new InvalidDataException("这套搭配已从素材库移除。请选择其他素材包。");
            var cap = item.capabilities;
            if (cap != null && (!Selection(cap.modes, new[] { "2d", "3d" }) ||
                (cap.modes != null && (cap.modes.Contains("2d") != item.Has2D ||
                    cap.modes.Contains("3d") != (item.Views.Length != 0))) ||
                !Selection(cap.effects, item.SupportedEffects) || !Selection(cap.views, item.Views) ||
                !Selection(cap.pawViews, new[] { "typing", "left" }) || !Selection(cap.pawViews, item.Views) ||
                !Selection(cap.lighting, item.Lights) || (cap.lighting != null && !cap.lighting.Contains("off"))))
                throw new InvalidDataException("键盘清单声明的模式、效果、机位或灯光与资源不符。");
            using (var art = new KeyboardArt(stage))
            {
                var layout = art.Layout;
                if (layout.keys.Length > 512 || layout.width > 32767 || layout.height > 32767 ||
                    layout.height > layout.width * 4L)
                    throw new InvalidDataException("键盘布局尺寸、比例或键数超出限制。");
                foreach (var view in item.Views)
                {
                    var spec = BakedViewSpec.Read(Path.Combine(stage, "baked", view), view);
                    if (spec.keys.Length != layout.keys.Length || spec.height > spec.width * 4L)
                        throw new InvalidDataException("三维机位的键数或画面比例无效。");
                }
            }
            return item;
        }

        // Bind a receipt to the exact paths and bytes installed by this store.
        // No file paths from a receipt are ever used to perform a deletion.
        private static void Inventory(string folder, string prefix, List<string> paths)
        {
            Attributes(folder);
            foreach (string child in Directory.EnumerateFileSystemEntries(folder))
            {
                bool dir = (Attributes(child) & FileAttributes.Directory) != 0;
                string name = prefix + Path.GetFileName(child);
                if (name == Receipt && !dir) continue;
                if (paths.Count >= MaxEntries * 4 || !Allowed(name, dir))
                    throw new IOException("键盘目录含有额外文件，已保留原目录。");
                paths.Add(dir ? name + "/" : name);
                if (dir) Inventory(child, name + "/", paths);
            }
        }

        private static string Fingerprint(string folder, List<string> paths)
        {
            long total = 0;
            var contents = new StringBuilder();
            foreach (string name in paths.OrderBy(s => s, StringComparer.Ordinal))
            {
                if (!name.EndsWith("/"))
                {
                    string path = Path.Combine(folder, name);
                    CheckLength(name, new FileInfo(path).Length, ref total);
                    contents.Append(Digest(path));
                }
                contents.Append('\t').Append(name).Append('\n');
            }
            using (var bytes = new MemoryStream(Encoding.UTF8.GetBytes(contents.ToString()))) return Hash(bytes);
        }

        private static string[] ReadReceipt(string folder, string id)
        {
            string path = Path.Combine(folder, Receipt);
            if (!Exists(folder) || !Exists(path) || new FileInfo(path).Length > 256) return null;
            var data = File.ReadAllLines(path);
            return data.Length == 4 && data[0] == "KeycapPet/1" && data[1].Equals(id, IgnoreCase) &&
                Regex.IsMatch(data[2], @"\A[a-f0-9]{64}\z") && Regex.IsMatch(data[3], @"\A[a-f0-9]{64}\z") ? data : null;
        }

        internal string InstalledHash(string id)
        {
            if (!ValidId(id)) return null;
            try
            {
                if (BuiltIn(id) || !Exists(root)) return null;
                var receipt = ReadReceipt(Path.Combine(root, id), id);
                return receipt == null ? null : receipt[2];
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        private static List<string> VerifyManaged(string folder, string id)
        {
            var receipt = ReadReceipt(folder, id);
            if (receipt == null) throw new IOException("此键盘是手动安装的，或缺少安装记录，已保留原目录。");
            var paths = new List<string>();
            Inventory(folder, "", paths);
            if (!paths.Contains("keyboard.json") || !paths.Contains("layout.json") ||
                Fingerprint(folder, paths) != receipt[3])
                throw new IOException("此键盘的文件已被修改，已保留原目录。请先备份并移出该目录。");
            paths.Add(Receipt);
            return paths;
        }

        private static bool Clean(string folder, List<string> paths)
        {
            // Only delete files we created or verified. Directory.Delete is
            // intentionally non-recursive, including for failed extractions.
            try
            {
                Attributes(folder);
                var dirs = new HashSet<string>();
                foreach (string name in paths)
                {
                    string path = folder;
                    string[] parts = name.Split('/');
                    for (int i = 0; i < parts.Length - 1; i++)
                    {
                        path = Path.Combine(path, parts[i]);
                        Attributes(path);
                        dirs.Add(path);
                    }
                    if (parts.Last() == "") continue;
                    path = Path.Combine(path, parts.Last());
                    if (Exists(path)) File.Delete(path);
                }
                foreach (string dir in dirs.OrderByDescending(s => s.Length)) Directory.Delete(dir);
                Directory.Delete(folder);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private string Temporary()
        {
            return Path.Combine(work, Guid.NewGuid().ToString("N"));
        }

        // If a previous update committed but exited before cleanup, never let
        // that backup resurrect after the current keyboard is later removed.
        private string PrepareBackup(string id)
        {
            string backup = Path.Combine(work, Pending + id);
            if (Exists(backup))
            {
                var paths = VerifyManaged(backup, id);
                string retired = Temporary();
                Directory.Move(backup, retired);
                Clean(retired, paths);
            }
            return backup;
        }

        internal KeyboardPackage Install(string zipPath, string expectedId, string expectedSha256,
            bool allowUpdate, Action<string> validateStaged)
        {
            if (validateStaged == null) throw new ArgumentNullException("validateStaged");
            if (expectedId != null && !ValidId(expectedId)) throw new InvalidDataException("键盘 ID 无效。");
            using (StartWrite())
            {
                string stage = Temporary();
                var created = new List<string>();
                Directory.CreateDirectory(stage);
                try
                {
                    Attributes(stage);
                    string digest, prefix;
                    using (var input = File.OpenRead(zipPath))
                    {
                        if (input.Length > 256L * MiB) throw new InvalidDataException("键盘 ZIP 超过 256 MiB。");
                        digest = Hash(input);
                        if (expectedSha256 != null && !digest.Equals(expectedSha256, IgnoreCase))
                            throw new InvalidDataException("ZIP 的 SHA-256 与目录记录不一致，请重新下载。");
                        prefix = Extract(input, stage, created);
                    }
                    var item = Inspect(stage, prefix, expectedId);
                    if (BuiltIn(item.id)) throw new IOException("同 ID 的键盘已随桌宠内置，不能覆盖。");
                    string destination = Path.Combine(root, item.id);
                    bool update = Exists(destination);
                    if (update && !allowUpdate) throw new IOException("已有同 ID 的键盘，未覆盖原目录。");

                    string fingerprint = Fingerprint(stage, created);
                    validateStaged(stage);
                    var files = new List<string>();
                    Inventory(stage, "", files);
                    if (fingerprint != Fingerprint(stage, files))
                        throw new IOException("暂存目录已被改动，取消安装。");
                    using (var output = new FileStream(Path.Combine(stage, Receipt), FileMode.CreateNew, FileAccess.Write))
                    using (var writer = new StreamWriter(output))
                    {
                        created.Add(Receipt);
                        writer.Write("KeycapPet/1\n" + item.id + "\n" + digest + "\n" + fingerprint);
                    }

                    var old = update ? VerifyManaged(destination, item.id) : null;
                    string backup = update ? PrepareBackup(item.id) : null;
                    if (update) Directory.Move(destination, backup);
                    try { Directory.Move(stage, destination); }
                    catch
                    {
                        if (update) Directory.Move(backup, destination);
                        throw;
                    }
                    stage = null;
                    item.Folder = destination;
                    if (update) Clean(backup, old);
                    return item;
                }
                finally { if (stage != null) Clean(stage, created); }
            }
        }

        internal void Remove(string id)
        {
            if (!ValidId(id) || BuiltIn(id)) throw new IOException("不能移除内置键盘或无效的键盘 ID。");
            using (StartWrite())
            {
                string folder = Path.Combine(root, id);
                var files = VerifyManaged(folder, id);
                PrepareBackup(id);
                string retired = Temporary();
                Directory.Move(folder, retired);
                if (!Clean(retired, files))
                    throw new IOException("已从键盘列表移除，部分文件被占用，仍保留在 " + retired);
            }
        }
    }
}
