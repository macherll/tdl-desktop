using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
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

    public partial class MainForm : Form
    {
        private readonly string _baseDir;
        private readonly string _configPath;
        private readonly string _historyPath;

        private AppSettings _settings;
        private EngineInfo _engine = new EngineInfo();
        private List<HistoryRecord> _history = new List<HistoryRecord>();

        // Top Header Bar & Navigation
        private AppLogoBadge _logoBadge;
        private StatusPillLabel _enginePill;
        private ModernButton _btnSelectEngine;
        private ModernButton _btnUpdateEngine;
        private ComboBox _cmbNamespace;
        private ModernButton _btnLaunchTui;
        private ModernButton _btnToggleTheme;
        private bool _updatingEngine = false;
        private NavTabBar _navBar;
        private Panel _pageHost;
        private readonly List<Panel> _pages = new List<Panel>();

        public int ActivePageIndex
        {
            get { return _navBar != null ? _navBar.SelectedIndex : 0; }
            set { if (_navBar != null) _navBar.SelectedIndex = value; }
        }

        public int PageCount { get { return _pages.Count; } }

        public void SetDarkMode(bool dark)
        {
            _settings.DarkMode = dark;
            UiTheme.SetDarkMode(dark);
            if (_btnToggleTheme != null) _btnToggleTheme.Text = dark ? "浅色模式" : "深色模式";
            UiTheme.ApplyThemeRecursive(this);
            RefreshStatusColor();
        }

        private string _statusTone = "neutral";

        private void RefreshStatusColor()
        {
            if (_lblStatus == null) return;
            var p = UiTheme.Current;
            if (_statusTone == "accent") _lblStatus.ForeColor = p.Accent;
            else if (_statusTone == "success") _lblStatus.ForeColor = p.Success;
            else if (_statusTone == "warn") _lblStatus.ForeColor = p.Warn;
            else if (_statusTone == "danger") _lblStatus.ForeColor = p.Danger;
            else _lblStatus.ForeColor = p.TextPrimary;
        }

        // Tab 1: Download Center
        private TextBox _txtUrls;
        private Button _btnPaste;
        private Button _btnAddJsonFile;
        private Button _btnPreview;
        private Button _btnClearUrls;
        private CheckBox _chkWatchClip;

        private TextBox _txtDir;
        private Button _btnBrowseDir;
        private Button _btnOpenDir;
        private ComboBox _cmbProxy;
        private Button _btnSaveProxy;
        private Button _btnRemoveProxy;
        private Button _btnTestProxy;
        private ComboBox _cmbSpeedPreset;
        private NumericUpDown _numThreads;
        private NumericUpDown _numLimit;
        private NumericUpDown _numPool;
        private ComboBox _cmbChunkSize;
        private ComboBox _cmbDelay;
        private bool _suppressPresetSync = false;

        private CheckBox _chkGroup;
        private CheckBox _chkSkipSame;
        private CheckBox _chkKeepOrigName;
        private CheckBox _chkTakeout;
        private CheckBox _chkOverwrite;
        private CheckBox _chkRewriteExt;
        private CheckBox _chkDesc;

        private TextBox _txtIncludeExt;
        private TextBox _txtExcludeExt;
        private TextBox _txtMimeFilter;
        private NumericUpDown _numMinSizeMb;
        private NumericUpDown _numMaxSizeMb;

        private Button _btnStart;
        private Button _btnContinue;
        private Button _btnRestart;
        private Button _btnStop;
        private Button _btnQuickServe;

        private Label _lblStatus;
        private Label _lblSummary;
        private ModernButton _btnDeleteTask;
        private ModernButton _btnClearTasks;
        private ContextMenuStrip _taskMenu;
        private ProgressListView _lvTasks;
        private TextBox _txtLog;
        private Button _btnClearLog;

        // Runtime Download State
        private Process _dlProc;
        private readonly object _dlProcLock = new object();
        private volatile bool _isRunning;
        private volatile bool _stopRequested;
        private ProgressTracker _tracker;
        private System.Windows.Forms.Timer _clipTimer;
        private System.Windows.Forms.Timer _uiRefreshTimer;
        private volatile bool _tasksDirty;
        private string _lastClipboard = "";
        private readonly List<string> _tempFilesToClean = new List<string>();

        public MainForm()
        {
            _baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _configPath = Path.Combine(_baseDir, "tdl-desktop.ini");
            _historyPath = Path.Combine(_baseDir, "tdl-desktop-history.json");

            string legacyIni = Path.Combine(_baseDir, "tdl-gui.ini");
            string legacyHist = Path.Combine(_baseDir, "tdl-gui-history.json");
            _settings = ConfigStore.Load(File.Exists(_configPath) ? _configPath : legacyIni);
            _history = HistoryStore.Load(File.Exists(_historyPath) ? _historyPath : legacyHist);
            UiTheme.SetDarkMode(_settings.DarkMode);

            InitializeUi();
            ApplySettingsToUi();
            SetupTimers();
            UiTheme.ApplyThemeRecursive(this);
            this.HandleCreated += delegate { UiTheme.ApplyWindowTitleBar(this); };
            RefreshEngineDetection(true);
            RefreshHistoryListUi();
        }

        private void InitializeUi()
        {
            this.Text = "TDL Desktop";
            this.AutoScaleMode = AutoScaleMode.None;
            this.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular);
            this.Size = Dpi.ClampToScreen(1120, 830);
            this.MinimumSize = Dpi.ClampToScreen(900, 660);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = UiTheme.Current.WindowBg;

            var shell = new TableLayoutPanel();
            shell.Dock = DockStyle.Fill;
            shell.Padding = new Padding(0);
            shell.Margin = new Padding(0);
            shell.ColumnCount = 1;
            shell.RowCount = 3;
            shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // Top Header
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.S(42))); // Nav Bar
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // Active Page
            this.Controls.Add(shell);

            // 1. Modern App Header Bar
            var header = new Panel();
            header.Dock = DockStyle.Fill;
            header.AutoSize = true;
            header.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            header.Tag = "header";
            header.BackColor = UiTheme.Current.HeaderBg;
            header.Padding = Dpi.Pad(14, 10, 14, 8);

            var headerGrid = new TableLayoutPanel();
            headerGrid.Dock = DockStyle.Fill;
            headerGrid.AutoSize = true;
            headerGrid.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            headerGrid.ColumnCount = 2;
            headerGrid.RowCount = 1;
            headerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            headerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var leftFlow = MakeFlowRow(false);
            leftFlow.Margin = new Padding(0);

            _logoBadge = new AppLogoBadge();
            _logoBadge.Margin = Dpi.Pad(0, 1, 10, 1);
            leftFlow.Controls.Add(_logoBadge);

            var lblBrand = new Label();
            lblBrand.Text = "TDL Desktop";
            lblBrand.AutoSize = true;
            lblBrand.Font = new Font(this.Font.FontFamily, 12f, FontStyle.Bold);
            lblBrand.Margin = Dpi.Pad(0, 4, 12, 0);
            leftFlow.Controls.Add(lblBrand);

            _enginePill = new StatusPillLabel();
            _enginePill.Font = new Font(this.Font.FontFamily, 8.5f, FontStyle.Bold);
            _enginePill.Margin = Dpi.Pad(0, 4, 8, 2);
            _enginePill.SetPill("正在检测引擎...", "neutral");
            leftFlow.Controls.Add(_enginePill);

            headerGrid.Controls.Add(leftFlow, 0, 0);

            var rightFlow = MakeFlowRow(false);
            rightFlow.Margin = new Padding(0);

            var lblNs = MakeInlineLabel("命名空间:");
            lblNs.Tag = "muted";
            rightFlow.Controls.Add(lblNs);

            _cmbNamespace = new ComboBox();
            _cmbNamespace.Width = Dpi.S(110);
            _cmbNamespace.DropDownStyle = ComboBoxStyle.DropDown;
            _cmbNamespace.Margin = Dpi.Pad(2, 4, 8, 2);
            _cmbNamespace.Items.Add("default");
            _cmbNamespace.Text = "default";
            _cmbNamespace.TextChanged += delegate
            {
                if (_settings != null) _settings.Namespace = string.IsNullOrEmpty(_cmbNamespace.Text.Trim()) ? "default" : _cmbNamespace.Text.Trim();
            };
            rightFlow.Controls.Add(_cmbNamespace);

            _btnSelectEngine = CreateSecondaryButton("选择引擎", 80);
            _btnSelectEngine.Margin = Dpi.Pad(2, 2, 6, 2);
            _btnSelectEngine.Click += OnSelectEngineClick;
            rightFlow.Controls.Add(_btnSelectEngine);

            _btnUpdateEngine = CreateSecondaryButton("更新引擎", 80);
            _btnUpdateEngine.Margin = Dpi.Pad(0, 2, 6, 2);
            _btnUpdateEngine.Click += OnUpdateEngineClick;
            rightFlow.Controls.Add(_btnUpdateEngine);

            _btnLaunchTui = CreateSecondaryButton("原生 TUI", 80);
            _btnLaunchTui.Margin = Dpi.Pad(0, 2, 6, 2);
            _btnLaunchTui.Click += OnLaunchTuiClick;
            rightFlow.Controls.Add(_btnLaunchTui);

            _btnToggleTheme = CreateSecondaryButton(_settings.DarkMode ? "浅色模式" : "深色模式", 82);
            _btnToggleTheme.Margin = Dpi.Pad(0, 2, 0, 2);
            _btnToggleTheme.Click += delegate
            {
                SetDarkMode(!_settings.DarkMode);
                SaveSettingsFromUi();
            };
            rightFlow.Controls.Add(_btnToggleTheme);

            headerGrid.Controls.Add(rightFlow, 1, 0);
            header.Controls.Add(headerGrid);
            shell.Controls.Add(header, 0, 0);

            // 2. Modern Borderless Navigation Bar
            _navBar = new NavTabBar();
            _navBar.Font = this.Font;
            _navBar.AddTab("下载中心");
            _navBar.AddTab("会话浏览 (Chats)");
            _navBar.AddTab("边下边播 (Serve)");
            _navBar.AddTab("传输历史");
            _navBar.AddTab("账号与体检");
            _navBar.AddTab("VPS 中转 (Remote)");
            _navBar.AddTab("任务队列");
            _navBar.SelectedIndexChanged += delegate { SwitchPage(_navBar.SelectedIndex); };
            shell.Controls.Add(_navBar, 0, 1);

            // 3. Borderless Page Host
            _pageHost = new Panel();
            _pageHost.Dock = DockStyle.Fill;
            _pageHost.Tag = "page";
            _pageHost.Padding = Dpi.Pad(12, 8, 12, 10);
            shell.Controls.Add(_pageHost, 0, 2);

            var pageDownloads = CreatePagePanel();
            BuildDownloadTab(pageDownloads);
            AddPage(pageDownloads);

            var pageChats = CreatePagePanel();
            BuildChatsTab(pageChats);
            AddPage(pageChats);

            var pageServe = CreatePagePanel();
            BuildServeTab(pageServe);
            AddPage(pageServe);

            var pageHistory = CreatePagePanel();
            BuildHistoryTab(pageHistory);
            AddPage(pageHistory);

            var pageAdmin = CreatePagePanel();
            BuildAdminTab(pageAdmin);
            AddPage(pageAdmin);

            var pageVps = CreatePagePanel();
            BuildVpsTab(pageVps);
            AddPage(pageVps);

            var pageQueue = CreatePagePanel();
            BuildQueuePage(pageQueue);
            AddPage(pageQueue);

            SwitchPage(0);
            this.FormClosing += OnFormClosing;
        }

        private Panel CreatePagePanel()
        {
            var p = new Panel();
            p.Dock = DockStyle.Fill;
            p.Tag = "page";
            p.Visible = false;
            return p;
        }

        private void AddPage(Panel p)
        {
            _pages.Add(p);
            _pageHost.Controls.Add(p);
        }

        private void SwitchPage(int index)
        {
            if (index < 0 || index >= _pages.Count) return;
            for (int i = 0; i < _pages.Count; i++)
            {
                _pages[i].Visible = (i == index);
            }
            _pages[index].BringToFront();
        }

        private void BuildDownloadTab(Panel page)
        {
            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(0);
            root.ColumnCount = 1;
            root.RowCount = 5;
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.S(112))); // URLs
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.S(224))); // Settings + Speed + Filters
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));             // Action Buttons
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 58));          // Task ListView
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 42));          // Log
            page.Controls.Add(root);

            // 1. URLs Card
            var grpUrls = CreateCard("下载任务源", "每行一条 Telegram 链接，支持批量粘贴或拖拽导出 .json");
            var urlLayout = new TableLayoutPanel();
            urlLayout.Dock = DockStyle.Fill;
            urlLayout.ColumnCount = 1;
            urlLayout.RowCount = 2;
            urlLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            urlLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _txtUrls = new TextBox();
            _txtUrls.Multiline = true;
            _txtUrls.ScrollBars = ScrollBars.Vertical;
            _txtUrls.Dock = DockStyle.Fill;
            _txtUrls.Font = new Font("Consolas", 9.25f);
            _txtUrls.BorderStyle = BorderStyle.FixedSingle;
            _txtUrls.AllowDrop = true;
            _txtUrls.DragEnter += OnUrlsDragEnter;
            _txtUrls.DragDrop += OnUrlsDragDrop;
            urlLayout.Controls.Add(_txtUrls, 0, 0);

            var urlBar = MakeFlowRow(true);
            urlBar.Padding = Dpi.Pad(0, 6, 0, 0);

            _btnPaste = CreateSecondaryButton("粘贴剪贴板链接", 118);
            _btnPaste.Click += OnPasteClick;

            _btnAddJsonFile = CreateSecondaryButton("添加导出 JSON", 112);
            _btnAddJsonFile.Click += OnAddJsonFileClick;

            _btnPreview = CreateSecondaryButton("解析预览 (--dry-run)", 138);
            _btnPreview.Click += OnPreviewClick;

            _btnClearUrls = CreateSecondaryButton("清空", 60);
            _btnClearUrls.Click += delegate { _txtUrls.Clear(); };

            _chkWatchClip = MakeCheck("自动监听剪贴板（复制消息链接自动加入）", false);
            _chkWatchClip.Margin = Dpi.Pad(10, 6, 0, 2);
            _chkWatchClip.CheckedChanged += OnWatchClipChanged;

            urlBar.Controls.Add(_btnPaste);
            urlBar.Controls.Add(_btnAddJsonFile);
            urlBar.Controls.Add(_btnPreview);
            urlBar.Controls.Add(_btnClearUrls);
            urlBar.Controls.Add(_chkWatchClip);
            urlLayout.Controls.Add(urlBar, 0, 1);
            grpUrls.Body.Controls.Add(urlLayout);
            root.Controls.Add(grpUrls, 0, 0);

            // 2. Settings + Speed + Filters Card
            var grpSet = CreateCard("下载设置、加速预设与媒体过滤", "512 KiB 最大分块 + 多代理节点快速切换");
            var setGrid = new TableLayoutPanel();
            setGrid.Dock = DockStyle.Fill;
            setGrid.ColumnCount = 4;
            setGrid.RowCount = 5;
            setGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            setGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            setGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            setGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            setGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.S(36)));
            setGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.S(36)));
            setGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.S(36)));
            setGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.S(34)));
            setGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.S(36)));

            // Row 0: Dir
            setGrid.Controls.Add(MakeGridLabel("保存目录："), 0, 0);
            _txtDir = new TextBox();
            _txtDir.Dock = DockStyle.Fill;
            _txtDir.Margin = Dpi.Pad(2, 4, 6, 4);
            setGrid.Controls.Add(_txtDir, 1, 0);

            _btnBrowseDir = CreateSecondaryButton("选择...", 70);
            _btnBrowseDir.Margin = Dpi.Pad(2, 2, 4, 2);
            _btnBrowseDir.Click += OnBrowseDirClick;
            setGrid.Controls.Add(_btnBrowseDir, 2, 0);

            _btnOpenDir = CreateSecondaryButton("打开目录", 78);
            _btnOpenDir.Margin = Dpi.Pad(2, 2, 0, 2);
            _btnOpenDir.Click += OnOpenDirClick;
            setGrid.Controls.Add(_btnOpenDir, 3, 0);

            // Row 1: Multi-Proxy Selector + Save / Remove / Test
            setGrid.Controls.Add(MakeGridLabel("代理节点："), 0, 1);
            var row1Flow = MakeFlowRow(true);

            _cmbProxy = new ComboBox();
            _cmbProxy.Width = Dpi.S(310);
            _cmbProxy.DropDownStyle = ComboBoxStyle.DropDown;
            _cmbProxy.Margin = Dpi.Pad(2, 4, 6, 3);
            _cmbProxy.Leave += delegate
            {
                string norm = FormatUtil.NormalizeProxyInput(_cmbProxy.Text);
                if (norm != _cmbProxy.Text) _cmbProxy.Text = norm;
            };
            row1Flow.Controls.Add(_cmbProxy);

            _btnSaveProxy = CreateSecondaryButton("保存节点", 76);
            _btnSaveProxy.Click += OnSaveProxyPresetClick;
            row1Flow.Controls.Add(_btnSaveProxy);

            _btnRemoveProxy = CreateSecondaryButton("删除", 52);
            _btnRemoveProxy.Click += OnRemoveProxyPresetClick;
            row1Flow.Controls.Add(_btnRemoveProxy);

            _btnTestProxy = CreateSecondaryButton("测连通", 68);
            _btnTestProxy.Click += OnTestProxyClick;
            row1Flow.Controls.Add(_btnTestProxy);

            var lblProxyTip = MakeInlineLabel("(支持 socks5://、http:// 或 tg://socks)");
            lblProxyTip.Tag = "muted";
            row1Flow.Controls.Add(lblProxyTip);

            setGrid.SetColumnSpan(row1Flow, 3);
            setGrid.Controls.Add(row1Flow, 1, 1);

            // Row 2: Speed Preset + Threads / Limit / Pool / Chunk Size / Delay
            setGrid.Controls.Add(MakeGridLabel("提速参数："), 0, 2);
            var row2Speed = MakeFlowRow(true);

            _cmbSpeedPreset = new ComboBox();
            _cmbSpeedPreset.Width = Dpi.S(128);
            _cmbSpeedPreset.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbSpeedPreset.Margin = Dpi.Pad(2, 4, 8, 3);
            _cmbSpeedPreset.Items.Add("普通满速 (推荐)");
            _cmbSpeedPreset.Items.Add("Premium 满速");
            _cmbSpeedPreset.Items.Add("批量防限流");
            _cmbSpeedPreset.Items.Add("自定义");
            _cmbSpeedPreset.SelectedIndexChanged += OnSpeedPresetSelectedChanged;
            row2Speed.Controls.Add(_cmbSpeedPreset);

            row2Speed.Controls.Add(MakeInlineLabel("线程(-t):"));
            _numThreads = MakeNumeric(1, 64, 8, 50);
            _numThreads.ValueChanged += OnManualTuningChanged;
            row2Speed.Controls.Add(_numThreads);

            row2Speed.Controls.Add(MakeInlineLabel("任务(-l):"));
            _numLimit = MakeNumeric(1, 32, 2, 48);
            _numLimit.ValueChanged += OnManualTuningChanged;
            row2Speed.Controls.Add(_numLimit);

            row2Speed.Controls.Add(MakeInlineLabel("连接池:"));
            _numPool = MakeNumeric(0, 64, 16, 50);
            _numPool.ValueChanged += OnManualTuningChanged;
            row2Speed.Controls.Add(_numPool);

            row2Speed.Controls.Add(MakeInlineLabel("分块(-s):"));
            _cmbChunkSize = new ComboBox();
            _cmbChunkSize.Width = Dpi.S(82);
            _cmbChunkSize.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbChunkSize.Margin = Dpi.Pad(2, 4, 8, 3);
            _cmbChunkSize.Items.Add("512 KiB");
            _cmbChunkSize.Items.Add("256 KiB");
            _cmbChunkSize.Items.Add("128 KiB");
            _cmbChunkSize.Items.Add("默认");
            _cmbChunkSize.SelectedIndex = 0;
            _cmbChunkSize.SelectedIndexChanged += OnManualTuningChanged;
            row2Speed.Controls.Add(_cmbChunkSize);

            row2Speed.Controls.Add(MakeInlineLabel("间隔:"));
            _cmbDelay = new ComboBox();
            _cmbDelay.Width = Dpi.S(70);
            _cmbDelay.DropDownStyle = ComboBoxStyle.DropDown;
            _cmbDelay.Margin = Dpi.Pad(2, 4, 2, 3);
            _cmbDelay.Items.Add("0");
            _cmbDelay.Items.Add("200ms");
            _cmbDelay.Items.Add("500ms");
            _cmbDelay.Items.Add("1s");
            _cmbDelay.Items.Add("2s");
            _cmbDelay.Text = "0";
            _cmbDelay.TextChanged += OnManualTuningChanged;
            row2Speed.Controls.Add(_cmbDelay);

            setGrid.SetColumnSpan(row2Speed, 3);
            setGrid.Controls.Add(row2Speed, 1, 2);

            // Row 3: Switches (wraps cleanly if window shrinks)
            setGrid.Controls.Add(MakeGridLabel("下载选项："), 0, 3);
            var row2Flow = MakeFlowRow(true);

            _chkGroup = MakeCheck("同组全下(--group)", false);
            _chkSkipSame = MakeCheck("跳过已有(--skip-same)", true);
            _chkKeepOrigName = MakeCheck("保持原文件名", true);
            _chkTakeout = MakeCheck("Takeout通道", false);
            _chkOverwrite = MakeCheck("覆盖已有", false);
            _chkRewriteExt = MakeCheck("修正后缀", false);
            _chkDesc = MakeCheck("倒序(--desc)", false);

            row2Flow.Controls.Add(_chkGroup);
            row2Flow.Controls.Add(_chkSkipSame);
            row2Flow.Controls.Add(_chkKeepOrigName);
            row2Flow.Controls.Add(_chkTakeout);
            row2Flow.Controls.Add(_chkOverwrite);
            row2Flow.Controls.Add(_chkRewriteExt);
            row2Flow.Controls.Add(_chkDesc);
            setGrid.SetColumnSpan(row2Flow, 3);
            setGrid.Controls.Add(row2Flow, 1, 3);

            // Row 4: Media Filters (tdln)
            setGrid.Controls.Add(MakeGridLabel("媒体过滤："), 0, 4);
            var row3Flow = MakeFlowRow(true);

            row3Flow.Controls.Add(MakeInlineLabel("仅含后缀(-i):"));
            _txtIncludeExt = new TextBox();
            _txtIncludeExt.Width = Dpi.S(96);
            _txtIncludeExt.Margin = Dpi.Pad(2, 4, 8, 3);
            row3Flow.Controls.Add(_txtIncludeExt);

            row3Flow.Controls.Add(MakeInlineLabel("排除(-e):"));
            _txtExcludeExt = new TextBox();
            _txtExcludeExt.Width = Dpi.S(86);
            _txtExcludeExt.Margin = Dpi.Pad(2, 4, 8, 3);
            row3Flow.Controls.Add(_txtExcludeExt);

            row3Flow.Controls.Add(MakeInlineLabel("MIME:"));
            _txtMimeFilter = new TextBox();
            _txtMimeFilter.Width = Dpi.S(115);
            _txtMimeFilter.Margin = Dpi.Pad(2, 4, 8, 3);
            row3Flow.Controls.Add(_txtMimeFilter);

            row3Flow.Controls.Add(MakeInlineLabel("体积MB:"));
            _numMinSizeMb = MakeDecimalNumeric(0, 102400, 0, 62);
            row3Flow.Controls.Add(_numMinSizeMb);

            var lblDash = MakeInlineLabel("~");
            lblDash.Margin = Dpi.Pad(2, 6, 2, 2);
            row3Flow.Controls.Add(lblDash);

            _numMaxSizeMb = MakeDecimalNumeric(0, 102400, 0, 62);
            row3Flow.Controls.Add(_numMaxSizeMb);

            var lblHint = MakeInlineLabel("(0=不限)");
            lblHint.Tag = "muted";
            row3Flow.Controls.Add(lblHint);

            setGrid.SetColumnSpan(row3Flow, 3);
            setGrid.Controls.Add(row3Flow, 1, 4);

            grpSet.Body.Controls.Add(setGrid);
            root.Controls.Add(grpSet, 0, 1);

            // 3. Action Buttons Row
            var actPanel = MakeFlowRow(true);
            actPanel.Padding = Dpi.Pad(2, 4, 0, 4);

            _btnStart = CreatePrimaryButton("开始下载", 118, Color.FromArgb(14, 165, 233));
            _btnStart.Click += delegate { StartDownload(false, false, null, null); };

            _btnContinue = CreateSecondaryButton("断点续传", 100);
            _btnContinue.Height = _btnStart.Height;
            _btnContinue.Margin = Dpi.Pad(8, 2, 2, 2);
            _btnContinue.Click += delegate { StartDownload(true, false, null, null); };

            _btnRestart = CreateSecondaryButton("重新下载 (--restart)", 138);
            _btnRestart.Height = _btnStart.Height;
            _btnRestart.Margin = Dpi.Pad(6, 2, 2, 2);
            _btnRestart.Click += delegate { StartDownload(false, true, null, null); };

            _btnStop = CreateDangerButton("停止下载", 96);
            _btnStop.Enabled = false;
            _btnStop.Margin = Dpi.Pad(8, 2, 2, 2);
            _btnStop.Click += OnStopClick;

            _btnQuickServe = CreateSecondaryButton("发送到边下边播 (--serve)", 164);
            _btnQuickServe.Height = _btnStart.Height;
            _btnQuickServe.Margin = Dpi.Pad(14, 2, 2, 2);
            _btnQuickServe.Click += OnQuickServeFromDownloadTab;

            actPanel.Controls.Add(_btnStart);
            actPanel.Controls.Add(_btnContinue);
            actPanel.Controls.Add(_btnRestart);
            actPanel.Controls.Add(_btnStop);
            actPanel.Controls.Add(_btnQuickServe);
            root.Controls.Add(actPanel, 0, 2);

            // 4. Progress Card with ProgressListView
            var grpProg = CreateCard("实时传输任务", "tdln 原生 JSONL 结构化进度 · 双击定位本地文件 · 右键管理/删临时文件");
            var progLayout = new TableLayoutPanel();
            progLayout.Dock = DockStyle.Fill;
            progLayout.ColumnCount = 1;
            progLayout.RowCount = 2;
            progLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.S(34)));
            progLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var statsGrid = new TableLayoutPanel();
            statsGrid.Dock = DockStyle.Fill;
            statsGrid.ColumnCount = 4;
            statsGrid.RowCount = 1;
            statsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            statsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            statsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            statsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            statsGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            statsGrid.Margin = new Padding(0);
            statsGrid.Padding = Dpi.Pad(0, 0, 0, 4);

            _lblStatus = MakeStatLabel("状态：就绪", UiTheme.Current.TextPrimary, true);
            _lblStatus.Tag = "keepcolor";
            _lblStatus.Anchor = AnchorStyles.Left;
            _lblStatus.Margin = Dpi.Pad(0, 0, 18, 0);
            _lblSummary = MakeStatLabel("已完成：0 个", UiTheme.Current.Success, true);
            _lblSummary.Tag = "success";
            _lblSummary.Anchor = AnchorStyles.Left;
            _lblSummary.AutoEllipsis = true;
            _lblSummary.Margin = Dpi.Pad(0, 0, 8, 0);

            _btnDeleteTask = CreateSecondaryButton("删除选中", 78);
            _btnDeleteTask.Kind = ModernButtonKind.GhostDanger;
            _btnDeleteTask.Anchor = AnchorStyles.Right;
            _btnDeleteTask.Margin = Dpi.Pad(4, 0, 4, 0);
            _btnDeleteTask.Click += delegate { DeleteSelectedTasks(); };

            _btnClearTasks = CreateSecondaryButton("清空列表", 78);
            _btnClearTasks.Anchor = AnchorStyles.Right;
            _btnClearTasks.Margin = new Padding(0);
            _btnClearTasks.Click += OnClearTasksClick;

            statsGrid.Controls.Add(_lblStatus, 0, 0);
            statsGrid.Controls.Add(_lblSummary, 1, 0);
            statsGrid.Controls.Add(_btnDeleteTask, 2, 0);
            statsGrid.Controls.Add(_btnClearTasks, 3, 0);

            progLayout.Controls.Add(statsGrid, 0, 0);

            _lvTasks = new ProgressListView();
            _lvTasks.Dock = DockStyle.Fill;
            _lvTasks.MultiSelect = true;
            _lvTasks.Columns.Add("文件 / 任务", Dpi.S(210));
            _lvTasks.Columns.Add("状态", Dpi.S(86));
            _lvTasks.Columns.Add("进度", Dpi.S(155));
            _lvTasks.Columns.Add("已下 / 总大小", Dpi.S(145));
            _lvTasks.Columns.Add("分块 / 线程", Dpi.S(105));
            _lvTasks.Columns.Add("实时速度", Dpi.S(95));
            _lvTasks.Columns.Add("剩余时间", Dpi.S(85));
            _lvTasks.DoubleClick += OnTaskListDoubleClick;
            _lvTasks.KeyDown += OnTaskListKeyDown;

            _taskMenu = new ContextMenuStrip();
            _taskMenu.Items.Add("打开所在文件夹 / 定位文件", null, delegate { OnTaskListDoubleClick(this, EventArgs.Empty); });
            _taskMenu.Items.Add(new ToolStripSeparator());
            _taskMenu.Items.Add("删除选中任务...", null, delegate { DeleteSelectedTasks(); });
            _taskMenu.Items.Add("清空全部列表...", null, OnClearTasksClick);
            _lvTasks.ContextMenuStrip = _taskMenu;

            progLayout.Controls.Add(_lvTasks, 0, 1);

            grpProg.Body.Controls.Add(progLayout);
            root.Controls.Add(grpProg, 0, 3);

            // 5. Log Card
            var grpLog = CreateCard("运行日志", "引擎命令与实时事件流");
            var logLayout = new TableLayoutPanel();
            logLayout.Dock = DockStyle.Fill;
            logLayout.ColumnCount = 2;
            logLayout.RowCount = 1;
            logLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            logLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            logLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var logWrap = new Panel();
            logWrap.Dock = DockStyle.Fill;
            logWrap.Tag = "logwrap";
            logWrap.BackColor = UiTheme.Current.LogBg;
            logWrap.Padding = Dpi.Pad(8, 6, 8, 6);

            _txtLog = new TextBox();
            _txtLog.Multiline = true;
            _txtLog.ReadOnly = true;
            _txtLog.ScrollBars = ScrollBars.Vertical;
            _txtLog.Dock = DockStyle.Fill;
            _txtLog.Tag = "console";
            _txtLog.BackColor = UiTheme.Current.LogBg;
            _txtLog.ForeColor = UiTheme.Current.LogFg;
            _txtLog.Font = new Font("Consolas", 8.75f);
            _txtLog.BorderStyle = BorderStyle.None;
            logWrap.Controls.Add(_txtLog);
            logLayout.Controls.Add(logWrap, 0, 0);

            _btnClearLog = CreateSecondaryButton("清空日志", 78);
            _btnClearLog.Margin = Dpi.Pad(8, 0, 0, 0);
            _btnClearLog.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnClearLog.Click += delegate { _txtLog.Clear(); };
            logLayout.Controls.Add(_btnClearLog, 1, 0);

            grpLog.Body.Controls.Add(logLayout);
            root.Controls.Add(grpLog, 0, 4);
        }

        private void SetupTimers()
        {
            _clipTimer = new System.Windows.Forms.Timer();
            _clipTimer.Interval = 700;
            _clipTimer.Tick += OnClipboardTick;

            _uiRefreshTimer = new System.Windows.Forms.Timer();
            _uiRefreshTimer.Interval = 180;
            _uiRefreshTimer.Tick += delegate
            {
                if (DateTime.UtcNow >= _nextDispatch)
                {
                    _nextDispatch = DateTime.UtcNow.AddMilliseconds(750);
                    PumpQueue();
                }
                if (_tasksDirty)
                {
                    _tasksDirty = false;
                    RenderTasksList();
                }
                if (_vpsTasksDirty)
                {
                    _vpsTasksDirty = false;
                    RefreshVpsTasksListUi();
                }
            };
            _uiRefreshTimer.Start();
        }

        private void RefreshEngineDetection(bool logResult)
        {
            _engine = EngineAdapter.DetectEngine(_baseDir, _settings.BinaryPath);
            if (_engine.IsAvailable)
            {
                string tag = _engine.IsTdln ? "tdln (Rust)" : "tdl (旧版 Go)";
                string cleanVer = (_engine.Version ?? "").Replace("Version:", "").Replace("version:", "").Trim();
                string ver = string.IsNullOrEmpty(cleanVer) ? "" : (" v" + cleanVer.TrimStart('v'));
                _enginePill.SetPill(tag + ver, _engine.IsTdln ? "ok" : "warn");
                _btnPreview.Enabled = _engine.IsTdln && !_isRunning;
                _btnRestart.Enabled = _engine.IsTdln && !_isRunning;
                _btnLaunchTui.Enabled = _engine.IsTdln;
                if (logResult)
                {
                    AppendLog(string.Format("[引擎] 已加载 {0} ({1})", _engine.Path, tag));
                    if (!_engine.IsTdln)
                    {
                        AppendLog("[提示] 当前使用旧版 tdl.exe；建议安装 tdl-next (tdln.exe) 以启用 JSONL 进度条、会话浏览、解析预览、边下边播与账号体检。");
                    }
                }
            }
            else
            {
                _enginePill.SetPill("未检测到 tdln / tdl 引擎", "err");
                _btnPreview.Enabled = false;
                _btnRestart.Enabled = false;
                _btnLaunchTui.Enabled = false;
                if (logResult)
                {
                    AppendLog("[警告] 未在当前目录或 PATH 中找到 tdln.exe 或 tdl.exe。");
                    AppendLog("[安装提示] 在 PowerShell 中执行: irm https://raw.githubusercontent.com/beautifulrem/tdl-next/main/scripts/install.ps1 | iex");
                }
            }
            UpdateAdminEngineButtons();
        }

        private void OnSelectEngineClick(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "选择 tdln.exe 或 tdl.exe";
                dlg.Filter = "TDL 可执行文件 (tdln.exe;tdl.exe)|tdln.exe;tdl.exe|可执行文件 (*.exe)|*.exe";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _settings.BinaryPath = dlg.FileName;
                    SaveSettingsFromUi();
                    RefreshEngineDetection(true);
                }
            }
        }

        private void OnUpdateEngineClick(object sender, EventArgs e)
        {
            if (_updatingEngine) return;
            if (_isRunning || _serveRunning)
            {
                MessageBox.Show(this, "当前有本地下载或边下边播任务正在使用引擎，请先停止后再更新。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            SaveSettingsFromUi();
            if (!_engine.IsAvailable || !_engine.IsTdln)
            {
                var ans = MessageBox.Show(this,
                    "当前未检测到 tdln.exe (tdl-next)。\r\n是否打开 PowerShell 自动安装最新版 tdln？",
                    "安装 tdln 引擎", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (ans == DialogResult.Yes)
                {
                    string psCmd = "irm https://raw.githubusercontent.com/beautifulrem/tdl-next/main/scripts/install.ps1 | iex";
                    string proxy = FormatUtil.NormalizeProxyInput(_settings.Proxy);
                    if (!string.IsNullOrEmpty(proxy) &&
                        (proxy.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || proxy.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                    {
                        string pq = proxy.Replace("'", "''");
                        psCmd = string.Format("$env:HTTP_PROXY='{0}'; $env:HTTPS_PROXY='{0}'; {1}", pq, psCmd);
                    }
                    try
                    {
                        Process.Start("powershell.exe", "-NoExit -ExecutionPolicy Bypass -Command \"" + psCmd.Replace("\"", "\\\"") + "\"");
                        AppendLog("[引擎安装] 已启动 PowerShell 安装最新版 tdln，完成后可重启或点「选择引擎」刷新。");
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, "启动 PowerShell 失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
                return;
            }

            _updatingEngine = true;
            _btnUpdateEngine.Enabled = false;
            _btnUpdateEngine.Text = "检查中...";
            string enginePath = _engine.Path;
            string checkArgs = EngineAdapter.BuildUpdateArgs(_settings, true, false);
            AppendLog("[引擎更新] 正在检查 tdln 新版本...");

            ThreadPool.QueueUserWorkItem(delegate
            {
                var res = EngineAdapter.RunCapture(enginePath, checkArgs, _baseDir, 30000);
                var info = EngineAdapter.ParseUpdateCheckResult(res);
                SafeUi(delegate
                {
                    if (!info.Success)
                    {
                        _updatingEngine = false;
                        _btnUpdateEngine.Text = "更新引擎";
                        _btnUpdateEngine.Enabled = !_isRunning && !_serveRunning;
                        AppendLog("[引擎更新] 检查失败：" + info.Error);
                        MessageBox.Show(this, "检查引擎更新失败：\r\n" + info.Error, "检查更新失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    if (!info.UpdateAvailable)
                    {
                        _updatingEngine = false;
                        _btnUpdateEngine.Text = "更新引擎";
                        _btnUpdateEngine.Enabled = !_isRunning && !_serveRunning;
                        string msg = string.Format("当前引擎 tdln v{0} 已是最新版本（最新 Release：v{1}）。", info.CurrentVersion, info.LatestVersion);
                        AppendLog("[引擎更新] " + msg);
                        MessageBox.Show(this, msg, "已是最新", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }

                    string prompt = string.Format("发现新版本 tdln v{0}（当前 v{1}，安装包 {2}）。\r\n\r\n是否立即下载校验并更新？",
                        info.LatestVersion, info.CurrentVersion, info.AssetName);
                    if (MessageBox.Show(this, prompt, "发现引擎新版本", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    {
                        _updatingEngine = false;
                        _btnUpdateEngine.Text = "更新引擎";
                        _btnUpdateEngine.Enabled = !_isRunning && !_serveRunning;
                        return;
                    }
                    if (_isRunning || _serveRunning)
                    {
                        _updatingEngine = false;
                        _btnUpdateEngine.Text = "更新引擎";
                        _btnUpdateEngine.Enabled = false;
                        MessageBox.Show(this, "检测到下载或串流任务已开始，已取消本次更新。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    _btnUpdateEngine.Text = "更新中...";
                    string applyArgs = EngineAdapter.BuildUpdateArgs(_settings, false, true);
                    AppendLog("[引擎更新] 开始下载并校验更新 tdln v" + info.LatestVersion + "...");

                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        var applyRes = EngineAdapter.RunCapture(enginePath, applyArgs, _baseDir, 180000);
                        SafeUi(delegate
                        {
                            _updatingEngine = false;
                            _btnUpdateEngine.Text = "更新引擎";
                            _btnUpdateEngine.Enabled = !_isRunning && !_serveRunning;
                            if (applyRes.ExitCode == 0)
                            {
                                RefreshEngineDetection(true);
                                AppendLog("[引擎更新] 更新完成：" + (applyRes.StdOut ?? "").Trim());
                                MessageBox.Show(this, "tdln 引擎已更新至 v" + info.LatestVersion + "！", "更新成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            }
                            else
                            {
                                string err = EngineAdapter.ExtractErrorText(applyRes);
                                AppendLog("[引擎更新失败] " + err);
                                MessageBox.Show(this, "更新引擎失败：\r\n" + err, "更新失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                            }
                        });
                    });
                });
            });
        }

        private void OnLaunchTuiClick(object sender, EventArgs e)
        {
            if (!_engine.IsAvailable || !_engine.IsTdln)
            {
                MessageBox.Show("原生全屏 TUI 需要 tdln.exe (tdl-next)。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            SaveSettingsFromUi();
            string gArgs = EngineAdapter.BuildGlobalArgs(_engine.Kind, _settings, false);
            string dirArg = string.IsNullOrEmpty(_settings.DownloadDir) ? "" : (" -d " + FormatUtil.QuoteArg(_settings.DownloadDir.TrimEnd('\\')));
            string cmd = string.Format("/k \"\"{0}\"{1} tui{2}\"", _engine.Path, gArgs, dirArg);
            try
            {
                Process.Start("cmd.exe", cmd);
                AppendLog("[TUI] 已在独立终端启动 tdln tui。");
            }
            catch (Exception ex)
            {
                AppendLog("[错误] 启动 TUI 失败：" + ex.Message);
            }
        }

        private void OnUrlsDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
        }

        private void OnUrlsDragDrop(object sender, DragEventArgs e)
        {
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null) return;
            foreach (string f in files)
            {
                if (f.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    AppendRawLineToUrls(f);
                }
            }
        }

        private void OnAddJsonFileClick(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "选择导出的聊天记录 JSON 文件";
                dlg.Filter = "JSON 文件 (*.json)|*.json|所有文件 (*.*)|*.*";
                dlg.Multiselect = true;
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    foreach (string f in dlg.FileNames)
                    {
                        AppendRawLineToUrls(f);
                    }
                }
            }
        }

        private void AppendRawLineToUrls(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            string cur = _txtUrls.Text.TrimEnd();
            if (cur.IndexOf(line, StringComparison.OrdinalIgnoreCase) >= 0) return;
            if (cur.Length > 0) cur += Environment.NewLine;
            _txtUrls.Text = cur + line;
            _txtUrls.SelectionStart = _txtUrls.Text.Length;
            _txtUrls.ScrollToCaret();
        }

        private void OnPreviewClick(object sender, EventArgs e)
        {
            if (_isRunning) return;
            if (!_engine.IsAvailable || !_engine.IsTdln)
            {
                MessageBox.Show("解析预览 (--dry-run --json) 需要 tdln.exe (tdl-next)。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            List<string> urls = FormatUtil.ExtractUrls(_txtUrls.Text);
            List<string> files = FormatUtil.ExtractExportJsonPaths(_txtUrls.Text);
            if (urls.Count == 0 && files.Count == 0)
            {
                MessageBox.Show("请先粘贴 Telegram 链接或添加导出 JSON 文件。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            SaveSettingsFromUi();
            string args = EngineAdapter.BuildDownloadArgs(_engine.Kind, _settings, urls, files, false, false, true);
            _btnPreview.Enabled = false;
            _btnPreview.Text = "正在解析...";
            AppendLog("[预览] tdln " + args);

            ThreadPool.QueueUserWorkItem(delegate
            {
                var cmdRes = EngineAdapter.RunCapture(_engine.Path, args, _baseDir, 90000);
                var preview = EngineAdapter.ParseDryRunOutput(cmdRes);
                SafeUi(delegate
                {
                    _btnPreview.Enabled = !_isRunning && _engine.IsTdln;
                    _btnPreview.Text = "解析预览 (--dry-run)";
                    if (!string.IsNullOrEmpty(preview.RawError) && preview.Items.Count == 0)
                    {
                        AppendLog("[预览失败] " + preview.RawError);
                        MessageBox.Show("解析失败：\n" + preview.RawError, "预览失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                    if (preview.Items.Count == 0)
                    {
                        string msg = string.Format("没有需要下载的新文件。\n已有跳过: {0}，过滤跳过: {1}，已删除: {2}，失败: {3}",
                            preview.SkippedExisting, preview.SkippedFiltered, preview.SkippedDeleted, preview.Failures.Count);
                        if (preview.Failures.Count > 0)
                            msg += "\n\n失败详情:\n" + string.Join("\n", preview.Failures.ToArray());
                        MessageBox.Show(msg, "解析结果", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }

                    using (var dlg = new PreviewDialog(preview))
                    {
                        if (dlg.ShowDialog(this) == DialogResult.OK && dlg.SelectedItems.Count > 0)
                        {
                            if (dlg.SelectedItems.Count == preview.Items.Count)
                            {
                                StartDownload(false, false, urls, files);
                            }
                            else
                            {
                                var byPeer = new Dictionary<long, List<PreviewItem>>();
                                foreach (var it in dlg.SelectedItems)
                                {
                                    if (!byPeer.ContainsKey(it.PeerId)) byPeer[it.PeerId] = new List<PreviewItem>();
                                    byPeer[it.PeerId].Add(it);
                                }
                                var tempFiles = new List<string>();
                                foreach (var kv in byPeer)
                                {
                                    string tf = EngineAdapter.WriteSelectedPreviewExportJson(kv.Key, kv.Value);
                                    _tempFilesToClean.Add(tf);
                                    tempFiles.Add(tf);
                                }
                                StartDownload(false, false, new List<string>(), tempFiles);
                            }
                        }
                    }
                });
            });
        }

        public void StartDownload(bool continueResume, bool restart, List<string> overrideUrls, List<string> overrideFiles)
        {
            if (!_engine.IsAvailable)
            {
                MessageBox.Show("未找到 tdln.exe 或 tdl.exe，请先点击顶部「选择引擎」或安装 tdl-next。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            List<string> urls = overrideUrls ?? FormatUtil.ExtractUrls(_txtUrls.Text);
            List<string> files = overrideFiles ?? FormatUtil.ExtractExportJsonPaths(_txtUrls.Text);

            if (continueResume && _engine.IsTdln && urls.Count == 0 && files.Count == 0)
            {
                urls = FormatUtil.ExtractUrls(_settings.LastUrls);
                files = FormatUtil.ExtractExportJsonPaths(_settings.LastUrls);
                if (urls.Count > 0 || files.Count > 0)
                {
                    _txtUrls.Text = _settings.LastUrls;
                }
            }

            if (!(continueResume && !_engine.IsTdln) && urls.Count == 0 && files.Count == 0)
            {
                MessageBox.Show("请先粘贴至少一条 Telegram 消息链接（https://t.me/...）或添加导出 JSON 文件。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            SaveSettingsFromUi();
            if (urls.Count > 0 || files.Count > 0)
            {
                try
                {
                    for (int i = 0; i < files.Count; i++)
                    {
                        if (!_tempFilesToClean.Contains(files[i])) continue;
                        string cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TDL-Desktop", "sources");
                        Directory.CreateDirectory(cache);
                        string text = File.ReadAllText(files[i]);
                        string source = Path.Combine(cache, VpsRelayEngine.Key(text) + ".json");
                        VpsRelayEngine.SaveAtomic(source, text);
                        files[i] = source;
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show("无法保存续传清单：" + ex.Message);
                    return;
                }
                var combined = new List<string>();
                combined.AddRange(urls);
                combined.AddRange(files);
                _settings.LastUrls = string.Join(Environment.NewLine, combined.ToArray());
                if (overrideFiles != null && overrideFiles.Count > 0) _txtUrls.Text = _settings.LastUrls;
                ConfigStore.Save(_configPath, _settings);
            }

            EnqueueDownload(urls, files, continueResume, restart, null);
        }

        private void StartLocalWorker(QueueItem job)
        {
            var options = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<AppSettings>(JsonUtil.Serialize(job.Options));
            options.Proxy = _settings.Proxy;
            if (!File.Exists(options.BinaryPath)) throw new FileNotFoundException("未找到已选引擎，请恢复原路径后重试");
            foreach (var file in job.Files) if (!File.Exists(file)) throw new FileNotFoundException("下载清单不存在：" + file);
            var kind = EngineAdapter.InferKindFromPath(options.BinaryPath);
            bool continueResume = job.Resume || (job.Recover && kind == EngineKind.Tdln);
            bool restart = job.Restart && !job.Recover;
            if (!string.IsNullOrWhiteSpace(options.DownloadDir)) Directory.CreateDirectory(options.DownloadDir);
            string args = EngineAdapter.BuildDownloadArgs(kind, options, job.Urls, job.Files, continueResume, restart, false);
            _localErrors = "";
            _stopRequested = false;
            _tracker = new ProgressTracker(kind);
            _lvTasks.Items.Clear();
            SetRunningState(true);
            UpdateStatus(continueResume ? "正在断点续传..." : (restart ? "正在重新下载..." : "正在连接 Telegram..."), Color.FromArgb(34, 158, 217));
            _lblSummary.Text = "已完成：0 个";
            AppendLog(string.Format("[开始] {0} {1}", Path.GetFileName(options.BinaryPath), job.Label));

            var psi = new ProcessStartInfo();
            psi.FileName = options.BinaryPath;
            psi.Arguments = args;
            psi.WorkingDirectory = _baseDir;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            psi.EnvironmentVariables["NO_COLOR"] = "1";
            if (kind != EngineKind.Tdln)
            {
                psi.EnvironmentVariables["TDL_DISABLE_PROGRESS_PS"] = "true";
            }

            try
            {
                var p = new Process();
                p.StartInfo = psi;
                p.Start();
                lock (_dlProcLock) { _dlProc = p; }
                Thread stdout = StartStreamReader(p.StandardOutput, false);
                Thread stderr = StartStreamReader(p.StandardError, true);
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try { p.WaitForExit(); stdout.Join(); stderr.Join(); }
                    catch (Exception ex) { AppendLog("[进程收尾] " + ex.Message); }
                    OnDownloadProcessExited(p, EventArgs.Empty);
                });
            }
            catch (Exception ex)
            {
                KillDownloadProcess();
                SetRunningState(false);
                AppendLog("[错误] 启动下载进程失败：" + ex.Message);
                UpdateStatus("启动失败", Color.FromArgb(220, 76, 70));
                throw;
            }
        }

        private Thread StartStreamReader(StreamReader reader, bool isErr)
        {
            var th = new Thread(delegate()
            {
                var buf = new char[2048];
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
                                    HandleDownloadOutputLine(line, isErr);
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
                        HandleDownloadOutputLine(sb.ToString(), isErr);
                    }
                }
                catch (Exception ex) { AppendLog("[读取进度] " + ex.Message); }
            });
            th.IsBackground = true;
            th.Start();
            return th;
        }

        private void HandleDownloadOutputLine(string rawLine, bool isErr)
        {
            if (_tracker == null) return;
            bool uiChanged;
            string logMsg;
            lock (_tracker)
            {
                logMsg = _tracker.ProcessLine(rawLine, isErr, out uiChanged);
                if (isErr && !string.IsNullOrWhiteSpace(logMsg))
                {
                    _localErrors += " " + logMsg;
                    if (_localErrors.Length > 2048) _localErrors = _localErrors.Substring(_localErrors.Length - 2048);
                }
            }
            if (!string.IsNullOrEmpty(logMsg))
            {
                AppendLog(logMsg);
            }
            if (uiChanged)
            {
                _tasksDirty = true;
            }
        }

        private void RenderTasksList()
        {
            if (_tracker == null) return;
            List<DownloadTaskRow> snapshot = new List<DownloadTaskRow>();
            string overallSpeed;
            string rateNotice;
            int doneCount;
            int activeCount;
            int skippedExist;
            int skippedFilt;
            int failCount;

            lock (_tracker)
            {
                foreach (string id in _tracker.TaskOrder)
                {
                    if (_tracker.Tasks.ContainsKey(id)) snapshot.Add(_tracker.Tasks[id]);
                }
                overallSpeed = _tracker.OverallSpeedText;
                rateNotice = _tracker.ActiveRateLimitNotice;
                doneCount = _tracker.DoneCount;
                activeCount = _tracker.ActiveCount();
                skippedExist = _tracker.Summary.SkippedExisting;
                skippedFilt = _tracker.Summary.SkippedFiltered;
                failCount = _tracker.Summary.FailedMessages.Count;
            }

            if (_isRunning)
            {
                if (!string.IsNullOrEmpty(rateNotice))
                    UpdateStatus(rateNotice, Color.FromArgb(180, 83, 9));
                else if (activeCount > 0)
                    UpdateStatus("下载中", Color.FromArgb(34, 158, 217));
            }

            var sumSb = new StringBuilder();
            if (!string.IsNullOrEmpty(overallSpeed)) sumSb.Append("总速度：").Append(overallSpeed).Append("  |  ");
            sumSb.AppendFormat("进行中：{0}  |  已完成：{1}", activeCount, doneCount);
            if (skippedExist > 0) sumSb.AppendFormat("  |  跳过已有：{0}", skippedExist);
            if (skippedFilt > 0) sumSb.AppendFormat("  |  过滤：{0}", skippedFilt);
            if (failCount > 0) sumSb.AppendFormat("  |  失败：{0}", failCount);
            _lblSummary.Text = sumSb.ToString();

            _lvTasks.BeginUpdate();
            try
            {
                for (int i = 0; i < snapshot.Count; i++)
                {
                    var t = snapshot[i];
                    string stateText = FormatUtil.TranslateState(t.State);
                    if (t.State == "rate_limited" && t.RateLimitWaitSec > 0)
                        stateText = string.Format("限流 {0}s", t.RateLimitWaitSec);

                    string sizeText;
                    if (t.TotalBytes > 0)
                        sizeText = FormatUtil.FormatBytes(t.BytesDone) + " / " + FormatUtil.FormatBytes(t.TotalBytes);
                    else if (!string.IsNullOrEmpty(t.FallbackSizeText))
                        sizeText = t.FallbackSizeText;
                    else if (t.BytesDone > 0)
                        sizeText = FormatUtil.FormatBytes(t.BytesDone);
                    else
                        sizeText = "-";

                    string chunkWorkerText = "-";
                    if (t.TotalChunks > 0 || t.TargetWorkers > 0)
                        chunkWorkerText = string.Format("{0}/{1} · {2}T", t.ChunksDone, t.TotalChunks, t.ActiveWorkers);

                    string speedText = t.BytesPerSec > 0
                        ? FormatUtil.FormatSpeed(t.BytesPerSec)
                        : (!string.IsNullOrEmpty(t.FallbackSpeedText) ? t.FallbackSpeedText : "-");

                    string etaText = t.EtaSeconds >= 0
                        ? FormatUtil.FormatDuration(t.EtaSeconds)
                        : (!string.IsNullOrEmpty(t.FallbackEtaText) ? t.FallbackEtaText : "-");

                    if (i < _lvTasks.Items.Count)
                    {
                        var lvi = _lvTasks.Items[i];
                        lvi.Tag = t;
                        lvi.Text = t.DisplayName;
                        lvi.SubItems[1].Text = stateText;
                        lvi.SubItems[2].Text = string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", t.GetPercent());
                        lvi.SubItems[3].Text = sizeText;
                        lvi.SubItems[4].Text = chunkWorkerText;
                        lvi.SubItems[5].Text = speedText;
                        lvi.SubItems[6].Text = etaText;
                    }
                    else
                    {
                        var lvi = new ListViewItem(t.DisplayName);
                        lvi.Tag = t;
                        lvi.SubItems.Add(stateText);
                        lvi.SubItems.Add(string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", t.GetPercent()));
                        lvi.SubItems.Add(sizeText);
                        lvi.SubItems.Add(chunkWorkerText);
                        lvi.SubItems.Add(speedText);
                        lvi.SubItems.Add(etaText);
                        _lvTasks.Items.Add(lvi);
                    }
                }
                while (_lvTasks.Items.Count > snapshot.Count)
                {
                    _lvTasks.Items.RemoveAt(_lvTasks.Items.Count - 1);
                }
            }
            finally
            {
                _lvTasks.EndUpdate();
            }
        }

        private void OnDownloadProcessExited(object sender, EventArgs e)
        {
            int code = -1;
            try
            {
                var p = sender as Process;
                if (p != null) code = p.ExitCode;
            }
            catch { }

            lock (_dlProcLock)
            {
                if (_dlProc != null)
                {
                    try { _dlProc.Dispose(); } catch { }
                    _dlProc = null;
                }
            }

            SafeUi(delegate()
            {
                SetRunningState(false);
                if (_stopRequested && _tracker != null)
                {
                    lock (_tracker)
                    {
                        _tracker.MarkActiveStopped();
                    }
                }
                RenderTasksList();

                if (_tracker != null)
                {
                    lock (_tracker)
                    {
                        foreach (var rec in _tracker.Summary.CompletedRecords)
                        {
                            _history.Insert(0, rec);
                        }
                        foreach (var rec in _tracker.Summary.FailedRecords)
                        {
                            _history.Insert(0, rec);
                        }
                    }
                    HistoryStore.Save(_historyPath, _history);
                    RefreshHistoryListUi();
                }

                bool success = !_stopRequested && code == 0 && (_tracker == null || _tracker.Summary.FailedRecords.Count == 0);
                string error = _tracker != null && _tracker.Summary.FailedMessages.Count > 0
                    ? string.Join(" | ", _tracker.Summary.FailedMessages.ToArray()) : _localErrors.Trim();
                string destination = _activeLocal == null ? "" : _activeLocal.Options.DownloadDir;
                FinishQueue(_activeLocal, success, string.IsNullOrEmpty(error) ? "引擎退出码 " + code : error);
                if (_stopRequested)
                {
                    UpdateStatus("已停止，可尝试从已保存的分块续传", Color.FromArgb(180, 120, 20));
                    AppendLog("[停止] 已中止下载。可在「任务队列」继续已暂停任务。");
                }
                else if (success)
                {
                    UpdateStatus("下载完成", Color.FromArgb(16, 142, 72));
                    AppendLog("[完成] 全部下载任务已完成！保存在：" + destination);
                }
                else
                {
                    UpdateStatus("结束但有错误 (退出码 " + code + ")", Color.FromArgb(220, 76, 70));
                    AppendLog(string.Format("[结束] 引擎退出代码 {0}，请查看上方日志。", code));
                }
            });
        }

        private void OnTaskListDoubleClick(object sender, EventArgs e)
        {
            if (_lvTasks.SelectedItems.Count == 0) return;
            var task = _lvTasks.SelectedItems[0].Tag as DownloadTaskRow;
            if (task == null) return;
            if (!string.IsNullOrEmpty(task.Destination) && File.Exists(task.Destination))
            {
                try { Process.Start("explorer.exe", "/select," + FormatUtil.QuoteArg(task.Destination)); } catch { }
            }
            else
            {
                OnOpenDirClick(sender, e);
            }
        }

        private void OnTaskListKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Delete && _lvTasks.SelectedItems.Count > 0)
            {
                e.Handled = true;
                DeleteSelectedTasks();
            }
        }

        private List<string> FindLocalFilesForTask(DownloadTaskRow task, string downloadDir)
        {
            var found = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (task == null) return found;

            if (!string.IsNullOrEmpty(task.Destination))
            {
                if (File.Exists(task.Destination) && seen.Add(task.Destination))
                    found.Add(task.Destination);
                string tmp = task.Destination + ".tmp";
                if (File.Exists(tmp) && seen.Add(tmp))
                    found.Add(tmp);
            }

            if (!string.IsNullOrEmpty(downloadDir) && Directory.Exists(downloadDir) && !string.IsNullOrEmpty(task.TaskId))
            {
                string id = task.TaskId.Trim();
                int dash = id.IndexOf('-');
                string prefix = dash > 0 ? id.Substring(0, dash) : id;
                if (prefix.Length >= 6)
                {
                    try
                    {
                        string[] matches = Directory.GetFiles(downloadDir, ".tdln." + prefix + "*.part");
                        foreach (string f in matches)
                        {
                            if (seen.Add(f)) found.Add(f);
                        }
                    }
                    catch { }
                }
            }
            return found;
        }

        private void DeleteSelectedTasks()
        {
            if (_lvTasks.SelectedItems.Count == 0)
            {
                MessageBox.Show(this, "请先在列表中选中要删除的任务。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (_isRunning)
            {
                MessageBox.Show(this, "当前正在下载中，请先点击「停止下载」再删除任务。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var selected = new List<DownloadTaskRow>();
            foreach (ListViewItem item in _lvTasks.SelectedItems)
            {
                var row = item.Tag as DownloadTaskRow;
                if (row != null) selected.Add(row);
            }
            if (selected.Count == 0) return;

            string dir = _txtDir.Text.Trim();
            var localFiles = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool hasUnfinished = false;
            foreach (var row in selected)
            {
                if (row.State != "completed") hasUnfinished = true;
                foreach (string f in FindLocalFilesForTask(row, dir))
                {
                    if (seen.Add(f)) localFiles.Add(f);
                }
            }

            string msg = selected.Count == 1
                ? string.Format("确定要删除任务「{0}」吗？", selected[0].DisplayName)
                : string.Format("确定要删除选中的 {0} 个任务吗？", selected.Count);

            bool deleteFilesConfirmed = false;
            using (var dlg = new DeleteTasksDialog("确认删除任务", msg, localFiles, false))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                deleteFilesConfirmed = dlg.DeleteLocalFiles;
            }

            if (deleteFilesConfirmed)
            {
                foreach (string f in localFiles)
                {
                    try
                    {
                        if (File.Exists(f))
                        {
                            File.Delete(f);
                            AppendLog("[清理] 已删除本地文件：" + Path.GetFileName(f));
                        }
                    }
                    catch (Exception ex)
                    {
                        AppendLog("[警告] 删除本地文件失败：" + Path.GetFileName(f) + " - " + ex.Message);
                    }
                }
                if (hasUnfinished) CancelPausedLocalQueueJob();
            }

            if (_tracker != null)
            {
                lock (_tracker)
                {
                    foreach (var row in selected)
                    {
                        _tracker.RemoveTask(row.TaskId);
                    }
                }
            }
            RenderTasksList();
            if (_lvTasks.Items.Count == 0)
            {
                UpdateStatus("就绪", UiTheme.Current.TextPrimary);
                _lblSummary.Text = "已完成：0 个";
            }
        }

        private void OnClearTasksClick(object sender, EventArgs e)
        {
            if (_isRunning)
            {
                MessageBox.Show(this, "当前正在下载中，请先点击「停止下载」再清空列表。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (_lvTasks.Items.Count == 0) return;

            string dir = _txtDir.Text.Trim();
            var localFiles = new List<string>();
            bool hasUnfinished = false;
            if (_tracker != null)
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                lock (_tracker)
                {
                    foreach (var kv in _tracker.Tasks)
                    {
                        if (kv.Value.State != "completed") hasUnfinished = true;
                        foreach (string f in FindLocalFilesForTask(kv.Value, dir))
                        {
                            if (seen.Add(f)) localFiles.Add(f);
                        }
                    }
                }
            }

            string msg = string.Format("确定要清空列表中的全部 {0} 个任务吗？", _lvTasks.Items.Count);
            bool deleteFiles = false;
            using (var dlg = new DeleteTasksDialog("确认清空列表", msg, localFiles, false))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                deleteFiles = dlg.DeleteLocalFiles;
            }

            if (deleteFiles)
            {
                foreach (string f in localFiles)
                {
                    try
                    {
                        if (File.Exists(f))
                        {
                            File.Delete(f);
                            AppendLog("[清理] 已删除本地文件：" + Path.GetFileName(f));
                        }
                    }
                    catch (Exception ex)
                    {
                        AppendLog("[警告] 删除本地文件失败：" + Path.GetFileName(f) + " - " + ex.Message);
                    }
                }
                if (hasUnfinished) CancelPausedLocalQueueJob();
            }

            if (_tracker != null)
            {
                lock (_tracker)
                {
                    _tracker.Reset();
                }
            }
            _lvTasks.Items.Clear();
            UpdateStatus("就绪", UiTheme.Current.TextPrimary);
            _lblSummary.Text = "已完成：0 个";
        }

        private void OnStopClick(object sender, EventArgs e)
        {
            PauseActive(_activeLocal);
        }

        private void KillDownloadProcess()
        {
            lock (_dlProcLock)
            {
                if (_dlProc != null)
                {
                    try { if (!_dlProc.HasExited) _dlProc.Kill(); } catch { }
                }
            }
        }

        private void OnQuickServeFromDownloadTab(object sender, EventArgs e)
        {
            string raw = _txtUrls.Text.Trim();
            if (string.IsNullOrEmpty(raw))
            {
                MessageBox.Show("请先在下载框中粘贴至少一条 Telegram 消息链接。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            _txtServeUrls.Text = raw;
            ActivePageIndex = 2;
            StartServeSession();
        }

        private void SetRunningState(bool running)
        {
            _isRunning = running;
            _btnStart.Text = running ? "加入队列" : "开始下载";
            _btnContinue.Enabled = !running;
            _btnRestart.Enabled = !running && _engine.IsTdln;
            _btnPreview.Enabled = !running && _engine.IsTdln;
            _btnStop.Enabled = running;
            _btnSelectEngine.Enabled = !running;
            if (_btnUpdateEngine != null) _btnUpdateEngine.Enabled = !running && !_serveRunning && !_updatingEngine;
        }

        private void OnWatchClipChanged(object sender, EventArgs e)
        {
            if (_chkWatchClip.Checked)
            {
                try { _lastClipboard = Clipboard.ContainsText() ? Clipboard.GetText() : ""; } catch { _lastClipboard = ""; }
                _clipTimer.Start();
                AppendLog("[提示] 已开启剪贴板监听：复制 Telegram 消息链接会自动加入列表。");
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
            var existing = new HashSet<string>(FormatUtil.ExtractUrls(_txtUrls.Text), StringComparer.OrdinalIgnoreCase);
            var incoming = FormatUtil.ExtractUrls(text);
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
                    SaveSettingsFromUi();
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

        private void OnSpeedPresetSelectedChanged(object sender, EventArgs e)
        {
            if (_suppressPresetSync) return;
            int idx = _cmbSpeedPreset.SelectedIndex;
            if (idx < 0 || idx == 3) return; // 自定义

            _suppressPresetSync = true;
            try
            {
                if (idx == 0)
                {
                    // 普通满速 (推荐)
                    _numThreads.Value = 8;
                    _numLimit.Value = 2;
                    _numPool.Value = 16;
                    _cmbChunkSize.SelectedIndex = 0; // 512 KiB
                    _cmbDelay.Text = "0";
                }
                else if (idx == 1)
                {
                    // Premium 满速
                    _numThreads.Value = 16;
                    _numLimit.Value = 4;
                    _numPool.Value = 32;
                    _cmbChunkSize.SelectedIndex = 0; // 512 KiB
                    _cmbDelay.Text = "0";
                }
                else if (idx == 2)
                {
                    // 批量防限流
                    _numThreads.Value = 4;
                    _numLimit.Value = 2;
                    _numPool.Value = 8;
                    _cmbChunkSize.SelectedIndex = 0; // 512 KiB
                    _cmbDelay.Text = "500ms";
                }
            }
            finally
            {
                _suppressPresetSync = false;
            }
            AppendLog(string.Format("[预设] 已切换至「{0}」(-t {1}, -l {2}, --pool {3}, 分块 {4}, 间隔 {5})",
                _cmbSpeedPreset.Text, _numThreads.Value, _numLimit.Value, _numPool.Value, _cmbChunkSize.Text, _cmbDelay.Text));
        }

        private void OnManualTuningChanged(object sender, EventArgs e)
        {
            if (_suppressPresetSync || _cmbSpeedPreset == null) return;
            _suppressPresetSync = true;
            try
            {
                _cmbSpeedPreset.SelectedIndex = 3; // 自定义
            }
            finally
            {
                _suppressPresetSync = false;
            }
        }

        private void OnSaveProxyPresetClick(object sender, EventArgs e)
        {
            string norm = FormatUtil.NormalizeProxyInput(_cmbProxy.Text);
            _cmbProxy.Text = norm;
            if (string.IsNullOrEmpty(norm))
            {
                MessageBox.Show("请先输入或粘贴代理地址（如 socks5://127.0.0.1:7897 或 tg://socks?...）。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!_settings.ProxyPresets.Contains(norm))
            {
                _settings.ProxyPresets.Insert(0, norm);
                RefreshProxyComboItems(norm);
                SaveSettingsFromUi();
                AppendLog("[代理] 已保存代理节点：" + norm);
            }
            else
            {
                SaveSettingsFromUi();
                AppendLog("[代理] 该节点已在预设列表中：" + norm);
            }
        }

        private void OnRemoveProxyPresetClick(object sender, EventArgs e)
        {
            string cur = FormatUtil.NormalizeProxyInput(_cmbProxy.Text);
            if (string.IsNullOrEmpty(cur)) return;
            if (_settings.ProxyPresets.Remove(cur))
            {
                string next = _settings.ProxyPresets.Count > 0 ? _settings.ProxyPresets[0] : "";
                RefreshProxyComboItems(next);
                SaveSettingsFromUi();
                AppendLog("[代理] 已删除代理节点：" + cur);
            }
        }

        private void OnTestProxyClick(object sender, EventArgs e)
        {
            string proxy = FormatUtil.NormalizeProxyInput(_cmbProxy.Text);
            _cmbProxy.Text = proxy;
            if (string.IsNullOrEmpty(proxy))
            {
                MessageBox.Show("当前代理地址为空（将使用直连）。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            _btnTestProxy.Enabled = false;
            _btnTestProxy.Text = "测速中";
            ThreadPool.QueueUserWorkItem(delegate
            {
                long ms;
                string msg;
                bool ok = EngineAdapter.TestProxyTcpLatency(proxy, out ms, out msg);
                SafeUi(delegate
                {
                    _btnTestProxy.Enabled = !_isRunning;
                    _btnTestProxy.Text = "测连通";
                    AppendLog("[代理测速] " + msg);
                    MessageBox.Show(msg, ok ? "代理连通正常" : "代理连通异常", MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                });
            });
        }

        private void RefreshProxyComboItems(string selectedText)
        {
            _cmbProxy.BeginUpdate();
            _cmbProxy.Items.Clear();
            foreach (string p in _settings.ProxyPresets)
            {
                if (!string.IsNullOrEmpty(p)) _cmbProxy.Items.Add(p);
            }
            _cmbProxy.EndUpdate();
            _cmbProxy.Text = selectedText ?? "";
        }

        private int GetSelectedChunkSizeKb()
        {
            if (_cmbChunkSize == null) return 512;
            if (_cmbChunkSize.SelectedIndex == 0) return 512;
            if (_cmbChunkSize.SelectedIndex == 1) return 256;
            if (_cmbChunkSize.SelectedIndex == 2) return 128;
            return 0;
        }

        private string GetSelectedPresetKey()
        {
            if (_cmbSpeedPreset == null) return "custom";
            if (_cmbSpeedPreset.SelectedIndex == 0) return "normal";
            if (_cmbSpeedPreset.SelectedIndex == 1) return "premium";
            if (_cmbSpeedPreset.SelectedIndex == 2) return "safe";
            return "custom";
        }

        private void ApplySettingsToUi()
        {
            _suppressPresetSync = true;
            try
            {
                _cmbNamespace.Text = string.IsNullOrEmpty(_settings.Namespace) ? "default" : _settings.Namespace;
                _txtDir.Text = _settings.DownloadDir;

                string curProxy = FormatUtil.NormalizeProxyInput(_settings.Proxy);
                if (!string.IsNullOrEmpty(curProxy) && !_settings.ProxyPresets.Contains(curProxy))
                {
                    _settings.ProxyPresets.Insert(0, curProxy);
                }
                RefreshProxyComboItems(curProxy);

                _numThreads.Value = ClampDec(_settings.Threads, _numThreads.Minimum, _numThreads.Maximum);
                _numLimit.Value = ClampDec(_settings.Limit, _numLimit.Minimum, _numLimit.Maximum);
                _numPool.Value = ClampDec(_settings.Pool, _numPool.Minimum, _numPool.Maximum);

                if (_settings.ChunkSizeKb >= 512) _cmbChunkSize.SelectedIndex = 0;
                else if (_settings.ChunkSizeKb >= 256) _cmbChunkSize.SelectedIndex = 1;
                else if (_settings.ChunkSizeKb >= 128) _cmbChunkSize.SelectedIndex = 2;
                else _cmbChunkSize.SelectedIndex = 3;

                _cmbDelay.Text = string.IsNullOrEmpty(_settings.Delay) ? "0" : _settings.Delay;

                string pk = (_settings.SpeedPreset ?? "custom").ToLowerInvariant();
                if (pk == "normal") _cmbSpeedPreset.SelectedIndex = 0;
                else if (pk == "premium") _cmbSpeedPreset.SelectedIndex = 1;
                else if (pk == "safe") _cmbSpeedPreset.SelectedIndex = 2;
                else _cmbSpeedPreset.SelectedIndex = 3;

                _chkGroup.Checked = _settings.Group;
                _chkSkipSame.Checked = _settings.SkipSame;
                _chkKeepOrigName.Checked = _settings.KeepOrigName;
                _chkTakeout.Checked = _settings.Takeout;
                _chkOverwrite.Checked = _settings.Overwrite;
                _chkRewriteExt.Checked = _settings.RewriteExt;
                _chkDesc.Checked = _settings.Desc;
                _txtIncludeExt.Text = _settings.IncludeExt;
                _txtExcludeExt.Text = _settings.ExcludeExt;
                _txtMimeFilter.Text = _settings.MimeFilter;
                _numMinSizeMb.Value = ClampDec(_settings.MinSizeMb, _numMinSizeMb.Minimum, _numMinSizeMb.Maximum);
                _numMaxSizeMb.Value = ClampDec(_settings.MaxSizeMb, _numMaxSizeMb.Minimum, _numMaxSizeMb.Maximum);
                if (_numServePort != null) _numServePort.Value = ClampDec(_settings.ServePort, _numServePort.Minimum, _numServePort.Maximum);
                if (_txtPlayerPath != null) _txtPlayerPath.Text = _settings.PlayerPath;
                ApplyVpsSettingsToUi();
            }
            finally
            {
                _suppressPresetSync = false;
            }
        }

        private void SaveSettingsFromUi()
        {
            _settings.Namespace = string.IsNullOrEmpty(_cmbNamespace.Text.Trim()) ? "default" : _cmbNamespace.Text.Trim();
            _settings.DownloadDir = _txtDir.Text.Trim();
            string normProxy = FormatUtil.NormalizeProxyInput(_cmbProxy.Text);
            _cmbProxy.Text = normProxy;
            _settings.Proxy = normProxy;
            if (!string.IsNullOrEmpty(normProxy) && !_settings.ProxyPresets.Contains(normProxy))
            {
                _settings.ProxyPresets.Insert(0, normProxy);
            }
            _settings.SpeedPreset = GetSelectedPresetKey();
            _settings.Threads = (int)_numThreads.Value;
            _settings.Limit = (int)_numLimit.Value;
            _settings.Pool = (int)_numPool.Value;
            _settings.ChunkSizeKb = GetSelectedChunkSizeKb();
            string delayText = (_cmbDelay.Text ?? "").Trim();
            _settings.Delay = (delayText == "0" || delayText == "0ms" || delayText == "0s") ? "" : delayText;
            _settings.Group = _chkGroup.Checked;
            _settings.SkipSame = _chkSkipSame.Checked;
            _settings.KeepOrigName = _chkKeepOrigName.Checked;
            _settings.Takeout = _chkTakeout.Checked;
            _settings.Overwrite = _chkOverwrite.Checked;
            _settings.RewriteExt = _chkRewriteExt.Checked;
            _settings.Desc = _chkDesc.Checked;
            _settings.IncludeExt = _txtIncludeExt.Text.Trim();
            _settings.ExcludeExt = _txtExcludeExt.Text.Trim();
            _settings.MimeFilter = _txtMimeFilter.Text.Trim();
            _settings.MinSizeMb = _numMinSizeMb.Value;
            _settings.MaxSizeMb = _numMaxSizeMb.Value;
            if (_numServePort != null) _settings.ServePort = (int)_numServePort.Value;
            if (_txtPlayerPath != null) _settings.PlayerPath = _txtPlayerPath.Text.Trim();
            ConfigStore.Save(_configPath, _settings);
        }

        private decimal ClampDec(decimal val, decimal min, decimal max)
        {
            if (val < min) return min;
            if (val > max) return max;
            return val;
        }

        private void UpdateStatus(string text, Color color)
        {
            _lblStatus.Text = "状态：" + text;
            if (color.R > 200 && color.G < 100) _statusTone = "danger";
            else if (color.R > 160 && color.G >= 70 && color.B < 60) _statusTone = "warn";
            else if (color.G > 130 && color.R < 50 && color.B < 110) _statusTone = "success";
            else if (color.B > 180) _statusTone = "accent";
            else _statusTone = "neutral";
            RefreshStatusColor();
        }

        private void AppendLog(string line)
        {
            string ts = DateTime.Now.ToString("HH:mm:ss");
            string formatted = string.Format("[{0}] {1}{2}", ts, line, Environment.NewLine);
            SafeUi(delegate()
            {
                if (_txtLog == null) return;
                if (_txtLog.TextLength > 80000)
                {
                    _txtLog.Text = _txtLog.Text.Substring(_txtLog.TextLength - 40000);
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

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            _exiting = true;
            SaveSettingsFromUi();
            if (_isRunning || _serveRunning || _vpsRunning)
            {
                var res = MessageBox.Show(
                    "当前仍有下载、边下边播或 VPS 中转任务在运行，关闭将中断当前传输，未完成的队列任务会在下次启动时恢复。确定退出吗？",
                    "确认退出", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (res != DialogResult.Yes)
                {
                    e.Cancel = true;
                    _exiting = false;
                    return;
                }
                _stopRequested = true;
                _vpsStopRequested = true;
                KillDownloadProcess();
                StopServeProcess();
                KillVpsActiveProc();
            }
            foreach (string f in _tempFilesToClean)
            {
                try { if (File.Exists(f)) File.Delete(f); } catch { }
            }
        }

        // Shared DPI-aware Modern UI Helpers
        private CardPanel CreateCard(string title)
        {
            return CreateCard(title, "");
        }

        private CardPanel CreateCard(string title, string subtitle)
        {
            var c = new CardPanel(title, subtitle);
            c.Font = this.Font;
            return c;
        }

        private FlowLayoutPanel MakeFlowRow(bool wrap)
        {
            var f = new FlowLayoutPanel();
            f.Dock = DockStyle.Fill;
            f.AutoSize = true;
            f.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            f.WrapContents = wrap;
            f.FlowDirection = FlowDirection.LeftToRight;
            f.Margin = new Padding(0);
            f.BackColor = Color.Transparent;
            return f;
        }

        private ModernButton CreatePrimaryButton(string text, int minLogicalW, Color bg)
        {
            var b = new ModernButton();
            b.Text = text;
            b.Font = new Font(this.Font, FontStyle.Bold);
            b.Size = new Size(Dpi.MeasureButtonWidth(text, b.Font, minLogicalW), Dpi.MeasureButtonHeight(b.Font, 34));
            b.Margin = Dpi.Pad(2, 2, 4, 2);
            if (bg.G > bg.R + 40 && bg.G > bg.B) b.Kind = ModernButtonKind.Success;
            else if (bg.R > bg.G + 60) b.Kind = ModernButtonKind.Danger;
            else b.Kind = ModernButtonKind.Primary;
            return b;
        }

        private ModernButton CreateDangerButton(string text, int minLogicalW)
        {
            var b = new ModernButton();
            b.Kind = ModernButtonKind.Danger;
            b.Text = text;
            b.Font = new Font(this.Font, FontStyle.Bold);
            b.Size = new Size(Dpi.MeasureButtonWidth(text, b.Font, minLogicalW), Dpi.MeasureButtonHeight(b.Font, 34));
            b.Margin = Dpi.Pad(2, 2, 4, 2);
            return b;
        }

        private ModernButton CreateSecondaryButton(string text, int minLogicalW)
        {
            var b = new ModernButton();
            b.Kind = ModernButtonKind.Secondary;
            b.Text = text;
            b.Font = this.Font;
            b.Size = new Size(Dpi.MeasureButtonWidth(text, b.Font, minLogicalW), Dpi.MeasureButtonHeight(b.Font, 28));
            b.Margin = Dpi.Pad(2, 2, 4, 2);
            return b;
        }

        private Label MakeGridLabel(string text)
        {
            var l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Anchor = AnchorStyles.Left;
            l.Margin = Dpi.Pad(2, 6, 6, 4);
            return l;
        }

        private Label MakeInlineLabel(string text)
        {
            var l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Margin = Dpi.Pad(4, 7, 2, 2);
            return l;
        }

        private Label MakeStatLabel(string text, Color color, bool bold)
        {
            var l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.ForeColor = color;
            l.Font = new Font(this.Font, bold ? FontStyle.Bold : FontStyle.Regular);
            return l;
        }

        private CheckBox MakeCheck(string text, bool isChecked)
        {
            var c = new CheckBox();
            c.Text = text;
            c.AutoSize = true;
            c.Checked = isChecked;
            c.Margin = Dpi.Pad(2, 5, 10, 2);
            return c;
        }

        private NumericUpDown MakeNumeric(int min, int max, int val, int logicalW)
        {
            var n = new NumericUpDown();
            n.Minimum = min;
            n.Maximum = max;
            n.Value = val;
            n.Width = Dpi.S(logicalW);
            n.Margin = Dpi.Pad(2, 4, 10, 2);
            return n;
        }

        private NumericUpDown MakeDecimalNumeric(decimal min, decimal max, decimal val, int logicalW)
        {
            var n = new NumericUpDown();
            n.Minimum = min;
            n.Maximum = max;
            n.DecimalPlaces = 1;
            n.Increment = 10;
            n.Value = val;
            n.Width = Dpi.S(logicalW);
            n.Margin = Dpi.Pad(2, 4, 4, 2);
            return n;
        }
    }
}
