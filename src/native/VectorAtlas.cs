using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Xml;

namespace Nut65Desk
{
    // Rasterization happens once for each window size, outside the live keystroke path.
    internal sealed class VectorAtlas
    {
        private readonly XmlDocument document;
        private readonly string executable;

        public VectorAtlas(string path, BoardLayout layout, string renderer)
        {
            executable = renderer;
            if (!File.Exists(executable)) throw new FileNotFoundException("缺少桌宠矢量渲染器。", executable);
            document = new XmlDocument { XmlResolver = null };
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using (var reader = XmlReader.Create(path, settings)) document.Load(reader);
            var root = document.DocumentElement;
            string expected = String.Format(CultureInfo.InvariantCulture, "0 0 {0} {1}",
                layout.width, checked(layout.height * layout.frames));
            if (root == null || root.LocalName != "svg" || root.GetAttribute("viewBox") != expected)
                throw new InvalidDataException("矢量画板尺寸与键盘布局不匹配。");
        }

        public Bitmap Render(int width, int height)
        {
            // Requested pixel sizes can round each frame height independently. Set the
            // viewport before rendering so all seven frame boundaries land on integers.
            var root = document.DocumentElement;
            root.SetAttribute("width", width.ToString(CultureInfo.InvariantCulture));
            root.SetAttribute("height", height.ToString(CultureInfo.InvariantCulture));
            root.SetAttribute("preserveAspectRatio", "none");
            var start = new ProcessStartInfo(executable, "--skip-system-fonts - -c")
            {
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            using (var pngBytes = new MemoryStream())
            using (Process process = Process.Start(start))
            {
                Task output = process.StandardOutput.BaseStream.CopyToAsync(pngBytes);
                Task<string> errors = process.StandardError.ReadToEndAsync();
                try
                {
                    using (var input = process.StandardInput.BaseStream)
                    using (var writer = XmlWriter.Create(input, new XmlWriterSettings { Encoding = new UTF8Encoding(false) }))
                        document.Save(writer);
                    if (!process.WaitForExit(60000)) throw new TimeoutException("矢量键盘绘制超时。");
                    output.GetAwaiter().GetResult();
                    string message = errors.GetAwaiter().GetResult();
                    if (process.ExitCode != 0) throw new InvalidDataException("矢量键盘绘制失败。" + message);
                    pngBytes.Position = 0;
                    using (var decoded = new Bitmap(pngBytes))
                    {
                        if (decoded.Width != width || decoded.Height != height)
                            throw new InvalidDataException("渲染器输出的像素尺寸不正确。");
                        return decoded.Clone(new Rectangle(0, 0, width, height), PixelFormat.Format32bppPArgb);
                    }
                }
                finally
                {
                    if (!process.HasExited)
                    {
                        process.Kill();
                        process.WaitForExit();
                    }
                }
            }
        }
    }
}
