using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace TdlGui
{
    public partial class MainForm
    {
        // Tab 3: Serve / Stream controls
        private TextBox _txtServeUrls;
        private NumericUpDown _numServePort;
        private CheckBox _chkServeTakeout;
        private TextBox _txtPlayerPath;
        private Button _btnBrowsePlayer;
        private Button _btnServeStart;
        private Button _btnServeStop;
        private Label _lblServeStatus;
        private TextBox _txtServeToken;
        private CheckBox _chkShowToken;
        private ListView _lvServeItems;
        private Button _btnPlaySelected;
        private Button _btnCopyMpv;
        private Button _btnCopyCurl;
        private Button _btnCopyStreamUrl;

        private Process _serveProc;
        private readonly object _serveProcLock = new object();
        private volatile bool _serveRunning;
        private string _serveBaseUrl = "";
        private string _serveToken = "";

        private void BuildServeTab(Panel page)
        {
            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(0);
            root.ColumnCount = 1;
            root.RowCount = 4;
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.S(116)));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.S(120)));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.Controls.Add(root);

            // 1. Source URLs
            var grpSrc = CreateCard("边下边播源", "Telegram 链接或导出 JSON · 仅监听 127.0.0.1 + Bearer Token 鉴权");
            _txtServeUrls = new TextBox();
            _txtServeUrls.Multiline = true;
            _txtServeUrls.ScrollBars = ScrollBars.Vertical;
            _txtServeUrls.Dock = DockStyle.Fill;
            _txtServeUrls.Font = new Font("Consolas", 9.25f);
            _txtServeUrls.BorderStyle = BorderStyle.FixedSingle;
            grpSrc.Body.Controls.Add(_txtServeUrls);
            root.Controls.Add(grpSrc, 0, 0);

            // 2. Serve Config
            var grpCfg = CreateCard("串流服务设置与本地播放器", "支持 mpv / PotPlayer HTTP Range 拖动播放");
            var cfgGrid = new TableLayoutPanel();
            cfgGrid.Dock = DockStyle.Fill;
            cfgGrid.ColumnCount = 3;
            cfgGrid.RowCount = 2;
            cfgGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            cfgGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            cfgGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            cfgGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.S(36)));
            cfgGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.S(36)));

            cfgGrid.Controls.Add(MakeGridLabel("监听端口："), 0, 0);
            var portFlow = MakeFlowRow(true);
            _numServePort = MakeNumeric(1024, 65535, 8080, 78);
            portFlow.Controls.Add(_numServePort);

            _chkServeTakeout = MakeCheck("使用 Takeout 通道 (--takeout)", false);
            portFlow.Controls.Add(_chkServeTakeout);

            var lblTokenCap = MakeInlineLabel("Bearer Token:");
            lblTokenCap.Margin = Dpi.Pad(10, 7, 4, 2);
            portFlow.Controls.Add(lblTokenCap);

            _txtServeToken = new TextBox();
            _txtServeToken.Width = Dpi.S(220);
            _txtServeToken.ReadOnly = true;
            _txtServeToken.UseSystemPasswordChar = true;
            _txtServeToken.Margin = Dpi.Pad(2, 4, 6, 2);
            portFlow.Controls.Add(_txtServeToken);

            _chkShowToken = MakeCheck("显示", false);
            _chkShowToken.CheckedChanged += delegate { _txtServeToken.UseSystemPasswordChar = !_chkShowToken.Checked; };
            portFlow.Controls.Add(_chkShowToken);

            cfgGrid.SetColumnSpan(portFlow, 2);
            cfgGrid.Controls.Add(portFlow, 1, 0);

            cfgGrid.Controls.Add(MakeGridLabel("播放器路径："), 0, 1);
            _txtPlayerPath = new TextBox();
            _txtPlayerPath.Dock = DockStyle.Fill;
            _txtPlayerPath.Margin = Dpi.Pad(2, 4, 6, 4);
            cfgGrid.Controls.Add(_txtPlayerPath, 1, 1);

            _btnBrowsePlayer = CreateSecondaryButton("选择播放器", 90);
            _btnBrowsePlayer.Margin = Dpi.Pad(2, 2, 0, 2);
            _btnBrowsePlayer.Click += delegate
            {
                using (var dlg = new OpenFileDialog())
                {
                    dlg.Title = "选择 mpv.exe 或 PotPlayerMini64.exe";
                    dlg.Filter = "播放器 (*.exe)|*.exe";
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        _txtPlayerPath.Text = dlg.FileName;
                        SaveSettingsFromUi();
                    }
                }
            };
            cfgGrid.Controls.Add(_btnBrowsePlayer, 2, 1);

            grpCfg.Body.Controls.Add(cfgGrid);
            root.Controls.Add(grpCfg, 0, 1);

            // 3. Action Buttons
            var actBar = MakeFlowRow(true);
            actBar.Padding = Dpi.Pad(2, 4, 0, 4);

            _btnServeStart = CreatePrimaryButton("启动串流服务 (--serve)", 168, Color.FromArgb(14, 165, 233));
            _btnServeStart.Click += delegate { StartServeSession(); };

            _btnServeStop = CreateDangerButton("停止服务", 96);
            _btnServeStop.Enabled = false;
            _btnServeStop.Margin = Dpi.Pad(8, 2, 12, 2);
            _btnServeStop.Click += delegate { StopServeProcess(); };

            _lblServeStatus = MakeInlineLabel("状态：未启动（支持 mpv / PotPlayer HTTP Range 拖动播放）");
            _lblServeStatus.Tag = "keepcolor";
            _lblServeStatus.ForeColor = UiTheme.Current.TextMuted;

            actBar.Controls.Add(_btnServeStart);
            actBar.Controls.Add(_btnServeStop);
            actBar.Controls.Add(_lblServeStatus);
            root.Controls.Add(actBar, 0, 2);

            // 4. Streamable Media List
            var grpList = CreateCard("可串流播放媒体列表", "Allowlist · 双击直接用播放器打开");
            var listLayout = new TableLayoutPanel();
            listLayout.Dock = DockStyle.Fill;
            listLayout.ColumnCount = 1;
            listLayout.RowCount = 2;
            listLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            listLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _lvServeItems = new ModernListView();
            _lvServeItems.Dock = DockStyle.Fill;
            _lvServeItems.Columns.Add("文件名", Dpi.S(290));
            _lvServeItems.Columns.Add("大小", Dpi.S(110));
            _lvServeItems.Columns.Add("路由", Dpi.S(150));
            _lvServeItems.Columns.Add("本机串流地址", Dpi.S(380));
            _lvServeItems.DoubleClick += OnPlaySelectedStreamClick;
            listLayout.Controls.Add(_lvServeItems, 0, 0);

            var itemBar = MakeFlowRow(true);
            itemBar.Padding = Dpi.Pad(0, 6, 0, 0);

            _btnPlaySelected = CreatePrimaryButton("用播放器打开选中项", 148, Color.FromArgb(16, 185, 129));
            _btnPlaySelected.Click += OnPlaySelectedStreamClick;

            _btnCopyMpv = CreateSecondaryButton("复制 mpv 命令", 112);
            _btnCopyMpv.Height = _btnPlaySelected.Height;
            _btnCopyMpv.Margin = Dpi.Pad(8, 2, 2, 2);
            _btnCopyMpv.Click += OnCopyMpvCommandClick;

            _btnCopyCurl = CreateSecondaryButton("复制 curl 命令", 112);
            _btnCopyCurl.Height = _btnPlaySelected.Height;
            _btnCopyCurl.Margin = Dpi.Pad(6, 2, 2, 2);
            _btnCopyCurl.Click += OnCopyCurlCommandClick;

            _btnCopyStreamUrl = CreateSecondaryButton("复制地址与 Token", 128);
            _btnCopyStreamUrl.Height = _btnPlaySelected.Height;
            _btnCopyStreamUrl.Margin = Dpi.Pad(6, 2, 2, 2);
            _btnCopyStreamUrl.Click += OnCopyStreamInfoClick;

            itemBar.Controls.Add(_btnPlaySelected);
            itemBar.Controls.Add(_btnCopyMpv);
            itemBar.Controls.Add(_btnCopyCurl);
            itemBar.Controls.Add(_btnCopyStreamUrl);
            listLayout.Controls.Add(itemBar, 0, 1);

            grpList.Body.Controls.Add(listLayout);
            root.Controls.Add(grpList, 0, 3);
        }

        private void StartServeSession()
        {
            if (_serveRunning)
            {
                StopServeProcess();
            }
            if (!_engine.IsAvailable)
            {
                MessageBox.Show("未找到 tdln.exe 或 tdl.exe。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            List<string> urls = FormatUtil.ExtractUrls(_txtServeUrls.Text);
            List<string> files = FormatUtil.ExtractExportJsonPaths(_txtServeUrls.Text);
            if (urls.Count == 0 && files.Count == 0)
            {
                MessageBox.Show("请输入至少一条 Telegram 消息链接或导出 JSON 文件路径。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            SaveSettingsFromUi();
            int port = (int)_numServePort.Value;
            string args = EngineAdapter.BuildServeArgs(_engine.Kind, _settings, urls, files, port, _chkServeTakeout.Checked);

            _serveRunning = true;
            _serveBaseUrl = "";
            _serveToken = "";
            _txtServeToken.Text = "";
            _lvServeItems.Items.Clear();
            _btnServeStart.Enabled = false;
            _btnServeStop.Enabled = true;
            _lblServeStatus.Text = "状态：正在启动本地串流服务...";
            _lblServeStatus.ForeColor = Color.FromArgb(34, 158, 217);
            AppendLog(string.Format("[串流] {0} {1}", Path.GetFileName(_engine.Path), args));

            var psi = new ProcessStartInfo();
            psi.FileName = _engine.Path;
            psi.Arguments = args;
            psi.WorkingDirectory = _baseDir;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = System.Text.Encoding.UTF8;
            psi.StandardErrorEncoding = System.Text.Encoding.UTF8;
            psi.EnvironmentVariables["NO_COLOR"] = "1";

            try
            {
                var p = new Process();
                p.StartInfo = psi;
                p.EnableRaisingEvents = true;
                p.Exited += delegate
                {
                    lock (_serveProcLock)
                    {
                        if (_serveProc == p) { try { _serveProc.Dispose(); } catch { } _serveProc = null; }
                    }
                    SafeUi(delegate
                    {
                        _serveRunning = false;
                        _btnServeStart.Enabled = true;
                        _btnServeStop.Enabled = false;
                        _lblServeStatus.Text = "状态：串流服务已停止";
                        _lblServeStatus.ForeColor = Color.FromArgb(100, 116, 139);
                    });
                };

                p.OutputDataReceived += delegate(object s, DataReceivedEventArgs ev)
                {
                    if (string.IsNullOrEmpty(ev.Data)) return;
                    HandleServeOutputLine(ev.Data, false);
                };
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs ev)
                {
                    if (string.IsNullOrEmpty(ev.Data)) return;
                    HandleServeOutputLine(ev.Data, true);
                };

                lock (_serveProcLock) { _serveProc = p; }
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
            }
            catch (Exception ex)
            {
                _serveRunning = false;
                _btnServeStart.Enabled = true;
                _btnServeStop.Enabled = false;
                _lblServeStatus.Text = "状态：启动失败 - " + ex.Message;
                _lblServeStatus.ForeColor = Color.FromArgb(185, 28, 28);
            }
        }

        private void HandleServeOutputLine(string rawLine, bool isErr)
        {
            string clean = FormatUtil.AnsiRegex.Replace(rawLine, "").Trim();
            if (string.IsNullOrEmpty(clean)) return;

            if (!isErr && clean.StartsWith("{") && clean.EndsWith("}"))
            {
                var obj = JsonUtil.ParseObject(clean);
                if (obj != null && obj.ContainsKey("url"))
                {
                    string url = JsonUtil.GetString(obj, "url", "");
                    string token = JsonUtil.GetString(obj, "token", "");
                    int count = JsonUtil.GetInt(obj, "allowlist_count", 0);
                    _serveBaseUrl = url;
                    _serveToken = token;

                    SafeUi(delegate
                    {
                        _txtServeToken.Text = token;
                        _lblServeStatus.Text = string.Format("状态：运行中 {0}（允许 {1} 个媒体）", url, count);
                        _lblServeStatus.ForeColor = Color.FromArgb(21, 128, 61);
                    });

                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        try
                        {
                            var items = EngineAdapter.FetchServeIndex(url, token);
                            SafeUi(delegate
                            {
                                _lvServeItems.BeginUpdate();
                                _lvServeItems.Items.Clear();
                                foreach (var it in items)
                                {
                                    var lvi = new ListViewItem(it.FileName);
                                    lvi.SubItems.Add(FormatUtil.FormatBytes(it.TotalBytes));
                                    lvi.SubItems.Add(it.Route);
                                    lvi.SubItems.Add(it.FullUrl);
                                    lvi.Tag = it;
                                    _lvServeItems.Items.Add(lvi);
                                }
                                _lvServeItems.EndUpdate();
                            });
                        }
                        catch (Exception ex)
                        {
                            AppendLog("[串流索引读取失败] " + ex.Message);
                        }
                    });
                    return;
                }
            }

            if (isErr && clean.StartsWith("{") && clean.EndsWith("}"))
            {
                var obj = JsonUtil.ParseObject(clean);
                if (obj != null)
                {
                    string msg = JsonUtil.GetString(obj, "message", "");
                    if (string.IsNullOrEmpty(msg)) msg = JsonUtil.GetString(obj, "error", "");
                    if (!string.IsNullOrEmpty(msg))
                    {
                        AppendLog("[串流错误] " + msg);
                        SafeUi(delegate
                        {
                            _lblServeStatus.Text = "状态：失败 - " + msg;
                            _lblServeStatus.ForeColor = Color.FromArgb(185, 28, 28);
                        });
                        return;
                    }
                }
            }

            AppendLog("[串流] " + clean);
        }

        private void StopServeProcess()
        {
            lock (_serveProcLock)
            {
                if (_serveProc != null)
                {
                    try { if (!_serveProc.HasExited) _serveProc.Kill(); } catch { }
                }
            }
            _serveRunning = false;
            if (_vpsTunnelForServe)
            {
                OnVpsStopClick(null, EventArgs.Empty);
            }
        }

        private ServeMediaItem GetSelectedServeItem()
        {
            if (_lvServeItems.SelectedItems.Count > 0)
                return _lvServeItems.SelectedItems[0].Tag as ServeMediaItem;
            if (_lvServeItems.Items.Count > 0)
                return _lvServeItems.Items[0].Tag as ServeMediaItem;
            return null;
        }

        private void OnPlaySelectedStreamClick(object sender, EventArgs e)
        {
            var item = GetSelectedServeItem();
            if (item == null)
            {
                MessageBox.Show("当前没有可播放的媒体条目，请先启动串流服务。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string player = _txtPlayerPath.Text.Trim();
            if (string.IsNullOrEmpty(player))
            {
                player = AutoFindPlayer();
                if (!string.IsNullOrEmpty(player)) _txtPlayerPath.Text = player;
            }

            if (string.IsNullOrEmpty(player) || !File.Exists(player))
            {
                string mpvCmd = BuildMpvCommand(item);
                try { Clipboard.SetText(mpvCmd); } catch { }
                MessageBox.Show(
                    "未配置播放器路径（未自动检测到 mpv 或 PotPlayer）。\n已将 mpv 播放命令复制到剪贴板，你也可以点击「选择播放器」指定 mpv.exe 或 PotPlayerMini64.exe。",
                    "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string exeName = Path.GetFileName(player).ToLowerInvariant();
            string args;
            if (exeName.Contains("mpv"))
            {
                args = string.IsNullOrEmpty(_serveToken)
                    ? FormatUtil.QuoteArg(item.FullUrl)
                    : string.Format("--http-header-fields=\"Authorization: Bearer {0}\" {1}", _serveToken, FormatUtil.QuoteArg(item.FullUrl));
            }
            else if (exeName.Contains("potplayer"))
            {
                args = string.IsNullOrEmpty(_serveToken)
                    ? FormatUtil.QuoteArg(item.FullUrl)
                    : string.Format("/headers=\"Authorization: Bearer {0}\" {1}", _serveToken, FormatUtil.QuoteArg(item.FullUrl));
            }
            else
            {
                args = FormatUtil.QuoteArg(item.FullUrl);
            }

            try
            {
                Process.Start(player, args);
                AppendLog("[串流播放] 已拉起播放器：" + Path.GetFileName(player) + " -> " + item.FileName);
            }
            catch (Exception ex)
            {
                MessageBox.Show("启动播放器失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private string AutoFindPlayer()
        {
            string[] candidates = new string[]
            {
                @"C:\Program Files\DAUM\PotPlayer\PotPlayerMini64.exe",
                @"C:\Program Files (x86)\DAUM\PotPlayer\PotPlayerMini.exe",
                @"D:\Program Files\DAUM\PotPlayer\PotPlayerMini64.exe"
            };
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in pathEnv.Split(';'))
            {
                if (string.IsNullOrEmpty(dir)) continue;
                string mpv = Path.Combine(dir.Trim(), "mpv.exe");
                if (File.Exists(mpv)) return mpv;
            }
            foreach (string c in candidates)
            {
                if (File.Exists(c)) return c;
            }
            return "";
        }

        private string BuildMpvCommand(ServeMediaItem item)
        {
            if (string.IsNullOrEmpty(_serveToken))
                return "mpv " + FormatUtil.QuoteArg(item.FullUrl);
            return string.Format("mpv --http-header-fields=\"Authorization: Bearer {0}\" {1}", _serveToken, FormatUtil.QuoteArg(item.FullUrl));
        }

        private void OnCopyMpvCommandClick(object sender, EventArgs e)
        {
            var item = GetSelectedServeItem();
            if (item == null) return;
            Clipboard.SetText(BuildMpvCommand(item));
            AppendLog("[串流] 已复制 mpv 播放命令到剪贴板。");
        }

        private void OnCopyCurlCommandClick(object sender, EventArgs e)
        {
            var item = GetSelectedServeItem();
            if (item == null) return;
            string cmd = string.IsNullOrEmpty(_serveToken)
                ? string.Format("curl -O {0}", FormatUtil.QuoteArg(item.FullUrl))
                : string.Format("curl -H \"Authorization: Bearer {0}\" -o {1} {2}", _serveToken, FormatUtil.QuoteArg(item.FileName), FormatUtil.QuoteArg(item.FullUrl));
            Clipboard.SetText(cmd);
            AppendLog("[串流] 已复制 curl 命令到剪贴板。");
        }

        private void OnCopyStreamInfoClick(object sender, EventArgs e)
        {
            var item = GetSelectedServeItem();
            string url = item != null ? item.FullUrl : _serveBaseUrl;
            if (string.IsNullOrEmpty(url)) return;
            string info = string.Format("URL: {0}{1}Authorization: Bearer {2}", url, Environment.NewLine, _serveToken);
            Clipboard.SetText(info);
            AppendLog("[串流] 已复制地址和 Bearer Token 到剪贴板。");
        }
    }
}
