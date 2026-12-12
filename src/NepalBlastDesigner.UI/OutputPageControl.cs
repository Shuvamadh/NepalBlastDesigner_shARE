using NepalBlastDesigner.Core;
using NepalBlastDesigner.Export;

namespace NepalBlastDesigner.UI;

/// <summary>CAD-style Model/Layout workspace for interactive design and fixed paper outputs.</summary>
internal sealed class OutputPageControl : UserControl
{
    private readonly OutputSheetControl _roundSheet = new();
    private readonly DrawingSheetPanel _drawingSheet = new();
    private readonly TabPage _drawingSheetPage;
    private readonly DataGridView _trace = Grid();
    private readonly WebBrowser _passport = new()
    {
        Dock = DockStyle.Fill,
        ScriptErrorsSuppressed = true,
        AllowWebBrowserDrop = false,
        IsWebBrowserContextMenuEnabled = false,
        WebBrowserShortcutsEnabled = true
    };
    private readonly TabControl _modes = new() { Dock = DockStyle.Fill };
    private readonly TabPage _modelPage = new("Model");
    private readonly TabPage _roundSheetPage = new("Round Sheet");
    private readonly Drill3DViewControl _view3D = new();
    private const string View3DTabName = "3D View";
    private readonly SimulationViewControl _simulation = new();
    internal const string SimulationTabName = "Simulation";
    private readonly Panel _actions;
    private string _passportHtml = "";
    private bool _stale;
    private readonly Label _watermark = new()
    {
        AutoSize = false,
        Text = "STALE - RECOMPUTE",
        TextAlign = ContentAlignment.MiddleCenter,
        Font = new Font("Segoe UI", 28f, FontStyle.Bold),
        ForeColor = Color.FromArgb(95, 100, 105),
        BackColor = Color.FromArgb(225, 245, 245, 245),
        Visible = false
    };

    public OutputPageControl()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.FromArgb(224, 228, 232);

        FlowLayoutPanel actions = new()
        {
            Dock = DockStyle.Top,
            Height = new Font("Segoe UI", 9f).Height + 18,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Padding = new Padding(4, 3, 8, 3),
            BackColor = UiPalette.PanelHeader
        };
        actions.Controls.Add(ActionButton("Print", IconId.Print, () => PrintRequested?.Invoke(this, EventArgs.Empty)));
        actions.Controls.Add(ActionButton("Export DXF", IconId.ExportDxf, () => ExportDxfRequested?.Invoke(this, EventArgs.Empty)));
        actions.Controls.Add(ActionButton("Export PDF", IconId.ExportPdf, () => ExportPdfRequested?.Invoke(this, EventArgs.Empty)));
        CheckBox mono = new()
        {
            Text = "B/W",
            AutoSize = true,
            Height = 26,
            TextAlign = ContentAlignment.MiddleCenter,
            Margin = new Padding(10, 4, 2, 0)
        };
        mono.CheckedChanged += (_, _) => _roundSheet.Monochrome = mono.Checked;
        actions.Controls.Add(mono);
        _actions = actions;

        _modes.Alignment = TabAlignment.Top;   // mockup: view tabs sit above the drawing
        EngineeringTabs.Apply(_modes);
        _modes.Multiline = false;
        ConfigurePage(_modelPage, null);
        ConfigurePage(_roundSheetPage, _roundSheet);
        _modes.TabPages.Add(_modelPage);
        _modes.TabPages.Add(_roundSheetPage);
        _drawingSheetPage = Page("Drawing Sheet", _drawingSheet);
        _modes.TabPages.Add(_drawingSheetPage);
        _modes.TabPages.Add(Page("Passport", _passport));
        _modes.TabPages.Add(Page("Calculation Note", _trace));
        _modes.TabPages.Add(Page(View3DTabName, _view3D));
        _modes.TabPages.Add(Page(SimulationTabName, _simulation));
        _modes.SelectedIndexChanged += (_, _) =>
        {
            RenderPassportIfSelected();
            UpdateWatermark();
            // The bar above acts on the Round Sheet; the Drawing Sheet and 3D View tabs carry their own toolbars.
            _actions.Visible = _modes.SelectedTab != _modelPage && _modes.SelectedTab != _drawingSheetPage && _modes.SelectedTab?.Text != View3DTabName && _modes.SelectedTab?.Text != SimulationTabName;
            ActiveModeChanged?.Invoke(this, EventArgs.Empty);
        };

        Panel body = new() { Dock = DockStyle.Fill, Padding = new Padding(4), BackColor = Color.FromArgb(224, 228, 232) };
        body.Controls.Add(_modes);
        body.Controls.Add(_watermark);
        body.Resize += (_, _) => _watermark.Bounds = new Rectangle(80, Math.Max(60, body.Height / 2 - 50), Math.Max(200, body.Width - 160), 100);

        Controls.Add(body);
        Controls.Add(_actions);
        _actions.Visible = false;
    }

    public event EventHandler? ExportPdfRequested;
    public event EventHandler? ExportDxfRequested;
    public event EventHandler? PrintRequested;
    public event EventHandler? ActiveModeChanged;

    /// <summary>All output tabs in order: Model, Round Sheet, Drawing Sheet, Passport, Calculation Note, 3D View, Simulation.</summary>
    public IReadOnlyList<string> ModeNames => _modes.TabPages.Cast<TabPage>().Select(p => p.Text).ToArray();
    public string ActiveMode => _modes.SelectedTab?.Text ?? "Model";

    public void SavePatternPdf(string path) => _roundSheet.SavePdf(path);

    /// <summary>The Round Sheet as an image of the given size, for printing.</summary>
    public Bitmap RenderRoundSheet(Size size) => _roundSheet.RenderBitmap(size);

    public void AttachModel(Control model)
    {
        _modelPage.Controls.Clear();
        model.Dock = DockStyle.Fill;
        _modelPage.Controls.Add(model);
    }

    public void LoadDesign(BlastDesign design, bool stale)
    {
        _roundSheet.LoadDesign(design);
        _drawingSheet.LoadDesign(design);
        FillTrace(design);
        _view3D.LoadDesign(design);
        _simulation.LoadDesign(design);
        _passportHtml = HtmlReportExporter.BuildString(design);
        SetStale(stale);
        _modes.SelectedIndex = 0;
    }

    /// <summary>Simulation detail changed; applies to the next simulation run without recomputing the design.</summary>
    public void SetSimulationDetail(SimulationDetail detail) => _simulation.SetDetail(detail);
    public void EditSimulationOptions(Action<DesignInput> edit) => _simulation.EditOptions(edit);

    public void SetStale(bool stale)
    {
        _stale = stale;
        _drawingSheet.Stale = stale;
        _simulation.SetStale(stale);
        UpdateWatermark();
    }

    // The Drawing Sheet tab shows its own stale banner on the paper, so the page-wide band is hidden there.
    private void UpdateWatermark()
    {
        _watermark.Visible = _stale && _modes.SelectedTab != _drawingSheetPage;
        if (_watermark.Visible) _watermark.BringToFront();
    }

    /// <summary>Guard for the Drawing Sheet export and print buttons (MainForm: EnsureDesignCurrentForExport).</summary>
    public Func<bool>? ExportGuard { get => _drawingSheet.ExportGuard; set => _drawingSheet.ExportGuard = value; }

    public void SelectMode(string name)
    {
        TabPage? page = _modes.TabPages.Cast<TabPage>().FirstOrDefault(p => p.Text.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (page is not null) _modes.SelectedTab = page;
    }

    private void RenderPassportIfSelected()
    {
        if (_modes.SelectedTab?.Text != "Passport" || string.IsNullOrWhiteSpace(_passportHtml)) return;
        _passport.CreateControl();
        _passport.DocumentText = _passportHtml;
    }

    private static TabPage Page(string title, Control content)
    {
        TabPage page = new(title) { BackColor = Color.White, Padding = new Padding(4) };
        content.Dock = DockStyle.Fill;
        page.Controls.Add(content);
        return page;
    }

    private static void ConfigurePage(TabPage page, Control? content)
    {
        page.BackColor = Color.White;
        page.Padding = new Padding(4);
        if (content is null) return;
        content.Dock = DockStyle.Fill;
        page.Controls.Add(content);
    }

    private static int SystemIconSize()
    {
        using Graphics g = Graphics.FromHwnd(IntPtr.Zero);
        return (int)Math.Round(16 * g.DpiX / 96f);
    }

    private static Button ActionButton(string text, IconId icon, Action click)
    {
        Button button = new()
        {
            Text = text,
            Image = IconFactory.Get(icon, SystemIconSize()), // UI-58: 16 px at 100 %, scaled with the screen
            AutoSize = true,
            Height = 26,
            TextImageRelation = TextImageRelation.ImageBeforeText,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White,
            ForeColor = UiPalette.Text,
            Margin = new Padding(4, 0, 0, 0)
        };
        button.FlatAppearance.BorderColor = UiPalette.Border;
        button.Click += (_, _) => click();
        return button;
    }

    private static DataGridView Grid()
    {
        DataGridView grid = new() { Dock = DockStyle.Fill };
        EngineeringGrid.Apply(grid, readOnly: true);
        return grid;
    }

    private void FillTrace(BlastDesign design)
    {
        _trace.Columns.Clear();
        foreach (string name in new[] { "No", "Item", "Value", "Unit", "Formula", "Source" }) _trace.Columns.Add(name, name);
        _trace.Rows.Clear();
        int number = 1;
        foreach (DesignTraceEntry entry in design.MethodTrace)
            _trace.Rows.Add(number++, entry.Item, TraceValueText(design, entry), DisplayUnit(entry.Unit), entry.Formula, entry.Source);
        SetFillWeights(_trace, 5, 17, 9, 7, 31, 31);
        // Formula and Source wrap to the row (rows grow with their text); the full text is also the cell tooltip.
        _trace.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        foreach (string name in new[] { "Item", "Formula", "Source" }) _trace.Columns[name]!.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _trace.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCells;
        _trace.ShowCellToolTips = true;
        if (!_traceWired)
        {
            _traceWired = true;
            _trace.CellToolTipTextNeeded += (_, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex >= 1) e.ToolTipText = Convert.ToString(_trace.Rows[e.RowIndex].Cells[e.ColumnIndex].Value) ?? "";
            };
        }
    }

    private bool _traceWired;

    /// <summary>Trace entries that store an enum as its number are shown by name; everything else as the plain number.</summary>
    private static string TraceValueText(BlastDesign design, DesignTraceEntry entry)
    {
        int n = (int)Math.Round(entry.Value);
        bool whole = Math.Abs(entry.Value - n) < 1e-9;
        if (whole)
        {
            switch (entry.Item)
            {
                case "Charge demand basis" or "SPR blastability class" when Enum.IsDefined(typeof(SprBlastability), n):
                    return ((SprBlastability)n).ToString();
                case "Drilling skill level (kbl)" when Enum.IsDefined(typeof(DrillingSkillLevel), n):
                    return ((DrillingSkillLevel)n).ToString();
                case "MethodModel":
                    return design.MethodModel switch
                    {
                        MethodModel.NtnuModel => "NTNU parallel cut",
                        MethodModel.SwedishLangefors => "Swedish V-cut / wedge",
                        _ => design.MethodModel.ToString()
                    };
                case "Modern-round charge trend note":
                    return "Note";
            }
        }
        return entry.Value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Display only: superscript the area/volume exponents (cm2 -> cm²). The trace and exports keep the plain strings.</summary>
    private static string DisplayUnit(string unit) =>
        System.Text.RegularExpressions.Regex.Replace(unit, @"(?<![A-Za-z0-9])((?:k|c|m)?m)([23])(?![A-Za-z0-9])", m => m.Groups[1].Value + (m.Groups[2].Value == "2" ? "\u00B2" : "\u00B3"));

    private static void SetFillWeights(DataGridView grid, params float[] weights)
    {
        for (int index = 0; index < Math.Min(grid.Columns.Count, weights.Length); index++)
            grid.Columns[index].FillWeight = weights[index];
        EngineeringGrid.ApplyColumnConventions(grid);
    }
}
