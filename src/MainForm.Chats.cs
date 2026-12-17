using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace TdlGui
{
    public partial class MainForm
    {
        // Tab 2: Chats Browser controls
        private Button _btnLoadChats;
        private TextBox _txtChatFilter;
        private ListView _lvChats;
        private Label _lblSelectedChat;
        private ComboBox _cmbChatTopic;
        private ComboBox _cmbExportMode;
        private Label _lblModeArg1;
        private NumericUpDown _numChatCount;
        private NumericUpDown _numIdStart;
        private Label _lblRangeDash;
        private NumericUpDown _numIdEnd;
        private DateTimePicker _dtTimeStart;
        private DateTimePicker _dtTimeEnd;
        private Label _lblAllModeHint;
        private Button _btnLoadMedia;
        private ComboBox _cmbMediaCategory;
        private TextBox _txtMediaFilter;
        private Label _lblMediaCount;
        private ListView _lvChatMedia;
        private Button _btnMediaSelAll;
        private Button _btnMediaSelNone;
        private Button _btnDownloadMedia;
        private Button _btnServeMedia;
        private Button _btnCopyMediaLinks;
        private Button _btnSaveChatJson;

        private List<ChatDialogItem> _allChats = new List<ChatDialogItem>();
        private ChatDialogItem _selectedChat = null;
        private ExportedChatDocument _currentExportDoc = null;

        private void BuildChatsTab(Panel page)
        {
            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(0);
            root.ColumnCount = 1;
            root.RowCount = 2;
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.Controls.Add(root);

            // Top Toolbar
            var topBar = MakeFlowRow(true);
            topBar.Padding = Dpi.Pad(2, 2, 0, 6);

            _btnLoadChats = CreatePrimaryButton("加载会话列表 (chat ls)", 168, Color.FromArgb(14, 165, 233));
            _btnLoadChats.Click += OnLoadChatsClick;

            topBar.Controls.Add(_btnLoadChats);
            topBar.Controls.Add(MakeInlineLabel("筛选会话:"));
            _txtChatFilter = new TextBox();
            _txtChatFilter.Width = Dpi.S(190);
            _txtChatFilter.Margin = Dpi.Pad(2, 6, 12, 2);
            _txtChatFilter.TextChanged += delegate { RenderFilteredChats(); };
            topBar.Controls.Add(_txtChatFilter);

            var lblTip = MakeInlineLabel("提示：支持禁止转发/保存的受保护频道，无需复制链接即可按条数、ID 区间、时间或全部历史拉取媒体并勾选下载。");
            lblTip.Tag = "muted";
            topBar.Controls.Add(lblTip);
            root.Controls.Add(topBar, 0, 0);

            // Split Container: Left Chats, Right Media
            var split = new SplitContainer();
            split.Size = Dpi.Sz(1060, 580);
            split.Dock = DockStyle.Fill;
            split.Orientation = Orientation.Vertical;
            split.Panel1MinSize = Dpi.S(260);
            split.Panel2MinSize = Dpi.S(360);
            split.SplitterDistance = Dpi.S(410);
            split.SplitterWidth = Dpi.S(8);
            root.Controls.Add(split, 0, 1);

            // Left: Chats List
            var grpChats = CreateCard("会话列表", "频道 / 群组 / 私聊");
            _lvChats = new ModernListView();
            _lvChats.Dock = DockStyle.Fill;
            _lvChats.Columns.Add("名称", Dpi.S(145));
            _lvChats.Columns.Add("类型", Dpi.S(62));
            _lvChats.Columns.Add("用户名", Dpi.S(92));
            _lvChats.Columns.Add("Target ID", Dpi.S(96));
            _lvChats.SelectedIndexChanged += OnChatSelectedChanged;
            _lvChats.DoubleClick += delegate { OnLoadMediaClick(null, EventArgs.Empty); };
            grpChats.Body.Controls.Add(_lvChats);
            split.Panel1.Controls.Add(grpChats);

            // Right: Media List + Controls
            var grpMedia = CreateCard("会话媒体列表", "支持受保护频道拉取与按类型勾选下载");
            var mediaLayout = new TableLayoutPanel();
            mediaLayout.Dock = DockStyle.Fill;
            mediaLayout.ColumnCount = 1;
            mediaLayout.RowCount = 5;
            mediaLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            mediaLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            mediaLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            mediaLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            mediaLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // Row 0: Selected chat + Topic + Export Mode
            var mediaTop = MakeFlowRow(true);
            mediaTop.Padding = Dpi.Pad(0, 0, 0, 2);

            _lblSelectedChat = MakeInlineLabel("当前会话：未选择");
            _lblSelectedChat.Font = new Font(this.Font, FontStyle.Bold);
            _lblSelectedChat.Margin = Dpi.Pad(2, 6, 10, 2);
            mediaTop.Controls.Add(_lblSelectedChat);

            mediaTop.Controls.Add(MakeInlineLabel("话题:"));
            _cmbChatTopic = new ComboBox();
            _cmbChatTopic.Width = Dpi.S(130);
            _cmbChatTopic.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbChatTopic.Margin = Dpi.Pad(2, 3, 8, 2);
            _cmbChatTopic.Items.Add(new ChatTopicItem { Id = 0, Title = "全部消息" });
            _cmbChatTopic.SelectedIndex = 0;
            mediaTop.Controls.Add(_cmbChatTopic);

            mediaTop.Controls.Add(MakeInlineLabel("拉取模式:"));
            _cmbExportMode = new ComboBox();
            _cmbExportMode.Width = Dpi.S(136);
            _cmbExportMode.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbExportMode.Margin = Dpi.Pad(2, 3, 6, 2);
            _cmbExportMode.Items.Add("最近 N 条 (-T last)");
            _cmbExportMode.Items.Add("消息 ID 区间 (-T id)");
            _cmbExportMode.Items.Add("时间范围 (-T time)");
            _cmbExportMode.Items.Add("全部历史 (-T id)");
            _cmbExportMode.SelectedIndex = 0;
            _cmbExportMode.SelectedIndexChanged += delegate { UpdateExportModeControls(); };
            mediaTop.Controls.Add(_cmbExportMode);
            mediaLayout.Controls.Add(mediaTop, 0, 0);

            // Row 1: Dynamic Range Controls + Load Button
            var rangeBar = MakeFlowRow(true);
            rangeBar.Padding = Dpi.Pad(0, 0, 0, 4);

            _lblModeArg1 = MakeInlineLabel("最近条数:");
            rangeBar.Controls.Add(_lblModeArg1);

            _numChatCount = MakeNumeric(10, 50000, 100, 74);
            rangeBar.Controls.Add(_numChatCount);

            _numIdStart = MakeNumeric(1, 2000000000, 1, 82);
            _numIdStart.Margin = Dpi.Pad(2, 4, 2, 2);
            rangeBar.Controls.Add(_numIdStart);

            _dtTimeStart = new DateTimePicker();
            _dtTimeStart.Format = DateTimePickerFormat.Custom;
            _dtTimeStart.CustomFormat = "yyyy-MM-dd";
            _dtTimeStart.Width = Dpi.S(102);
            _dtTimeStart.Margin = Dpi.Pad(2, 4, 2, 2);
            _dtTimeStart.Value = DateTime.Today.AddDays(-30);
            rangeBar.Controls.Add(_dtTimeStart);

            _lblRangeDash = MakeInlineLabel("~");
            _lblRangeDash.Margin = Dpi.Pad(2, 6, 2, 2);
            rangeBar.Controls.Add(_lblRangeDash);

            _numIdEnd = MakeNumeric(1, 2000000000, 500, 82);
            _numIdEnd.Margin = Dpi.Pad(2, 4, 8, 2);
            rangeBar.Controls.Add(_numIdEnd);

            _dtTimeEnd = new DateTimePicker();
            _dtTimeEnd.Format = DateTimePickerFormat.Custom;
            _dtTimeEnd.CustomFormat = "yyyy-MM-dd";
            _dtTimeEnd.Width = Dpi.S(102);
            _dtTimeEnd.Margin = Dpi.Pad(2, 4, 8, 2);
            _dtTimeEnd.Value = DateTime.Today;
            rangeBar.Controls.Add(_dtTimeEnd);

            _lblAllModeHint = MakeInlineLabel("拉取整个会话全部媒体（大频道建议先在下载中心勾选 Takeout 通道）");
            _lblAllModeHint.Tag = "warn";
            rangeBar.Controls.Add(_lblAllModeHint);

            _btnLoadMedia = CreatePrimaryButton("加载媒体", 88, Color.FromArgb(14, 165, 233));
            _btnLoadMedia.Height = Dpi.MeasureButtonHeight(this.Font, 28);
            _btnLoadMedia.Click += OnLoadMediaClick;
            rangeBar.Controls.Add(_btnLoadMedia);
            mediaLayout.Controls.Add(rangeBar, 0, 1);

            // Row 2: Type Filter + Keyword Search + Select All/None + Count
            var mediaFilterBar = MakeFlowRow(true);
            mediaFilterBar.Padding = Dpi.Pad(0, 0, 0, 4);

            mediaFilterBar.Controls.Add(MakeInlineLabel("类型:"));
            _cmbMediaCategory = new ComboBox();
            _cmbMediaCategory.Width = Dpi.S(82);
            _cmbMediaCategory.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbMediaCategory.Margin = Dpi.Pad(2, 3, 8, 2);
            _cmbMediaCategory.Items.Add("全部");
            _cmbMediaCategory.Items.Add("视频");
            _cmbMediaCategory.Items.Add("图片");
            _cmbMediaCategory.Items.Add("压缩包");
            _cmbMediaCategory.Items.Add("音频");
            _cmbMediaCategory.Items.Add("文档");
            _cmbMediaCategory.Items.Add("其他");
            _cmbMediaCategory.SelectedIndex = 0;
            _cmbMediaCategory.SelectedIndexChanged += delegate { RenderFilteredMedia(); };
            mediaFilterBar.Controls.Add(_cmbMediaCategory);

            mediaFilterBar.Controls.Add(MakeInlineLabel("搜索:"));
            _txtMediaFilter = new TextBox();
            _txtMediaFilter.Width = Dpi.S(145);
            _txtMediaFilter.Margin = Dpi.Pad(2, 4, 8, 2);
            _txtMediaFilter.TextChanged += delegate { RenderFilteredMedia(); };
            mediaFilterBar.Controls.Add(_txtMediaFilter);

            _btnMediaSelAll = CreateSecondaryButton("全选", 54);
            _btnMediaSelAll.Click += delegate
            {
                foreach (ListViewItem it in _lvChatMedia.Items) it.Checked = true;
                UpdateMediaCountLabel();
            };
            mediaFilterBar.Controls.Add(_btnMediaSelAll);

            _btnMediaSelNone = CreateSecondaryButton("取消", 54);
            _btnMediaSelNone.Click += delegate
            {
                foreach (ListViewItem it in _lvChatMedia.Items) it.Checked = false;
                UpdateMediaCountLabel();
            };
            mediaFilterBar.Controls.Add(_btnMediaSelNone);

            _lblMediaCount = MakeInlineLabel("共 0 条 / 已选 0 条");
            _lblMediaCount.Tag = "muted";
            mediaFilterBar.Controls.Add(_lblMediaCount);
            mediaLayout.Controls.Add(mediaFilterBar, 0, 2);

            _lvChatMedia = new ModernListView();
            _lvChatMedia.Dock = DockStyle.Fill;
            _lvChatMedia.CheckBoxes = true;
            _lvChatMedia.Columns.Add("消息 ID", Dpi.S(92));
            _lvChatMedia.Columns.Add("文件名", Dpi.S(230));
            _lvChatMedia.Columns.Add("时间", Dpi.S(130));
            _lvChatMedia.Columns.Add("消息文本 / 说明", Dpi.S(200));
            _lvChatMedia.ItemChecked += delegate { UpdateMediaCountLabel(); };
            mediaLayout.Controls.Add(_lvChatMedia, 0, 3);

            var mediaActions = MakeFlowRow(true);
            mediaActions.Padding = Dpi.Pad(0, 6, 0, 0);

            _btnDownloadMedia = CreatePrimaryButton("下载勾选媒体", 120, Color.FromArgb(16, 185, 129));
            _btnDownloadMedia.Click += OnDownloadSelectedChatMediaClick;

            _btnServeMedia = CreateSecondaryButton("串流播放 (--serve)", 132);
            _btnServeMedia.Height = _btnDownloadMedia.Height;
            _btnServeMedia.Margin = Dpi.Pad(6, 2, 4, 2);
            _btnServeMedia.Click += OnServeSelectedChatMediaClick;

            _btnCopyMediaLinks = CreateSecondaryButton("复制勾选链接", 104);
            _btnCopyMediaLinks.Height = _btnDownloadMedia.Height;
            _btnCopyMediaLinks.Margin = Dpi.Pad(6, 2, 4, 2);
            _btnCopyMediaLinks.Click += OnCopySelectedChatLinksClick;

            _btnSaveChatJson = CreateSecondaryButton("另存导出 JSON", 112);
            _btnSaveChatJson.Height = _btnDownloadMedia.Height;
            _btnSaveChatJson.Margin = Dpi.Pad(6, 2, 4, 2);
            _btnSaveChatJson.Click += OnSaveChatExportJsonClick;

            mediaActions.Controls.Add(_btnDownloadMedia);
            mediaActions.Controls.Add(_btnServeMedia);
            mediaActions.Controls.Add(_btnCopyMediaLinks);
            mediaActions.Controls.Add(_btnSaveChatJson);
            mediaLayout.Controls.Add(mediaActions, 0, 4);

            grpMedia.Body.Controls.Add(mediaLayout);
            split.Panel2.Controls.Add(grpMedia);

            UpdateExportModeControls();
        }

        private void UpdateExportModeControls()
        {
            if (_cmbExportMode == null) return;
            int idx = _cmbExportMode.SelectedIndex;
            bool isLast = idx == 0;
            bool isId = idx == 1;
            bool isTime = idx == 2;
            bool isAll = idx == 3;

            _lblModeArg1.Visible = !isAll;
            if (isLast) _lblModeArg1.Text = "最近条数:";
            else if (isId) _lblModeArg1.Text = "ID 区间:";
            else if (isTime) _lblModeArg1.Text = "日期区间:";

            _numChatCount.Visible = isLast;
            _numIdStart.Visible = isId;
            _numIdEnd.Visible = isId;
            _dtTimeStart.Visible = isTime;
            _dtTimeEnd.Visible = isTime;
            _lblRangeDash.Visible = isId || isTime;
            _lblAllModeHint.Visible = isAll;
        }

        private string GetSelectedExportModeKey()
        {
            if (_cmbExportMode == null) return "last";
            int idx = _cmbExportMode.SelectedIndex;
            if (idx == 1) return "id";
            if (idx == 2) return "time";
            if (idx == 3) return "all";
            return "last";
        }

        private string GetSelectedMediaCategoryKey()
        {
            if (_cmbMediaCategory == null) return "all";
            int idx = _cmbMediaCategory.SelectedIndex;
            if (idx == 1) return "video";
            if (idx == 2) return "image";
            if (idx == 3) return "archive";
            if (idx == 4) return "audio";
            if (idx == 5) return "doc";
            if (idx == 6) return "other";
            return "all";
        }

        private void UpdateMediaCountLabel()
        {
            if (_lblMediaCount == null || _lvChatMedia == null) return;
            int total = _lvChatMedia.Items.Count;
            int checkedCount = 0;
            foreach (ListViewItem it in _lvChatMedia.Items)
            {
                if (it.Checked) checkedCount++;
            }
            _lblMediaCount.Text = string.Format("共 {0} 条 / 已选 {1} 条", total, checkedCount);
        }

        private void OnLoadChatsClick(object sender, EventArgs e)
        {
            if (!_engine.IsAvailable || !_engine.IsTdln)
            {
                MessageBox.Show("会话浏览 (chat ls --json) 需要 tdln.exe (tdl-next)。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            SaveSettingsFromUi();
            string args = EngineAdapter.BuildGlobalArgs(_engine.Kind, _settings, false).TrimStart() + " chat ls --json --json-errors";
            _btnLoadChats.Enabled = false;
            _btnLoadChats.Text = "正在加载会话...";
            AppendLog("[会话] tdln " + args);

            ThreadPool.QueueUserWorkItem(delegate
            {
                var r = EngineAdapter.RunCapture(_engine.Path, args, _baseDir, 60000);
                var chats = EngineAdapter.ParseChatListJson(r.StdOut);
                SafeUi(delegate
                {
                    _btnLoadChats.Enabled = true;
                    _btnLoadChats.Text = "加载会话列表 (chat ls)";
                    if (r.ExitCode != 0 && chats.Count == 0)
                    {
                        string err = EngineAdapter.ExtractErrorText(r);
                        AppendLog("[会话失败] " + err);
                        MessageBox.Show("加载会话列表失败：\n" + err, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                    _allChats = chats;
                    RenderFilteredChats();
                    AppendLog(string.Format("[会话] 已加载 {0} 个会话。", chats.Count));
                });
            });
        }

        private void RenderFilteredChats()
        {
            string q = (_txtChatFilter.Text ?? "").Trim().ToLowerInvariant();
            _lvChats.BeginUpdate();
            _lvChats.Items.Clear();
            foreach (var c in _allChats)
            {
                if (q.Length > 0)
                {
                    bool match = (c.VisibleName ?? "").ToLowerInvariant().Contains(q)
                        || (c.Username ?? "").ToLowerInvariant().Contains(q)
                        || (c.Target ?? "").ToLowerInvariant().Contains(q)
                        || c.Id.ToString().Contains(q);
                    if (!match) continue;
                }
                string name = string.IsNullOrEmpty(c.VisibleName) ? ("Chat " + c.Id) : c.VisibleName;
                var lvi = new ListViewItem(name);
                lvi.SubItems.Add(c.DialogType ?? "");
                lvi.SubItems.Add(string.IsNullOrEmpty(c.Username) ? "-" : c.Username);
                lvi.SubItems.Add(c.EffectiveTarget());
                lvi.Tag = c;
                _lvChats.Items.Add(lvi);
            }
            _lvChats.EndUpdate();
        }

        private void OnChatSelectedChanged(object sender, EventArgs e)
        {
            if (_lvChats.SelectedItems.Count == 0) return;
            var c = _lvChats.SelectedItems[0].Tag as ChatDialogItem;
            if (c == null) return;
            _selectedChat = c;
            string title = string.IsNullOrEmpty(c.VisibleName) ? c.EffectiveTarget() : c.VisibleName;
            if (title.Length > 22) title = title.Substring(0, 22) + "...";
            _lblSelectedChat.Text = "当前会话：" + title;

            _cmbChatTopic.Items.Clear();
            _cmbChatTopic.Items.Add(new ChatTopicItem { Id = 0, Title = "全部消息" });
            foreach (var t in c.Topics)
            {
                _cmbChatTopic.Items.Add(t);
            }
            _cmbChatTopic.SelectedIndex = 0;
        }

        private void OnLoadMediaClick(object sender, EventArgs e)
        {
            if (!_engine.IsAvailable || !_engine.IsTdln)
            {
                MessageBox.Show("此功能需要 tdln.exe (tdl-next)。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (_selectedChat == null)
            {
                MessageBox.Show("请先在左侧选择一个会话。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            SaveSettingsFromUi();

            string tempOut = Path.Combine(
                Path.GetTempPath(),
                string.Format("tdl-gui-chat-{0}-{1}.json", _selectedChat.Id, DateTime.Now.ToString("yyyyMMdd-HHmmss")));
            _tempFilesToClean.Add(tempOut);

            string mode = GetSelectedExportModeKey();
            int count = (int)_numChatCount.Value;
            int idStart = (int)_numIdStart.Value;
            int idEnd = (int)_numIdEnd.Value;
            DateTime dtStart = _dtTimeStart.Value;
            DateTime dtEnd = _dtTimeEnd.Value;
            var topic = _cmbChatTopic.SelectedItem as ChatTopicItem;
            int topicId = (topic != null && topic.Id > 0) ? topic.Id : 0;

            string args = EngineAdapter.BuildChatExportArgs(
                _engine.Kind,
                _settings,
                _selectedChat.EffectiveTarget(),
                mode,
                count,
                dtStart,
                dtEnd,
                idStart,
                idEnd,
                topicId,
                tempOut);

            int timeoutMs = mode == "all" ? 300000 : 120000;
            _btnLoadMedia.Enabled = false;
            _btnLoadMedia.Text = "拉取中...";
            AppendLog("[会话导出] tdln " + args);

            ThreadPool.QueueUserWorkItem(delegate
            {
                var r = EngineAdapter.RunCapture(_engine.Path, args, _baseDir, timeoutMs);
                ExportedChatDocument doc = null;
                if (r.ExitCode == 0 && File.Exists(tempOut))
                {
                    doc = EngineAdapter.ParseExportedChatFile(tempOut);
                }
                SafeUi(delegate
                {
                    _btnLoadMedia.Enabled = true;
                    _btnLoadMedia.Text = "加载媒体";
                    if (doc == null)
                    {
                        string err = EngineAdapter.ExtractErrorText(r);
                        AppendLog("[会话导出失败] " + err);
                        MessageBox.Show("加载会话媒体失败：\n" + err, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                    _currentExportDoc = doc;
                    RenderFilteredMedia();
                    AppendLog(string.Format("[会话导出] 已加载 {0} 条媒体消息。", doc.Messages.Count));
                });
            });
        }

        private void RenderFilteredMedia()
        {
            _lvChatMedia.BeginUpdate();
            _lvChatMedia.Items.Clear();
            if (_currentExportDoc != null)
            {
                string q = (_txtMediaFilter.Text ?? "").Trim().ToLowerInvariant();
                string cat = GetSelectedMediaCategoryKey();
                foreach (var m in _currentExportDoc.Messages)
                {
                    if (cat != "all" && FormatUtil.GetMediaCategory(m.File) != cat)
                    {
                        continue;
                    }
                    if (q.Length > 0)
                    {
                        bool match = (m.File ?? "").ToLowerInvariant().Contains(q)
                            || (m.Text ?? "").ToLowerInvariant().Contains(q)
                            || m.Id.ToString().Contains(q)
                            || ("#" + m.Id).Contains(q);
                        if (!match) continue;
                    }
                    var lvi = new ListViewItem("#" + m.Id);
                    lvi.SubItems.Add(string.IsNullOrEmpty(m.File) ? "(无文件名)" : m.File);
                    lvi.SubItems.Add(FormatUtil.FormatUnixDate(m.DateUnix));
                    string cleanText = (m.Text ?? "").Replace("\r", " ").Replace("\n", " ");
                    if (cleanText.Length > 80) cleanText = cleanText.Substring(0, 80) + "...";
                    lvi.SubItems.Add(cleanText);
                    lvi.Tag = m;
                    _lvChatMedia.Items.Add(lvi);
                }
            }
            _lvChatMedia.EndUpdate();
            UpdateMediaCountLabel();
        }

        private List<ExportedMessageItem> GetCheckedChatMedia()
        {
            var list = new List<ExportedMessageItem>();
            foreach (ListViewItem it in _lvChatMedia.Items)
            {
                if (it.Checked && it.Tag is ExportedMessageItem)
                {
                    list.Add((ExportedMessageItem)it.Tag);
                }
            }
            return list;
        }

        private void OnDownloadSelectedChatMediaClick(object sender, EventArgs e)
        {
            if (_currentExportDoc == null)
            {
                MessageBox.Show("请先加载会话媒体。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var selected = GetCheckedChatMedia();
            if (selected.Count == 0)
            {
                MessageBox.Show("请至少勾选一条媒体消息。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string filteredPath = EngineAdapter.WriteFilteredExportJson(_currentExportDoc.ChatId, _currentExportDoc.ChatType, selected);
            _tempFilesToClean.Add(filteredPath);

            ActivePageIndex = 0;
            AppendLog(string.Format("[会话浏览] 已勾选 {0} 条媒体，开始下载...", selected.Count));
            StartDownload(false, false, new List<string>(), new List<string> { filteredPath });
        }

        private void OnServeSelectedChatMediaClick(object sender, EventArgs e)
        {
            if (_currentExportDoc == null)
            {
                MessageBox.Show("请先加载会话媒体。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var selected = GetCheckedChatMedia();
            if (selected.Count == 0)
            {
                MessageBox.Show("请至少勾选一条媒体消息。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string filteredPath = EngineAdapter.WriteFilteredExportJson(_currentExportDoc.ChatId, _currentExportDoc.ChatType, selected);
            _tempFilesToClean.Add(filteredPath);

            _txtServeUrls.Text = filteredPath;
            ActivePageIndex = 2;
            StartServeSession();
        }

        private void OnCopySelectedChatLinksClick(object sender, EventArgs e)
        {
            if (_currentExportDoc == null)
            {
                MessageBox.Show("请先加载会话媒体。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var selected = GetCheckedChatMedia();
            if (selected.Count == 0)
            {
                MessageBox.Show("请至少勾选一条媒体消息。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var links = new List<string>();
            foreach (var m in selected)
            {
                string url = FormatUtil.BuildChatMessageUrl(_selectedChat, _currentExportDoc.ChatId, m.Id);
                if (!string.IsNullOrEmpty(url)) links.Add(url);
            }
            if (links.Count == 0)
            {
                MessageBox.Show("无法为所选消息生成链接。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                Clipboard.SetText(string.Join(Environment.NewLine, links.ToArray()));
                AppendLog(string.Format("[会话浏览] 已复制 {0} 条消息链接到剪贴板。", links.Count));
                MessageBox.Show(string.Format("已复制 {0} 条消息链接到剪贴板。", links.Count), "已复制", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("复制到剪贴板失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnSaveChatExportJsonClick(object sender, EventArgs e)
        {
            if (_currentExportDoc == null)
            {
                MessageBox.Show("请先加载会话媒体。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var selected = GetCheckedChatMedia();
            var toSave = selected.Count > 0 ? selected : _currentExportDoc.Messages;
            using (var dlg = new SaveFileDialog())
            {
                dlg.Title = "保存导出的聊天记录 JSON";
                dlg.Filter = "JSON 文件 (*.json)|*.json";
                dlg.FileName = string.Format("tdln-export-{0}.json", _currentExportDoc.ChatId);
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    string temp = EngineAdapter.WriteFilteredExportJson(_currentExportDoc.ChatId, _currentExportDoc.ChatType, toSave);
                    File.Copy(temp, dlg.FileName, true);
                    try { File.Delete(temp); } catch { }
                    AppendLog("[会话导出] 已保存至 " + dlg.FileName);
                }
            }
        }
    }
}
