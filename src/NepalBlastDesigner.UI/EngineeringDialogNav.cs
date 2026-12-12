using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace NepalBlastDesigner.UI;

/// <summary>UI-59: state glyph drawn before a page title in the dialog page list.</summary>
internal enum PageStatus { None, Ok, Warning, Error, Todo }

/// <summary>
/// UI-59: left page list of an engineering dialog. It mirrors a <see cref="TabControl"/> whose own tab
/// strip is hidden (<see cref="TabStripHider"/>): selecting a row selects the tab and the reverse, so the
/// dialogs keep their TabControl, TabPages and SelectedTab code. Rows are owner-drawn from the control's
/// own DeviceDpi.
/// </summary>
internal sealed class EngineeringDialogNav : Panel
{
    private sealed class PageInfo { public PageStatus Status; public string? Meta; }
    private static readonly ConditionalWeakTable<TabPage, PageInfo> Infos = [];

    internal static readonly Color SelectedFill = UiPalette.NavSelection;
    private static readonly Color HoverFill = UiPalette.NavHover;
    private static readonly Color ErrorColor = UiPalette.Error;

    private readonly TabControl _tabs;
    private readonly PageList _list;
    private readonly Label _footnote;

    internal EngineeringDialogNav(TabControl tabs)
    {
        _tabs = tabs;
        Dock = DockStyle.Left;
        Width = 200; // 96-dpi pixels; the form's AutoScale makes it 250 px at 125 % and so on
        BackColor = Color.White;
        AccessibleName = "Pages";
        Panel divider = new() { Dock = DockStyle.Right, Width = 1, BackColor = UiPalette.Border };
        _list = new PageList(this) { Dock = DockStyle.Fill };
        _footnote = new Label
        {
            Dock = DockStyle.Bottom,
            AutoSize = false,
            Visible = false,
            ForeColor = UiPalette.MutedText,
            Font = new Font("Segoe UI", 8.25f),
            Padding = new Padding(10, 6, 8, 8),
            UseMnemonic = false
        };
        Controls.Add(_list);
        Controls.Add(_footnote);
        Controls.Add(divider);
        tabs.SelectedIndexChanged += (_, _) => _list.Invalidate();
        tabs.ControlAdded += (_, _) => RefreshList();
        tabs.ControlRemoved += (_, _) => _list.Invalidate();
        SizeChanged += (_, _) => FitFootnote();
    }

    internal static void SetStatus(TabPage page, PageStatus status, string? meta)
    {
        PageInfo info = Infos.GetOrCreateValue(page);
        info.Status = status;
        info.Meta = string.IsNullOrWhiteSpace(meta) ? null : meta;
    }

    internal static (PageStatus Status, string? Meta) GetStatus(TabPage page) =>
        Infos.TryGetValue(page, out PageInfo? info) ? (info.Status, info.Meta) : (PageStatus.None, null);

    internal void RefreshList() { FitWidth(); _list.Invalidate(); }

    /// <summary>Width from the longest page title (semibold) plus meta at the current DPI, clamped to 180..260 logical px.</summary>
    private void FitWidth()
    {
        if (_tabs.TabPages.Count == 0) return;
        int needed = _list.RequiredWidth();
        int min = LogicalToDeviceUnits(180), max = LogicalToDeviceUnits(260);
        int target = Math.Clamp(needed, min, max);
        if (target != Width) Width = target;
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); FitWidth(); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); FitWidth(); }

    internal void SetFootnote(string? text)
    {
        _footnote.Text = text ?? "";
        _footnote.Visible = !string.IsNullOrWhiteSpace(text);
        FitFootnote();
    }

    private void FitFootnote()
    {
        if (!_footnote.Visible) return;
        int width = Math.Max(60, ClientSize.Width - _footnote.Padding.Horizontal - 1);
        Size size = TextRenderer.MeasureText(_footnote.Text, _footnote.Font, new Size(width, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        _footnote.Height = size.Height + _footnote.Padding.Vertical;
    }

    private void SelectIndex(int index)
    {
        if (index < 0 || index >= _tabs.TabCount || index == _tabs.SelectedIndex) return;
        _tabs.SelectedIndex = index;
        _list.Invalidate();
    }

    private sealed class PageList : Control
    {
        private readonly EngineeringDialogNav _owner;
        private readonly Font _symbolFont;
        private Font _selectedFont;
        private int _hover = -1;

        public PageList(EngineeringDialogNav owner)
        {
            _owner = owner;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            BackColor = Color.White;
            Font = new Font("Segoe UI", 9f);
            _selectedFont = new Font("Segoe UI Semibold", 9f);
            _symbolFont = new Font("Segoe UI Symbol", 8.5f);
            AccessibleRole = AccessibleRole.List;
            AccessibleName = "Pages";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _selectedFont.Dispose(); _symbolFont.Dispose(); }
            base.Dispose(disposing);
        }

        internal int RequiredWidth()
        {
            const TextFormatFlags m = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            int best = 0;
            foreach (TabPage page in _owner._tabs.TabPages)
            {
                int w = TextRenderer.MeasureText(page.Text, _selectedFont, new Size(int.MaxValue, 100), m).Width;
                if (GetStatus(page).Meta is { } meta) w += Px(6) + TextRenderer.MeasureText(meta, Font, new Size(int.MaxValue, 100), m).Width;
                best = Math.Max(best, w);
            }
            return best + Px(3 + 8 + 16 + 4 + 8 + 4);
        }

        private int Px(int logical) => LogicalToDeviceUnits(logical);
        private int ItemHeight => Math.Max(Font.Height + Px(10), Px(28));

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            Font old = _selectedFont;
            _selectedFont = new Font("Segoe UI Semibold", Font.SizeInPoints);
            old.Dispose();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            int h = ItemHeight;
            int bar = Px(3);
            TabControl tabs = _owner._tabs;
            const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
            for (int i = 0; i < tabs.TabPages.Count; i++)
            {
                TabPage page = tabs.TabPages[i];
                Rectangle row = new(0, i * h, Width, h);
                bool selected = i == tabs.SelectedIndex;
                if (selected || i == _hover)
                {
                    using SolidBrush fill = new(selected ? SelectedFill : HoverFill);
                    g.FillRectangle(fill, row);
                }
                if (selected)
                {
                    using SolidBrush accent = new(UiPalette.Accent);
                    g.FillRectangle(accent, row.X, row.Y, bar, row.Height);
                }

                (PageStatus status, string? meta) = GetStatus(page);
                int x = bar + Px(8);
                int glyphWidth = Px(16);
                (string glyph, Color color) = status switch
                {
                    PageStatus.Ok => ("✓", UiPalette.Ok),
                    PageStatus.Warning => ("▲", UiPalette.Warning),
                    PageStatus.Error => ("✕", ErrorColor),
                    PageStatus.Todo => ("○", UiPalette.MutedText),
                    _ => ("", UiPalette.MutedText)
                };
                if (glyph.Length > 0)
                    TextRenderer.DrawText(g, glyph, _symbolFont, new Rectangle(x, row.Y, glyphWidth, row.Height), color,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                x += glyphWidth + Px(4);

                int right = Width - Px(8);
                if (meta is not null)
                {
                    Size metaSize = TextRenderer.MeasureText(g, meta, Font, new Size(int.MaxValue, row.Height), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                    int metaWidth = Math.Min(metaSize.Width, (Width - x) / 2);
                    TextRenderer.DrawText(g, meta, Font, new Rectangle(right - metaWidth, row.Y, metaWidth, row.Height), UiPalette.MutedText,
                        flags | TextFormatFlags.Right);
                    right -= metaWidth + Px(6);
                }
                TextRenderer.DrawText(g, page.Text, selected ? _selectedFont : Font, new Rectangle(x, row.Y, Math.Max(10, right - x), row.Height),
                    UiPalette.Text, flags);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button == MouseButtons.Left) _owner.SelectIndex(e.Y / ItemHeight);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int index = e.Y / ItemHeight;
            if (index >= _owner._tabs.TabCount) index = -1;
            if (index != _hover) { _hover = index; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != -1) { _hover = -1; Invalidate(); }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override bool IsInputKey(Keys keyData) =>
            (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Home or Keys.End || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            TabControl tabs = _owner._tabs;
            int current = tabs.SelectedIndex;
            switch (e.KeyData)
            {
                case Keys.Up: _owner.SelectIndex(current - 1); e.Handled = true; break;
                case Keys.Down: _owner.SelectIndex(current + 1); e.Handled = true; break;
                case Keys.Home: _owner.SelectIndex(0); e.Handled = true; break;
                case Keys.End: _owner.SelectIndex(tabs.TabCount - 1); e.Handled = true; break;
            }
        }

        // Ctrl+Tab / Ctrl+PgDn and Ctrl+Shift+Tab / Ctrl+PgUp wrap around. When focus is inside a page the
        // TabControl itself handles these keys, so the behaviour is the same wherever focus is.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            int count = _owner._tabs.TabCount;
            if (count > 1)
            {
                int step = keyData switch
                {
                    Keys.Control | Keys.Tab or Keys.Control | Keys.PageDown => 1,
                    Keys.Control | Keys.Shift | Keys.Tab or Keys.Control | Keys.PageUp => -1,
                    _ => 0
                };
                if (step != 0)
                {
                    _owner.SelectIndex((_owner._tabs.SelectedIndex + step + count) % count);
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}

/// <summary>
/// UI-59: hides the tab strip of an existing <see cref="TabControl"/> without replacing the control.
/// The subclass answers TCM_ADJUSTRECT (the message the control uses to compute its page area) with the
/// window rectangle unchanged, so the pages cover the whole control and nothing of the strip remains.
/// Unlike the Appearance=FlatButtons / ItemSize(0,1) trick this leaves no residual strip, does not
/// depend on the visual style or on DPI-scaled item sizes, and keeps the control, its pages and
/// SelectedTab intact. The hook follows handle re-creation.
/// </summary>
internal sealed class TabStripHider : NativeWindow
{
    private const int TCM_ADJUSTRECT = 0x1328;
    private readonly TabControl _tabs;

    private TabStripHider(TabControl tabs)
    {
        _tabs = tabs;
        tabs.HandleCreated += (_, _) => Hook();
        tabs.HandleDestroyed += (_, _) => ReleaseHandle();
        if (tabs.IsHandleCreated)
        {
            Hook();
            tabs.PerformLayout();
        }
    }

    internal static void Attach(TabControl tabs)
    {
        tabs.TabStop = false; // focus lives in the page list, not on an invisible strip
        // UI-69: single-line tab strips that overflow (ten pages in the field result dialog) add a scroll arrow
        // control on top of the page; multi-line strips never do, and the strip is hidden either way.
        tabs.Multiline = true;
        _ = new TabStripHider(tabs);
    }

    private void Hook()
    {
        if (Handle == IntPtr.Zero && _tabs.IsHandleCreated) AssignHandle(_tabs.Handle);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == TCM_ADJUSTRECT)
        {
            m.Result = (IntPtr)1;
            return;
        }
        base.WndProc(ref m);
    }
}
