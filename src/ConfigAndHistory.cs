using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace TdlGui
{
    public static class ConfigStore
    {
        public static AppSettings Load(string configPath)
        {
            var cfg = new AppSettings();
            if (!File.Exists(configPath)) return cfg;
            try
            {
                foreach (string line in File.ReadAllLines(configPath, Encoding.UTF8))
                {
                    int idx = line.IndexOf('=');
                    if (idx <= 0) continue;
                    string k = line.Substring(0, idx).Trim();
                    string v = line.Substring(idx + 1).Trim();
                    int iv;
                    bool bv;
                    decimal dv;

                    if (k == "binary_path") cfg.BinaryPath = v;
                    else if (k == "namespace" && v.Length > 0) cfg.Namespace = v;
                    else if (k == "dir" && v.Length > 0) cfg.DownloadDir = v;
                    else if (k == "proxy") cfg.Proxy = v;
                    else if (k == "proxy_presets" && v.Length > 0)
                    {
                        cfg.ProxyPresets.Clear();
                        foreach (string p in v.Split('|'))
                        {
                            string tp = p.Trim();
                            if (tp.Length > 0 && !cfg.ProxyPresets.Contains(tp))
                                cfg.ProxyPresets.Add(tp);
                        }
                    }
                    else if (k == "speed_preset" && v.Length > 0) cfg.SpeedPreset = v;
                    else if (k == "threads" && int.TryParse(v, out iv)) cfg.Threads = Clamp(iv, 1, 64);
                    else if (k == "limit" && int.TryParse(v, out iv)) cfg.Limit = Clamp(iv, 1, 32);
                    else if (k == "pool" && int.TryParse(v, out iv)) cfg.Pool = Clamp(iv, 0, 64);
                    else if (k == "chunk_size_kb" && int.TryParse(v, out iv)) cfg.ChunkSizeKb = Clamp(iv, 0, 512);
                    else if (k == "delay") cfg.Delay = v;
                    else if (k == "group" && bool.TryParse(v, out bv)) cfg.Group = bv;
                    else if (k == "skip_same" && bool.TryParse(v, out bv)) cfg.SkipSame = bv;
                    else if (k == "keep_orig_name" && bool.TryParse(v, out bv)) cfg.KeepOrigName = bv;
                    else if (k == "takeout" && bool.TryParse(v, out bv)) cfg.Takeout = bv;
                    else if (k == "overwrite" && bool.TryParse(v, out bv)) cfg.Overwrite = bv;
                    else if (k == "rewrite_ext" && bool.TryParse(v, out bv)) cfg.RewriteExt = bv;
                    else if (k == "desc" && bool.TryParse(v, out bv)) cfg.Desc = bv;
                    else if (k == "include_ext") cfg.IncludeExt = v;
                    else if (k == "exclude_ext") cfg.ExcludeExt = v;
                    else if (k == "mime_filter") cfg.MimeFilter = v;
                    else if (k == "min_size_mb" && decimal.TryParse(v, NumberStyles.Any, CultureInfo.InvariantCulture, out dv)) cfg.MinSizeMb = Math.Max(0, dv);
                    else if (k == "max_size_mb" && decimal.TryParse(v, NumberStyles.Any, CultureInfo.InvariantCulture, out dv)) cfg.MaxSizeMb = Math.Max(0, dv);
                    else if (k == "serve_port" && int.TryParse(v, out iv)) cfg.ServePort = Clamp(iv, 1024, 65535);
                    else if (k == "player_path") cfg.PlayerPath = v;
                    else if (k == "last_urls_b64") cfg.LastUrls = Encoding.UTF8.GetString(Convert.FromBase64String(v));
                    else if (k == "last_urls") cfg.LastUrls = v.Replace("\\n", Environment.NewLine);
                    else if (k == "dark_mode" && bool.TryParse(v, out bv)) cfg.DarkMode = bv;
                    else if (k == "active_vps") cfg.ActiveVpsName = v;
                    else if (k == "vps_profiles_json" && v.Length > 0)
                    {
                        cfg.VpsProfiles = ParseVpsProfilesJson(v);
                    }
                }
            }
            catch { }
            return cfg;
        }

        public static void Save(string configPath, AppSettings cfg)
        {
            try
            {
                var lines = new List<string>();
                lines.Add("binary_path=" + (cfg.BinaryPath ?? ""));
                lines.Add("namespace=" + (string.IsNullOrEmpty(cfg.Namespace) ? "default" : cfg.Namespace));
                lines.Add("dir=" + (cfg.DownloadDir ?? ""));
                lines.Add("proxy=" + (cfg.Proxy ?? ""));
                lines.Add("proxy_presets=" + string.Join("|", cfg.ProxyPresets.ToArray()));
                lines.Add("speed_preset=" + (string.IsNullOrEmpty(cfg.SpeedPreset) ? "custom" : cfg.SpeedPreset));
                lines.Add("threads=" + cfg.Threads);
                lines.Add("limit=" + cfg.Limit);
                lines.Add("pool=" + cfg.Pool);
                lines.Add("chunk_size_kb=" + cfg.ChunkSizeKb);
                lines.Add("delay=" + (cfg.Delay ?? ""));
                lines.Add("group=" + cfg.Group);
                lines.Add("skip_same=" + cfg.SkipSame);
                lines.Add("keep_orig_name=" + cfg.KeepOrigName);
                lines.Add("takeout=" + cfg.Takeout);
                lines.Add("overwrite=" + cfg.Overwrite);
                lines.Add("rewrite_ext=" + cfg.RewriteExt);
                lines.Add("desc=" + cfg.Desc);
                lines.Add("include_ext=" + (cfg.IncludeExt ?? ""));
                lines.Add("exclude_ext=" + (cfg.ExcludeExt ?? ""));
                lines.Add("mime_filter=" + (cfg.MimeFilter ?? ""));
                lines.Add("min_size_mb=" + cfg.MinSizeMb.ToString(CultureInfo.InvariantCulture));
                lines.Add("max_size_mb=" + cfg.MaxSizeMb.ToString(CultureInfo.InvariantCulture));
                lines.Add("serve_port=" + cfg.ServePort);
                lines.Add("player_path=" + (cfg.PlayerPath ?? ""));
                lines.Add("last_urls_b64=" + Convert.ToBase64String(Encoding.UTF8.GetBytes(cfg.LastUrls ?? "")));
                lines.Add("dark_mode=" + cfg.DarkMode);
                lines.Add("active_vps=" + (cfg.ActiveVpsName ?? ""));
                lines.Add("vps_profiles_json=" + SerializeVpsProfilesJson(cfg.VpsProfiles));
                VpsRelayEngine.SaveAtomic(configPath, string.Join(Environment.NewLine, lines.ToArray()) + Environment.NewLine);
            }
            catch { }
        }

        private static List<VpsProfile> ParseVpsProfilesJson(string json)
        {
            var list = new List<VpsProfile>();
            try
            {
                object parsed = JsonUtil.Parse(json);
                object[] arr = parsed as object[];
                if (arr == null) return list;
                foreach (object o in arr)
                {
                    var d = o as Dictionary<string, object>;
                    if (d == null) continue;
                    var p = new VpsProfile();
                    p.Name = JsonUtil.GetString(d, "Name", "VPS");
                    p.Host = JsonUtil.GetString(d, "Host", "");
                    p.Port = Clamp(JsonUtil.GetInt(d, "Port", 22), 1, 65535);
                    p.User = JsonUtil.GetString(d, "User", "root");
                    p.KeyPath = JsonUtil.GetString(d, "KeyPath", "");
                    p.RemoteDir = JsonUtil.GetString(d, "RemoteDir", "/root/tdl_relay");
                    p.PullThreads = Clamp(JsonUtil.GetInt(d, "PullThreads", 8), 1, 32);
                    p.AutoCleanup = JsonUtil.GetBool(d, "AutoCleanup", true);
                    p.RelayMode = JsonUtil.GetString(d, "RelayMode", "staged");
                    p.RemoteThreads = Clamp(JsonUtil.GetInt(d, "RemoteThreads", 8), 1, 64);
                    p.RemoteLimit = Clamp(JsonUtil.GetInt(d, "RemoteLimit", 2), 1, 16);
                    p.RemotePool = Clamp(JsonUtil.GetInt(d, "RemotePool", 16), 1, 64);
                    list.Add(p);
                }
            }
            catch { }
            return list;
        }

        private static string SerializeVpsProfilesJson(List<VpsProfile> profiles)
        {
            if (profiles == null || profiles.Count == 0) return "[]";
            try
            {
                return JsonUtil.Serialize(profiles);
            }
            catch
            {
                return "[]";
            }
        }

        private static int Clamp(int val, int min, int max)
        {
            if (val < min) return min;
            if (val > max) return max;
            return val;
        }
    }

    public static class HistoryStore
    {
        private const int MaxRecords = 200;

        public static List<HistoryRecord> Load(string historyPath)
        {
            var list = new List<HistoryRecord>();
            if (!File.Exists(historyPath)) return list;
            try
            {
                string json = File.ReadAllText(historyPath, Encoding.UTF8);
                object parsed = JsonUtil.Parse(json);
                object[] arr = parsed as object[];
                if (arr == null) return list;
                foreach (object o in arr)
                {
                    var d = o as Dictionary<string, object>;
                    if (d == null) continue;
                    var rec = new HistoryRecord();
                    rec.Timestamp = JsonUtil.GetString(d, "Timestamp", "");
                    rec.Status = JsonUtil.GetString(d, "Status", "completed");
                    rec.FileName = JsonUtil.GetString(d, "FileName", "");
                    rec.Destination = JsonUtil.GetString(d, "Destination", "");
                    rec.TotalBytes = JsonUtil.GetLong(d, "TotalBytes", 0);
                    rec.ResumedBytes = JsonUtil.GetLong(d, "ResumedBytes", 0);
                    rec.ElapsedSeconds = JsonUtil.GetDouble(d, "ElapsedSeconds", 0);
                    rec.Source = JsonUtil.GetString(d, "Source", "");
                    rec.Error = JsonUtil.GetString(d, "Error", "");
                    rec.Engine = JsonUtil.GetString(d, "Engine", "tdln");
                    list.Add(rec);
                }
            }
            catch { }
            return list;
        }

        public static void Save(string historyPath, List<HistoryRecord> records)
        {
            try
            {
                if (records.Count > MaxRecords)
                {
                    records.RemoveRange(MaxRecords, records.Count - MaxRecords);
                }
                string json = JsonUtil.Serialize(records);
                VpsRelayEngine.SaveAtomic(historyPath, json);
            }
            catch { }
        }
    }
}
