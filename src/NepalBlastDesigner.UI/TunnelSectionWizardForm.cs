using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.UI;

public sealed class TunnelSectionWizardForm : Form
{
    private readonly DataGridView _properties = new() { Dock = DockStyle.Top, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false };
    private readonly TextBox _note = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, BackColor = Color.FromArgb(248, 248, 248) };
    private readonly Label _validation = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(6), BackColor = Color.FromArgb(255, 248, 248), ForeColor = Color.FromArgb(170, 0, 0) };
    private readonly TunnelSectionPreviewControl _preview = new() { Dock = DockStyle.Fill };
    private readonly NumericUpDown _advance = new() { DecimalPlaces = 2, Minimum = 0.1m, Maximum = 10m, Increment = 0.1m };
    private readonly ComboBox _contourQuality = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label _areaPerimeter = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
    private readonly FlowLayoutPanel _thumbStrip = new() { Dock = DockStyle.Fill, WrapContents = false, AutoScroll = true, Padding = new Padding(4) };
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
        Width = 980;
        Height = 680;
        MinimumSize = new Size(880, 600);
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
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 116)); // fits 96px thumbnails + margins
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        Controls.Add(root);

        GroupBox shapes = new() { Text = "Tunnel Shape", Dock = DockStyle.Fill };
        BuildThumbnails();
        shapes.Controls.Add(_thumbStrip);
        root.Controls.Add(shapes, 0, 0);

        TableLayoutPanel middle = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
        middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));

        GroupBox preview = new() { Text = "Preview", Dock = DockStyle.Fill };
        preview.Controls.Add(_preview);
        middle.Controls.Add(preview, 0, 0);

        // S9 (a) fix (2026-08-23): propertyBox used to be AutoSize inside an AutoSize row, sized
        // only from commonFields (~60px) - the DataGridView (docked Top but not part of that
        // AutoSize measurement) got ~0px of client area and every per-shape dimension field was
        // invisible. Explicit Percent/AutoSize rows inside a non-AutoSize GroupBox give the grid
        // real, resizable space regardless of how many properties a shape has.
        TableLayoutPanel inputsColumn = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        inputsColumn.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        inputsColumn.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
        inputsColumn.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        GroupBox propertyBox = new() { Text = "Dimensions (per shape)", Dock = DockStyle.Fill, AutoSize = false };
        TableLayoutPanel propertyLayout = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        propertyLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        propertyLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        ConfigurePropertyGrid();
        _properties.Dock = DockStyle.Fill;
        TableLayoutPanel commonFields = new() { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true, Padding = new Padding(8, 6, 8, 2) };
        commonFields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180)); // fits "Contour quality (record only)"
        commonFields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddCommonRow(commonFields, "Advance [m]", _advance, "Advance");
        _contourQuality.Items.AddRange(Enum.GetNames<ContourQualityTarget>());
        AddCommonRow(commonFields, "Contour quality", _contourQuality, "ContourQualityTargetSetting");
        propertyLayout.Controls.Add(_properties, 0, 0);
        propertyLayout.Controls.Add(commonFields, 0, 1);
        propertyBox.Controls.Add(propertyLayout);
        inputsColumn.Controls.Add(propertyBox, 0, 0);
        GroupBox validationBox = new() { Text = "Validation", Dock = DockStyle.Fill };
        validationBox.Controls.Add(_validation);
        inputsColumn.Controls.Add(validationBox, 0, 1);
        GroupBox noteBox = new() { Text = "Note", Dock = DockStyle.Fill };
        noteBox.Controls.Add(_note);
        inputsColumn.Controls.Add(noteBox, 0, 2);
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
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        footer.Controls.Add(buttons, 1, 0);
        root.Controls.Add(footer, 0, 2);

        AcceptButton = ok;
        CancelButton = cancel;
        EngineeringDialogStyle.Apply(this, "Define tunnel section",
            "Choose a standard section and edit dimensions in metres. Coordinates are local to the face insertion point (0,0); project-grid coordinates remain separate.", ok);
    }

    private static void AddCommonRow(TableLayoutPanel table, string label, Control editor, string guideKey)
    {
        int row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        // UI-33: keep the short caption (narrow column) but say when the value is record only,
        // and give the full guide text as a tooltip.
        InputGuideEntry? guide = DesignInputGuide.Find(guideKey);
        string text = guide?.Use == InputUse.RecordOnly ? label + " (record only)" : label;
        Label caption = new() { Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
        table.Controls.Add(caption, 0, row);
        editor.Dock = DockStyle.Fill;
        table.Controls.Add(editor, 1, row);
        if (guide is not null) EngineeringDialogStyle.AttachGuide(caption, editor, guide);
    }

    private void BuildThumbnails()
    {
        foreach ((string name, SectionTemplate template) in _templates)
        {
            // S9 (a): thumbnails were 84x82 with a 64x44 sketch, below the V6 spec's >=96px ask.
            Button button = new()
            {
                Width = 96, Height = 96, Margin = new Padding(3),
                TextAlign = ContentAlignment.BottomCenter, ImageAlign = ContentAlignment.TopCenter,
                Text = name, Font = new Font("Segoe UI", 7.5f), FlatStyle = FlatStyle.Flat,
                Image = RenderShapeThumbnail(template, new Size(84, 56)), Tag = name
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
        _properties.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Property", ReadOnly = true, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 62 });
        _properties.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Value", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 38 });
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
        _properties.Rows.Clear();
        foreach (SectionProperty property in template.Properties)
        {
            int rowIndex = _properties.Rows.Add(property.Name, property.IsBoolean ? property.Value >= 0.5 : property.Value.ToString("0.###", CultureInfo.InvariantCulture));
            if (property.IsBoolean)
            {
                _properties.Rows[rowIndex].Cells[1] = new DataGridViewCheckBoxCell { Value = property.Value >= 0.5 };
            }
        }
        _note.Text = template.Note;
        ApplyFlatInvertState();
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
        ApplyFlatInvertState();
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        _note.Text = _selected.Note;
        List<string> validationMessages = ValidateTemplate(_selected);
        if (validationMessages.Count > 0)
        {
            _areaPerimeter.Text = "Area: -   Perimeter: -";
            _validation.ForeColor = Color.FromArgb(170, 0, 0);
            _validation.BackColor = Color.FromArgb(255, 238, 238);
            _validation.Text = "Invalid Parameter Combination: " + string.Join(" ", validationMessages);
            _preview.LoadTemplate(null);
            return;
        }

        (double area, double perimeter) = SectionMetrics(_selected);
        _areaPerimeter.Text = $"Area: {area:0.###} m2      Perimeter: {perimeter:0.###} m";
        _validation.ForeColor = Color.FromArgb(35, 105, 55);
        _validation.BackColor = Color.FromArgb(246, 255, 248);
        _validation.Text = "OK";
        _preview.LoadTemplate(_selected);
        if (_shapeButtons.TryGetValue(_selectedName, out Button? thumb)) thumb.Image = RenderShapeThumbnail(_selected, new Size(64, 44));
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
                        row.DefaultCellStyle.BackColor = Color.FromArgb(235, 235, 235);
                        row.DefaultCellStyle.ForeColor = Color.FromArgb(105, 105, 105);
                    }
                    else
                    {
                        row.Cells[1].ReadOnly = false;
                        row.DefaultCellStyle.BackColor = Color.White;
                        row.DefaultCellStyle.ForeColor = Color.Black;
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

    private sealed class TunnelSectionPreviewControl : Control
    {
        private SectionTemplate? _template;

        public TunnelSectionPreviewControl()
        {
            DoubleBuffered = true;
            BackColor = Color.White;
        }

        public void LoadTemplate(SectionTemplate? template)
        {
            _template = template;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            DrawGrid(e.Graphics);
            if (_template is null) return;

            List<PointF> points = BuildPoints(_template);
            if (points.Count < 2) return;
            RectangleF bounds = BoundsOf(points);
            float scale = Math.Min((Width - 70) / Math.Max(1, bounds.Width), (Height - 70) / Math.Max(1, bounds.Height));
            float cx = Width / 2f;
            float cy = Height / 2f;
            float centerX = bounds.Left + bounds.Width / 2f;
            float centerY = bounds.Top + bounds.Height / 2f;
            PointF Map(PointF p) => new(cx + (p.X - centerX) * scale, cy - (p.Y - centerY) * scale);
            using Pen section = new(Color.Red, 2);
            PointF[] mapped = points.Select(Map).ToArray();
            e.Graphics.DrawPolygon(section, mapped);
            DrawDimensions(e.Graphics, _template, bounds, scale, cx, cy);
        }

        private void DrawGrid(Graphics g)
        {
            using Pen minor = new(Color.FromArgb(210, 225, 246)) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot };
            using Pen axis = new(Color.Black, 1);
            for (int x = Width / 2; x < Width; x += 86) g.DrawLine(minor, x, 0, x, Height);
            for (int x = Width / 2; x >= 0; x -= 86) g.DrawLine(minor, x, 0, x, Height);
            for (int y = Height / 2; y < Height; y += 86) g.DrawLine(minor, 0, y, Width, y);
            for (int y = Height / 2; y >= 0; y -= 86) g.DrawLine(minor, 0, y, Width, y);
            g.DrawLine(axis, Width / 2, 0, Width / 2, Height);
            g.DrawLine(axis, 0, Height / 2, Width, Height / 2);
            TextRenderer.DrawText(g, "0", Font, new Point(Width / 2 + 4, Height / 2 + 4), Color.Black);
        }

        private static List<PointF> BuildPoints(SectionTemplate template)
        {
            TunnelSectionProfile profile = BuildProfile(template);
            return profile.SampledBoundary.Select(p => new PointF((float)p.X, (float)p.Y)).ToList();
        }

        private static RectangleF BoundsOf(IReadOnlyCollection<PointF> points)
        {
            float minX = points.Min(p => p.X);
            float maxX = points.Max(p => p.X);
            float minY = points.Min(p => p.Y);
            float maxY = points.Max(p => p.Y);
            return new RectangleF(minX, minY, Math.Max(1, maxX - minX), Math.Max(1, maxY - minY));
        }

        private void DrawDimensions(Graphics g, SectionTemplate template, RectangleF bounds, float scale, float cx, float cy)
        {
            double width = template.Value("Width", template.Value("Invert Width", bounds.Width));
            double height = template.Value("Overall Height to Corners", template.Value("Height to Corners", template.Value("Overall Height to Invert Corners", bounds.Height)));
            string widthText = $"W {width:0.##} m";
            string heightText = $"H {height:0.##} m";

            // S9 (a) fix (2026-08-23): the profile outline is drawn Y-up in world space but
            // mapped to screen Y-down, so the screen-bottom edge corresponds to bounds.Top (the
            // minimum world Y) and vice-versa. Real ISO dimension chains replace the old floating
            // "W ..." / "H ..." strings that sat on top of the axis lines.
            float centerX = bounds.Left + bounds.Width / 2f;
            float centerY = bounds.Top + bounds.Height / 2f;
            float left = cx + (bounds.Left - centerX) * scale;
            float right = cx + (bounds.Right - centerX) * scale;
            float screenBottom = cy - (bounds.Top - centerY) * scale;
            float screenTop = cy - (bounds.Bottom - centerY) * scale;

            DimensionRenderer.DrawLinear(g, new PointF(left, screenBottom), new PointF(right, screenBottom), 18f, widthText, Font);
            DimensionRenderer.DrawLinear(g, new PointF(left, screenTop), new PointF(left, screenBottom), 20f, heightText, Font);
        }
    }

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
