// IconSwap.exe - interfaz grafica minimalista en negro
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
    static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(10, 10, 10), Surface = Color.FromArgb(22, 22, 22),
            Sel = Color.FromArgb(36, 36, 36), Line = Color.FromArgb(44, 44, 44), Text = Color.FromArgb(236, 236, 236),
            Sub = Color.FromArgb(132, 132, 132), Dim = Color.FromArgb(82, 82, 82),
            Ok = Color.FromArgb(94, 214, 142), Warn = Color.FromArgb(232, 182, 80), Err = Color.FromArgb(242, 92, 92);
        public static float S = 1f; // escala DPI

        static string family;
        public static Font F(float size, FontStyle st = FontStyle.Regular)
        {
            if (family == null)
            {
                using (var t = new Font("Segoe UI Variable Text", 10f)) family = t.Name == "Segoe UI Variable Text" ? t.Name : "Segoe UI";
            }
            return new Font(family, size, st);
        }
        public static int P(float v) { return (int)Math.Round(v * S); }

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
                int on = 1; DwmSetWindowAttribute(f.Handle, 20, ref on, 4);           // barra de titulo oscura
                int cap = ColorTranslator.ToWin32(Bg); DwmSetWindowAttribute(f.Handle, 35, ref cap, 4); // mismo negro que el fondo (Win11)
                int txt = ColorTranslator.ToWin32(Text); DwmSetWindowAttribute(f.Handle, 36, ref txt, 4);
                int border = ColorTranslator.ToWin32(Line); DwmSetWindowAttribute(f.Handle, 34, ref border, 4);
            }
            catch { }
        }

        [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr hdc, int x, int y, IntPtr icon, int cx, int cy, int step, IntPtr brush, int flags);
        public static void DrawHIcon(Graphics g, IntPtr h, int x, int y, int size)
        {
            if (h == IntPtr.Zero) return;
            var hdc = g.GetHdc();
            try { DrawIconEx(hdc, x, y, h, size, size, 0, IntPtr.Zero, 3); } finally { g.ReleaseHdc(hdc); }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO { public IntPtr hIcon; public int iIcon; public uint attr; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string type; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO fi, uint size, uint flags);
        [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW")] static extern IntPtr SHGetFileInfo(IntPtr pidl, uint attr, ref SHFILEINFO fi, uint size, uint flags);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHParseDisplayName(string name, IntPtr bc, out IntPtr pidl, uint sfgao, out uint attrs);
        // Rutas normales o del shell (shell:AppsFolder\ID para apps de la Store)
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
            TextRenderer.DrawText(g, s, f, r, fore, back, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | extra);
        }
    }

    class FlatButton : Control
    {
        public bool Primary; bool hover, down;
        public FlatButton(string text, bool primary)
        {
            Text = text; Primary = primary;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Font = Theme.F(9.5f, primary ? FontStyle.Bold : FontStyle.Regular);
            Cursor = Cursors.Hand; BackColor = Theme.Bg;
            Size = new Size(TextRenderer.MeasureText(text, Font).Width + Theme.P(36), Theme.P(36));
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); Cursor = Enabled ? Cursors.Hand : Cursors.Default; base.OnEnabledChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color fill, fore, border;
            if (!Enabled) { fill = BackColor; fore = Theme.Dim; border = Color.FromArgb(30, 30, 30); }
            else if (Primary) { fill = down ? Color.FromArgb(200, 200, 200) : hover ? Color.White : Theme.Text; fore = Color.Black; border = fill; }
            else { fill = down ? Theme.Sel : hover ? Theme.Surface : BackColor; fore = Theme.Text; border = Theme.Line; }
            using (var p = Theme.Round(r, Theme.P(8)))
            using (var b = new SolidBrush(fill)) using (var pen = new Pen(border)) { g.FillPath(b, p); g.DrawPath(pen, p); }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    class RoundPanel : Panel
    {
        public RoundPanel() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); BackColor = Theme.Bg; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Theme.P(9)))
            using (var b = new SolidBrush(Theme.Surface)) g.FillPath(b, p);
            // lupa
            float cx = Theme.P(18), cy = Height / 2f - Theme.P(1), rad = Theme.P(5);
            using (var pen = new Pen(Theme.Sub, Theme.P(1.6f))) { g.DrawEllipse(pen, cx - rad, cy - rad, rad * 2, rad * 2); g.DrawLine(pen, cx + rad * 0.7f, cy + rad * 0.7f, cx + rad * 1.6f, cy + rad * 1.6f); }
        }
    }

    class Row { public Match M; public IntPtr Icon; public bool Running; }

    class ProgramList : Control
    {
        public List<Row> All = new List<Row>(), View = new List<Row>();
        int sel = -1, hover = -1, dropHover = -1; float scroll; bool dragThumb; float dragOffset;
        public event Action<Row> Activate; public event Action<Row, string> DropIco; public event Action SelectionChanged; public event Action<Row, Point> ContextRequested;
        Font fName = Theme.F(10.5f), fSub = Theme.F(8.5f), fTag = Theme.F(8f);
        int H { get { return Theme.P(58); } }
        int IconSize { get { return Theme.P(32); } }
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
            All = rows; ApplyFilter(filter, keepName);
        }

        public void ApplyFilter(string q, string keepName = null)
        {
            var cur = keepName ?? (Selected != null ? Selected.M.Name : null);
            q = (q ?? "").Trim();
            View = q == "" ? All.Where(r => ShowSystem || !r.M.IsSystem || r.M.Custom != null).ToList() : All.Where(r => r.M.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0 || (r.M.Proc ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            sel = cur == null ? -1 : View.FindIndex(r => r.M.Name == cur);
            if (sel < 0 && q != "" && View.Count > 0) sel = 0;
            if (keepName == null) scroll = 0;
            Clamp(); if (sel >= 0) EnsureVisible(sel);
            Invalidate();
            if (SelectionChanged != null) SelectionChanged();
        }

        float Content { get { return View.Count * H + Theme.P(8); } }
        void Clamp() { scroll = Math.Max(0, Math.Min(scroll, Math.Max(0, Content - Height))); }
        int IndexAt(int y) { int i = (int)((y + scroll - Theme.P(4)) / H); return i >= 0 && i < View.Count && y >= 0 && y < Height ? i : -1; }
        void EnsureVisible(int i) { float top = i * H + Theme.P(4); if (top < scroll) scroll = top - Theme.P(4); else if (top + H > scroll + Height) scroll = top + H - Height + Theme.P(4); Clamp(); }
        public void Step(int d) { if (View.Count == 0) return; sel = Math.Max(0, Math.Min(View.Count - 1, (sel < 0 ? (d > 0 ? -1 : View.Count) : sel) + d)); EnsureVisible(sel); Invalidate(); if (SelectionChanged != null) SelectionChanged(); }
        public void Fire() { if (Selected != null && Activate != null) Activate(Selected); }

        RectangleF Thumb()
        {
            if (Content <= Height) return RectangleF.Empty;
            float th = Math.Max(Theme.P(36), Height * Height / Content);
            float ty = scroll / (Content - Height) * (Height - th);
            return new RectangleF(Width - Theme.P(7), ty, Theme.P(4), th);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Theme.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
            if (View.Count == 0)
            {
                Theme.Text2(g, Empty, fSub, ClientRectangle, Theme.Sub, Theme.Bg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }
            int first = Math.Max(0, (int)(scroll / H) - 1);
            for (int i = first; i < View.Count; i++)
            {
                int y = (int)(i * H - scroll) + Theme.P(4);
                if (y > Height) break;
                var row = View[i];
                var rr = new RectangleF(Theme.P(10), y + 1, Width - Theme.P(26), H - 2);
                Color bg = Theme.Bg;
                if (i == dropHover || i == sel) bg = Theme.Sel; else if (i == hover) bg = Theme.Surface;
                if (bg != Theme.Bg) using (var p = Theme.Round(rr, Theme.P(10))) using (var b = new SolidBrush(bg)) g.FillPath(b, p);
                if (i == dropHover) using (var p = Theme.Round(rr, Theme.P(10))) using (var pen = new Pen(Theme.Text, Theme.P(1.2f)) { DashStyle = DashStyle.Dash }) g.DrawPath(pen, p);

                int ix = (int)rr.X + Theme.P(12), iy = y + (H - IconSize) / 2;
                if (row.Icon != IntPtr.Zero) Theme.DrawHIcon(g, row.Icon, ix, iy, IconSize);
                else using (var p = Theme.Round(new RectangleF(ix, iy, IconSize, IconSize), Theme.P(8))) using (var b = new SolidBrush(Theme.Line)) g.FillPath(b, p);

                int tx = ix + IconSize + Theme.P(14);
                int tagW = 0;
                if (row.M.Custom != null)
                {
                    string tag = "custom";
                    var sz = TextRenderer.MeasureText(tag, fTag);
                    tagW = sz.Width + Theme.P(22);
                    var tr = new RectangleF(rr.Right - tagW - Theme.P(10), y + (H - Theme.P(22)) / 2f, tagW, Theme.P(22));
                    using (var p = Theme.Round(tr, Theme.P(11))) using (var pen = new Pen(Theme.Line)) g.DrawPath(pen, p);
                    using (var b = new SolidBrush(Theme.Text)) g.FillEllipse(b, tr.X + Theme.P(9), tr.Y + tr.Height / 2 - Theme.P(2.5f), Theme.P(5), Theme.P(5));
                    Theme.Text2(g, tag, fTag, new Rectangle((int)tr.X + Theme.P(17), (int)tr.Y, (int)tr.Width - Theme.P(17), (int)tr.Height), Theme.Sub, bg, TextFormatFlags.VerticalCenter);
                }
                int tw = (int)rr.Right - tx - tagW - Theme.P(16);
                Theme.Text2(g, row.M.Name, fName, new Rectangle(tx, y + Theme.P(10), tw, Theme.P(22)), Theme.Text, bg);
                string sub = row.M.Places;
                if (row.Running && !string.IsNullOrEmpty(row.M.Proc) && row.M.TrayExe == null) sub += (sub == "" ? "" : "  ·  ") + "Tray";
                else if (row.Running && row.M.TrayExe != null) sub += "  ·  open";
                Theme.Text2(g, sub, fSub, new Rectangle(tx, y + Theme.P(32), tw, Theme.P(18)), Theme.Sub, bg);
            }
            var th = Thumb();
            if (!th.IsEmpty) using (var p = Theme.Round(th, Theme.P(2))) using (var b = new SolidBrush(dragThumb ? Theme.Sub : Theme.Line)) g.FillPath(b, p);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragThumb)
            {
                var th = Thumb(); float track = Height - th.Height;
                if (track > 0) { scroll = (e.Y - dragOffset) / track * (Content - Height); Clamp(); Invalidate(); }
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
            int page = Math.Max(1, Height / H - 1);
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
            if (p.Y < Theme.P(30)) { scroll -= Theme.P(12); Clamp(); } else if (p.Y > Height - Theme.P(30)) { scroll += Theme.P(12); Clamp(); }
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

    class DarkColors : ProfessionalColorTable
    {
        public override Color MenuItemSelected { get { return Theme.Sel; } }
        public override Color MenuItemBorder { get { return Theme.Sel; } }
        public override Color MenuBorder { get { return Theme.Line; } }
        public override Color ToolStripDropDownBackground { get { return Theme.Surface; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Surface; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Surface; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Surface; } }
        public override Color SeparatorDark { get { return Theme.Line; } }
        public override Color SeparatorLight { get { return Theme.Surface; } }
    }
    class DarkRenderer : ToolStripProfessionalRenderer
    {
        public DarkRenderer() : base(new DarkColors()) { RoundedEdges = false; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Dim; base.OnRenderItemText(e); }
    }

    class DarkDialog : Form
    {
        protected FlowLayoutPanel Body, Buttons;
        public DarkDialog(string title)
        {
            Text = title; BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.F(9.5f);
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false; ShowIcon = false;
            StartPosition = FormStartPosition.CenterParent; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            var outer = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Padding = new Padding(Theme.P(24), Theme.P(20), Theme.P(24), Theme.P(18)), BackColor = Theme.Bg };
            Body = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Margin = Padding.Empty, BackColor = Theme.Bg };
            Buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, WrapContents = false, AutoSize = true, Margin = new Padding(0, Theme.P(18), 0, 0), BackColor = Theme.Bg, Anchor = AnchorStyles.Right };
            outer.Controls.Add(Body); outer.Controls.Add(Buttons);
            Controls.Add(outer);
            Buttons.MinimumSize = new Size(Theme.P(400), 0);
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitle(this); }

        public Label AddText(string text, Color color, float size = 9.5f, FontStyle st = FontStyle.Regular, int top = 4)
        {
            var l = new Label { Text = text, ForeColor = color, Font = Theme.F(size, st), AutoSize = true, MaximumSize = new Size(Theme.P(400), 0), Margin = new Padding(0, Theme.P(top), 0, 0), BackColor = Theme.Bg, UseMnemonic = false };
            Body.Controls.Add(l); return l;
        }
        public FlatButton AddButton(string text, bool primary, DialogResult result)
        {
            var b = new FlatButton(text, primary) { Margin = new Padding(Theme.P(8), 0, 0, 0) };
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

    // Vista previa: como se vera en cada lugar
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
            BackColor = Theme.Bg; Size = new Size(Theme.P(400), Theme.P(108)); Margin = new Padding(0, Theme.P(16), 0, 0);
            double s = Native.Dpi() / 96.0;
            for (int i = 0; i < 4; i++) { pxs[i] = (int)Math.Round(Base[i] * s); icons[i] = Native.LoadIco(ico, pxs[i]); }
        }
        protected override void Dispose(bool disposing) { foreach (var h in icons) if (h != IntPtr.Zero) Native.DestroyIcon(h); base.Dispose(disposing); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Theme.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
            int gap = Theme.P(8), w = (Width - gap * 3) / 4;
            using (var f = Theme.F(8.5f)) using (var fb = Theme.F(8f))
                for (int i = 0; i < 4; i++)
                {
                    int px = pxs[i];
                    var r = new RectangleF(i * (w + gap), 0, w, Theme.P(72));
                    using (var p = Theme.Round(r, Theme.P(10))) using (var b = new SolidBrush(Theme.Surface)) g.FillPath(b, p);
                    Theme.DrawHIcon(g, icons[i], (int)(r.X + (w - px) / 2), (int)(r.Y + (r.Height - px) / 2), px);
                    Color c; string mark;
                    if (sizes.Contains(px)) { c = Theme.Ok; mark = "exact"; }
                    else if (sizes.Any(x => x > px)) { c = Theme.Warn; mark = "scaled down"; }
                    else { c = Theme.Err; mark = "pixelated"; }
                    Theme.Text2(g, Names[i] + "  " + px + "px", f, new Rectangle((int)r.X, Theme.P(76), w, Theme.P(16)), Theme.Text, Theme.Bg, TextFormatFlags.HorizontalCenter);
                    Theme.Text2(g, mark, fb, new Rectangle((int)r.X, Theme.P(92), w, Theme.P(16)), c, Theme.Bg, TextFormatFlags.HorizontalCenter);
                }
        }
    }

    class DarkCheck : Control
    {
        bool chk; public event EventHandler CheckedChanged;
        public bool Checked { get { return chk; } set { chk = value; Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); } }
        public DarkCheck(string text, bool on)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Text = text; chk = on; Font = Theme.F(9f); BackColor = Theme.Bg; Cursor = Cursors.Hand;
            Size = new Size(Theme.P(400), Theme.P(24));
        }
        protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            int s = Theme.P(16); var r = new RectangleF(1, (Height - s) / 2f, s, s);
            using (var p = Theme.Round(r, Theme.P(4)))
            {
                if (chk) using (var b = new SolidBrush(Theme.Text)) g.FillPath(b, p);
                else using (var pen = new Pen(Theme.Sub, Theme.P(1.2f))) g.DrawPath(pen, p);
            }
            if (chk) using (var pen = new Pen(Color.Black, Theme.P(2f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new PointF(r.X + s * 0.25f, r.Y + s * 0.52f), new PointF(r.X + s * 0.43f, r.Y + s * 0.70f), new PointF(r.X + s * 0.76f, r.Y + s * 0.32f) });
            Theme.Text2(g, Text, Font, new Rectangle(s + Theme.P(10), 0, Width - s - Theme.P(10), Height), Theme.Text, BackColor, TextFormatFlags.VerticalCenter);
        }
    }

    // Elegir proceso (para lanzadores o programas raros)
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
            box.BackColor = Theme.Surface; box.ForeColor = Theme.Text; box.SelectionMode = SelectionMode.MultiSimple; box.IntegralHeight = false;
            box.Size = new Size(Theme.P(400), Theme.P(300)); box.Margin = new Padding(0, Theme.P(14), 0, 0);
            box.HandleCreated += (s, e) => SetWindowTheme(box.Handle, "DarkMode_Explorer", null);
            box.DrawItem += DrawItem;
            Body.Controls.Add(box);

            var chosen = new HashSet<string>(ProcSpec.Items(current).Where(x => !x.StartsWith("dir:", StringComparison.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase);
            foreach (var it in Collect())
            {
                int i = box.Items.Add(it);
                if (chosen.Contains(it.Name)) box.SetSelected(i, true);
            }
            if (ProcSpec.Items(current).Any(x => x.StartsWith("dir:", StringComparison.OrdinalIgnoreCase)))
                AddText("Current: " + ProcSpec.Pretty(current) + " (kept if you check nothing)", Theme.Dim, 8.5f, FontStyle.Regular, 8);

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
            var bg = sel ? Theme.Sel : Theme.Surface;
            using (var b = new SolidBrush(bg)) g.FillRectangle(b, e.Bounds);
            int s = Theme.P(14); var r = new RectangleF(e.Bounds.X + Theme.P(10), e.Bounds.Y + (e.Bounds.Height - s) / 2f, s, s);
            using (var p = Theme.Round(r, Theme.P(3)))
            {
                if (sel) using (var b = new SolidBrush(Theme.Text)) g.FillPath(b, p);
                else using (var pen = new Pen(Theme.Dim)) g.DrawPath(pen, p);
            }
            int x = (int)r.Right + Theme.P(10);
            Theme.Text2(g, it.Name + ".exe", fItem, new Rectangle(x, e.Bounds.Y, Theme.P(170), e.Bounds.Height), Theme.Text, bg, TextFormatFlags.VerticalCenter);
            Theme.Text2(g, it.Window ? it.Title : "no visible window", fTitle, new Rectangle(x + Theme.P(175), e.Bounds.Y, e.Bounds.Right - x - Theme.P(180), e.Bounds.Height), it.Window ? Theme.Sub : Theme.Dim, bg, TextFormatFlags.VerticalCenter);
        }

        protected override void Dispose(bool disposing) { if (disposing) { fItem.Dispose(); fTitle.Dispose(); } base.Dispose(disposing); }

        // Procesos permitidos: primero los que tienen ventana (con su titulo), luego el resto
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
            if (rep.Ok)
            {
                Body.Controls.Add(new PreviewStrip(ico, rep.Sizes));
                AddText("Contains: " + string.Join(" · ", rep.Sizes) + " px", Theme.Sub, 8.5f, FontStyle.Regular, 10);
            }
            if (rep.Ok && rep.Warnings.Count == 0) AddText("Perfect. It will look sharp everywhere.", Theme.Ok, 9.5f, FontStyle.Bold, 14);
            else if (rep.Ok) AddText("Usable, but note:", Theme.Warn, 9.5f, FontStyle.Bold, 14);
            else AddText("This .ico can't be used.", Theme.Err, 9.5f, FontStyle.Bold, 14);
            foreach (var x in rep.Errors) AddText("•  " + x, Theme.Err, 9f, FontStyle.Regular, 6);
            foreach (var x in rep.Warnings) AddText("•  " + x, Theme.Warn, 9f, FontStyle.Regular, 6);
            if (rep.Ok && rep.Tip != null) AddText(rep.Tip, Theme.Dim, 8.5f, FontStyle.Regular, 10);

            if (rep.Ok)
            {
                AddText("Tray and window", Theme.Text, 9.5f, FontStyle.Bold, 18);
                var procLabel = AddText(ProcLine(), Theme.Sub, 9f, FontStyle.Regular, 4);
                var pick = new FlatButton("Choose process", false) { Margin = new Padding(0, Theme.P(8), 0, 0) };
                pick.Font = Theme.F(9f); pick.Size = new Size(TextRenderer.MeasureText(pick.Text, pick.Font).Width + Theme.P(28), Theme.P(30));
                pick.Click += (s, e) =>
                {
                    using (var pp = new ProcessPicker(m.Name, Spec))
                        if (pp.ShowDialog(this) == DialogResult.OK) { Spec = ProcSpec.Clean(pp.Spec); procLabel.Text = ProcLine(); }
                };
                Body.Controls.Add(pick);
                var keep = new DarkCheck("Keep the program's own states (calls, notifications)", Keep) { Margin = new Padding(0, Theme.P(12), 0, 0) };
                keep.CheckedChanged += (s, e) => Keep = keep.Checked;
                Body.Controls.Add(keep);
                AddButton("Apply", true, DialogResult.OK); AddButton("Cancel", false, DialogResult.Cancel);
            }
            else AddButton("Close", true, DialogResult.Cancel);
        }

        string ProcLine()
        {
            return string.IsNullOrEmpty(Spec) ? "None: only shortcuts are changed (Start, pinned taskbar, desktop)." : "Applies to: " + ProcSpec.Pretty(Spec);
        }
    }

    class MainForm : Form
    {
        readonly ProgramList list = new ProgramList();
        readonly TextBox search = new TextBox();
        readonly FlatButton btnApply = new FlatButton("Change icon", true), btnRestore = new FlatButton("Restore", false), btnMenu = new FlatButton("···", false);
        readonly Label status = new Label(), count = new Label();
        readonly ContextMenuStrip rowMenu = new ContextMenuStrip(), mainMenu = new ContextMenuStrip();
        bool busy;
        static string PrefsPath { get { return Path.Combine(Store.Root, "gui.txt"); } }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);

        public MainForm()
        {
            Text = "IconSwap"; BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.F(9.5f);
            StartPosition = FormStartPosition.CenterScreen; KeyPreview = true;
            ClientSize = new Size(Theme.P(460), Theme.P(660)); MinimumSize = new Size(Theme.P(380), Theme.P(420));
            try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var header = new Panel { Dock = DockStyle.Top, Height = Theme.P(108), BackColor = Theme.Bg };
            var title = new Label { Text = "IconSwap", Font = Theme.F(15f, FontStyle.Bold), ForeColor = Theme.Text, AutoSize = true, Location = new Point(Theme.P(20), Theme.P(16)), BackColor = Theme.Bg };
            count.ForeColor = Theme.Sub; count.Font = Theme.F(8.5f); count.AutoSize = true; count.BackColor = Theme.Bg;
            btnMenu.Size = new Size(Theme.P(36), Theme.P(32));
            btnMenu.Location = new Point(header.Width - Theme.P(52), Theme.P(16));
            var box = new RoundPanel { Location = new Point(Theme.P(16), Theme.P(60)), Size = new Size(Theme.P(428), Theme.P(38)) };
            search.BorderStyle = BorderStyle.None; search.BackColor = Theme.Surface; search.ForeColor = Theme.Text; search.Font = Theme.F(10f);
            search.Location = new Point(Theme.P(36), (box.Height - search.PreferredHeight) / 2 + 1);
            box.Controls.Add(search);
            box.Click += (s, e) => search.Focus();
            header.Controls.Add(title); header.Controls.Add(count); header.Controls.Add(btnMenu); header.Controls.Add(box);
            header.Resize += (s, e) => { btnMenu.Left = header.Width - Theme.P(52); box.Width = header.Width - Theme.P(32); search.Width = box.Width - Theme.P(48); count.Location = new Point(title.Right + Theme.P(6), title.Top + title.Height - count.Height - Theme.P(4)); };

            var footer = new Panel { Dock = DockStyle.Bottom, Height = Theme.P(68), BackColor = Theme.Bg };
            footer.Paint += (s, e) => { using (var pen = new Pen(Color.FromArgb(26, 26, 26))) e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0); };
            status.ForeColor = Theme.Sub; status.Font = Theme.F(8.5f); status.AutoEllipsis = true; status.BackColor = Theme.Bg;
            status.Location = new Point(Theme.P(20), 1); status.Height = footer.Height - 1; status.TextAlign = ContentAlignment.MiddleLeft;
            footer.Controls.Add(status); footer.Controls.Add(btnRestore); footer.Controls.Add(btnApply);
            footer.Resize += (s, e) =>
            {
                btnApply.Location = new Point(footer.Width - btnApply.Width - Theme.P(16), (footer.Height - btnApply.Height) / 2);
                btnRestore.Location = new Point(btnApply.Left - btnRestore.Width - Theme.P(8), btnApply.Top);
                status.Width = Math.Max(0, btnRestore.Left - status.Left - Theme.P(8));
            };

            Controls.Add(list); Controls.Add(header); Controls.Add(footer);
            list.Dock = DockStyle.Fill; list.Empty = "Looking for programs...";

            rowMenu.Renderer = new DarkRenderer(); mainMenu.Renderer = new DarkRenderer();
            rowMenu.Font = mainMenu.Font = Theme.F(9.5f);
            var miChange = new ToolStripMenuItem("Change icon...", null, (s, e) => ChangeIcon(list.Selected, null));
            var miRestore = new ToolStripMenuItem("Restore original", null, (s, e) => RestoreRow(list.Selected));
            var miOpen = new ToolStripMenuItem("Open shortcut location", null, (s, e) => OpenLocation(list.Selected));
            rowMenu.Items.AddRange(new ToolStripItem[] { miChange, miRestore, new ToolStripSeparator(), miOpen });
            rowMenu.Opening += (s, e) => { miRestore.Enabled = list.Selected != null && list.Selected.M.Custom != null; };
            mainMenu.Items.Add("Rescan", null, (s, e) => LoadPrograms(null));
            var miSys = new ToolStripMenuItem("Show Windows tools") { CheckOnClick = true };
            miSys.CheckedChanged += (s, e) => { list.ShowSystem = miSys.Checked; list.ApplyFilter(search.Text); UpdateCount(); };
            mainMenu.Items.Add(miSys);
            mainMenu.Items.Add("Restore all icons", null, (s, e) => RestoreAll());
            mainMenu.Items.Add(new ToolStripSeparator());
            mainMenu.Items.Add("Open data and backups folder", null, (s, e) => { Directory.CreateDirectory(Store.Root); Process.Start("explorer.exe", "\"" + Store.Root + "\""); });
            mainMenu.Items.Add(new ToolStripSeparator());
            mainMenu.Items.Add("Uninstall everything from this PC...", null, (s, e) => UninstallAll());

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
            SendMessage(search.Handle, 0x1501 /*EM_SETCUEBANNER*/, new IntPtr(1), "Search programs");
        }
        protected override void OnShown(EventArgs e) { base.OnShown(e); LoadPrograms(null); list.Focus(); }

        // Escribir en cualquier parte busca
        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (!search.Focused && !char.IsControl(e.KeyChar) && !busy) { search.Focus(); search.Text += e.KeyChar; search.SelectionStart = search.Text.Length; e.Handled = true; }
            base.OnKeyPress(e);
        }

        void SetStatus(string text, Color c) { status.Text = text; status.ForeColor = c; }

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
                    UpdateCount();
                    UpdateButtons();
                }));
            });
        }

        void UpdateCount()
        {
            int shown = list.All.Count(r => list.ShowSystem || !r.M.IsSystem || r.M.Custom != null);
            int custom = list.All.Count(r => r.M.Custom != null);
            count.Text = shown + " programs" + (custom > 0 ? "  ·  " + custom + " custom" : "");
        }

        static IntPtr LoadIcon(Match m, int size)
        {
            try
            {
                if (m.Custom != null && File.Exists(m.Custom.Icon)) { var h = Native.LoadIco(m.Custom.Icon, size); if (h != IntPtr.Zero) return h; }
                if (m.Package != null) return Theme.ShellIcon("shell:AppsFolder\\" + m.Package);
                if (m.Links.Count == 0) return m.TrayExe != null ? Theme.ShellIcon(m.TrayExe) : IntPtr.Zero;
                var best = Core.BestOf(m.Links);
                if (!string.IsNullOrEmpty(best.Icon) && best.Icon.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
                {
                    var path = Environment.ExpandEnvironmentVariables(best.Icon);
                    if (File.Exists(path)) { var h = Native.LoadIco(path, size); if (h != IntPtr.Zero) return h; }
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
                        if (res.Ok > 0) parts.Add(m.Places.Replace("  ·  ", ", "));
                        if (res.Tray == 1) parts.Add("Tray");
                        string msg = name + " updated" + (parts.Count > 0 ? ": " + string.Join(", ", parts) : "");
                        if (res.Tray == 0) msg += "  (tray: when it opens)";
                        SetStatus("✓  " + msg, Theme.Ok);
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
                    else if (warn != null) SetStatus(warn, Theme.Warn); // p. ej. app de la Store sin permisos de administrador
                    else SetStatus("✓  " + name + " is back to its original icon", Theme.Ok);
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
                    if (warn != null) SetStatus(warn, Theme.Warn); else SetStatus("✓  All icons restored", Theme.Ok);
                    LoadPrograms(null);
                }));
            });
        }

        void UninstallAll()
        {
            if (busy) return;
            if (!DarkDialog.Confirm(this, "Uninstall everything", "All icons go back to the original and everything IconSwap added is removed (background processes and data). The PC is left as it was.", "Uninstall")) return;
            Busy(true, "Uninstalling...");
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
                        Busy(false, "Couldn't uninstall");
                        DarkDialog.Message(this, "Not uninstalled", string.Join("\n", warns), Theme.Warn);
                        LoadPrograms(null);
                        return;
                    }
                    Busy(false, "✓  IconSwap uninstalled from this PC");
                    DarkDialog.Message(this, "Uninstalled", "Done. You can now delete the IconSwap folder." + (warns.Count > 0 ? "\n\n" + string.Join("\n", warns) : ""), warns.Count > 0 ? Theme.Warn : Theme.Ok);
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
            Application.Run(new MainForm());
        }
    }
}
