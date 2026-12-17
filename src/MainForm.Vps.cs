using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace TdlGui
{
    public partial class MainForm
    {
        // Tab 6: VPS Remote Relay controls
        private ComboBox _cmbVpsProfiles;
        private ModernButton _btnSaveVps;
        private ModernButton _btnDeleteVps;
        private TextBox _txtVpsName;
        private TextBox _txtVpsHost;
        private NumericUpDown _numVpsPort;
        private TextBox _txtVpsUser;
        private TextBox _txtVpsKey;
        private ModernButton _btnBrowseVpsKey;
        private TextBox _txtVpsRemoteDir;
        private NumericUpDown _numVpsPullThreads;
        private ComboBox _cmbVpsMode;
        private CheckBox _chkVpsCleanup;

        private ModernButton _btnVpsSetupKey;
        private ModernButton _btnVpsCheckEnv;
        private ModernButton _btnVpsInstallTdln;
        private ModernButton _btnVpsLoginQr;
        private ModernButton _btnVpsLoginCode;
        private Label _lblVpsEnv;

        private TextBox _txtVpsUrls;
        private ModernButton _btnVpsPaste;
        private ModernButton _btnVpsSyncUrls;
        private ModernButton _btnVpsClearUrls;
        private ModernButton _btnVpsStart;
        private ModernButton _btnVpsStreamPlay;
        private ModernButton _btnVpsStop;

        private Label _lblVpsStage;
        private ProgressListView _lvVpsTasks;

        private bool _suppressVpsSync = false;
        private volatile bool _vpsRunning = false;
        private volatile bool _vpsStopRequested = false;
        private Process _vpsActiveProc = null;
        private Process _vpsProducer = null;
        private RelayPump _vpsActivePump = null;
        private readonly object _vpsProcLock = new object();
        private readonly List<DownloadTaskRow> _vpsTaskRows = new List<DownloadTaskRow>();
        private readonly object _vpsRowsLock = new object();
        private volatile bool _vpsTasksDirty = false;
        private volatile bool _vpsTunnelForServe = false;

        private void BuildVpsTab(Panel page)
        {
            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(0);
            root.ColumnCount = 1;
            root.RowCount = 3;
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.S(168))); // VPS Config & Ops
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.S(136))); // URLs & Actions
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));         // Progress ListView
            page.Controls.Add(root);

            // 1. VPS Config & Ops Card
            var grpCfg = CreateCard("VPS 节点配置与一键运维", "仅存本机 tdl-desktop.ini · 全程走加密 SSH 隧道，免开防火墙端口");
            var cfgGrid = new TableLayoutPanel();
            cfgGrid.Dock = DockStyle.Fill;
            cfgGrid.ColumnCount = 1;
            cfgGrid.RowCount = 3;
            cfgGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.S(36)));
            cfgGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.S(36)));
            cfgGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.S(36)));

            // Row 0: Profile selector + Name/Host/Port/User
            var r0 = MakeFlowRow(true);
            r0.Controls.Add(MakeInlineLabel("节点:"));
            _cmbVpsProfiles = new ComboBox();
            _cmbVpsProfiles.Width = Dpi.S(160);
            _cmbVpsProfiles.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbVpsProfiles.Margin = Dpi.Pad(2, 4, 6, 2);
            _cmbVpsProfiles.SelectedIndexChanged += OnVpsProfileSelected;
            r0.Controls.Add(_cmbVpsProfiles);

            _btnSaveVps = CreateSecondaryButton("保存", 52);
            _btnSaveVps.Click += OnSaveVpsProfileClick;
            r0.Controls.Add(_btnSaveVps);

            _btnDeleteVps = CreateSecondaryButton("删", 38);
            _btnDeleteVps.Kind = ModernButtonKind.GhostDanger;
            _btnDeleteVps.Click += OnDeleteVpsProfileClick;
            r0.Controls.Add(_btnDeleteVps);

            r0.Controls.Add(MakeInlineLabel("备注:"));
            _txtVpsName = new TextBox();
            _txtVpsName.Width = Dpi.S(92);
            _txtVpsName.Margin = Dpi.Pad(2, 4, 6, 2);
            r0.Controls.Add(_txtVpsName);

            r0.Controls.Add(MakeInlineLabel("主机 IP:"));
            _txtVpsHost = new TextBox();
            _txtVpsHost.Width = Dpi.S(136);
            _txtVpsHost.Margin = Dpi.Pad(2, 4, 6, 2);
            r0.Controls.Add(_txtVpsHost);

            r0.Controls.Add(MakeInlineLabel("端口:"));
            _numVpsPort = MakeNumeric(1, 65535, 22, 58);
            _numVpsPort.Margin = Dpi.Pad(2, 4, 6, 2);
            r0.Controls.Add(_numVpsPort);

            r0.Controls.Add(MakeInlineLabel("用户:"));
            _txtVpsUser = new TextBox();
            _txtVpsUser.Width = Dpi.S(66);
            _txtVpsUser.Text = "root";
            _txtVpsUser.Margin = Dpi.Pad(2, 4, 2, 2);
            r0.Controls.Add(_txtVpsUser);
            cfgGrid.Controls.Add(r0, 0, 0);

            // Row 1: Key + RemoteDir + PullThreads + Mode + AutoCleanup
            var r1 = MakeFlowRow(true);
            r1.Controls.Add(MakeInlineLabel("私钥(可选):"));
            _txtVpsKey = new TextBox();
            _txtVpsKey.Width = Dpi.S(126);
            _txtVpsKey.Margin = Dpi.Pad(2, 4, 4, 2);
            r1.Controls.Add(_txtVpsKey);

            _btnBrowseVpsKey = CreateSecondaryButton("...", 34);
            _btnBrowseVpsKey.Click += OnBrowseVpsKeyClick;
            r1.Controls.Add(_btnBrowseVpsKey);

            r1.Controls.Add(MakeInlineLabel("远端目录:"));
            _txtVpsRemoteDir = new TextBox();
            _txtVpsRemoteDir.Width = Dpi.S(122);
            _txtVpsRemoteDir.Text = "/root/tdl_relay";
            _txtVpsRemoteDir.Margin = Dpi.Pad(2, 4, 6, 2);
            r1.Controls.Add(_txtVpsRemoteDir);

            r1.Controls.Add(MakeInlineLabel("回传线程:"));
            _numVpsPullThreads = MakeNumeric(1, 32, 8, 50);
            _numVpsPullThreads.Margin = Dpi.Pad(2, 4, 6, 2);
            r1.Controls.Add(_numVpsPullThreads);

            r1.Controls.Add(MakeInlineLabel("模式:"));
            _cmbVpsMode = new ComboBox();
            _cmbVpsMode.Width = Dpi.S(156);
            _cmbVpsMode.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbVpsMode.Margin = Dpi.Pad(2, 4, 8, 2);
            _cmbVpsMode.Items.Add("流水线回传 (边下边传)");
            _cmbVpsMode.Items.Add("零落盘流式 (0占硬盘)");
            _cmbVpsMode.SelectedIndex = 0;
            r1.Controls.Add(_cmbVpsMode);

            _chkVpsCleanup = MakeCheck("下完删VPS临时文件", true);
            r1.Controls.Add(_chkVpsCleanup);
            cfgGrid.Controls.Add(r1, 0, 1);

            // Row 2: One-click ops + Env status
            var r2 = MakeFlowRow(true);
            _btnVpsSetupKey = CreateSecondaryButton("一键配免密公钥", 112);
            _btnVpsSetupKey.Click += OnVpsSetupKeyClick;
            r2.Controls.Add(_btnVpsSetupKey);

            _btnVpsCheckEnv = CreateSecondaryButton("检测 VPS 环境", 104);
            _btnVpsCheckEnv.Click += OnVpsCheckEnvClick;
            r2.Controls.Add(_btnVpsCheckEnv);

            _btnVpsInstallTdln = CreateSecondaryButton("安装/更新 tdln", 112);
            _btnVpsInstallTdln.Click += OnVpsInstallTdlnClick;
            r2.Controls.Add(_btnVpsInstallTdln);

            _btnVpsLoginQr = CreateSecondaryButton("远端扫码登录", 98);
            _btnVpsLoginQr.Click += delegate { LaunchVpsRemoteLogin("qr"); };
            r2.Controls.Add(_btnVpsLoginQr);

            _btnVpsLoginCode = CreateSecondaryButton("远端验证码登录", 108);
            _btnVpsLoginCode.Click += delegate { LaunchVpsRemoteLogin("code"); };
            r2.Controls.Add(_btnVpsLoginCode);

            _lblVpsEnv = MakeInlineLabel("填好主机 IP 后先点「一键配免密公钥」或「检测 VPS 环境」");
            _lblVpsEnv.Tag = "muted";
            r2.Controls.Add(_lblVpsEnv);
            cfgGrid.Controls.Add(r2, 0, 2);

            grpCfg.Body.Controls.Add(cfgGrid);
            root.Controls.Add(grpCfg, 0, 0);

            // 2. URLs + Actions Card
            var grpUrls = CreateCard("VPS 加速下载链接", "支持批量粘贴链接 · 远端拉取后自动多线程回传到「下载中心」保存目录");
            var urlLayout = new TableLayoutPanel();
            urlLayout.Dock = DockStyle.Fill;
            urlLayout.ColumnCount = 1;
            urlLayout.RowCount = 2;
            urlLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            urlLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _txtVpsUrls = new TextBox();
            _txtVpsUrls.Multiline = true;
            _txtVpsUrls.ScrollBars = ScrollBars.Vertical;
            _txtVpsUrls.Dock = DockStyle.Fill;
            _txtVpsUrls.Font = new Font("Consolas", 9.25f);
            _txtVpsUrls.BorderStyle = BorderStyle.FixedSingle;
            urlLayout.Controls.Add(_txtVpsUrls, 0, 0);

            var actBar = MakeFlowRow(true);
            actBar.Padding = Dpi.Pad(0, 6, 0, 0);

            _btnVpsStart = CreatePrimaryButton("开始 VPS 极速下载", 142, Color.FromArgb(14, 165, 233));
            _btnVpsStart.Height = Dpi.MeasureButtonHeight(this.Font, 30);
            _btnVpsStart.Click += delegate { StartVpsRelay(false); };

            _btnVpsStreamPlay = CreatePrimaryButton("VPS 零落盘边下边播", 146, Color.FromArgb(16, 185, 129));
            _btnVpsStreamPlay.Height = _btnVpsStart.Height;
            _btnVpsStreamPlay.Margin = Dpi.Pad(6, 2, 4, 2);
            _btnVpsStreamPlay.Click += delegate { StartVpsRelay(true); };

            _btnVpsStop = CreateDangerButton("停止中转", 86);
            _btnVpsStop.Height = _btnVpsStart.Height;
            _btnVpsStop.Enabled = false;
            _btnVpsStop.Margin = Dpi.Pad(6, 2, 10, 2);
            _btnVpsStop.Click += OnVpsStopClick;

            _btnVpsPaste = CreateSecondaryButton("粘贴剪贴板", 88);
            _btnVpsPaste.Height = _btnVpsStart.Height;
            _btnVpsPaste.Click += OnVpsPasteClick;

            _btnVpsSyncUrls = CreateSecondaryButton("从下载中心导入", 112);
            _btnVpsSyncUrls.Height = _btnVpsStart.Height;
            _btnVpsSyncUrls.Click += delegate
            {
                if (!string.IsNullOrEmpty(_txtUrls.Text.Trim()))
                    _txtVpsUrls.Text = _txtUrls.Text;
            };

            _btnVpsClearUrls = CreateSecondaryButton("清空", 56);
            _btnVpsClearUrls.Height = _btnVpsStart.Height;
            _btnVpsClearUrls.Click += delegate { _txtVpsUrls.Clear(); };

            actBar.Controls.Add(_btnVpsStart);
            actBar.Controls.Add(_btnVpsStreamPlay);
            actBar.Controls.Add(_btnVpsStop);
            actBar.Controls.Add(_btnVpsPaste);
            actBar.Controls.Add(_btnVpsSyncUrls);
            actBar.Controls.Add(_btnVpsClearUrls);
            urlLayout.Controls.Add(actBar, 0, 1);

            grpUrls.Body.Controls.Add(urlLayout);
            root.Controls.Add(grpUrls, 0, 1);

            // 3. Real-time VPS Relay Progress Card
            var grpProg = CreateCard("VPS 中转实时进度", "流水线模式: Telegram → VPS 下载完即刻并行 Range 回传并校验清理");
            var progLayout = new TableLayoutPanel();
            progLayout.Dock = DockStyle.Fill;
            progLayout.ColumnCount = 1;
            progLayout.RowCount = 2;
            progLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            progLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            _lblVpsStage = MakeStatLabel("状态：就绪（512MB~768MB 小内存 VPS 已默认优化为低内存并发 -t 8 --pool 16）", UiTheme.Current.TextMuted, true);
            _lblVpsStage.Tag = "muted";
            _lblVpsStage.Margin = Dpi.Pad(0, 0, 0, 6);
            progLayout.Controls.Add(_lblVpsStage, 0, 0);

            _lvVpsTasks = new ProgressListView();
            _lvVpsTasks.Dock = DockStyle.Fill;
            _lvVpsTasks.Columns.Add("文件 / 任务", Dpi.S(280));
            _lvVpsTasks.Columns.Add("阶段 / 状态", Dpi.S(105));
            _lvVpsTasks.Columns.Add("进度", Dpi.S(180));
            _lvVpsTasks.Columns.Add("已传输 / 总大小", Dpi.S(165));
            _lvVpsTasks.Columns.Add("并发说明", Dpi.S(115));
            _lvVpsTasks.Columns.Add("实时速度", Dpi.S(110));
            _lvVpsTasks.Columns.Add("备注", Dpi.S(120));
            _lvVpsTasks.DoubleClick += OnVpsTaskDoubleClick;
            progLayout.Controls.Add(_lvVpsTasks, 0, 1);

            grpProg.Body.Controls.Add(progLayout);
            root.Controls.Add(grpProg, 0, 2);
        }

        private void ApplyVpsSettingsToUi()
        {
            if (_cmbVpsProfiles == null) return;
            _suppressVpsSync = true;
            try
            {
                _cmbVpsProfiles.Items.Clear();
                foreach (var p in _settings.VpsProfiles)
                {
                    _cmbVpsProfiles.Items.Add(p);
                }
                VpsProfile active = null;
                if (_settings.VpsProfiles.Count > 0)
                {
                    foreach (var p in _settings.VpsProfiles)
                    {
                        if (string.Equals(p.Name, _settings.ActiveVpsName, StringComparison.OrdinalIgnoreCase))
                        {
                            active = p;
                            break;
                        }
                    }
                    if (active == null) active = _settings.VpsProfiles[0];
                    _cmbVpsProfiles.SelectedItem = active;
                    FillVpsFields(active);
                }
                else
                {
                    FillVpsFields(new VpsProfile());
                }
            }
            finally
            {
                _suppressVpsSync = false;
            }
        }

        private void FillVpsFields(VpsProfile p)
        {
            if (p == null) return;
            _txtVpsName.Text = p.Name ?? "默认 VPS";
            _txtVpsHost.Text = p.Host ?? "";
            _numVpsPort.Value = ClampDec(p.Port, _numVpsPort.Minimum, _numVpsPort.Maximum);
            _txtVpsUser.Text = string.IsNullOrEmpty(p.User) ? "root" : p.User;
            _txtVpsKey.Text = p.KeyPath ?? "";
            _txtVpsRemoteDir.Text = string.IsNullOrEmpty(p.RemoteDir) ? "/root/tdl_relay" : p.RemoteDir;
            _numVpsPullThreads.Value = ClampDec(p.PullThreads, _numVpsPullThreads.Minimum, _numVpsPullThreads.Maximum);
            _cmbVpsMode.SelectedIndex = string.Equals(p.RelayMode, "stream", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            _chkVpsCleanup.Checked = p.AutoCleanup;
        }

        private VpsProfile ReadCurrentVpsProfileFromUi()
        {
            var p = new VpsProfile();
            p.Name = string.IsNullOrEmpty(_txtVpsName.Text.Trim()) ? (_txtVpsHost.Text.Trim().Length > 0 ? _txtVpsHost.Text.Trim() : "默认 VPS") : _txtVpsName.Text.Trim();
            p.Host = _txtVpsHost.Text.Trim();
            p.Port = (int)_numVpsPort.Value;
            p.User = string.IsNullOrEmpty(_txtVpsUser.Text.Trim()) ? "root" : _txtVpsUser.Text.Trim();
            p.KeyPath = _txtVpsKey.Text.Trim();
            p.RemoteDir = string.IsNullOrEmpty(_txtVpsRemoteDir.Text.Trim()) ? "/root/tdl_relay" : _txtVpsRemoteDir.Text.Trim();
            p.PullThreads = (int)_numVpsPullThreads.Value;
            p.RelayMode = _cmbVpsMode.SelectedIndex == 1 ? "stream" : "staged";
            p.AutoCleanup = _chkVpsCleanup.Checked;
            return p;
        }

        private void OnVpsProfileSelected(object sender, EventArgs e)
        {
            if (_suppressVpsSync) return;
            var p = _cmbVpsProfiles.SelectedItem as VpsProfile;
            if (p != null)
            {
                FillVpsFields(p);
                _settings.ActiveVpsName = p.Name;
                ConfigStore.Save(_configPath, _settings);
            }
        }

        private void OnSaveVpsProfileClick(object sender, EventArgs e)
        {
            var p = ReadCurrentVpsProfileFromUi();
            if (string.IsNullOrEmpty(p.Host))
            {
                MessageBox.Show("请先填写 VPS 主机 IP 或域名。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            int existingIdx = -1;
            for (int i = 0; i < _settings.VpsProfiles.Count; i++)
            {
                if (string.Equals(_settings.VpsProfiles[i].Name, p.Name, StringComparison.OrdinalIgnoreCase))
                {
                    existingIdx = i;
                    break;
                }
            }
            if (existingIdx >= 0) _settings.VpsProfiles[existingIdx] = p;
            else _settings.VpsProfiles.Add(p);

            _settings.ActiveVpsName = p.Name;
            ConfigStore.Save(_configPath, _settings);
            ApplyVpsSettingsToUi();
            AppendLog("[VPS] 已保存节点配置：" + p.ToString());
        }

        private void OnDeleteVpsProfileClick(object sender, EventArgs e)
        {
            var p = _cmbVpsProfiles.SelectedItem as VpsProfile;
            if (p == null) return;
            _settings.VpsProfiles.Remove(p);
            _settings.ActiveVpsName = _settings.VpsProfiles.Count > 0 ? _settings.VpsProfiles[0].Name : "";
            ConfigStore.Save(_configPath, _settings);
            ApplyVpsSettingsToUi();
            AppendLog("[VPS] 已删除节点：" + p.Name);
        }

        private void OnBrowseVpsKeyClick(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "选择 SSH 私钥文件（如 id_ed25519 / id_rsa）";
                string sshDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
                if (Directory.Exists(sshDir)) dlg.InitialDirectory = sshDir;
                dlg.Filter = "所有文件 (*.*)|*.*";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _txtVpsKey.Text = dlg.FileName;
                }
            }
        }

        private void OnVpsSetupKeyClick(object sender, EventArgs e)
        {
            var p = ReadCurrentVpsProfileFromUi();
            if (string.IsNullOrEmpty(p.Host))
            {
                MessageBox.Show("请先填写 VPS 主机 IP。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string ssh = VpsRelayEngine.FindSshExe();
            if (string.IsNullOrEmpty(ssh))
            {
                MessageBox.Show("未找到 Windows 内置 ssh.exe。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            string sshDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
            string privPath = !string.IsNullOrEmpty(p.KeyPath) && File.Exists(p.KeyPath) ? p.KeyPath : Path.Combine(sshDir, "id_ed25519");
            string pubPath = privPath + ".pub";

            if (!File.Exists(pubPath))
            {
                try
                {
                    if (!Directory.Exists(sshDir)) Directory.CreateDirectory(sshDir);
                    string kg = VpsRelayEngine.FindSshKeygenExe();
                    var res = EngineAdapter.RunCapture(kg, string.Format("-t ed25519 -N \"\" -f {0}", FormatUtil.QuoteArg(privPath)), sshDir, 15000);
                    if (res.ExitCode != 0 || !File.Exists(pubPath))
                    {
                        MessageBox.Show("生成 SSH 密钥失败：\n" + EngineAdapter.ExtractErrorText(res), "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                    _txtVpsKey.Text = privPath;
                }
                catch (Exception ex)
                {
                    MessageBox.Show("生成 SSH 密钥出错：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
            }

            string pubKey = File.ReadAllText(pubPath, Encoding.UTF8).Trim();
            string remoteCmd = "mkdir -p ~/.ssh && chmod 700 ~/.ssh && echo " + VpsRelayEngine.ShellQuote(pubKey) + " >> ~/.ssh/authorized_keys && chmod 600 ~/.ssh/authorized_keys && echo DONE_KEY_SETUP";
            string sshArgs = VpsRelayEngine.BuildSshArgs(p, false, 0, 0, remoteCmd);
            try
            {
                Process.Start("cmd.exe", string.Format("/k \"\"{0}\" {1}\"", ssh, sshArgs));
                AppendLog("[VPS] 已在终端启动 SSH 公钥写入，输入一次 VPS 密码看到 DONE_KEY_SETUP 即完成免密配置。");
            }
            catch (Exception ex)
            {
                MessageBox.Show("启动终端失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnVpsCheckEnvClick(object sender, EventArgs e)
        {
            var p = ReadCurrentVpsProfileFromUi();
            if (string.IsNullOrEmpty(p.Host))
            {
                MessageBox.Show("请先填写 VPS 主机 IP。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _btnVpsCheckEnv.Enabled = false;
            _btnVpsCheckEnv.Text = "检测中...";
            _lblVpsEnv.Tag = "keepcolor";
            _lblVpsEnv.Text = "正在通过 SSH 检测 VPS 环境...";
            _lblVpsEnv.ForeColor = UiTheme.Current.Accent;

            ThreadPool.QueueUserWorkItem(delegate
            {
                var rep = VpsRelayEngine.CheckRemoteEnv(p);
                SafeUi(delegate
                {
                    _btnVpsCheckEnv.Enabled = !_vpsRunning;
                    _btnVpsCheckEnv.Text = "检测 VPS 环境";
                    if (!rep.Connected)
                    {
                        _lblVpsEnv.Text = "连接失败：" + rep.Error;
                        _lblVpsEnv.ForeColor = UiTheme.Current.Danger;
                        AppendLog("[VPS 检测失败] " + rep.Error);
                        return;
                    }
                    string tdlnText = string.IsNullOrEmpty(rep.TdlnPath) ? "未安装 tdln" : ("tdln " + rep.TdlnVersion);
                    string pyText = rep.HasPython3 ? "py3✓" : "缺py3";
                    _lblVpsEnv.Text = string.Format("✓ {0} · 盘余 {1} · 内存 {2} · {3} · {4}",
                        rep.Arch, rep.DiskAvail, rep.MemAvail, tdlnText, pyText);
                    _lblVpsEnv.ForeColor = string.IsNullOrEmpty(rep.TdlnPath) ? UiTheme.Current.Warn : UiTheme.Current.Success;
                    AppendLog("[VPS 环境] " + _lblVpsEnv.Text);
                });
            });
        }

        private void OnVpsInstallTdlnClick(object sender, EventArgs e)
        {
            var p = ReadCurrentVpsProfileFromUi();
            if (string.IsNullOrEmpty(p.Host))
            {
                MessageBox.Show("请先填写 VPS 主机 IP。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string ssh = VpsRelayEngine.FindSshExe();
            if (string.IsNullOrEmpty(ssh))
            {
                MessageBox.Show("未找到 Windows 内置 ssh.exe。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            string cmd = "export PATH=$HOME/.local/bin:/usr/local/bin:$PATH; if command -v tdln >/dev/null 2>&1; then tdln update --yes && tdln version; else curl -fsSL https://raw.githubusercontent.com/beautifulrem/tdl-next/main/scripts/install.sh | sh && export PATH=$HOME/.local/bin:/usr/local/bin:$PATH && tdln version; fi";
            string sshArgs = VpsRelayEngine.BuildSshArgs(p, false, 0, 0, cmd);
            try
            {
                Process.Start("cmd.exe", string.Format("/k \"\"{0}\" {1}\"", ssh, sshArgs));
                AppendLog("[VPS] 已在终端启动远端 tdln 安装/更新（已装则执行 tdln update --yes，未装则自动安装）。");
            }
            catch (Exception ex)
            {
                MessageBox.Show("启动终端失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void LaunchVpsRemoteLogin(string method)
        {
            var p = ReadCurrentVpsProfileFromUi();
            if (string.IsNullOrEmpty(p.Host))
            {
                MessageBox.Show("请先填写 VPS 主机 IP。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string ssh = VpsRelayEngine.FindSshExe();
            if (string.IsNullOrEmpty(ssh))
            {
                MessageBox.Show("未找到 Windows 内置 ssh.exe。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            SaveSettingsFromUi();
            string nsArg = (!string.IsNullOrEmpty(_settings.Namespace) && _settings.Namespace != "default")
                ? (" -n " + VpsRelayEngine.ShellQuote(_settings.Namespace))
                : "";
            string remoteCmd = VpsRelayEngine.WrapRemotePathEnv("tdln" + nsArg + " login -T " + method);
            // -t allocates a PTY so QR code / interactive code prompt renders cleanly
            string sshArgs = "-t " + VpsRelayEngine.BuildSshArgs(p, false, 0, 0, remoteCmd);
            try
            {
                Process.Start("cmd.exe", string.Format("/k \"\"{0}\" {1}\"", ssh, sshArgs));
                AppendLog(string.Format("[VPS 登录] 已在终端启动远端 {0} 登录。", method));
            }
            catch (Exception ex)
            {
                MessageBox.Show("启动终端失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnVpsPasteClick(object sender, EventArgs e)
        {
            try
            {
                if (!Clipboard.ContainsText()) return;
                var incoming = FormatUtil.ExtractUrls(Clipboard.GetText());
                if (incoming.Count == 0)
                {
                    MessageBox.Show("剪贴板中未找到 Telegram 链接。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                string cur = _txtVpsUrls.Text.TrimEnd();
                if (cur.Length > 0) cur += Environment.NewLine;
                _txtVpsUrls.Text = cur + string.Join(Environment.NewLine, incoming.ToArray());
            }
            catch { }
        }

        private void StartVpsRelay(bool openInServePlayer)
        {
            if (_vpsRunning && openInServePlayer) return;
            var p = ReadCurrentVpsProfileFromUi();
            if (string.IsNullOrEmpty(p.Host))
            {
                MessageBox.Show("请先填写 VPS 主机 IP。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string ssh = VpsRelayEngine.FindSshExe();
            if (string.IsNullOrEmpty(ssh))
            {
                MessageBox.Show("未找到 Windows 内置 ssh.exe。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            var urls = FormatUtil.ExtractUrls(_txtVpsUrls.Text);
            if (urls.Count == 0)
            {
                MessageBox.Show("请先粘贴至少一条 Telegram 消息链接。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            SaveSettingsFromUi();
            if (openInServePlayer) StartVpsWorker(p, urls, true, _settings);
            else EnqueueDownload(urls, new List<string>(), false, false, p);
        }

        private void StartVpsWorker(VpsProfile p, List<string> urls, bool openInServePlayer, AppSettings options)
        {
            string ssh = VpsRelayEngine.FindSshExe();
            if (string.IsNullOrEmpty(ssh)) throw new FileNotFoundException("未找到 ssh.exe");
            string localDir = string.IsNullOrWhiteSpace(options.DownloadDir) ? @"F:\Downloads" : options.DownloadDir.Trim();
            if (!openInServePlayer) Directory.CreateDirectory(localDir);
            var owner = _activeVps;
            _vpsStopRequested = false;
            SetVpsRunningState(true);
            lock (_vpsRowsLock) { _vpsTaskRows.Clear(); }
            RefreshVpsTasksListUi();

            bool streamMode = openInServePlayer || string.Equals(p.RelayMode, "stream", StringComparison.OrdinalIgnoreCase);

            ThreadPool.QueueUserWorkItem(delegate
            {
                string failure = null;
                try
                {
                    if (streamMode)
                    {
                        RunVpsStreamPipeline(ssh, p, urls, localDir, openInServePlayer, options, owner);
                    }
                    else
                    {
                        RunVpsStagedPipeline(ssh, p, urls, localDir, options, owner);
                    }
                }
                catch (OperationCanceledException)
                {
                    failure = "已停止";
                    SetVpsStage("已手动停止 VPS 中转任务", UiTheme.Current.Warn);
                    AppendLog("[VPS] 任务已中止。");
                }
                catch (Exception ex)
                {
                    failure = ex.Message;
                    for (var cause = ex.InnerException; cause != null; cause = cause.InnerException) failure += " / " + cause.Message;
                    SetVpsStage("中转失败：" + ex.Message, UiTheme.Current.Danger);
                    AppendLog("[VPS 错误] " + ex.Message);
                }
                finally
                {
                    if (!_vpsTunnelForServe)
                    {
                        KillVpsActiveProc();
                        SafeUi(delegate {
                            SetVpsRunningState(false);
                            FinishQueue(owner, failure == null && !_vpsStopRequested, failure);
                        });
                    }
                }
            });
        }

        public sealed class RelayJob
        {
            public string Id;
            public List<HistoryRecord> Pending = new List<HistoryRecord>();
            public List<string> Published = new List<string>();
            public int ExitCode, Next;
        }

        // The journal is the authority. Workers only see records after a successful atomic save.
        internal sealed class RelayPump : IDisposable
        {
            readonly System.Collections.Concurrent.BlockingCollection<HistoryRecord> ready =
                new System.Collections.Concurrent.BlockingCollection<HistoryRecord>(4);
            readonly CancellationTokenSource cancel = new CancellationTokenSource();
            readonly RelayJob job;
            readonly HashSet<string> seen;
            readonly Action save;
            readonly Action abort;
            readonly Thread[] workers = new Thread[2];
            volatile Exception failure;
            public bool Failed { get { return failure != null; } }
            public bool IsCancelled { get { return cancel.IsCancellationRequested; } }

            public RelayPump(RelayJob journal, Action persist, Action stop, Action<HistoryRecord, Action, Func<bool>> pull)
            {
                job = journal;
                save = persist;
                abort = stop;
                seen = new HashSet<string>(job.Published, StringComparer.Ordinal);
                foreach (var rec in job.Pending) seen.Add(rec.Destination);
                for (int n = 0; n < workers.Length; ++n)
                {
                    workers[n] = new Thread(delegate()
                    {
                        foreach (var rec in ready.GetConsumingEnumerable())
                        {
                            if (Failed || cancel.IsCancellationRequested) continue;
                            try
                            {
                                pull(rec, delegate
                                {
                                    lock (job)
                                    {
                                        job.Pending.Remove(rec);
                                        if (!job.Published.Contains(rec.Destination)) job.Published.Add(rec.Destination);
                                        save();
                                    }
                                }, delegate { return Failed || cancel.IsCancellationRequested; });
                            }
                            catch (Exception ex)
                            {
                                lock (job) { if (!Failed) failure = ex; }
                                SignalStop();
                                abort();
                            }
                        }
                    }) { IsBackground = true };
                    workers[n].Start();
                }
            }

            public void SignalStop()
            {
                try { cancel.Cancel(); } catch { }
            }

            public void Restore()
            {
                HistoryRecord[] old;
                lock (job) old = job.Pending.ToArray();
                foreach (var rec in old)
                {
                    if (Failed || cancel.IsCancellationRequested) break;
                    ready.Add(rec, cancel.Token);
                }
            }

            public void Offer(HistoryRecord rec)
            {
                if (string.IsNullOrEmpty(rec.Destination)) throw new InvalidDataException("远端完成记录缺少路径");
                if (Failed || cancel.IsCancellationRequested) return;
                lock (job)
                {
                    if (!seen.Add(rec.Destination)) return;
                    job.Pending.Add(rec);
                    save();
                }
                ready.Add(rec, cancel.Token);
            }

            public void ParseItem(Dictionary<string, object> item)
            {
                if (item == null || !item.ContainsKey("destination") || !item.ContainsKey("task_id")) return;
                string dest = JsonUtil.GetString(item, "destination", "");
                if (string.IsNullOrEmpty(dest)) return;
                Offer(new HistoryRecord
                {
                    Destination = dest,
                    FileName = Path.GetFileName(dest),
                    TotalBytes = JsonUtil.GetLong(item, "total_bytes", 0)
                });
            }

            public void Dispose()
            {
                ready.CompleteAdding();
                foreach (Thread worker in workers) worker.Join();
                ready.Dispose();
                cancel.Dispose();
                if (Failed) throw failure;
            }
        }

        private void RunVpsStagedPipeline(string ssh, VpsProfile p, List<string> urls, string localDir, AppSettings options, QueueItem owner)
        {
            if (options == null) options = _settings;
            string ownerId = owner != null ? owner.Id : Guid.NewGuid().ToString("N");
            bool ownerRecover = owner != null && owner.Recover;
            string key = VpsRelayEngine.Key(JsonUtil.Serialize(new object[] { p.Host, p.Port, p.User, p.RemoteDir, localDir, options.Namespace, urls, options.Group, options.KeepOrigName, options.RewriteExt }));
            string cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TDL-Desktop", "relay");
            Directory.CreateDirectory(cache);
            string journal = Path.Combine(cache, Guid.ParseExact(ownerId, "N").ToString("N") + ".json");
            string legacy = Path.Combine(cache, key + ".json");
            var serializer = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 67108864 };
            bool migrate = !File.Exists(journal) && !ownerRecover && File.Exists(legacy);
            RelayJob job = migrate || File.Exists(journal)
                ? serializer.Deserialize<RelayJob>(File.ReadAllText(migrate ? legacy : journal))
                : new RelayJob { Id = ownerId };
            if (job.Pending == null) job.Pending = new List<HistoryRecord>();
            if (job.Published == null) job.Published = new List<string>();
            if (migrate && job.ExitCode == 0) job.Next = urls.Count;
            string remoteJobDir = p.RemoteDir.TrimEnd('/') + "/job_" + Guid.ParseExact(job.Id, "N").ToString("N");
            Action save = delegate { VpsRelayEngine.SaveAtomic(journal, serializer.Serialize(job)); };
            save();
            if (migrate) { try { File.Delete(legacy); } catch { } }
            if (job.Next >= urls.Count && job.Pending.Count == 0)
            {
                try { if (File.Exists(journal)) File.Delete(journal); } catch { }
                SetVpsStage("✓ VPS 流水线完成 · " + job.Published.Count + " 个文件", UiTheme.Current.Success);
                return;
            }

            // Start one-shot localhost Bearer+Range Python 3 server via SSH -L tunnel first for streaming pull
            int localPort = VpsRelayEngine.AllocateFreeLocalPort();
            int remotePort = 22000 + (Math.Abs(Guid.NewGuid().GetHashCode()) % 20000);
            string token = VpsRelayEngine.GenerateToken(16);
            string pyCmd = VpsRelayEngine.BuildRemoteRangeServerCommand(remoteJobDir, remotePort, token);
            string tunnelArgs = VpsRelayEngine.BuildSshArgs(p, true, localPort, remotePort, pyCmd);

            SetVpsStage("正在建立 SSH 隧道，准备边下边传并行回传…", UiTheme.Current.Accent);
            AppendLog(string.Format("[VPS 流水线] 启动 SSH 隧道 127.0.0.1:{0} -> VPS:127.0.0.1:{1} ({2})", localPort, remotePort, remoteJobDir));

            int ready = 0;
            string tunnelErr = "";
            var psi = new ProcessStartInfo();
            psi.FileName = ssh;
            psi.Arguments = tunnelArgs;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;

            var tunnelProc = new Process();
            tunnelProc.StartInfo = psi;
            tunnelProc.OutputDataReceived += delegate(object s, DataReceivedEventArgs ev)
            {
                if (!string.IsNullOrEmpty(ev.Data) && ev.Data.Contains("READY"))
                {
                    Interlocked.Exchange(ref ready, 1);
                }
            };
            tunnelProc.ErrorDataReceived += delegate(object s, DataReceivedEventArgs ev)
            {
                if (!string.IsNullOrEmpty(ev.Data)) tunnelErr += ev.Data + " ";
            };

            lock (_vpsProcLock)
            {
                if (_vpsStopRequested) throw new OperationCanceledException();
                tunnelProc.Start();
                _vpsActiveProc = tunnelProc;
            }
            tunnelProc.BeginOutputReadLine();
            tunnelProc.BeginErrorReadLine();
            var watch = Stopwatch.StartNew();
            while (Interlocked.CompareExchange(ref ready, 0, 0) == 0)
            {
                if (_vpsStopRequested) throw new OperationCanceledException();
                if (tunnelProc.HasExited || watch.ElapsedMilliseconds >= 15000)
                {
                    KillVpsActiveProc();
                    throw new IOException("远端 HTTP Range 回传服务未就绪（请确认 VPS 已安装 python3）：" + tunnelErr);
                }
                Thread.Sleep(100);
            }

            Action<HistoryRecord, Action, Func<bool>> pull = delegate(HistoryRecord rec, Action published, Func<bool> pumpCancelled)
            {
                if (_vpsStopRequested || pumpCancelled()) throw new OperationCanceledException();
                var row = new DownloadTaskRow();
                row.TaskId = "pull:" + rec.Destination;
                string rawName = string.IsNullOrEmpty(rec.FileName) ? rec.Destination : rec.FileName;
                row.DisplayName = FormatUtil.SanitizeWindowsFileName(rawName);
                row.Destination = Path.Combine(localDir, row.DisplayName);
                row.TotalBytes = rec.TotalBytes;
                row.State = "running";
                row.TargetWorkers = p.PullThreads;
                row.ActiveWorkers = p.PullThreads;
                row.FallbackEtaText = "回传中";
                lock (_vpsRowsLock) _vpsTaskRows.Add(row);

                string reqPath = rec.Destination;
                if (reqPath.StartsWith(remoteJobDir + "/", StringComparison.Ordinal))
                {
                    reqPath = reqPath.Substring(remoteJobDir.Length + 1);
                }

                string url = string.Format("http://127.0.0.1:{0}/file?f={1}", localPort, Uri.EscapeDataString(reqPath));
                SetVpsStage("流水线回传中 · " + row.DisplayName, UiTheme.Current.Accent);
                _vpsTasksDirty = true;

                var sw = Stopwatch.StartNew();
                string digest = null;
                row.Destination = VpsRelayEngine.DownloadHttpRangeParallel(
                    url,
                    token,
                    row.Destination,
                    rec.TotalBytes,
                    p.PullThreads,
                    delegate { return _vpsStopRequested || pumpCancelled(); },
                    delegate(long done, long total, double bps)
                    {
                        row.BytesDone = done;
                        if (total > 0) row.TotalBytes = total;
                        row.BytesPerSec = bps;
                        row.EtaSeconds = (bps > 0 && row.TotalBytes > done) ? ((row.TotalBytes - done) / bps) : 0;
                        _vpsTasksDirty = true;
                    }, delegate(string hash) { digest = hash; });
                published();
                sw.Stop();
                row.DisplayName = Path.GetFileName(row.Destination);
                AppendLog("[SHA-256 一致] " + row.DisplayName + " " + digest);
                row.State = "completed";
                row.BytesDone = row.TotalBytes > 0 ? row.TotalBytes : new FileInfo(row.Destination).Length;
                row.FallbackEtaText = "回传完成";

                if (p.AutoCleanup && !_vpsStopRequested)
                {
                    try
                    {
                        VpsRelayEngine.DeleteVerified(url, token, digest);
                        row.FallbackEtaText = "已清VPS";
                        AppendLog("[VPS 清理] 校验一致，已删除 VPS 临时文件：" + rec.Destination);
                    }
                    catch (Exception ex)
                    {
                        AppendLog("[VPS 清理警告] " + ex.Message);
                    }
                }

                var hist = new HistoryRecord();
                hist.Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                hist.Status = "completed";
                hist.FileName = row.DisplayName;
                hist.Destination = row.Destination;
                hist.TotalBytes = row.BytesDone;
                hist.ElapsedSeconds = sw.Elapsed.TotalSeconds;
                hist.Engine = "vps:" + p.Name;
                SafeUi(delegate
                {
                    _history.Insert(0, hist);
                    HistoryStore.Save(_historyPath, _history);
                    RefreshHistoryListUi();
                });
                _vpsTasksDirty = true;
            };

            // Drain previous files before restarting the producer, so it cannot overwrite a file in flight.
            if (job.Pending.Count > 0)
            {
                AppendLog(string.Format("[VPS 恢复] 检测到 {0} 个未回传文件，先完成回传再继续下载。", job.Pending.Count));
                using (var previous = new RelayPump(job, save, KillVpsActiveProc, pull))
                {
                    lock (_vpsProcLock) { _vpsActivePump = previous; }
                    try { previous.Restore(); }
                    finally { lock (_vpsProcLock) { if (_vpsActivePump == previous) _vpsActivePump = null; } }
                }
            }

            using (var pump = new RelayPump(job, save, KillVpsActiveProc, pull))
            {
                lock (_vpsProcLock) { _vpsActivePump = pump; }
                try
                {
                    while (job.Next < urls.Count)
                    {
                        if (_vpsStopRequested || pump.Failed) throw new OperationCanceledException();
                        // Admit at most one window ahead of the returns, bounding VPS disk usage.
                        while (true)
                        {
                            if (_vpsStopRequested || pump.Failed) throw new OperationCanceledException();
                            lock (job) { if (job.Pending.Count < 4) break; }
                            Thread.Sleep(100);
                        }
                        int start = job.Next;
                        var batch = urls.GetRange(start, Math.Min(4, urls.Count - start));
                        string folder = remoteJobDir + "/batch_" + start;
                        string cmd = VpsRelayEngine.BuildRemoteTdlnDownloadCommand(p, options, batch, folder);
                        var tracker = new ProgressTracker(EngineKind.Tdln);
                        string error = "";
                        bool summary = false;
                        SetVpsStage(string.Format("Telegram → VPS · 链接 {0}–{1}/{2}，下完即刻回传", start + 1, start + batch.Count, urls.Count), UiTheme.Current.Accent);
                        AppendLog(string.Format("[VPS 流水线] 拉取链接 {0}–{1}/{2} -> {3}", start + 1, start + batch.Count, urls.Count, folder));
                        int exit = RunStreamingSshProcess(ssh, VpsRelayEngine.BuildSshArgs(p, true, 0, 0, cmd), delegate(string line, bool isErr)
                        {
                            bool dirty;
                            string msg = tracker.ProcessLine(line, isErr, out dirty);
                            if (!string.IsNullOrEmpty(msg))
                            {
                                AppendLog("[VPS] " + msg);
                                if (isErr) { error += " " + msg; if (error.Length > 4096) error = error.Substring(error.Length - 4096); }
                            }
                            if (!isErr)
                            {
                                var obj = JsonUtil.ParseObject(FormatUtil.AnsiRegex.Replace(line, "").Trim());
                                if (obj != null && obj.ContainsKey("completed"))
                                {
                                    summary = true;
                                    foreach (var rec in tracker.Summary.CompletedRecords) pump.Offer(rec);
                                }
                                else pump.ParseItem(obj);
                            }
                            if (dirty)
                            {
                                lock (_vpsRowsLock)
                                    foreach (var task in tracker.Tasks.Values)
                                        if (!_vpsTaskRows.Contains(task)) _vpsTaskRows.Add(task);
                                _vpsTasksDirty = true;
                            }
                        });
                        if (_vpsStopRequested || pump.Failed) throw new OperationCanceledException();
                        if (exit != 0 || tracker.Summary.FailedRecords.Count > 0 || (!summary && tracker.Tasks.Count == 0))
                            throw new IOException("远端下载失败，退出码 " + exit + " " + string.Join(" ", tracker.Summary.FailedMessages.ToArray()) + error);
                        lock (job) { job.Next += batch.Count; save(); }
                    }
                }
                finally
                {
                    lock (_vpsProcLock) { if (_vpsActivePump == pump) _vpsActivePump = null; }
                }
            }

            KillVpsActiveProc();
            try { if (File.Exists(journal)) File.Delete(journal); } catch { }
            if (p.AutoCleanup)
            {
                for (int n = 0; n < urls.Count && !_vpsStopRequested; n += 4)
                    VpsRelayEngine.CleanupRemoteEmptyDir(p, remoteJobDir + "/batch_" + n);
                if (!_vpsStopRequested) VpsRelayEngine.CleanupRemoteEmptyDir(p, remoteJobDir);
            }
            SetVpsStage(string.Format("✓ VPS 流水线完成：已回传 {0} 个文件至 {1}", job.Published.Count, localDir), UiTheme.Current.Success);
            AppendLog(string.Format("[VPS 完成] 流水线回传完成，共 {0} 个文件到 {1}", job.Published.Count, localDir));
        }

        private void RunVpsStreamPipeline(string ssh, VpsProfile p, List<string> urls, string localDir, bool openInServePlayer, AppSettings options, QueueItem owner)
        {
            if (options == null) options = _settings;
            int localPort = VpsRelayEngine.AllocateFreeLocalPort();
            int remotePort = 22000 + (Math.Abs(Guid.NewGuid().GetHashCode()) % 20000);
            string remoteCmd = VpsRelayEngine.BuildRemoteTdlnServeCommand(p, options, urls, remotePort);
            string tunnelArgs = VpsRelayEngine.BuildSshArgs(p, true, localPort, remotePort, remoteCmd);

            SetVpsStage("零落盘模式：正在 VPS 启动 --serve 并建立 SSH 隧道...", UiTheme.Current.Accent);
            AppendLog(string.Format("[VPS 流式] {0}@{1} 映射 127.0.0.1:{2} -> VPS:{3}", p.User, p.Host, localPort, remotePort));

            var readyEvent = new ManualResetEvent(false);
            string token = "";
            string errText = "";

            var psi = new ProcessStartInfo();
            psi.FileName = ssh;
            psi.Arguments = tunnelArgs;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;

            var proc = new Process();
            proc.StartInfo = psi;
            proc.OutputDataReceived += delegate(object s, DataReceivedEventArgs ev)
            {
                if (string.IsNullOrEmpty(ev.Data)) return;
                string line = FormatUtil.AnsiRegex.Replace(ev.Data, "").Trim();
                if (line.StartsWith("{") && line.EndsWith("}"))
                {
                    var obj = JsonUtil.ParseObject(line);
                    if (obj != null && obj.ContainsKey("token"))
                    {
                        token = JsonUtil.GetString(obj, "token", "");
                        try { readyEvent.Set(); } catch (ObjectDisposedException) { }
                    }
                }
            };
            proc.ErrorDataReceived += delegate(object s, DataReceivedEventArgs ev)
            {
                if (!string.IsNullOrEmpty(ev.Data)) errText += ev.Data + " ";
            };

            lock (_vpsProcLock)
            {
                if (_vpsStopRequested) throw new OperationCanceledException();
                proc.Start();
                _vpsActiveProc = proc;
            }
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            if (!readyEvent.WaitOne(25000))
            {
                readyEvent.Close();
                KillVpsActiveProc();
                throw new Exception("远端 tdln --serve 启动超时：" + errText);
            }
            readyEvent.Close();

            string localBase = "http://127.0.0.1:" + localPort;
            var items = EngineAdapter.FetchServeIndex(localBase, token);
            if (items.Count == 0)
            {
                KillVpsActiveProc();
                throw new Exception("远端 --serve 未解析到任何可下载/播放媒体。");
            }

            if (_vpsStopRequested) throw new OperationCanceledException();
            if (openInServePlayer)
            {
                // Hand off live tunneled stream list directly to Serve tab for zero-disk playback
                _serveBaseUrl = localBase;
                _serveToken = token;
                _vpsTunnelForServe = true;
                SafeUi(delegate
                {
                    _btnServeStart.Enabled = false;
                    _btnServeStop.Enabled = true;
                    _txtServeToken.Text = token;
                    _lblServeStatus.Text = string.Format("状态：VPS 隧道串流中 {0}（{1} 个媒体 · 0 占 VPS 硬盘）", localBase, items.Count);
                    _lblServeStatus.ForeColor = UiTheme.Current.Success;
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
                    SetVpsStage(string.Format("✓ VPS 零落盘串流已就绪（{0} 个媒体，点「停止服务」或「停止中转」关闭隧道）", items.Count), UiTheme.Current.Success);
                    ActivePageIndex = 2;
                });
                return;
            }

            // Stream-pull directly to local disk (zero VPS disk usage)
            var pullRows = new List<DownloadTaskRow>();
            foreach (var it in items)
            {
                var row = new DownloadTaskRow();
                row.TaskId = it.Route;
                string rawName = string.IsNullOrEmpty(it.FileName) ? ("media_" + Math.Abs(it.Route.GetHashCode())) : it.FileName;
                row.DisplayName = FormatUtil.SanitizeWindowsFileName(rawName);
                row.Destination = Path.Combine(localDir, row.DisplayName);
                row.TotalBytes = it.TotalBytes;
                row.State = "queued";
                row.TargetWorkers = p.PullThreads;
                row.ActiveWorkers = p.PullThreads;
                pullRows.Add(row);
            }
            lock (_vpsRowsLock)
            {
                _vpsTaskRows.Clear();
                _vpsTaskRows.AddRange(pullRows);
            }
            _vpsTasksDirty = true;

            for (int i = 0; i < items.Count; i++)
            {
                if (_vpsStopRequested) throw new OperationCanceledException();
                var it = items[i];
                var row = pullRows[i];
                string id = VpsRelayEngine.Key(JsonUtil.Serialize(new object[] { it.Route, it.FileName, it.TotalBytes })) + "|";
                string saved = owner != null ? owner.StreamDone.Find(entry => entry.StartsWith(id, StringComparison.Ordinal)) : null;
                if (saved != null && File.Exists(saved.Substring(id.Length)) &&
                    (it.TotalBytes <= 0 || new FileInfo(saved.Substring(id.Length)).Length == it.TotalBytes))
                {
                    row.Destination = saved.Substring(id.Length);
                    row.DisplayName = Path.GetFileName(row.Destination);
                    row.State = "completed";
                    row.BytesDone = new FileInfo(row.Destination).Length;
                    _vpsTasksDirty = true;
                    continue;
                }
                row.State = "running";
                SetVpsStage(string.Format("零落盘流式拉取 ({0}/{1})：{2}（0 占 VPS 硬盘）", i + 1, items.Count, row.DisplayName), UiTheme.Current.Accent);
                _vpsTasksDirty = true;

                var sw = Stopwatch.StartNew();
                row.Destination = VpsRelayEngine.DownloadHttpRangeParallel(
                    it.FullUrl,
                    token,
                    row.Destination,
                    it.TotalBytes,
                    p.PullThreads,
                    delegate { return _vpsStopRequested; },
                    delegate(long done, long total, double bps)
                    {
                        row.BytesDone = done;
                        if (total > 0) row.TotalBytes = total;
                        row.BytesPerSec = bps;
                        row.EtaSeconds = (bps > 0 && row.TotalBytes > done) ? ((row.TotalBytes - done) / bps) : 0;
                        _vpsTasksDirty = true;
                    });
                sw.Stop();
                row.DisplayName = Path.GetFileName(row.Destination);
                row.State = "completed";
                row.BytesDone = row.TotalBytes > 0 ? row.TotalBytes : new FileInfo(row.Destination).Length;
                row.FallbackEtaText = "零落盘";
                if (owner != null && !_exiting && IsHandleCreated && !IsDisposed)
                {
                    try
                    {
                        Invoke((Action)delegate
                        {
                            owner.StreamDone.RemoveAll(entry => entry.StartsWith(id, StringComparison.Ordinal));
                            owner.StreamDone.Add(id + row.Destination);
                            if (_queue != null && !_queueBlocked) _queue.Save();
                        });
                    }
                    catch (ObjectDisposedException) { }
                    catch (InvalidOperationException) { }
                }

                var hist = new HistoryRecord();
                hist.Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                hist.Status = "completed";
                hist.FileName = row.DisplayName;
                hist.Destination = row.Destination;
                hist.TotalBytes = row.BytesDone;
                hist.ElapsedSeconds = sw.Elapsed.TotalSeconds;
                hist.Engine = "vps-stream:" + p.Name;
                SafeUi(delegate
                {
                    _history.Insert(0, hist);
                    HistoryStore.Save(_historyPath, _history);
                    RefreshHistoryListUi();
                });
                SafeUi(RefreshVpsTasksListUi);
            }

            SetVpsStage(string.Format("✓ VPS 零落盘直拉完成：共 {0} 个文件保存至 {1}", items.Count, localDir), UiTheme.Current.Success);
        }

        private int RunStreamingSshProcess(string sshExe, string args, Action<string, bool> onLine)
        {
            var psi = new ProcessStartInfo();
            psi.FileName = sshExe;
            psi.Arguments = args;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;

            using (var proc = new Process())
            {
                proc.StartInfo = psi;
                Exception failure = null;
                var gate = new object();
                Action<string, bool> receive = delegate(string line, bool err)
                {
                    if (string.IsNullOrEmpty(line)) return;
                    lock (gate)
                    {
                        if (failure != null) return;
                        try { onLine(line, err); }
                        catch (Exception ex) { failure = ex; try { proc.Kill(); } catch { } }
                    }
                };
                proc.OutputDataReceived += delegate(object s, DataReceivedEventArgs ev) { receive(ev.Data, false); };
                proc.ErrorDataReceived += delegate(object s, DataReceivedEventArgs ev) { receive(ev.Data, true); };
                lock (_vpsProcLock)
                {
                    if (_vpsStopRequested || _vpsActiveProc == null) throw new OperationCanceledException();
                    proc.Start();
                    _vpsProducer = proc;
                }
                try
                {
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();
                    proc.WaitForExit();
                    if (failure != null) throw failure;
                }
                finally
                {
                    lock (_vpsProcLock) { if (_vpsProducer == proc) _vpsProducer = null; }
                    try { if (!proc.HasExited) proc.Kill(); } catch { }
                }
                return proc.ExitCode;
            }
        }

        private void OnVpsStopClick(object sender, EventArgs e)
        {
            if (_activeVps != null) { PauseActive(_activeVps); return; }
            _vpsStopRequested = true;
            bool wasServeTunnel = _vpsTunnelForServe;
            _vpsTunnelForServe = false;
            KillVpsActiveProc();
            if (wasServeTunnel) SetVpsRunningState(false);
            if (wasServeTunnel)
            {
                SafeUi(delegate
                {
                    _btnServeStart.Enabled = true;
                    _btnServeStop.Enabled = false;
                    _lblServeStatus.Text = "状态：VPS 串流隧道已停止";
                    _lblServeStatus.ForeColor = UiTheme.Current.TextMuted;
                });
            }
            SetVpsStage("已停止 VPS 中转与 SSH 隧道", UiTheme.Current.Warn);
        }

        private void KillVpsActiveProc()
        {
            lock (_vpsProcLock)
            {
                if (_vpsActivePump != null)
                {
                    _vpsActivePump.SignalStop();
                }
                if (_vpsProducer != null)
                {
                    try { if (!_vpsProducer.HasExited) _vpsProducer.Kill(); } catch { }
                    _vpsProducer = null;
                }
                if (_vpsActiveProc != null)
                {
                    try { if (!_vpsActiveProc.HasExited) _vpsActiveProc.Kill(); } catch { }
                    _vpsActiveProc = null;
                }
            }
        }

        private void SetVpsRunningState(bool running)
        {
            _vpsRunning = running;
            if (_btnVpsStart == null) return;
            _btnVpsStart.Text = running ? "加入 VPS 队列" : "开始 VPS 极速下载";
            _btnVpsStreamPlay.Enabled = !running;
            _btnVpsStop.Enabled = running;
            _btnVpsCheckEnv.Enabled = !running;
            _cmbVpsProfiles.Enabled = !running;
        }

        private void SetVpsStage(string text, Color color)
        {
            SafeUi(delegate
            {
                if (_lblVpsStage == null) return;
                _lblVpsStage.Tag = "keepcolor";
                _lblVpsStage.Text = text;
                _lblVpsStage.ForeColor = color;
            });
        }

        private void RefreshVpsTasksListUi()
        {
            if (_lvVpsTasks == null) return;
            List<DownloadTaskRow> snap;
            lock (_vpsRowsLock) { snap = new List<DownloadTaskRow>(_vpsTaskRows); }

            _lvVpsTasks.BeginUpdate();
            try
            {
                while (_lvVpsTasks.Items.Count > snap.Count)
                {
                    _lvVpsTasks.Items.RemoveAt(_lvVpsTasks.Items.Count - 1);
                }
                for (int i = 0; i < snap.Count; i++)
                {
                    var t = snap[i];
                    string stateText = FormatUtil.TranslateState(t.State);
                    string sizeText = t.TotalBytes > 0
                        ? (FormatUtil.FormatBytes(t.BytesDone) + " / " + FormatUtil.FormatBytes(t.TotalBytes))
                        : (t.BytesDone > 0 ? FormatUtil.FormatBytes(t.BytesDone) : "-");
                    string workerText = t.TargetWorkers > 0 ? (t.TargetWorkers + " 线程") : "-";
                    string speedText = t.BytesPerSec > 0 ? FormatUtil.FormatSpeed(t.BytesPerSec) : "-";
                    string noteText = !string.IsNullOrEmpty(t.FallbackEtaText)
                        ? t.FallbackEtaText
                        : (t.EtaSeconds >= 0 ? ("剩余 " + FormatUtil.FormatDuration(t.EtaSeconds)) : "-");

                    if (i < _lvVpsTasks.Items.Count)
                    {
                        var lvi = _lvVpsTasks.Items[i];
                        lvi.Tag = t;
                        lvi.Text = t.DisplayName;
                        lvi.SubItems[1].Text = stateText;
                        lvi.SubItems[2].Text = string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", t.GetPercent());
                        lvi.SubItems[3].Text = sizeText;
                        lvi.SubItems[4].Text = workerText;
                        lvi.SubItems[5].Text = speedText;
                        lvi.SubItems[6].Text = noteText;
                    }
                    else
                    {
                        var lvi = new ListViewItem(t.DisplayName);
                        lvi.Tag = t;
                        lvi.SubItems.Add(stateText);
                        lvi.SubItems.Add(string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", t.GetPercent()));
                        lvi.SubItems.Add(sizeText);
                        lvi.SubItems.Add(workerText);
                        lvi.SubItems.Add(speedText);
                        lvi.SubItems.Add(noteText);
                        _lvVpsTasks.Items.Add(lvi);
                    }
                }
            }
            finally
            {
                _lvVpsTasks.EndUpdate();
            }
        }

        private void OnVpsTaskDoubleClick(object sender, EventArgs e)
        {
            if (_lvVpsTasks.SelectedItems.Count == 0) return;
            var t = _lvVpsTasks.SelectedItems[0].Tag as DownloadTaskRow;
            if (t != null && !string.IsNullOrEmpty(t.Destination) && File.Exists(t.Destination))
            {
                try { Process.Start("explorer.exe", "/select," + FormatUtil.QuoteArg(t.Destination)); } catch { }
            }
        }
    }
}
