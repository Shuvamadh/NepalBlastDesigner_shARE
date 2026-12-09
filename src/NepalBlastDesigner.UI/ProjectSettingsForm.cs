using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.UI;

public sealed class ProjectSettingsForm : Form
{
    private readonly ListBox _categories = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly Panel _content = new() { Dock = DockStyle.Fill, BackColor = SystemColors.Control };
    private readonly Dictionary<string, Control> _fields = new(StringComparer.OrdinalIgnoreCase);
    private readonly ProjectSettings _settings;
    private readonly DesignInput _input;
    private string _currentCategory = "";

    public ProjectSettings Settings { get; private set; }
    public DesignInput Input { get; private set; }

    public ProjectSettingsForm(ProjectSettings settings, DesignInput? input = null)
    {
        _settings = Clone(settings);
        _input = DesignInputClone.From(input ?? new DesignInput());
        Settings = Clone(settings);
        Input = DesignInputClone.From(_input);
        Text = "Project Settings";
        Width = 860;
        Height = 700;
        MinimumSize = new Size(780, 620);
        StartPosition = FormStartPosition.CenterParent;
        Build();
    }

    private void Build()
    {
        TableLayoutPanel root = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            Padding = new Padding(8)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        Controls.Add(root);

        _categories.Items.AddRange(new object[]
        {
            "Project / Round",
            "Organization",
            "Units",
            "Coordinates",
            "Geometry Defaults",
            "Design Methods",
            "Blast Defaults",
            "Safety / Vibration",
            "Drawing / Reports",
            "Learning / Data"
        });
        _categories.SelectedIndexChanged += (_, _) => BuildCategory(Convert.ToString(_categories.SelectedItem, CultureInfo.InvariantCulture) ?? "Organization");
        _categories.ItemHeight = 28;
        root.Controls.Add(_categories, 0, 0);
        root.Controls.Add(_content, 1, 0);

        FlowLayoutPanel buttons = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 8, 0, 0) };
        Button ok = new() { Text = "OK", Width = 82, DialogResult = DialogResult.OK };
        Button cancel = new() { Text = "Cancel", Width = 82, DialogResult = DialogResult.Cancel };
        Button defaults = new() { Text = "Default...", Width = 92 };
        ok.Click += (_, _) => ApplyAndClose();
        defaults.Click += (_, _) => LoadDefaults();
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        buttons.Controls.Add(defaults);
        root.SetColumnSpan(buttons, 2);
        root.Controls.Add(buttons, 0, 1);

        _categories.SelectedIndex = 0;
        AcceptButton = ok;
        CancelButton = cancel;
        EngineeringDialogStyle.Apply(this, "Project settings",
            "Set project identity, coordinate basis, design method, safety criteria and report defaults. Round-specific engineering inputs remain in their dedicated dialogs.", ok);
    }

    private void BuildCategory(string category)
    {
        if (_fields.Count > 0) CopyInto(ReadSettings(), _settings);
        if (_currentCategory == "Project / Round") ReadProjectFields();
        _currentCategory = category;
        _fields.Clear();
        _content.Controls.Clear();
        TableLayoutPanel table = new()
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            Padding = new Padding(26, 18, 18, 18)
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _content.Controls.Add(table);
        AddCategoryHeader(table, category, CategoryDescription(category));

        switch (category)
        {
            case "Project / Round":
                Add(table, "Project", TextBox("ProjectName", _input.ProjectName));
                Add(table, "Tunnel / shaft", TextBox("TunnelName", _input.TunnelName));
                Add(table, "Chainage", TextBox("Chainage", _input.Chainage));
                Add(table, "Drawing number", TextBox("DrawingNo", _input.DrawingNo));
                Add(table, "Revision", TextBox("Revision", _input.Revision));
                Add(table, "Design date", TextBox("DesignDate", _input.DesignDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
                Add(table, "Prepared by", TextBox("PreparedBy", _input.PreparedBy));
                Add(table, "Checked by", TextBox("CheckedBy", _input.CheckedBy));
                Add(table, "Approved by", TextBox("ApprovedBy", _input.ApprovedBy));
                break;
            case "Organization":
                Add(table, "Organization", TextBox("OrganizationName", _settings.OrganizationName));
                Add(table, "Project code", TextBox("ProjectCode", _settings.ProjectCode));
                Add(table, "Location / basin", TextBox("Location", _settings.Location));
                Add(table, "Owner / client", TextBox("OwnerClient", _settings.OwnerClient));
                Add(table, "Contractor", TextBox("Contractor", _settings.Contractor));
                Add(table, "Designer", TextBox("Designer", _settings.Designer));
                Add(table, "Notes", TextBox("Notes", _settings.Notes, multiline: true));
                break;
            case "Units":
                Add(table, "Unit system", Combo("UnitSystem", _settings.UnitSystem, "Metric"));
                Add(table, "Length units", Combo("LengthUnit", _settings.LengthUnit, "meters", "millimeters"));
                Add(table, "Stress units", Combo("StressUnit", _settings.StressUnit, "MPa", "kPa"));
                Add(table, "Mass units", Combo("MassUnit", _settings.MassUnit, "kg", "tonnes"));
                Add(table, "Time units", Combo("TimeUnit", _settings.TimeUnit, "seconds", "milliseconds"));
                break;
            case "Coordinates":
                Add(table, "Coordinate system", Combo("CoordinateSystem", _settings.CoordinateSystem, "Project Grid", "UTM", "Local Tunnel Grid"));
                Add(table, "0 chainage X", TextBox("DefaultOriginX", _settings.DefaultOriginX));
                Add(table, "0 chainage Y", TextBox("DefaultOriginY", _settings.DefaultOriginY));
                Add(table, "0 chainage Z", TextBox("DefaultOriginZ", _settings.DefaultOriginZ));
                Add(table, "Default azimuth deg", TextBox("DefaultAzimuthDegrees", _settings.DefaultAzimuthDegrees));
                Add(table, "Default gradient %", TextBox("DefaultGradientPercent", _settings.DefaultGradientPercent));
                break;
            case "Geometry Defaults":
                Add(table, "Default geometry", GeometryCombo("DefaultGeometryType", _settings.DefaultGeometryType));
                Add(table, "Default width m", TextBox("DefaultWidth", _settings.DefaultWidth));
                Add(table, "Default height m", TextBox("DefaultHeight", _settings.DefaultHeight));
                Add(table, "Default advance m", TextBox("DefaultAdvance", _settings.DefaultAdvance));
                break;
            case "Design Methods":
                BuildDesignMethodsCategory(table);
                break;
            case "Blast Defaults":
                Add(table, "Drilling equipment", EnumCombo("DefaultDrillingEquipment", _settings.DefaultDrillingEquipment));
                Add(table, "Detonator system", EnumCombo("DefaultDetonatorSystem", _settings.DefaultDetonatorSystem));
                Add(table, "Max charge/delay kg", TextBox("DefaultMaxChargePerDelay", _settings.DefaultMaxChargePerDelay));
                break;
            case "Safety / Vibration":
                ComboBox preset = Combo("DefaultPpvStructurePreset", _settings.DefaultPpvStructurePreset,
                    VibrationLimitCatalog.Entries.Select(e => $"{e.StructureType} | {e.DistanceRange}").ToArray());
                preset.SelectedIndexChanged += (_, _) => ApplyPpvPreset(preset);
                Add(table, "PPV structure preset", preset);
                Add(table, "Site constant K", TextBox("DefaultPpvSiteConstantK", _settings.DefaultPpvSiteConstantK));
                Add(table, "Attenuation alpha", TextBox("DefaultPpvAttenuationAlpha", _settings.DefaultPpvAttenuationAlpha));
                Add(table, "Receiver distance m", TextBox("DefaultVibrationDistance", _settings.DefaultVibrationDistance));
                Add(table, "Default PPV limit mm/s", TextBox("DefaultPpvLimit", _settings.DefaultPpvLimit));
                Add(table, "Require engineer approval for exports", Check("RequireEngineerApprovalForExports", _settings.RequireEngineerApprovalForExports));
                break;
            case "Drawing / Reports":
                Add(table, "Drawing sheet", Combo("DrawingSheetSize", _settings.DrawingSheetSize, "A1 Landscape", "A2 Landscape", "A3 Landscape"));
                Add(table, "Drawing scale", Combo("DrawingScale", _settings.DrawingScale, "Auto Fit", "1:50", "1:100", "1:200"));
                Add(table, "Report language", Combo("ReportLanguage", _settings.ReportLanguage, "English"));
                Add(table, "Include decision-support JSON", Check("IncludeDecisionSupportJson", _settings.IncludeDecisionSupportJson));
                break;
            case "Learning / Data":
                Add(table, "Enable local learning", Check("EnableLocalLearning", _settings.EnableLocalLearning));
                Add(table, "Minimum calibration rounds", TextBox("MinimumCalibrationRounds", _settings.MinimumCalibrationRounds));
                Add(table, "Allow anonymized export", Check("AllowAnonymizedExport", _settings.AllowAnonymizedExport));
                break;
        }
    }

    private void BuildDesignMethodsCategory(TableLayoutPanel table)
    {
        ComboBox method = EnumCombo("DefaultBlastDesignMethod", _settings.DefaultBlastDesignMethod);
        ComboBox cut = EnumCombo("DefaultCutMethod", _settings.DefaultCutMethod);
        TextBox supported = TextBox("DesignMethodSupportedCuts", "", multiline: true, readOnly: true);
        TextBox basis = TextBox("DesignMethodBasis", "", multiline: true, readOnly: true);
        TextBox library = TextBox("DesignMethodLibrary", MethodLibraryText(), multiline: true, readOnly: true);
        supported.Height = 64;
        basis.Height = 86;
        library.Height = 190;

        void RefreshMethodInfo()
        {
            BlastDesignMethod selectedMethod = method.SelectedItem is BlastDesignMethod m ? m : _settings.DefaultBlastDesignMethod;
            CutMethod selectedCut = cut.SelectedItem is CutMethod c ? c : _settings.DefaultCutMethod;
            BlastDesignMethodInfo info = BlastDesignMethodCatalog.Get(selectedMethod);
            bool compatible = BlastDesignMethodCatalog.SupportsCut(selectedMethod, selectedCut);
            supported.Text = compatible
                ? $"Supported for selected cut: {BlastDesignMethodCatalog.DisplayCut(selectedCut)}\r\nSupported cuts: {info.SupportedCutsText}"
                : $"Not supported for selected cut: {BlastDesignMethodCatalog.DisplayCut(selectedCut)}\r\nSupported cuts: {info.SupportedCutsText}";
            basis.Text = $"{info.DisplayName}\r\n{info.Basis}\r\n\r\n{info.ApplicationNotes}";
            supported.BackColor = compatible ? Color.FromArgb(232, 245, 233) : Color.FromArgb(255, 243, 224);
        }

        method.SelectedIndexChanged += (_, _) => RefreshMethodInfo();
        cut.SelectedIndexChanged += (_, _) => RefreshMethodInfo();

        Add(table, "Blast design method", method);
        Add(table, "Default cut method", cut);
        Add(table, "Compatibility", supported);
        Add(table, "Method basis", basis);
        Add(table, "Method library", library);
        RefreshMethodInfo();
    }

    private static string MethodLibraryText() =>
        string.Join(Environment.NewLine + Environment.NewLine, BlastDesignMethodCatalog.All.Select(i =>
            $"{i.DisplayName}: supports {i.SupportedCutsText}.{Environment.NewLine}{i.ApplicationNotes}"));

    private void ApplyAndClose()
    {
        CopyInto(ReadSettings(), _settings);
        if (_currentCategory == "Project / Round") ReadProjectFields();
        List<string> errors = [];
        if (string.IsNullOrWhiteSpace(_input.ProjectName)) errors.Add("Project name is required.");
        if (string.IsNullOrWhiteSpace(_input.TunnelName)) errors.Add("Tunnel or shaft name is required.");
        if (!EngineeringDialogStyle.ShowValidation(this, "Project Settings", errors)) return;
        Settings = ReadSettings();
        Input = DesignInputClone.From(_input);
        DialogResult = DialogResult.OK;
        Close();
    }

    private void LoadDefaults()
    {
        ProjectSettings defaults = new();
        CopyInto(defaults, _settings);
        BuildCategory(Convert.ToString(_categories.SelectedItem, CultureInfo.InvariantCulture) ?? "Organization");
    }

    private ProjectSettings ReadSettings()
    {
        ProjectSettings result = Clone(_settings);
        result.OrganizationName = Str("OrganizationName", result.OrganizationName);
        result.ProjectCode = Str("ProjectCode", result.ProjectCode);
        result.Location = Str("Location", result.Location);
        result.OwnerClient = Str("OwnerClient", result.OwnerClient);
        result.Contractor = Str("Contractor", result.Contractor);
        result.Designer = Str("Designer", result.Designer);
        result.UnitSystem = Str("UnitSystem", result.UnitSystem);
        result.LengthUnit = Str("LengthUnit", result.LengthUnit);
        result.StressUnit = Str("StressUnit", result.StressUnit);
        result.MassUnit = Str("MassUnit", result.MassUnit);
        result.TimeUnit = Str("TimeUnit", result.TimeUnit);
        result.CoordinateSystem = Str("CoordinateSystem", result.CoordinateSystem);
        result.DefaultOriginX = Num("DefaultOriginX", result.DefaultOriginX);
        result.DefaultOriginY = Num("DefaultOriginY", result.DefaultOriginY);
        result.DefaultOriginZ = Num("DefaultOriginZ", result.DefaultOriginZ);
        result.DefaultAzimuthDegrees = Num("DefaultAzimuthDegrees", result.DefaultAzimuthDegrees);
        result.DefaultGradientPercent = Num("DefaultGradientPercent", result.DefaultGradientPercent);
        result.DefaultGeometryType = EnumValue("DefaultGeometryType", result.DefaultGeometryType);
        result.DefaultWidth = Num("DefaultWidth", result.DefaultWidth);
        result.DefaultHeight = Num("DefaultHeight", result.DefaultHeight);
        result.DefaultAdvance = Num("DefaultAdvance", result.DefaultAdvance);
        result.DefaultDrillingEquipment = EnumValue("DefaultDrillingEquipment", result.DefaultDrillingEquipment);
        result.DefaultBlastDesignMethod = EnumValue("DefaultBlastDesignMethod", result.DefaultBlastDesignMethod);
        result.DefaultCutMethod = EnumValue("DefaultCutMethod", result.DefaultCutMethod);
        result.DefaultDetonatorSystem = EnumValue("DefaultDetonatorSystem", result.DefaultDetonatorSystem);
        result.DefaultPpvStructurePreset = Str("DefaultPpvStructurePreset", result.DefaultPpvStructurePreset);
        result.DefaultPpvSiteConstantK = Num("DefaultPpvSiteConstantK", result.DefaultPpvSiteConstantK);
        result.DefaultPpvAttenuationAlpha = Num("DefaultPpvAttenuationAlpha", result.DefaultPpvAttenuationAlpha);
        result.DefaultVibrationDistance = Num("DefaultVibrationDistance", result.DefaultVibrationDistance);
        result.DefaultPpvLimit = Num("DefaultPpvLimit", result.DefaultPpvLimit);
        result.DefaultMaxChargePerDelay = Num("DefaultMaxChargePerDelay", result.DefaultMaxChargePerDelay);
        result.RequireEngineerApprovalForExports = Bool("RequireEngineerApprovalForExports", result.RequireEngineerApprovalForExports);
        result.IncludeDecisionSupportJson = Bool("IncludeDecisionSupportJson", result.IncludeDecisionSupportJson);
        result.DrawingSheetSize = Str("DrawingSheetSize", result.DrawingSheetSize);
        result.DrawingScale = Str("DrawingScale", result.DrawingScale);
        result.ReportLanguage = Str("ReportLanguage", result.ReportLanguage);
        result.EnableLocalLearning = Bool("EnableLocalLearning", result.EnableLocalLearning);
        result.MinimumCalibrationRounds = Math.Max(1, (int)Num("MinimumCalibrationRounds", result.MinimumCalibrationRounds));
        result.AllowAnonymizedExport = Bool("AllowAnonymizedExport", result.AllowAnonymizedExport);
        result.Notes = Str("Notes", result.Notes);
        return result;
    }

    private void ReadProjectFields()
    {
        _input.ProjectName = Str("ProjectName", _input.ProjectName);
        _input.TunnelName = Str("TunnelName", _input.TunnelName);
        _input.Chainage = Str("Chainage", _input.Chainage);
        _input.DrawingNo = Str("DrawingNo", _input.DrawingNo);
        _input.Revision = Str("Revision", _input.Revision);
        _input.PreparedBy = Str("PreparedBy", _input.PreparedBy);
        _input.CheckedBy = Str("CheckedBy", _input.CheckedBy);
        _input.ApprovedBy = Str("ApprovedBy", _input.ApprovedBy);
        if (DateTime.TryParseExact(Str("DesignDate", ""), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime date))
            _input.DesignDate = date;
    }

    private void ApplyPpvPreset(ComboBox preset)
    {
        string selected = Convert.ToString(preset.SelectedItem, CultureInfo.InvariantCulture) ?? "";
        VibrationLimitEntry? entry = VibrationLimitCatalog.Entries.FirstOrDefault(e =>
            selected.Equals($"{e.StructureType} | {e.DistanceRange}", StringComparison.OrdinalIgnoreCase));
        if (entry is null) return;
        _settings.DefaultPpvStructurePreset = selected;
        _settings.DefaultPpvLimit = entry.RecommendedPpvLimitMmPerSec;
        if (_fields.TryGetValue("DefaultPpvLimit", out Control? control) && control is TextBox box)
            box.Text = entry.RecommendedPpvLimitMmPerSec.ToString(CultureInfo.InvariantCulture);
    }

    private void Add(TableLayoutPanel table, string label, Control control)
    {
        int row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        string? key = _fields.FirstOrDefault(kv => ReferenceEquals(kv.Value, control)).Key;
        string? note = key is null ? null : SettingNote(key, control);
        Label caption = new() { Text = note is null ? label : label + " (not used yet)", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
        table.Controls.Add(caption, 0, row);
        table.Controls.Add(control, 1, row);
        if (key is null) return;
        if (note is not null)
        {
            caption.ForeColor = UiPalette.MutedText;
            SettingTips.SetToolTip(caption, note);
            SettingTips.SetToolTip(control, note);
        }
        else if (DesignInputGuide.Find(AppliedInputKey(key)) is InputGuideEntry guide)
        {
            EngineeringDialogStyle.AttachGuide(caption, control, guide);
            if (key.StartsWith("Default", StringComparison.Ordinal))
            {
                string tip = guide.Tooltip + Environment.NewLine + "Applied to the current design when you press OK.";
                SettingTips.SetToolTip(caption, tip);
                SettingTips.SetToolTip(control, tip);
            }
        }
    }

    private static readonly ToolTip SettingTips = new() { AutoPopDelay = 30000, InitialDelay = 350, ShowAlways = true };

    // UI-33: settings that nothing in the program reads yet. They stay editable where they are a
    // harmless record (names), but say so; unit pickers are locked to metric because the program
    // only works in metric and a "millimetres" choice changed nothing.
    private static readonly HashSet<string> MetricOnlyUnits = ["UnitSystem", "LengthUnit", "StressUnit", "MassUnit", "TimeUnit"];
    private static readonly HashSet<string> NotUsedYet =
    [
        "OrganizationName", "ProjectCode", "Location", "OwnerClient", "Contractor", "Designer", "Notes",
        "CoordinateSystem", "DefaultGeometryType", "DefaultWidth", "DefaultHeight", "DefaultAdvance", "DefaultDrillingEquipment",
        "RequireEngineerApprovalForExports", "DrawingSheetSize", "DrawingScale", "ReportLanguage", "IncludeDecisionSupportJson"
    ];

    private static string? SettingNote(string key, Control control)
    {
        if (MetricOnlyUnits.Contains(key))
        {
            if (control is ComboBox combo && combo.Items.Count > 0) combo.SelectedIndex = 0; // the metric entry
            control.Enabled = false;
            return "The program works in metric units only: lengths in m, hole and cartridge diameters in mm, stresses in MPa, mass in kg, delay times in ms. This choice is fixed.";
        }
        if (!NotUsedYet.Contains(key)) return null;
        return key switch
        {
            "RequireEngineerApprovalForExports" => "Not enforced yet: exports are not blocked by this setting. Check approval status before issuing drawings.",
            "DrawingSheetSize" or "DrawingScale" => "Not used yet: the drawing sheet is A3 landscape and picks a standard scale that fits the face.",
            "DefaultGeometryType" or "DefaultWidth" or "DefaultHeight" or "DefaultAdvance" or "DefaultDrillingEquipment" =>
                "Not used yet: new designs do not take this value. Set it in Define Tunnel Section or Drilling & Cut.",
            _ => "Saved with the project settings. Not used by any calculation, drawing or report yet."
        };
    }

    // Settings that MainForm copies into the current design on OK share that input's guide entry.
    private static string AppliedInputKey(string key) => key switch
    {
        "DefaultOriginX" => "OriginX",
        "DefaultOriginY" => "OriginY",
        "DefaultOriginZ" => "OriginZ",
        "DefaultAzimuthDegrees" => "AzimuthDegrees",
        "DefaultGradientPercent" => "GradientPercent",
        "DefaultDetonatorSystem" => "DetonatorSystem",
        "DefaultMaxChargePerDelay" => "MaxChargePerDelay",
        "DefaultPpvSiteConstantK" => "PpvSiteConstantK",
        "DefaultPpvAttenuationAlpha" => "PpvAttenuationAlpha",
        "DefaultVibrationDistance" => "VibrationDistance",
        "DefaultPpvLimit" => "PpvLimit",
        _ => key
    };

    private static void AddCategoryHeader(TableLayoutPanel table, string title, string description)
    {
        int titleRow = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        Label heading = new()
        {
            Text = title,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI Semibold", 11f),
            ForeColor = UiPalette.Text,
            TextAlign = ContentAlignment.MiddleLeft
        };
        table.SetColumnSpan(heading, 2);
        table.Controls.Add(heading, 0, titleRow);

        int noteRow = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        Label note = new()
        {
            Text = description,
            Dock = DockStyle.Fill,
            ForeColor = UiPalette.MutedText,
            TextAlign = ContentAlignment.TopLeft,
            Padding = new Padding(0, 0, 8, 8)
        };
        table.SetColumnSpan(note, 2);
        table.Controls.Add(note, 0, noteRow);
    }

    private static string CategoryDescription(string category) => category switch
    {
        "Project / Round" => "Drawing identity and approval metadata stored with this design round.",
        "Organization" => "Organization, client and contractor details. Saved with the project; not printed on drawings or reports yet.",
        "Units" => "The program works in metric (SI) units only; these are shown for reference and cannot be changed.",
        "Coordinates" => "Project-grid origin and tunnel alignment, applied to the current design when you press OK. The blast face canvas remains shape-local.",
        "Geometry Defaults" => "Not used yet: new designs do not take these values. Edit the actual section in Define Tunnel Section.",
        "Design Methods" => "Choose one of the two production methods and review its supported cut.",
        "Blast Defaults" => "Detonator system and charge per delay are applied to the current design when you press OK.",
        "Safety / Vibration" => "Site-law and PPV criteria for the vibration check. Applied to the current design when you press OK.",
        "Drawing / Reports" => "Not used yet: the drawing sheet is A3 landscape at an automatically chosen standard scale.",
        "Learning / Data" => "Local-only field learning and anonymized export preferences.",
        _ => "Project configuration."
    };

    private TextBox TextBox(string key, object value, bool multiline = false, bool readOnly = false)
    {
        TextBox box = new() { Dock = DockStyle.Top, Text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "", Multiline = multiline, ReadOnly = readOnly, Height = multiline ? 76 : 24, ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None };
        _fields[key] = box;
        return box;
    }

    private ComboBox Combo(string key, string value, params string[] values)
    {
        ComboBox combo = new() { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
        combo.Items.AddRange(values.Cast<object>().ToArray());
        combo.SelectedItem = values.Contains(value) ? value : values.FirstOrDefault();
        _fields[key] = combo;
        return combo;
    }

    private ComboBox EnumCombo<T>(string key, T value) where T : struct, Enum
    {
        ComboBox combo = new() { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
        if (typeof(T) == typeof(CutMethod))
        {
            combo.Items.AddRange(BlastDesignMethodCatalog.ProductionCutMethods.Cast<object>().ToArray());
            combo.Format += (_, e) =>
            {
                if (e.ListItem is CutMethod cut)
                {
                    e.Value = BlastDesignMethodCatalog.DisplayCut(cut);
                }
            };
            value = (T)(object)BlastDesignMethodCatalog.NormalizeProductionCut((CutMethod)(object)value);
        }
        else if (typeof(T) == typeof(BlastDesignMethod))
        {
            combo.Items.AddRange(BlastDesignMethodCatalog.All.Select(i => (object)i.Method).ToArray());
            combo.Format += (_, e) =>
            {
                if (e.ListItem is BlastDesignMethod method) e.Value = BlastDesignMethodCatalog.Get(method).DisplayName;
            };
            value = (T)(object)BlastDesignMethodCatalog.Get((BlastDesignMethod)(object)value).Method;
        }
        else
        {
            combo.DataSource = Enum.GetValues(typeof(T));
        }
        combo.SelectedItem = value;
        _fields[key] = combo;
        return combo;
    }

    private ComboBox GeometryCombo(string key, GeometryType value)
    {
        ComboBox combo = new() { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
        combo.Items.AddRange(TunnelSectionCatalog.BasicGeometryTypes.Cast<object>().ToArray());
        combo.Format += (_, e) =>
        {
            if (e.ListItem is GeometryType type)
            {
                e.Value = TunnelSectionCatalog.DisplayName(type);
            }
        };
        combo.SelectedItem = TunnelSectionCatalog.BasicGeometryTypes.Contains(value) ? value : GeometryType.HorseshoeTunnel;
        _fields[key] = combo;
        return combo;
    }

    private CheckBox Check(string key, bool value)
    {
        CheckBox check = new() { Dock = DockStyle.Top, Checked = value };
        _fields[key] = check;
        return check;
    }

    private string Str(string key, string fallback)
    {
        if (!_fields.TryGetValue(key, out Control? control)) return fallback;
        return control switch
        {
            TextBox box => box.Text.Trim(),
            ComboBox combo => Convert.ToString(combo.SelectedItem, CultureInfo.InvariantCulture) ?? fallback,
            _ => fallback
        };
    }

    private double Num(string key, double fallback) =>
        double.TryParse(Str(key, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : fallback;

    private bool Bool(string key, bool fallback) =>
        _fields.TryGetValue(key, out Control? control) && control is CheckBox check ? check.Checked : fallback;

    private T EnumValue<T>(string key, T fallback) where T : struct, Enum
    {
        if (!_fields.TryGetValue(key, out Control? control) || control is not ComboBox combo) return fallback;
        return combo.SelectedItem is T value ? value : fallback;
    }

    private static ProjectSettings Clone(ProjectSettings source) => new()
    {
        OrganizationName = source.OrganizationName,
        ProjectCode = source.ProjectCode,
        Location = source.Location,
        OwnerClient = source.OwnerClient,
        Contractor = source.Contractor,
        Designer = source.Designer,
        UnitSystem = source.UnitSystem,
        LengthUnit = source.LengthUnit,
        StressUnit = source.StressUnit,
        MassUnit = source.MassUnit,
        TimeUnit = source.TimeUnit,
        CoordinateSystem = source.CoordinateSystem,
        DefaultOriginX = source.DefaultOriginX,
        DefaultOriginY = source.DefaultOriginY,
        DefaultOriginZ = source.DefaultOriginZ,
        DefaultAzimuthDegrees = source.DefaultAzimuthDegrees,
        DefaultGradientPercent = source.DefaultGradientPercent,
        DefaultGeometryType = source.DefaultGeometryType,
        DefaultWidth = source.DefaultWidth,
        DefaultHeight = source.DefaultHeight,
        DefaultAdvance = source.DefaultAdvance,
        DefaultDrillingEquipment = source.DefaultDrillingEquipment,
        DefaultBlastDesignMethod = source.DefaultBlastDesignMethod,
        DefaultCutMethod = source.DefaultCutMethod,
        DefaultDetonatorSystem = source.DefaultDetonatorSystem,
        DefaultPpvStructurePreset = source.DefaultPpvStructurePreset,
        DefaultPpvSiteConstantK = source.DefaultPpvSiteConstantK,
        DefaultPpvAttenuationAlpha = source.DefaultPpvAttenuationAlpha,
        DefaultVibrationDistance = source.DefaultVibrationDistance,
        DefaultPpvLimit = source.DefaultPpvLimit,
        DefaultMaxChargePerDelay = source.DefaultMaxChargePerDelay,
        RequireEngineerApprovalForExports = source.RequireEngineerApprovalForExports,
        IncludeDecisionSupportJson = source.IncludeDecisionSupportJson,
        DrawingSheetSize = source.DrawingSheetSize,
        DrawingScale = source.DrawingScale,
        ReportLanguage = source.ReportLanguage,
        EnableLocalLearning = source.EnableLocalLearning,
        MinimumCalibrationRounds = source.MinimumCalibrationRounds,
        AllowAnonymizedExport = source.AllowAnonymizedExport,
        Notes = source.Notes
    };

    private static void CopyInto(ProjectSettings source, ProjectSettings target)
    {
        ProjectSettings copy = Clone(source);
        foreach (System.Reflection.PropertyInfo property in typeof(ProjectSettings).GetProperties())
        {
            property.SetValue(target, property.GetValue(copy));
        }
    }
}
