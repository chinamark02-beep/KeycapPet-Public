using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace Nut65Desk
{
    // Blocking operations run on the gallery's worker thread. URLs supplied by JSON are never used.
    internal sealed class GitHubSource
    {
        const string DefaultTag = "keycappet";
        internal const string PublicRepository = "chinamark02-beep/KeycapPet-Assets";
        internal const string PublicRoot = "https://github.com/" + PublicRepository + "/releases/download/" + DefaultTag + "/";
        const int CatalogLimit = 12 * 1024 * 1024, PackageLimit = 256 * 1024 * 1024;
        const string Login = "https://github.com/login/";
        static readonly HttpClient SharedClient = new HttpClient(new HttpClientHandler {
            AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false,
            SslProtocols = SslProtocols.Tls12
        });

        sealed class Session
        {
            public string Repo { get; set; }
            public string Tag { get; set; }
            public string Client { get; set; }
            public string Token { get; set; }
            public long ExpiresUtc { get; set; }
            internal volatile Dictionary<string, Asset> Assets;
            internal bool Valid { get { return ExpiresUtc == 0 || DateTime.UtcNow.Ticks < ExpiresUtc; } }
            internal string Api { get { return "https://api.github.com/repos/" + Repo; } }
        }
        sealed class RepositoryInfo
        {
            public bool @private { get; set; }
            public string visibility { get; set; }
            public string full_name { get; set; }
        }
        sealed class Release
        {
            public string tag_name { get; set; }
            public bool draft { get; set; }
            public Asset[] assets { get; set; }
        }
        sealed class Asset
        {
            public long id { get; set; }
            public long size { get; set; }
            public string name { get; set; }
            public string state { get; set; }
        }
        sealed class DeviceReply
        {
            public string user_code { get; set; }
            public string device_code { get; set; }
            public string access_token { get; set; }
            public string error { get; set; }
            public int interval { get; set; }
            public int expires_in { get; set; }
        }

        readonly string credentialPath;
        readonly HttpClient client;
        volatile Session current;

        internal string Repository { get { var s = current; return s == null ? "" : s.Repo; } }
        internal string ClientId { get { var s = current; return s == null ? "" : s.Client; } }
        internal string Tag { get { var s = current; return s == null ? DefaultTag : s.Tag; } }
        internal bool Connected { get { var s = current; return s != null && s.Valid; } }
        internal bool HasSavedCredential { get { return File.Exists(credentialPath); } }

        internal GitHubSource(string dataRoot) : this(dataRoot, SharedClient) { }

        internal GitHubSource(string dataRoot, HttpClient transport)
        {
            client = transport;
            credentialPath = Path.Combine(dataRoot, "github.dpapi");
            try
            {
                var file = new FileInfo(credentialPath);
                if (!file.Exists || file.Length > 65536) return;
                byte[] plain = ProtectedData.Unprotect(File.ReadAllBytes(credentialPath), null, DataProtectionScope.CurrentUser);
                try
                {
                    var saved = Parse<Session>(plain);
                    Validate(saved, true);
                    // The former private feed is now public. Never send an old token to it.
                    if (IsPublicFeed(saved.Repo)) return;
                    current = saved;
                }
                finally { Array.Clear(plain, 0, plain.Length); }
            }
            // A damaged file or a copy from another Windows account requires a fresh sign-in.
            catch (CryptographicException) { }
            catch (InvalidDataException) { }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static bool IsPublicFeed(string repo)
        {
            return String.Equals(repo, PublicRepository, StringComparison.OrdinalIgnoreCase);
        }

        static void Validate(Session s, bool authorized)
        {
            if (!Regex.IsMatch(s.Repo ?? "", @"\A[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9_.-]{1,100}\z") ||
                s.Repo.EndsWith("/.") || s.Repo.EndsWith("/.."))
                throw new InvalidDataException("请按 owner/repo 格式填写 GitHub 私有仓库。");
            if (String.IsNullOrEmpty(s.Tag) || s.Tag.Length > 200 || s.Tag.Contains("..") ||
                !Regex.IsMatch(s.Tag, @"\A[A-Za-z0-9_-][A-Za-z0-9_.-]*(/[A-Za-z0-9_-][A-Za-z0-9_.-]*)*\z"))
                throw new InvalidDataException("请检查 Release 标签格式。");
            if (String.IsNullOrEmpty(s.Client))
            {
                if (!Regex.IsMatch(s.Token ?? "", @"\Agithub_pat_[A-Za-z0-9_]{1,512}\z"))
                    throw new InvalidDataException("请填写 GitHub App 的 Client ID，或提供细粒度个人访问令牌。");
            }
            else if (!Regex.IsMatch(s.Client, @"\A[A-Za-z0-9_.-]{1,100}\z") ||
                     (authorized && !Regex.IsMatch(s.Token ?? "", @"\Aghu_[A-Za-z0-9_.~-]{1,8192}\z")))
                throw new InvalidDataException("请检查 GitHub App 的 Client ID 和设备授权。");
        }

        void Save(Session s)
        {
            byte[] plain = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(s));
            byte[] encrypted;
            try { encrypted = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser); }
            finally { Array.Clear(plain, 0, plain.Length); }
            Directory.CreateDirectory(Path.GetDirectoryName(credentialPath));
            string temp = credentialPath + "." + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllBytes(temp, encrypted);
                if (File.Exists(credentialPath)) File.Replace(temp, credentialPath, null);
                else File.Move(temp, credentialPath);
                current = s;
            }
            finally { File.Delete(temp); }
        }

        internal void Forget()
        {
            current = null;
            if (File.Exists(credentialPath)) File.Delete(credentialPath);
        }

        internal void Connect(string repo, string tag, string clientId, string personalToken,
                              Action<string> showUserCode, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var s = new Session {
                Repo = (repo ?? "").Trim(), Tag = String.IsNullOrWhiteSpace(tag) ? DefaultTag : tag.Trim(),
                Client = (clientId ?? "").Trim(), Token = (personalToken ?? "").Trim()
            };
            if (s.Token.Length > 0) s.Client = "";
            Validate(s, false);
            if (IsPublicFeed(s.Repo))
                throw new InvalidDataException("该仓库已内置，请直接选择「公共素材」，无需授权。");
            if (s.Client.Length > 0)
            {
                Authorize(s, showUserCode, ct);
                Validate(s, true);
            }
            CheckPrivate(s, ct);
            ct.ThrowIfCancellationRequested();
            Save(s);
        }

        void Authorize(Session s, Action<string> showUserCode, CancellationToken ct)
        {
            var form = new Dictionary<string, string> { { "client_id", s.Client } };
            var codes = Json<DeviceReply>(Login + "device/code", null, form, ct);
            if (codes.error != null || !Regex.IsMatch(codes.user_code ?? "", @"\A[A-Z0-9]{4}-[A-Z0-9]{4}\z") ||
                String.IsNullOrEmpty(codes.device_code) || codes.expires_in < 1 || codes.expires_in > 3600)
                throw new InvalidDataException("无法获取设备码，请检查 GitHub App 的 Client ID 并启用 Device Flow。");
            var elapsed = Stopwatch.StartNew();
            int interval = codes.interval > 0 ? codes.interval : 5;
            showUserCode(codes.user_code);
            form.Add("device_code", codes.device_code);
            form.Add("grant_type", "urn:ietf:params:oauth:grant-type:device_code");
            while (elapsed.Elapsed.TotalSeconds + interval < codes.expires_in)
            {
                if (ct.WaitHandle.WaitOne(TimeSpan.FromSeconds(interval))) ct.ThrowIfCancellationRequested();
                if (elapsed.Elapsed.TotalSeconds >= codes.expires_in) break;
                var result = Json<DeviceReply>(Login + "oauth/access_token", null, form, ct);
                if (result.error == "authorization_pending") continue;
                if (result.error == "slow_down") { interval = Math.Max(interval + 5, result.interval); continue; }
                if (result.error == "expired_token") break;
                if (result.error == "access_denied") throw new InvalidDataException("已拒绝 GitHub 设备授权。");
                if (result.error != null || String.IsNullOrEmpty(result.access_token))
                    throw new InvalidDataException("GitHub 设备授权失败，请检查应用配置。");
                s.Token = result.access_token;
                if (result.expires_in > 0) s.ExpiresUtc = DateTime.UtcNow.AddSeconds(result.expires_in).Ticks;
                return;
            }
            ct.ThrowIfCancellationRequested();
            throw new InvalidDataException("GitHub 设备码已过期，请重新连接。");
        }

        void CheckPrivate(Session s, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (s == null || !s.Valid) throw new InvalidDataException("请重新连接 GitHub 私有仓库。");
            var repo = Json<RepositoryInfo>(s.Api, s, null, ct);
            if (!repo.@private || (repo.visibility != null && repo.visibility != "private") ||
                !String.Equals(repo.full_name, s.Repo, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("仅支持指定的 GitHub 私有仓库，请检查仓库名和可见性。");
        }

        // The built-in feed always uses anonymous requests, even with a saved private session.
        internal byte[] ReadPublicCatalog(CancellationToken ct, Action<int> progress=null)
        {
            using (var bytes = new MemoryStream())
            {
                Transfer(PublicRoot + "catalog.json", null, null, bytes, CatalogLimit, true, progress, ct, false);
                return bytes.ToArray();
            }
        }

        internal byte[] ReadMaterialCatalog(CancellationToken ct, Action<int> progress=null)
        {
            using(var bytes=new MemoryStream())
            {
                Transfer(PublicRoot+MaterialCatalog.FileName,null,null,bytes,MaterialCatalog.Limit,true,progress,ct,false);
                return bytes.ToArray();
            }
        }

        internal void DownloadPublic(string id, long size, string dest, Action<int> progress, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (!Regex.IsMatch(id ?? "", @"\A[A-Za-z0-9][A-Za-z0-9_-]{0,63}\z") || size < 1 || size > PackageLimit)
                throw new InvalidDataException("公共素材编号或文件大小异常。");
            var output = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try { using (output) Transfer(PublicRoot + id + ".zip", null, null, output, size, true, progress, ct); }
            catch { File.Delete(dest); throw; }
        }

        internal byte[] ReadCatalog(CancellationToken ct, Action<int> progress=null)
        {
            var s = current;
            CheckPrivate(s, ct);
            var release = Json<Release>(s.Api + "/releases/tags/" + Uri.EscapeDataString(s.Tag), s, null, ct);
            if (release.draft || release.tag_name != s.Tag || release.assets == null)
                throw new InvalidDataException("未找到指定标签的已发布版本。");
            var assets = new Dictionary<string, Asset>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in release.assets)
            {
                if (file == null || file.state != "uploaded" || file.id <= 0 || String.IsNullOrEmpty(file.name)) continue;
                if (assets.ContainsKey(file.name)) throw new InvalidDataException("Release 中存在重名附件。");
                assets.Add(file.name, file);
            }
            Asset catalog;
            if (!assets.TryGetValue("catalog.json", out catalog) || catalog.size < 1 || catalog.size > CatalogLimit)
                throw new InvalidDataException("请在 Release 上传不超过 12 MiB 的 catalog.json。");
            using (var bytes = new MemoryStream())
            {
                ReadAsset(s, catalog, bytes, progress, ct);
                s.Assets = assets;
                return bytes.ToArray();
            }
        }

        internal void Download(string id, long size, string dest, Action<int> progress, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var s = current;
            var assets = s == null ? null : s.Assets;
            Asset zip;
            if (!Regex.IsMatch(id ?? "", @"\A[A-Za-z0-9][A-Za-z0-9_-]{0,63}\z") ||
                assets == null || !assets.TryGetValue(id + ".zip", out zip) ||
                size < 1 || size > PackageLimit || zip.size != size)
                throw new InvalidDataException("未找到与目录匹配的 ZIP 附件，请重新同步。");
            CheckPrivate(s, ct);
            var output = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try { using (output) ReadAsset(s, zip, output, progress, ct); }
            catch { File.Delete(dest); throw; }
        }

        void ReadAsset(Session s, Asset asset, Stream output, Action<int> progress, CancellationToken ct)
        {
            string url = s.Api + "/releases/assets/" + asset.id.ToString(CultureInfo.InvariantCulture);
            Transfer(url, s, null, output, asset.size, true, progress, ct);
        }

        static T Parse<T>(byte[] data) where T : class
        {
            try
            {
                var json = new JavaScriptSerializer { MaxJsonLength = CatalogLimit, RecursionLimit = 40 };
                T result = json.Deserialize<T>(Encoding.UTF8.GetString(data));
                if (result != null) return result;
            }
            catch (Exception) { } // Serializer errors may include the response or credentials.
            throw new InvalidDataException("GitHub 返回的数据格式异常。");
        }

        T Json<T>(string url, Session s, Dictionary<string, string> form, CancellationToken ct) where T : class
        {
            using (var bytes = new MemoryStream())
            {
                Transfer(url, s, form, bytes, form == null ? CatalogLimit : 65536, false, null, ct);
                return Parse<T>(bytes.ToArray());
            }
        }

        static bool TrustedAssetHost(Uri location)
        {
            if (location == null || !location.IsAbsoluteUri || location.Scheme != "https" ||
                location.Port != 443 || location.UserInfo.Length != 0 || location.Fragment.Length != 0) return false;
            string host = location.IdnHost.ToLowerInvariant();
            return host == "release-assets.githubusercontent.com" || host == "objects.githubusercontent.com" ||
                   host == "github-releases.githubusercontent.com";
        }

        static void CopyBody(HttpResponseMessage response, Stream output, long limit, bool exact,
                             Action<int> progress, CancellationToken cancel)
        {
            long? length = response.Content.Headers.ContentLength;
            if (length > limit || (exact && length.HasValue && length != limit))
                throw new InvalidDataException("GitHub 附件大小与预期不符。");
            // Framework network streams may ignore the token after the headers arrive.
            using (cancel.Register(response.Dispose))
            using (var input = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
            {
                var buffer = new byte[65536];
                long total = 0;
                int last = -1, read;
                while ((read = input.ReadAsync(buffer, 0, buffer.Length, cancel).GetAwaiter().GetResult()) > 0)
                {
                    cancel.ThrowIfCancellationRequested();
                    total += read;
                    if (total > limit) throw new InvalidDataException("GitHub 返回的数据超过大小限制。");
                    output.Write(buffer, 0, read);
                    long size = exact ? limit : length.GetValueOrDefault();
                    int percent = size>0 ? (int)(100 * total / size) : -1;
                    if (progress != null && percent != last && percent < 100) progress(last = percent);
                }
                cancel.ThrowIfCancellationRequested();
                if (exact && total != limit) throw new InvalidDataException("GitHub 附件下载不完整。");
                if (progress != null) progress(100);
                cancel.ThrowIfCancellationRequested();
            }
        }

        void Transfer(string url, Session s, Dictionary<string, string> form, Stream output, long limit,
                      bool asset, Action<int> progress, CancellationToken ct, bool exactSize = true)
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                timeout.CancelAfter(TimeSpan.FromMinutes(asset && exactSize ? 10 : 1));
                var cancel = timeout.Token;
                try
                {
                    var uri = new Uri(url);
                    for (int hop = 0; ; ++hop)
                    using (var request = new HttpRequestMessage(form == null ? HttpMethod.Get : HttpMethod.Post, uri))
                    {
                        request.Headers.UserAgent.ParseAdd("KeycapPet-Gallery/1.0");
                        // A new release can reuse the same catalog and ZIP names.
                        if (asset && s==null)
                            request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
                        request.Headers.Accept.ParseAdd(asset ? "application/octet-stream" :
                            (form == null ? "application/vnd.github+json" : "application/json"));
                        if (form != null) request.Content = new FormUrlEncodedContent(form);
                        if (s != null && hop == 0)
                        {
                            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", s.Token);
                            request.Headers.Add("X-GitHub-Api-Version", "2026-03-10");
                        }
                        using (var response = client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel)
                                                    .GetAwaiter().GetResult())
                        {
                            int status = (int)response.StatusCode;
                            if (asset && (status == 302 || status == 303 || status == 307 || status == 308))
                            {
                                uri = response.Headers.Location;
                                if (hop >= 3 || !TrustedAssetHost(uri))
                                    throw new InvalidDataException("已拒绝不受信任的 GitHub 附件跳转。");
                                continue; // Fresh request, no credentials or cookies on the signed download URL.
                            }
                            if (asset && s == null && (status == 401 || status == 403 || status == 404))
                                throw new InvalidDataException("暂时无法读取公共素材，请稍后刷新。");
                            if (status == 401)
                            {
                                if (s != null && s == current && hop == 0)
                                {
                                    s.ExpiresUtc = 1;
                                    File.Delete(credentialPath);
                                }
                                throw new InvalidDataException("GitHub 授权失效，请重新连接。");
                            }
                            if (status == 403 || status == 404)
                                throw new InvalidDataException("无法访问 GitHub，请检查私有仓库、Release 标签和 Contents 读取权限。");
                            if (status != 200 && !(form != null && status == 400))
                                throw new InvalidDataException("GitHub 请求失败，HTTP " + status + "。");
                            CopyBody(response, output, limit, asset && exactSize, progress, cancel);
                            return;
                        }
                    }
                }
                catch (InvalidDataException) { throw; }
                catch (Exception)
                {
                    // Do not expose transport exceptions containing signed URLs or authorization data.
                    ct.ThrowIfCancellationRequested();
                    throw new IOException("GitHub 传输中断，请检查网络连接和可用磁盘空间。");
                }
            }
        }
    }
}
