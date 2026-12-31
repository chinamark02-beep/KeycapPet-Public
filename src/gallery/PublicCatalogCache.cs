using System;
using System.IO;
using System.Threading;

namespace Nut65Desk
{
    // Only anonymous public listings are cached. ZIPs still require the catalog hash
    // and normal package validation. A bad cache must not block a network refresh.
    internal static class PublicCatalogCache
    {
        private const string FileName = "public-catalog-v1.json";

        internal static Listing[] Read(string directory)
        {
            try
            {
                using (var file = File.OpenRead(Path.Combine(directory, FileName)))
                {
                    long length = file.Length;
                    if (length < 1 || length > Catalog.ByteLimit) return null;
                    using (var reader = new BinaryReader(file))
                        return Catalog.Parse(reader.ReadBytes((int)length));
                }
            }
            catch (Exception) { return null; }
        }

        internal static Listing[] Refresh(GitHubSource github, string directory, CancellationToken token, Action<int> progress=null)
        {
            byte[] bytes = github.ReadPublicCatalog(token,progress);
            token.ThrowIfCancellationRequested();
            var next = Catalog.Parse(bytes);
            token.ThrowIfCancellationRequested();
            string dest = Path.Combine(directory, FileName);
            string temp = dest + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temp, bytes);
                token.ThrowIfCancellationRequested();
                if (File.Exists(dest)) File.Replace(temp, dest, null);
                else File.Move(temp, dest);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            finally
            {
                try { File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return next;
        }
    }
}
