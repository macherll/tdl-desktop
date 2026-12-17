using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace TdlGui
{
    public enum EngineKind
    {
        None = 0,
        Tdln = 1,
        LegacyTdl = 2
    }

    public class EngineUpdateCheckResult
    {
        public bool Success;
        public string CurrentVersion = "";
        public string LatestVersion = "";
        public string AssetName = "";
        public bool UpdateAvailable;
        public string Error = "";
    }

    public class AppSettings
    {
        public string BinaryPath = "";
        public string Namespace = "default";
        public string DownloadDir = @"F:\Downloads";
        public string Proxy = "socks5://127.0.0.1:7897";
        public List<string> ProxyPresets = new List<string>();
        public string SpeedPreset = "normal";
        public int Threads = 8;
        public int Limit = 2;
        public int Pool = 16;
        public int ChunkSizeKb = 512;
        public string Delay = "";
        public bool Group = false;
        public bool SkipSame = true;
        public bool KeepOrigName = true;
        public bool Takeout = false;
        public bool Overwrite = false;
        public bool RewriteExt = false;
        public bool Desc = false;
        public string IncludeExt = "";
        public string ExcludeExt = "";
        public string MimeFilter = "";
        public decimal MinSizeMb = 0;
        public decimal MaxSizeMb = 0;
        public int ServePort = 8080;
        public string PlayerPath = "";
        public string LastUrls = "";
        public bool DarkMode = false;
        public string ActiveVpsName = "";
        public List<VpsProfile> VpsProfiles = new List<VpsProfile>();
    }

    public class VpsProfile
    {
        public string Name = "默认 VPS";
        public string Host = "";
        public int Port = 22;
        public string User = "root";
        public string KeyPath = "";
        public string RemoteDir = "/root/tdl_relay";
        public int PullThreads = 8;
        public bool AutoCleanup = true;
        public string RelayMode = "staged"; // staged | stream
        public int RemoteThreads = 8;
        public int RemoteLimit = 2;
        public int RemotePool = 16;

        public override string ToString()
        {
            if (string.IsNullOrEmpty(Host)) return Name;
            return string.Format("{0} ({1}@{2}:{3})", Name, User, Host, Port);
        }
    }

    public class DownloadTaskRow
    {
        public string TaskId = "";
        public string DisplayName = "";
        public string Destination = "";
        public string State = "queued";
        public long BytesDone = 0;
        public long TotalBytes = 0;
        public long ChunksDone = 0;
        public long TotalChunks = 0;
        public double BytesPerSec = 0;
        public double EtaSeconds = -1;
        public int ActiveWorkers = 0;
        public int TargetWorkers = 0;
        public double FallbackPercent = -1;
        public string FallbackSizeText = "";
        public string FallbackSpeedText = "";
        public string FallbackEtaText = "";
        public int RateLimitWaitSec = 0;
        public DateTime RateLimitUntilUtc = DateTime.MinValue;
        public string ErrorMessage = "";
        public DateTime StartedAt = DateTime.Now;

        public double GetPercent()
        {
            if (TotalBytes > 0)
            {
                double pct = (double)BytesDone * 100.0 / (double)TotalBytes;
                if (pct < 0) pct = 0;
                if (pct > 100) pct = 100;
                return pct;
            }
            if (State == "completed") return 100.0;
            if (FallbackPercent >= 0) return Math.Max(0, Math.Min(100, FallbackPercent));
            return 0;
        }
    }

    public class PreviewItem
    {
        public long PeerId;
        public int MessageId;
        public string Destination = "";
        public long TotalBytes = -1;
        public bool Selected = true;
        public string SourceUrl = "";
    }

    public class PreviewResult
    {
        public List<PreviewItem> Items = new List<PreviewItem>();
        public int SkippedExisting;
        public int SkippedFiltered;
        public int SkippedDeleted;
        public List<string> Failures = new List<string>();
        public string RawError = "";
    }

    public class HistoryRecord
    {
        public string Timestamp = "";
        public string Status = "completed"; // completed, failed, stopped
        public string FileName = "";
        public string Destination = "";
        public long TotalBytes = 0;
        public long ResumedBytes = 0;
        public double ElapsedSeconds = 0;
        public string Source = "";
        public string Error = "";
        public string Engine = "tdln";
    }

    public class ChatTopicItem
    {
        public int Id;
        public string Title = "";
        public override string ToString()
        {
            return Id > 0 ? string.Format("#{0} {1}", Id, Title) : Title;
        }
    }

    public class ChatDialogItem
    {
        public long Id;
        public string Target = "";
        public string DialogType = "";
        public string VisibleName = "";
        public string Username = "";
        public List<ChatTopicItem> Topics = new List<ChatTopicItem>();
        public string TopicsError = "";

        public string EffectiveTarget()
        {
            if (!string.IsNullOrEmpty(Target)) return Target;
            if (!string.IsNullOrEmpty(Username) && Username != "-") return Username;
            return Id.ToString(CultureInfo.InvariantCulture);
        }
    }

    public class ExportedMessageItem
    {
        public int Id;
        public string MsgType = "";
        public string File = "";
        public long DateUnix = 0;
        public string Text = "";
        public bool Selected = false;
    }

    public class ExportedChatDocument
    {
        public long ChatId;
        public string ChatType = "";
        public string RawFilePath = "";
        public List<ExportedMessageItem> Messages = new List<ExportedMessageItem>();
    }

    public class AccountItem
    {
        public string Namespace = "";
        public string AppKind = "";
        public int HomeDc;
        public string UserId = "";
        public string Username = "";
        public string FirstName = "";
        public string LastName = "";
        public bool IsBot;
        public long UpdatedAtMs;

        public string DisplayUser()
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(FirstName)) sb.Append(FirstName);
            if (!string.IsNullOrEmpty(LastName))
            {
                if (sb.Length > 0) sb.Append(" ");
                sb.Append(LastName);
            }
            if (!string.IsNullOrEmpty(Username))
            {
                if (sb.Length > 0) sb.Append(" ");
                sb.Append("(@" + Username + ")");
            }
            if (sb.Length == 0) return string.IsNullOrEmpty(UserId) ? "-" : ("ID:" + UserId);
            return sb.ToString();
        }
    }

    public class ServeMediaItem
    {
        public string Route = "";
        public string FullUrl = "";
        public string FileName = "";
        public long TotalBytes = 0;
    }

    public class ServeStartInfo
    {
        public string BaseUrl = "";
        public string Token = "";
        public int AllowlistCount = 0;
        public string Error = "";
    }

    public static class JsonUtil
    {
        private static JavaScriptSerializer CreateSerializer()
        {
            var s = new JavaScriptSerializer();
            s.MaxJsonLength = 64 * 1024 * 1024;
            return s;
        }

        public static object Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try
            {
                return CreateSerializer().DeserializeObject(json);
            }
            catch
            {
                return null;
            }
        }

        public static Dictionary<string, object> ParseObject(string json)
        {
            return Parse(json) as Dictionary<string, object>;
        }

        public static string Serialize(object obj)
        {
            return CreateSerializer().Serialize(obj);
        }

        public static string GetString(Dictionary<string, object> dict, string key, string defVal)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return defVal;
            return Convert.ToString(dict[key], CultureInfo.InvariantCulture);
        }

        public static long GetLong(Dictionary<string, object> dict, string key, long defVal)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return defVal;
            try
            {
                return Convert.ToInt64(dict[key], CultureInfo.InvariantCulture);
            }
            catch
            {
                long v;
                if (long.TryParse(Convert.ToString(dict[key], CultureInfo.InvariantCulture), out v)) return v;
                return defVal;
            }
        }

        public static int GetInt(Dictionary<string, object> dict, string key, int defVal)
        {
            return (int)GetLong(dict, key, defVal);
        }

        public static double GetDouble(Dictionary<string, object> dict, string key, double defVal)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return defVal;
            try
            {
                return Convert.ToDouble(dict[key], CultureInfo.InvariantCulture);
            }
            catch
            {
                double v;
                if (double.TryParse(Convert.ToString(dict[key], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out v)) return v;
                return defVal;
            }
        }

        public static bool GetBool(Dictionary<string, object> dict, string key, bool defVal)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return defVal;
            try
            {
                return Convert.ToBoolean(dict[key], CultureInfo.InvariantCulture);
            }
            catch
            {
                bool v;
                if (bool.TryParse(Convert.ToString(dict[key], CultureInfo.InvariantCulture), out v)) return v;
                return defVal;
            }
        }

        public static Dictionary<string, object> GetDict(Dictionary<string, object> dict, string key)
        {
            if (dict == null || !dict.ContainsKey(key)) return null;
            return dict[key] as Dictionary<string, object>;
        }

        public static object[] GetArray(Dictionary<string, object> dict, string key)
        {
            if (dict == null || !dict.ContainsKey(key)) return null;
            return dict[key] as object[];
        }
    }

    public static class FormatUtil
    {
        public static readonly Regex AnsiRegex = new Regex(@"\x1B\[[0-9;?]*[ -/]*[@-~]|\x1B\][^\x07]*\x07", RegexOptions.Compiled);
        public static readonly Regex UrlRegex = new Regex(@"https?://(?:t\.me|telegram\.me|telegram\.dog)/[^\s""'<>]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static List<string> ExtractUrls(string text)
        {
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(text)) return list;
            foreach (Match m in UrlRegex.Matches(text))
            {
                string u = m.Value.Trim().TrimEnd(',', ';', ')', ']', '。', '，');
                if (u.Length > 0 && !seen.Contains(u))
                {
                    seen.Add(u);
                    list.Add(u);
                }
            }
            return list;
        }

        public static List<string> ExtractExportJsonPaths(string text)
        {
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(text)) return list;
            string[] lines = text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string raw in lines)
            {
                string s = raw.Trim().Trim('"');
                if (s.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && File.Exists(s))
                {
                    if (!seen.Contains(s))
                    {
                        seen.Add(s);
                        list.Add(s);
                    }
                }
            }
            return list;
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 0) return "未知";
            double b = bytes;
            string[] units = new string[] { "B", "KiB", "MiB", "GiB", "TiB" };
            int idx = 0;
            while (b >= 1024.0 && idx < units.Length - 1)
            {
                b /= 1024.0;
                idx++;
            }
            return idx == 0
                ? string.Format(CultureInfo.InvariantCulture, "{0:0} {1}", b, units[idx])
                : string.Format(CultureInfo.InvariantCulture, "{0:0.00} {1}", b, units[idx]);
        }

        public static string FormatSpeed(double bytesPerSec)
        {
            if (bytesPerSec <= 0) return "-";
            return FormatBytes((long)bytesPerSec) + "/s";
        }

        public static string FormatDuration(double seconds)
        {
            if (seconds < 0 || double.IsNaN(seconds) || double.IsInfinity(seconds)) return "-";
            long s = (long)Math.Round(seconds);
            if (s < 60) return s + "s";
            long m = s / 60;
            long remS = s % 60;
            if (m < 60) return string.Format("{0}m{1:00}s", m, remS);
            long h = m / 60;
            long remM = m % 60;
            return string.Format("{0}h{1:00}m", h, remM);
        }

        public static string FormatUnixDate(long unixSec)
        {
            if (unixSec <= 0) return "-";
            try
            {
                DateTime dt = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(unixSec).ToLocalTime();
                return dt.ToString("yyyy-MM-dd HH:mm");
            }
            catch
            {
                return "-";
            }
        }

        public static string QuoteArg(string s)
        {
            if (string.IsNullOrEmpty(s)) return "\"\"";
            string cleaned = s.Replace("\"", "\\\"");
            if (cleaned.EndsWith("\\")) cleaned += "\\";
            return "\"" + cleaned + "\"";
        }

        public static string ShortTaskId(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            return id.Length > 10 ? id.Substring(0, 10) : id;
        }

        public static string TranslateState(string state)
        {
            if (string.IsNullOrEmpty(state)) return "处理中";
            string s = state.ToLowerInvariant();
            if (s == "queued" || s == "pending") return "排队中";
            if (s == "running" || s == "downloading" || s == "active") return "下载中";
            if (s == "paused") return "已暂停";
            if (s == "stopped") return "已停止";
            if (s == "rate_limited" || s == "ratelimited") return "限流等待";
            if (s == "completed" || s == "done") return "已完成";
            if (s == "failed" || s == "error") return "失败";
            if (s == "canceled" || s == "cancelled") return "已取消";
            return state;
        }

        public static string NormalizeProxyInput(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim();
            if (s.Length == 0) return "";

            // Support tg://socks?... or https://t.me/socks?...
            if (s.StartsWith("tg://socks", StringComparison.OrdinalIgnoreCase)
                || s.IndexOf("t.me/socks", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                int qIdx = s.IndexOf('?');
                if (qIdx >= 0 && qIdx + 1 < s.Length)
                {
                    string query = s.Substring(qIdx + 1);
                    string server = "", port = "", user = "", pass = "";
                    foreach (string pair in query.Split('&'))
                    {
                        int eq = pair.IndexOf('=');
                        if (eq <= 0) continue;
                        string k = Uri.UnescapeDataString(pair.Substring(0, eq)).ToLowerInvariant();
                        string v = Uri.UnescapeDataString(pair.Substring(eq + 1));
                        if (k == "server") server = v;
                        else if (k == "port") port = v;
                        else if (k == "user") user = v;
                        else if (k == "pass") pass = v;
                    }
                    if (!string.IsNullOrEmpty(server) && !string.IsNullOrEmpty(port))
                    {
                        string auth = "";
                        if (!string.IsNullOrEmpty(user))
                        {
                            auth = Uri.EscapeDataString(user);
                            if (!string.IsNullOrEmpty(pass)) auth += ":" + Uri.EscapeDataString(pass);
                            auth += "@";
                        }
                        return "socks5://" + auth + server + ":" + port;
                    }
                }
            }
            return s;
        }

        public static long ToUnixSeconds(DateTime localTime)
        {
            DateTime utc = localTime.Kind == DateTimeKind.Utc ? localTime : localTime.ToUniversalTime();
            DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            long sec = (long)(utc - epoch).TotalSeconds;
            return sec < 0 ? 0 : sec;
        }

        public static string GetMediaCategory(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return "other";
            string ext = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
            if (ext == "mp4" || ext == "mkv" || ext == "mov" || ext == "avi" || ext == "webm"
                || ext == "flv" || ext == "wmv" || ext == "m4v" || ext == "ts" || ext == "3gp")
                return "video";
            if (ext == "jpg" || ext == "jpeg" || ext == "png" || ext == "gif" || ext == "webp"
                || ext == "bmp" || ext == "heic" || ext == "avif" || ext == "svg" || ext == "tiff")
                return "image";
            if (ext == "zip" || ext == "rar" || ext == "7z" || ext == "tar" || ext == "gz"
                || ext == "bz2" || ext == "xz" || ext == "zst" || ext == "iso")
                return "archive";
            if (ext == "mp3" || ext == "flac" || ext == "wav" || ext == "ogg" || ext == "opus"
                || ext == "m4a" || ext == "aac" || ext == "wma")
                return "audio";
            if (ext == "pdf" || ext == "doc" || ext == "docx" || ext == "xls" || ext == "xlsx"
                || ext == "ppt" || ext == "pptx" || ext == "txt" || ext == "md" || ext == "epub"
                || ext == "csv" || ext == "json" || ext == "xml")
                return "doc";
            return "other";
        }

        public static string BuildChatMessageUrl(ChatDialogItem chat, long fallbackChatId, int messageId)
        {
            if (messageId <= 0) return "";
            if (chat != null && !string.IsNullOrEmpty(chat.Username) && chat.Username != "-")
            {
                return string.Format("https://t.me/{0}/{1}", chat.Username.TrimStart('@'), messageId);
            }
            long cid = chat != null && chat.Id != 0 ? chat.Id : fallbackChatId;
            if (cid == 0) return "";
            string s = Math.Abs(cid).ToString(CultureInfo.InvariantCulture);
            if (s.StartsWith("100") && s.Length > 10) s = s.Substring(3);
            return string.Format("https://t.me/c/{0}/{1}", s, messageId);
        }

        public static string SanitizeWindowsFileName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "file";
            // Handle both POSIX '/' and Windows '\' separators
            int slash = Math.Max(name.LastIndexOf('/'), name.LastIndexOf('\\'));
            string baseName = slash >= 0 ? name.Substring(slash + 1) : name;
            if (string.IsNullOrEmpty(baseName)) baseName = "file";
            char[] invalid = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder(baseName.Length);
            foreach (char c in baseName)
            {
                bool bad = false;
                for (int i = 0; i < invalid.Length; i++)
                {
                    if (c == invalid[i]) { bad = true; break; }
                }
                sb.Append(bad ? '_' : c);
            }
            string clean = sb.ToString().Trim().TrimEnd('.');
            return string.IsNullOrEmpty(clean) ? "file" : clean;
        }
    }
}
