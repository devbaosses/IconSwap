using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace IconSwap
{
    // Windows 11 dark theme values, on a true black background
    static class Theme
    {
        public static readonly Color Bg = Color.Black, Surface = Color.FromArgb(17, 17, 17), Hover = Color.FromArgb(24, 24, 24),
            Sel = Color.FromArgb(30, 30, 30), Line = Color.FromArgb(38, 38, 38), Control = Color.FromArgb(27, 27, 27),
            ControlHover = Color.FromArgb(34, 34, 34), Stroke = Color.FromArgb(48, 48, 48), Text = Color.White,
            Sub = Color.FromArgb(158, 158, 158), Dim = Color.FromArgb(96, 96, 96),
            Warn = Color.FromArgb(252, 225, 0), Err = Color.FromArgb(255, 153, 164);
        public static readonly Color Accent = ReadAccent();
        public static float S = 1f; // DPI scale

        // AccentPalette holds 8 RGBA shades; dark mode uses the second one (Light2) for fills
        static Color ReadAccent()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                {
                    var p = k == null ? null : k.GetValue("AccentPalette") as byte[];
                    if (p != null && p.Length >= 8) return Color.FromArgb(p[4], p[5], p[6]);
                }
            }
            catch { }
            return Color.FromArgb(76, 194, 255);
        }

        static string family, strong, display, glyphs;
        static string Pick(params string[] names)
        {
            foreach (var n in names) using (var t = new Font(n, 10f)) if (n.StartsWith(t.Name)) return t.Name;
            return "Segoe UI";
        }
        public static Font F(float size, FontStyle st = FontStyle.Regular)
        {
            if (family == null) family = Pick("Segoe UI Variable Text");
            return new Font(family, size, st);
        }
        public static Font Strong(float size)
        {
            if (strong == null) strong = Pick("Segoe UI Variable Text Semibold", "Segoe UI Semibold");
            return new Font(strong, size);
        }
        public static Font Title(float size)
        {
            if (display == null) display = Pick("Segoe UI Variable Display Semibold", "Segoe UI Semibold");
            return new Font(display, size);
        }
        public static Font Glyph(float size)
        {
            if (glyphs == null) glyphs = Pick("Segoe Fluent Icons", "Segoe MDL2 Assets");
            return new Font(glyphs, size);
        }
        public const string GlyphMore = "\uE712", GlyphSearch = "\uE721";
        public static int P(float v) { return (int)Math.Round(v * S); }
        public static int Ascent(Font f)
        {
            var fam = f.FontFamily;
            return (int)Math.Round(f.SizeInPoints * 96f * S / 72f * fam.GetCellAscent(f.Style) / fam.GetEmHeight(f.Style));
        }
        public static Color Blend(Color a, Color b, float t)
        {
            return Color.FromArgb((int)(a.R * t + b.R * (1 - t)), (int)(a.G * t + b.G * (1 - t)), (int)(a.B * t + b.B * (1 - t)));
        }
        // Windows 11 keyboard focus: a white ring just outside the control
        public static void FocusRing(Graphics g, RectangleF r, float rad)
        {
            using (var p = Round(r, rad)) using (var pen = new Pen(Text, P(2))) g.DrawPath(pen, p);
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath(); float d = rad * 2;
            if (d > r.Height) d = r.Height; if (d > r.Width) d = r.Width;
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        public static void DarkTitle(Form f)
        {
            try
            {
                int on = 1; DwmSetWindowAttribute(f.Handle, 20, ref on, 4);           // dark title bar
                int cap = ColorTranslator.ToWin32(Bg); DwmSetWindowAttribute(f.Handle, 35, ref cap, 4); // Win11 caption color
                int txt = ColorTranslator.ToWin32(Text); DwmSetWindowAttribute(f.Handle, 36, ref txt, 4);
                int border = ColorTranslator.ToWin32(Line); DwmSetWindowAttribute(f.Handle, 34, ref border, 4);
            }
            catch { }
        }
        // Rounded corners and a thin border from DWM, as Windows 11 menus have
        public static void RoundPopup(Control c)
        {
            try
            {
                int round = 2; DwmSetWindowAttribute(c.Handle, 33, ref round, 4);
                int border = ColorTranslator.ToWin32(Stroke); DwmSetWindowAttribute(c.Handle, 34, ref border, 4);
            }
            catch { }
        }

        [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr hdc, int x, int y, IntPtr icon, int cx, int cy, int step, IntPtr brush, int flags);
        public static void DrawHIcon(Graphics g, IntPtr h, int x, int y, int size)
        {
            if (h == IntPtr.Zero) return;
            // GetHdc drops the Graphics transform, so carry the offset over by hand
            using (var m = g.Transform) { x += (int)Math.Round(m.OffsetX); y += (int)Math.Round(m.OffsetY); }
            var hdc = g.GetHdc();
            try { DrawIconEx(hdc, x, y, h, size, size, 0, IntPtr.Zero, 3); } finally { g.ReleaseHdc(hdc); }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO { public IntPtr hIcon; public int iIcon; public uint attr; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string type; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO fi, uint size, uint flags);
        [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW")] static extern IntPtr SHGetFileInfo(IntPtr pidl, uint attr, ref SHFILEINFO fi, uint size, uint flags);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHParseDisplayName(string name, IntPtr bc, out IntPtr pidl, uint sfgao, out uint attrs);
        public static IntPtr ShellIcon(string path)
        {
            var fi = new SHFILEINFO();
            if (!path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)) { SHGetFileInfo(path, 0, ref fi, (uint)Marshal.SizeOf(fi), 0x100 /*SHGFI_ICON*/); return fi.hIcon; }
            IntPtr pidl; uint attrs;
            if (SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out attrs) != 0) return IntPtr.Zero;
            SHGetFileInfo(pidl, 0, ref fi, (uint)Marshal.SizeOf(fi), 0x100 | 0x8 /*SHGFI_ICON | SHGFI_PIDL*/);
            Marshal.FreeCoTaskMem(pidl);
            return fi.hIcon;
        }
        public static void Text2(Graphics g, string s, Font f, Rectangle r, Color fore, Color back, TextFormatFlags extra = 0)
        {
            TextRenderer.DrawText(g, s, f, r, fore, back, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.PreserveGraphicsTranslateTransform | extra);
        }
    }

    class FlatButton : Control
    {
        public bool Primary, Subtle; bool hover, down;
        public float Radius = 4;   // -1 draws a circle
        public FlatButton(string text, bool primary)
        {
            Text = text; Primary = primary;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
            TabStop = true; Font = Theme.F(10f);
            Cursor = Cursors.Hand; BackColor = Theme.Bg; AccessibleName = text; AccessibleRole = AccessibleRole.PushButton;
            Size = new Size(Math.Max(TextRenderer.MeasureText(text, Font).Width + Theme.P(24), Theme.P(96)), Theme.P(32));
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); Cursor = Enabled ? Cursors.Hand : Cursors.Default; base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnChangeUICues(UICuesEventArgs e) { Invalidate(); base.OnChangeUICues(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Space || k == Keys.Enter || base.IsInputKey(k); }
        protected override void OnKeyUp(KeyEventArgs e) { if ((e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) && Enabled) OnClick(EventArgs.Empty); base.OnKeyUp(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; if (BackColor.A == 255) g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color fill, fore, border;
            if (Subtle) { fill = down ? Theme.Control : hover ? Theme.ControlHover : BackColor; fore = Enabled ? Theme.Text : Theme.Dim; border = fill; }
            else if (!Enabled) { fill = Primary ? Theme.Sel : Theme.Surface; fore = Theme.Dim; border = fill; }
            else if (Primary) { fill = down ? Theme.Blend(Theme.Accent, Theme.Bg, 0.8f) : hover ? Theme.Blend(Theme.Accent, Theme.Bg, 0.9f) : Theme.Accent; fore = Color.Black; border = fill; }
            else { fill = down ? Theme.Surface : hover ? Theme.ControlHover : Theme.Control; fore = down ? Theme.Sub : Theme.Text; border = Theme.Stroke; }
            float rad = Radius < 0 ? (Math.Min(Width, Height) - 1.5f) / 2 : Theme.P(Radius);
            using (var p = Theme.Round(r, rad))
            using (var b = new SolidBrush(fill)) using (var pen = new Pen(border)) { g.FillPath(b, p); g.DrawPath(pen, p); }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            if (Focused && ShowFocusCues) Theme.FocusRing(g, new RectangleF(1, 1, Width - 3, Height - 3), rad);
        }
    }

    // Floating glass capsule like the iOS search field. The edit box sits out of view and only takes the
    // typing: a native edit can't be see-through, so the text and caret are drawn here
    class SearchPill : GlassBar
    {
        public readonly TextBox Input = new TextBox();
        public string Placeholder = "Search apps";
        public readonly FlatButton Menu;
        readonly Font glyph = Theme.Glyph(9f), font = Theme.F(10f);
        readonly System.Windows.Forms.Timer blink = new System.Windows.Forms.Timer { Interval = 530 };
        bool caretOn;
        public SearchPill(FlatButton menu)
        {
            Pill = true; Menu = menu; Cursor = Cursors.IBeam; Height = Theme.P(34);
            Input.BorderStyle = BorderStyle.None; Input.Location = new Point(0, -Theme.P(200)); Input.Width = Theme.P(200);
            Input.AccessibleName = "Search apps";
            Input.TextChanged += (s, e) => Restart();
            Input.KeyUp += (s, e) => Restart();
            Input.GotFocus += (s, e) => { Lit = true; Restart(); blink.Start(); };
            Input.LostFocus += (s, e) => { Lit = false; blink.Stop(); caretOn = false; Invalidate(); Menu.Invalidate(); };
            blink.Tick += (s, e) => { caretOn = !caretOn; Invalidate(TextArea); };
            Menu.BackColor = Color.Transparent; Menu.Radius = -1;
            Controls.Add(Input); Controls.Add(Menu);
            MouseDown += (s, e) => { Input.Focus(); Input.SelectionStart = Input.TextLength; Input.SelectionLength = 0; Restart(); };
        }
        void Restart() { caretOn = true; if (blink.Enabled) { blink.Stop(); blink.Start(); } Invalidate(); Menu.Invalidate(); }
        Rectangle TextArea { get { int x = Theme.P(36); return new Rectangle(x, 0, Math.Max(0, Menu.Left - x - Theme.P(4)), Height); } }
        protected override void OnResize(EventArgs e)
        {
            int m = (Height - Menu.Height) / 2;
            Menu.Location = new Point(Width - Menu.Width - m, m);
            base.OnResize(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            const TextFormatFlags F = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g, Theme.GlyphSearch, glyph, new Rectangle(Theme.P(13), 0, Theme.P(18), Height), Theme.Sub, F);
            var area = TextArea;
            string t = Input.Text;
            if (t == "") TextRenderer.DrawText(g, Placeholder, font, area, Theme.Sub, F);
            else
            {
                int start = Math.Min(Input.SelectionStart, t.Length), len = Math.Min(Input.SelectionLength, t.Length - start);
                if (len > 0 && Input.Focused)
                {
                    int x0 = area.X + Measure(g, t.Substring(0, start)), x1 = area.X + Measure(g, t.Substring(0, start + len));
                    using (var b = new SolidBrush(Color.FromArgb(110, Theme.Accent))) g.FillRectangle(b, x0, Height / 2 - Theme.P(9), x1 - x0, Theme.P(18));
                }
                g.SetClip(area);
                TextRenderer.DrawText(g, t, font, area, Theme.Text, F);
                g.ResetClip();
            }
            if (Input.Focused && caretOn && Input.SelectionLength == 0)
            {
                int cx = area.X + Measure(g, t.Substring(0, Math.Min(Input.SelectionStart, t.Length)));
                using (var b = new SolidBrush(Theme.Text)) g.FillRectangle(b, Math.Min(cx, area.Right - 1), Height / 2 - Theme.P(8), Math.Max(1, Theme.P(1.5f)), Theme.P(16));
            }
        }
        int Measure(Graphics g, string t) { return t == "" ? 0 : TextRenderer.MeasureText(g, t, font, new Size(int.MaxValue, Height), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width; }
        protected override void Dispose(bool disposing) { if (disposing) { blink.Dispose(); glyph.Dispose(); font.Dispose(); } base.Dispose(disposing); }
    }

    // Frosted bar over the list: what scrolls under it shows through, blurred and darkened
    class GlassBar : Panel
    {
        public ProgramList Under; public bool Pill;
        protected bool Lit;   // brighter edge, for a focused field
        public GlassBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (Under == null || Width <= 0 || Height <= 0) { g.Clear(Theme.Bg); return; }
            int f = Math.Max(3, Theme.P(6));
            using (var full = new Bitmap(Width, Height))
            using (var small = new Bitmap(Math.Max(1, Width / f), Math.Max(1, Height / f)))
            using (var wrap = new System.Drawing.Imaging.ImageAttributes())
            {
                using (var fg = Graphics.FromImage(full)) { fg.TranslateTransform(Under.Left - Left, Under.Top - Top); Under.Render(fg); }
                // Shrinking then stretching back is a cheap, smooth blur; both steps use the same pixel alignment so nothing shifts
                wrap.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY);
                using (var sg = Graphics.FromImage(small)) { sg.InterpolationMode = InterpolationMode.HighQualityBilinear; sg.PixelOffsetMode = PixelOffsetMode.HighQuality; sg.DrawImage(full, new Rectangle(0, 0, small.Width, small.Height), 0, 0, Width, Height, GraphicsUnit.Pixel, wrap); }
                if (Pill)
                {
                    // Around the capsule the list shows as it is, so the field floats over it
                    g.DrawImageUnscaled(full, 0, 0);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var path = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), (Height - 1.5f) / 2))
                    {
                        g.SetClip(path);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(small, new Rectangle(0, 0, Width, Height), 0, 0, small.Width, small.Height, GraphicsUnit.Pixel, wrap);
                        g.PixelOffsetMode = PixelOffsetMode.Default;
                        using (var tint = new SolidBrush(Color.FromArgb(60, 0, 0, 0))) g.FillRectangle(tint, 0, 0, Width, Height);
                        using (var milk = new SolidBrush(Color.FromArgb(18, 255, 255, 255))) g.FillRectangle(milk, 0, 0, Width, Height);
                        g.ResetClip();
                        // Light only on the rim, as on glass: bright along the top, fading down the sides, a softer catch at the bottom
                        using (var rim = new LinearGradientBrush(new Rectangle(0, 0, Width, Height), Color.White, Color.White, 90f))
                        {
                            int top = Lit ? 150 : 95;
                            rim.InterpolationColors = new ColorBlend
                            {
                                Colors = new[] { Color.FromArgb(top, 255, 255, 255), Color.FromArgb(14, 255, 255, 255), Color.FromArgb(14, 255, 255, 255), Color.FromArgb(top / 2, 255, 255, 255) },
                                Positions = new[] { 0f, 0.4f, 0.65f, 1f }
                            };
                            using (var pen = new Pen(rim, 1f)) g.DrawPath(pen, path);
                        }
                    }
                    return;
                }
                g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(small, new Rectangle(0, 0, Width, Height), 0, 0, small.Width, small.Height, GraphicsUnit.Pixel, wrap);
            }
            using (var tint = new SolidBrush(Color.FromArgb(105, 0, 0, 0))) g.FillRectangle(tint, 0, 0, Width, Height);
            using (var sheen = new SolidBrush(Color.FromArgb(8, 255, 255, 255))) g.FillRectangle(sheen, 0, 0, Width, Height);
            // The edge line only shows while something is underneath
            if (Under.ScrollPos < Under.MaxScroll - 0.5f) using (var pen = new Pen(Theme.Line)) g.DrawLine(pen, 0, 0, Width, 0);
        }
    }

    class Row { public Match M; public IntPtr Icon; public bool Running; }

    class ProgramList : Control
    {
        public List<Row> All = new List<Row>(), View = new List<Row>();
        int sel = -1, hover = -1, dropHover = -1; float scroll; bool dragThumb; float dragOffset;
        public event Action<Row> Activate; public event Action<Row, string> DropIco; public event Action SelectionChanged; public event Action<Row, Point> ContextRequested;
        Font fName = Theme.F(10.5f), fSub = Theme.F(9f), fHead = Theme.Strong(10.5f), fTag = Theme.F(8f);
        int H { get { return Theme.P(60); } }
        public int TopInset, BottomInset;   // covered by the glass bars; the list scrolls under them
        public int Version;                 // bumped when the rows change, so the bars know to repaint
        public float ScrollPos { get { return scroll; } }
        public float MaxScroll { get { return Math.Max(0, Content - Height); } }
        public int SelIndex { get { return sel; } }
        public event Action Painted;
        int HeadH { get { return Theme.P(40); } }
        int IconSize { get { return Theme.P(32); } }
        readonly List<float> tops = new List<float>();
        readonly List<KeyValuePair<float, string>> heads = new List<KeyValuePair<float, string>>();
        int changed;
        public string Empty = "";
        public bool ShowSystem;

        public ProgramList()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Bg; AllowDrop = true; TabStop = true;
        }

        public Row Selected { get { return sel >= 0 && sel < View.Count ? View[sel] : null; } }

        public void SetRows(List<Row> rows, string filter, string keepName)
        {
            foreach (var r in All) if (r.Icon != IntPtr.Zero) Native.DestroyIcon(r.Icon);
            All = rows; Version++; ApplyFilter(filter, keepName);
        }

        public void ApplyFilter(string q, string keepName = null)
        {
            var cur = keepName ?? (Selected != null ? Selected.M.Name : null);
            q = (q ?? "").Trim();
            View = (q == "" ? All.Where(r => ShowSystem || !r.M.IsSystem || r.M.Custom != null) : All.Where(r => r.M.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0 || (r.M.Proc ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0))
                .OrderBy(r => r.M.Custom == null ? 1 : 0).ToList();
            Arrange();
            sel = cur == null ? -1 : View.FindIndex(r => r.M.Name == cur);
            if (sel < 0 && q != "" && View.Count > 0) sel = 0;
            if (keepName == null) scroll = 0;
            Clamp(); if (sel >= 0) EnsureVisible(sel);
            Invalidate();
            if (SelectionChanged != null) SelectionChanged();
        }

        // Changed programs go first under their own heading, like a settings page section
        void Arrange()
        {
            tops.Clear(); heads.Clear();
            changed = View.Count(r => r.M.Custom != null);
            Version++;
            float y = TopInset + Theme.P(4);
            for (int i = 0; i < View.Count; i++)
            {
                if (changed > 0 && i == 0) { heads.Add(new KeyValuePair<float, string>(y, "Changed")); y += HeadH; }
                if (changed > 0 && i == changed) { heads.Add(new KeyValuePair<float, string>(y, "All programs")); y += HeadH; }
                tops.Add(y); y += H;
            }
            contentHeight = y + Theme.P(12) + BottomInset;
        }
        float contentHeight;
        float Content { get { return contentHeight; } }
        void Clamp() { scroll = Math.Max(0, Math.Min(scroll, Math.Max(0, Content - Height))); }
        int IndexAt(int y)
        {
            if (y < TopInset || y >= Height - BottomInset) return -1;
            float yy = y + scroll;
            for (int i = 0; i < tops.Count; i++) if (yy >= tops[i] && yy < tops[i] + H) return i;
            return -1;
        }
        void EnsureVisible(int i)
        {
            float top = tops[i] - ((changed > 0 && (i == 0 || i == changed)) ? HeadH : 0);
            if (top < scroll + TopInset) scroll = top - TopInset - Theme.P(4);
            else if (tops[i] + H > scroll + Height - BottomInset) scroll = tops[i] + H - Height + BottomInset + Theme.P(8);
            Clamp();
        }
        public void Step(int d) { if (View.Count == 0) return; sel = Math.Max(0, Math.Min(View.Count - 1, (sel < 0 ? (d > 0 ? -1 : View.Count) : sel) + d)); EnsureVisible(sel); Invalidate(); if (SelectionChanged != null) SelectionChanged(); }
        public void Fire() { if (Selected != null && Activate != null) Activate(Selected); }

        RectangleF Thumb()
        {
            if (Content <= Height) return RectangleF.Empty;
            float view = Height - TopInset - BottomInset;
            float th = Math.Max(Theme.P(36), view * Height / Content);
            float ty = TopInset + scroll / (Content - Height) * (view - th);
            return new RectangleF(Width - Theme.P(8), ty + Theme.P(2), Theme.P(3), th - Theme.P(4));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Render(e.Graphics);
            if (Painted != null) Painted();
        }


        // Grouped like iOS settings: one rounded block per section, rows split by a thin line
        public void Render(Graphics g)
        {
            g.Clear(Theme.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
            if (View.Count == 0)
            {
                Theme.Text2(g, Empty, fSub, new Rectangle(0, TopInset, Width, Math.Max(0, Height - TopInset - BottomInset)), Theme.Sub, Theme.Bg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }
            int left = Theme.P(16), right = Width - Theme.P(20);
            foreach (var h in heads)
            {
                int y = (int)(h.Key - scroll);
                if (y + HeadH < 0 || y > Height) continue;
                string n = h.Value == "Changed" ? changed.ToString() : (View.Count - changed).ToString();
                var hr = new Rectangle(left + Theme.P(4), y + HeadH - Theme.P(28), right - left, Theme.P(24));
                int w = TextRenderer.MeasureText(g, h.Value, fHead, hr.Size, TextFormatFlags.NoPadding).Width;
                Theme.Text2(g, h.Value, fHead, hr, Theme.Text, Theme.Bg, TextFormatFlags.NoPadding);
                // Different sizes: line the count up on the title's baseline, not on the box bottom
                int drop = Theme.Ascent(fHead) - Theme.Ascent(fSub);
                Theme.Text2(g, n, fSub, new Rectangle(hr.X + w + Theme.P(7), hr.Y + drop, Theme.P(60), hr.Height), Theme.Sub, Theme.Bg, TextFormatFlags.NoPadding);
            }
            var groups = changed > 0 && changed < View.Count ? new[] { 0, changed, View.Count } : new[] { 0, View.Count };
            for (int k = 0; k + 1 < groups.Length; k++)
            {
                int a = groups[k], b = groups[k + 1];
                var box = new RectangleF(left, tops[a] - scroll, right - left, tops[b - 1] + H - tops[a]);
                if (box.Bottom < 0 || box.Top > Height) continue;
                using (var path = Theme.Round(box, Theme.P(12)))
                {
                    using (var br = new SolidBrush(Theme.Control)) g.FillPath(br, path);
                    g.SetClip(path);
                    for (int i = a; i < b; i++)
                    {
                        int y = (int)(tops[i] - scroll);
                        if (y + H < 0 || y > Height) continue;
                        DrawRow(g, i, new RectangleF(left, y, right - left, H), i > a);
                    }
                    g.ResetClip();
                }
            }
            for (int i = 0; i < View.Count; i++)
            {
                if (i != sel || !Focused || !ShowFocusCues) continue;
                var rr = new RectangleF(left + Theme.P(2), tops[i] - scroll + Theme.P(2), right - left - Theme.P(4), H - Theme.P(4));
                Theme.FocusRing(g, rr, Theme.P(8));
            }
            var th = Thumb();
            if (!th.IsEmpty) using (var p = Theme.Round(th, Theme.P(1.5f))) using (var b = new SolidBrush(dragThumb ? Theme.Sub : Theme.Stroke)) g.FillPath(b, p);
        }

        void DrawRow(Graphics g, int i, RectangleF rr, bool line)
        {
            var row = View[i];
            Color bg = i == sel || i == dropHover ? Theme.Stroke : i == hover ? Theme.ControlHover : Theme.Control;
            if (bg != Theme.Control) using (var b = new SolidBrush(bg)) g.FillRectangle(b, rr);
            if (i == dropHover) using (var p = Theme.Round(new RectangleF(rr.X + Theme.P(2), rr.Y + Theme.P(2), rr.Width - Theme.P(4), rr.Height - Theme.P(4)), Theme.P(8))) using (var pen = new Pen(Theme.Accent, Theme.P(1.5f)) { DashStyle = DashStyle.Dash }) g.DrawPath(pen, p);
            if (i == sel)
            {
                var bar = new RectangleF(rr.X + Theme.P(4), rr.Y + (rr.Height - Theme.P(18)) / 2, Theme.P(3), Theme.P(18));
                using (var p = Theme.Round(bar, Theme.P(1.5f))) using (var b = new SolidBrush(Theme.Accent)) g.FillPath(b, p);
            }

            int ix = (int)rr.X + Theme.P(16), iy = (int)rr.Y + ((int)rr.Height - IconSize) / 2;
            if (row.Icon != IntPtr.Zero) Theme.DrawHIcon(g, row.Icon, ix, iy, IconSize);
            else using (var p = Theme.Round(new RectangleF(ix, iy, IconSize, IconSize), Theme.P(6))) using (var b = new SolidBrush(Theme.Line)) g.FillPath(b, p);

            int tx = ix + IconSize + Theme.P(14), tw = (int)rr.Right - tx - Theme.P(16);
            // The separator starts at the text, as in iOS lists
            if (line && i != sel && i - 1 != sel && i != hover && i - 1 != hover)
                using (var pen = new Pen(Theme.Line)) g.DrawLine(pen, tx, rr.Y, rr.Right, rr.Y);
            Theme.Text2(g, row.M.Name, fName, new Rectangle(tx, (int)rr.Y + Theme.P(9), tw, Theme.P(22)), Theme.Text, bg);
            // Where it shows up, one small tag per place
            int x = tx, y = (int)rr.Y + Theme.P(31), th = Theme.P(18);
            var tag = Theme.Blend(Color.White, bg, 0.09f);
            foreach (var name in Places(row))
            {
                int w = TextRenderer.MeasureText(g, name, fTag, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.P(14);
                if (x + w > tx + tw) break;
                using (var path = Theme.Round(new RectangleF(x, y, w, th), th / 2f)) using (var b = new SolidBrush(tag)) g.FillPath(b, path);
                Theme.Text2(g, name, fTag, new Rectangle(x, y, w, th), Theme.Sub, tag, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                x += w + Theme.P(5);
            }
        }

        static List<string> Places(Row row)
        {
            var m = row.M; var list = new List<string>();
            if (m.TrayExe != null && m.Links.Count == 0) list.Add("Tray");
            else if (m.Package != null && m.Links.Count == 0) list.Add("Store app");
            else
            {
                var places = m.Links.Select(l => Core.Place(l.Path)).ToList();
                if (places.Contains("Start menu")) list.Add("Start");
                if (places.Contains("Taskbar")) list.Add("Taskbar");
                if (places.Contains("Desktop")) list.Add("Desktop");
                if (row.Running && !string.IsNullOrEmpty(m.Proc)) list.Add("Tray");
            }
            return list;
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnChangeUICues(UICuesEventArgs e) { Invalidate(); base.OnChangeUICues(e); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragThumb)
            {
                var th = Thumb(); float track = Height - TopInset - BottomInset - th.Height;
                if (track > 0) { scroll = (e.Y - TopInset - dragOffset) / track * (Content - Height); Clamp(); Invalidate(); }
                return;
            }
            int h = IndexAt(e.Y); if (h != hover) { hover = h; Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { if (hover != -1) { hover = -1; Invalidate(); } base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            var th = Thumb();
            if (!th.IsEmpty && e.X >= Width - Theme.P(14))
            {
                dragThumb = true;
                dragOffset = th.Contains(th.X + 1, e.Y) ? e.Y - th.Y : th.Height / 2;
                OnMouseMove(e); return;
            }
            int i = IndexAt(e.Y);
            if (i != sel) { sel = i; Invalidate(); if (SelectionChanged != null) SelectionChanged(); }
            if (e.Button == MouseButtons.Right && i >= 0 && ContextRequested != null) ContextRequested(View[i], e.Location);
        }
        protected override void OnMouseUp(MouseEventArgs e) { if (dragThumb) { dragThumb = false; Invalidate(); } }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { if (e.Button == MouseButtons.Left && IndexAt(e.Y) >= 0 && IndexAt(e.Y) == sel) Fire(); }
        protected override void OnMouseWheel(MouseEventArgs e) { scroll -= e.Delta / 120f * H * 2; Clamp(); hover = IndexAt(e.Y); Invalidate(); }
        protected override void OnResize(EventArgs e) { Clamp(); base.OnResize(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || k == Keys.PageUp || k == Keys.PageDown || k == Keys.Home || k == Keys.End || k == Keys.Enter || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int page = Math.Max(1, (Height - TopInset - BottomInset) / H - 1);
            if (e.KeyCode == Keys.Down) Step(1); else if (e.KeyCode == Keys.Up) Step(-1);
            else if (e.KeyCode == Keys.PageDown) Step(page); else if (e.KeyCode == Keys.PageUp) Step(-page);
            else if (e.KeyCode == Keys.Home) Step(-View.Count); else if (e.KeyCode == Keys.End) Step(View.Count);
            else if (e.KeyCode == Keys.Enter) Fire();
            else base.OnKeyDown(e);
        }

        static string DroppedIco(DragEventArgs e)
        {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            return files != null && files.Length == 1 && files[0].EndsWith(".ico", StringComparison.OrdinalIgnoreCase) ? files[0] : null;
        }
        protected override void OnDragOver(DragEventArgs e)
        {
            var p = PointToClient(new Point(e.X, e.Y));
            int i = DroppedIco(e) != null ? IndexAt(p.Y) : -1;
            e.Effect = i >= 0 ? DragDropEffects.Copy : DragDropEffects.None;
            if (p.Y < TopInset + Theme.P(30)) { scroll -= Theme.P(12); Clamp(); } else if (p.Y > Height - BottomInset - Theme.P(30)) { scroll += Theme.P(12); Clamp(); }
            dropHover = i;
            Invalidate();
        }
        protected override void OnDragLeave(EventArgs e) { dropHover = -1; Invalidate(); }
        protected override void OnDragDrop(DragEventArgs e)
        {
            var ico = DroppedIco(e); int i = dropHover; dropHover = -1; Invalidate();
            if (ico != null && i >= 0 && i < View.Count)
            {
                sel = i; if (SelectionChanged != null) SelectionChanged();
                if (DropIco != null) { var row = View[i]; BeginInvoke((Action)(() => DropIco(row, ico))); }
            }
        }
    }

    class DarkRenderer : ToolStripRenderer
    {
        readonly Font check = Theme.Glyph(9f);
        public static void Style(ContextMenuStrip m)
        {
            m.Renderer = new DarkRenderer(); m.Font = Theme.F(9f); m.DropShadowEnabled = false;
            m.Padding = new Padding(0, Theme.P(4), 0, Theme.P(4));
            m.HandleCreated += (s, e) => Theme.RoundPopup(m);
            m.ItemAdded += (s, e) =>
            {
                if (e.Item is ToolStripMenuItem) e.Item.Padding = new Padding(0, Theme.P(2), Theme.P(4), Theme.P(2));
                else if (e.Item is ToolStripSeparator) { e.Item.AutoSize = false; e.Item.Height = Theme.P(9); }
            };
        }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(Theme.Control); }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(Theme.P(4), Theme.P(1), e.Item.Width - Theme.P(8), e.Item.Height - Theme.P(2));
            using (var p = Theme.Round(r, Theme.P(6))) using (var b = new SolidBrush(Theme.Stroke)) g.FillPath(b, p);
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Dim; base.OnRenderItemText(e); }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            TextRenderer.DrawText(e.Graphics, "\uE73E", check, e.ImageRectangle, Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (var pen = new Pen(Theme.Line)) e.Graphics.DrawLine(pen, Theme.P(12), y, e.Item.Width - Theme.P(12), y);
        }
    }

    class DarkDialog : Form
    {
        protected FlowLayoutPanel Body, Buttons;
        public DarkDialog(string title)
        {
            Text = title; BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.F(9.5f);
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false; ShowIcon = false;
            StartPosition = FormStartPosition.CenterParent; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            var outer = new TableLayoutPanel { ColumnCount = 1, RowCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, Padding = Padding.Empty, BackColor = Theme.Bg };
            Body = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Margin = Padding.Empty, Padding = new Padding(Theme.P(24), Theme.P(22), Theme.P(24), Theme.P(24)), BackColor = Theme.Bg };
            Buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, WrapContents = false, AutoSize = true, Margin = Padding.Empty, Padding = new Padding(0, 0, Theme.P(24), Theme.P(24)), BackColor = Theme.Bg, Dock = DockStyle.Fill };
            outer.Controls.Add(Body, 0, 0); outer.Controls.Add(Buttons, 0, 1);
            Controls.Add(outer);
            Body.MinimumSize = new Size(Theme.P(448), 0);
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitle(this); }

        public TextLine AddText(string text, Color color, float size = 9.5f, FontStyle st = FontStyle.Regular, int top = 4)
        {
            var font = st == FontStyle.Bold ? (size >= 12f ? Theme.Title(size + 3f) : Theme.Strong(size)) : Theme.F(size, st);
            var l = new TextLine(text, font, color, Theme.P(400)) { Margin = new Padding(0, Theme.P(top), 0, 0) };
            Body.Controls.Add(l); return l;
        }
        public FlatButton AddButton(string text, bool primary, DialogResult result)
        {
            var b = new FlatButton(text, primary) { Margin = new Padding(Theme.P(8), 0, 0, 0), BackColor = Theme.Bg };
            b.Click += (s, e) => { DialogResult = result; Close(); };
            Buttons.Controls.Add(b);
            if (primary) AcceptButtonHack = b;
            return b;
        }
        FlatButton AcceptButtonHack;
        protected override bool ProcessDialogKey(Keys k)
        {
            if (k == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            if (k == Keys.Enter && AcceptButtonHack != null && AcceptButtonHack.Enabled) { DialogResult = DialogResult.OK; Close(); return true; }
            return base.ProcessDialogKey(k);
        }

        public static void Message(IWin32Window owner, string title, string text, Color color)
        {
            using (var d = new DarkDialog(title))
            {
                d.AddText(title, Theme.Text, 12f, FontStyle.Bold, 0);
                d.AddText(text, color, 9.5f, FontStyle.Regular, 10);
                d.AddButton("OK", true, DialogResult.OK);
                d.ShowDialog(owner);
            }
        }
        public static bool Confirm(IWin32Window owner, string title, string text, string yes)
        {
            using (var d = new DarkDialog(title))
            {
                d.AddText(title, Theme.Text, 12f, FontStyle.Bold, 0);
                d.AddText(text, Theme.Sub, 9.5f, FontStyle.Regular, 10);
                d.AddButton(yes, true, DialogResult.OK);
                d.AddButton("Cancel", false, DialogResult.Cancel);
                return d.ShowDialog(owner) == DialogResult.OK;
            }
        }
    }

    // Text without GDI's side padding, so it lines up with the boxes around it
    class TextLine : Control
    {
        const TextFormatFlags Flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        readonly int max;
        public TextLine(string text, Font font, Color color, int max)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.max = max; Font = font; ForeColor = color; BackColor = Theme.Bg; AccessibleRole = AccessibleRole.StaticText;
            Text = text;
        }
        protected override void OnTextChanged(EventArgs e)
        {
            Size = TextRenderer.MeasureText(Text, Font, new Size(max, int.MaxValue), Flags);
            Invalidate(); base.OnTextChanged(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, BackColor, Flags);
        }
    }

    // Rounded block like a section of the program list; rows split by a line that starts at the text
    class Card : Panel
    {
        public Card()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Control;
        }
        public int Divider;
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Theme.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Theme.Round(new RectangleF(0, 0, Width, Height), Theme.P(12)))
            using (var b = new SolidBrush(Theme.Control)) g.FillPath(b, p);
            if (Divider > 0) using (var pen = new Pen(Theme.Line)) g.DrawLine(pen, Theme.P(16), Divider, Width, Divider);
        }
    }

    class PreviewStrip : Control
    {
        readonly List<int> sizes;
        static readonly string[] Names = { "Tray", "Taskbar", "Start", "Alt+Tab" };
        static readonly int[] Base = { 16, 24, 32, 48 };
        readonly int[] pxs = new int[4];
        readonly IntPtr[] icons = new IntPtr[4];
        public PreviewStrip(string ico, List<int> sizes)
        {
            this.sizes = sizes;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            double s = Native.Dpi() / 96.0;
            for (int i = 0; i < 4; i++) { pxs[i] = (int)Math.Round(Base[i] * s); icons[i] = Native.LoadIco(ico, pxs[i]); }
            bool problem = pxs.Any(px => !sizes.Contains(px));
            BackColor = Theme.Bg; Size = new Size(Theme.P(400), pxs.Max() + Theme.P(problem ? 64 : 48)); Margin = new Padding(0, Theme.P(18), 0, 0);
        }
        protected override void Dispose(bool disposing) { foreach (var h in icons) if (h != IntPtr.Zero) Native.DestroyIcon(h); base.Dispose(disposing); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Theme.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
            // Each tile hugs its icon, so the row reads as the real sizes from small to large
            int gap = Theme.P(14), pad = Theme.P(12), row = pxs.Max() + pad * 2, x = 0;
            using (var f = Theme.F(9f))
                for (int i = 0; i < 4; i++)
                {
                    int px = pxs[i], t = px + pad * 2;
                    var r = new RectangleF(x, row - t, t, t);
                    using (var p = Theme.Round(r, Theme.P(10))) using (var b = new SolidBrush(Theme.Control)) g.FillPath(b, p);
                    Theme.DrawHIcon(g, icons[i], x + pad, row - t + pad, px);
                    var label = new Rectangle(x - gap / 2, row + Theme.P(6), t + gap, Theme.P(18));
                    Theme.Text2(g, Names[i], f, label, Theme.Sub, Theme.Bg, TextFormatFlags.HorizontalCenter);
                    if (!sizes.Contains(px))
                    {
                        bool bigger = sizes.Any(v => v > px);
                        label.Offset(0, Theme.P(16));
                        Theme.Text2(g, bigger ? "Blurry" : "Pixelated", f, label, bigger ? Theme.Warn : Theme.Err, Theme.Bg, TextFormatFlags.HorizontalCenter);
                    }
                    x += t + gap;
                }
        }
    }

    class DarkCheck : Control
    {
        bool chk; public event EventHandler CheckedChanged;
        public bool Checked { get { return chk; } set { chk = value; Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); } }
        string hint; readonly Font hintFont = Theme.F(9f);
        public string Hint { get { return hint; } set { hint = value; Height = Theme.P(value == null ? 28 : 44); AccessibleDescription = value; Invalidate(); } }
        public DarkCheck(string text, bool on)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Text = text; chk = on; Font = Theme.F(10f); BackColor = Theme.Bg; Cursor = Cursors.Hand; TabStop = true;
            AccessibleName = text; AccessibleRole = AccessibleRole.CheckButton;
            Size = new Size(Theme.P(400), Theme.P(28));
        }
        protected override void OnClick(EventArgs e) { Focus(); Checked = !Checked; base.OnClick(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Space || base.IsInputKey(k); }
        protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.Space) Checked = !Checked; base.OnKeyUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            int sw = Theme.P(40), sh = Theme.P(22);
            var r = new RectangleF(Width - sw - 1, (Height - sh) / 2f, sw, sh);
            using (var p = Theme.Round(r, sh / 2f)) using (var b = new SolidBrush(chk ? Theme.Accent : Theme.Stroke)) g.FillPath(b, p);
            float k = sh - Theme.P(6);
            var knob = new RectangleF(chk ? r.Right - Theme.P(3) - k : r.X + Theme.P(3), r.Y + Theme.P(3), k, k);
            using (var b = new SolidBrush(chk ? Color.Black : Theme.Sub)) g.FillEllipse(b, knob);
            if (Focused && ShowFocusCues) Theme.FocusRing(g, r, sh / 2f);
            int tw = Width - sw - Theme.P(14);
            if (hint == null) Theme.Text2(g, Text, Font, new Rectangle(0, 0, tw, Height), Theme.Text, BackColor, TextFormatFlags.VerticalCenter);
            else
            {
                Theme.Text2(g, Text, Font, new Rectangle(0, Theme.P(3), tw, Theme.P(20)), Theme.Text, BackColor, TextFormatFlags.NoPadding);
                Theme.Text2(g, hint, hintFont, new Rectangle(0, Theme.P(24), tw, Theme.P(18)), Theme.Sub, BackColor, TextFormatFlags.NoPadding);
            }
        }
    }

    class ProcessPicker : DarkDialog
    {
        class Item { public string Name, Title; public bool Window; public override string ToString() { return Name; } }
        readonly ListBox box = new ListBox();
        readonly Font fItem = Theme.F(9.5f, FontStyle.Bold), fTitle = Theme.F(8.5f);
        public string Spec;

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);

        public ProcessPicker(string appName, string current) : base("Choose process")
        {
            AddText("Which process is " + appName + "?", Theme.Text, 12f, FontStyle.Bold, 0);
            AddText("Open the program first, then check its process: that one gets the new tray and window icon (and taskbar icon while it's open).", Theme.Sub, 9f, FontStyle.Regular, 6);
            box.DrawMode = DrawMode.OwnerDrawFixed; box.ItemHeight = Theme.P(34); box.BorderStyle = BorderStyle.None;
            box.BackColor = Theme.Control; box.ForeColor = Theme.Text; box.SelectionMode = SelectionMode.MultiSimple; box.IntegralHeight = false;
            // Inside a rounded block, like the other dialogs and the program list
            var card = new Card { Size = new Size(Theme.P(400), Theme.P(316)), Margin = new Padding(0, Theme.P(14), 0, 0) };
            box.Bounds = new Rectangle(0, Theme.P(8), Theme.P(400) - Theme.P(4), Theme.P(300));
            box.HandleCreated += (s, e) => SetWindowTheme(box.Handle, "DarkMode_Explorer", null);
            box.DrawItem += DrawItem;
            card.Controls.Add(box);
            Body.Controls.Add(card);

            var chosen = new HashSet<string>(ProcSpec.Items(current).Where(x => !x.StartsWith("dir:", StringComparison.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase);
            foreach (var it in Collect())
            {
                int i = box.Items.Add(it);
                if (chosen.Contains(it.Name)) box.SetSelected(i, true);
            }
            if (ProcSpec.Items(current).Any(x => x.StartsWith("dir:", StringComparison.OrdinalIgnoreCase)))
                AddText("Current: " + ProcSpec.Pretty(current) + " (kept if you check nothing)", Theme.Sub, 8.5f, FontStyle.Regular, 8);

            AddButton("Use selection", true, DialogResult.OK);
            AddButton("Cancel", false, DialogResult.Cancel);
            AddButton("None", false, DialogResult.Yes);
            FormClosing += (s, e) =>
            {
                if (DialogResult == DialogResult.Yes) { Spec = null; DialogResult = DialogResult.OK; }
                else if (DialogResult == DialogResult.OK)
                {
                    var sel = box.SelectedItems.Cast<Item>().Select(x => x.Name).ToList();
                    Spec = sel.Count > 0 ? ProcSpec.Join(sel) : current;
                }
            };
        }

        void DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var it = (Item)box.Items[e.Index];
            bool sel = box.GetSelected(e.Index);
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var bg = sel ? Theme.Stroke : Theme.Control;
            using (var b = new SolidBrush(bg)) g.FillRectangle(b, e.Bounds);
            int s = Theme.P(16); var r = new RectangleF(e.Bounds.X + Theme.P(12), e.Bounds.Y + (e.Bounds.Height - s) / 2f, s, s);
            using (var p = Theme.Round(r, Theme.P(4)))
            {
                if (sel) using (var b = new SolidBrush(Theme.Accent)) g.FillPath(b, p);
                else using (var pen = new Pen(Theme.Sub)) g.DrawPath(pen, p);
            }
            if (sel) using (var pen = new Pen(Color.Black, Theme.P(1.8f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new PointF(r.X + s * 0.25f, r.Y + s * 0.52f), new PointF(r.X + s * 0.43f, r.Y + s * 0.70f), new PointF(r.X + s * 0.76f, r.Y + s * 0.32f) });
            int x = (int)r.Right + Theme.P(10);
            Theme.Text2(g, it.Name + ".exe", fItem, new Rectangle(x, e.Bounds.Y, Theme.P(170), e.Bounds.Height), Theme.Text, bg, TextFormatFlags.VerticalCenter);
            Theme.Text2(g, it.Window ? it.Title : "no visible window", fTitle, new Rectangle(x + Theme.P(175), e.Bounds.Y, e.Bounds.Right - x - Theme.P(180), e.Bounds.Height), Theme.Sub, bg, TextFormatFlags.VerticalCenter);
        }

        protected override void Dispose(bool disposing) { if (disposing) { fItem.Dispose(); fTitle.Dispose(); } base.Dispose(disposing); }

        static List<Item> Collect()
        {
            int me = Process.GetCurrentProcess().Id;
            var names = new Dictionary<uint, string>();
            foreach (var p in Process.GetProcesses())
            {
                try { if (p.Id != me && Allowed((uint)p.Id, p.ProcessName)) names[(uint)p.Id] = p.ProcessName; }
                catch { }
                finally { p.Dispose(); }
            }
            var items = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
            Native.EnumWindows((h, l) =>
            {
                uint pid; string name;
                Native.GetWindowThreadProcessId(h, out pid);
                if (!names.TryGetValue(pid, out name) || items.ContainsKey(name) || !Native.IsAppWindow(h, false)) return true;
                var sb = new StringBuilder(256); Native.GetWindowText(h, sb, 256);
                if (sb.Length > 0) items[name] = new Item { Name = name, Title = sb.ToString(), Window = true };
                return true;
            }, IntPtr.Zero);
            var rest = names.Values.Where(n => !items.ContainsKey(n)).Distinct(StringComparer.OrdinalIgnoreCase).Select(n => new Item { Name = n });
            return items.Values.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).Concat(rest.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)).ToList();
        }

        static bool Allowed(uint pid, string name)
        {
            if (pid <= 4 || LiveIcons.IsForbidden(name) || name.StartsWith("IconSwap", StringComparison.OrdinalIgnoreCase)) return false;
            var path = ProcSpec.ImagePath(pid);
            return !string.IsNullOrEmpty(path) && !Shortcut.IsWindowsFile(path);
        }
    }

    class CheckDialog : DarkDialog
    {
        public string Spec; public bool Keep;
        public CheckDialog(Match m, string ico, IcoReport rep) : base("Change icon")
        {
            Spec = m.Proc; Keep = m.Custom != null ? m.Custom.Keep : true;
            AddText(m.Name, Theme.Text, 13f, FontStyle.Bold, 0);
            AddText(Path.GetFileName(ico), Theme.Sub, 9f, FontStyle.Regular, 2);
            if (!rep.Ok)
            {
                AddText("This .ico can't be used.", Theme.Err, 9.5f, FontStyle.Bold, 18);
                foreach (var x in rep.Errors) AddText(x, Theme.Err, 9f, FontStyle.Regular, 6);
                AddButton("Close", true, DialogResult.Cancel);
                return;
            }
            Body.Controls.Add(new PreviewStrip(ico, rep.Sizes));
            int pad = Theme.P(16), w = Theme.P(400);
            // Windows 11 warning InfoBar: one yellow glyph, the text itself stays neutral
            if (rep.Warnings.Count > 0)
            {
                var info = new Card { Width = w, Margin = new Padding(0, Theme.P(16), 0, 0) };
                var glyph = new TextLine("\uE7BA", Theme.Glyph(12f), Theme.Warn, w) { BackColor = Theme.Control, Location = new Point(pad, Theme.P(15)) };
                int x = pad + glyph.Width + Theme.P(12), tw = w - x - pad, y = Theme.P(14);
                info.Controls.Add(glyph);
                var lines = new List<TextLine> { new TextLine("Usable, with some issues", Theme.Strong(9.5f), Theme.Text, tw) };
                lines.AddRange(rep.Warnings.Select(t => new TextLine(t, Theme.F(9f), Theme.Text, tw)));
                if (rep.Tip != null) lines.Add(new TextLine(rep.Tip, Theme.F(9f), Theme.Sub, tw));
                foreach (var l in lines)
                {
                    l.BackColor = Theme.Control; l.Location = new Point(x, y); info.Controls.Add(l);
                    y = l.Bottom + Theme.P(6);
                }
                info.Height = y + Theme.P(8);
                Body.Controls.Add(info);
            }

            var card = new Card { Width = w, Margin = new Padding(0, Theme.P(20), 0, 0) };
            var head = new TextLine("Tray and window icon", Theme.F(10f), Theme.Text, w) { BackColor = Theme.Control };
            var pick = new FlatButton("Change", false) { BackColor = Theme.Control, AccessibleName = "Change process" };
            var procLine = new TextLine(ProcLine(), Theme.F(9f), Theme.Sub, w - pad * 3 - pick.Width) { BackColor = Theme.Control };
            var keep = new DarkCheck("Keep the program's own states", Keep) { BackColor = Theme.Control, Width = w - pad * 2, Hint = "Such as calls or notifications" };
            Action arrange = () =>
            {
                head.Location = new Point(pad, Theme.P(14));
                procLine.Location = new Point(pad, head.Bottom + Theme.P(3));
                int rowBottom = procLine.Bottom + Theme.P(14);
                pick.Location = new Point(w - pad - pick.Width, (rowBottom - pick.Height) / 2);
                card.Divider = rowBottom;
                keep.Location = new Point(pad, rowBottom + Theme.P(12));
                card.Height = keep.Bottom + Theme.P(12);
                card.Invalidate();
            };
            pick.Click += (s, e) =>
            {
                using (var pp = new ProcessPicker(m.Name, Spec))
                    if (pp.ShowDialog(this) == DialogResult.OK) { Spec = ProcSpec.Clean(pp.Spec); procLine.Text = ProcLine(); arrange(); }
            };
            keep.CheckedChanged += (s, e) => Keep = keep.Checked;
            card.Controls.Add(head); card.Controls.Add(procLine); card.Controls.Add(pick); card.Controls.Add(keep);
            arrange();
            Body.Controls.Add(card);
            AddButton("Apply", true, DialogResult.OK); AddButton("Cancel", false, DialogResult.Cancel);
        }

        string ProcLine()
        {
            return string.IsNullOrEmpty(Spec) ? "None: only shortcuts are changed (Start, pinned taskbar, desktop)." : "Applies to: " + ProcSpec.Pretty(Spec);
        }
    }

    class MainForm : Form
    {
        readonly ProgramList list = new ProgramList();
        readonly SearchPill box;
        readonly TextBox search;
        readonly FlatButton btnApply = new FlatButton("Change icon", true), btnRestore = new FlatButton("Restore", false), btnMenu = new FlatButton(Theme.GlyphMore, false) { Subtle = true };
        GlassBar footer;
        string statusText = ""; Color statusColor = Theme.Sub;
        readonly Font statusFont = Theme.F(9f);
        readonly ContextMenuStrip rowMenu = new ContextMenuStrip(), mainMenu = new ContextMenuStrip();
        bool busy;
        static string PrefsPath { get { return Path.Combine(Store.Root, "gui.txt"); } }


        public MainForm()
        {
            Text = "IconSwap"; BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.F(9.5f);
            StartPosition = FormStartPosition.CenterScreen; KeyPreview = true;
            ClientSize = new Size(Theme.P(460), Theme.P(660)); MinimumSize = new Size(Theme.P(380), Theme.P(420));
            try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            btnMenu.Font = Theme.Glyph(10f); btnMenu.Size = new Size(Theme.P(28), Theme.P(28)); btnMenu.AccessibleName = "More options";
            box = new SearchPill(btnMenu) { Under = list, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            search = box.Input;

            footer = new GlassBar { Under = list, Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            btnRestore.BackColor = btnApply.BackColor = Color.Transparent;
            footer.Controls.Add(btnRestore); footer.Controls.Add(btnApply);
            footer.Resize += (s, e) =>
            {
                btnApply.Location = new Point(footer.Width - btnApply.Width - Theme.P(20), (footer.Height - btnApply.Height) / 2);
                btnRestore.Location = new Point(btnApply.Left - btnRestore.Width - Theme.P(8), btnApply.Top);
            };
            // Drawn on the bar itself: a see-through Label over the glass paints a lighter patch
            footer.Paint += (s, e) => TextRenderer.DrawText(e.Graphics, statusText, statusFont,
                new Rectangle(Theme.P(20), 0, Math.Max(0, btnRestore.Left - Theme.P(28)), footer.Height), statusColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            Controls.Add(box); Controls.Add(footer); Controls.Add(list);
            // Set after the Resize handlers so the bars lay out their children
            box.Bounds = new Rectangle(Theme.P(16), Theme.P(10), ClientSize.Width - Theme.P(36), Theme.P(34));
            footer.Bounds = new Rectangle(0, ClientSize.Height - Theme.P(64), ClientSize.Width, Theme.P(64));
            list.TopInset = box.Bottom + Theme.P(6); list.BottomInset = footer.Height;
            // Repaint the glass only when what lies under it can have moved
            string under = null;
            list.Painted += () =>
            {
                var now = list.ScrollPos + "|" + list.Version + "|" + list.SelIndex + "|" + list.Height;
                if (now == under) return;
                under = now;
                box.Invalidate(); btnMenu.Invalidate(); footer.Invalidate(true);
            };
            box.TabIndex = 0; list.TabIndex = 1; footer.TabIndex = 2; btnRestore.TabIndex = 0; btnApply.TabIndex = 1;
            list.Dock = DockStyle.Fill; list.Empty = "Looking for programs...";

            DarkRenderer.Style(rowMenu); DarkRenderer.Style(mainMenu);
            var miChange = new ToolStripMenuItem("Change icon...", null, (s, e) => ChangeIcon(list.Selected, null));
            var miRestore = new ToolStripMenuItem("Restore original", null, (s, e) => RestoreRow(list.Selected));
            var miOpen = new ToolStripMenuItem("Open shortcut location", null, (s, e) => OpenLocation(list.Selected));
            rowMenu.Items.AddRange(new ToolStripItem[] { miChange, miRestore, new ToolStripSeparator(), miOpen });
            rowMenu.Opening += (s, e) => { miRestore.Enabled = list.Selected != null && list.Selected.M.Custom != null; };
            mainMenu.Items.Add("Refresh list", null, (s, e) => LoadPrograms(null));
            var miSys = new ToolStripMenuItem("Show built-in Windows programs") { CheckOnClick = true };
            miSys.CheckedChanged += (s, e) => { list.ShowSystem = miSys.Checked; list.ApplyFilter(search.Text); };
            mainMenu.Items.Add(miSys);
            mainMenu.Items.Add(new ToolStripSeparator());
            mainMenu.Items.Add("Restore all icons", null, (s, e) => RestoreAll());
            mainMenu.Items.Add("Open backups folder", null, (s, e) => { Directory.CreateDirectory(Store.Root); Process.Start("explorer.exe", "\"" + Store.Root + "\""); });
            mainMenu.Items.Add(new ToolStripSeparator());
            mainMenu.Items.Add("Undo all changes...", null, (s, e) => UninstallAll());

            btnMenu.Click += (s, e) => mainMenu.Show(btnMenu, new Point(btnMenu.Width - mainMenu.Width, btnMenu.Height + Theme.P(4)));
            btnApply.Click += (s, e) => ChangeIcon(list.Selected, null);
            btnRestore.Click += (s, e) => RestoreRow(list.Selected);
            list.Activate += r => ChangeIcon(r, null);
            list.DropIco += (r, ico) => ChangeIcon(r, ico);
            list.SelectionChanged += UpdateButtons;
            list.ContextRequested += (r, p) => rowMenu.Show(list, p);
            search.TextChanged += (s, e) => list.ApplyFilter(search.Text);
            search.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Down) { list.Step(1); e.Handled = true; }
                else if (e.KeyCode == Keys.Up) { list.Step(-1); e.Handled = true; }
                else if (e.KeyCode == Keys.Enter) { list.Fire(); e.Handled = e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Escape) { search.Text = ""; e.Handled = e.SuppressKeyPress = true; }
            };
            UpdateButtons();
            SetStatus("Double-click to change an icon", Theme.Sub);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e); Theme.DarkTitle(this);
        }
        protected override void OnShown(EventArgs e) { base.OnShown(e); LoadPrograms(null); list.Focus(); }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (!search.Focused && !char.IsControl(e.KeyChar) && !busy) { search.Focus(); search.Text += e.KeyChar; search.SelectionStart = search.Text.Length; e.Handled = true; }
            base.OnKeyPress(e);
        }

        void SetStatus(string text, Color c) { statusText = text; statusColor = c; footer.Invalidate(); }

        void UpdateButtons()
        {
            var r = list.Selected;
            btnApply.Enabled = r != null && !busy;
            btnRestore.Enabled = r != null && r.M.Custom != null && !busy;
        }

        void Busy(bool on, string text)
        {
            busy = on; UseWaitCursor = on; list.Enabled = !on; search.Enabled = !on; btnMenu.Enabled = !on;
            if (text != null) SetStatus(text, on ? Theme.Text : Theme.Sub);
            UpdateButtons();
        }

        static void Bg(Action work)
        {
            var t = new Thread(() => work()) { IsBackground = true };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }

        void LoadPrograms(string keepName)
        {
            list.Empty = "Looking for programs..."; list.Invalidate();
            int size = Theme.P(32);
            Bg(() =>
            {
                List<Row> rows;
                try
                {
                    rows = Core.Programs().Select(m => new Row { M = m, Running = ProcSpec.Pids(m.Proc).Count > 0 }).ToList();
                    foreach (var r in rows) r.Icon = LoadIcon(r.M, size);
                }
                catch (Exception ex) { rows = new List<Row>(); BeginInvoke((Action)(() => SetStatus("Error while looking for programs: " + ex.Message, Theme.Err))); }
                BeginInvoke((Action)(() =>
                {
                    list.Empty = "No matching programs.";
                    list.SetRows(rows, search.Text, keepName);
                    UpdateButtons();
                }));
            });
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, int[] ids, uint n, uint flags);
        static IntPtr ExtractAt(string file, int index, int size)
        {
            var h = new IntPtr[1]; var id = new int[1];
            return PrivateExtractIcons(file, index, size, size, h, id, 1, 0) == 1 ? h[0] : IntPtr.Zero;
        }

        static IntPtr LoadIcon(Match m, int size)
        {
            try
            {
                if (m.Custom != null && File.Exists(m.Custom.Icon)) { var h = Native.LoadIco(m.Custom.Icon, size); if (h != IntPtr.Zero) return h; }
                if (m.Package != null) return Theme.ShellIcon("shell:AppsFolder\\" + m.Package);
                if (m.Links.Count == 0) return m.TrayExe != null ? Theme.ShellIcon(m.TrayExe) : IntPtr.Zero;
                var best = Core.BestOf(m.Links);
                // Asking the shell for a shortcut's icon adds the arrow overlay, so read what the shortcut points at
                string file = Environment.ExpandEnvironmentVariables(best.Icon ?? "");
                int index = best.IconIndex;
                if (file == "" || !File.Exists(file)) { file = best.Kind == "lnk" ? best.Target : ""; index = 0; }
                if (file != "" && File.Exists(file))
                {
                    var h = file.EndsWith(".ico", StringComparison.OrdinalIgnoreCase) ? Native.LoadIco(file, size) : ExtractAt(file, index, size);
                    if (h != IntPtr.Zero) return h;
                    if (best.Icon == "" || file == best.Target) return Theme.ShellIcon(file);
                }
                return Theme.ShellIcon(best.Path);
            }
            catch { return IntPtr.Zero; }
        }

        string LastDir()
        {
            try { if (File.Exists(PrefsPath)) { var d = File.ReadAllText(PrefsPath).Trim(); if (Directory.Exists(d)) return d; } } catch { }
            return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        }

        void ChangeIcon(Row r, string ico)
        {
            if (r == null || busy) return;
            if (ico == null)
            {
                using (var dlg = new OpenFileDialog { Title = "Choose the icon for " + r.M.Name, Filter = "Icons (*.ico)|*.ico", InitialDirectory = LastDir() })
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    ico = dlg.FileName;
                }
            }
            try { Directory.CreateDirectory(Store.Root); File.WriteAllText(PrefsPath, Path.GetDirectoryName(ico)); } catch { }

            var rep = IcoChecker.Check(ico);
            var m = r.M; string name = m.Name;
            using (var d = new CheckDialog(m, ico, rep))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                m.Proc = d.Spec; m.Keep = d.Keep;
            }
            Busy(true, "Applying to " + name + "...");
            var errors = new List<string>();
            Bg(() =>
            {
                ApplyResult res = null; Exception err = null;
                Core.Log = (lvl, s) => { if (lvl == Lvl.Err) lock (errors) errors.Add(s); };
                try { res = Core.Apply(ico, m); } catch (Exception ex) { err = ex; }
                BeginInvoke((Action)(() =>
                {
                    Busy(false, null);
                    if (err != null) { SetStatus("Error: " + err.Message, Theme.Err); DarkDialog.Message(this, "Couldn't apply", err.Message, Theme.Err); }
                    else
                    {
                        var parts = new List<string>();
                        if (res.Ok > 0) parts.Add(m.Places);
                        if (res.Tray == 1) parts.Add("Tray");
                        string msg = name + " updated" + (parts.Count > 0 ? ": " + string.Join(", ", parts) : "");
                        if (res.Tray == 0) msg += "  (tray: when it opens)";
                        SetStatus(msg, Theme.Text);
                        if (errors.Count > 0) DarkDialog.Message(this, "Some shortcuts weren't changed", string.Join("\n", errors), Theme.Warn);
                    }
                    LoadPrograms(name);
                }));
            });
        }

        void RestoreRow(Row r)
        {
            if (r == null || r.M.Custom == null || busy) return;
            string name = r.M.Name, key = r.M.Custom.Name;
            Busy(true, "Restoring " + name + "...");
            Bg(() =>
            {
                string warn = null;
                Core.Log = (lvl, s) => { if (lvl == Lvl.Warn && warn == null) warn = s.Trim(); };
                Exception err = null;
                try { Core.Restore(key); } catch (Exception ex) { err = ex; }
                BeginInvoke((Action)(() =>
                {
                    Busy(false, null);
                    if (err != null) SetStatus("Error: " + err.Message, Theme.Err);
                    else if (warn != null) SetStatus(warn, Theme.Warn);
                    else SetStatus(name + " is back to its original icon", Theme.Text);
                    LoadPrograms(name);
                }));
            });
        }

        void RestoreAll()
        {
            if (busy || Store.Load().Count == 0) { SetStatus("No custom icons.", Theme.Sub); return; }
            if (!DarkDialog.Confirm(this, "Restore all", "All programs will go back to their original icon.", "Restore all")) return;
            Busy(true, "Restoring all...");
            Bg(() =>
            {
                string warn = null;
                Core.Log = (lvl, s) => { if (lvl == Lvl.Warn && warn == null) warn = s.Trim(); };
                try { Core.Restore(null); } catch { }
                BeginInvoke((Action)(() =>
                {
                    Busy(false, null);
                    if (warn != null) SetStatus(warn, Theme.Warn); else SetStatus("All icons restored", Theme.Text);
                    LoadPrograms(null);
                }));
            });
        }

        void UninstallAll()
        {
            if (busy) return;
            if (!DarkDialog.Confirm(this, "Undo all changes", "All icons go back to the original and everything IconSwap added is removed (background processes and data). The PC is left as it was.", "Undo all")) return;
            Busy(true, "Undoing all changes...");
            var warns = new List<string>();
            Bg(() =>
            {
                Core.Log = (lvl, s) => { if (lvl == Lvl.Warn || lvl == Lvl.Err) lock (warns) warns.Add(s.Trim()); };
                bool done = false;
                try { done = Core.Uninstall(); } catch (Exception ex) { warns.Add(ex.Message); }
                BeginInvoke((Action)(() =>
                {
                    if (!done)
                    {
                        Busy(false, "Couldn't undo all changes");
                        DarkDialog.Message(this, "Changes not undone", string.Join("\n", warns), Theme.Warn);
                        LoadPrograms(null);
                        return;
                    }
                    Busy(false, "All changes undone");
                    DarkDialog.Message(this, "All changes undone", "To remove IconSwap too, uninstall it from Settings > Apps, or delete its folder if you used the zip." + (warns.Count > 0 ? "\n\n" + string.Join("\n", warns) : ""), warns.Count > 0 ? Theme.Warn : Theme.Sub);
                    LoadPrograms(null);
                }));
            });
        }

        void OpenLocation(Row r)
        {
            if (r == null || r.M.Links.Count == 0) return;
            Process.Start("explorer.exe", "/select,\"" + Core.BestOf(r.M.Links).Path + "\"");
        }
    }

    static class GuiProgram
    {
        [STAThread]
        static void Main()
        {
            Native.DpiAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Theme.S = g.DpiX / 96f;
            // After an update, swap the background processes for the new ones
            if (Store.Load().Count > 0) new Thread(() => { try { Core.EnsureWatcher(); } catch { } }).Start();
            Application.Run(new MainForm());
        }
    }
}
