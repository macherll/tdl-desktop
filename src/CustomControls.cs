using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace TdlGui
{
    /// <summary>
    /// High-DPI scaling helper for WinForms with SetProcessDPIAware().
    /// </summary>
    public static class Dpi
    {
        private static float _scale = 0f;

        public static float Scale
        {
            get
            {
                if (_scale <= 0f)
                {
                    try
                    {
                        using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                        {
                            _scale = g.DpiX / 96.0f;
                        }
                    }
                    catch
                    {
                        _scale = 1.0f;
                    }
                    if (_scale < 1.0f) _scale = 1.0f;
                }
                return _scale;
            }
        }

        public static int S(int logicalPx)
        {
            return (int)Math.Round(logicalPx * Scale);
        }

        public static Size Sz(int w, int h)
        {
            return new Size(S(w), S(h));
        }

        public static Padding Pad(int all)
        {
            int v = S(all);
            return new Padding(v);
        }

        public static Padding Pad(int left, int top, int right, int bottom)
        {
            return new Padding(S(left), S(top), S(right), S(bottom));
        }

        public static Size ClampToScreen(int logicalW, int logicalH)
        {
            int w = S(logicalW);
            int h = S(logicalH);
            try
            {
                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                if (w > wa.Width - 32) w = Math.Max(640, wa.Width - 32);
                if (h > wa.Height - 32) h = Math.Max(520, wa.Height - 32);
            }
            catch { }
            return new Size(w, h);
        }

        public static int MeasureButtonWidth(string text, Font font, int minLogicalW)
        {
            int measured = TextRenderer.MeasureText(text ?? "", font).Width + S(26);
            int minW = S(minLogicalW);
            return Math.Max(measured, minW);
        }

        public static int MeasureButtonHeight(Font font, int minLogicalH)
        {
            int measured = TextRenderer.MeasureText("测试Ag", font).Height + S(12);
            int minH = S(minLogicalH);
            return Math.Max(measured, minH);
        }

        public static void ApplyRowHeight(ListView lv, int logicalHeight)
        {
            var il = new ImageList();
            il.ImageSize = new Size(1, Math.Max(18, S(logicalHeight)));
            lv.SmallImageList = il;
        }
    }

    /// <summary>
    /// Modern owner-drawn double-buffered ListView supporting Light/Dark theme,
    /// clean flat headers, subtle zebra stripes, soft selection, and crisp rounded checkboxes.
    /// </summary>
    public class ModernListView : ListView
    {
        public ModernListView()
        {
            this.DoubleBuffered = true;
            this.View = View.Details;
            this.FullRowSelect = true;
            this.GridLines = false;
            this.HideSelection = false;
            this.BorderStyle = BorderStyle.None;
            this.OwnerDraw = true;
            this.Font = new Font("Microsoft YaHei UI", 9f);
            Dpi.ApplyRowHeight(this, 28);
            this.DrawColumnHeader += OnDrawColumnHeader;
            this.DrawItem += OnDrawItem;
            this.DrawSubItem += OnDrawSubItem;
            this.SizeChanged += delegate { FitLastColumn(); };
            this.HandleCreated += delegate { FitLastColumn(); };
            ApplyTheme();
        }

        private bool _fittingColumns = false;

        public void FitLastColumn()
        {
            if (_fittingColumns || this.Columns.Count == 0 || this.ClientSize.Width <= 40) return;
            _fittingColumns = true;
            try
            {
                int otherWidth = 0;
                for (int i = 0; i < this.Columns.Count - 1; i++)
                {
                    otherWidth += this.Columns[i].Width;
                }
                int remain = this.ClientSize.Width - otherWidth - 2;
                int minLast = Dpi.S(70);
                if (remain >= minLast)
                {
                    this.Columns[this.Columns.Count - 1].Width = remain;
                }
            }
            catch { }
            finally
            {
                _fittingColumns = false;
            }
        }

        public void ApplyTheme()
        {
            var p = UiTheme.Current;
            this.BackColor = p.CardBg;
            this.ForeColor = p.TextPrimary;
            Invalidate();
        }

        protected virtual void OnDrawColumnHeader(object sender, DrawListViewColumnHeaderEventArgs e)
        {
            var p = UiTheme.Current;
            using (var bg = new SolidBrush(p.TableHeaderBg))
            using (var linePen = new Pen(p.CardBorder, 1f))
            using (var sepPen = new Pen(p.TableGrid, 1f))
            using (var boldFont = new Font(this.Font, FontStyle.Bold))
            {
                e.Graphics.FillRectangle(bg, e.Bounds);
                e.Graphics.DrawLine(linePen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                e.Graphics.DrawLine(sepPen, e.Bounds.Right - 1, e.Bounds.Top + Dpi.S(5), e.Bounds.Right - 1, e.Bounds.Bottom - Dpi.S(5));
                int pad = Dpi.S(8);
                var textRect = new Rectangle(e.Bounds.X + pad, e.Bounds.Y, Math.Max(0, e.Bounds.Width - pad * 2), e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, boldFont, textRect, p.TextSecondary,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            }
        }

        protected virtual void OnDrawItem(object sender, DrawListViewItemEventArgs e)
        {
            e.DrawDefault = false;
        }

        protected virtual void OnDrawSubItem(object sender, DrawListViewSubItemEventArgs e)
        {
            var p = UiTheme.Current;
            bool selected = e.Item.Selected;
            Color rowBg = selected
                ? p.TableSelectBg
                : (e.ItemIndex % 2 == 1 ? p.TableAltBg : p.CardBg);

            using (var bgBrush = new SolidBrush(rowBg))
                e.Graphics.FillRectangle(bgBrush, e.Bounds);

            if (!DrawCustomSubItem(e, rowBg))
            {
                Color textColor = p.TextPrimary;
                if (e.Item.ForeColor != Color.Empty && e.Item.ForeColor != SystemColors.WindowText && e.Item.ForeColor != p.TextPrimary)
                {
                    textColor = e.Item.ForeColor;
                }

                int leftPad = Dpi.S(8);
                if (e.ColumnIndex == 0 && this.CheckBoxes)
                {
                    DrawRoundedCheckbox(e.Graphics, e.Bounds, e.Item.Checked);
                    leftPad = Dpi.S(28);
                }

                var textRect = new Rectangle(e.Bounds.X + leftPad, e.Bounds.Y, Math.Max(0, e.Bounds.Width - leftPad - Dpi.S(6)), e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, this.Font, textRect, textColor,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            }

            using (var gridPen = new Pen(p.TableGrid, 1f))
                e.Graphics.DrawLine(gridPen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        }

        protected virtual bool DrawCustomSubItem(DrawListViewSubItemEventArgs e, Color rowBg)
        {
            return false;
        }

        private void DrawRoundedCheckbox(Graphics g, Rectangle cellBounds, bool isChecked)
        {
            var p = UiTheme.Current;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int box = Dpi.S(14);
            int x = cellBounds.X + Dpi.S(8);
            int y = cellBounds.Y + (cellBounds.Height - box) / 2;
            var r = new RectangleF(x, y, box, box);

            if (isChecked)
            {
                using (var b = new SolidBrush(p.Accent))
                    GdiUtil.FillRoundRect(g, b, r, Dpi.S(3));
                using (var pen = new Pen(p.IsDark ? Color.FromArgb(10, 18, 28) : Color.White, Math.Max(1.6f, Dpi.Scale * 1.3f)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, new PointF[]
                    {
                        new PointF(x + box * 0.24f, y + box * 0.52f),
                        new PointF(x + box * 0.44f, y + box * 0.72f),
                        new PointF(x + box * 0.78f, y + box * 0.30f)
                    });
                }
            }
            else
            {
                using (var b = new SolidBrush(p.InputBg))
                    GdiUtil.FillRoundRect(g, b, r, Dpi.S(3));
                using (var pen = new Pen(p.InputBorder, 1.2f))
                    GdiUtil.DrawRoundRect(g, pen, r, Dpi.S(3));
            }
        }
    }

    /// <summary>
    /// Double-buffered ListView with custom-drawn gradient rounded progress bar (index 2)
    /// and colored pill status badge (index 1).
    /// </summary>
    public class ProgressListView : ModernListView
    {
        public int ProgressColumnIndex = 2;
        public int StatusColumnIndex = 1;

        public ProgressListView()
        {
            Dpi.ApplyRowHeight(this, 30);
        }

        protected override bool DrawCustomSubItem(DrawListViewSubItemEventArgs e, Color rowBg)
        {
            var p = UiTheme.Current;
            var task = e.Item.Tag as DownloadTaskRow;
            if (task == null) return false;

            if (e.ColumnIndex == ProgressColumnIndex)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                double pct = task.GetPercent();
                int padX = Dpi.S(7);
                int padY = Dpi.S(6);
                var barOuter = new RectangleF(
                    e.Bounds.X + padX,
                    e.Bounds.Y + padY,
                    Math.Max(16, e.Bounds.Width - padX * 2),
                    Math.Max(12, e.Bounds.Height - padY * 2));
                float radius = barOuter.Height / 2f;

                Color trackColor = p.IsDark ? Color.FromArgb(35, 46, 66) : Color.FromArgb(226, 232, 240);
                using (var trackBrush = new SolidBrush(trackColor))
                    GdiUtil.FillRoundRect(e.Graphics, trackBrush, barOuter, radius);

                float fillW = (float)(barOuter.Width * (pct / 100.0));
                if (fillW > 2f)
                {
                    Color c1 = p.Accent;
                    Color c2 = p.AccentHover;
                    if (task.State == "completed") { c1 = p.Success; c2 = p.SuccessHover; }
                    else if (task.State == "failed") { c1 = p.Danger; c2 = p.DangerHover; }
                    else if (task.State == "rate_limited") { c1 = Color.FromArgb(245, 158, 11); c2 = Color.FromArgb(217, 119, 6); }

                    var fillRect = new RectangleF(barOuter.X, barOuter.Y, Math.Max(barOuter.Height * 0.6f, fillW), barOuter.Height);
                    if (fillRect.Width > barOuter.Width) fillRect.Width = barOuter.Width;
                    using (var lg = new LinearGradientBrush(fillRect, c1, c2, LinearGradientMode.Horizontal))
                        GdiUtil.FillRoundRect(e.Graphics, lg, fillRect, radius);
                }

                string label = string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", pct);
                Color lblColor = (pct >= 55 && !p.IsDark) ? Color.White : p.TextPrimary;
                if (pct >= 55 && p.IsDark && task.State != "completed") lblColor = Color.FromArgb(10, 18, 28);
                using (var smallBold = new Font(this.Font.FontFamily, Math.Max(8f, this.Font.Size - 0.5f), FontStyle.Bold))
                {
                    TextRenderer.DrawText(e.Graphics, label, smallBold, Rectangle.Round(barOuter), lblColor,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
                return true;
            }

            if (e.ColumnIndex == StatusColumnIndex)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Color bg, fg;
                if (task.State == "completed")
                {
                    bg = p.SuccessSoft;
                    fg = p.IsDark ? Color.FromArgb(110, 231, 183) : Color.FromArgb(21, 128, 61);
                }
                else if (task.State == "running")
                {
                    bg = p.AccentSoft;
                    fg = p.IsDark ? p.Accent : Color.FromArgb(2, 132, 199);
                }
                else if (task.State == "rate_limited")
                {
                    bg = p.WarnSoft;
                    fg = p.IsDark ? Color.FromArgb(253, 224, 71) : Color.FromArgb(180, 83, 9);
                }
                else if (task.State == "failed")
                {
                    bg = p.DangerSoft;
                    fg = p.IsDark ? Color.FromArgb(252, 165, 165) : Color.FromArgb(185, 28, 28);
                }
                else
                {
                    bg = p.IsDark ? Color.FromArgb(35, 45, 62) : Color.FromArgb(241, 245, 249);
                    fg = p.TextMuted;
                }

                int padX = Dpi.S(6);
                int padY = Dpi.S(5);
                var pill = new RectangleF(e.Bounds.X + padX, e.Bounds.Y + padY, Math.Max(16, e.Bounds.Width - padX * 2), Math.Max(14, e.Bounds.Height - padY * 2));
                using (var b = new SolidBrush(bg))
                    GdiUtil.FillRoundRect(e.Graphics, b, pill, pill.Height / 2f);

                using (var smallBold = new Font(this.Font.FontFamily, Math.Max(8f, this.Font.Size - 0.5f), FontStyle.Bold))
                {
                    TextRenderer.DrawText(e.Graphics, e.SubItem.Text, smallBold, Rectangle.Round(pill), fg,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                }
                return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Preview dialog for `tdln dl --dry-run --json` results with checkbox selection.
    /// </summary>
    public class PreviewDialog : Form
    {
        private readonly PreviewResult _result;
        private ModernListView _lv;
        private Label _lblSummary;
        public List<PreviewItem> SelectedItems = new List<PreviewItem>();

        public PreviewDialog(PreviewResult result)
        {
            _result = result;
            this.Text = "下载前解析预览 (tdln --dry-run)";
            this.AutoScaleMode = AutoScaleMode.None;
            this.Font = new Font("Microsoft YaHei UI", 9.25f);
            this.Size = Dpi.ClampToScreen(880, 560);
            this.MinimumSize = Dpi.Sz(680, 420);
            this.StartPosition = FormStartPosition.CenterParent;

            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Padding = Dpi.Pad(14);
            root.ColumnCount = 1;
            root.RowCount = 3;
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            this.Controls.Add(root);

            _lblSummary = new Label();
            _lblSummary.AutoSize = true;
            _lblSummary.Font = new Font(this.Font, FontStyle.Bold);
            _lblSummary.Margin = Dpi.Pad(2, 0, 0, 10);
            _lblSummary.Text = string.Format(
                "共解析 {0} 个可下载文件  ·  已有跳过: {1}  ·  过滤跳过: {2}  ·  已删除: {3}  ·  失败: {4}",
                result.Items.Count, result.SkippedExisting, result.SkippedFiltered,
                result.SkippedDeleted, result.Failures.Count);
            root.Controls.Add(_lblSummary, 0, 0);

            var card = new CardPanel("解析清单", "勾选需要下载的文件");
            _lv = new ModernListView();
            _lv.Dock = DockStyle.Fill;
            _lv.CheckBoxes = true;
            _lv.Columns.Add("文件名", Dpi.S(270));
            _lv.Columns.Add("大小", Dpi.S(95));
            _lv.Columns.Add("消息 ID", Dpi.S(110));
            _lv.Columns.Add("目标保存路径", Dpi.S(320));

            foreach (var item in result.Items)
            {
                string fname = string.IsNullOrEmpty(item.Destination) ? ("msg_" + item.MessageId) : Path.GetFileName(item.Destination);
                var lvi = new ListViewItem(fname);
                lvi.Checked = item.Selected;
                lvi.SubItems.Add(item.TotalBytes >= 0 ? FormatUtil.FormatBytes(item.TotalBytes) : "未知");
                lvi.SubItems.Add(item.PeerId + "/" + item.MessageId);
                lvi.SubItems.Add(item.Destination ?? "");
                lvi.Tag = item;
                _lv.Items.Add(lvi);
            }
            card.Body.Controls.Add(_lv);
            root.Controls.Add(card, 0, 1);

            var footer = new FlowLayoutPanel();
            footer.Dock = DockStyle.Fill;
            footer.AutoSize = true;
            footer.FlowDirection = FlowDirection.RightToLeft;
            footer.Padding = Dpi.Pad(0, 10, 0, 0);

            int btnH = Dpi.MeasureButtonHeight(this.Font, 32);

            var btnCancel = new ModernButton();
            btnCancel.Kind = ModernButtonKind.Secondary;
            btnCancel.Text = "取消";
            btnCancel.Size = new Size(Dpi.MeasureButtonWidth(btnCancel.Text, this.Font, 84), btnH);
            btnCancel.Margin = Dpi.Pad(6, 2, 0, 2);
            btnCancel.DialogResult = DialogResult.Cancel;

            var btnOk = new ModernButton();
            btnOk.Kind = ModernButtonKind.Primary;
            btnOk.Text = "下载勾选文件";
            btnOk.Font = new Font(this.Font, FontStyle.Bold);
            btnOk.Size = new Size(Dpi.MeasureButtonWidth(btnOk.Text, btnOk.Font, 128), btnH);
            btnOk.Margin = Dpi.Pad(6, 2, 0, 2);
            btnOk.Click += OnConfirmClick;

            var btnSelectAll = new ModernButton();
            btnSelectAll.Kind = ModernButtonKind.Secondary;
            btnSelectAll.Text = "全选";
            btnSelectAll.Size = new Size(Dpi.MeasureButtonWidth(btnSelectAll.Text, this.Font, 72), btnH);
            btnSelectAll.Margin = Dpi.Pad(6, 2, 0, 2);
            btnSelectAll.Click += delegate
            {
                foreach (ListViewItem it in _lv.Items) it.Checked = true;
            };

            var btnSelectNone = new ModernButton();
            btnSelectNone.Kind = ModernButtonKind.Secondary;
            btnSelectNone.Text = "全不选";
            btnSelectNone.Size = new Size(Dpi.MeasureButtonWidth(btnSelectNone.Text, this.Font, 76), btnH);
            btnSelectNone.Margin = Dpi.Pad(6, 2, 0, 2);
            btnSelectNone.Click += delegate
            {
                foreach (ListViewItem it in _lv.Items) it.Checked = false;
            };

            footer.Controls.Add(btnCancel);
            footer.Controls.Add(btnOk);
            footer.Controls.Add(btnSelectNone);
            footer.Controls.Add(btnSelectAll);
            root.Controls.Add(footer, 0, 2);

            this.CancelButton = btnCancel;
            this.HandleCreated += delegate { UiTheme.ApplyWindowTitleBar(this); };
            UiTheme.ApplyThemeRecursive(this);
        }

        private void OnConfirmClick(object sender, EventArgs e)
        {
            SelectedItems.Clear();
            foreach (ListViewItem it in _lv.Items)
            {
                if (it.Checked && it.Tag is PreviewItem)
                {
                    SelectedItems.Add((PreviewItem)it.Tag);
                }
            }
            if (SelectedItems.Count == 0)
            {
                MessageBox.Show("请至少勾选一个要下载的文件。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            this.DialogResult = DialogResult.OK;
            this.Close();
        }
    }

    /// <summary>
    /// Dialog for importing Telegram Desktop tdata (`tdln login -T desktop`).
    /// </summary>
    public class DesktopImportDialog : Form
    {
        private TextBox _txtNamespace;
        private TextBox _txtDesktopPath;
        private TextBox _txtPasscode;

        public string TargetNamespace { get { return _txtNamespace.Text.Trim(); } }
        public string DesktopPath { get { return _txtDesktopPath.Text.Trim(); } }
        public string Passcode { get { return _txtPasscode.Text; } }

        public DesktopImportDialog(string defaultNamespace)
        {
            this.Text = "导入 Telegram Desktop 会话 (tdata)";
            this.AutoScaleMode = AutoScaleMode.None;
            this.Font = new Font("Microsoft YaHei UI", 9.25f);
            this.Size = Dpi.Sz(560, 250);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;

            var grid = new TableLayoutPanel();
            grid.Dock = DockStyle.Fill;
            grid.Padding = Dpi.Pad(16);
            grid.ColumnCount = 3;
            grid.RowCount = 4;
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            this.Controls.Add(grid);

            grid.Controls.Add(MakeLbl("命名空间 (-n)："), 0, 0);
            _txtNamespace = new TextBox();
            _txtNamespace.Dock = DockStyle.Fill;
            _txtNamespace.Margin = Dpi.Pad(4, 4, 4, 4);
            _txtNamespace.Text = string.IsNullOrEmpty(defaultNamespace) ? "default" : defaultNamespace;
            grid.SetColumnSpan(_txtNamespace, 2);
            grid.Controls.Add(_txtNamespace, 1, 0);

            grid.Controls.Add(MakeLbl("tdata 目录(可选)："), 0, 1);
            _txtDesktopPath = new TextBox();
            _txtDesktopPath.Dock = DockStyle.Fill;
            _txtDesktopPath.Margin = Dpi.Pad(4, 4, 4, 4);
            grid.Controls.Add(_txtDesktopPath, 1, 1);

            int btnH = Dpi.MeasureButtonHeight(this.Font, 28);
            var btnBrowse = new ModernButton();
            btnBrowse.Kind = ModernButtonKind.Secondary;
            btnBrowse.Text = "选择...";
            btnBrowse.Size = new Size(Dpi.MeasureButtonWidth(btnBrowse.Text, this.Font, 72), btnH);
            btnBrowse.Margin = Dpi.Pad(2, 2, 2, 2);
            btnBrowse.Click += delegate
            {
                using (var dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "选择 Telegram Desktop 安装目录或 tdata 目录（留空自动探测）";
                    if (dlg.ShowDialog(this) == DialogResult.OK) _txtDesktopPath.Text = dlg.SelectedPath;
                }
            };
            grid.Controls.Add(btnBrowse, 2, 1);

            grid.Controls.Add(MakeLbl("本地密码(可选)："), 0, 2);
            _txtPasscode = new TextBox();
            _txtPasscode.Dock = DockStyle.Fill;
            _txtPasscode.Margin = Dpi.Pad(4, 4, 4, 4);
            _txtPasscode.UseSystemPasswordChar = true;
            grid.SetColumnSpan(_txtPasscode, 2);
            grid.Controls.Add(_txtPasscode, 1, 2);

            var footer = new FlowLayoutPanel();
            footer.Dock = DockStyle.Fill;
            footer.FlowDirection = FlowDirection.RightToLeft;
            footer.Padding = Dpi.Pad(0, 14, 0, 0);

            int fBtnH = Dpi.MeasureButtonHeight(this.Font, 32);
            var btnCancel = new ModernButton();
            btnCancel.Kind = ModernButtonKind.Secondary;
            btnCancel.Text = "取消";
            btnCancel.Size = new Size(Dpi.MeasureButtonWidth(btnCancel.Text, this.Font, 80), fBtnH);
            btnCancel.Margin = Dpi.Pad(6, 2, 0, 2);
            btnCancel.DialogResult = DialogResult.Cancel;

            var btnOk = new ModernButton();
            btnOk.Kind = ModernButtonKind.Primary;
            btnOk.Text = "在终端导入";
            btnOk.Font = new Font(this.Font, FontStyle.Bold);
            btnOk.Size = new Size(Dpi.MeasureButtonWidth(btnOk.Text, btnOk.Font, 112), fBtnH);
            btnOk.Margin = Dpi.Pad(6, 2, 0, 2);
            btnOk.DialogResult = DialogResult.OK;

            footer.Controls.Add(btnCancel);
            footer.Controls.Add(btnOk);
            grid.SetColumnSpan(footer, 3);
            grid.Controls.Add(footer, 0, 3);

            this.AcceptButton = btnOk;
            this.CancelButton = btnCancel;
            this.HandleCreated += delegate { UiTheme.ApplyWindowTitleBar(this); };
            UiTheme.ApplyThemeRecursive(this);
        }

        private Label MakeLbl(string text)
        {
            var l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Anchor = AnchorStyles.Left;
            l.Margin = Dpi.Pad(2, 7, 6, 4);
            return l;
        }
    }

    /// <summary>
    /// Modern confirmation dialog for deleting tasks with an option to also delete local files.
    /// </summary>
    public class DeleteTasksDialog : Form
    {
        private CheckBox _chkDeleteFiles;

        public bool DeleteLocalFiles { get { return _chkDeleteFiles != null && _chkDeleteFiles.Enabled && _chkDeleteFiles.Checked; } }

        public DeleteTasksDialog(string title, string message, List<string> localFiles, bool defaultCheckDelete)
        {
            this.Text = string.IsNullOrEmpty(title) ? "确认删除" : title;
            this.AutoScaleMode = AutoScaleMode.None;
            this.Font = new Font("Microsoft YaHei UI", 9.25f);
            bool hasFiles = localFiles != null && localFiles.Count > 0;
            this.Size = Dpi.ClampToScreen(520, hasFiles ? 310 : 185);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;

            var layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.Padding = Dpi.Pad(16, 14, 16, 12);
            layout.ColumnCount = 1;
            layout.RowCount = hasFiles ? 4 : 3;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            if (hasFiles) layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            this.Controls.Add(layout);

            var lblMsg = new Label();
            lblMsg.Text = message;
            lblMsg.AutoSize = true;
            lblMsg.MaximumSize = new Size(Dpi.S(470), 0);
            lblMsg.Margin = Dpi.Pad(0, 0, 0, 10);
            lblMsg.Font = new Font(this.Font.FontFamily, 9.5f, FontStyle.Bold);
            layout.Controls.Add(lblMsg, 0, 0);

            long totalBytes = 0;
            var fileLines = new List<string>();
            if (hasFiles)
            {
                foreach (string f in localFiles)
                {
                    long len = 0;
                    try { if (File.Exists(f)) len = new FileInfo(f).Length; } catch { }
                    totalBytes += len;
                    string name = Path.GetFileName(f);
                    bool isTemp = name.EndsWith(".part", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);
                    fileLines.Add(string.Format("{0} {1}  ({2})", isTemp ? "[未完成]" : "[本地]", name, FormatUtil.FormatBytes(len)));
                }
            }

            _chkDeleteFiles = new CheckBox();
            _chkDeleteFiles.AutoSize = true;
            _chkDeleteFiles.Margin = Dpi.Pad(0, 2, 0, 8);
            if (hasFiles)
            {
                _chkDeleteFiles.Text = string.Format("同时删除本地文件（共 {0} 个，约 {1}）", localFiles.Count, FormatUtil.FormatBytes(totalBytes));
                _chkDeleteFiles.Checked = defaultCheckDelete;
                _chkDeleteFiles.Enabled = true;
            }
            else
            {
                _chkDeleteFiles.Text = "同时删除本地文件（未检测到关联的本地文件）";
                _chkDeleteFiles.Checked = false;
                _chkDeleteFiles.Enabled = false;
            }
            layout.Controls.Add(_chkDeleteFiles, 0, 1);

            int footerRow = 2;
            if (hasFiles)
            {
                var txtFiles = new TextBox();
                txtFiles.Multiline = true;
                txtFiles.ReadOnly = true;
                txtFiles.ScrollBars = ScrollBars.Vertical;
                txtFiles.Dock = DockStyle.Fill;
                txtFiles.Font = new Font("Consolas", 8.75f);
                txtFiles.BorderStyle = BorderStyle.FixedSingle;
                txtFiles.Margin = Dpi.Pad(0, 0, 0, 10);
                txtFiles.Text = string.Join(Environment.NewLine, fileLines.ToArray());
                layout.Controls.Add(txtFiles, 0, 2);
                footerRow = 3;
            }

            var footer = new FlowLayoutPanel();
            footer.Dock = DockStyle.Fill;
            footer.AutoSize = true;
            footer.FlowDirection = FlowDirection.RightToLeft;
            footer.WrapContents = false;
            footer.Margin = new Padding(0);
            footer.Padding = Dpi.Pad(0, 4, 0, 0);

            int fBtnH = Dpi.MeasureButtonHeight(this.Font, 32);
            var btnCancel = new ModernButton();
            btnCancel.Kind = ModernButtonKind.Secondary;
            btnCancel.Text = "取消";
            btnCancel.Size = new Size(Dpi.MeasureButtonWidth(btnCancel.Text, this.Font, 80), fBtnH);
            btnCancel.Margin = Dpi.Pad(8, 2, 0, 2);
            btnCancel.DialogResult = DialogResult.Cancel;

            var btnOk = new ModernButton();
            btnOk.Kind = ModernButtonKind.Danger;
            btnOk.Text = "确认删除";
            btnOk.Font = new Font(this.Font, FontStyle.Bold);
            btnOk.Size = new Size(Dpi.MeasureButtonWidth(btnOk.Text, btnOk.Font, 96), fBtnH);
            btnOk.Margin = Dpi.Pad(0, 2, 0, 2);
            btnOk.DialogResult = DialogResult.OK;

            footer.Controls.Add(btnCancel);
            footer.Controls.Add(btnOk);
            layout.Controls.Add(footer, 0, footerRow);

            this.AcceptButton = btnOk;
            this.CancelButton = btnCancel;
            this.HandleCreated += delegate { UiTheme.ApplyWindowTitleBar(this); };
            UiTheme.ApplyThemeRecursive(this);
        }
    }
}
