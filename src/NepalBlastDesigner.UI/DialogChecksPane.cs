using System.Drawing;
using System.Windows.Forms;

namespace NepalBlastDesigner.UI;

/// <summary>UI-59: severity of one line in a dialog's Checks pane.</summary>
internal enum DialogCheckLevel { Ok, Info, Warning, Error }

/// <summary>One line of a dialog's Checks pane: severity glyph, optional code (for example W124) and text.</summary>
internal sealed record DialogCheck(DialogCheckLevel Level, string? Code, string Text);

/// <summary>
/// UI-59: bottom strip of an engineering dialog (about 90 px at 96 dpi, collapsible) titled "Checks (n)".
/// Owner-drawn rows use the control's DeviceDpi. When there is nothing to report it shows one muted line.
/// </summary>
internal sealed class DialogChecksPane : Panel
{
    /// <summary>A pane row; Target (optional) is the input it is about, focused on double-click or Enter.</summary>
    internal sealed record Item(DialogCheck Check, Control? Target);

    private const int MaxRows = 4;
    private int _expandedHeight = 22 + 18 + 4; // 96-dpi pixels: bar + one row
    private static readonly Color ErrorColor = UiPalette.Error;
    private static readonly Color BarFill = UiPalette.SectionHeader;

    private sealed class Bar : Panel
    {
        public Bar() { DoubleBuffered = true; ResizeRedraw = true; }
    }

    private readonly Bar _bar = new() { Dock = DockStyle.Top, Height = 22, Cursor = Cursors.Hand };
    private readonly ListBox _list = new()
    {
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.None,
        DrawMode = DrawMode.OwnerDrawFixed,
        IntegralHeight = false,
        BackColor = Color.White
    };
    private readonly Font _symbolFont = new("Segoe UI Symbol", 8.5f);
    private Font _boldFont = new("Segoe UI Semibold", 9f);
    private int _count;
    private int _errors;
    private int _warnings;

    public event Action<Control>? Activated;

    public DialogChecksPane()
    {
        Dock = DockStyle.Bottom;
        Height = _expandedHeight; // 96-dpi pixels; the form's AutoScale scales it
        BackColor = Color.White;
        AccessibleName = "Checks";
        Controls.Add(_list);
        Controls.Add(_bar);
        _bar.Paint += PaintBar;
        _bar.Click += (_, _) => Collapsed = !Collapsed;
        _list.DrawItem += DrawRow;
        _list.HandleCreated += (_, _) => FitItemHeight();
        _list.DoubleClick += (_, _) => Activate();
        _list.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { Activate(); e.Handled = true; e.SuppressKeyPress = true; } };
        SetItems([]);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _symbolFont.Dispose(); _boldFont.Dispose(); }
        base.Dispose(disposing);
    }

    public bool Collapsed
    {
        get => !_list.Visible;
        set
        {
            if (value == Collapsed) return;
            _list.Visible = !value;
            Height = value ? _bar.Height : ExpandedDeviceHeight();
            _bar.Invalidate();
        }
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        FitItemHeight();
    }

    private void FitItemHeight()
    {
        _list.ItemHeight = Math.Max(_list.Font.Height + 4, LogicalToDeviceUnits(18));
        _list.Invalidate();
        if (!Collapsed && _rows > 0) Height = ExpandedDeviceHeight();
    }

    private int _rows;

    /// <summary>UI-67: measured from the scaled bar and the real item height, so every row shows at 150 % (the
    /// logical 18 px row was shorter than a Segoe UI line there and clipped the last row).</summary>
    private int ExpandedDeviceHeight() =>
        Math.Max(LogicalToDeviceUnits(_expandedHeight), _bar.Height + Math.Max(1, _rows) * _list.ItemHeight + LogicalToDeviceUnits(6));

    public void SetItems(IReadOnlyList<Item> items)
    {
        _count = items.Count;
        _errors = items.Count(i => i.Check.Level == DialogCheckLevel.Error);
        _warnings = items.Count(i => i.Check.Level == DialogCheckLevel.Warning);
        _list.BeginUpdate();
        try
        {
            _list.Items.Clear();
            if (items.Count == 0) _list.Items.Add("No issues.");
            else foreach (Item item in items) _list.Items.Add(item);
        }
        finally { _list.EndUpdate(); }
        // Height follows the content (1 to 4 rows) so a clean dialog does not leave a blank band.
        _expandedHeight = 22 + 18 * Math.Clamp(items.Count, 1, MaxRows) + 4;
        _rows = Math.Clamp(items.Count, 1, MaxRows);
        if (!Collapsed) Height = ExpandedDeviceHeight();
        _bar.Invalidate();
    }

    private void Activate()
    {
        if (_list.SelectedItem is Item { Target: { IsDisposed: false } target }) Activated?.Invoke(target);
    }

    private void PaintBar(object? sender, PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Rectangle r = _bar.ClientRectangle;
        using (SolidBrush fill = new(BarFill)) g.FillRectangle(fill, r);
        using (Pen line = new(UiPalette.Border))
        {
            g.DrawLine(line, 0, 0, r.Right, 0);
            g.DrawLine(line, 0, r.Bottom - 1, r.Right, r.Bottom - 1);
        }
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        int pad = LogicalToDeviceUnits(8);
        int chevronWidth = LogicalToDeviceUnits(14);
        TextRenderer.DrawText(g, Collapsed ? "▸" : "▾", _symbolFont, new Rectangle(pad, 0, chevronWidth, r.Height), UiPalette.MutedText, flags);
        string title = $"Checks ({_count})";
        int titleX = pad + chevronWidth + LogicalToDeviceUnits(2);
        Size titleSize = TextRenderer.MeasureText(g, title, _boldFont, new Size(int.MaxValue, r.Height), flags);
        TextRenderer.DrawText(g, title, _boldFont, new Rectangle(titleX, 0, titleSize.Width, r.Height), UiPalette.Text, flags);

        List<string> parts = [];
        if (_errors > 0) parts.Add(_errors == 1 ? "1 error" : _errors + " errors");
        if (_warnings > 0) parts.Add(_warnings == 1 ? "1 warning" : _warnings + " warnings");
        if (parts.Count > 0)
            TextRenderer.DrawText(g, string.Join(", ", parts), Font, new Rectangle(0, 0, r.Width - pad, r.Height), _errors > 0 ? ErrorColor : UiPalette.Warning,
                flags | TextFormatFlags.Right);
    }

    private void DrawRow(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _list.Items.Count) return;
        Graphics g = e.Graphics;
        object entry = _list.Items[e.Index];
        bool selected = (e.State & DrawItemState.Selected) != 0 && entry is Item;
        using (SolidBrush back = new(selected ? EngineeringDialogNav.SelectedFill : Color.White)) g.FillRectangle(back, e.Bounds);
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
        int x = e.Bounds.X + LogicalToDeviceUnits(10);
        if (entry is not Item item)
        {
            TextRenderer.DrawText(g, "No issues.", _list.Font, new Rectangle(x, e.Bounds.Y, e.Bounds.Right - x, e.Bounds.Height), UiPalette.MutedText, flags);
            return;
        }

        (string glyph, Color color) = item.Check.Level switch
        {
            DialogCheckLevel.Ok => ("✓", UiPalette.Ok),
            DialogCheckLevel.Warning => ("▲", UiPalette.Warning),
            DialogCheckLevel.Error => ("✕", ErrorColor),
            _ => ("i", UiPalette.Accent)
        };
        int glyphWidth = LogicalToDeviceUnits(16);
        TextRenderer.DrawText(g, glyph, item.Check.Level == DialogCheckLevel.Info ? _boldFont : _symbolFont,
            new Rectangle(x, e.Bounds.Y, glyphWidth, e.Bounds.Height), color, flags | TextFormatFlags.HorizontalCenter);
        x += glyphWidth + LogicalToDeviceUnits(6);
        if (!string.IsNullOrEmpty(item.Check.Code))
        {
            int codeWidth = LogicalToDeviceUnits(44);
            TextRenderer.DrawText(g, item.Check.Code, _boldFont, new Rectangle(x, e.Bounds.Y, codeWidth, e.Bounds.Height), UiPalette.MutedText, flags);
            x += codeWidth;
        }
        TextRenderer.DrawText(g, item.Check.Text, _list.Font, new Rectangle(x, e.Bounds.Y, Math.Max(10, e.Bounds.Right - x - LogicalToDeviceUnits(8)), e.Bounds.Height),
            UiPalette.Text, flags);
    }
}
