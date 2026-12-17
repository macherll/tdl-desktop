using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace TdlGui
{
    public sealed class QueueItem
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Label = "", State = "waiting", Error = "";
        public List<string> Urls = new List<string>(), Files = new List<string>(), StreamDone = new List<string>();
        public AppSettings Options;
        public VpsProfile Profile;
        public bool IsVps, Resume, Restart, Recover;
        public int Attempts, Retries;
        public DateTime DueUtc = DateTime.UtcNow;
    }

    // Mutations and persistence run on the UI thread. Workers receive their own job's settings.
    public sealed class DownloadQueue
    {
        public sealed class Snapshot
        {
            public int Version;
            public int MaxRetries;
            public List<QueueItem> Items;
            public Dictionary<string, DateTime> Cooldowns;
        }

        readonly Dictionary<string, DateTime> cooldowns = new Dictionary<string, DateTime>();

        static string Account(QueueItem item)
        {
            var p = item.Profile;
            string node = p == null ? "local" : p.User + "@" + p.Host.ToLowerInvariant() + ":" + p.Port;
            return node + "/" + item.Options.Namespace;
        }

        void ApplyCooldown(QueueItem item)
        {
            DateTime until;
            if ((item.State == "waiting" || item.State == "retry") && cooldowns.TryGetValue(Account(item), out until)
                && until > DateTime.UtcNow && until > item.DueUtc)
            {
                item.State = "retry";
                item.DueUtc = until;
                if (string.IsNullOrEmpty(item.Error)) item.Error = "当前账号 FLOOD_WAIT，等待冷却";
            }
        }

        readonly string path;
        readonly JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = 67108864 };
        public List<QueueItem> Items { get; private set; }
        public int MaxRetries { get; set; }

        public DownloadQueue(string path)
        {
            Items = new List<QueueItem>();
            MaxRetries = 5;
            this.path = path = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (!File.Exists(path)) return;
            Snapshot data = serializer.Deserialize<Snapshot>(File.ReadAllText(path));
            if (data == null || data.Version != 1 || data.Items == null || data.MaxRetries < 0 || data.MaxRetries > 10)
                throw new InvalidDataException("任务队列格式或版本不正确，已保留原文件。");
            MaxRetries = data.MaxRetries;
            if (data.Cooldowns != null) foreach (var pair in data.Cooldowns)
                if (pair.Value > DateTime.UtcNow) cooldowns[pair.Key] = pair.Value;
            var ids = new HashSet<string>();
            bool changed = false;
            foreach (var job in data.Items)
            {
                Guid id;
                if (job == null || !Guid.TryParseExact(job.Id, "N", out id) || !ids.Add(job.Id) || job.Options == null ||
                    job.IsVps != (job.Profile != null) || job.Urls == null || job.Files == null || job.StreamDone == null ||
                    job.Retries < 0 || job.Attempts < 0 || !Regex.IsMatch(job.State ?? "", @"^(waiting|running|retry|paused|done|failed|cancelled)\z"))
                    throw new InvalidDataException("队列任务损坏，已保留原文件。");
                if (job.State == "running")
                {
                    job.State = "waiting";
                    job.Recover = true;
                    job.Error = "上次运行中断，等待恢复";
                    changed = true;
                }
                Items.Add(job);
            }
            if (changed) Save();
        }

        public void Save()
        {
            if (MaxRetries < 0 || MaxRetries > 10) throw new ArgumentOutOfRangeException("MaxRetries");
            if (cooldowns.Count > 0) foreach (var item in Items) ApplyCooldown(item);
            var data = new Snapshot { Version = 1, MaxRetries = MaxRetries, Items = Items, Cooldowns = cooldowns };
            VpsRelayEngine.SaveAtomic(path, serializer.Serialize(data));
        }

        public void Add(QueueItem job)
        {
            if (job == null || job.Options == null || job.IsVps != (job.Profile != null) || Items.Exists(q => q.Id == job.Id))
                throw new ArgumentException("队列任务无效或重复");
            Items.Add(job);
            Save();
        }

        public QueueItem Take(bool remote)
        {
            if (Items.Exists(q => q.IsVps == remote && q.State == "running")) return null;
            DateTime now = DateTime.UtcNow;
            foreach (var job in Items)
            {
                if (job.IsVps != remote || (job.State != "waiting" && !(job.State == "retry" && job.DueUtc <= now))) continue;
                job.State = "running";
                job.Recover = job.Attempts > 0;
                job.Attempts++;
                job.Error = "";
                Save(); // Record ownership before starting the process.
                return job;
            }
            return null;
        }

        public void First(QueueItem job)
        {
            if (!Items.Remove(job)) return;
            Items.Insert(0, job);
            Save();
        }

        public void Pause(QueueItem job)
        {
            if (job.State != "running" && job.State != "waiting" && job.State != "retry") return;
            if (job.State == "running") job.Recover = true;
            job.State = "paused";
            Save();
        }

        public void Resume(QueueItem job)
        {
            if (job.State != "paused" && job.State != "failed") return;
            if (job.State == "failed") job.Retries = 0;
            job.State = job.DueUtc > DateTime.UtcNow ? "retry" : "waiting";
            Save();
        }

        public void Cancel(QueueItem job)
        {
            if (job.State == "done" || job.State == "cancelled") return;
            job.State = "cancelled";
            Save();
        }

        public void ClearFinished()
        {
            Items.RemoveAll(job => job.State == "done" || job.State == "cancelled");
            Save();
        }

        static readonly int[] Delays = { 5, 15, 30, 60, 120 };
        static readonly Regex Flood = new Regex(@"FLOOD(?:_PREMIUM)?[_ ]WAIT[_ :()=]*(\d+)", RegexOptions.IgnoreCase);
        static readonly Regex PauseError = new Regex(@"no space left|disk full|disk quota exceeded|insufficient disk|磁盘空间不足|空间不足|AUTH_KEY_(?:UNREGISTERED|INVALID|DUPLICATED)|SESSION_(?:REVOKED|EXPIRED)|not logged in|未登录|登录失效|请先登录", RegexOptions.IgnoreCase);
        static readonly Regex Permanent = new Regex(@"MESSAGE_ID_INVALID|MSG_ID_INVALID|CHANNEL_PRIVATE|USERNAME_NOT_OCCUPIED|permission denied|host key verification failed|消息已删除|无权访问|拒绝访问|分块响应错误|响应长度异常", RegexOptions.IgnoreCase);
        static readonly Regex Transient = new Regex(@"timeout|timed out|connection (?:reset|refused|closed|lost|aborted)|broken pipe|unexpected eof|network is unreachable|no route to host|temporary failure|deadline exceeded|actively refused|dial tcp|i/o timeout|server_error|rpc_call_fail|(?:http(?:/\d\.\d)?|status(?: code)?|error)[\s:=]*(?:429|50[0234])\b|\((?:429|50[0234])\)|超时|连接中断|连接被拒绝|强迫关闭|无法连接到远程服务器|无法从传输连接|回传提前中断|SHA-256 校验失败|隧道.*(?:断开|退出|失败)|SSH.*255|退出码\s*255", RegexOptions.IgnoreCase);

        public void Finish(QueueItem job, bool success, string error)
        {
            if (job.State != "running") return; // Ignore late callbacks after pause or cancel.
            error = error ?? "";
            job.Error = success ? "" : error.Substring(Math.Max(0, error.Length - 2048)).Trim();
            job.State = success ? "done" : "failed";
            if (!success)
            {
                job.Recover = true;
                int wait = 0;
                foreach (Match match in Flood.Matches(error))
                {
                    int seconds;
                    if (int.TryParse(match.Groups[1].Value, out seconds)) wait = Math.Max(wait, seconds);
                }
                if (wait > 0) cooldowns[Account(job)] = DateTime.UtcNow.AddSeconds(wait);
                if (PauseError.IsMatch(error)) job.State = "paused";
                else if (!Permanent.IsMatch(error) && job.Retries < MaxRetries && (wait > 0 || Transient.IsMatch(error)))
                {
                    job.State = "retry";
                    job.DueUtc = DateTime.UtcNow.AddSeconds(Math.Max(wait, Delays[Math.Min(job.Retries, Delays.Length - 1)]));
                    job.Retries++;
                }
            }
            Save();
        }
    }
}
