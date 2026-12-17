using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace TdlGui
{
    public class CommandResult
    {
        public int ExitCode;
        public string StdOut = "";
        public string StdErr = "";
        public string ExceptionMessage = "";
    }

    public class EngineInfo
    {
        public EngineKind Kind = EngineKind.None;
        public string Path = "";
        public string Version = "";

        public bool IsAvailable { get { return Kind != EngineKind.None && File.Exists(Path); } }
        public bool IsTdln { get { return Kind == EngineKind.Tdln; } }
    }

    public static class EngineAdapter
    {
        private static readonly Regex ServeEntryRegex = new Regex(
            @"<li><a\s+href=""([^""]+)"">[^<]*</a>\s*(?:&mdash;|—|-)\s*(.+?)\s*\((\d+)\s*bytes\)</li>",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static EngineInfo DetectEngine(string baseDir, string customBinaryPath)
        {
            var info = new EngineInfo();

            // 1. User explicit path
            if (!string.IsNullOrEmpty(customBinaryPath) && File.Exists(customBinaryPath))
            {
                info.Path = customBinaryPath;
                info.Kind = InferKindFromPath(customBinaryPath);
                info.Version = ProbeVersion(info.Path, info.Kind);
                return info;
            }

            // 2. Auto-discover tdln.exe first
            var tdlnCandidates = new List<string>();
            tdlnCandidates.Add(Path.Combine(baseDir, "tdln.exe"));
            string fromPathTdln = FindOnPath("tdln.exe");
            if (!string.IsNullOrEmpty(fromPathTdln)) tdlnCandidates.Add(fromPathTdln);
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string progFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string userProf = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(localApp))
            {
                tdlnCandidates.Add(Path.Combine(localApp, @"Programs\tdln\tdln.exe"));
                tdlnCandidates.Add(Path.Combine(localApp, @"Programs\tdl-next\tdln.exe"));
                tdlnCandidates.Add(Path.Combine(localApp, @"tdl-next\bin\tdln.exe"));
            }
            if (!string.IsNullOrEmpty(progFiles))
            {
                tdlnCandidates.Add(Path.Combine(progFiles, @"tdln\tdln.exe"));
            }
            if (!string.IsNullOrEmpty(userProf))
            {
                tdlnCandidates.Add(Path.Combine(userProf, @".local\bin\tdln.exe"));
                tdlnCandidates.Add(Path.Combine(userProf, @".cargo\bin\tdln.exe"));
            }

            foreach (string p in tdlnCandidates)
            {
                if (!string.IsNullOrEmpty(p) && File.Exists(p))
                {
                    info.Path = p;
                    info.Kind = EngineKind.Tdln;
                    info.Version = ProbeVersion(info.Path, info.Kind);
                    return info;
                }
            }

            // 3. Fallback to legacy tdl.exe
            var tdlCandidates = new List<string>();
            tdlCandidates.Add(Path.Combine(baseDir, "tdl.exe"));
            string fromPathTdl = FindOnPath("tdl.exe");
            if (!string.IsNullOrEmpty(fromPathTdl)) tdlCandidates.Add(fromPathTdl);

            foreach (string p in tdlCandidates)
            {
                if (!string.IsNullOrEmpty(p) && File.Exists(p))
                {
                    info.Path = p;
                    info.Kind = EngineKind.LegacyTdl;
                    info.Version = ProbeVersion(info.Path, info.Kind);
                    return info;
                }
            }

            return info;
        }

        public static EngineKind InferKindFromPath(string path)
        {
            string name = Path.GetFileName(path).ToLowerInvariant();
            if (name.Contains("tdln") || name.Contains("tdl-next")) return EngineKind.Tdln;
            return EngineKind.LegacyTdl;
        }

        private static string FindOnPath(string exeName)
        {
            try
            {
                string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
                foreach (string dir in pathEnv.Split(';'))
                {
                    if (string.IsNullOrEmpty(dir)) continue;
                    string full = Path.Combine(dir.Trim(), exeName);
                    if (File.Exists(full)) return full;
                }
            }
            catch { }
            return null;
        }

        private static string ProbeVersion(string exePath, EngineKind kind)
        {
            try
            {
                string args = kind == EngineKind.Tdln ? "version --no-animation --no-color" : "version";
                var r = RunCapture(exePath, args, Path.GetDirectoryName(exePath), 5000);
                string combined = (r.StdOut + "\n" + r.StdErr).Trim();
                if (string.IsNullOrEmpty(combined)) return "";
                string[] lines = combined.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string line in lines)
                {
                    string clean = FormatUtil.AnsiRegex.Replace(line, "").Trim();
                    if (clean.IndexOf("version", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        Regex.IsMatch(clean, @"\bv?\d+\.\d+\.\d+"))
                    {
                        return clean.Length > 60 ? clean.Substring(0, 60) : clean;
                    }
                }
                return lines.Length > 0 ? FormatUtil.AnsiRegex.Replace(lines[0], "").Trim() : "";
            }
            catch
            {
                return "";
            }
        }

        public static CommandResult RunCapture(string exePath, string args, string workDir, int timeoutMs)
        {
            var res = new CommandResult();
            try
            {
                var psi = new ProcessStartInfo();
                psi.FileName = exePath;
                psi.Arguments = args;
                psi.WorkingDirectory = string.IsNullOrEmpty(workDir) ? AppDomain.CurrentDomain.BaseDirectory : workDir;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;
                psi.EnvironmentVariables["NO_COLOR"] = "1";

                using (var p = new Process())
                {
                    p.StartInfo = psi;
                    var outSb = new StringBuilder();
                    var errSb = new StringBuilder();
                    p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) lock (outSb) { outSb.AppendLine(e.Data); }
                    };
                    p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) lock (errSb) { errSb.AppendLine(e.Data); }
                    };
                    p.Start();
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        res.ExitCode = -1;
                        res.ExceptionMessage = "命令执行超时";
                    }
                    else
                    {
                        p.WaitForExit();
                        res.ExitCode = p.ExitCode;
                    }
                    lock (outSb) { res.StdOut = outSb.ToString(); }
                    lock (errSb) { res.StdErr = errSb.ToString(); }
                }
            }
            catch (Exception ex)
            {
                res.ExitCode = -1;
                res.ExceptionMessage = ex.Message;
            }
            return res;
        }

        public static string BuildGlobalArgs(EngineKind kind, AppSettings cfg, bool includeTransferTuning)
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(cfg.Namespace) && cfg.Namespace != "default")
            {
                sb.Append(" -n ").Append(FormatUtil.QuoteArg(cfg.Namespace));
            }
            if (!string.IsNullOrEmpty(cfg.Proxy))
            {
                sb.Append(" --proxy ").Append(FormatUtil.QuoteArg(cfg.Proxy.Trim()));
            }
            if (kind == EngineKind.Tdln)
            {
                sb.Append(" --no-color");
            }
            if (includeTransferTuning)
            {
                sb.AppendFormat(" -t {0}", Math.Max(1, cfg.Threads));
                sb.AppendFormat(" -l {0}", Math.Max(1, cfg.Limit));
                int pool = kind == EngineKind.Tdln ? Math.Max(1, cfg.Pool) : Math.Max(0, cfg.Pool);
                sb.AppendFormat(" --pool {0}", pool);
                if (cfg.ChunkSizeKb > 0)
                {
                    int bytes = Math.Min(524288, Math.Max(4096, cfg.ChunkSizeKb * 1024));
                    bytes = (bytes / 4096) * 4096;
                    sb.AppendFormat(" -s {0}", bytes);
                }
                string delay = (cfg.Delay ?? "").Trim();
                if (delay.Length > 0 && delay != "0" && delay != "0ms" && delay != "0s")
                {
                    sb.Append(" --delay ").Append(FormatUtil.QuoteArg(delay));
                }
                if (cfg.KeepOrigName)
                {
                    sb.Append(" --template \"{{ filenamify .FileName }}\"");
                }
            }
            return sb.ToString();
        }

        public static string BuildDownloadArgs(
            EngineKind kind,
            AppSettings cfg,
            List<string> urls,
            List<string> exportFiles,
            bool continueResume,
            bool restart,
            bool dryRun)
        {
            var sb = new StringBuilder();
            if (kind == EngineKind.Tdln)
            {
                sb.Append(BuildGlobalArgs(kind, cfg, true).TrimStart());
                sb.Append(" dl");
                if (dryRun)
                {
                    sb.Append(" --dry-run --json --json-errors");
                }
                else
                {
                    sb.Append(" --progress-jsonl --jsonl --json-errors");
                }
            }
            else
            {
                if (!string.IsNullOrEmpty(cfg.Namespace) && cfg.Namespace != "default")
                {
                    sb.Append("-n ").Append(FormatUtil.QuoteArg(cfg.Namespace)).Append(" ");
                }
                sb.Append("dl --disable-progress-ps");
            }

            if (kind == EngineKind.LegacyTdl && continueResume)
            {
                sb.Append(" --continue");
            }
            else
            {
                if (urls != null)
                {
                    foreach (string u in urls)
                    {
                        sb.Append(" -u ").Append(FormatUtil.QuoteArg(u));
                    }
                }
                if (exportFiles != null)
                {
                    foreach (string f in exportFiles)
                    {
                        sb.Append(" -f ").Append(FormatUtil.QuoteArg(f));
                    }
                }
                if (kind == EngineKind.Tdln)
                {
                    if (restart) sb.Append(" --restart");
                    else if (continueResume) sb.Append(" --continue");
                }
            }

            string dir = string.IsNullOrEmpty(cfg.DownloadDir) ? @"F:\Downloads" : cfg.DownloadDir.Trim();
            sb.Append(" -d ").Append(FormatUtil.QuoteArg(dir.TrimEnd('\\')));

            if (kind == EngineKind.LegacyTdl)
            {
                sb.AppendFormat(" -t {0}", Math.Max(1, cfg.Threads));
                sb.AppendFormat(" -l {0}", Math.Max(1, cfg.Limit));
                sb.AppendFormat(" --pool {0}", Math.Max(0, cfg.Pool));
                if (cfg.ChunkSizeKb > 0)
                {
                    int bytes = Math.Min(524288, Math.Max(4096, cfg.ChunkSizeKb * 1024));
                    bytes = (bytes / 4096) * 4096;
                    sb.AppendFormat(" -s {0}", bytes);
                }
                string delay = (cfg.Delay ?? "").Trim();
                if (delay.Length > 0 && delay != "0" && delay != "0ms" && delay != "0s")
                {
                    sb.Append(" --delay ").Append(FormatUtil.QuoteArg(delay));
                }
                if (!string.IsNullOrEmpty(cfg.Proxy))
                {
                    sb.Append(" --proxy ").Append(FormatUtil.QuoteArg(cfg.Proxy.Trim()));
                }
                if (cfg.KeepOrigName)
                {
                    sb.Append(" --template \"{{ filenamify .FileName }}\"");
                }
            }

            if (cfg.Group) sb.Append(" --group");
            if (cfg.SkipSame) sb.Append(" --skip-same");
            if (cfg.RewriteExt) sb.Append(" --rewrite-ext");
            if (cfg.Desc) sb.Append(" --desc");
            if (cfg.Takeout && !dryRun) sb.Append(" --takeout");
            if (kind == EngineKind.Tdln && cfg.Overwrite) sb.Append(" --overwrite");

            // Extension filters: -i and -e conflict in clap; prefer Include when both filled
            string inc = (cfg.IncludeExt ?? "").Trim();
            string exc = (cfg.ExcludeExt ?? "").Trim();
            if (inc.Length > 0)
            {
                sb.Append(" -i ").Append(FormatUtil.QuoteArg(inc));
            }
            else if (exc.Length > 0)
            {
                sb.Append(" -e ").Append(FormatUtil.QuoteArg(exc));
            }

            if (kind == EngineKind.Tdln)
            {
                string mime = (cfg.MimeFilter ?? "").Trim();
                if (mime.Length > 0)
                {
                    sb.Append(" --mime ").Append(FormatUtil.QuoteArg(mime));
                }
                if (cfg.MinSizeMb > 0)
                {
                    long minBytes = (long)(cfg.MinSizeMb * 1024m * 1024m);
                    sb.AppendFormat(CultureInfo.InvariantCulture, " --min-size {0}", minBytes);
                }
                if (cfg.MaxSizeMb > 0)
                {
                    long maxBytes = (long)(cfg.MaxSizeMb * 1024m * 1024m);
                    sb.AppendFormat(CultureInfo.InvariantCulture, " --max-size {0}", maxBytes);
                }
            }

            return sb.ToString().Trim();
        }

        public static string BuildServeArgs(
            EngineKind kind,
            AppSettings cfg,
            List<string> urls,
            List<string> exportFiles,
            int port,
            bool takeout)
        {
            var sb = new StringBuilder();
            if (kind == EngineKind.Tdln)
            {
                sb.Append(BuildGlobalArgs(kind, cfg, false).TrimStart());
                sb.Append(" dl --serve --json --json-errors");
                sb.AppendFormat(" --port {0}", port);
            }
            else
            {
                if (!string.IsNullOrEmpty(cfg.Namespace) && cfg.Namespace != "default")
                    sb.Append("-n ").Append(FormatUtil.QuoteArg(cfg.Namespace)).Append(" ");
                sb.Append("dl --serve");
                sb.AppendFormat(" --port {0}", port);
                if (!string.IsNullOrEmpty(cfg.Proxy))
                    sb.Append(" --proxy ").Append(FormatUtil.QuoteArg(cfg.Proxy.Trim()));
            }
            if (urls != null)
            {
                foreach (string u in urls) sb.Append(" -u ").Append(FormatUtil.QuoteArg(u));
            }
            if (exportFiles != null)
            {
                foreach (string f in exportFiles) sb.Append(" -f ").Append(FormatUtil.QuoteArg(f));
            }
            if (takeout) sb.Append(" --takeout");
            return sb.ToString().Trim();
        }

        public static string BuildChatExportArgs(
            EngineKind kind,
            AppSettings cfg,
            string chatTarget,
            string mode,
            int lastCount,
            DateTime startLocal,
            DateTime endLocal,
            int minId,
            int maxId,
            int topicId,
            string outPath)
        {
            var sb = new StringBuilder();
            string g = BuildGlobalArgs(kind, cfg, false).TrimStart();
            if (g.Length > 0) sb.Append(g).Append(" ");
            sb.Append("chat export -c ").Append(FormatUtil.QuoteArg(chatTarget));

            string m = (mode ?? "last").ToLowerInvariant();
            if (m == "id")
            {
                int a = Math.Max(1, Math.Min(minId, maxId));
                int b = Math.Max(a, Math.Max(minId, maxId));
                sb.AppendFormat(CultureInfo.InvariantCulture, " -T id -i {0},{1}", a, b);
            }
            else if (m == "time")
            {
                long a = FormatUtil.ToUnixSeconds(startLocal.Date);
                long b = FormatUtil.ToUnixSeconds(endLocal.Date.AddDays(1).AddSeconds(-1));
                if (b < a) { long tmp = a; a = b; b = tmp; }
                sb.AppendFormat(CultureInfo.InvariantCulture, " -T time -i {0},{1}", a, b);
            }
            else if (m == "all")
            {
                // In tdln, -T id without -i exports full history
                sb.Append(" -T id");
            }
            else
            {
                sb.AppendFormat(CultureInfo.InvariantCulture, " -T last -i {0}", Math.Max(1, lastCount));
            }

            if (topicId > 0)
            {
                sb.AppendFormat(CultureInfo.InvariantCulture, " --topic {0}", topicId);
            }
            if (cfg.Takeout)
            {
                sb.Append(" --takeout");
            }
            sb.Append(" --with-content -o ").Append(FormatUtil.QuoteArg(outPath));
            if (kind == EngineKind.Tdln)
            {
                sb.Append(" --json --json-errors");
            }
            return sb.ToString().Trim();
        }

        public static bool TestProxyTcpLatency(string proxyUrl, out long elapsedMs, out string message)
        {
            elapsedMs = -1;
            message = "";
            string norm = FormatUtil.NormalizeProxyInput(proxyUrl);
            if (string.IsNullOrEmpty(norm))
            {
                message = "代理地址为空（直连模式）";
                return false;
            }
            try
            {
                Uri uri;
                if (!Uri.TryCreate(norm, UriKind.Absolute, out uri))
                {
                    if (!Uri.TryCreate("socks5://" + norm, UriKind.Absolute, out uri))
                    {
                        message = "代理地址格式无效：" + norm;
                        return false;
                    }
                }
                string host = uri.Host;
                int port = uri.Port > 0 ? uri.Port : (uri.Scheme.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? 80 : 1080);
                var sw = Stopwatch.StartNew();
                using (var client = new TcpClient())
                {
                    IAsyncResult ar = client.BeginConnect(host, port, null, null);
                    bool ok = ar.AsyncWaitHandle.WaitOne(3000, false);
                    if (!ok || !client.Connected)
                    {
                        message = string.Format("连接超时：{0}:{1}", host, port);
                        return false;
                    }
                    client.EndConnect(ar);
                    sw.Stop();
                    elapsedMs = sw.ElapsedMilliseconds;
                    message = string.Format("代理连通正常：{0}:{1} (TCP {2} ms)", host, port, elapsedMs);
                    return true;
                }
            }
            catch (Exception ex)
            {
                message = "连接失败：" + ex.Message;
                return false;
            }
        }

        public static PreviewResult ParseDryRunOutput(CommandResult r)
        {
            var res = new PreviewResult();
            string stdout = (r.StdOut ?? "").Trim();
            var root = JsonUtil.ParseObject(stdout);
            if (root == null)
            {
                res.RawError = ExtractErrorText(r);
                return res;
            }
            res.SkippedExisting = JsonUtil.GetInt(root, "skipped_existing", 0);
            res.SkippedFiltered = JsonUtil.GetInt(root, "skipped_filtered", 0);
            res.SkippedDeleted = JsonUtil.GetInt(root, "skipped_deleted", 0);

            object[] items = JsonUtil.GetArray(root, "dry_run_items");
            if (items != null)
            {
                foreach (object o in items)
                {
                    var d = o as Dictionary<string, object>;
                    if (d == null) continue;
                    var item = new PreviewItem();
                    item.PeerId = JsonUtil.GetLong(d, "peer_id", 0);
                    item.MessageId = JsonUtil.GetInt(d, "message_id", 0);
                    item.Destination = JsonUtil.GetString(d, "destination", "");
                    item.TotalBytes = JsonUtil.GetLong(d, "total_bytes", -1);
                    item.Selected = true;
                    res.Items.Add(item);
                }
            }
            object[] failed = JsonUtil.GetArray(root, "failed");
            if (failed != null)
            {
                foreach (object o in failed)
                {
                    var d = o as Dictionary<string, object>;
                    if (d == null) continue;
                    string src = JsonUtil.GetString(d, "source", "");
                    string err = JsonUtil.GetString(d, "error", "");
                    res.Failures.Add(src + ": " + err);
                }
            }
            return res;
        }

        public static List<ChatDialogItem> ParseChatListJson(string stdout)
        {
            var list = new List<ChatDialogItem>();
            object parsed = JsonUtil.Parse((stdout ?? "").Trim());
            object[] arr = parsed as object[];
            if (arr == null) return list;
            foreach (object o in arr)
            {
                var d = o as Dictionary<string, object>;
                if (d == null) continue;
                var c = new ChatDialogItem();
                c.Id = JsonUtil.GetLong(d, "id", 0);
                c.Target = JsonUtil.GetString(d, "target", "");
                c.DialogType = JsonUtil.GetString(d, "type", "");
                c.VisibleName = JsonUtil.GetString(d, "visible_name", "");
                c.Username = JsonUtil.GetString(d, "username", "");
                c.TopicsError = JsonUtil.GetString(d, "topics_error", "");
                object[] topics = JsonUtil.GetArray(d, "topics");
                if (topics != null)
                {
                    foreach (object to in topics)
                    {
                        var td = to as Dictionary<string, object>;
                        if (td == null) continue;
                        var t = new ChatTopicItem();
                        t.Id = JsonUtil.GetInt(td, "id", 0);
                        t.Title = JsonUtil.GetString(td, "title", "");
                        c.Topics.Add(t);
                    }
                }
                list.Add(c);
            }
            return list;
        }

        public static ExportedChatDocument ParseExportedChatFile(string filePath)
        {
            var doc = new ExportedChatDocument();
            doc.RawFilePath = filePath;
            if (!File.Exists(filePath)) return doc;
            string json = File.ReadAllText(filePath, Encoding.UTF8);
            var root = JsonUtil.ParseObject(json);
            if (root == null) return doc;
            doc.ChatId = JsonUtil.GetLong(root, "id", 0);
            doc.ChatType = JsonUtil.GetString(root, "type", "");
            object[] msgs = JsonUtil.GetArray(root, "messages");
            if (msgs != null)
            {
                foreach (object o in msgs)
                {
                    var d = o as Dictionary<string, object>;
                    if (d == null) continue;
                    var m = new ExportedMessageItem();
                    m.Id = JsonUtil.GetInt(d, "id", 0);
                    m.MsgType = JsonUtil.GetString(d, "type", "message");
                    m.File = JsonUtil.GetString(d, "file", "");
                    m.DateUnix = JsonUtil.GetLong(d, "date", 0);
                    m.Text = JsonUtil.GetString(d, "text", "");
                    doc.Messages.Add(m);
                }
            }
            return doc;
        }

        public static string WriteFilteredExportJson(long chatId, string chatType, List<ExportedMessageItem> selectedMessages)
        {
            var msgArr = new List<Dictionary<string, object>>();
            foreach (var m in selectedMessages)
            {
                var d = new Dictionary<string, object>();
                d["id"] = m.Id;
                d["type"] = string.IsNullOrEmpty(m.MsgType) ? "message" : m.MsgType;
                d["file"] = m.File ?? "";
                if (m.DateUnix > 0) d["date"] = m.DateUnix;
                msgArr.Add(d);
            }
            var root = new Dictionary<string, object>();
            root["id"] = chatId;
            if (!string.IsNullOrEmpty(chatType)) root["type"] = chatType;
            root["messages"] = msgArr;

            string tempPath = Path.Combine(
                Path.GetTempPath(),
                string.Format("tdl-gui-export-{0}-{1}.json", chatId, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")));
            File.WriteAllText(tempPath, JsonUtil.Serialize(root), new UTF8Encoding(false));
            return tempPath;
        }

        public static string WriteSelectedPreviewExportJson(long peerId, List<PreviewItem> selectedItems)
        {
            var msgArr = new List<Dictionary<string, object>>();
            foreach (var p in selectedItems)
            {
                var d = new Dictionary<string, object>();
                d["id"] = p.MessageId;
                d["type"] = "message";
                d["file"] = Path.GetFileName(p.Destination ?? "");
                msgArr.Add(d);
            }
            var root = new Dictionary<string, object>();
            root["id"] = peerId;
            root["messages"] = msgArr;

            string tempPath = Path.Combine(
                Path.GetTempPath(),
                string.Format("tdl-gui-preview-{0}-{1}.json", peerId, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")));
            File.WriteAllText(tempPath, JsonUtil.Serialize(root), new UTF8Encoding(false));
            return tempPath;
        }

        public static List<AccountItem> ParseAccountListJson(string stdout)
        {
            var list = new List<AccountItem>();
            object parsed = JsonUtil.Parse((stdout ?? "").Trim());
            object[] arr = parsed as object[];
            if (arr == null) return list;
            foreach (object o in arr)
            {
                var d = o as Dictionary<string, object>;
                if (d == null) continue;
                var a = new AccountItem();
                a.Namespace = JsonUtil.GetString(d, "namespace", "");
                a.AppKind = JsonUtil.GetString(d, "app_kind", "");
                a.HomeDc = JsonUtil.GetInt(d, "home_dc", 0);
                a.UserId = JsonUtil.GetString(d, "user_id", "");
                a.Username = JsonUtil.GetString(d, "username", "");
                a.FirstName = JsonUtil.GetString(d, "first_name", "");
                a.LastName = JsonUtil.GetString(d, "last_name", "");
                a.IsBot = JsonUtil.GetBool(d, "is_bot", false);
                a.UpdatedAtMs = JsonUtil.GetLong(d, "updated_at_ms", 0);
                list.Add(a);
            }
            return list;
        }

        public static List<ServeMediaItem> FetchServeIndex(string baseUrl, string token)
        {
            var list = new List<ServeMediaItem>();
            if (string.IsNullOrEmpty(baseUrl)) return list;
            string url = baseUrl.TrimEnd('/') + "/";
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Proxy = null; // Critical: never send 127.0.0.1 through system proxy
            req.Timeout = 5000;
            if (!string.IsNullOrEmpty(token))
            {
                req.Headers["Authorization"] = "Bearer " + token;
            }
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                string html = sr.ReadToEnd();
                foreach (Match m in ServeEntryRegex.Matches(html))
                {
                    var item = new ServeMediaItem();
                    item.Route = m.Groups[1].Value;
                    item.FullUrl = baseUrl.TrimEnd('/') + item.Route;
                    item.FileName = DecodeHtml(m.Groups[2].Value.Trim());
                    long sz;
                    if (long.TryParse(m.Groups[3].Value, out sz)) item.TotalBytes = sz;
                    list.Add(item);
                }
            }
            return list;
        }

        private static string DecodeHtml(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("&amp;", "&")
                    .Replace("&lt;", "<")
                    .Replace("&gt;", ">")
                    .Replace("&quot;", "\"")
                    .Replace("&#39;", "'")
                    .Replace("&#x27;", "'");
        }

        public static string BuildUpdateArgs(AppSettings cfg, bool dryRun, bool applyYes)
        {
            var sb = new StringBuilder();
            sb.Append("--no-color");
            string proxy = cfg != null ? FormatUtil.NormalizeProxyInput(cfg.Proxy) : "";
            if (!string.IsNullOrEmpty(proxy))
            {
                sb.Append(" --proxy ").Append(FormatUtil.QuoteArg(proxy));
            }
            sb.Append(" update");
            if (dryRun)
            {
                sb.Append(" --dry-run --json --json-errors");
            }
            else if (applyYes)
            {
                sb.Append(" --yes --json-errors");
            }
            return sb.ToString();
        }

        public static EngineUpdateCheckResult ParseUpdateCheckResult(CommandResult res)
        {
            var result = new EngineUpdateCheckResult();
            if (res == null)
            {
                result.Error = "未收到引擎响应";
                return result;
            }
            string cleanOut = FormatUtil.AnsiRegex.Replace(res.StdOut ?? "", "").Trim();
            int brace = cleanOut.IndexOf('{');
            var obj = brace >= 0 ? JsonUtil.ParseObject(cleanOut.Substring(brace)) : null;
            if (res.ExitCode == 0 && obj != null && obj.ContainsKey("latest_version"))
            {
                result.Success = true;
                result.CurrentVersion = JsonUtil.GetString(obj, "current_version", "").TrimStart('v', 'V');
                result.LatestVersion = JsonUtil.GetString(obj, "latest_version", "").TrimStart('v', 'V');
                result.AssetName = JsonUtil.GetString(obj, "asset_name", "");
                result.UpdateAvailable = JsonUtil.GetBool(obj, "update_available", false);
                return result;
            }
            result.Error = ExtractErrorText(res);
            if (string.IsNullOrEmpty(result.Error)) result.Error = "无法解析更新检测结果（退出码 " + res.ExitCode + "）";
            return result;
        }

        public static string ExtractErrorText(CommandResult r)
        {
            if (!string.IsNullOrEmpty(r.ExceptionMessage)) return r.ExceptionMessage;
            string err = (r.StdErr ?? "").Trim();
            if (!string.IsNullOrEmpty(err))
            {
                string[] lines = err.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = lines.Length - 1; i >= 0; i--)
                {
                    var obj = JsonUtil.ParseObject(lines[i].Trim());
                    if (obj != null)
                    {
                        string msg = JsonUtil.GetString(obj, "message", "");
                        if (string.IsNullOrEmpty(msg)) msg = JsonUtil.GetString(obj, "error", "");
                        if (!string.IsNullOrEmpty(msg)) return msg;
                    }
                }
                return FormatUtil.AnsiRegex.Replace(err, "");
            }
            string stdout = (r.StdOut ?? "").Trim();
            if (!string.IsNullOrEmpty(stdout)) return FormatUtil.AnsiRegex.Replace(stdout, "");
            return "命令执行失败 (退出码 " + r.ExitCode + ")";
        }
    }
}
