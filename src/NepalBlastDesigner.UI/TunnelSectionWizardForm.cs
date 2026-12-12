using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.UI;

public sealed class TunnelSectionWizardForm : Form
{
    private readonly DataGridView _properties = new() { Dock = DockStyle.Top, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false };
    private readonly TextBox _note = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, BackColor = Color.FromArgb(248, 248, 248) };
    // A compact status line (green tick + OK, or the red message); its row only grows while there is a message to show.
    private readonly Label _validation = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 6, 0), UseMnemonic = false };
    private TableLayoutPanel? _inputsColumn;
    private TableLayoutPanel? _rootLayout;
    private GroupBox? _derivedBox, _noteBox, _shapesBox;
    private bool _sizing;
    private readonly SectionPreviewControl _preview = new() { Dock = DockStyle.Fill };
    // UI-62: read-only Derived grid (Parameter | Value | Unit | Basis), refreshed by UpdatePreview.
    private readonly TableLayoutPanel _derived = new() { Dock = DockStyle.Top, ColumnCount = 4, RowCount = 4, BackColor = Color.White, CellBorderStyle = TableLayoutPanelCellBorderStyle.Single };
    private readonly List<Label[]> _derivedTexts = [];
    private readonly Label[] _derivedHeads = new Label[4];
    private readonly Label _derivedArea = DerivedCell(), _derivedPerimeter = DerivedCell(), _derivedVolume = DerivedCell();
    private readonly NumericUpDown _advance = new() { DecimalPlaces = 2, Minimum = 0.1m, Maximum = 10m, Increment = 0.1m };
    private readonly ComboBox _contourQuality = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label _areaPerimeter = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
    // Five shapes always fit the strip, so it never scrolls; tile size comes from the font and DPI (LayoutSizes).
    private readonly FlowLayoutPanel _thumbStrip = new() { Dock = DockStyle.Fill, WrapContents = false, AutoScroll = false, Padding = new Padding(4) };
    private Size _thumbSize = new(84, 56);
    private readonly Dictionary<string, Button> _shapeButtons = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, SectionTemplate> _templates;
    private SectionTemplate _selected;
    private string _selectedName = "";
    private bool _updatingGrid;

    public DesignInput Result { get; private set; }

    public TunnelSectionWizardForm(DesignInput input)
    {
        Result = CloneInput(input);
        _templates = BuildTemplates(Result);
        _selected = _templates.Values.First();

        Text = "Define Tunnel Section";
        Width = 1000;
        Height = 760;
        MinimumSize = new Size(900, 660);
        StartPosition = FormStartPosition.CenterParent;

        Build();
        _advance.Value = (decimal)Math.Clamp(Result.Advance, (double)_advance.Minimum, (double)_advance.Maximum);
        _contourQuality.SelectedItem = Result.ContourQualityTargetSetting.ToString();
        SelectBestInitialShape(Result.GeometryType);
    }

    private void Build()
    {
        // iSURE layout (V6 S7 §4): shape thumbnails span the top row; the live preview sits
        // bottom-left with dimension inputs to its right; a single footer bar shows the
        // computed Area/Perimeter alongside OK/Cancel.
        TableLayoutPanel root = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(6),
            BackColor = SystemColors.Control
        };
        // One Percent column: without a style the single column is AutoSize and grows with its widest child, which pushed
        // the right-hand grids and the Cancel button past the dialog edge at 150 %.
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 116)); // fits 96px thumbnails + margins
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        Controls.Add(root);

        GroupBox shapes = new() { Text = "Tunnel Shape", Dock = DockStyle.Fill };
        _shapesBox = shapes;
        _rootLayout = root;
        BuildThumbnails();
        shapes.Controls.Add(_thumbStrip);
        root.Controls.Add(shapes, 0, 0);

        TableLayoutPanel middle = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));

        GroupBox preview = new() { Text = "Preview (dimensions in mm)", Dock = DockStyle.Fill };
        preview.Controls.Add(_preview);
        middle.Controls.Add(preview, 0, 0);

        // S9 (a) fix (2026-08-23): propertyBox used to be AutoSize inside an AutoSize row, sized
        // only from commonFields (~60px) - the DataGridView (docked Top but not part of that
        // AutoSize measurement) got ~0px of client area and every per-shape dimension field was
        // invisible. Explicit Percent/AutoSize rows inside a non-AutoSize GroupBox give the grid
        // real, resizable space regardless of how many properties a shape has.
        TableLayoutPanel inputsColumn = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        _inputsColumn = inputsColumn;
        inputsColumn.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        inputsColumn.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        inputsColumn.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
        inputsColumn.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
        inputsColumn.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        GroupBox propertyBox = new() { Text = "Section parameters", Dock = DockStyle.Fill, AutoSize = false };
        TableLayoutPanel propertyLayout = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        propertyLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        propertyLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        propertyLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        ConfigurePropertyGrid();
        _properties.Dock = DockStyle.Fill;
        // UI-62: the common fields (advance, contour quality) are rows of the same grid; the two editors below only
        // hold the values (they are never shown) so the existing clamping and enum handling stay unchanged.
        _contourQuality.Items.AddRange(Enum.GetNames<ContourQualityTarget>());
        propertyLayout.Controls.Add(_properties, 0, 0);
        propertyBox.Controls.Add(propertyLayout);
        inputsColumn.Controls.Add(propertyBox, 0, 0);
        GroupBox derivedBox = new() { Text = "Derived (read only)", Dock = DockStyle.Fill };
        BuildDerivedGrid();
        derivedBox.Controls.Add(_derived);
        inputsColumn.Controls.Add(derivedBox, 0, 1);
        _derivedBox = derivedBox;
        inputsColumn.Controls.Add(_validation, 0, 2);
        GroupBox noteBox = new() { Text = "Note", Dock = DockStyle.Fill };
        _noteBox = noteBox;
        noteBox.Controls.Add(_note);
        inputsColumn.Controls.Add(noteBox, 0, 3);
        middle.Controls.Add(inputsColumn, 1, 0);
        root.Controls.Add(middle, 0, 1);

        TableLayoutPanel footer = new() { Dock = DockStyle.Fill, ColumnCount = 2 };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.Controls.Add(_areaPerimeter, 0, 0);
        FlowLayoutPanel buttons = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 3, 0, 0) };
        Button ok = new() { Text = "OK", Width = 96 };
        Button cancel = new() { Text = "Cancel", Width = 80, DialogResult = DialogResult.Cancel };
        ok.Click += (_, _) => ApplyAndClose();
        buttons.Controls.Add(ok);   // primary button on the right, as in every dialog
        buttons.Controls.Add(cancel);
        footer.Controls.Add(buttons, 1, 0);
        // UI-67: footer docked to the form (not a row of root) so the dialog shell wraps it and puts the Checks pane above it.
        footer.Dock = DockStyle.Bottom;
        footer.Height = 44;
        root.RowStyles[2].Height = 0;
        Controls.Add(footer);

        AcceptButton = ok;
        CancelButton = cancel;
        Load += (_, _) => LayoutSizes();
        DpiChanged += (_, _) => BeginInvoke(LayoutSizes);
        noteBox.SizeChanged += (_, _) => LayoutSizes();
        EngineeringDialogStyle.Apply(this, "Define tunnel section",
            "Choose a standard section and edit dimensions in metres. Coordinates are local to the face insertion point (0,0); project-grid coordinates remain separate.", ok, withChecks: true);
        UpdateChecks();
    }

    private static Label DerivedCell() => new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 9f, FontStyle.Bold) };

    private void BuildDerivedGrid()
    {
        for (int c = 0; c < 3; c++) _derived.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
        _derived.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int r = 0; r < 4; r++) _derived.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        string[] heads = ["Derived", "Value", "Unit", "Basis"];
        for (int c = 0; c < 4; c++)
        {
            _derivedHeads[c] = new Label { Text = heads[c], Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), BackColor = Color.FromArgb(238, 241, 244), Margin = Padding.Empty, UseMnemonic = false };
            _derived.Controls.Add(_derivedHeads[c], c, 0);
        }
        (string Name, Label Value, string Unit, string Basis)[] rows =
        [
            ("Face area", _derivedArea, "m\u00B2", "Face outline area (same value as the footer)"),
            ("Perimeter", _derivedPerimeter, "m", "Face outline length (same value as the footer)"),
            ("Excavated volume per round", _derivedVolume, "m\u00B3", "Face area x advance (theoretical, no overbreak)")
        ];
        ToolTip tip = new();
        for (int r = 0; r < rows.Length; r++)
        {
            Label name = new() { Text = rows[r].Name, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty, UseMnemonic = false };
            rows[r].Value.Margin = Padding.Empty;
            Label unit = new() { Text = rows[r].Unit, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiPalette.MutedText, Margin = Padding.Empty, UseMnemonic = false };
            Label basis = new() { Text = rows[r].Basis, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiPalette.MutedText, AutoEllipsis = true, Margin = Padding.Empty, UseMnemonic = false };
            tip.SetToolTip(basis, rows[r].Basis);
            _derived.Controls.Add(name, 0, r + 1);
            _derived.Controls.Add(rows[r].Value, 1, r + 1);
            _derived.Controls.Add(unit, 2, r + 1);
            _derived.Controls.Add(basis, 3, r + 1);
            _derivedTexts.Add([name, rows[r].Value, unit, basis]);
        }
    }

    private int Px(int logical) => (int)Math.Ceiling(logical * DeviceDpi / 96f);

    /// <summary>
    /// Sizes everything that depends on the font or DPI from the real font height (never from 96-dpi constants, which
    /// is what clipped the shape names, the Derived rows and the Note at 150 %): shape tiles, the Derived grid, the
    /// one-line validation status and the Note box. Runs on Load, on a DPI change and when the Note box is resized.
    /// </summary>
    private void LayoutSizes()
    {
        if (_sizing || _rootLayout is null || _inputsColumn is null || _shapesBox is null || _derivedBox is null || _noteBox is null) return;
        _sizing = true;
        try
        {
            int fh = Font.Height;
            int groupChrome = fh + Px(12); // group-box caption + bottom edge

            // Shape tiles: sketch above the name; tile wide enough for the longest name.
            using (Font tileFont = new("Segoe UI", 8.25f))
            {
                int widest = _shapeButtons.Keys.Max(n => TextRenderer.MeasureText(n, tileFont).Width);
                int sketchH = Px(48);
                _thumbSize = new Size(Px(84), sketchH);
                int tileW = Math.Max(Px(100), Math.Max(widest, _thumbSize.Width) + Px(20));
                int tileH = sketchH + TextRenderer.MeasureText("Ag", tileFont).Height + Px(16);
                foreach ((string name, Button button) in _shapeButtons)
                {
                    button.Font = tileFont;
                    button.Size = new Size(tileW, tileH);
                    button.Image = RenderShapeThumbnail(_templates[name], name == _selectedName ? _thumbSize : _thumbSize);
                    button.TextAlign = ContentAlignment.BottomCenter;
                    button.ImageAlign = ContentAlignment.TopCenter;
                }
                Padding margin = _shapeButtons.Values.First().Margin;
                _thumbStrip.Padding = new Padding(Px(4));
                int strip = tileH + margin.Vertical + _thumbStrip.Padding.Vertical;
                _rootLayout.RowStyles[0].SizeType = SizeType.Absolute;
                _rootLayout.RowStyles[0].Height = strip + groupChrome + Px(4);
            }

            // Derived grid: explicit rows and text-sized columns.
            int rowH = fh + Px(8);
            for (int r = 0; r < 4; r++) _derived.RowStyles[r].Height = rowH;
            int pad = Px(16);
            _derived.ColumnStyles[0].Width = Math.Max(_derivedTexts.Max(t => TextRenderer.MeasureText(t[0].Text, Font).Width), TextRenderer.MeasureText("Derived", _derivedHeads[0].Font).Width) + pad;
            _derived.ColumnStyles[1].Width = TextRenderer.MeasureText("0000.000", _derivedArea.Font).Width + pad;
            _derived.ColumnStyles[2].Width = Math.Max(TextRenderer.MeasureText("m\u00B3", Font).Width, TextRenderer.MeasureText("Unit", _derivedHeads[2].Font).Width) + pad;
            _derived.Height = 4 * rowH + 5 + _derived.Padding.Vertical;
            _inputsColumn.RowStyles[1].SizeType = SizeType.Absolute;
            _inputsColumn.RowStyles[1].Height = _derived.Height + groupChrome + Px(8);

            // Note box: tall enough for the longest note at the current width.
            int noteWidth = Math.Max(Px(200), _noteBox.ClientSize.Width - Px(24));
            int noteText = _templates.Values.Max(t => TextRenderer.MeasureText(t.Note, Font, new Size(noteWidth, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height);
            _inputsColumn.RowStyles[3].SizeType = SizeType.Absolute;
            _inputsColumn.RowStyles[3].Height = noteText + groupChrome + Px(12);
            SizeValidationRow();
        }
        finally { _sizing = false; }
    }

    /// <summary>One line while OK; grows to fit the message (wrapped at the column width) when there is one.</summary>
    private void SizeValidationRow()
    {
        if (_inputsColumn is null) return;
        int oneLine = Font.Height + Px(10);
        // UI-67: the Checks pane reports a valid section; the strip only shows errors.
        _validation.Visible = _validationIsError;
        int wanted = 0;
        if (_validationIsError)
        {
            int width = Math.Max(Px(200), _inputsColumn.ClientSize.Width - _validation.Padding.Horizontal - Px(8));
            Size measured = TextRenderer.MeasureText(_validation.Text, _validation.Font, new Size(width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            wanted = Math.Max(oneLine, measured.Height + Px(10));
        }
        else
        {
            _validation.Text = "";
        }
        _inputsColumn.RowStyles[2].SizeType = SizeType.Absolute;
        _inputsColumn.RowStyles[2].Height = wanted;
    }

    private bool _validationIsError;

    private void SetValidation(string? error)
    {
        _validationIsError = !string.IsNullOrEmpty(error);
        if (_validationIsError)
        {
            _validation.ForeColor = Color.FromArgb(170, 0, 0);
            _validation.BackColor = Color.FromArgb(255, 238, 238);
            _validation.Text = "\u2715  " + error;
        }
        else
        {
            _validation.ForeColor = UiPalette.Ok;
            _validation.BackColor = Color.FromArgb(240, 249, 242);
            _validation.Text = "\u2713  OK";
        }
        SizeValidationRow();
    }

    /// <summary>Guide key (DesignInput property name) for a wizard property, or null when the guide has no entry.</summary>
    private static string? GuideKeyFor(string propertyName) => propertyName switch
    {
        "Radius" or "Crown Radius" => "ArchRadius",
        "Sidewall Radius" => "SidewallRadius",
        "Width" or "Invert Width" => "Width",
        "Overall Height to Corners" or "Height to Corners" or "Overall Height to Invert Corners" => "Height",
        "Invert Dish" => "InvertDish",
        "Flat Invert" => "FlatInvert",
        _ => null
    };

    private static string RangeOf(InputGuideEntry? guide) =>
        guide is { TypicalMin: double min, TypicalMax: double max } ? $"{min.ToString("0.###", CultureInfo.InvariantCulture)} to {max.ToString("0.###", CultureInfo.InvariantCulture)}" : "";

    private void BuildThumbnails()
    {
        foreach ((string name, SectionTemplate template) in _templates)
        {
            // S9 (a): thumbnails were 84x82 with a 64x44 sketch, below the V6 spec's >=96px ask.
            Button button = new()
            {
                Width = 110, Height = 96, Margin = new Padding(3),
                TextAlign = ContentAlignment.BottomCenter, ImageAlign = ContentAlignment.TopCenter,
                Text = name, Font = new Font("Segoe UI", 8.25f), FlatStyle = FlatStyle.Flat, UseMnemonic = false,
                Image = RenderShapeThumbnail(template, _thumbSize), Tag = name
            };
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = Color.FromArgb(190, 200, 210);
            button.Click += (_, _) => SelectShapeByName(name);
            _shapeButtons[name] = button;
            _thumbStrip.Controls.Add(button);
        }
    }

    private static Bitmap RenderShapeThumbnail(SectionTemplate template, Size size)
    {
        Bitmap bitmap = new(size.Width, size.Height);
        using Graphics g = Graphics.FromImage(bitmap);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(Color.White);
        try
        {
            TunnelSectionProfile profile = BuildProfile(template);
            List<PointF> points = profile.SampledBoundary.Select(p => new PointF((float)p.X, (float)p.Y)).ToList();
            if (points.Count >= 2)
            {
                float minX = points.Min(p => p.X), maxX = points.Max(p => p.X);
                float minY = points.Min(p => p.Y), maxY = points.Max(p => p.Y);
                float spanX = Math.Max(0.1f, maxX - minX), spanY = Math.Max(0.1f, maxY - minY);
                float scale = Math.Min((size.Width - 8) / spanX, (size.Height - 8) / spanY);
                float cx = size.Width / 2f, cy = size.Height / 2f;
                float centerX = minX + spanX / 2f, centerY = minY + spanY / 2f;
                PointF[] mapped = points.Select(p => new PointF(cx + (p.X - centerX) * scale, cy - (p.Y - centerY) * scale)).ToArray();
                using Pen pen = new(Color.FromArgb(60, 70, 85), 1.4f);
                g.DrawPolygon(pen, mapped);
            }
        }
        catch { /* invalid combination while the user is mid-edit - blank thumbnail is fine */ }
        return bitmap;
    }

    private void ConfigurePropertyGrid()
    {
        _properties.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Parameter", ReadOnly = true, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 42 });
        _properties.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Value", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 20 });
        _properties.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Unit", ReadOnly = true, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 8 });
        _properties.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Typical range", ReadOnly = true, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 30 });
        _properties.Columns[1].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _properties.Columns[2].DefaultCellStyle.ForeColor = UiPalette.MutedText;
        _properties.Columns[3].DefaultCellStyle.ForeColor = UiPalette.MutedText;
        _properties.DataError += (_, _) => { };
        _properties.CellEndEdit += (_, _) => ReadGridToTemplate();
        _properties.CellValueChanged += (_, _) => ReadGridToTemplate();
        _properties.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_properties.IsCurrentCellDirty) _properties.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
    }

    private void SelectBestInitialShape(GeometryType geometryType)
    {
        string shape = geometryType switch
        {
            GeometryType.DShapeTunnel => "Inverted D",
            GeometryType.CircularTunnel or GeometryType.CircularShaft => "Circular",
            GeometryType.CircularHorseshoeTunnel => "Circular Horseshoe",
            GeometryType.CurvedHorseshoeTunnel => "Curved Horseshoe",
            _ => "Horseshoe"
        };
        SelectShapeByName(_templates.ContainsKey(shape) ? shape : _templates.Keys.First());
    }

    private void SelectShapeByName(string name)
    {
        if (!_templates.TryGetValue(name, out SectionTemplate? template)) return;
        _selectedName = name;
        _selected = template;
        foreach ((string key, Button button) in _shapeButtons)
        {
            bool isSelected = key.Equals(name, StringComparison.OrdinalIgnoreCase);
            button.FlatAppearance.BorderColor = isSelected ? Color.FromArgb(30, 100, 170) : Color.FromArgb(190, 200, 210);
            button.FlatAppearance.BorderSize = isSelected ? 2 : 1;
            button.BackColor = isSelected ? Color.FromArgb(225, 238, 250) : SystemColors.Control;
        }
        FillGrid(template);
        UpdatePreview();
    }

    private void FillGrid(SectionTemplate template)
    {
        _updatingGrid = true;
        _properties.Rows.Clear();
        foreach (SectionProperty property in template.Properties)
        {
            InputGuideEntry? guide = DesignInputGuide.Find(GuideKeyFor(property.Name));
            int rowIndex = _properties.Rows.Add(property.Name, property.IsBoolean ? property.Value >= 0.5 : property.Value.ToString("0.###", CultureInfo.InvariantCulture),
                property.IsBoolean ? "" : "m", RangeOf(guide));
            if (property.IsBoolean)
            {
                _properties.Rows[rowIndex].Cells[1] = new DataGridViewCheckBoxCell { Value = property.Value >= 0.5 };
            }
            StyleRow(_properties.Rows[rowIndex], editable: true);
        }
        // Common fields, same grid: round advance (m) and contour quality (record only).
        InputGuideEntry? advanceGuide = DesignInputGuide.Find("Advance");
        int advanceRow = _properties.Rows.Add("Advance (drilled depth)", _advance.Value.ToString("0.##", CultureInfo.InvariantCulture), "m", RangeOf(advanceGuide));
        _properties.Rows[advanceRow].Tag = "Advance";
        StyleRow(_properties.Rows[advanceRow], editable: true);
        InputGuideEntry? contourGuide = DesignInputGuide.Find("ContourQualityTargetSetting");
        int contourRow = _properties.Rows.Add(contourGuide?.Use == InputUse.RecordOnly ? "Contour quality (record only)" : "Contour quality", "", "", "");
        DataGridViewComboBoxCell contourCell = new() { FlatStyle = FlatStyle.Flat };
        contourCell.Items.AddRange(Enum.GetNames<ContourQualityTarget>());
        _properties.Rows[contourRow].Cells[1] = contourCell;
        _properties.Rows[contourRow].Cells[1].Value = _contourQuality.SelectedItem as string ?? nameof(ContourQualityTarget.Normal);
        _properties.Rows[contourRow].Tag = "Contour";
        StyleRow(_properties.Rows[contourRow], editable: true);
        _updatingGrid = false;
        _note.Text = template.Note;
        ApplyFlatInvertState();
    }

    /// <summary>Explicit per-cell colours so they never depend on row/alternating-row inheritance: parameter and editable
    /// values in the text colour, read-only values and the Unit / Typical range columns in grey.</summary>
    private static void StyleRow(DataGridViewRow row, bool editable)
    {
        row.DefaultCellStyle.ForeColor = Color.Empty;
        row.Cells[0].Style.ForeColor = UiPalette.Text;
        row.Cells[1].Style.ForeColor = editable ? UiPalette.Text : UiPalette.MutedText;
        row.Cells[1].Style.BackColor = editable ? Color.White : Color.FromArgb(240, 242, 244);
        row.Cells[2].Style.ForeColor = UiPalette.MutedText;
        row.Cells[3].Style.ForeColor = UiPalette.MutedText;
    }

    private void ReadGridToTemplate()
    {
        if (_updatingGrid) return;
        if (_properties.Rows.Count == 0) return;
        for (int i = 0; i < _properties.Rows.Count && i < _selected.Properties.Count; i++)
        {
            object? value = _properties.Rows[i].Cells[1].Value;
            if (_selected.Properties[i].IsBoolean)
            {
                _selected.Properties[i].Value = value is bool b && b ? 1 : 0;
            }
            else if (double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
            {
                _selected.Properties[i].Value = parsed;
            }
        }
        ReadCommonRows();
        ApplyFlatInvertState();
        UpdatePreview();
    }

    /// <summary>Copies the advance and contour-quality grid rows into the value holders (advance clamped to its limits, as before).</summary>
    private void ReadCommonRows()
    {
        foreach (DataGridViewRow row in _properties.Rows)
        {
            if (row.Tag as string == "Advance"
                && double.TryParse(Convert.ToString(row.Cells[1].Value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out double advance))
                _advance.Value = (decimal)Math.Clamp(advance, (double)_advance.Minimum, (double)_advance.Maximum);
            else if (row.Tag as string == "Contour" && row.Cells[1].Value is string name && _contourQuality.Items.Contains(name))
                _contourQuality.SelectedItem = name;
        }
    }

    private void UpdatePreview()
    {
        _note.Text = _selected.Note;
        List<string> validationMessages = ValidateTemplate(_selected);
        if (validationMessages.Count > 0)
        {
            _areaPerimeter.Text = "Area: -   Perimeter: -";
            SetValidation("Invalid parameter combination: " + string.Join(" ", validationMessages));
            _preview.LoadSection(null, 0, null, null, 0);
            _derivedArea.Text = _derivedPerimeter.Text = _derivedVolume.Text = "-";
            UpdateChecks(validationMessages);
            return;
        }

        (double area, double perimeter) = SectionMetrics(_selected);
        _areaPerimeter.Text = $"Area: {area:0.###} m\u00B2      Perimeter: {perimeter:0.###} m";
        SetValidation(null);
        _derivedArea.Text = area.ToString("0.###", CultureInfo.InvariantCulture);
        _derivedPerimeter.Text = perimeter.ToString("0.###", CultureInfo.InvariantCulture);
        _derivedVolume.Text = (area * (double)_advance.Value).ToString("0.###", CultureInfo.InvariantCulture);
        TunnelSectionProfile profile = BuildProfile(_selected);
        double crown = _selected.Value("Crown Radius", _selected.Value("Radius", 0));
        double? spring = profile.Parameters.TryGetValue("SpringlineY", out double sy) ? sy : crown > 0 ? profile.SampledBoundary.Max(p => p.Y) - crown : null;
        double? wallBottom = profile.Parameters.TryGetValue("InvertCornerY", out double iy) ? iy : null;
        _preview.LoadSection(profile.SampledBoundary.Select(p => new PointF((float)p.X, (float)p.Y)).ToList(), crown, spring, wallBottom, Result.OverbreakAllowance);
        if (_shapeButtons.TryGetValue(_selectedName, out Button? thumb)) thumb.Image = RenderShapeThumbnail(_selected, _thumbSize);
        UpdateChecks();
    }

    /// <summary>UI-67: the Checks pane lists whether the section closes and how the advance compares with the drilling limit (mockup "Section and Geometry").</summary>
    private void UpdateChecks(IReadOnlyList<string>? errors = null)
    {
        List<DialogCheck> checks = [];
        if (errors is { Count: > 0 })
        {
            checks.AddRange(errors.Select(e => new DialogCheck(DialogCheckLevel.Error, null, e)));
        }
        else
        {
            (double area, double perimeter) = SectionMetrics(_selected);
            checks.Add(new(DialogCheckLevel.Ok, null, $"Section closes; area {area:0.##} m\u00B2, perimeter {perimeter:0.##} m."));
            double advance = (double)_advance.Value;
            if (Result.MaxPracticalDepth > 0)
            {
                double share = advance / Result.MaxPracticalDepth;
                checks.Add(new(share > 1.0 ? DialogCheckLevel.Warning : DialogCheckLevel.Info, null,
                    $"Advance {advance:0.##} m is {share:P0} of the maximum practical depth {Result.MaxPracticalDepth:0.##} m" +
                    (share > 1.0 ? "; the drilling dialog will limit it." : ".")));
            }
        }
        EngineeringDialogStyle.SetChecks(this, checks);
    }

    private void ApplyFlatInvertState()
    {
        _updatingGrid = true;
        SectionProperty? flat = _selected.Properties.FirstOrDefault(p => p.IsBoolean && p.Name.Equals("Flat Invert", StringComparison.OrdinalIgnoreCase));
        bool isFlat = flat is not null && flat.Value >= 0.5;
        try
        {
            for (int i = 0; i < _selected.Properties.Count && i < _properties.Rows.Count; i++)
            {
                SectionProperty property = _selected.Properties[i];
                DataGridViewRow row = _properties.Rows[i];
                if (property.Name.Equals("Invert Dish", StringComparison.OrdinalIgnoreCase))
                {
                    if (isFlat)
                    {
                        property.Value = 0;
                        row.Cells[1].Value = "0";
                        row.Cells[1].ReadOnly = true;
                        StyleRow(row, editable: false);
                    }
                    else
                    {
                        row.Cells[1].ReadOnly = false;
                        StyleRow(row, editable: true);
                    }
                }
            }
        }
        finally
        {
            _updatingGrid = false;
        }
    }

    private static List<string> ValidateTemplate(SectionTemplate template)
    {
        List<string> messages = [];
        double width = template.Value("Width", template.Value("Invert Width", 0));
        double height = template.Value("Overall Height to Corners", template.Value("Height to Corners", template.Value("Overall Height to Invert Corners", 0)));
        bool flatInvert = template.Value("Flat Invert", 0) >= 0.5;
        double dish = flatInvert ? 0 : template.Value("Invert Dish", 0);
        if (template.GeometryType is not GeometryType.CircularTunnel && height <= 0) messages.Add("Height must be greater than zero.");
        if (dish < 0) messages.Add("Invert Dish cannot be negative.");

        switch (template.GeometryType)
        {
            case GeometryType.CircularTunnel:
            case GeometryType.CircularShaft:
                if (template.Value("Radius", 0) <= 0) messages.Add("Radius must be greater than zero.");
                break;
            case GeometryType.DShapeTunnel:
                double invertedRadius = template.Value("Radius", 0);
                double invertedWidth = template.Value("Width", 0);
                if (invertedRadius <= 0) messages.Add("Radius must be greater than zero.");
                if (invertedWidth <= 0) messages.Add("Width must be greater than zero.");
                if (invertedRadius > 0 && invertedWidth > 0 && invertedRadius < invertedWidth / 2.0) messages.Add("Radius < Width/2.");
                break;
            case GeometryType.CircularHorseshoeTunnel:
                double circularHorseRadius = template.Value("Radius", 0);
                if (circularHorseRadius <= 0) messages.Add("Radius must be greater than zero.");
                if (circularHorseRadius > 0 && height > 0)
                {
                    double topY = (height + dish) / 2.0;
                    double invertCornerY = topY - height;
                    double mainCenterY = topY - circularHorseRadius;
                    if (Math.Abs(invertCornerY - mainCenterY) > circularHorseRadius)
                    {
                        messages.Add("Radius too small for height/dish.");
                    }
                }
                break;
            case GeometryType.HorseshoeTunnel:
                double horseRadius = template.Value("Radius", 0);
                double invertWidth = template.Value("Invert Width", 0);
                if (horseRadius <= 0) messages.Add("Radius must be greater than zero.");
                if (invertWidth <= 0) messages.Add("Invert Width must be greater than zero.");
                if (horseRadius > 0 && height > 0 && invertWidth > 0)
                {
                    double topY = (height + dish) / 2.0;
                    double invertCornerY = topY - height;
                    double centerY = topY - horseRadius;
                    double distance = Math.Sqrt(Math.Pow(invertWidth / 2.0, 2) + Math.Pow(invertCornerY - centerY, 2));
                    if (distance < horseRadius) messages.Add("No tangent wall. Increase height/width or reduce radius.");
                }
                break;
            case GeometryType.CurvedHorseshoeTunnel:
                double crownRadius = template.Value("Crown Radius", 0);
                double sidewallRadius = template.Value("Sidewall Radius", 0);
                double curvedInvertWidth = template.Value("Invert Width", 0);
                if (crownRadius <= 0) messages.Add("Crown Radius must be greater than zero.");
                if (sidewallRadius <= 0) messages.Add("Sidewall Radius must be greater than zero.");
                if (curvedInvertWidth <= 0) messages.Add("Invert Width must be greater than zero.");
                if (sidewallRadius > 0 && crownRadius > 0 && sidewallRadius <= crownRadius) messages.Add("Sidewall Radius must be greater than Crown Radius.");
                if (crownRadius > 0 && sidewallRadius > crownRadius && height > 0 && curvedInvertWidth > 0)
                {
                    double topY = (height + dish) / 2.0;
                    double invertCornerY = topY - height;
                    double crownCenterY = topY - crownRadius;
                    double vx = curvedInvertWidth / 2.0;
                    double vy = invertCornerY - crownCenterY;
                    double vLen = Math.Sqrt(vx * vx + vy * vy);
                    double k = sidewallRadius - crownRadius;
                    if (vLen <= TunnelSectionCatalog.GeometryTolerance)
                    {
                        messages.Add("Invert corner coincides with crown centre.");
                    }
                    else
                    {
                        double m = (sidewallRadius * sidewallRadius - vLen * vLen - k * k) / (2.0 * k);
                        double ratio = m / vLen;
                        if (ratio < -1.0 - 1e-9 || ratio > 1.0 + 1e-9)
                        {
                            messages.Add("No valid tangent solution for these radii/height/width.");
                        }
                    }
                }
                break;
        }

        return messages;
    }

    private void ApplyAndClose()
    {
        ReadGridToTemplate();
        List<string> validationMessages = ValidateTemplate(_selected);
        if (validationMessages.Count > 0)
        {
            MessageBox.Show("Please correct the cross-section inputs before applying this section." + Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, validationMessages), "Invalid Parameter Combination", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Result.GeometryType = _selected.GeometryType;
        TunnelSectionProfile profile = BuildProfile(_selected);
        Result.Width = SemanticWidth(_selected, profile);
        Result.Height = SemanticHeight(_selected, profile);
        Result.ArchRadius = _selected.Value("Crown Radius", _selected.Value("Radius", profile.Parameters.GetValueOrDefault("Radius", Result.Width / 2.0)));
        Result.InvertDish = _selected.Value("Invert Dish", 0);
        Result.SidewallRadius = _selected.Value("Sidewall Radius", 0);
        Result.FlatInvert = _selected.Value("Flat Invert", Result.FlatInvert ? 1 : 0) >= 0.5;
        Result.SidewallHeight = profile.Parameters.GetValueOrDefault("SpringlineY", profile.Parameters.GetValueOrDefault("InvertCornerY", 0));
        Result.Advance = (double)_advance.Value;
        Result.ContourQualityTargetSetting = _contourQuality.SelectedItem is string cq && Enum.TryParse(cq, out ContourQualityTarget parsed) ? parsed : ContourQualityTarget.Normal;
        if (Result.GeometryType is GeometryType.CircularTunnel or GeometryType.CircularShaft)
        {
            Result.FlatInvert = false;
            Result.InvertDish = 0;
            Result.SidewallRadius = 0;
        }
        DialogResult = DialogResult.OK;
        Close();
    }

    private static Dictionary<string, SectionTemplate> BuildTemplates(DesignInput input)
    {
        const double typicalWidth = 6.2;
        const double typicalHeight = 5.8;
        static bool Current(DesignInput input, GeometryType type) => input.GeometryType == type || (type == GeometryType.CircularTunnel && input.GeometryType == GeometryType.CircularShaft);
        static bool UseCurrentSection(DesignInput input, GeometryType type) => Current(input, type) && (input.ArchRadius > 0 || input.InvertDish > 0 || input.SidewallRadius > 0 || !input.FlatInvert);
        static double PositiveOr(double value, double fallback) => value > 0 ? value : fallback;
        static double DishOr(DesignInput input, GeometryType type, double fallback) => UseCurrentSection(input, type) ? Math.Max(0, input.InvertDish) : fallback;
        static double FlatOr(DesignInput input, GeometryType type, bool fallback) => UseCurrentSection(input, type) ? input.FlatInvert ? 1 : 0 : fallback ? 1 : 0;

        double invertedDWidth = UseCurrentSection(input, GeometryType.DShapeTunnel) ? PositiveOr(input.Width, typicalWidth) : typicalWidth;
        double invertedDHeight = UseCurrentSection(input, GeometryType.DShapeTunnel) ? PositiveOr(input.Height, typicalHeight) : typicalHeight;
        double invertedDRadius = UseCurrentSection(input, GeometryType.DShapeTunnel) ? PositiveOr(input.ArchRadius, 4.0) : 4.0;
        if (invertedDRadius < invertedDWidth / 2.0) invertedDRadius = invertedDWidth / 2.0;

        double circularRadius = UseCurrentSection(input, GeometryType.CircularTunnel) ? PositiveOr(input.ArchRadius, Math.Min(PositiveOr(input.Width, typicalWidth), PositiveOr(input.Height, typicalWidth)) / 2.0) : 3.1;

        double circularHorseRadius = UseCurrentSection(input, GeometryType.CircularHorseshoeTunnel) ? PositiveOr(input.ArchRadius, 4.0) : 4.0;
        double circularHorseHeight = UseCurrentSection(input, GeometryType.CircularHorseshoeTunnel) ? PositiveOr(input.Height, 5.5) : 5.5;

        double horseWidth = UseCurrentSection(input, GeometryType.HorseshoeTunnel) ? PositiveOr(input.Width, typicalWidth) : typicalWidth;
        double horseHeight = UseCurrentSection(input, GeometryType.HorseshoeTunnel) ? PositiveOr(input.Height, typicalHeight) : typicalHeight;
        double horseRadius = UseCurrentSection(input, GeometryType.HorseshoeTunnel) ? PositiveOr(input.ArchRadius, 3.2) : 3.2;

        double curvedWidth = UseCurrentSection(input, GeometryType.CurvedHorseshoeTunnel) ? PositiveOr(input.Width, typicalWidth) : typicalWidth;
        double curvedHeight = UseCurrentSection(input, GeometryType.CurvedHorseshoeTunnel) ? PositiveOr(input.Height, 6.2) : 6.2;
        double curvedCrownRadius = UseCurrentSection(input, GeometryType.CurvedHorseshoeTunnel) ? PositiveOr(input.ArchRadius, 3.2) : 3.2;
        double curvedSidewallRadius = UseCurrentSection(input, GeometryType.CurvedHorseshoeTunnel) ? PositiveOr(input.SidewallRadius, 8.0) : 8.0;
        if (curvedSidewallRadius <= curvedCrownRadius) curvedSidewallRadius = curvedCrownRadius + 4.0;

        return new Dictionary<string, SectionTemplate>(StringComparer.OrdinalIgnoreCase)
        {
            ["Inverted D"] = new("Inverted D", GeometryType.DShapeTunnel, "Crown radius, vertical sidewalls and a flat bottom.", [
                new("Radius", invertedDRadius),
                new("Overall Height to Corners", invertedDHeight),
                new("Width", invertedDWidth)
            ]),
            ["Circular"] = new("Circular", GeometryType.CircularTunnel, "Circular tunnel section generated as a full circle centred on the insertion point (0,0).", [
                new("Radius", circularRadius)
            ]),
            ["Circular Horseshoe"] = new("Circular Horseshoe", GeometryType.CircularHorseshoeTunnel, "Circular Horseshoe uses one main radius and a flat or dished invert between the invert corners.", [
                new("Radius", circularHorseRadius),
                new("Height to Corners", circularHorseHeight),
                new("Invert Dish", DishOr(input, GeometryType.CircularHorseshoeTunnel, 0.4)),
                new("Flat Invert", FlatOr(input, GeometryType.CircularHorseshoeTunnel, false))
            ]),
            ["Horseshoe"] = new("Horseshoe", GeometryType.HorseshoeTunnel, "Horseshoe uses a main crown/side radius, tangent sidewalls, and a flat or dished invert.", [
                new("Radius", horseRadius),
                new("Overall Height to Corners", horseHeight),
                new("Invert Width", horseWidth),
                new("Invert Dish", DishOr(input, GeometryType.HorseshoeTunnel, 0.35)),
                new("Flat Invert", FlatOr(input, GeometryType.HorseshoeTunnel, false))
            ]),
            ["Curved Horseshoe"] = new("Curved Horseshoe", GeometryType.CurvedHorseshoeTunnel, "Curved Horseshoe uses separate crown and sidewall radii with a flat or dished invert.", [
                new("Crown Radius", curvedCrownRadius),
                new("Overall Height to Invert Corners", curvedHeight),
                new("Sidewall Radius", curvedSidewallRadius),
                new("Invert Width", curvedWidth),
                new("Invert Dish", DishOr(input, GeometryType.CurvedHorseshoeTunnel, 0.35)),
                new("Flat Invert", FlatOr(input, GeometryType.CurvedHorseshoeTunnel, false))
            ])
        };
    }

    private static (double Area, double Perimeter) SectionMetrics(SectionTemplate template)
    {
        TunnelSectionProfile profile = BuildProfile(template);
        return (profile.Area, profile.Perimeter);
    }

    private static double SemanticWidth(SectionTemplate template, TunnelSectionProfile profile) => template.GeometryType switch
    {
        GeometryType.DShapeTunnel => template.Value("Width", profile.Width),
        GeometryType.HorseshoeTunnel or GeometryType.CurvedHorseshoeTunnel => template.Value("Invert Width", profile.Width),
        _ => profile.Width
    };

    private static double SemanticHeight(SectionTemplate template, TunnelSectionProfile profile) => template.GeometryType switch
    {
        GeometryType.CircularTunnel or GeometryType.CircularShaft => profile.Height,
        GeometryType.CircularHorseshoeTunnel => template.Value("Height to Corners", profile.Height),
        GeometryType.CurvedHorseshoeTunnel => template.Value("Overall Height to Invert Corners", profile.Height),
        _ => template.Value("Overall Height to Corners", profile.Height)
    };

    private static TunnelSectionProfile BuildProfile(SectionTemplate template)
    {
        double width = Math.Max(1, template.Value("Width", template.Value("Diameter", 5)));
        double height = Math.Max(1, template.Value("Overall Height to Corners", template.Value("Height to Corners", template.Value("Overall Height to Invert Corners", template.Value("Overall Height", template.Value("Height", template.Value("Diameter", 5)))))));
        bool flatInvert = template.Value("Flat Invert", 0) >= 0.5;
        return template.GeometryType switch
        {
            GeometryType.CircularTunnel or GeometryType.CircularShaft => TunnelSectionCatalog.CreateCircular(template.Value("Radius", Math.Max(0.5, width / 2.0)), template.GeometryType),
            GeometryType.DShapeTunnel => TunnelSectionCatalog.CreateInvertedD(template.Value("Width", width), height, template.Value("Radius", Math.Max(width / 2.0, height / 2.0))),
            GeometryType.CircularHorseshoeTunnel => TunnelSectionCatalog.CreateCircularHorseshoe(template.Value("Radius", Math.Max(width / 2.0, height / 2.0)), height, template.Value("Invert Dish", 0), flatInvert),
            GeometryType.CurvedHorseshoeTunnel => TunnelSectionCatalog.CreateCurvedHorseshoe(template.Value("Crown Radius", Math.Max(width / 2.0, height / 2.0)), height, template.Value("Sidewall Radius", Math.Max(width, height) * 2.0), template.Value("Invert Width", width), template.Value("Invert Dish", 0), flatInvert),
            _ => TunnelSectionCatalog.CreateHorseshoe(template.Value("Radius", Math.Max(width / 2.0, height / 2.0)), height, template.Value("Invert Width", width), template.Value("Invert Dish", 0), flatInvert)
        };
    }

    private static DesignInput CloneInput(DesignInput source) => new()
    {
        ProjectName = source.ProjectName,
        TunnelName = source.TunnelName,
        Chainage = source.Chainage,
        ChainageMeters = source.ChainageMeters,
        OriginX = source.OriginX,
        OriginY = source.OriginY,
        OriginZ = source.OriginZ,
        AzimuthDegrees = source.AzimuthDegrees,
        GradientPercent = source.GradientPercent,
        GeometryType = source.GeometryType,
        Width = source.Width,
        Height = source.Height,
        ArchRadius = source.ArchRadius,
        SidewallHeight = source.SidewallHeight,
        InvertDish = source.InvertDish,
        SidewallRadius = source.SidewallRadius,
        FlatInvert = source.FlatInvert,
        Advance = source.Advance,
        ContourQualityTargetSetting = source.ContourQualityTargetSetting,
        OverbreakAllowance = source.OverbreakAllowance
    };

    private sealed record SectionTemplate(string Name, GeometryType GeometryType, string Note, List<SectionProperty> Properties)
    {
        public double Value(string name, double fallback = 0)
        {
            SectionProperty? property = Properties.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            return property?.Value ?? fallback;
        }
    }

    private sealed record SectionProperty(string Name, double Value)
    {
        public double Value { get; set; } = Value;
        public bool IsBoolean => Name.Equals("Flat Invert", StringComparison.OrdinalIgnoreCase);
    }
}
