using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace TdlGui
{
    public class VpsEnvReport
    {
        public bool Connected;
        public string Arch = "";
        public string TdlnPath = "";
        public string TdlnVersion = "";
        public bool HasPython3;
        public string DiskAvail = "";
        public string MemAvail = "";
        public string Error = "";
    }

    public static class VpsRelayEngine
    {
        // Minimal Python 3 threaded HTTP server bound strictly to 127.0.0.1 with Bearer auth + HTTP Range (206).
        private const string RemoteRangeServerPy =
@"import os, sys, urllib.parse
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

BASE_DIR = os.path.realpath(sys.argv[1])
PORT = int(sys.argv[2])
TOKEN = sys.argv[3]

class H(BaseHTTPRequestHandler):
    def log_message(self, fmt, *args): pass
    def _auth(self):
        return self.headers.get('Authorization') == 'Bearer ' + TOKEN
    def _resolve(self):
        u = urllib.parse.urlparse(self.path)
        qs = urllib.parse.parse_qs(u.query)
        rel = qs.get('f', [''])[0]
        if not rel:
            return None
        cand = rel if os.path.isabs(rel) else os.path.join(BASE_DIR, rel)
        full = os.path.realpath(cand)
        if not (full == BASE_DIR or full.startswith(BASE_DIR + os.sep)):
            return None
        if not os.path.isfile(full):
            return None
        return full
    def do_HEAD(self):
        if not self._auth(): self.send_error(401); return
        full = self._resolve()
        if not full: self.send_error(404); return
        sz = os.path.getsize(full)
        self.send_response(200)
        self.send_header('Content-Length', str(sz))
        self.send_header('Accept-Ranges', 'bytes')
        self.end_headers()
    def do_GET(self):
        if not self._auth(): self.send_error(401); return
        full = self._resolve()
        if not full: self.send_error(404); return
        sz = os.path.getsize(full)
        rng = self.headers.get('Range')
        start, end = 0, sz - 1
        code = 200
        if rng and rng.startswith('bytes='):
            part = rng[6:].split(',')[0].strip()
            a, b = part.split('-', 1)
            if a: start = int(a)
            if b: end = int(b)
            if end >= sz: end = sz - 1
            if start > end or start < 0:
                self.send_error(416); return
            code = 206
        length = (end - start + 1) if sz > 0 else 0
        self.send_response(code)
        self.send_header('Content-Type', 'application/octet-stream')
        self.send_header('Accept-Ranges', 'bytes')
        self.send_header('Content-Length', str(length))
        if code == 206:
            self.send_header('Content-Range', 'bytes %d-%d/%d' % (start, end, sz))
        self.end_headers()
        if length == 0: return
        with open(full, 'rb') as fp:
            fp.seek(start)
            rem = length
            while rem > 0:
                chunk = fp.read(min(262144, rem))
                if not chunk: break
                self.wfile.write(chunk)
                rem -= len(chunk)

srv = ThreadingHTTPServer(('127.0.0.1', PORT), H)
print('READY', flush=True)
srv.serve_forever()
";

        public static string FindSshExe()
        {
            string sysOpenSsh = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"OpenSSH\ssh.exe");
            if (File.Exists(sysOpenSsh)) return sysOpenSsh;
            string sysNative = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Sysnative\OpenSSH\ssh.exe");
            if (File.Exists(sysNative)) return sysNative;
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in pathEnv.Split(';'))
            {
                if (string.IsNullOrEmpty(dir)) continue;
                string p = Path.Combine(dir.Trim(), "ssh.exe");
                if (File.Exists(p)) return p;
            }
            return null;
        }

        public static string FindSshKeygenExe()
        {
            string ssh = FindSshExe();
            if (!string.IsNullOrEmpty(ssh))
            {
                string kg = Path.Combine(Path.GetDirectoryName(ssh), "ssh-keygen.exe");
                if (File.Exists(kg)) return kg;
            }
            return "ssh-keygen.exe";
        }

        public static string ShellQuote(string s)
        {
            if (s == null) return "''";
            return "'" + s.Replace("'", "'\"'\"'") + "'";
        }

        public static string GenerateToken(int byteLen)
        {
            byte[] buf = new byte[byteLen];
            using (var rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(buf);
            }
            var sb = new StringBuilder(byteLen * 2);
            for (int i = 0; i < buf.Length; i++) sb.Append(buf[i].ToString("x2"));
            return sb.ToString();
        }

        public static int AllocateFreeLocalPort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        public static string BuildSshArgs(VpsProfile p, bool batchMode, int localForwardPort, int remoteForwardPort, string remoteCommand)
        {
            var sb = new StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture, "-p {0}", p.Port > 0 ? p.Port : 22);
            sb.Append(" -o StrictHostKeyChecking=accept-new");
            sb.Append(" -o ServerAliveInterval=15 -o ServerAliveCountMax=3");
            sb.Append(" -o ConnectTimeout=12");
            if (batchMode)
            {
                sb.Append(" -o BatchMode=yes");
            }
            if (!string.IsNullOrEmpty(p.KeyPath) && File.Exists(p.KeyPath.Trim()))
            {
                sb.Append(" -i ").Append(FormatUtil.QuoteArg(p.KeyPath.Trim()));
            }
            if (localForwardPort > 0 && remoteForwardPort > 0)
            {
                sb.AppendFormat(CultureInfo.InvariantCulture, " -L 127.0.0.1:{0}:127.0.0.1:{1}", localForwardPort, remoteForwardPort);
            }
            string user = string.IsNullOrEmpty(p.User) ? "root" : p.User.Trim();
            sb.Append(" ").Append(user).Append("@").Append(p.Host.Trim());
            if (!string.IsNullOrEmpty(remoteCommand))
            {
                sb.Append(" ").Append(FormatUtil.QuoteArg(remoteCommand));
            }
            return sb.ToString();
        }

        public static string WrapRemotePathEnv(string cmd)
        {
            // Avoid double quotes here so cmd.exe /k wrapping interactive SSH commands never breaks quoting
            return "export PATH=$HOME/.local/bin:/usr/local/bin:$PATH; " + cmd;
        }

        public static string BuildRemoteTdlnDownloadCommand(VpsProfile p, AppSettings cfg, List<string> urls, string remoteJobDir)
        {
            var sb = new StringBuilder();
            sb.Append("mkdir -p ").Append(ShellQuote(remoteJobDir)).Append(" && ");
            sb.Append("tdln --no-color");
            if (!string.IsNullOrEmpty(cfg.Namespace) && cfg.Namespace != "default")
            {
                sb.Append(" -n ").Append(ShellQuote(cfg.Namespace));
            }
            sb.AppendFormat(CultureInfo.InvariantCulture, " -t {0} -l {1} --pool {2} -s 524288",
                Math.Max(1, p.RemoteThreads), Math.Max(1, p.RemoteLimit), Math.Max(1, p.RemotePool));
            if (cfg.KeepOrigName)
            {
                sb.Append(" --template '{{ filenamify .FileName }}'");
            }
            sb.Append(" dl --progress-jsonl --jsonl --json-errors");
            foreach (string u in urls)
            {
                sb.Append(" -u ").Append(ShellQuote(u));
            }
            sb.Append(" -d ").Append(ShellQuote(remoteJobDir));
            if (cfg.Group) sb.Append(" --group");
            if (cfg.SkipSame) sb.Append(" --skip-same");
            if (cfg.RewriteExt) sb.Append(" --rewrite-ext");
            if (cfg.Desc) sb.Append(" --desc");
            if (cfg.Takeout) sb.Append(" --takeout");
            if (cfg.Overwrite) sb.Append(" --overwrite");
            return WrapRemotePathEnv(sb.ToString());
        }

        public static string BuildRemoteTdlnServeCommand(VpsProfile p, AppSettings cfg, List<string> urls, int remotePort)
        {
            var sb = new StringBuilder();
            sb.Append("tdln --no-color");
            if (!string.IsNullOrEmpty(cfg.Namespace) && cfg.Namespace != "default")
            {
                sb.Append(" -n ").Append(ShellQuote(cfg.Namespace));
            }
            sb.AppendFormat(CultureInfo.InvariantCulture, " -t {0} --pool {1} -s 524288",
                Math.Max(1, p.RemoteThreads), Math.Max(1, p.RemotePool));
            sb.AppendFormat(CultureInfo.InvariantCulture, " dl --serve --port {0} --json --json-errors", remotePort);
            foreach (string u in urls)
            {
                sb.Append(" -u ").Append(ShellQuote(u));
            }
            if (cfg.Takeout) sb.Append(" --takeout");
            return WrapRemotePathEnv(sb.ToString());
        }

        public static string BuildRemoteRangeServerCommand(string remoteJobDir, int remotePort, string token)
        {
            string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(RemoteRangeServerPy));
            return string.Format(
                CultureInfo.InvariantCulture,
                "python3 -c \"import base64,sys; exec(base64.b64decode('{0}').decode('utf-8'))\" {1} {2} {3}",
                b64,
                ShellQuote(remoteJobDir),
                remotePort,
                ShellQuote(token));
        }

        public static VpsEnvReport CheckRemoteEnv(VpsProfile p)
        {
            var rep = new VpsEnvReport();
            string ssh = FindSshExe();
            if (string.IsNullOrEmpty(ssh))
            {
                rep.Error = "未找到 Windows 内置 ssh.exe（OpenSSH 客户端）。";
                return rep;
            }
            if (string.IsNullOrEmpty(p.Host))
            {
                rep.Error = "请先填写 VPS 主机 IP 或域名。";
                return rep;
            }

            string probeCmd = WrapRemotePathEnv(
                "echo ARCH=$(uname -m); " +
                "TDLN=$(command -v tdln 2>/dev/null || true); echo TDLN=$TDLN; " +
                "if [ -n \"$TDLN\" ]; then echo VER=$($TDLN version --no-animation --no-color 2>/dev/null | head -n 1); fi; " +
                "if command -v python3 >/dev/null 2>&1; then echo PY3=1; else echo PY3=0; fi; " +
                "echo DISK=$(df -h / | awk 'NR==2{print $4 \"/\" $2}'); " +
                "echo MEM=$(free -m | awk '/Mem:/{print $7 \"MB/\" $2 \"MB\"}')");

            string args = BuildSshArgs(p, true, 0, 0, probeCmd);
            var res = EngineAdapter.RunCapture(ssh, args, AppDomain.CurrentDomain.BaseDirectory, 15000);
            if (res.ExitCode != 0)
            {
                string err = EngineAdapter.ExtractErrorText(res);
                if (err.IndexOf("Permission denied", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    err = "SSH 免密认证失败（Permission denied）。请先点击「一键配免密公钥」或指定正确的 SSH 私钥文件。";
                }
                rep.Error = err;
                return rep;
            }

            rep.Connected = true;
            foreach (string raw in (res.StdOut ?? "").Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int idx = raw.IndexOf('=');
                if (idx <= 0) continue;
                string k = raw.Substring(0, idx).Trim();
                string v = raw.Substring(idx + 1).Trim();
                if (k == "ARCH") rep.Arch = v;
                else if (k == "TDLN") rep.TdlnPath = v;
                else if (k == "VER") rep.TdlnVersion = v.Replace("Version:", "").Trim();
                else if (k == "PY3") rep.HasPython3 = (v == "1");
                else if (k == "DISK") rep.DiskAvail = v;
                else if (k == "MEM") rep.MemAvail = v;
            }
            return rep;
        }

        public static bool CleanupRemoteFile(VpsProfile p, string remotePath, out string err)
        {
            err = "";
            string ssh = FindSshExe();
            if (string.IsNullOrEmpty(ssh) || string.IsNullOrEmpty(remotePath)) return false;
            string cmd = "rm -f -- " + ShellQuote(remotePath);
            var r = EngineAdapter.RunCapture(ssh, BuildSshArgs(p, true, 0, 0, cmd), AppDomain.CurrentDomain.BaseDirectory, 12000);
            if (r.ExitCode != 0)
            {
                err = EngineAdapter.ExtractErrorText(r);
                return false;
            }
            return true;
        }

        public static void CleanupRemoteEmptyDir(VpsProfile p, string remoteDir)
        {
            string ssh = FindSshExe();
            if (string.IsNullOrEmpty(ssh) || string.IsNullOrEmpty(remoteDir)) return;
            string cmd = "rmdir -- " + ShellQuote(remoteDir) + " 2>/dev/null || true";
            EngineAdapter.RunCapture(ssh, BuildSshArgs(p, true, 0, 0, cmd), AppDomain.CurrentDomain.BaseDirectory, 8000);
        }

        /// <summary>
        /// Multi-threaded HTTP Range downloader for pulling files from localhost SSH tunnel
        /// (never uses system proxy). Writes to .part then renames on byte-size verification.
        /// </summary>
        public static void DownloadHttpRangeParallel(
            string url,
            string bearerToken,
            string finalDestPath,
            long knownTotalBytes,
            int threads,
            Func<bool> isCancelled,
            Action<long, long, double> onProgress)
        {
            ServicePointManager.DefaultConnectionLimit = Math.Max(ServicePointManager.DefaultConnectionLimit, 64);

            long totalBytes = knownTotalBytes;
            bool supportsRanges = false;

            // Probe Content-Length and Accept-Ranges via HEAD
            try
            {
                var head = (HttpWebRequest)WebRequest.Create(url);
                head.Method = "HEAD";
                head.Proxy = null;
                head.Timeout = 15000;
                if (!string.IsNullOrEmpty(bearerToken))
                    head.Headers["Authorization"] = "Bearer " + bearerToken;
                using (var resp = (HttpWebResponse)head.GetResponse())
                {
                    if (resp.ContentLength > 0) totalBytes = resp.ContentLength;
                    string ar = resp.Headers["Accept-Ranges"] ?? "";
                    supportsRanges = ar.IndexOf("bytes", StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch
            {
                // Some servers may reject HEAD; fallback to single-stream GET if size unknown
            }

            string dir = Path.GetDirectoryName(finalDestPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            string partPath = finalDestPath + ".part";

            int workerCount = Math.Max(1, Math.Min(32, threads));
            if (!supportsRanges || totalBytes < 2 * 1024 * 1024)
            {
                workerCount = 1;
            }

            long downloaded = 0;
            var sw = Stopwatch.StartNew();
            DateTime lastReport = DateTime.MinValue;
            object reportLock = new object();

            Action<int> addBytes = delegate(int delta)
            {
                long cur = Interlocked.Add(ref downloaded, delta);
                lock (reportLock)
                {
                    DateTime now = DateTime.UtcNow;
                    if ((now - lastReport).TotalMilliseconds >= 160 || (totalBytes > 0 && cur >= totalBytes))
                    {
                        lastReport = now;
                        double sec = Math.Max(0.05, sw.Elapsed.TotalSeconds);
                        if (onProgress != null) onProgress(cur, totalBytes, cur / sec);
                    }
                }
            };

            if (workerCount == 1)
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.Proxy = null;
                req.Timeout = 30000;
                req.ReadWriteTimeout = 30000;
                if (!string.IsNullOrEmpty(bearerToken))
                    req.Headers["Authorization"] = "Bearer " + bearerToken;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var rs = resp.GetResponseStream())
                using (var fs = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 262144))
                {
                    if (totalBytes <= 0 && resp.ContentLength > 0) totalBytes = resp.ContentLength;
                    byte[] buf = new byte[131072];
                    int n;
                    while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                    {
                        if (isCancelled != null && isCancelled()) throw new OperationCanceledException("已取消回传");
                        fs.Write(buf, 0, n);
                        addBytes(n);
                    }
                }
            }
            else
            {
                // Pre-allocate .part file
                using (var fs = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                {
                    fs.SetLength(totalBytes);
                }

                // Dynamic chunk queue (4 MiB slices so fast connections never idle waiting for slow tail)
                long chunkSize = 4L * 1024 * 1024;
                if (totalBytes / chunkSize < workerCount)
                {
                    chunkSize = Math.Max(512L * 1024, (totalBytes + workerCount - 1) / workerCount);
                }

                var slices = new Queue<long[]>();
                for (long off = 0; off < totalBytes; off += chunkSize)
                {
                    long end = Math.Min(totalBytes - 1, off + chunkSize - 1);
                    slices.Enqueue(new long[] { off, end });
                }

                object queueLock = new object();
                Exception firstError = null;
                var doneEvent = new ManualResetEvent(false);
                int remainingWorkers = workerCount;

                for (int w = 0; w < workerCount; w++)
                {
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        try
                        {
                            byte[] buf = new byte[131072];
                            using (var fs = new FileStream(partPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite, 131072))
                            {
                                while (true)
                                {
                                    if (firstError != null) break;
                                    if (isCancelled != null && isCancelled()) throw new OperationCanceledException("已取消回传");

                                    long[] slice = null;
                                    lock (queueLock)
                                    {
                                        if (slices.Count > 0) slice = slices.Dequeue();
                                    }
                                    if (slice == null) break;

                                    long start = slice[0];
                                    long end = slice[1];
                                    long curOffset = start;

                                    int attempt = 0;
                                    while (curOffset <= end)
                                    {
                                        attempt++;
                                        try
                                        {
                                            var req = (HttpWebRequest)WebRequest.Create(url);
                                            req.Method = "GET";
                                            req.Proxy = null;
                                            req.Timeout = 25000;
                                            req.ReadWriteTimeout = 25000;
                                            req.AddRange(curOffset, end);
                                            if (!string.IsNullOrEmpty(bearerToken))
                                                req.Headers["Authorization"] = "Bearer " + bearerToken;

                                            using (var resp = (HttpWebResponse)req.GetResponse())
                                            using (var rs = resp.GetResponseStream())
                                            {
                                                fs.Seek(curOffset, SeekOrigin.Begin);
                                                int n;
                                                while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                                                {
                                                    if (isCancelled != null && isCancelled()) throw new OperationCanceledException("已取消回传");
                                                    long maxAllow = end - curOffset + 1;
                                                    int toWrite = n > maxAllow ? (int)maxAllow : n;
                                                    fs.Write(buf, 0, toWrite);
                                                    curOffset += toWrite;
                                                    addBytes(toWrite);
                                                    if (curOffset > end) break;
                                                }
                                            }
                                            if (curOffset <= end)
                                                throw new IOException("远端提前断开，等待重试");
                                        }
                                        catch (OperationCanceledException)
                                        {
                                            throw;
                                        }
                                        catch
                                        {
                                            if (attempt >= 4) throw;
                                            Thread.Sleep(500 * attempt);
                                        }
                                    }
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            Interlocked.CompareExchange(ref firstError, ex, null);
                        }
                        finally
                        {
                            if (Interlocked.Decrement(ref remainingWorkers) == 0)
                            {
                                doneEvent.Set();
                            }
                        }
                    });
                }

                doneEvent.WaitOne();
                doneEvent.Close();
                if (firstError != null)
                {
                    try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
                    throw firstError;
                }
            }

            if (totalBytes > 0)
            {
                long actual = new FileInfo(partPath).Length;
                if (actual != totalBytes)
                {
                    throw new IOException(string.Format("文件大小校验失败：期望 {0} 字节，实际 {1} 字节", totalBytes, actual));
                }
            }

            if (File.Exists(finalDestPath)) File.Delete(finalDestPath);
            File.Move(partPath, finalDestPath);
            if (onProgress != null)
            {
                double sec = Math.Max(0.05, sw.Elapsed.TotalSeconds);
                long finalSize = new FileInfo(finalDestPath).Length;
                onProgress(finalSize, finalSize, finalSize / sec);
            }
        }
    }
}
