using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyProduct("Keycap Pet")]
[assembly: AssemblyTitle("键盘桌宠安装程序")]
[assembly: AssemblyCompany("Keycap Pet")]
[assembly: AssemblyVersion(BuildInfo.Version)]
[assembly: AssemblyFileVersion(BuildInfo.Version)]

internal static class Setup
{
    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    private static extern int MsiQueryProductState(string productCode);

    private static string Hash(Stream stream)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    private static bool ValidCache(string path)
    {
        if (!File.Exists(path)) return false;
        using (var stream = File.OpenRead(path)) return Hash(stream) == BuildInfo.MsiHash;
    }

    private static void WriteCache(string path)
    {
        if (ValidCache(path)) return;
        string dir = Path.GetDirectoryName(path);
        Directory.CreateDirectory(dir);
        string temp = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var embedded = Assembly.GetExecutingAssembly().GetManifestResourceStream("KeycapPet.msi"))
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                embedded.CopyTo(output);
            if (!ValidCache(temp)) throw new InvalidDataException("安装数据校验失败。");
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static int Install(bool quiet)
    {
        bool installed = MsiQueryProductState(BuildInfo.Product) == 5;
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string dir = String.IsNullOrEmpty(BuildInfo.CacheOverride) ?
            Path.Combine(root, "KeycapPet", "InstallerCache") : BuildInfo.CacheOverride;
        string cache = Path.Combine(dir, BuildInfo.CacheName);
        if (!quiet)
        {
            string question = installed ? "修复当前版本的键盘桌宠？" :
                "为当前 Windows 用户安装键盘桌宠？\n桌面和开始菜单都将添加快捷方式。";
            if (MessageBox.Show(question, "键盘桌宠 · " + BuildInfo.Version,
                MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return 1602;
        }
        bool created = !File.Exists(cache);
        WriteCache(cache);
        int code;
        try
        {
            string system = Environment.GetFolderPath(Environment.SpecialFolder.System);
            string args = (installed ? "/fvomus " : "/i ") + "\"" + cache + "\" " +
                (quiet ? "/qn" : "/passive") + " /norestart";
            var start = new ProcessStartInfo(Path.Combine(system, "msiexec.exe"), args) { UseShellExecute = false };
            using (var process = Process.Start(start)) { process.WaitForExit(); code = process.ExitCode; }
        }
        catch { if (created && File.Exists(cache)) File.Delete(cache); throw; }
        if (code != 0 && code != 3010)
        {
            if (created && File.Exists(cache)) File.Delete(cache);
            if (!quiet && code != 1602)
                MessageBox.Show("Windows Installer 返回 " + code + "。\n" + new Win32Exception(code).Message,
                    "键盘桌宠安装", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        else if (!quiet)
        {
            string text = code == 3010 ? "安装完成。重新启动 Windows 后即可使用更新。" :
                "安装完成。双击桌面上的“键盘桌宠”即可打开。";
            MessageBox.Show(text, "键盘桌宠", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        return code;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        bool quiet = Array.Exists(args, s => String.Equals(s, "/quiet", StringComparison.OrdinalIgnoreCase));
        try
        {
            using (var mutex = new Mutex(false, @"Local\KeycapPet.Setup." + BuildInfo.Product))
            {
                bool acquired;
                try { acquired = mutex.WaitOne(0); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired) return 1618;
                try { return Install(quiet); }
                finally { mutex.ReleaseMutex(); }
            }
        }
        catch (Exception ex)
        {
            if (!quiet) MessageBox.Show(ex.Message, "键盘桌宠安装", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1603;
        }
    }
}
