using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TdlGui
{
    public class ThemePalette
    {
        public bool IsDark;
        public Color WindowBg;
        public Color HeaderBg;
        public Color HeaderBorder;
        public Color CardBg;
        public Color CardBorder;
        public Color CardShadow;
        public Color InputBg;
        public Color InputBorder;
        public Color TextPrimary;
        public Color TextSecondary;
        public Color TextMuted;
        public Color Accent;
        public Color AccentHover;
        public Color AccentPress;
        public Color AccentSoft;
        public Color Success;
        public Color SuccessHover;
        public Color SuccessSoft;
        public Color Danger;
        public Color DangerHover;
        public Color DangerSoft;
        public Color Warn;
        public Color WarnSoft;
        public Color SecondaryBtnBg;
        public Color SecondaryBtnHover;
        public Color SecondaryBtnPress;
        public Color SecondaryBtnBorder;
        public Color TableHeaderBg;
        public Color TableAltBg;
        public Color TableSelectBg;
        public Color TableGrid;
        public Color LogBg;
        public Color LogFg;
        public Color NavBg;
        public Color NavHoverBg;
        public Color NavActiveBg;
    }

    public static class UiTheme
    {
        public static readonly ThemePalette Light = new ThemePalette
        {
            IsDark = false,
            WindowBg = Color.FromArgb(242, 245, 250),
            HeaderBg = Color.FromArgb(255, 255, 255),
            HeaderBorder = Color.FromArgb(226, 232, 240),
            CardBg = Color.FromArgb(255, 255, 255),
            CardBorder = Color.FromArgb(223, 230, 239),
            CardShadow = Color.FromArgb(14, 15, 23, 42),
            InputBg = Color.FromArgb(250, 252, 255),
            InputBorder = Color.FromArgb(203, 213, 225),
            TextPrimary = Color.FromArgb(15, 23, 42),
            TextSecondary = Color.FromArgb(51, 65, 85),
            TextMuted = Color.FromArgb(100, 116, 139),
            Accent = Color.FromArgb(14, 165, 233),
            AccentHover = Color.FromArgb(2, 132, 199),
            AccentPress = Color.FromArgb(3, 105, 161),
            AccentSoft = Color.FromArgb(224, 242, 254),
            Success = Color.FromArgb(16, 185, 129),
            SuccessHover = Color.FromArgb(5, 150, 105),
            SuccessSoft = Color.FromArgb(220, 252, 231),
            Danger = Color.FromArgb(239, 68, 68),
            DangerHover = Color.FromArgb(220, 38, 38),
            DangerSoft = Color.FromArgb(254, 226, 226),
            Warn = Color.FromArgb(217, 119, 6),
            WarnSoft = Color.FromArgb(254, 243, 199),
            SecondaryBtnBg = Color.FromArgb(248, 250, 252),
            SecondaryBtnHover = Color.FromArgb(241, 245, 249),
            SecondaryBtnPress = Color.FromArgb(226, 232, 240),
            SecondaryBtnBorder = Color.FromArgb(203, 213, 225),
            TableHeaderBg = Color.FromArgb(248, 250, 252),
            TableAltBg = Color.FromArgb(250, 252, 255),
            TableSelectBg = Color.FromArgb(224, 242, 254),
            TableGrid = Color.FromArgb(236, 241, 247),
            LogBg = Color.FromArgb(15, 23, 42),
            LogFg = Color.FromArgb(226, 232, 240),
            NavBg = Color.FromArgb(255, 255, 255),
            NavHoverBg = Color.FromArgb(241, 245, 249),
            NavActiveBg = Color.FromArgb(232, 245, 254)
        };

        public static readonly ThemePalette Dark = new ThemePalette
        {
            IsDark = true,
            WindowBg = Color.FromArgb(14, 19, 28),
            HeaderBg = Color.FromArgb(21, 28, 40),
            HeaderBorder = Color.FromArgb(38, 48, 66),
            CardBg = Color.FromArgb(24, 32, 46),
            CardBorder = Color.FromArgb(42, 54, 74),
            CardShadow = Color.FromArgb(40, 0, 0, 0),
            InputBg = Color.FromArgb(16, 22, 33),
            InputBorder = Color.FromArgb(56, 70, 94),
            TextPrimary = Color.FromArgb(241, 245, 249),
            TextSecondary = Color.FromArgb(203, 213, 225),
            TextMuted = Color.FromArgb(148, 163, 184),
            Accent = Color.FromArgb(56, 189, 248),
            AccentHover = Color.FromArgb(14, 165, 233),
            AccentPress = Color.FromArgb(2, 132, 199),
            AccentSoft = Color.FromArgb(22, 50, 74),
            Success = Color.FromArgb(16, 185, 129),
            SuccessHover = Color.FromArgb(5, 150, 105),
            SuccessSoft = Color.FromArgb(18, 53, 42),
            Danger = Color.FromArgb(239, 68, 68),
            DangerHover = Color.FromArgb(220, 38, 38),
            DangerSoft = Color.FromArgb(62, 24, 32),
            Warn = Color.FromArgb(251, 191, 36),
            WarnSoft = Color.FromArgb(61, 45, 18),
            SecondaryBtnBg = Color.FromArgb(31, 41, 58),
            SecondaryBtnHover = Color.FromArgb(42, 55, 76),
            SecondaryBtnPress = Color.FromArgb(51, 65, 85),
            SecondaryBtnBorder = Color.FromArgb(56, 70, 94),
            TableHeaderBg = Color.FromArgb(20, 27, 39),
            TableAltBg = Color.FromArgb(28, 37, 53),
            TableSelectBg = Color.FromArgb(27, 57, 88),
            TableGrid = Color.FromArgb(38, 48, 66),
            LogBg = Color.FromArgb(10, 14, 22),
            LogFg = Color.FromArgb(203, 213, 225),
            NavBg = Color.FromArgb(21, 28, 40),
            NavHoverBg = Color.FromArgb(31, 41, 58),
            NavActiveBg = Color.FromArgb(22, 50, 74)
        };

        public static ThemePalette Current = Light;

        public static void SetDarkMode(bool dark)
        {
            Current = dark ? Dark : Light;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void ApplyWindowTitleBar(Form form)
        {
            if (form == null || !form.IsHandleCreated) return;
            try
            {
                int dark = Current.IsDark ? 1 : 0;
                // DWMWA_USE_IMMERSIVE_DARK_MODE (20 on Win10 2004+ / Win11, 19 on older Win10)
                DwmSetWindowAttribute(form.Handle, 20, ref dark, sizeof(int));
                DwmSetWindowAttribute(form.Handle, 19, ref dark, sizeof(int));
                // DWMWA_CAPTION_COLOR (35 on Win11): COLORREF is 0x00BBGGRR
                Color c = Current.HeaderBg;
                int colorRef = c.R | (c.G << 8) | (c.B << 16);
                DwmSetWindowAttribute(form.Handle, 35, ref colorRef, sizeof(int));
            }
            catch { }
        }

        public static void ApplyThemeRecursive(Control parent)
        {
            if (parent == null) return;
            var p = Current;

            if (parent is Form)
            {
                parent.BackColor = p.WindowBg;
                parent.ForeColor = p.TextPrimary;
                ApplyWindowTitleBar((Form)parent);
            }
            else if (parent is CardPanel)
            {
                ((CardPanel)parent).ApplyTheme();
            }
            else if (parent is NavTabBar)
            {
                ((NavTabBar)parent).ApplyTheme();
            }
            else if (parent is ModernButton)
            {
                ((ModernButton)parent).Invalidate();
            }
            else if (parent is ModernListView)
            {
                ((ModernListView)parent).ApplyTheme();
            }
            else if (parent is StatusPillLabel)
            {
                ((StatusPillLabel)parent).Invalidate();
            }
            else if (parent is AppLogoBadge)
            {
                parent.BackColor = p.HeaderBg;
                parent.Invalidate();
            }
            else if (parent is SplitContainer)
            {
                var sc = (SplitContainer)parent;
                sc.BackColor = p.WindowBg;
                sc.Panel1.BackColor = p.WindowBg;
                sc.Panel2.BackColor = p.WindowBg;
            }
            else if (parent is TextBox)
            {
                var tb = (TextBox)parent;
                if (object.Equals(tb.Tag, "console"))
                {
                    tb.BackColor = p.LogBg;
                    tb.ForeColor = p.LogFg;
                }
                else
                {
                    tb.BackColor = p.InputBg;
                    tb.ForeColor = p.TextPrimary;
                }
            }
            else if (parent is ComboBox)
            {
                var cb = (ComboBox)parent;
                cb.FlatStyle = p.IsDark ? FlatStyle.Flat : FlatStyle.Standard;
                cb.BackColor = p.InputBg;
                cb.ForeColor = p.TextPrimary;
                if (cb.DropDownStyle == ComboBoxStyle.DropDownList)
                {
                    AttachThemedComboDraw(cb);
                }
            }
            else if (parent is NumericUpDown)
            {
                var nud = (NumericUpDown)parent;
                nud.BackColor = p.InputBg;
                nud.ForeColor = p.TextPrimary;
            }
            else if (parent is CheckBox)
            {
                parent.ForeColor = p.TextPrimary;
            }
            else if (parent is Label)
            {
                string tag = parent.Tag as string;
                if (tag == "muted") parent.ForeColor = p.TextMuted;
                else if (tag == "warn") parent.ForeColor = p.Warn;
                else if (tag == "accent") parent.ForeColor = p.Accent;
                else if (tag == "success") parent.ForeColor = p.Success;
                else if (tag == "keepcolor") { }
                else parent.ForeColor = p.TextPrimary;
            }
            else if (parent is Panel)
            {
                string tag = parent.Tag as string;
                if (tag == "header") parent.BackColor = p.HeaderBg;
                else if (tag == "page") parent.BackColor = p.WindowBg;
                else if (tag == "logwrap") parent.BackColor = p.LogBg;
                else if (tag == "cardbody") parent.BackColor = p.CardBg;
                else if (parent.Parent is CardPanel) parent.BackColor = p.CardBg;
            }

            foreach (Control child in parent.Controls)
            {
                ApplyThemeRecursive(child);
            }
            parent.Invalidate();
        }

        private static readonly HashSet<ComboBox> _hookedCombos = new HashSet<ComboBox>();

        private static void AttachThemedComboDraw(ComboBox cb)
        {
            if (cb == null || _hookedCombos.Contains(cb)) return;
            _hookedCombos.Add(cb);
            cb.DrawMode = DrawMode.OwnerDrawFixed;
            cb.DrawItem += delegate(object s, DrawItemEventArgs ev)
            {
                var p = UiTheme.Current;
                bool selected = (ev.State & DrawItemState.Selected) == DrawItemState.Selected;
                Color bg = selected ? p.TableSelectBg : p.InputBg;
                Color fg = p.TextPrimary;
                using (var b = new SolidBrush(bg))
                    ev.Graphics.FillRectangle(b, ev.Bounds);
                if (ev.Index >= 0 && ev.Index < cb.Items.Count)
                {
                    string txt = cb.GetItemText(cb.Items[ev.Index]);
                    var r = new Rectangle(ev.Bounds.X + Dpi.S(4), ev.Bounds.Y, Math.Max(0, ev.Bounds.Width - Dpi.S(6)), ev.Bounds.Height);
                    TextRenderer.DrawText(ev.Graphics, txt, cb.Font, r, fg,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
                }
            };
        }
    }

    public static class GdiUtil
    {
        public static GraphicsPath CreateRoundRect(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = radius * 2f;
            if (d <= 0.5f)
            {
                path.AddRectangle(r);
                return path;
            }
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;

            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRoundRect(Graphics g, Brush brush, RectangleF r, float radius)
        {
            using (var path = CreateRoundRect(r, radius))
            {
                g.FillPath(brush, path);
            }
        }

        public static void DrawRoundRect(Graphics g, Pen pen, RectangleF r, float radius)
        {
            using (var path = CreateRoundRect(r, radius))
            {
                g.DrawPath(pen, path);
            }
        }

        public static Color ResolveOpaqueParentBg(Control ctrl, Color fallback)
        {
            Control cur = ctrl != null ? ctrl.Parent : null;
            while (cur != null)
            {
                if (cur.BackColor != Color.Empty && cur.BackColor != Color.Transparent && cur.BackColor.A == 255)
                {
                    return cur.BackColor;
                }
                cur = cur.Parent;
            }
            return fallback;
        }
    }

    public enum ModernButtonKind
    {
        Secondary = 0,
        Primary = 1,
        Success = 2,
        Danger = 3,
        GhostDanger = 4
    }

    public class ModernButton : Button
    {
        public ModernButtonKind Kind = ModernButtonKind.Secondary;
        private bool _hover;
        private bool _pressed;

        public ModernButton()
        {
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.FlatStyle = FlatStyle.Flat;
            this.FlatAppearance.BorderSize = 0;
            this.Cursor = Cursors.Hand;
            this.UseVisualStyleBackColor = false;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            var g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            var p = UiTheme.Current;
            Color parentBg = GdiUtil.ResolveOpaqueParentBg(this, p.CardBg);
            using (var clearBrush = new SolidBrush(parentBg))
            {
                g.FillRectangle(clearBrush, this.ClientRectangle);
            }

            RectangleF rect = new RectangleF(0.5f, 0.5f, Math.Max(2, this.Width - 1.5f), Math.Max(2, this.Height - 1.5f));
            float radius = Dpi.S(6);

            Color fillTop, fillBot, borderColor, textColor;
            bool hasBorder = false;

            if (!this.Enabled)
            {
                fillTop = fillBot = p.IsDark ? Color.FromArgb(30, 38, 52) : Color.FromArgb(241, 245, 249);
                borderColor = p.IsDark ? Color.FromArgb(44, 55, 74) : Color.FromArgb(226, 232, 240);
                textColor = p.IsDark ? Color.FromArgb(100, 116, 139) : Color.FromArgb(148, 163, 184);
                hasBorder = true;
            }
            else if (Kind == ModernButtonKind.Primary)
            {
                Color baseC = _pressed ? p.AccentPress : (_hover ? p.AccentHover : p.Accent);
                fillTop = ControlPaint.Light(baseC, 0.08f);
                fillBot = baseC;
                borderColor = baseC;
                textColor = p.IsDark ? Color.FromArgb(10, 18, 28) : Color.White;
            }
            else if (Kind == ModernButtonKind.Success)
            {
                Color baseC = _pressed ? ControlPaint.Dark(p.SuccessHover, 0.08f) : (_hover ? p.SuccessHover : p.Success);
                fillTop = ControlPaint.Light(baseC, 0.08f);
                fillBot = baseC;
                borderColor = baseC;
                textColor = Color.White;
            }
            else if (Kind == ModernButtonKind.Danger)
            {
                Color baseC = _pressed ? ControlPaint.Dark(p.DangerHover, 0.08f) : (_hover ? p.DangerHover : p.Danger);
                fillTop = ControlPaint.Light(baseC, 0.06f);
                fillBot = baseC;
                borderColor = baseC;
                textColor = Color.White;
            }
            else if (Kind == ModernButtonKind.GhostDanger)
            {
                fillTop = fillBot = _pressed ? p.DangerSoft : (_hover ? p.DangerSoft : p.SecondaryBtnBg);
                borderColor = _hover ? p.Danger : p.SecondaryBtnBorder;
                textColor = p.Danger;
                hasBorder = true;
            }
            else
            {
                fillTop = fillBot = _pressed ? p.SecondaryBtnPress : (_hover ? p.SecondaryBtnHover : p.SecondaryBtnBg);
                borderColor = _hover ? p.Accent : p.SecondaryBtnBorder;
                textColor = p.TextPrimary;
                hasBorder = true;
            }

            if (fillTop == fillBot)
            {
                using (var b = new SolidBrush(fillTop))
                    GdiUtil.FillRoundRect(g, b, rect, radius);
            }
            else
            {
                using (var lg = new LinearGradientBrush(rect, fillTop, fillBot, LinearGradientMode.Vertical))
                    GdiUtil.FillRoundRect(g, lg, rect, radius);
            }

            if (hasBorder)
            {
                using (var pen = new Pen(borderColor, 1f))
                    GdiUtil.DrawRoundRect(g, pen, rect, radius);
            }

            TextRenderer.DrawText(
                g,
                this.Text,
                this.Font,
                this.ClientRectangle,
                textColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    public class CardPanel : Panel
    {
        private readonly Panel _body;
        private string _title = "";
        private string _subtitle = "";
        private int _headerHeight;

        public Panel Body { get { return _body; } }
        public string Title { get { return _title; } set { _title = value ?? ""; Invalidate(); } }
        public string Subtitle { get { return _subtitle; } set { _subtitle = value ?? ""; Invalidate(); } }

        public CardPanel(string title, string subtitle)
        {
            _title = title ?? "";
            _subtitle = subtitle ?? "";
            _headerHeight = Dpi.S(30);

            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.Dock = DockStyle.Fill;
            this.Margin = Dpi.Pad(0, 4, 0, 4);
            this.Padding = new Padding(Dpi.S(12), _headerHeight + Dpi.S(4), Dpi.S(12), Dpi.S(10));

            _body = new Panel();
            _body.Dock = DockStyle.Fill;
            _body.Tag = "cardbody";
            this.Controls.Add(_body);

            ApplyTheme();
        }

        public void ApplyTheme()
        {
            var p = UiTheme.Current;
            this.BackColor = p.WindowBg;
            _body.BackColor = p.CardBg;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = UiTheme.Current;

            Color bgOutside = this.Parent != null ? this.Parent.BackColor : p.WindowBg;
            using (var clearBrush = new SolidBrush(bgOutside))
                g.FillRectangle(clearBrush, this.ClientRectangle);

            float radius = Dpi.S(8);
            RectangleF shadowRect = new RectangleF(1f, 2f, Math.Max(4, this.Width - 2.5f), Math.Max(4, this.Height - 2.5f));
            using (var shBrush = new SolidBrush(p.CardShadow))
                GdiUtil.FillRoundRect(g, shBrush, shadowRect, radius);

            RectangleF cardRect = new RectangleF(0.5f, 0.5f, Math.Max(4, this.Width - 2f), Math.Max(4, this.Height - 3f));
            using (var cardBrush = new SolidBrush(p.CardBg))
                GdiUtil.FillRoundRect(g, cardBrush, cardRect, radius);
            using (var borderPen = new Pen(p.CardBorder, 1f))
                GdiUtil.DrawRoundRect(g, borderPen, cardRect, radius);

            // Accent pill on left of header
            int pillW = Math.Max(3, Dpi.S(3));
            int pillH = Dpi.S(13);
            int pillX = Dpi.S(12);
            int pillY = (_headerHeight - pillH) / 2 + Dpi.S(2);
            using (var accentBrush = new SolidBrush(p.Accent))
                GdiUtil.FillRoundRect(g, accentBrush, new RectangleF(pillX, pillY, pillW, pillH), pillW / 2f);

            using (var titleFont = new Font(this.Font.FontFamily, this.Font.Size, FontStyle.Bold))
            {
                int titleX = pillX + pillW + Dpi.S(8);
                Size titleSize = TextRenderer.MeasureText(_title, titleFont);
                var titleRect = new Rectangle(titleX, Dpi.S(2), Math.Min(titleSize.Width + Dpi.S(6), Math.Max(10, this.Width - titleX - Dpi.S(12))), _headerHeight);
                TextRenderer.DrawText(g, _title, titleFont, titleRect, p.TextPrimary,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);

                if (!string.IsNullOrEmpty(_subtitle))
                {
                    int subX = titleRect.Right + Dpi.S(6);
                    int subW = this.Width - subX - Dpi.S(12);
                    if (subW > Dpi.S(40))
                    {
                        using (var subFont = new Font(this.Font.FontFamily, Math.Max(8f, this.Font.Size - 0.5f), FontStyle.Regular))
                        {
                            var subRect = new Rectangle(subX, Dpi.S(2), subW, _headerHeight);
                            TextRenderer.DrawText(g, _subtitle, subFont, subRect, p.TextMuted,
                                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
                        }
                    }
                }
            }

            // Subtle divider line below card header
            int divY = _headerHeight + Dpi.S(1);
            using (var divPen = new Pen(p.TableGrid, 1f))
                g.DrawLine(divPen, Dpi.S(12), divY, this.Width - Dpi.S(12), divY);
        }
    }

    public class AppLogoBadge : Control
    {
        public AppLogoBadge()
        {
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            this.Size = Dpi.Sz(32, 32);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = UiTheme.Current;

            using (var bg = new SolidBrush(p.HeaderBg))
                g.FillRectangle(bg, this.ClientRectangle);

            RectangleF r = new RectangleF(1, 1, this.Width - 2.5f, this.Height - 2.5f);
            using (var lg = new LinearGradientBrush(r, Color.FromArgb(14, 165, 233), Color.FromArgb(79, 70, 229), LinearGradientMode.ForwardDiagonal))
            {
                GdiUtil.FillRoundRect(g, lg, r, Dpi.S(8));
            }

            // Paper-plane vector glyph
            float w = this.Width;
            float h = this.Height;
            PointF[] plane = new PointF[]
            {
                new PointF(w * 0.22f, h * 0.50f),
                new PointF(w * 0.77f, h * 0.27f),
                new PointF(w * 0.65f, h * 0.75f),
                new PointF(w * 0.48f, h * 0.61f),
                new PointF(w * 0.41f, h * 0.71f),
                new PointF(w * 0.40f, h * 0.56f)
            };
            using (var wb = new SolidBrush(Color.White))
                g.FillPolygon(wb, plane);
        }
    }

    public class StatusPillLabel : Control
    {
        private Color _dotColor = Color.FromArgb(16, 185, 129);
        private Color _pillBg = Color.FromArgb(220, 252, 231);
        private Color _pillFg = Color.FromArgb(21, 128, 61);
        private string _pillMode = "neutral"; // ok, warn, err, neutral

        public StatusPillLabel()
        {
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.Height = Dpi.S(26);
        }

        public void SetPill(string text, string mode)
        {
            this.Text = text ?? "";
            _pillMode = mode ?? "neutral";
            int w = TextRenderer.MeasureText(this.Text, this.Font).Width + Dpi.S(38);
            this.Width = Math.Max(Dpi.S(130), w);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = UiTheme.Current;

            Color parentBg = GdiUtil.ResolveOpaqueParentBg(this, p.HeaderBg);
            using (var clear = new SolidBrush(parentBg))
                g.FillRectangle(clear, this.ClientRectangle);

            if (_pillMode == "ok")
            {
                _dotColor = p.Success;
                _pillBg = p.SuccessSoft;
                _pillFg = p.IsDark ? Color.FromArgb(110, 231, 183) : Color.FromArgb(21, 128, 61);
            }
            else if (_pillMode == "warn")
            {
                _dotColor = p.Warn;
                _pillBg = p.WarnSoft;
                _pillFg = p.IsDark ? Color.FromArgb(253, 224, 71) : Color.FromArgb(161, 98, 7);
            }
            else if (_pillMode == "err")
            {
                _dotColor = p.Danger;
                _pillBg = p.DangerSoft;
                _pillFg = p.IsDark ? Color.FromArgb(252, 165, 165) : Color.FromArgb(185, 28, 28);
            }
            else
            {
                _dotColor = p.Accent;
                _pillBg = p.AccentSoft;
                _pillFg = p.IsDark ? p.Accent : Color.FromArgb(3, 105, 161);
            }

            RectangleF r = new RectangleF(0.5f, 1f, Math.Max(4, this.Width - 1.5f), Math.Max(4, this.Height - 2.5f));
            using (var bg = new SolidBrush(_pillBg))
                GdiUtil.FillRoundRect(g, bg, r, r.Height / 2f);

            float dotD = Dpi.S(7);
            float dotX = Dpi.S(10);
            float dotY = (this.Height - dotD) / 2f;
            using (var db = new SolidBrush(_dotColor))
                g.FillEllipse(db, dotX, dotY, dotD, dotD);

            var txtRect = new Rectangle((int)(dotX + dotD + Dpi.S(6)), 0, Math.Max(10, this.Width - (int)(dotX + dotD + Dpi.S(12))), this.Height);
            TextRenderer.DrawText(g, this.Text, this.Font, txtRect, _pillFg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
    }

    public class NavTabBar : Control
    {
        private readonly List<string> _items = new List<string>();
        private readonly List<Rectangle> _rects = new List<Rectangle>();
        private int _selectedIndex = 0;
        private int _hoverIndex = -1;

        public event EventHandler SelectedIndexChanged;

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                if (value < 0 || value >= _items.Count) return;
                if (_selectedIndex != value)
                {
                    _selectedIndex = value;
                    Invalidate();
                    if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
                }
            }
        }

        public int TabCount { get { return _items.Count; } }

        public NavTabBar()
        {
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.Height = Dpi.S(42);
            this.Dock = DockStyle.Fill;
            this.Cursor = Cursors.Hand;
        }

        public void AddTab(string title)
        {
            _items.Add(title);
            Invalidate();
        }

        public void ApplyTheme()
        {
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int idx = HitTest(e.Location);
            if (idx != _hoverIndex)
            {
                _hoverIndex = idx;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hoverIndex != -1)
            {
                _hoverIndex = -1;
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                int idx = HitTest(e.Location);
                if (idx >= 0) SelectedIndex = idx;
            }
            base.OnMouseDown(e);
        }

        private int HitTest(Point pt)
        {
            for (int i = 0; i < _rects.Count; i++)
            {
                if (_rects[i].Contains(pt)) return i;
            }
            return -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = UiTheme.Current;

            using (var bg = new SolidBrush(p.NavBg))
                g.FillRectangle(bg, this.ClientRectangle);

            // Bottom hairline separator
            using (var border = new Pen(p.HeaderBorder, 1f))
                g.DrawLine(border, 0, this.Height - 1, this.Width, this.Height - 1);

            _rects.Clear();
            int x = Dpi.S(12);
            int padX = Dpi.S(14);
            int itemH = this.Height - Dpi.S(10);
            int itemY = Dpi.S(5);

            using (var boldFont = new Font(this.Font.FontFamily, this.Font.Size, FontStyle.Bold))
            {
                for (int i = 0; i < _items.Count; i++)
                {
                    bool active = i == _selectedIndex;
                    bool hover = i == _hoverIndex;
                    string label = _items[i];
                    Size sz = TextRenderer.MeasureText(label, boldFont);
                    int w = sz.Width + padX * 2;
                    var r = new Rectangle(x, itemY, w, itemH);
                    _rects.Add(r);

                    if (active)
                    {
                        using (var ab = new SolidBrush(p.NavActiveBg))
                            GdiUtil.FillRoundRect(g, ab, new RectangleF(r.X, r.Y, r.Width, r.Height), Dpi.S(6));

                        // Active bottom indicator bar
                        int indW = Math.Max(Dpi.S(24), r.Width - Dpi.S(24));
                        int indH = Math.Max(2, Dpi.S(3));
                        var indRect = new RectangleF(r.X + (r.Width - indW) / 2f, this.Height - indH - 1, indW, indH);
                        using (var ib = new SolidBrush(p.Accent))
                            GdiUtil.FillRoundRect(g, ib, indRect, indH / 2f);
                    }
                    else if (hover)
                    {
                        using (var hb = new SolidBrush(p.NavHoverBg))
                            GdiUtil.FillRoundRect(g, hb, new RectangleF(r.X, r.Y, r.Width, r.Height), Dpi.S(6));
                    }

                    Color txtColor = active ? (p.IsDark ? p.Accent : Color.FromArgb(2, 132, 199)) : (hover ? p.TextPrimary : p.TextSecondary);
                    TextRenderer.DrawText(g, label, active ? boldFont : this.Font, r, txtColor,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

                    x += w + Dpi.S(6);
                }
            }
        }
    }
}
