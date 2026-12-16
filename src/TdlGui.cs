using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace TdlGui
{
    static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    public class MainForm : Form
    {
        private readonly string _baseDir;
        private readonly string _tdlPath;
        private readonly string _configPath;

        // Input controls
        private TextBox _txtUrls;
        private Button _btnPaste;
        private Button _btnClearUrls;
        private CheckBox _chkWatchClip;

        // Settings controls
        private TextBox _txtDir;
        private Button _btnBrowseDir;
        private Button _btnOpenDir;
        private TextBox _txtProxy;
        private NumericUpDown _numThreads;
        private NumericUpDown _numLimit;
        private NumericUpDown _numPool;
        private CheckBox _chkGroup;
        private CheckBox _chkSkipSame;
        private CheckBox _chkKeepOrigName;

        // Action controls
        private Button _btnStart;
        private Button _btnContinue;
        private Button _btnStop;
        private Button _btnLogin;

        // Progress controls
        private Label _lblStatus;
        private Label _lblSummary;
        private TextBox _txtActiveTasks;
        private TextBox _txtLog;

        // Runtime state
        private Process _proc;
        private readonly object _procLock = new object();
        private volatile bool _isRunning;
        private volatile bool _stopRequested;
        private System.Windows.Forms.Timer _clipTimer;
        private string _lastClipboard = "";
        private string _lastLoggedError = "";
        private readonly Dictionary<string, string> _activeTaskLines = new Dictionary<string, string>();
        private readonly List<string> _activeTaskOrder = new List<string>();
        private string _overallSpeedLine = "";
        private int _doneCount = 0;

        private static readonly Regex AnsiRegex = new Regex(@"\x1B\[[0-9;?]*[ -/]*[@-~]|\x1B\][^\x07]*\x07", RegexOptions.Compiled);
        private static readonly Regex UrlRegex = new Regex(@"https?://(?:t\.me|telegram\.me|telegram\.dog)/[^\s""'<>]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex PercentRegex = new Regex(@"(\d+(?:\.\d+)?)%", RegexOptions.Compiled);
        private static readonly Regex SpeedRegex = new Regex(@"(\d+(?:\.\d+)?\s*(?:B|KB|KiB|MB|MiB|GB|GiB)/s)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex EtaRegex = new Regex(@"~?ETA:\s*([^;\]\r\n]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SizeInRegex = new Regex(@"\[(\d+(?:\.\d+)?\s*(?:B|KB|KiB|MB|MiB|GB|GiB))\s+in\s+([^;\]\r\n]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public MainForm()
        {
            _baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _tdlPath = Path.Combine(_baseDir, "tdl.exe");
            _configPath = Path.Combine(_baseDir, "tdl-gui.ini");

            InitializeUi();
            LoadConfig();
            SetupClipboardTimer();

            if (!File.Exists(_tdlPath))
            {
                AppendLog("[错误] 未找到 tdl.exe：" + _tdlPath);
                _lblStatus.Text = "未找到 tdl.exe";
            }
            else
            {
                AppendLog("[就绪] 已加载 tdl.exe，粘贴 Telegram 消息链接后点击「开始下载」即可。");
            }
        }

        private void InitializeUi()
        {
            this.Text = "TDL 下载工具 (Telegram 多线程下载器)";
            this.Size = new Size(860, 660);
            this.MinimumSize = new Size(760, 560);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.FromArgb(245, 247, 250);
            this.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);

            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(14);
            root.ColumnCount = 1;
            root.RowCount = 5;
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 152)); // URLs
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 146)); // Settings
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));  // Actions
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 128)); // Active tasks (multi-file, no bar)
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));  // Log
            this.Controls.Add(root);

            // 1. URL Group
            var grpUrls = CreateCard("Telegram 消息链接（每行一条，支持批量粘贴）");
            var urlLayout = new TableLayoutPanel();
            urlLayout.Dock = DockStyle.Fill;
            urlLayout.ColumnCount = 1;
            urlLayout.RowCount = 2;
            urlLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            urlLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));

            _txtUrls = new TextBox();
            _txtUrls.Multiline = true;
            _txtUrls.ScrollBars = ScrollBars.Vertical;
            _txtUrls.Dock = DockStyle.Fill;
            _txtUrls.Font = new Font("Consolas", 9.5f);
            _txtUrls.BorderStyle = BorderStyle.FixedSingle;
            urlLayout.Controls.Add(_txtUrls, 0, 0);

            var urlBar = new FlowLayoutPanel();
            urlBar.Dock = DockStyle.Fill;
            urlBar.FlowDirection = FlowDirection.LeftToRight;
            urlBar.Padding = new Padding(0, 5, 0, 0);

            _btnPaste = CreateSecondaryButton("粘贴剪贴板链接", 136);
            _btnPaste.Height = 28;
            _btnPaste.Click += OnPasteClick;
            _btnClearUrls = CreateSecondaryButton("清空", 72);
            _btnClearUrls.Height = 28;
            _btnClearUrls.Click += delegate { _txtUrls.Clear(); };

            _chkWatchClip = new CheckBox();
            _chkWatchClip.Text = "自动监听剪贴板（在 64Gram 里点「复制消息链接」自动加入）";
            _chkWatchClip.AutoSize = true;
            _chkWatchClip.Margin = new Padding(14, 6, 0, 0);
            _chkWatchClip.CheckedChanged += OnWatchClipChanged;

            urlBar.Controls.Add(_btnPaste);
            urlBar.Controls.Add(_btnClearUrls);
            urlBar.Controls.Add(_chkWatchClip);
            urlLayout.Controls.Add(urlBar, 0, 1);
            grpUrls.Controls.Add(urlLayout);
            root.Controls.Add(grpUrls, 0, 0);

            // 2. Settings Group
            var grpSet = CreateCard("下载设置");
            var setGrid = new TableLayoutPanel();
            setGrid.Dock = DockStyle.Fill;
            setGrid.ColumnCount = 4;
            setGrid.RowCount = 3;
            setGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 102));
            setGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            setGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
            setGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
            setGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            setGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            setGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));

            // Row 0: Directory
            setGrid.Controls.Add(MakeLabel("保存目录："), 0, 0);
            _txtDir = new TextBox();
            _txtDir.Dock = DockStyle.Fill;
            _txtDir.Margin = new Padding(3, 5, 6, 3);
            _txtDir.Text = @"F:\Downloads";
            setGrid.Controls.Add(_txtDir, 1, 0);

            _btnBrowseDir = CreateSecondaryButton("选择...", 78);
            _btnBrowseDir.Margin = new Padding(2, 3, 2, 3);
            _btnBrowseDir.Click += OnBrowseDirClick;
            setGrid.Controls.Add(_btnBrowseDir, 2, 0);

            _btnOpenDir = CreateSecondaryButton("打开目录", 78);
            _btnOpenDir.Margin = new Padding(2, 3, 2, 3);
            _btnOpenDir.Click += OnOpenDirClick;
            setGrid.Controls.Add(_btnOpenDir, 3, 0);

            // Row 1: Proxy + Threads/Limit/Pool
            setGrid.Controls.Add(MakeLabel("代理地址："), 0, 1);
            var row1Flow = new FlowLayoutPanel();
            row1Flow.Dock = DockStyle.Fill;
            row1Flow.WrapContents = false;
            row1Flow.Margin = new Padding(0);

            _txtProxy = new TextBox();
            _txtProxy.Width = 215;
            _txtProxy.Margin = new Padding(3, 5, 14, 3);
            _txtProxy.Text = "socks5://127.0.0.1:7897";
            row1Flow.Controls.Add(_txtProxy);

            row1Flow.Controls.Add(MakeInlineLabel("单文件线程:"));
            _numThreads = MakeNumeric(1, 32, 8, 54);
            row1Flow.Controls.Add(_numThreads);

            row1Flow.Controls.Add(MakeInlineLabel("同时任务:"));
            _numLimit = MakeNumeric(1, 8, 2, 50);
            row1Flow.Controls.Add(_numLimit);

            row1Flow.Controls.Add(MakeInlineLabel("连接池:"));
            _numPool = MakeNumeric(0, 32, 8, 50);
            row1Flow.Controls.Add(_numPool);

            setGrid.SetColumnSpan(row1Flow, 3);
            setGrid.Controls.Add(row1Flow, 1, 1);

            // Row 2: Checkboxes
            setGrid.Controls.Add(MakeLabel("附加选项："), 0, 2);
            var row2Flow = new FlowLayoutPanel();
            row2Flow.Dock = DockStyle.Fill;
            row2Flow.WrapContents = false;

            _chkGroup = new CheckBox();
            _chkGroup.Text = "同组全下 (--group)";
            _chkGroup.AutoSize = true;
            _chkGroup.Checked = false;
            _chkGroup.Margin = new Padding(3, 6, 14, 0);

            _chkSkipSame = new CheckBox();
            _chkSkipSame.Text = "跳过已有 (--skip-same)";
            _chkSkipSame.AutoSize = true;
            _chkSkipSame.Checked = true;
            _chkSkipSame.Margin = new Padding(0, 6, 14, 0);

            _chkKeepOrigName = new CheckBox();
            _chkKeepOrigName.Text = "保持原文件名（不加群号前缀）";
            _chkKeepOrigName.AutoSize = true;
            _chkKeepOrigName.Checked = true;
            _chkKeepOrigName.Margin = new Padding(0, 6, 0, 0);

            row2Flow.Controls.Add(_chkGroup);
            row2Flow.Controls.Add(_chkSkipSame);
            row2Flow.Controls.Add(_chkKeepOrigName);
            setGrid.SetColumnSpan(row2Flow, 3);
            setGrid.Controls.Add(row2Flow, 1, 2);

            grpSet.Controls.Add(setGrid);
            root.Controls.Add(grpSet, 0, 1);

            // 3. Action Buttons Row
            var actPanel = new FlowLayoutPanel();
            actPanel.Dock = DockStyle.Fill;
            actPanel.Padding = new Padding(2, 6, 0, 0);

            _btnStart = new Button();
            _btnStart.Text = "开始下载";
            _btnStart.Width = 130;
            _btnStart.Height = 36;
            _btnStart.FlatStyle = FlatStyle.Flat;
            _btnStart.FlatAppearance.BorderSize = 0;
            _btnStart.BackColor = Color.FromArgb(34, 158, 217);
            _btnStart.ForeColor = Color.White;
            _btnStart.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            _btnStart.Cursor = Cursors.Hand;
            _btnStart.Click += delegate { StartDownload(false); };

            _btnContinue = CreateSecondaryButton("断点续传上次", 125);
            _btnContinue.Height = 36;
            _btnContinue.Margin = new Padding(10, 3, 3, 3);
            _btnContinue.Click += delegate { StartDownload(true); };

            _btnStop = new Button();
            _btnStop.Text = "停止下载";
            _btnStop.Width = 100;
            _btnStop.Height = 36;
            _btnStop.FlatStyle = FlatStyle.Flat;
            _btnStop.FlatAppearance.BorderSize = 0;
            _btnStop.BackColor = Color.FromArgb(220, 76, 70);
            _btnStop.ForeColor = Color.White;
            _btnStop.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            _btnStop.Enabled = false;
            _btnStop.Margin = new Padding(10, 3, 3, 3);
            _btnStop.Cursor = Cursors.Hand;
            _btnStop.Click += OnStopClick;

            _btnLogin = CreateSecondaryButton("扫码登录 / 切换账号", 155);
            _btnLogin.Height = 36;
            _btnLogin.Margin = new Padding(18, 3, 3, 3);
            _btnLogin.Click += OnLoginClick;

            actPanel.Controls.Add(_btnStart);
            actPanel.Controls.Add(_btnContinue);
            actPanel.Controls.Add(_btnStop);
            actPanel.Controls.Add(_btnLogin);
            root.Controls.Add(actPanel, 0, 2);

            // 4. Progress Card (multi-file list, no progress bar)
            var grpProg = CreateCard("实时下载进度（多文件各自独立显示）");
            var progLayout = new TableLayoutPanel();
            progLayout.Dock = DockStyle.Fill;
            progLayout.ColumnCount = 1;
            progLayout.RowCount = 2;
            progLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            progLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var statsRow = new TableLayoutPanel();
            statsRow.Dock = DockStyle.Fill;
            statsRow.ColumnCount = 2;
            statsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
            statsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            _lblStatus = MakeStatLabel("状态：就绪", Color.FromArgb(40, 48, 60), true);
            _lblSummary = MakeStatLabel("已完成：0 个", Color.FromArgb(16, 142, 72), true);

            statsRow.Controls.Add(_lblStatus, 0, 0);
            statsRow.Controls.Add(_lblSummary, 1, 0);
            progLayout.Controls.Add(statsRow, 0, 0);

            _txtActiveTasks = new TextBox();
            _txtActiveTasks.Multiline = true;
            _txtActiveTasks.ReadOnly = true;
            _txtActiveTasks.ScrollBars = ScrollBars.Vertical;
            _txtActiveTasks.Dock = DockStyle.Fill;
            _txtActiveTasks.BackColor = Color.FromArgb(248, 250, 252);
            _txtActiveTasks.ForeColor = Color.FromArgb(30, 41, 59);
            _txtActiveTasks.Font = new Font("Consolas", 9.5f);
            _txtActiveTasks.BorderStyle = BorderStyle.FixedSingle;
            _txtActiveTasks.Text = "暂无正在下载的任务";
            progLayout.Controls.Add(_txtActiveTasks, 0, 1);

            grpProg.Controls.Add(progLayout);
            root.Controls.Add(grpProg, 0, 3);

            // 5. Log Card
            var grpLog = CreateCard("运行日志");
            _txtLog = new TextBox();
            _txtLog.Multiline = true;
            _txtLog.ReadOnly = true;
            _txtLog.ScrollBars = ScrollBars.Vertical;
            _txtLog.Dock = DockStyle.Fill;
            _txtLog.BackColor = Color.FromArgb(24, 28, 34);
            _txtLog.ForeColor = Color.FromArgb(220, 226, 234);
            _txtLog.Font = new Font("Consolas", 9f);
            _txtLog.BorderStyle = BorderStyle.None;
            grpLog.Controls.Add(_txtLog);
            root.Controls.Add(grpLog, 0, 4);

            this.FormClosing += OnFormClosing;
        }

        private GroupBox CreateCard(string title)
        {
            var g = new GroupBox();
            g.Text = title;
            g.Dock = DockStyle.Fill;
            g.Padding = new Padding(10, 6, 10, 8);
            g.BackColor = Color.White;
            g.ForeColor = Color.FromArgb(40, 48, 60);
            return g;
        }

        private Button CreateSecondaryButton(string text, int width)
        {
            var b = new Button();
            b.Text = text;
            b.Width = width;
            b.Height = 26;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Color.FromArgb(205, 212, 222);
            b.BackColor = Color.FromArgb(250, 251, 253);
            b.ForeColor = Color.FromArgb(40, 48, 60);
            b.Cursor = Cursors.Hand;
            return b;
        }

        private Label MakeLabel(string text)
        {
            var l = new Label();
            l.Text = text;
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleLeft;
            return l;
        }

        private Label MakeInlineLabel(string text)
        {
            var l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Margin = new Padding(4, 8, 2, 0);
            return l;
        }

        private Label MakeStatLabel(string text, Color color, bool bold)
        {
            var l = new Label();
            l.Text = text;
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.ForeColor = color;
            l.Font = new Font("Microsoft YaHei UI", 9.5f, bold ? FontStyle.Bold : FontStyle.Regular);
            return l;
        }

        private NumericUpDown MakeNumeric(int min, int max, int val, int width)
        {
            var n = new NumericUpDown();
            n.Minimum = min;
            n.Maximum = max;
            n.Value = val;
            n.Width = width;
            n.Margin = new Padding(2, 5, 12, 3);
            return n;
        }

        private void SetupClipboardTimer()
        {
            _clipTimer = new System.Windows.Forms.Timer();
            _clipTimer.Interval = 700;
            _clipTimer.Tick += OnClipboardTick;
        }

        private void OnWatchClipChanged(object sender, EventArgs e)
        {
            if (_chkWatchClip.Checked)
            {
                try { _lastClipboard = Clipboard.ContainsText() ? Clipboard.GetText() : ""; } catch { _lastClipboard = ""; }
                _clipTimer.Start();
                AppendLog("[提示] 已开启剪贴板监听：在 64Gram 里右键「复制消息链接」会自动加入列表。");
            }
            else
            {
                _clipTimer.Stop();
                AppendLog("[提示] 已关闭剪贴板监听。");
            }
        }

        private void OnClipboardTick(object sender, EventArgs e)
        {
            try
            {
                if (!Clipboard.ContainsText()) return;
                string txt = Clipboard.GetText();
                if (string.IsNullOrEmpty(txt) || txt == _lastClipboard) return;
                _lastClipboard = txt;
                int added = AppendUrlsFromText(txt);
                if (added > 0)
                {
                    AppendLog(string.Format("[剪贴板] 自动捕获 {0} 条 Telegram 链接。", added));
                }
            }
            catch { }
        }

        private void OnPasteClick(object sender, EventArgs e)
        {
            try
            {
                if (!Clipboard.ContainsText())
                {
                    MessageBox.Show("剪贴板里没有文本。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                int added = AppendUrlsFromText(Clipboard.GetText());
                if (added == 0)
                {
                    MessageBox.Show("剪贴板中没有找到新的 Telegram 链接（https://t.me/...）。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                AppendLog("[错误] 读取剪贴板失败：" + ex.Message);
            }
        }

        private int AppendUrlsFromText(string text)
        {
            var existing = new HashSet<string>(ExtractUrls(_txtUrls.Text), StringComparer.OrdinalIgnoreCase);
            var incoming = ExtractUrls(text);
            var toAdd = new List<string>();
            foreach (string u in incoming)
            {
                if (!existing.Contains(u))
                {
                    existing.Add(u);
                    toAdd.Add(u);
                }
            }
            if (toAdd.Count > 0)
            {
                string cur = _txtUrls.Text.TrimEnd();
                if (cur.Length > 0) cur += Environment.NewLine;
                _txtUrls.Text = cur + string.Join(Environment.NewLine, toAdd.ToArray());
                _txtUrls.SelectionStart = _txtUrls.Text.Length;
                _txtUrls.ScrollToCaret();
            }
            return toAdd.Count;
        }

        private List<string> ExtractUrls(string text)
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

        private void OnBrowseDirClick(object sender, EventArgs e)
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择下载保存目录";
                if (Directory.Exists(_txtDir.Text.Trim()))
                    dlg.SelectedPath = _txtDir.Text.Trim();
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _txtDir.Text = dlg.SelectedPath;
                    SaveConfig();
                }
            }
        }

        private void OnOpenDirClick(object sender, EventArgs e)
        {
            string dir = _txtDir.Text.Trim();
            if (string.IsNullOrEmpty(dir)) return;
            try
            {
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                Process.Start("explorer.exe", dir);
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法打开目录：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnLoginClick(object sender, EventArgs e)
        {
            if (!File.Exists(_tdlPath))
            {
                MessageBox.Show("未找到 tdl.exe：" + _tdlPath, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            SaveConfig();
            string proxy = _txtProxy.Text.Trim();
            string proxyArg = string.IsNullOrEmpty(proxy) ? "" : string.Format(" --proxy \"{0}\"", proxy);
            string cmd = string.Format("/k \"\"{0}\" login -T qr{1}\"", _tdlPath, proxyArg);
            try
            {
                Process.Start("cmd.exe", cmd);
                AppendLog("[登录] 已打开终端扫码窗口，请用手机 Telegram 扫码完成登录。");
            }
            catch (Exception ex)
            {
                AppendLog("[错误] 无法启动登录窗口：" + ex.Message);
            }
        }

        private void StartDownload(bool continueLast)
        {
            if (_isRunning) return;
            if (!File.Exists(_tdlPath))
            {
                MessageBox.Show("未找到 tdl.exe：" + _tdlPath, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            List<string> urls = ExtractUrls(_txtUrls.Text);
            if (!continueLast && urls.Count == 0)
            {
                MessageBox.Show("请先粘贴至少一条 Telegram 消息链接（例如 https://t.me/xxx/12345）。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string dir = _txtDir.Text.Trim();
            if (string.IsNullOrEmpty(dir)) dir = @"F:\Downloads";
            try { if (!Directory.Exists(dir)) Directory.CreateDirectory(dir); } catch { }

            SaveConfig();

            var args = new StringBuilder();
            args.Append("dl --disable-progress-ps");
            if (continueLast)
            {
                args.Append(" --continue");
            }
            else
            {
                foreach (string u in urls)
                {
                    args.AppendFormat(" -u \"{0}\"", u);
                }
            }

            args.AppendFormat(" -t {0}", (int)_numThreads.Value);
            args.AppendFormat(" -l {0}", (int)_numLimit.Value);
            args.AppendFormat(" --pool {0}", (int)_numPool.Value);
            args.AppendFormat(" -d \"{0}\"", dir.TrimEnd('\\'));

            string proxy = _txtProxy.Text.Trim();
            if (!string.IsNullOrEmpty(proxy))
            {
                args.AppendFormat(" --proxy \"{0}\"", proxy);
            }
            if (_chkGroup.Checked) args.Append(" --group");
            if (_chkSkipSame.Checked) args.Append(" --skip-same");
            if (_chkKeepOrigName.Checked) args.Append(" --template \"{{ filenamify .FileName }}\"");

            _stopRequested = false;
            _lastLoggedError = "";
            SetRunningState(true);
            ResetProgressUi(continueLast ? "正在恢复上次任务..." : string.Format("准备下载 {0} 条链接...", urls.Count));
            AppendLog(string.Format("[开始] tdl {0}", args.ToString()));

            var psi = new ProcessStartInfo();
            psi.FileName = _tdlPath;
            psi.Arguments = args.ToString();
            psi.WorkingDirectory = _baseDir;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            psi.EnvironmentVariables["TDL_DISABLE_PROGRESS_PS"] = "true";

            try
            {
                var p = new Process();
                p.StartInfo = psi;
                p.EnableRaisingEvents = true;
                p.Exited += OnProcessExited;

                lock (_procLock) { _proc = p; }
                p.Start();

                StartStreamReader(p.StandardOutput, false);
                StartStreamReader(p.StandardError, true);
            }
            catch (Exception ex)
            {
                SetRunningState(false);
                AppendLog("[错误] 启动 tdl 失败：" + ex.Message);
                UpdateStatus("启动失败", Color.FromArgb(220, 76, 70));
            }
        }

        private void StartStreamReader(StreamReader reader, bool isErr)
        {
            var th = new Thread(delegate()
            {
                var buf = new char[1024];
                var sb = new StringBuilder();
                try
                {
                    int n;
                    while ((n = reader.Read(buf, 0, buf.Length)) > 0)
                    {
                        for (int i = 0; i < n; i++)
                        {
                            char c = buf[i];
                            if (c == '\r' || c == '\n')
                            {
                                if (sb.Length > 0)
                                {
                                    string line = sb.ToString();
                                    sb.Length = 0;
                                    HandleOutputLine(line, isErr);
                                }
                            }
                            else
                            {
                                sb.Append(c);
                            }
                        }
                    }
                    if (sb.Length > 0)
                    {
                        HandleOutputLine(sb.ToString(), isErr);
                    }
                }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        private void HandleOutputLine(string rawLine, bool isErr)
        {
            string clean = AnsiRegex.Replace(rawLine, "").Trim();
            if (string.IsNullOrEmpty(clean)) return;

            // Ignore CPU/Memory spam if any slips through
            if (clean.StartsWith("CPU:") && clean.Contains("Goroutines:")) return;

            bool isProgress = clean.Contains("[#") || clean.Contains("[.") || SpeedRegex.IsMatch(clean) || PercentRegex.IsMatch(clean) || clean.Contains("done!");

            if (isProgress)
            {
                Match mp = PercentRegex.Match(clean);
                Match ms = SpeedRegex.Match(clean);
                Match me = EtaRegex.Match(clean);
                Match msz = SizeInRegex.Match(clean);

                // Overall summary bar starts with "[" (e.g. "[####...] [8m38s; 1.07 MB/s]")
                if (clean.StartsWith("["))
                {
                    if (ms.Success)
                    {
                        string sp = ms.Groups[1].Value.Trim();
                        SafeUi(delegate()
                        {
                            _overallSpeedLine = sp;
                            _lblSummary.Text = string.Format("总速度：{0}  |  已完成：{1} 个", _overallSpeedLine, _doneCount);
                        });
                    }
                    return;
                }

                // Extract per-file task key before " ~", " ->", or " ..."
                string taskKey = clean;
                int cut = -1;
                string[] seps = new string[] { " ->", " ~", " ..." };
                foreach (string sep in seps)
                {
                    int idx = clean.IndexOf(sep);
                    if (idx > 0 && (cut < 0 || idx < cut)) cut = idx;
                }
                if (cut > 0) taskKey = clean.Substring(0, cut).Trim();

                bool isDone = clean.Contains("done!");

                SafeUi(delegate()
                {
                    _lblStatus.Text = "状态：下载中";
                    _lblStatus.ForeColor = Color.FromArgb(34, 158, 217);

                    if (isDone)
                    {
                        if (_activeTaskLines.ContainsKey(taskKey))
                        {
                            _activeTaskLines.Remove(taskKey);
                            _activeTaskOrder.Remove(taskKey);
                            _doneCount++;
                        }
                        else if (clean != _lastLoggedError)
                        {
                            _doneCount++;
                        }
                        if (clean != _lastLoggedError)
                        {
                            _lastLoggedError = clean;
                            AppendLog("[完成] " + clean);
                        }
                    }
                    else
                    {
                        var info = new StringBuilder();
                        info.Append(taskKey);
                        if (mp.Success) info.AppendFormat("  |  {0}%", mp.Groups[1].Value);
                        if (msz.Success) info.AppendFormat("  |  已下 {0}", msz.Groups[1].Value.Trim());
                        if (ms.Success) info.AppendFormat("  |  {0}", ms.Groups[1].Value.Trim());
                        if (me.Success) info.AppendFormat("  |  剩余 {0}", me.Groups[1].Value.Trim());

                        if (!_activeTaskLines.ContainsKey(taskKey))
                            _activeTaskOrder.Add(taskKey);
                        _activeTaskLines[taskKey] = info.ToString();
                    }

                    RefreshActiveTasksUi();
                });
            }
            else
            {
                // Avoid duplicate consecutive error lines
                if (clean == _lastLoggedError) return;
                _lastLoggedError = clean;
                AppendLog((isErr ? "[输出] " : "[信息] ") + clean);
            }
        }

        private void OnProcessExited(object sender, EventArgs e)
        {
            int code = -1;
            try
            {
                var p = sender as Process;
                if (p != null) code = p.ExitCode;
            }
            catch { }

            lock (_procLock)
            {
                if (_proc != null)
                {
                    try { _proc.Dispose(); } catch { }
                    _proc = null;
                }
            }

            SafeUi(delegate()
            {
                SetRunningState(false);
                if (_stopRequested)
                {
                    UpdateStatus("已手动停止", Color.FromArgb(180, 120, 20));
                    AppendLog("[停止] 已中止下载。下次可点「断点续传上次」继续。");
                }
                else if (code == 0)
                {
                    _activeTaskLines.Clear();
                    _activeTaskOrder.Clear();
                    _txtActiveTasks.Text = "全部下载任务已完成！";
                    UpdateStatus("下载完成", Color.FromArgb(16, 142, 72));
                    _lblSummary.Text = string.Format("已完成：{0} 个", _doneCount);
                    AppendLog("[完成] 全部下载任务已完成！保存在：" + _txtDir.Text.Trim());
                }
                else
                {
                    UpdateStatus("出错 (退出码 " + code + ")", Color.FromArgb(220, 76, 70));
                    AppendLog(string.Format("[结束] tdl 异常退出（代码 {0}），请查看上方日志。", code));
                }
            });
        }

        private void OnStopClick(object sender, EventArgs e)
        {
            _stopRequested = true;
            KillRunningProcess();
        }

        private void KillRunningProcess()
        {
            lock (_procLock)
            {
                if (_proc != null)
                {
                    try
                    {
                        if (!_proc.HasExited) _proc.Kill();
                    }
                    catch { }
                }
            }
        }

        private void SetRunningState(bool running)
        {
            _isRunning = running;
            _btnStart.Enabled = !running;
            _btnContinue.Enabled = !running;
            _btnStop.Enabled = running;
            _btnLogin.Enabled = !running;
            _txtUrls.ReadOnly = running;
            _txtDir.ReadOnly = running;
            _txtProxy.ReadOnly = running;
            _numThreads.Enabled = !running;
            _numLimit.Enabled = !running;
            _numPool.Enabled = !running;
            _chkGroup.Enabled = !running;
            _chkSkipSame.Enabled = !running;
            _chkKeepOrigName.Enabled = !running;
        }

        private void ResetProgressUi(string taskText)
        {
            _activeTaskLines.Clear();
            _activeTaskOrder.Clear();
            _overallSpeedLine = "";
            _doneCount = 0;
            _lblStatus.Text = "状态：连接中...";
            _lblStatus.ForeColor = Color.FromArgb(34, 158, 217);
            _lblSummary.Text = "已完成：0 个";
            _txtActiveTasks.Text = taskText;
        }

        private void RefreshActiveTasksUi()
        {
            if (string.IsNullOrEmpty(_overallSpeedLine))
                _lblSummary.Text = string.Format("进行中：{0} 个  |  已完成：{1} 个", _activeTaskOrder.Count, _doneCount);
            else
                _lblSummary.Text = string.Format("总速度：{0}  |  进行中：{1} 个  |  已完成：{2} 个", _overallSpeedLine, _activeTaskOrder.Count, _doneCount);

            if (_activeTaskOrder.Count == 0)
            {
                _txtActiveTasks.Text = "等待下一个任务...";
                return;
            }
            var sb = new StringBuilder();
            for (int i = 0; i < _activeTaskOrder.Count; i++)
            {
                string key = _activeTaskOrder[i];
                if (i > 0) sb.Append(Environment.NewLine);
                sb.Append(_activeTaskLines[key]);
            }
            string newText = sb.ToString();
            if (_txtActiveTasks.Text != newText)
            {
                _txtActiveTasks.Text = newText;
            }
        }

        private void UpdateStatus(string text, Color color)
        {
            _lblStatus.Text = "状态：" + text;
            _lblStatus.ForeColor = color;
        }

        private void AppendLog(string line)
        {
            string ts = DateTime.Now.ToString("HH:mm:ss");
            string formatted = string.Format("[{0}] {1}{2}", ts, line, Environment.NewLine);
            SafeUi(delegate()
            {
                if (_txtLog.TextLength > 60000)
                {
                    _txtLog.Text = _txtLog.Text.Substring(_txtLog.TextLength - 30000);
                }
                _txtLog.AppendText(formatted);
            });
        }

        private void SafeUi(Action act)
        {
            if (this.IsDisposed) return;
            try
            {
                if (this.InvokeRequired) this.BeginInvoke(act);
                else act();
            }
            catch { }
        }

        private void LoadConfig()
        {
            if (!File.Exists(_configPath)) return;
            try
            {
                foreach (string line in File.ReadAllLines(_configPath, Encoding.UTF8))
                {
                    int idx = line.IndexOf('=');
                    if (idx <= 0) continue;
                    string k = line.Substring(0, idx).Trim();
                    string v = line.Substring(idx + 1).Trim();
                    int iv;
                    bool bv;
                    if (k == "dir" && v.Length > 0) _txtDir.Text = v;
                    else if (k == "proxy") _txtProxy.Text = v;
                    else if (k == "threads" && int.TryParse(v, out iv)) _numThreads.Value = Math.Max(_numThreads.Minimum, Math.Min(_numThreads.Maximum, iv));
                    else if (k == "limit" && int.TryParse(v, out iv)) _numLimit.Value = Math.Max(_numLimit.Minimum, Math.Min(_numLimit.Maximum, iv));
                    else if (k == "pool" && int.TryParse(v, out iv)) _numPool.Value = Math.Max(_numPool.Minimum, Math.Min(_numPool.Maximum, iv));
                    else if (k == "group" && bool.TryParse(v, out bv)) _chkGroup.Checked = bv;
                    else if (k == "skip_same" && bool.TryParse(v, out bv)) _chkSkipSame.Checked = bv;
                    else if (k == "keep_orig_name" && bool.TryParse(v, out bv)) _chkKeepOrigName.Checked = bv;
                }
            }
            catch { }
        }

        private void SaveConfig()
        {
            try
            {
                var lines = new List<string>();
                lines.Add("dir=" + _txtDir.Text.Trim());
                lines.Add("proxy=" + _txtProxy.Text.Trim());
                lines.Add("threads=" + (int)_numThreads.Value);
                lines.Add("limit=" + (int)_numLimit.Value);
                lines.Add("pool=" + (int)_numPool.Value);
                lines.Add("group=" + _chkGroup.Checked);
                lines.Add("skip_same=" + _chkSkipSame.Checked);
                lines.Add("keep_orig_name=" + _chkKeepOrigName.Checked);
                File.WriteAllLines(_configPath, lines.ToArray(), Encoding.UTF8);
            }
            catch { }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            SaveConfig();
            if (_isRunning)
            {
                var res = MessageBox.Show("当前正在下载中，关闭窗口会中止下载。确定要退出吗？", "确认退出", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (res != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
                _stopRequested = true;
                KillRunningProcess();
            }
        }
    }
}
