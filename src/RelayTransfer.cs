using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Globalization;
using System.Text.RegularExpressions;

namespace TdlGui
{
    public static partial class VpsRelayEngine
    {
        const int BlockSize = 1024 * 1024;
        static string Hex(byte[] bytes) { return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant(); }
        internal static string Key(string text)
        {
            using (var sha = SHA256.Create()) return Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(text)));
        }
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileEx(string existing, string destination, int flags);

        internal static void SaveAtomic(string path, string text)
        {
            // Same-volume rename avoids ReplaceFile's additional ACL merge permissions.
            string tmp = path + "." + Guid.NewGuid().ToString("N");
            try
            {
                byte[] bytes = new UTF8Encoding(false).GetBytes(text);
                using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                const int ReplaceExisting = 1, WriteThrough = 8;
                if (!MoveFileEx(tmp, path, ReplaceExisting | WriteThrough))
                    throw new IOException("无法原子保存 " + path, new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error()));
            }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
        static HttpWebRequest Request(string url, string token, string method)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Proxy = null;
            req.AllowAutoRedirect = false;
            req.ServicePoint.UseNagleAlgorithm = false;
            req.Method = method;
            req.Timeout = method == "GET" ? 30000 : 600000;
            req.ReadWriteTimeout = 30000;
            req.ServicePoint.ConnectionLimit = 64;
            if (!string.IsNullOrEmpty(token)) req.Headers["Authorization"] = "Bearer " + token;
            return req;
        }
        public static void DeleteVerified(string url, string token, string digest)
        {
            var req = Request(url, token, "DELETE");
            req.Headers["X-Content-SHA256"] = digest;
            using (var resp = (HttpWebResponse)req.GetResponse())
                if (resp.StatusCode != HttpStatusCode.NoContent) throw new IOException("远端未确认清理");
        }
        static string Publish(string part, string dest)
        {
            for (int n = 0; ; n++)
            {
                string path = n == 0 ? dest : Path.Combine(Path.GetDirectoryName(dest),
                    Path.GetFileNameWithoutExtension(dest) + " (" + n + ")" + Path.GetExtension(dest));
                if (Directory.Exists(path) || File.Exists(path)) continue;
                try { File.Move(part, path); return path; }
                catch (IOException) { if (!File.Exists(path) && !Directory.Exists(path)) throw; }
            }
        }
        public static string DownloadHttpRangeParallel(string url, string token, string destination,
            long known, int threads, Func<bool> cancelled, Action<long,long,double> progress,
            Action<string> verified = null)
        {
            Action check = delegate { if (cancelled != null && cancelled()) throw new OperationCanceledException(); };
            check();
            string digest = null;
            long size = known > 0 ? known : -1;
            bool ranges = false;
            var head = Request(url, token, "HEAD");
            using (var abort = new Timer(delegate { if (cancelled != null && cancelled()) head.Abort(); }, null, 250, 250))
            try
            {
                using (var resp = (HttpWebResponse)head.GetResponse())
                {
                    if (resp.StatusCode != HttpStatusCode.OK) throw new InvalidDataException("HEAD 响应异常");
                    if (resp.ContentLength >= 0)
                    {
                        if (size >= 0 && size != resp.ContentLength) throw new InvalidDataException("远端文件大小已变化");
                        size = resp.ContentLength;
                    }
                    ranges = string.Equals(resp.Headers["Accept-Ranges"], "bytes", StringComparison.OrdinalIgnoreCase);
                    digest = resp.Headers["X-Content-SHA256"];
                }
            }
            catch (WebException e)
            {
                check();
                using (var r = e.Response as HttpWebResponse)
                    if (verified != null || r == null || (r.StatusCode != HttpStatusCode.MethodNotAllowed && r.StatusCode != HttpStatusCode.NotImplemented)) throw;
            }
            if (verified != null && !Regex.IsMatch(digest ?? "", @"\A[a-f0-9]{64}\z")) throw new InvalidDataException("缺少远端 SHA-256，已停止回传");
            bool resume = verified != null && size > 0 && ranges;
            bool split = ranges && size > 0 && (resume || (threads > 1 && size >= 2097152));
            destination = Path.GetFullPath(destination);
            string dir = Path.GetDirectoryName(destination);
            Directory.CreateDirectory(dir);
            string id = resume ? Key(destination + "|" + size + "|" + digest + "|" + BlockSize) : Guid.NewGuid().ToString("N");
            string part = Path.Combine(dir, ".tdl-" + id + ".part");
            string map = part + ".map";
            const int block = BlockSize;
            int count = split ? checked((int)((size + block - 1) / block)) : 1;
            long done = 0, received = 0, last = -200;
            var sw = Stopwatch.StartNew();
            object gate = new object();
            bool hasCheckpoint = resume && File.Exists(map);
            using (var lease = new FileStream(part + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
            try
            {
                byte[] flags = new byte[count];
                if (resume && File.Exists(part) && new FileInfo(part).Length == size && File.Exists(map) && new FileInfo(map).Length == count)
                    flags = File.ReadAllBytes(map);
                using (var output = new FileStream(part, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
                using (var state = new FileStream(map, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    output.SetLength(split ? size : 0);
                    state.Write(flags, 0, count);
                    state.Flush(true);
                    for (int j = 0; j < count; j++) if (flags[j] == 1) done += Math.Min(block, size - (long)j * block);
                    hasCheckpoint = done > 0;
                    if (progress != null) progress(done, size, 0);
                    var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Min(32, Math.Max(1, threads)) };
                    try
                    {
                        Parallel.For(0, count, options, delegate(int i, ParallelLoopState loop)
                        {
                            check();
                            if (flags[i] == 1 || loop.IsExceptional) return;
                            long start = (long)i * block;
                            long length = split ? Math.Min(block, size - start) : size;
                            var buf = new byte[split ? (int)length : 131072];
                            for (int attempt = 0; ; attempt++)
                            {
                                long pos = 0;
                                try
                                {
                                    var req = Request(url, token, "GET");
                                    req.ConnectionGroupName = id;
                                    if (split) req.AddRange(start, start + length - 1);
                                    using (var response = (HttpWebResponse)req.GetResponse())
                                    using (var stream = response.GetResponseStream())
                                    {
                                        string expected = string.Format(CultureInfo.InvariantCulture, "bytes {0}-{1}/{2}", start, start + length - 1, size);
                                        if (split && (response.StatusCode != HttpStatusCode.PartialContent || !string.Equals(response.Headers["Content-Range"], expected, StringComparison.OrdinalIgnoreCase)))
                                            throw new InvalidDataException("分块响应错误，期望 206 " + expected);
                                        if (!split && response.StatusCode != HttpStatusCode.OK) throw new InvalidDataException("整文件响应异常");
                                        if (length < 0) length = response.ContentLength;
                                        if (length < 0 || (response.ContentLength >= 0 && response.ContentLength != length)) throw new InvalidDataException("响应长度异常");

                                        while (pos < length)
                                        {
                                            check();
                                            if (loop.IsExceptional) return;
                                            int n = stream.Read(buf, split ? (int)pos : 0, (int)Math.Min(131072, length - pos));
                                            if (n == 0) throw new EndOfStreamException("回传提前中断");
                                            lock (gate)
                                            {
                                                if (!split) output.Write(buf, 0, n);
                                                pos += n; done += n; received += n;
                                                if (progress != null && sw.ElapsedMilliseconds - last >= 160)
                                                {
                                                    last = sw.ElapsedMilliseconds;
                                                    progress(done, size, received / Math.Max(.05, sw.Elapsed.TotalSeconds));
                                                }
                                            }
                                        }
                                        if (response.ContentLength < 0 && stream.ReadByte() != -1) throw new InvalidDataException("响应超出请求范围");
                                    }
                                    break;
                                }
                                catch (Exception ex)
                                {
                                    check();
                                    var web = ex as WebException;
                                    if (web != null && web.Response != null) web.Response.Close();
                                    if (!split || attempt >= 2 || (web == null && !(ex is IOException)) ||
                                        (web != null && web.Status == WebExceptionStatus.ProtocolError)) throw;
                                    System.Diagnostics.Trace.WriteLine("retry offset=" + start + " received=" + pos + " " + ex.Message);
                                    lock (gate) done -= pos;
                                    Thread.Sleep(250 * (attempt + 1));
                                    check();
                                }
                            }
                            if (split) lock (gate)
                            {
                                check();
                                output.Position = start;
                                output.Write(buf, 0, buf.Length);
                                if (!resume) return;
                                // Persist data before advertising this block as complete.
                                output.Flush(true);
                                state.Position = i;
                                state.WriteByte(1);
                                state.Flush(true);
                                hasCheckpoint = true;
                            }
                        });
                    }
                    catch (AggregateException e) { check(); throw new IOException(e.Flatten().InnerExceptions[0].Message, e.Flatten().InnerExceptions[0]); }
                    output.Flush(true);
                    if (done != output.Length || (size >= 0 && size != done)) throw new InvalidDataException("回传大小不符");
                }
                check();
                if (verified != null)
                {
                    using (var sha = SHA256.Create())
                    using (var input = File.OpenRead(part))
                    {
                        var buf = new byte[262144];
                        int n;
                        while ((n = input.Read(buf, 0, buf.Length)) > 0) { check(); sha.TransformBlock(buf, 0, n, buf, 0); }
                        sha.TransformFinalBlock(buf, 0, 0);
                        if (Hex(sha.Hash) != digest)
                        {
                            hasCheckpoint = false;
                            File.Delete(map);
                            throw new InvalidDataException("SHA-256 校验失败，已保留远端原件，下次重新回传");
                        }
                    }
                }
                check();
                string saved = Publish(part, destination);
                if (verified != null) verified(digest);
                if (progress != null) progress(done, done, 0);
                return saved;
            }
            finally
            {
                head.ServicePoint.CloseConnectionGroup(id);
                if (!hasCheckpoint || !File.Exists(part))
                {
                    try { File.Delete(map); if (!hasCheckpoint) File.Delete(part); } catch (IOException) { }
                }
            }
        }
    }
}
