using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace TdlGui
{
    public class DownloadSessionSummary
    {
        public int CompletedCount;
        public int SkippedExisting;
        public int SkippedFiltered;
        public int SkippedDeleted;
        public List<string> FailedMessages = new List<string>();
        public List<HistoryRecord> CompletedRecords = new List<HistoryRecord>();
        public List<HistoryRecord> FailedRecords = new List<HistoryRecord>();
    }

    public class ProgressTracker
    {
        private static readonly Regex PercentRegex = new Regex(@"(\d+(?:\.\d+)?)%", RegexOptions.Compiled);
        private static readonly Regex SpeedRegex = new Regex(@"(\d+(?:\.\d+)?\s*(?:B|KB|KiB|MB|MiB|GB|GiB)/s)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex EtaRegex = new Regex(@"~?ETA:\s*([^;\]\r\n]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SizeInRegex = new Regex(@"\[(\d+(?:\.\d+)?\s*(?:B|KB|KiB|MB|MiB|GB|GiB))\s+in\s+([^;\]\r\n]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public readonly Dictionary<string, DownloadTaskRow> Tasks = new Dictionary<string, DownloadTaskRow>();
        public readonly List<string> TaskOrder = new List<string>();
        public readonly DownloadSessionSummary Summary = new DownloadSessionSummary();

        public string OverallSpeedText = "";
        public string ActiveRateLimitNotice = "";
        public int DoneCount = 0;
        public string LastLoggedLine = "";
        public DateTime SessionStartedAt = DateTime.Now;

        private readonly EngineKind _kind;

        public ProgressTracker(EngineKind kind)
        {
            _kind = kind;
        }

        public void Reset()
        {
            Tasks.Clear();
            TaskOrder.Clear();
            Summary.CompletedCount = 0;
            Summary.SkippedExisting = 0;
            Summary.SkippedFiltered = 0;
            Summary.SkippedDeleted = 0;
            Summary.FailedMessages.Clear();
            Summary.CompletedRecords.Clear();
            Summary.FailedRecords.Clear();
            OverallSpeedText = "";
            ActiveRateLimitNotice = "";
            DoneCount = 0;
            LastLoggedLine = "";
            SessionStartedAt = DateTime.Now;
        }

        /// <summary>
        /// Processes a line from stdout or stderr. Returns a log message if it should be appended to log, or null.
        /// </summary>
        public string ProcessLine(string rawLine, bool isErr, out bool uiChanged)
        {
            uiChanged = false;
            string clean = FormatUtil.AnsiRegex.Replace(rawLine ?? "", "").Trim();
            if (string.IsNullOrEmpty(clean)) return null;

            if (_kind == EngineKind.Tdln)
            {
                return ProcessTdlnLine(clean, isErr, out uiChanged);
            }
            return ProcessLegacyLine(clean, isErr, out uiChanged);
        }

        private string ProcessTdlnLine(string clean, bool isErr, out bool uiChanged)
        {
            uiChanged = false;
            if (clean.StartsWith("{") && clean.EndsWith("}"))
            {
                var obj = JsonUtil.ParseObject(clean);
                if (obj != null)
                {
                    if (isErr)
                    {
                        string evtType = JsonUtil.GetString(obj, "type", "");
                        if (evtType == "progress")
                        {
                            HandleTdlnProgress(obj);
                            uiChanged = true;
                            return null;
                        }
                        if (evtType == "rate_limit")
                        {
                            string tid = JsonUtil.GetString(obj, "task_id", "");
                            int waitSec = JsonUtil.GetInt(obj, "wait_seconds", 0);
                            bool prem = JsonUtil.GetBool(obj, "premium", false);
                            ActiveRateLimitNotice = string.Format("Telegram 限流冷却 {0}s{1}", waitSec, prem ? " (Premium)" : "");
                            if (!string.IsNullOrEmpty(tid) && Tasks.ContainsKey(tid))
                            {
                                Tasks[tid].State = "rate_limited";
                                Tasks[tid].RateLimitWaitSec = waitSec;
                                Tasks[tid].RateLimitUntilUtc = DateTime.UtcNow.AddSeconds(waitSec);
                            }
                            uiChanged = true;
                            return "[限流] " + ActiveRateLimitNotice;
                        }
                        if (evtType == "resync")
                        {
                            return null;
                        }
                        // --json-errors record
                        string errMsg = JsonUtil.GetString(obj, "message", "");
                        if (string.IsNullOrEmpty(errMsg)) errMsg = JsonUtil.GetString(obj, "error", "");
                        if (!string.IsNullOrEmpty(errMsg))
                        {
                            string code = JsonUtil.GetString(obj, "code", "");
                            return string.IsNullOrEmpty(code)
                                ? ("[错误] " + errMsg)
                                : string.Format("[错误/{0}] {1}", code, errMsg);
                        }
                    }
                    else
                    {
                        // stdout: either DlItemJson (has destination + task_id) or DlSummaryJson (has completed array)
                        if (obj.ContainsKey("completed"))
                        {
                            HandleTdlnSummary(obj);
                            uiChanged = true;
                            return string.Format("[汇总] 完成 {0}，跳过已有 {1}，过滤跳过 {2}，已删除 {3}，失败 {4}",
                                Summary.CompletedCount, Summary.SkippedExisting, Summary.SkippedFiltered,
                                Summary.SkippedDeleted, Summary.FailedMessages.Count);
                        }
                        if (obj.ContainsKey("destination") && obj.ContainsKey("task_id"))
                        {
                            string tid = JsonUtil.GetString(obj, "task_id", "");
                            string dest = JsonUtil.GetString(obj, "destination", "");
                            long total = JsonUtil.GetLong(obj, "total_bytes", 0);
                            long resumed = JsonUtil.GetLong(obj, "resumed_bytes", 0);
                            var row = GetOrCreateTask(tid);
                            row.Destination = dest;
                            if (!string.IsNullOrEmpty(dest)) row.DisplayName = Path.GetFileName(dest);
                            row.TotalBytes = total;
                            row.BytesDone = total;
                            row.State = "completed";
                            row.BytesPerSec = 0;
                            row.EtaSeconds = 0;
                            RecalcDoneCount();
                            uiChanged = true;
                            string resumeNote = resumed > 0 ? string.Format(" (续传 {0})", FormatUtil.FormatBytes(resumed)) : "";
                            return string.Format("[完成] {0} ({1}{2})", row.DisplayName, FormatUtil.FormatBytes(total), resumeNote);
                        }
                    }
                }
            }

            if (clean == LastLoggedLine) return null;
            LastLoggedLine = clean;
            return (isErr ? "[输出] " : "[信息] ") + clean;
        }

        private void HandleTdlnProgress(Dictionary<string, object> obj)
        {
            string tid = JsonUtil.GetString(obj, "task_id", "");
            if (string.IsNullOrEmpty(tid)) return;

            var row = GetOrCreateTask(tid);
            row.State = JsonUtil.GetString(obj, "state", row.State);
            row.BytesDone = JsonUtil.GetLong(obj, "bytes_done", row.BytesDone);
            row.TotalBytes = JsonUtil.GetLong(obj, "total_bytes", row.TotalBytes);
            row.ChunksDone = JsonUtil.GetLong(obj, "chunks_done", row.ChunksDone);
            row.TotalChunks = JsonUtil.GetLong(obj, "total_chunks", row.TotalChunks);
            row.BytesPerSec = JsonUtil.GetDouble(obj, "bytes_per_sec", 0);
            if (obj.ContainsKey("eta_seconds") && obj["eta_seconds"] != null)
                row.EtaSeconds = JsonUtil.GetDouble(obj, "eta_seconds", -1);
            else
                row.EtaSeconds = -1;
            row.ActiveWorkers = JsonUtil.GetInt(obj, "active_workers", row.ActiveWorkers);
            row.TargetWorkers = JsonUtil.GetInt(obj, "target_workers", row.TargetWorkers);

            if (row.State == "running" && ActiveRateLimitNotice.Length > 0 && row.BytesPerSec > 0)
            {
                ActiveRateLimitNotice = "";
            }
            RecalcOverallSpeed();
            RecalcDoneCount();
        }

        private void HandleTdlnSummary(Dictionary<string, object> obj)
        {
            Summary.SkippedExisting = JsonUtil.GetInt(obj, "skipped_existing", 0);
            Summary.SkippedFiltered = JsonUtil.GetInt(obj, "skipped_filtered", 0);
            Summary.SkippedDeleted = JsonUtil.GetInt(obj, "skipped_deleted", 0);

            double elapsed = Math.Max(0.1, (DateTime.Now - SessionStartedAt).TotalSeconds);
            string nowStr = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

            object[] completed = JsonUtil.GetArray(obj, "completed");
            if (completed != null)
            {
                Summary.CompletedCount = completed.Length;
                foreach (object co in completed)
                {
                    var d = co as Dictionary<string, object>;
                    if (d == null) continue;
                    string tid = JsonUtil.GetString(d, "task_id", "");
                    string dest = JsonUtil.GetString(d, "destination", "");
                    long total = JsonUtil.GetLong(d, "total_bytes", 0);
                    long resumed = JsonUtil.GetLong(d, "resumed_bytes", 0);
                    var row = GetOrCreateTask(tid);
                    row.Destination = dest;
                    if (!string.IsNullOrEmpty(dest)) row.DisplayName = Path.GetFileName(dest);
                    row.TotalBytes = total;
                    row.BytesDone = total;
                    row.State = "completed";

                    var rec = new HistoryRecord();
                    rec.Timestamp = nowStr;
                    rec.Status = "completed";
                    rec.Destination = dest;
                    rec.FileName = string.IsNullOrEmpty(dest) ? FormatUtil.ShortTaskId(tid) : Path.GetFileName(dest);
                    rec.TotalBytes = total;
                    rec.ResumedBytes = resumed;
                    rec.ElapsedSeconds = Math.Round(elapsed, 1);
                    rec.Engine = "tdln";
                    Summary.CompletedRecords.Add(rec);
                }
            }

            object[] failed = JsonUtil.GetArray(obj, "failed");
            if (failed != null)
            {
                foreach (object fo in failed)
                {
                    var d = fo as Dictionary<string, object>;
                    if (d == null) continue;
                    string src = JsonUtil.GetString(d, "source", "");
                    string err = JsonUtil.GetString(d, "error", "");
                    Summary.FailedMessages.Add(src + ": " + err);

                    var rec = new HistoryRecord();
                    rec.Timestamp = nowStr;
                    rec.Status = "failed";
                    rec.FileName = src;
                    rec.Source = src;
                    rec.Error = err;
                    rec.ElapsedSeconds = Math.Round(elapsed, 1);
                    rec.Engine = "tdln";
                    Summary.FailedRecords.Add(rec);
                }
            }
            RecalcDoneCount();
        }

        private string ProcessLegacyLine(string clean, bool isErr, out bool uiChanged)
        {
            uiChanged = false;
            if (clean.StartsWith("CPU:") && clean.Contains("Goroutines:")) return null;

            bool isProgress = clean.Contains("[#") || clean.Contains("[.") ||
                              SpeedRegex.IsMatch(clean) || PercentRegex.IsMatch(clean) ||
                              clean.Contains("done!");

            if (!isProgress)
            {
                if (clean == LastLoggedLine) return null;
                LastLoggedLine = clean;
                return (isErr ? "[输出] " : "[信息] ") + clean;
            }

            Match mp = PercentRegex.Match(clean);
            Match ms = SpeedRegex.Match(clean);
            Match me = EtaRegex.Match(clean);
            Match msz = SizeInRegex.Match(clean);

            if (clean.StartsWith("["))
            {
                if (ms.Success)
                {
                    OverallSpeedText = ms.Groups[1].Value.Trim();
                    uiChanged = true;
                }
                return null;
            }

            string taskKey = clean;
            int cut = -1;
            string[] seps = new string[] { " ->", " ~", " ..." };
            foreach (string sep in seps)
            {
                int idx = clean.IndexOf(sep);
                if (idx > 0 && (cut < 0 || idx < cut)) cut = idx;
            }
            if (cut > 0) taskKey = clean.Substring(0, cut).Trim();

            var row = GetOrCreateTask(taskKey);
            row.DisplayName = taskKey;
            bool isDone = clean.Contains("done!");

            if (isDone)
            {
                bool wasDone = row.State == "completed";
                row.State = "completed";
                row.FallbackPercent = 100.0;
                row.FallbackSpeedText = "";
                row.FallbackEtaText = "";
                RecalcDoneCount();
                uiChanged = true;
                if (!wasDone)
                {
                    var rec = new HistoryRecord();
                    rec.Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                    rec.Status = "completed";
                    rec.FileName = taskKey;
                    rec.ElapsedSeconds = Math.Round((DateTime.Now - row.StartedAt).TotalSeconds, 1);
                    rec.Engine = "tdl";
                    Summary.CompletedRecords.Add(rec);
                    Summary.CompletedCount++;
                }
                if (clean != LastLoggedLine)
                {
                    LastLoggedLine = clean;
                    return "[完成] " + clean;
                }
                return null;
            }

            row.State = "running";
            if (mp.Success)
            {
                double pct;
                if (double.TryParse(mp.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out pct))
                    row.FallbackPercent = pct;
            }
            if (msz.Success) row.FallbackSizeText = msz.Groups[1].Value.Trim();
            if (ms.Success) row.FallbackSpeedText = ms.Groups[1].Value.Trim();
            if (me.Success) row.FallbackEtaText = me.Groups[1].Value.Trim();
            uiChanged = true;
            return null;
        }

        private DownloadTaskRow GetOrCreateTask(string taskId)
        {
            if (Tasks.ContainsKey(taskId)) return Tasks[taskId];
            var row = new DownloadTaskRow();
            row.TaskId = taskId;
            row.DisplayName = _kind == EngineKind.Tdln ? ("任务 #" + FormatUtil.ShortTaskId(taskId)) : taskId;
            Tasks[taskId] = row;
            TaskOrder.Add(taskId);
            return row;
        }

        private void RecalcOverallSpeed()
        {
            double totalSpeed = 0;
            foreach (var kv in Tasks)
            {
                if (kv.Value.State == "running" && kv.Value.BytesPerSec > 0)
                    totalSpeed += kv.Value.BytesPerSec;
            }
            OverallSpeedText = totalSpeed > 0 ? FormatUtil.FormatSpeed(totalSpeed) : "";
        }

        private void RecalcDoneCount()
        {
            int done = 0;
            foreach (var kv in Tasks)
            {
                if (kv.Value.State == "completed") done++;
            }
            DoneCount = Math.Max(done, Summary.CompletedCount);
        }

        public int ActiveCount()
        {
            int active = 0;
            foreach (var kv in Tasks)
            {
                string st = kv.Value.State;
                if (st == "running" || st == "queued" || st == "rate_limited") active++;
            }
            return active;
        }

        public void MarkActiveStopped()
        {
            foreach (var kv in Tasks)
            {
                var row = kv.Value;
                if (row.State == "running" || row.State == "queued" || row.State == "rate_limited")
                {
                    row.State = "stopped";
                    row.BytesPerSec = 0;
                    row.EtaSeconds = -1;
                    row.ActiveWorkers = 0;
                    row.RateLimitWaitSec = 0;
                    row.FallbackSpeedText = "";
                    row.FallbackEtaText = "";
                }
            }
            ActiveRateLimitNotice = "";
            RecalcOverallSpeed();
        }

        public bool RemoveTask(string taskId)
        {
            if (string.IsNullOrEmpty(taskId)) return false;
            bool removed = Tasks.Remove(taskId);
            TaskOrder.Remove(taskId);
            if (removed)
            {
                RecalcOverallSpeed();
                RecalcDoneCount();
            }
            return removed;
        }
    }
}
