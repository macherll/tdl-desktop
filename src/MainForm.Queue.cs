using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace TdlGui
{
    public partial class MainForm
    {
        private DownloadQueue _queue;
        private QueueItem _activeLocal, _activeVps, _lastLocalJob;
        private FileStream _queueLease;
        private ModernListView _queueView;
        private Label _queueInfo;
        private NumericUpDown _retryLimit;
        private bool _dispatching, _queueBlocked, _exiting;
        private DateTime _nextDispatch;
        private string _localErrors = "";

        private void BuildQueuePage(Panel page)
        {
            var card = CreateCard("持久化任务队列与自动重试", "关闭软件或重启后自动恢复未完成任务 · 网络波动按退避策略自动重试，FLOOD_WAIT 按账号冷却");
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var bar = MakeFlowRow(true);
            var buttons = new[] {
                new KeyValuePair<string, int>("继续", 58),
                new KeyValuePair<string, int>("暂停", 58),
                new KeyValuePair<string, int>("取消任务", 82),
                new KeyValuePair<string, int>("置顶", 58),
                new KeyValuePair<string, int>("全部暂停", 82),
                new KeyValuePair<string, int>("全部继续", 82),
                new KeyValuePair<string, int>("重试失败", 82),
                new KeyValuePair<string, int>("清理已结束", 94)
            };
            foreach (var spec in buttons)
            {
                string title = spec.Key;
                var button = CreateSecondaryButton(title, spec.Value);
                if (title == "取消任务") button.Kind = ModernButtonKind.GhostDanger;
                button.Click += delegate { QueueCommand(title); };
                bar.Controls.Add(button);
            }
            bar.Controls.Add(MakeInlineLabel("最大重试次数:"));
            _retryLimit = MakeNumeric(0, 10, 5, 56);
            bar.Controls.Add(_retryLimit);
            layout.Controls.Add(bar, 0, 0);
            _queueInfo = MakeInlineLabel("正在加载任务…");
            _queueInfo.Tag = "muted";
            _queueInfo.Margin = Dpi.Pad(2, 6, 4, 8);
            layout.Controls.Add(_queueInfo, 0, 1);
            _queueView = new ModernListView { Dock = DockStyle.Fill, MultiSelect = true, ShowItemToolTips = true };
            _queueView.Columns.Add("任务 / 首个来源", Dpi.S(240));
            _queueView.Columns.Add("通道", Dpi.S(135));
            _queueView.Columns.Add("状态", Dpi.S(105));
            _queueView.Columns.Add("执行次数", Dpi.S(80));
            _queueView.Columns.Add("保存目录", Dpi.S(190));
            _queueView.Columns.Add("详情", Dpi.S(240));
            _queueView.DoubleClick += delegate {
                if (_queueView.SelectedItems.Count == 0) return;
                var job = (QueueItem)_queueView.SelectedItems[0].Tag;
                if (job.State == "running") ActivePageIndex = job.IsVps ? 5 : 0;
                else MessageBox.Show(this, job.Label + "\r\n" + job.Options.DownloadDir + "\r\n" + job.Error, "任务详情");
            };
            layout.Controls.Add(_queueView, 0, 2);
            card.Body.Controls.Add(layout);
            page.Controls.Add(card);
            Shown += delegate { OpenQueue(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TDL-Desktop")); };
            Disposed += delegate { if (_queueLease != null) _queueLease.Dispose(); };
        }

        private void OpenQueue(string folder)
        {
            if (_queue != null || _queueBlocked) return;
            try
            {
                Directory.CreateDirectory(folder);
                _queueLease = new FileStream(Path.Combine(folder, "queue.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                _queue = new DownloadQueue(Path.Combine(folder, "queue.json"));
                _retryLimit.Value = _queue.MaxRetries;
                _retryLimit.ValueChanged += delegate {
                    if (_queueBlocked) return;
                    try { _queue.MaxRetries = (int)_retryLimit.Value; _queue.Save(); }
                    catch (Exception ex) { BlockQueue(ex); }
                };
                RenderQueue();
                PumpQueue();
            }
            catch (Exception ex) { BlockQueue(ex); }
        }

        private void BlockQueue(Exception ex)
        {
            _queueBlocked = true;
            _queueInfo.Text = "队列已停止调度，请检查其他实例和存储权限后重启。" + ex.Message;
            AppendLog("[队列] " + _queueInfo.Text);
            if (!_exiting) MessageBox.Show(this, _queueInfo.Text, "无法读写队列", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private void EnqueueDownload(List<string> urls, List<string> files, bool resume, bool restart, VpsProfile node)
        {
            if (_queue == null || _queueBlocked) { ActivePageIndex = 6; return; }
            var options = new JavaScriptSerializer().Deserialize<AppSettings>(JsonUtil.Serialize(_settings));
            options.ProxyPresets.Clear();
            options.VpsProfiles.Clear();
            options.LastUrls = "";
            if (node == null) options.BinaryPath = _engine.Path;
            options.Proxy = "";
            int n = urls.Count + files.Count;
            string label = urls.Count > 0 ? urls[0] : (files.Count > 0 ? Path.GetFileName(files[0]) : "恢复旧版引擎会话");
            var job = new QueueItem {
                Label = n > 1 ? n + " 项 · " + label : label, Options = options, Profile = node,
                Urls = new List<string>(urls), Files = new List<string>(files), IsVps = node != null, Resume = resume, Restart = restart
            };
            try { _queue.Add(job); }
            catch (Exception ex) { BlockQueue(ex); return; }
            AppendLog("[队列] 已添加 " + job.Label);
            RenderQueue();
            PumpQueue();
            if (job.State == "waiting") ActivePageIndex = 6;
        }

        private void QueueCommand(string command)
        {
            if (_queueBlocked || _queue == null) return;
            var selected = new List<QueueItem>();
            foreach (ListViewItem row in _queueView.SelectedItems) selected.Add((QueueItem)row.Tag);
            if (command.StartsWith("全部") || command == "重试失败") selected = new List<QueueItem>(_queue.Items);
            if (command == "置顶") selected.Reverse();
            try
            {
                if (command == "清理已结束") _queue.ClearFinished();
                else foreach (var job in selected)
                {
                    if (job.State == "done" || job.State == "cancelled") continue;
                    bool active = job == _activeLocal || job == _activeVps;
                    if (command == "暂停" || command == "全部暂停" || command == "取消任务")
                    {
                        if (command == "取消任务") _queue.Cancel(job);
                        else if (job.State != "failed" && job.State != "paused") _queue.Pause(job);
                        if (active) StopQueueWorker(job);
                    }
                    else if (!active)
                    {
                        if (command == "置顶") _queue.First(job);
                        else if (job.State == "failed" && (command == "重试失败" || command == "继续")) _queue.Resume(job);
                        else if ((command == "继续" || command == "全部继续") && job.State == "paused") _queue.Resume(job);
                    }
                }
                RenderQueue();
                if (command == "继续" || command == "全部继续" || command == "重试失败") PumpQueue();
            }
            catch (Exception ex) { BlockQueue(ex); }
        }

        private void StopQueueWorker(QueueItem job)
        {
            if (job.IsVps) { _vpsStopRequested = true; KillVpsActiveProc(); }
            else { _stopRequested = true; KillDownloadProcess(); }
        }

        private void PauseActive(QueueItem job)
        {
            if (job == null) return;
            try { if (!_queueBlocked && job.State == "running") _queue.Pause(job); }
            catch (Exception ex) { BlockQueue(ex); }
            finally { StopQueueWorker(job); RenderQueue(); }
        }

        private void CancelPausedLocalQueueJob()
        {
            if (_queue == null || _queueBlocked || _lastLocalJob == null) return;
            if (_lastLocalJob == _activeLocal) return;
            if (_lastLocalJob.State != "paused" && _lastLocalJob.State != "failed" && _lastLocalJob.State != "retry") return;
            try
            {
                _queue.Cancel(_lastLocalJob);
                _queue.ClearFinished();
                _lastLocalJob = null;
                RenderQueue();
            }
            catch (Exception ex) { BlockQueue(ex); }
        }

        private void PumpQueue()
        {
            if (_queue == null || _queueBlocked || _dispatching || _exiting) return;
            _dispatching = true;
            try
            {
                if (_activeLocal == null && !_isRunning) Dispatch(false);
                if (!_queueBlocked && _activeVps == null && !_vpsRunning) Dispatch(true);
                if (!_queueBlocked && ActivePageIndex == 6) RenderQueue();
            }
            catch (Exception ex) { BlockQueue(ex); }
            finally { _dispatching = false; }
        }

        private void Dispatch(bool remote)
        {
            var job = _queue.Take(remote);
            if (job == null) return;
            if (remote) _activeVps = job; else { _activeLocal = job; _lastLocalJob = job; }
            try
            {
                if (remote) StartVpsWorker(job.Profile, job.Urls, false, job.Options);
                else StartLocalWorker(job);
            }
            catch (Exception ex)
            {
                if (remote) SetVpsRunningState(false); else SetRunningState(false);
                FinishQueue(job, false, ex.Message);
            }
        }

        private void FinishQueue(QueueItem job, bool success, string error)
        {
            if (job == null) return;
            if (job == _activeVps) _activeVps = null;
            if (job == _activeLocal) _activeLocal = null;
            if (_exiting || _queueBlocked) return;
            try
            {
                if (job.State == "running") _queue.Finish(job, success, error);
                if (!success) AppendLog("[队列] " + job.Label + " · " + QueueState(job) + " " + job.Error);
                RenderQueue();
                PumpQueue();
            }
            catch (Exception ex) { BlockQueue(ex); }
        }

        private static string QueueState(QueueItem job)
        {
            switch (job.State)
            {
                case "running": return "运行中";
                case "retry": return "重试 " + Math.Max(0, Math.Ceiling((job.DueUtc - DateTime.UtcNow).TotalSeconds)) + " 秒";
                case "paused": return "已暂停";
                case "cancelled": return "已取消";
                case "failed": return "失败";
                case "done": return "已完成";
                default: return "等待中";
            }
        }

        private void RenderQueue()
        {
            if (_queue == null || _queueBlocked) return;
            int active = 0, waiting = 0, failed = 0, paused = 0;
            var rows = _queueView.Items;
            var selected = new HashSet<QueueItem>();
            foreach (ListViewItem row in _queueView.SelectedItems) selected.Add((QueueItem)row.Tag);
            _queueView.BeginUpdate();
            try
            {
                for (int i = 0; i < _queue.Items.Count; i++)
                {
                    var job = _queue.Items[i];
                    if (job.State == "running") active++;
                    if (job.State == "waiting" || job.State == "retry") waiting++;
                    if (job.State == "failed") failed++;
                    if (job.State == "paused") paused++;
                    if (i == rows.Count) rows.Add(new ListViewItem(new[] { "", "", "", "", "", "" }));
                    var row = rows[i];
                    string[] cells = { job.Label, job.IsVps ? "VPS · " + job.Profile.Name : "本地", QueueState(job), job.Attempts.ToString(), job.Options.DownloadDir, job.Error ?? "" };
                    for (int j = 0; j < cells.Length; j++) if (row.SubItems[j].Text != cells[j]) row.SubItems[j].Text = cells[j];
                    row.Tag = job;
                    row.ToolTipText = job.Label + "\n" + job.Error;
                    row.Selected = selected.Contains(job);
                }
                while (rows.Count > _queue.Items.Count) rows.RemoveAt(rows.Count - 1);
            }
            finally { _queueView.EndUpdate(); }
            _queueInfo.Text = string.Format("共 {0}   ·   运行 {1}   ·   等待或重试 {2}   ·   暂停 {3}   ·   失败 {4}      双击运行中的任务查看文件进度", _queue.Items.Count, active, waiting, paused, failed);
        }
    }
}
