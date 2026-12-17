using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace TdlGui
{
    public partial class MainForm
    {
        // Tab 4: History controls
        private TextBox _txtHistoryFilter;
        private ListView _lvHistory;
        private Button _btnHistoryOpen;
        private Button _btnHistoryClear;

        // Tab 5: Accounts & Doctor controls
        private ListView _lvAccounts;
        private Button _btnRefreshAccounts;
        private Button _btnUseAccount;
        private Button _btnLoginQr;
        private Button _btnLoginCode;
        private Button _btnLoginDesktop;
        private Button _btnLogoutAccount;

        private TextBox _txtDoctorNtp;
        private Button _btnRunDoctor;
        private Label _lblDoctorHealth;
        private ListView _lvDoctorChecks;
        private TextBox _txtDoctorRawJson;

        private void BuildHistoryTab(Panel page)
        {
            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(0);
            root.ColumnCount = 1;
            root.RowCount = 2;
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.Controls.Add(root);

            var bar = MakeFlowRow(true);
            bar.Padding = Dpi.Pad(2, 2, 0, 6);

            bar.Controls.Add(MakeInlineLabel("搜索历史:"));
            _txtHistoryFilter = new TextBox();
            _txtHistoryFilter.Width = Dpi.S(240);
            _txtHistoryFilter.Margin = Dpi.Pad(2, 4, 12, 2);
            _txtHistoryFilter.TextChanged += delegate { RefreshHistoryListUi(); };
            bar.Controls.Add(_txtHistoryFilter);

            _btnHistoryOpen = CreateSecondaryButton("定位选中文件", 108);
            _btnHistoryOpen.Click += OnOpenHistoryFileClick;
            bar.Controls.Add(_btnHistoryOpen);

            var btnClear = CreateSecondaryButton("清空历史记录", 108);
            btnClear.Kind = ModernButtonKind.GhostDanger;
            btnClear.Margin = Dpi.Pad(8, 2, 0, 2);
            btnClear.Click += delegate
            {
                if (MessageBox.Show("确定要清空本地传输历史记录吗？", "确认", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    _history.Clear();
                    HistoryStore.Save(_historyPath, _history);
                    RefreshHistoryListUi();
                }
            };
            _btnHistoryClear = btnClear;
            bar.Controls.Add(_btnHistoryClear);
            root.Controls.Add(bar, 0, 0);

            var grp = CreateCard("传输历史", "最多保留最近 200 条记录 · 双击定位本地文件");
            _lvHistory = new ModernListView();
            _lvHistory.Dock = DockStyle.Fill;
            _lvHistory.Columns.Add("时间", Dpi.S(145));
            _lvHistory.Columns.Add("状态", Dpi.S(75));
            _lvHistory.Columns.Add("文件名 / 来源", Dpi.S(235));
            _lvHistory.Columns.Add("大小", Dpi.S(95));
            _lvHistory.Columns.Add("续传", Dpi.S(90));
            _lvHistory.Columns.Add("耗时", Dpi.S(78));
            _lvHistory.Columns.Add("引擎", Dpi.S(60));
            _lvHistory.Columns.Add("保存路径 / 错误详情", Dpi.S(270));
            _lvHistory.DoubleClick += OnOpenHistoryFileClick;
            grp.Body.Controls.Add(_lvHistory);
            root.Controls.Add(grp, 0, 1);
        }

        private void RefreshHistoryListUi()
        {
            if (_lvHistory == null) return;
            string q = (_txtHistoryFilter != null ? _txtHistoryFilter.Text : "").Trim().ToLowerInvariant();
            _lvHistory.BeginUpdate();
            _lvHistory.Items.Clear();
            foreach (var rec in _history)
            {
                if (q.Length > 0)
                {
                    bool match = (rec.FileName ?? "").ToLowerInvariant().Contains(q)
                        || (rec.Destination ?? "").ToLowerInvariant().Contains(q)
                        || (rec.Error ?? "").ToLowerInvariant().Contains(q);
                    if (!match) continue;
                }
                var lvi = new ListViewItem(rec.Timestamp ?? "");
                lvi.SubItems.Add(FormatUtil.TranslateState(rec.Status));
                lvi.SubItems.Add(rec.FileName ?? "");
                lvi.SubItems.Add(rec.TotalBytes > 0 ? FormatUtil.FormatBytes(rec.TotalBytes) : "-");
                lvi.SubItems.Add(rec.ResumedBytes > 0 ? FormatUtil.FormatBytes(rec.ResumedBytes) : "-");
                lvi.SubItems.Add(rec.ElapsedSeconds > 0 ? FormatUtil.FormatDuration(rec.ElapsedSeconds) : "-");
                lvi.SubItems.Add(rec.Engine ?? "");
                lvi.SubItems.Add(!string.IsNullOrEmpty(rec.Error) ? rec.Error : (rec.Destination ?? ""));
                lvi.Tag = rec;
                if (rec.Status == "failed") lvi.ForeColor = UiTheme.Current.Danger;
                else if (rec.Status == "completed") lvi.ForeColor = UiTheme.Current.Success;
                _lvHistory.Items.Add(lvi);
            }
            _lvHistory.EndUpdate();
        }

        private void OnOpenHistoryFileClick(object sender, EventArgs e)
        {
            if (_lvHistory.SelectedItems.Count == 0) return;
            var rec = _lvHistory.SelectedItems[0].Tag as HistoryRecord;
            if (rec == null) return;
            if (!string.IsNullOrEmpty(rec.Destination) && File.Exists(rec.Destination))
            {
                try { Process.Start("explorer.exe", "/select," + FormatUtil.QuoteArg(rec.Destination)); } catch { }
            }
            else if (!string.IsNullOrEmpty(rec.Destination) && Directory.Exists(Path.GetDirectoryName(rec.Destination)))
            {
                try { Process.Start("explorer.exe", Path.GetDirectoryName(rec.Destination)); } catch { }
            }
            else
            {
                MessageBox.Show("本地文件已不存在或未记录完整路径。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        // ==================== Tab 5: Accounts & Doctor ====================

        private void BuildAdminTab(Panel page)
        {
            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(0);
            root.ColumnCount = 1;
            root.RowCount = 2;
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 46));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 54));
            page.Controls.Add(root);

            // 1. Accounts Card
            var grpAcc = CreateCard("多账号命名空间管理", "Accounts · 双击快速切换当前命名空间");
            var accLayout = new TableLayoutPanel();
            accLayout.Dock = DockStyle.Fill;
            accLayout.ColumnCount = 1;
            accLayout.RowCount = 2;
            accLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            accLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var accBar = MakeFlowRow(true);
            accBar.Padding = Dpi.Pad(0, 2, 0, 6);

            _btnRefreshAccounts = CreatePrimaryButton("刷新账号列表", 112, Color.FromArgb(14, 165, 233));
            _btnRefreshAccounts.Height = Dpi.MeasureButtonHeight(this.Font, 30);
            _btnRefreshAccounts.Click += OnRefreshAccountsClick;

            _btnUseAccount = CreateSecondaryButton("设为当前命名空间", 128);
            _btnUseAccount.Height = _btnRefreshAccounts.Height;
            _btnUseAccount.Margin = Dpi.Pad(6, 2, 2, 2);
            _btnUseAccount.Click += OnUseSelectedAccountClick;

            _btnLoginQr = CreateSecondaryButton("扫码登录 (-T qr)", 122);
            _btnLoginQr.Height = _btnRefreshAccounts.Height;
            _btnLoginQr.Margin = Dpi.Pad(10, 2, 2, 2);
            _btnLoginQr.Click += delegate { LaunchTerminalLogin("qr", null, null, null); };

            _btnLoginCode = CreateSecondaryButton("验证码登录 (-T code)", 142);
            _btnLoginCode.Height = _btnRefreshAccounts.Height;
            _btnLoginCode.Margin = Dpi.Pad(4, 2, 2, 2);
            _btnLoginCode.Click += delegate { LaunchTerminalLogin("code", null, null, null); };

            _btnLoginDesktop = CreateSecondaryButton("导入 Desktop (tdata)", 142);
            _btnLoginDesktop.Height = _btnRefreshAccounts.Height;
            _btnLoginDesktop.Margin = Dpi.Pad(4, 2, 2, 2);
            _btnLoginDesktop.Click += OnDesktopImportClick;

            var btnLogout = CreateSecondaryButton("登出选中账号", 104);
            btnLogout.Kind = ModernButtonKind.GhostDanger;
            btnLogout.Height = _btnRefreshAccounts.Height;
            btnLogout.Margin = Dpi.Pad(10, 2, 0, 2);
            btnLogout.Click += OnLogoutSelectedAccountClick;
            _btnLogoutAccount = btnLogout;

            accBar.Controls.Add(_btnRefreshAccounts);
            accBar.Controls.Add(_btnUseAccount);
            accBar.Controls.Add(_btnLoginQr);
            accBar.Controls.Add(_btnLoginCode);
            accBar.Controls.Add(_btnLoginDesktop);
            accBar.Controls.Add(_btnLogoutAccount);
            accLayout.Controls.Add(accBar, 0, 0);

            _lvAccounts = new ModernListView();
            _lvAccounts.Dock = DockStyle.Fill;
            _lvAccounts.Columns.Add("命名空间 (-n)", Dpi.S(145));
            _lvAccounts.Columns.Add("账号信息", Dpi.S(270));
            _lvAccounts.Columns.Add("User ID", Dpi.S(135));
            _lvAccounts.Columns.Add("Home DC", Dpi.S(90));
            _lvAccounts.Columns.Add("客户端类型", Dpi.S(115));
            _lvAccounts.Columns.Add("状态", Dpi.S(105));
            _lvAccounts.DoubleClick += OnUseSelectedAccountClick;
            accLayout.Controls.Add(_lvAccounts, 0, 1);

            grpAcc.Body.Controls.Add(accLayout);
            root.Controls.Add(grpAcc, 0, 0);

            // 2. Doctor Card
            var grpDoc = CreateCard("环境与网络体检", "tdln doctor --json · 代理 / SQLite WAL / 密钥库 / DC 拓扑");
            var docLayout = new TableLayoutPanel();
            docLayout.Dock = DockStyle.Fill;
            docLayout.ColumnCount = 1;
            docLayout.RowCount = 2;
            docLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            docLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var docBar = MakeFlowRow(true);
            docBar.Padding = Dpi.Pad(0, 2, 0, 6);

            _btnRunDoctor = CreatePrimaryButton("运行全面体检 (doctor)", 162, Color.FromArgb(16, 185, 129));
            _btnRunDoctor.Height = Dpi.MeasureButtonHeight(this.Font, 30);
            _btnRunDoctor.Click += OnRunDoctorClick;
            docBar.Controls.Add(_btnRunDoctor);

            docBar.Controls.Add(MakeInlineLabel("NTP 探测(可选):"));
            _txtDoctorNtp = new TextBox();
            _txtDoctorNtp.Width = Dpi.S(160);
            _txtDoctorNtp.Margin = Dpi.Pad(2, 4, 12, 2);
            docBar.Controls.Add(_txtDoctorNtp);

            _lblDoctorHealth = MakeInlineLabel("尚未运行体检");
            _lblDoctorHealth.Tag = "keepcolor";
            _lblDoctorHealth.Font = new Font(this.Font, FontStyle.Bold);
            _lblDoctorHealth.ForeColor = UiTheme.Current.TextMuted;
            docBar.Controls.Add(_lblDoctorHealth);
            docLayout.Controls.Add(docBar, 0, 0);

            var docSplit = new SplitContainer();
            docSplit.Size = Dpi.Sz(1040, 320);
            docSplit.Dock = DockStyle.Fill;
            docSplit.Orientation = Orientation.Vertical;
            docSplit.Panel1MinSize = Dpi.S(260);
            docSplit.Panel2MinSize = Dpi.S(220);
            docSplit.SplitterDistance = Dpi.S(580);
            docSplit.SplitterWidth = Dpi.S(8);

            _lvDoctorChecks = new ModernListView();
            _lvDoctorChecks.Dock = DockStyle.Fill;
            _lvDoctorChecks.Columns.Add("检查项", Dpi.S(145));
            _lvDoctorChecks.Columns.Add("结果", Dpi.S(95));
            _lvDoctorChecks.Columns.Add("详情", Dpi.S(320));
            docSplit.Panel1.Controls.Add(_lvDoctorChecks);

            var jsonWrap = new Panel();
            jsonWrap.Dock = DockStyle.Fill;
            jsonWrap.Tag = "logwrap";
            jsonWrap.BackColor = UiTheme.Current.LogBg;
            jsonWrap.Padding = Dpi.Pad(8, 6, 8, 6);

            _txtDoctorRawJson = new TextBox();
            _txtDoctorRawJson.Multiline = true;
            _txtDoctorRawJson.ReadOnly = true;
            _txtDoctorRawJson.ScrollBars = ScrollBars.Both;
            _txtDoctorRawJson.WordWrap = false;
            _txtDoctorRawJson.Dock = DockStyle.Fill;
            _txtDoctorRawJson.Tag = "console";
            _txtDoctorRawJson.BorderStyle = BorderStyle.None;
            _txtDoctorRawJson.BackColor = UiTheme.Current.LogBg;
            _txtDoctorRawJson.ForeColor = UiTheme.Current.LogFg;
            _txtDoctorRawJson.Font = new Font("Consolas", 8.5f);
            jsonWrap.Controls.Add(_txtDoctorRawJson);
            docSplit.Panel2.Controls.Add(jsonWrap);

            docLayout.Controls.Add(docSplit, 0, 1);
            grpDoc.Body.Controls.Add(docLayout);
            root.Controls.Add(grpDoc, 0, 1);
        }

        private void UpdateAdminEngineButtons()
        {
            if (_btnRefreshAccounts == null) return;
            bool isTdln = _engine.IsAvailable && _engine.IsTdln;
            _btnRefreshAccounts.Enabled = isTdln;
            _btnLogoutAccount.Enabled = isTdln;
            _btnRunDoctor.Enabled = isTdln;
            _btnLoadChats.Enabled = isTdln;
        }

        private void OnRefreshAccountsClick(object sender, EventArgs e)
        {
            if (!_engine.IsAvailable || !_engine.IsTdln)
            {
                MessageBox.Show("多账号管理需要 tdln.exe (tdl-next)。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            SaveSettingsFromUi();
            string args = "account ls --json --json-errors";
            _btnRefreshAccounts.Enabled = false;
            _btnRefreshAccounts.Text = "刷新中...";

            ThreadPool.QueueUserWorkItem(delegate
            {
                var r = EngineAdapter.RunCapture(_engine.Path, args, _baseDir, 20000);
                var accounts = EngineAdapter.ParseAccountListJson(r.StdOut);
                SafeUi(delegate
                {
                    _btnRefreshAccounts.Enabled = true;
                    _btnRefreshAccounts.Text = "刷新账号列表";
                    if (r.ExitCode != 0 && accounts.Count == 0)
                    {
                        string err = EngineAdapter.ExtractErrorText(r);
                        AppendLog("[账号刷新失败] " + err);
                        MessageBox.Show("读取账号列表失败：\n" + err, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }

                    string activeNs = string.IsNullOrEmpty(_settings.Namespace) ? "default" : _settings.Namespace;
                    _lvAccounts.BeginUpdate();
                    _lvAccounts.Items.Clear();
                    _cmbNamespace.Items.Clear();
                    var addedNs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    foreach (var a in accounts)
                    {
                        bool isCur = string.Equals(a.Namespace, activeNs, StringComparison.OrdinalIgnoreCase);
                        var lvi = new ListViewItem(a.Namespace);
                        lvi.SubItems.Add(a.DisplayUser());
                        lvi.SubItems.Add(string.IsNullOrEmpty(a.UserId) ? "-" : a.UserId);
                        lvi.SubItems.Add("DC" + a.HomeDc);
                        lvi.SubItems.Add(a.AppKind ?? "");
                        lvi.SubItems.Add(isCur ? "● 当前使用" : "");
                        lvi.Tag = a;
                        if (isCur) lvi.ForeColor = Color.FromArgb(2, 132, 199);
                        _lvAccounts.Items.Add(lvi);

                        if (!string.IsNullOrEmpty(a.Namespace) && !addedNs.Contains(a.Namespace))
                        {
                            addedNs.Add(a.Namespace);
                            _cmbNamespace.Items.Add(a.Namespace);
                        }
                    }
                    if (!addedNs.Contains("default")) _cmbNamespace.Items.Add("default");
                    _cmbNamespace.Text = activeNs;
                    _lvAccounts.EndUpdate();
                    AppendLog(string.Format("[账号] 已加载 {0} 个命名空间。", accounts.Count));
                });
            });
        }

        private void OnUseSelectedAccountClick(object sender, EventArgs e)
        {
            if (_lvAccounts.SelectedItems.Count == 0) return;
            var a = _lvAccounts.SelectedItems[0].Tag as AccountItem;
            if (a == null || string.IsNullOrEmpty(a.Namespace)) return;
            _cmbNamespace.Text = a.Namespace;
            _settings.Namespace = a.Namespace;
            SaveSettingsFromUi();
            AppendLog("[账号] 已切换当前命名空间为：" + a.Namespace);
            OnRefreshAccountsClick(null, EventArgs.Empty);
        }

        private void OnDesktopImportClick(object sender, EventArgs e)
        {
            if (!_engine.IsAvailable)
            {
                MessageBox.Show("未找到 tdln.exe 或 tdl.exe。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            using (var dlg = new DesktopImportDialog(_cmbNamespace.Text.Trim()))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    LaunchTerminalLogin("desktop", dlg.TargetNamespace, dlg.DesktopPath, dlg.Passcode);
                }
            }
        }

        private void LaunchTerminalLogin(string method, string nsOverride, string desktopPath, string passcode)
        {
            if (!_engine.IsAvailable)
            {
                MessageBox.Show("未找到 tdln.exe 或 tdl.exe。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            SaveSettingsFromUi();
            string ns = !string.IsNullOrEmpty(nsOverride) ? nsOverride : _settings.Namespace;
            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(ns) && ns != "default")
            {
                sb.Append(" -n ").Append(FormatUtil.QuoteArg(ns));
            }
            if (!string.IsNullOrEmpty(_settings.Proxy))
            {
                sb.Append(" --proxy ").Append(FormatUtil.QuoteArg(_settings.Proxy));
            }
            sb.Append(" login -T ").Append(method);
            if (method == "desktop")
            {
                if (!string.IsNullOrEmpty(desktopPath)) sb.Append(" -d ").Append(FormatUtil.QuoteArg(desktopPath));
                if (!string.IsNullOrEmpty(passcode)) sb.Append(" -p ").Append(FormatUtil.QuoteArg(passcode));
            }

            string cmd = string.Format("/k \"\"{0}\"{1}\"", _engine.Path, sb.ToString());
            try
            {
                Process.Start("cmd.exe", cmd);
                AppendLog(string.Format("[登录] 已在终端启动 {0} 登录（命名空间：{1}）。", method, string.IsNullOrEmpty(ns) ? "default" : ns));
            }
            catch (Exception ex)
            {
                AppendLog("[错误] 启动登录窗口失败：" + ex.Message);
            }
        }

        private void OnLogoutSelectedAccountClick(object sender, EventArgs e)
        {
            if (!_engine.IsAvailable || !_engine.IsTdln) return;
            if (_lvAccounts.SelectedItems.Count == 0)
            {
                MessageBox.Show("请先选中一个要登出的账号命名空间。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var a = _lvAccounts.SelectedItems[0].Tag as AccountItem;
            if (a == null) return;
            if (MessageBox.Show(
                string.Format("确定要登出命名空间「{0}」并清除本地凭据吗？", a.Namespace),
                "确认登出", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                return;
            }

            SaveSettingsFromUi();
            string proxyArg = string.IsNullOrEmpty(_settings.Proxy) ? "" : ("--proxy " + FormatUtil.QuoteArg(_settings.Proxy) + " ");
            string args = string.Format("{0}account logout {1} --json --json-errors", proxyArg, FormatUtil.QuoteArg(a.Namespace));
            _btnLogoutAccount.Enabled = false;
            AppendLog("[登出] tdln " + args);

            ThreadPool.QueueUserWorkItem(delegate
            {
                var r = EngineAdapter.RunCapture(_engine.Path, args, _baseDir, 30000);
                SafeUi(delegate
                {
                    _btnLogoutAccount.Enabled = true;
                    if (r.ExitCode != 0)
                    {
                        string err = EngineAdapter.ExtractErrorText(r);
                        AppendLog("[登出失败] " + err);
                        MessageBox.Show("登出失败：\n" + err, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                    AppendLog("[登出] 已完成登出命名空间：" + a.Namespace);
                    OnRefreshAccountsClick(null, EventArgs.Empty);
                });
            });
        }

        private void OnRunDoctorClick(object sender, EventArgs e)
        {
            if (!_engine.IsAvailable || !_engine.IsTdln)
            {
                MessageBox.Show("环境体检 (doctor --json) 需要 tdln.exe (tdl-next)。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            SaveSettingsFromUi();
            string ntp = _txtDoctorNtp.Text.Trim();
            string ntpArg = string.IsNullOrEmpty(ntp) ? "" : (" --ntp-probe " + FormatUtil.QuoteArg(ntp));
            string args = EngineAdapter.BuildGlobalArgs(_engine.Kind, _settings, false).TrimStart() + " doctor" + ntpArg + " --json --json-errors";

            _btnRunDoctor.Enabled = false;
            _btnRunDoctor.Text = "正在体检...";
            _lblDoctorHealth.Text = "正在连接并检测环境与代理...";
            _lblDoctorHealth.ForeColor = Color.FromArgb(34, 158, 217);
            AppendLog("[体检] tdln " + args);

            ThreadPool.QueueUserWorkItem(delegate
            {
                var r = EngineAdapter.RunCapture(_engine.Path, args, _baseDir, 40000);
                SafeUi(delegate
                {
                    _btnRunDoctor.Enabled = true;
                    _btnRunDoctor.Text = "运行全面体检 (doctor)";
                    _txtDoctorRawJson.Text = !string.IsNullOrEmpty(r.StdOut) ? r.StdOut : r.StdErr;
                    RenderDoctorReport(r);
                });
            });
        }

        private void RenderDoctorReport(CommandResult r)
        {
            _lvDoctorChecks.BeginUpdate();
            _lvDoctorChecks.Items.Clear();

            var root = JsonUtil.ParseObject((r.StdOut ?? "").Trim());
            if (root == null)
            {
                string err = EngineAdapter.ExtractErrorText(r);
                _lblDoctorHealth.Text = "体检失败：" + err;
                _lblDoctorHealth.ForeColor = Color.FromArgb(185, 28, 28);
                AddDoctorRow("执行状态", "失败", err, false);
                _lvDoctorChecks.EndUpdate();
                return;
            }

            bool healthy = JsonUtil.GetBool(root, "healthy", false);
            string ver = JsonUtil.GetString(root, "version", "");
            _lblDoctorHealth.Text = healthy ? ("✓ 环境健康 (tdln v" + ver + ")") : ("! 存在需要关注项 (tdln v" + ver + ")");
            _lblDoctorHealth.ForeColor = healthy ? Color.FromArgb(21, 128, 61) : Color.FromArgb(180, 83, 9);

            AddDoctorRow("引擎版本", "正常", "tdln v" + ver, true);

            var cfg = JsonUtil.GetDict(root, "config");
            if (cfg != null)
            {
                string ns = JsonUtil.GetString(cfg, "namespace", "default");
                string dataDir = JsonUtil.GetString(cfg, "data_dir", "");
                AddDoctorRow("命名空间与目录", "正常", string.Format("ns={0}, dir={1}", ns, dataDir), true);

                var proxy = JsonUtil.GetDict(cfg, "proxy");
                if (proxy != null)
                {
                    string pk = JsonUtil.GetString(proxy, "kind", "direct");
                    string ph = JsonUtil.GetString(proxy, "host", "");
                    int pp = JsonUtil.GetInt(proxy, "port", 0);
                    string pInfo = string.IsNullOrEmpty(ph) ? pk : string.Format("{0}://{1}:{2}", pk, ph, pp);
                    AddDoctorRow("代理配置", "已检测", pInfo, true);
                }
            }

            var probe = JsonUtil.GetDict(root, "network_probe");
            if (probe != null)
            {
                var ep = JsonUtil.GetDict(probe, "proxy_endpoint") ?? JsonUtil.GetDict(probe, "mtproto_endpoint");
                if (ep != null)
                {
                    bool ok = JsonUtil.GetBool(ep, "reachable", false);
                    string target = JsonUtil.GetString(ep, "target", "");
                    string perr = JsonUtil.GetString(ep, "error", "");
                    AddDoctorRow("网络连通探测", ok ? "可达" : "不可达", ok ? target : (target + " (" + perr + ")"), ok);
                }
            }

            var storage = JsonUtil.GetDict(root, "storage");
            if (storage != null)
            {
                string integrity = JsonUtil.GetString(storage, "integrity_check", "");
                string journal = JsonUtil.GetString(storage, "journal_mode", "");
                int nsCount = JsonUtil.GetInt(storage, "namespaces_count", 0);
                bool ok = string.Equals(integrity, "ok", StringComparison.OrdinalIgnoreCase);
                AddDoctorRow("SQLite 存储", ok ? "正常" : "异常", string.Format("integrity={0}, mode={1}, namespaces={2}", integrity, journal, nsCount), ok);
            }

            var secrets = JsonUtil.GetDict(root, "secrets");
            if (secrets != null)
            {
                string backend = JsonUtil.GetString(secrets, "active_backend", "");
                int count = JsonUtil.GetInt(secrets, "stored_accounts_count", 0);
                string serr = JsonUtil.GetString(secrets, "store_error", "");
                bool ok = string.IsNullOrEmpty(serr);
                AddDoctorRow("密钥保险库", ok ? "正常" : "异常", string.Format("backend={0}, accounts={1}{2}", backend, count, ok ? "" : (" (" + serr + ")")), ok);
            }

            var ntp = JsonUtil.GetDict(root, "ntp");
            if (ntp != null)
            {
                string srv = JsonUtil.GetString(ntp, "probe_server", JsonUtil.GetString(ntp, "configured_server", "未配置"));
                string err = JsonUtil.GetString(ntp, "probe_error", "");
                long off = JsonUtil.GetLong(ntp, "probe_offset_ms", JsonUtil.GetLong(ntp, "cached_offset_ms", 0));
                bool ok = string.IsNullOrEmpty(err);
                AddDoctorRow("NTP 时钟偏移", ok ? "正常" : "警告", ok ? string.Format("{0} (offset={1}ms)", srv, off) : err, ok);
            }

            var conn = JsonUtil.GetDict(root, "connectivity");
            if (conn != null)
            {
                int homeDc = JsonUtil.GetInt(conn, "home_dc", 0);
                int primaryDc = JsonUtil.GetInt(conn, "primary_dc_count", 0);
                int mediaDc = JsonUtil.GetInt(conn, "media_only_dc_count", 0);
                bool dcOk = JsonUtil.GetBool(conn, "dc_options_ok", false);
                AddDoctorRow("DC 拓扑", dcOk ? "正常" : "待登录/异常", string.Format("Home DC={0}, Primary={1}, MediaOnly={2}", homeDc, primaryDc, mediaDc), dcOk);
            }

            _lvDoctorChecks.EndUpdate();
        }

        private void AddDoctorRow(string name, string status, string detail, bool ok)
        {
            var lvi = new ListViewItem(name);
            lvi.SubItems.Add(status);
            lvi.SubItems.Add(detail);
            lvi.ForeColor = ok ? UiTheme.Current.Success : UiTheme.Current.Danger;
            _lvDoctorChecks.Items.Add(lvi);
        }
    }
}
