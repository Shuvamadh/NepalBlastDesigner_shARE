using System.Globalization;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.UI;

/// <summary>
/// Shared Q-system logging block used by <see cref="RockMassQualityDialog"/> and <see cref="QSystemLoggingDialog"/>:
/// a Parameter | Value | Rating description | Range grid (laid out by hand from Font.Height / DeviceDpi, with no AutoSize
/// table, so it can never collapse inside a docked or scrolling tab page), the formula read-out with the three quotients, and the
/// <see cref="QScaleBarControl"/>. The Q formula itself is <see cref="BlastabilityMapper.ComputeQ"/>; this control only
/// collects the six values and displays them. Jn/Jr/Ja/Jw/SRF are editable drop-downs of the published NGI rows (any
/// other value may still be typed); RQD is a plain numeric box, as before.
/// </summary>
internal sealed class QLoggingPanel : Panel
{
    /// <summary>One published NGI table row: the numeric value and its description.</summary>
    internal readonly record struct NgiRow(double Value, string Description);

    // Rows checked against NGI, "Using the Q-system - Rock mass classification and support design", handbook,
    // Oslo, April 2025 (English): Jn Table 3-2 (p. 12-13), Jr Table 3-3 (p. 15), Ja Table 3-4 (p. 18), Jw Table 3-5
    // (p. 20), SRF Table 3-6 (p. 22). Letters are the handbook's row letters. Rows the handbook gives only as a range
    // (Ja J/M/P, Jw E/F, SRF H-P) are not listed and are typed instead; Jn A keeps 0.5 (table range 0.5-1.0).
    // Handbook notes not applied here: Jn x3 at tunnel intersections, x2 at portals; Jr +1 if mean joint spacing > 3 m;
    // SRF a) reduced 25-50 % if the weak zone only influences the opening.
    internal static readonly NgiRow[] JnRows =
    [
        new(0.5, "A  Massive, no or few joints (table: 0.5 - 1.0)"), new(2, "B  One joint set"), new(3, "C  One joint set plus random joints"),
        new(4, "D  Two joint sets"), new(6, "E  Two joint sets plus random joints"), new(9, "F  Three joint sets"),
        new(12, "G  Three joint sets plus random joints"), new(15, "H  Four or more joint sets, random, heavily jointed, \"sugar cube\""),
        new(20, "J  Crushed rock, earth-like")
    ];
    internal static readonly NgiRow[] JrRows =
    [
        new(4, "A  Discontinuous joints / rough, stepped"), new(3, "B  Rough or irregular, undulating / smooth, stepped"),
        new(2, "C  Smooth, undulating / slickensided, stepped"), new(1.5, "D  Slickensided, undulating"),
        new(1.5, "E  Rough, irregular, planar"), new(1, "F  Smooth, planar"), new(0.5, "G  Slickensided, planar"),
        new(1, "H  Clay zone thick enough to prevent rock-wall contact when sheared")
    ];
    internal static readonly NgiRow[] JaRows =
    [
        new(0.75, "A  Tightly healed, hard, non-softening, impermeable filling (quartz, epidote)"),
        new(1, "B  Unaltered joint walls, surface staining only"),
        new(2, "C  Slightly altered walls, non-softening mineral coatings, sandy particles"),
        new(3, "D  Silty or sandy clay coatings, small clay fraction (non-softening)"),
        new(4, "E  Softening or low-friction clay coatings (kaolinite, mica, chlorite, talc, graphite)"),
        new(4, "F  Thin filling: sandy particles, clay-free disintegrated rock"),
        new(6, "G  Thin filling: strongly over-consolidated, non-softening clay (< 5 mm)"),
        new(8, "H  Thin filling: medium or low over-consolidation, softening clay (< 5 mm)"),
        new(6, "K  Thick zones of disintegrated or crushed rock, strongly over-consolidated"),
        new(8, "L  Thick zones of clay or crushed rock, medium or low over-consolidation, softening"),
        new(10, "N  Thick continuous clay zones, strongly over-consolidated"),
        new(13, "O  Thick continuous clay zones, medium to low over-consolidation")
    ];
    internal static readonly NgiRow[] JwRows =
    [
        new(1, "A  Dry excavation or minor inflow (humid or a few drips)"),
        new(0.66, "B  Medium inflow, occasional outwash of joint fillings (many drips, \"rain\")"),
        new(0.5, "C  Jet inflow or high pressure in competent rock with unfilled joints"),
        new(0.33, "D  Large inflow or high pressure, considerable outwash of joint fillings")
    ];
    internal static readonly NgiRow[] SrfRows =
    [
        new(10, "A  Multiple weak zones with clay or chemically disintegrated, very loose rock (any depth)"),
        new(7.5, "B  Multiple shear zones in competent clay-free rock, loose surrounding rock (any depth)"),
        new(5, "C  Single weak zone with or without clay or disintegrated rock (depth <= 50 m)"),
        new(5, "D  Loose, open joints, heavily jointed or \"sugar cube\" (any depth)"),
        new(2.5, "E  Single weak zone with or without clay or disintegrated rock (depth > 50 m)"),
        new(2.5, "F  Low stresses, near surface, open joints"),
        new(1, "G  Medium stresses, favourable stress condition")
    ];

    internal readonly TextBox Rqd = new() { TextAlign = HorizontalAlignment.Right };
    internal readonly ComboBox Jn = NewCombo(JnRows);
    internal readonly ComboBox Jr = NewCombo(JrRows);
    internal readonly ComboBox Ja = NewCombo(JaRows);
    internal readonly ComboBox Jw = NewCombo(JwRows);
    internal readonly ComboBox Srf = NewCombo(SrfRows);

    private static readonly string[] Heads = ["Parameter", "Value", "Rating description", "Range"];
    private static readonly string[] Names = ["RQD  [%]", "Jn  joint sets", "Jr  roughness", "Ja  alteration", "Jw  water", "SRF  stress"];
    private static readonly string[] Ranges = ["10 - 100", "0.5 - 20", "0.5 - 4", "0.75 - 20", "0.05 - 1", "0.5 - 400"];

    private readonly Panel _grid = new() { BackColor = UiPalette.GridLine };
    private readonly Label[] _headLabels = new Label[4];
    private readonly Label[] _nameLabels = new Label[6];
    private readonly Label[] _descLabels = new Label[6];
    private readonly Label[] _rangeLabels = new Label[6];
    private readonly Control[] _editors;
    private readonly List<Rectangle> _cells = [];
    private readonly Label _formula = new() { AutoSize = false, Font = new Font("Segoe UI", 10f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
    private readonly Label _quotients = new() { AutoSize = false, ForeColor = UiPalette.MutedText, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
    private readonly Dictionary<ComboBox, (NgiRow[] Rows, Label Description, int Picked)> _rows = [];
    private bool _inLayout;

    internal QScaleBarControl ScaleBar { get; } = new();

    /// <summary>Raised after any of the six values changed.</summary>
    internal event EventHandler? ValuesChanged;

    internal QLoggingPanel()
    {
        Dock = DockStyle.Top;
        BackColor = Color.White;
        DoubleBuffered = true;
        _editors = [Rqd, Jn, Jr, Ja, Jw, Srf];
        NgiRow[]?[] tables = [null, JnRows, JrRows, JaRows, JwRows, SrfRows];

        for (int c = 0; c < 4; c++)
        {
            _headLabels[c] = new Label { Text = Heads[c], TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), BackColor = Color.FromArgb(238, 241, 244), UseMnemonic = false, Padding = new Padding(6, 0, 0, 0) };
            _grid.Controls.Add(_headLabels[c]);
        }
        for (int r = 0; r < 6; r++)
        {
            _nameLabels[r] = new Label { Text = Names[r], TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.White, UseMnemonic = false, Padding = new Padding(6, 0, 0, 0) };
            _descLabels[r] = new Label
            {
                Text = r == 0 ? "Rock Quality Designation (10 - 100; crushed ~10, massive ~100)" : "",
                TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, BackColor = Color.White, ForeColor = UiPalette.MutedText, UseMnemonic = false, Padding = new Padding(6, 0, 0, 0)
            };
            _rangeLabels[r] = new Label { Text = Ranges[r], TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.White, ForeColor = UiPalette.MutedText, UseMnemonic = false, Padding = new Padding(6, 0, 0, 0) };
            _grid.Controls.Add(_nameLabels[r]);
            _grid.Controls.Add(_editors[r]);
            _grid.Controls.Add(_descLabels[r]);
            _grid.Controls.Add(_rangeLabels[r]);
            if (_editors[r] is ComboBox combo && tables[r] is { } rows) _rows[combo] = (rows, _descLabels[r], -1);
        }
        _grid.Paint += PaintCells;
        Controls.Add(_grid);
        Controls.Add(_formula);
        Controls.Add(_quotients);
        Controls.Add(ScaleBar);

        Rqd.TextChanged += (_, _) => Changed();
        foreach (ComboBox box in new[] { Jn, Jr, Ja, Jw, Srf })
        {
            box.TextChanged += (_, _) => Changed();
            box.SelectionChangeCommitted += (_, _) => OnRowCommitted(box);
        }
    }

    private float DpiScale => DeviceDpi / 96f;
    private int Px(int logical) => (int)Math.Ceiling(logical * DpiScale);

    private int RowHeight => Math.Max(Font.Height + Px(8), Math.Max(Jn.PreferredHeight, Rqd.PreferredHeight) + Px(3));

    /// <summary>Total height the panel needs at the current font / DPI; the panel sets its own Height to this.</summary>
    internal int PreferredTotalHeight
    {
        get
        {
            int gap = Math.Max(1, (int)DpiScale);
            int headH = Font.Height + Px(8);
            int grid = headH + 6 * (RowHeight + gap) + gap;
            return grid + Px(6) + _formula.Font.Height + Px(8) + Font.Height + Px(6) + ScaleBar.PreferredHeight + Px(2);
        }
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        if (_inLayout) return;
        _inLayout = true;
        try
        {
            int gap = Math.Max(1, (int)DpiScale);
            int width = Math.Max(Px(300), ClientSize.Width);
            int headH = Font.Height + Px(8);
            int rowH = RowHeight;
            int w0 = Names.Max(n => TextRenderer.MeasureText(n, Font).Width) + Px(16);
            int w1 = Px(96);
            int w3 = Math.Max(Ranges.Max(n => TextRenderer.MeasureText(n, Font).Width), TextRenderer.MeasureText(Heads[3], _headLabels[3].Font).Width) + Px(16);
            int w2 = Math.Max(Px(60), width - w0 - w1 - w3 - 5 * gap);
            int[] xs = [gap, gap + w0 + gap, gap + w0 + gap + w1 + gap, gap + w0 + gap + w1 + gap + w2 + gap];
            int[] ws = [w0, w1, w2, w3];
            int gridH = headH + 6 * (rowH + gap) + 2 * gap;

            _cells.Clear();
            int y = gap;
            for (int c = 0; c < 4; c++) _headLabels[c].SetBounds(xs[c], y, ws[c], headH);
            y += headH + gap;
            for (int r = 0; r < 6; r++)
            {
                _nameLabels[r].SetBounds(xs[0], y, ws[0], rowH);
                _cells.Add(new Rectangle(xs[1], y, ws[1], rowH));
                Control e = _editors[r];
                int eh = e.PreferredSize.Height > 0 ? Math.Min(rowH - 2, e.PreferredSize.Height) : rowH - 2;
                if (e is ComboBox cb) cb.DropDownWidth = Px(620);
                if (e is ComboBox) eh = Math.Min(rowH - 2, Jn.PreferredHeight);
                e.SetBounds(xs[1] + Px(3), y + (rowH - eh) / 2, ws[1] - Px(6), eh);
                _descLabels[r].SetBounds(xs[2], y, ws[2], rowH);
                _rangeLabels[r].SetBounds(xs[3], y, ws[3], rowH);
                y += rowH + gap;
            }
            _grid.SetBounds(0, 0, width, gridH);

            int top = gridH + Px(6);
            int fh = _formula.Font.Height + Px(8);
            _formula.SetBounds(0, top, width, fh);
            top += fh;
            int qh = Font.Height + Px(6);
            _quotients.SetBounds(0, top, width, qh);
            top += qh;
            int bh = ScaleBar.PreferredHeight;
            ScaleBar.SetBounds(0, top, width, bh);
            int total = top + bh + Px(2);
            if (Height != total) Height = total;
        }
        finally { _inLayout = false; }
    }

    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); PerformLayout(); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); PerformLayout(); }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); PerformLayout(); }

    private void PaintCells(object? sender, PaintEventArgs e)
    {
        foreach (Rectangle cell in _cells) e.Graphics.FillRectangle(Brushes.White, cell);
    }

    internal static ComboBox NewCombo(NgiRow[] rows)
    {
        ComboBox box = new() { DropDownStyle = ComboBoxStyle.DropDown, DropDownWidth = 430 };
        foreach (NgiRow row in rows) box.Items.Add($"{Fmt(row.Value)}   {row.Description}");
        return box;
    }

    private void OnRowCommitted(ComboBox box)
    {
        int index = box.SelectedIndex;
        if (index < 0 || !_rows.TryGetValue(box, out var entry)) return;
        _rows[box] = (entry.Rows, entry.Description, index);
        string value = Fmt(entry.Rows[index].Value);
        // Show just the number in the Value cell; the description sits in its own column.
        BeginInvoke(() => { box.Text = value; UpdateDescriptions(); });
    }

    private void Changed()
    {
        UpdateDescriptions();
        double q = BlastabilityMapper.ComputeQ(Num(Rqd), Num(Jn), Num(Jr), Num(Ja), Num(Jw), Num(Srf));
        ScaleBar.QValue = q;
        if (q <= 0)
        {
            _formula.Text = "Q = (RQD / Jn) × (Jr / Ja) × (Jw / SRF) = (enter all six values)";
            _quotients.Text = "";
        }
        else
        {
            _formula.Text = "Q = (RQD / Jn) × (Jr / Ja) × (Jw / SRF) = " + q.ToString("0.00", CultureInfo.InvariantCulture);
            _quotients.Text = $"RQD/Jn {Num(Rqd) / Num(Jn):0.00}   ·   Jr/Ja {Num(Jr) / Num(Ja):0.00}   ·   Jw/SRF {Num(Jw) / Num(Srf):0.00}";
        }
        ValuesChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateDescriptions()
    {
        foreach ((ComboBox box, (NgiRow[] rows, Label label, int picked)) in _rows)
        {
            double v = Num(box);
            int index = picked >= 0 && picked < rows.Length && rows[picked].Value == v ? picked : Array.FindIndex(rows, row => row.Value == v);
            label.Text = index >= 0 ? rows[index].Description : v > 0 ? "Custom value (not a published table row)" : "";
        }
    }

    /// <summary>Set the six values (as text, invariant culture) and refresh the read-out.</summary>
    internal void SetValues(double rqd, double jn, double jr, double ja, double jw, double srf)
    {
        Rqd.Text = Fmt(rqd); Jn.Text = Fmt(jn); Jr.Text = Fmt(jr); Ja.Text = Fmt(ja); Jw.Text = Fmt(jw); Srf.Text = Fmt(srf);
        Changed();
    }

    internal double RqdValue => Num(Rqd);
    internal double JnValue => Num(Jn);
    internal double JrValue => Num(Jr);
    internal double JaValue => Num(Ja);
    internal double JwValue => Num(Jw);
    internal double SrfValue => Num(Srf);

    internal static double Num(Control box)
    {
        string text = box.Text.Trim();
        // Accept "6   Two joint sets..." typed or pasted: use the leading number.
        int end = 0;
        while (end < text.Length && (char.IsDigit(text[end]) || text[end] is '.' or ',')) end++;
        return double.TryParse(text[..end].Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0;
    }

    private static string Fmt(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}

/// <summary>
/// Grows or shrinks a dialog so a docked Fill area gets exactly the height its content needs (or none while it is
/// hidden), measured from the real laid-out bounds so it is correct at any DPI. The result is clamped to the
/// screen working area; whatever does not fit is reached by the content's own scroll bar.
/// </summary>
internal static class DialogHeightFit
{
    private const int ScreenMargin = 8;

    /// <summary>Free vertical space in <paramref name="container"/> between its top- and bottom-docked children.</summary>
    internal static int FreeHeight(Control container)
    {
        container.PerformLayout();
        int top = container.DisplayRectangle.Top, bottom = container.DisplayRectangle.Bottom;
        foreach (Control c in container.Controls)
        {
            if (!c.Visible) continue;
            if (c.Dock == DockStyle.Top) top = Math.Max(top, c.Bottom);
            else if (c.Dock == DockStyle.Bottom) bottom = Math.Min(bottom, c.Top);
        }
        return Math.Max(0, bottom - top);
    }

    /// <summary>Resizes <paramref name="form"/> so the free height of <paramref name="container"/> becomes <paramref name="wantedFree"/>.</summary>
    internal static void SetFreeHeight(Form form, Control container, int wantedFree)
    {
        if (form.WindowState != FormWindowState.Normal) return;
        int delta = wantedFree - FreeHeight(container);
        if (delta == 0) return;
        Rectangle area = Screen.FromControl(form).WorkingArea;
        int maxH = Math.Max(200, area.Height - 2 * ScreenMargin);
        int minH = form.MinimumSize.Height;
        int target = Math.Min(maxH, Math.Max(Math.Min(minH, maxH), form.Height + delta));
        if (target != form.Height) form.Height = target;
        if (form.Bottom > area.Bottom - ScreenMargin)
            form.Top = Math.Max(area.Top + ScreenMargin, area.Bottom - ScreenMargin - form.Height);
        container.PerformLayout();
    }
}
