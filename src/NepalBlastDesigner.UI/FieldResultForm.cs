using System.Globalization;
using System.Reflection;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Intelligence;

namespace NepalBlastDesigner.UI;

public sealed class FieldResultForm : Form
{
    private readonly Dictionary<string, TextBox> _boxes = new(StringComparer.OrdinalIgnoreCase);
    private readonly CheckBox _underbreak = new() { Text = "Underbreak observed", AutoSize = true };
    private readonly CheckBox _reblast = new() { Text = "Reblast required", AutoSize = true };
    private readonly CheckBox _support = new() { Text = "Additional support required", AutoSize = true };
    private readonly CheckBox _abnormal = new() { Text = "Abnormal event", AutoSize = true };
    private readonly ComboBox _contour = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _fragmentation = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _recordType = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly DateTimePicker _blastDate = new() { Format = DateTimePickerFormat.Short, Dock = DockStyle.Top };
    private readonly DateTimePicker _verificationDate = new() { Format = DateTimePickerFormat.Short, Dock = DockStyle.Top };
    // UI-69: the data-quality verdict sits in the footer (one line) and in the Checks pane; it was a coloured band.
    private readonly Label _qualityPreview = new()
    {
        Dock = DockStyle.Fill,
        AutoSize = false,
        AutoEllipsis = true,
        TextAlign = ContentAlignment.MiddleLeft,
        UseMnemonic = false
    };
    // UI-69: one page per section in the engineering dialog shell (page list, Checks pane, footer), as in the mockup.
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly Dictionary<string, TabPage> _pages = new(StringComparer.Ordinal);
    private readonly double _plannedAdvance;
    private readonly string _chainage;
    private readonly LearningFeatureSnapshot _learningFeatures;

    public FieldResult Result { get; private set; } = new();

    public FieldResultForm(double plannedAdvance, string chainage)
        : this(plannedAdvance, chainage, null)
    {
    }

    public FieldResultForm(double plannedAdvance, string chainage, FieldResult? existing)
        : this(plannedAdvance, chainage, existing, null)
    {
    }

    public FieldResultForm(double plannedAdvance, string chainage, FieldResult? existing, LearningFeatureSnapshot? learningFeatures)
    {
        _plannedAdvance = plannedAdvance;
        _chainage = chainage;
        _learningFeatures = learningFeatures ?? new LearningFeatureSnapshot
        {
            PlannedAdvance = plannedAdvance,
            TotalHoleCount = 1
        };
        Result = existing is null ? new FieldResult() : Clone(existing);
        Text = existing is null ? "Add Field Result" : "Edit Field Result";
        Width = 820;
        Height = 600;
        MinimumSize = new Size(700, 520);
        StartPosition = FormStartPosition.CenterParent;
        Button ok = Build();
        // Apply sets the 96-dpi scaling basis last, after every control exists (UI-58), and attaches DialogScreenFit.
        EngineeringDialogStyle.Apply(this, existing is null ? "Add field result" : "Edit field result", BuildHeaderText(), ok, withChecks: true);
        RefreshQualityPreview();
    }

    private Button Build()
    {

        // Identity
        TableLayoutPanel identity = Section("Identity");
        Add(identity, "Face ID / Round", Box("FaceId", Result.FaceId));
        Add(identity, "Chainage", Box("Chainage", string.IsNullOrWhiteSpace(Result.Chainage) ? _chainage : Result.Chainage));
        _blastDate.Value = ClampDate(Result.BlastDate);
        Add(identity, "Blast date", _blastDate);
        Add(identity, "Contractor / crew", Box("ContractorCrew", Result.ContractorCrew));
        Add(identity, "Shift", Box("Shift", Result.Shift));
        // Items.AddRange before SelectedItem, as for the two ratings below. Only Production calibrates.
        _recordType.Items.AddRange(Enum.GetValues<RecordType>().Cast<object>().ToArray());
        _recordType.SelectedItem = Result.RecordType;
        Add(identity, "Record type", _recordType);

        // Drilling
        TableLayoutPanel drilling = Section("Drilling");
        Add(drilling, "Drill jumbo / rig", Box("DrillJumboType", Result.DrillJumboType));
        Add(drilling, "Number of booms", Box("NumberOfBooms", IntText(Result.NumberOfBooms)));
        Add(drilling, "Hole marking method", Box("HoleMarkingMethod", Result.HoleMarkingMethod));
        Add(drilling, "Drilling accuracy rating", Box("DrillingAccuracyRating", NumText(Result.DrillingAccuracyRating)));
        Add(drilling, "Average hole deviation", Box("AverageHoleDeviation", NumText(Result.AverageHoleDeviation)));

        // Advance & pull
        TableLayoutPanel advance = Section("Advance & pull");
        Add(advance, "Planned advance m", Box("PlannedAdvance", NumText(Result.PlannedAdvance > 0 ? Result.PlannedAdvance : _plannedAdvance)));
        Add(advance, "Actual advance m", Box("ActualAdvance", NumText(Result.ActualAdvance)));

        // Overbreak
        TableLayoutPanel overbreak = Section("Overbreak");
        Add(overbreak, "Measured overbreak m (mean)", Box("MeasuredOverbreak", NumText(Result.MeasuredOverbreak)));
        Add(overbreak, "Left wall overbreak m", Box("MeasuredOverbreakLeftWall", NumText(Result.MeasuredOverbreakLeftWall)));
        Add(overbreak, "Right wall overbreak m", Box("MeasuredOverbreakRightWall", NumText(Result.MeasuredOverbreakRightWall)));
        Add(overbreak, "Crown overbreak m", Box("MeasuredCrownOverbreak", NumText(Result.MeasuredCrownOverbreak)));
        Add(overbreak, "", _underbreak);

        // Fragmentation & quality
        TableLayoutPanel frag = Section("Fragmentation & quality");
        // Items.AddRange (not DataSource) so an incoming SelectedItem sticks reliably before
        // the handle is created - keeps the load->edit->save round-trip lossless.
        _contour.Items.AddRange(Enum.GetValues<PerimeterQuality>().Cast<object>().ToArray());
        _fragmentation.Items.AddRange(Enum.GetValues<FragmentationQuality>().Cast<object>().ToArray());
        _contour.SelectedItem = Result.ContourQualityRating;
        _fragmentation.SelectedItem = Result.FragmentationRating;
        _underbreak.Checked = Result.UnderbreakObserved;
        _reblast.Checked = Result.ReblastRequired;
        _support.Checked = Result.AdditionalSupportRequired;
        _abnormal.Checked = Result.AbnormalEvent;
        Add(frag, "Contour quality", _contour);
        Add(frag, "Fragmentation rating", _fragmentation);
        Add(frag, "Measured P50 mm", Box("MeasuredP50Mm", NumText(Result.MeasuredP50Mm)));
        Add(frag, "Measured P80 mm", Box("MeasuredP80Mm", NumText(Result.MeasuredP80Mm)));
        Add(frag, "", _reblast);
        Add(frag, "", _support);

        // Cycle times (h)
        TableLayoutPanel cycle = Section("Cycle times (h)");
        Add(cycle, "Drilling", Box("DrillingTimeHours", NumText(Result.DrillingTimeHours)));
        Add(cycle, "Charging", Box("ChargingTimeHours", NumText(Result.ChargingTimeHours)));
        Add(cycle, "Ventilation", Box("VentilationTimeHours", NumText(Result.VentilationTimeHours)));
        Add(cycle, "Mucking", Box("MuckingTimeHours", NumText(Result.MuckingTimeHours)));
        Add(cycle, "Support", Box("SupportTimeHours", NumText(Result.SupportTimeHours)));

        // Vibration
        TableLayoutPanel vibration = Section("Vibration");
        Add(vibration, "PPV measured mm/s", Box("PPVMeasured", NumText(Result.PPVMeasured)));
        Add(vibration, "PPV measurement distance m", Box("PPVMeasuredDistanceM", NumText(Result.PPVMeasuredDistanceM)));
        Add(vibration, "Max charge per delay kg", Box("MaxChargePerDelayActualKg", NumText(Result.MaxChargePerDelayActualKg)));

        // Explosive & detonator reconciliation
        TableLayoutPanel recon = Section("Explosive & detonator reconciliation");
        Add(recon, "Issued explosive kg", Box("IssuedExplosiveKg", NumText(Result.IssuedExplosiveKg)));
        Add(recon, "Used explosive kg", Box("UsedExplosiveKg", NumText(Result.UsedExplosiveKg)));
        Add(recon, "Returned explosive kg", Box("ReturnedExplosiveKg", NumText(Result.ReturnedExplosiveKg)));
        Add(recon, "Issued detonators (ED)", Box("IssuedDetonatorsElectric", IntText(Result.IssuedDetonatorsElectric)));
        Add(recon, "Used detonators (ED)", Box("UsedDetonatorsElectric", IntText(Result.UsedDetonatorsElectric)));
        Add(recon, "Returned detonators (ED)", Box("ReturnedDetonatorsElectric", IntText(Result.ReturnedDetonatorsElectric)));
        Add(recon, "Issued detonators (NED)", Box("IssuedDetonatorsNonElectric", IntText(Result.IssuedDetonatorsNonElectric)));
        Add(recon, "Used detonators (NED)", Box("UsedDetonatorsNonElectric", IntText(Result.UsedDetonatorsNonElectric)));
        Add(recon, "Returned detonators (NED)", Box("ReturnedDetonatorsNonElectric", IntText(Result.ReturnedDetonatorsNonElectric)));
        Add(recon, "Actual detonating cord m", Box("ActualDetonatingCordLengthM", NumText(Result.ActualDetonatingCordLengthM)));
        Add(recon, "Water after blast", Box("WaterConditionAfterBlast", Result.WaterConditionAfterBlast));

        // Structural (optional)
        TableLayoutPanel structural = Section("Structural (optional)");
        Add(structural, "Tunnel drive azimuth deg", Box("TunnelDriveAzimuthDeg", NumText(Result.TunnelDriveAzimuthDeg)));
        Add(structural, "Dominant dip direction deg", Box("DominantDipDirectionDeg", NumText(Result.DominantDipDirectionDeg)));
        Add(structural, "Dominant dip angle deg", Box("DominantDipAngleDeg", NumText(Result.DominantDipAngleDeg)));

        // Sign-off
        TableLayoutPanel signoff = Section("Sign-off");
        Add(signoff, "Verified by", Box("VerifiedBy", Result.VerifiedBy));
        _verificationDate.Value = ClampDate(Result.VerificationDate ?? DateTime.Today);
        Add(signoff, "Verification date", _verificationDate);
        Add(signoff, "", _abnormal);
        Add(signoff, "Remarks", Box("FieldRemarks", Result.FieldRemarks, multiline: true));
        Add(signoff, "Abnormal notes", Box("AbnormalEventNotes", Result.AbnormalEventNotes, multiline: true));

        WireQualityPreviewEvents();
        RefreshQualityPreview();

        TableLayoutPanel footer = new() { Dock = DockStyle.Bottom, Height = 44, ColumnCount = 2, RowCount = 1 };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        FlowLayoutPanel buttons = new() { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
        Button ok = new() { Text = "Save", Width = 90, DialogResult = DialogResult.OK };
        Button cancel = new() { Text = "Cancel", Width = 90, DialogResult = DialogResult.Cancel };
        ok.Click += (_, _) =>
        {
            Result = ReadResult();
            DialogResult = DialogResult.OK;
            Close();
        };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        footer.Controls.Add(_qualityPreview, 0, 0);
        footer.Controls.Add(buttons, 1, 0);

        Controls.Add(_tabs);
        Controls.Add(footer);

        AcceptButton = ok;
        CancelButton = cancel;
        return ok;
    }

    private string BuildHeaderText()
    {
        string chain = string.IsNullOrWhiteSpace(_chainage) ? "(chainage n/a)" : _chainage.Trim();
        double planned = _learningFeatures.PlannedAdvance > 0 ? _learningFeatures.PlannedAdvance : _plannedAdvance;
        int holes = _learningFeatures.TotalHoleCount > 0 ? _learningFeatures.TotalHoleCount : 0;
        double pf = _learningFeatures.PlannedSpecificCharge > 0 ? _learningFeatures.PlannedSpecificCharge : 0;
        // UI-69: only what is known (no "1 holes" or "PF 0.00" when no design is attached).
        List<string> parts = [$"Reconciling {chain}", $"planned advance {planned:F2} m"];
        if (holes > 1) parts.Add($"{holes} holes");
        if (pf > 0) parts.Add($"design specific charge {pf:F2} kg/m³");
        return string.Join(" · ", parts) + ". Only Production records with an actual advance are used for calibration.";
    }

    private void WireQualityPreviewEvents()
    {
        foreach (TextBox box in _boxes.Values)
        {
            box.TextChanged += (_, _) => RefreshQualityPreview();
        }

        _contour.SelectedIndexChanged += (_, _) => RefreshQualityPreview();
        _fragmentation.SelectedIndexChanged += (_, _) => RefreshQualityPreview();
        _recordType.SelectedIndexChanged += (_, _) => RefreshQualityPreview();
        _underbreak.CheckedChanged += (_, _) => RefreshQualityPreview();
        _reblast.CheckedChanged += (_, _) => RefreshQualityPreview();
        _support.CheckedChanged += (_, _) => RefreshQualityPreview();
        _abnormal.CheckedChanged += (_, _) => RefreshQualityPreview();
        _blastDate.ValueChanged += (_, _) => RefreshQualityPreview();
        _verificationDate.ValueChanged += (_, _) => RefreshQualityPreview();
    }

    private void RefreshQualityPreview()
    {
        FieldResult preview = ReadResult();
        LearningFeatureSnapshot features = CloneFeatures(_learningFeatures);
        features.PlannedAdvance = preview.PlannedAdvance > 0 ? preview.PlannedAdvance : _plannedAdvance;
        DataQualityGrade grade = DataQualityChecker.Score(preview, features);
        bool usedForCalibration = DataQualityChecker.IsCalibrationEligible(preview, features);
        string explanation = DataQualityChecker.Explain(preview, features);
        // One line in the footer; the reasons are listed in the Checks pane.
        _qualityPreview.Text = $"Data quality: {grade} | Used for calibration: {(usedForCalibration ? "Yes" : "No")}";
        _qualityPreview.ForeColor = grade switch
        {
            DataQualityGrade.A or DataQualityGrade.B => UiPalette.Ok,
            DataQualityGrade.C or DataQualityGrade.D => UiPalette.Stale,
            _ => Color.FromArgb(179, 38, 30)
        };
        UpdatePagesAndChecks(preview, grade, usedForCalibration, explanation);
    }

    /// <summary>UI-69: page-list summaries and the Checks pane, from the same record the quality preview scores.</summary>
    private void UpdatePagesAndChecks(FieldResult r, DataQualityGrade grade, bool usedForCalibration, string explanation)
    {
        if (_pages.Count == 0) return;
        void Page(string name, PageStatus status, string? meta)
        {
            if (_pages.TryGetValue(name, out TabPage? page)) EngineeringDialogStyle.SetPageStatus(page, status, meta);
        }
        Page("Identity", string.IsNullOrWhiteSpace(r.Chainage) ? PageStatus.Todo : PageStatus.Ok, r.RecordType.ToString());
        Page("Advance & pull", r.ActualAdvance > 0 ? PageStatus.Ok : PageStatus.Todo,
            r.ActualAdvance > 0 && r.PlannedAdvance > 0 ? $"pull {r.ActualAdvance / r.PlannedAdvance:P0}" : "actual missing");
        Page("Overbreak", PageStatus.None, r.MeasuredOverbreak > 0 ? $"{r.MeasuredOverbreak:0.00} m" : null);
        Page("Cycle times (h)", PageStatus.None, CycleHours(r) > 0 ? $"{CycleHours(r):0.#} h" : null);
        Page("Vibration", PageStatus.None, r.PPVMeasured > 0 ? $"{r.PPVMeasured:0.#} mm/s" : null);
        Page("Sign-off", string.IsNullOrWhiteSpace(r.VerifiedBy) ? PageStatus.Todo : PageStatus.Ok,
            string.IsNullOrWhiteSpace(r.VerifiedBy) ? "not verified" : r.VerifiedBy.Trim());

        DialogCheckLevel level = grade switch
        {
            DataQualityGrade.A or DataQualityGrade.B => DialogCheckLevel.Ok,
            DataQualityGrade.C or DataQualityGrade.D => DialogCheckLevel.Warning,
            _ => DialogCheckLevel.Error
        };
        List<DialogCheck> checks = [new(level, null, $"Data quality {grade}; {(usedForCalibration ? "used" : "not used")} for calibration.")];
        foreach (string line in explanation.Split(['\r', '\n', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(4))
            checks.Add(new(level == DialogCheckLevel.Ok ? DialogCheckLevel.Info : level, null, line));
        EngineeringDialogStyle.SetChecks(this, checks);
    }

    private static double CycleHours(FieldResult r) =>
        r.DrillingTimeHours + r.ChargingTimeHours + r.VentilationTimeHours + r.MuckingTimeHours + r.SupportTimeHours;

    private static LearningFeatureSnapshot CloneFeatures(LearningFeatureSnapshot source) => new()
    {
        BlastRoundId = source.BlastRoundId,
        GeometryType = source.GeometryType,
        FaceArea = source.FaceArea,
        RockType = source.RockType,
        WeatheringGrade = source.WeatheringGrade,
        RQD = source.RQD,
        RMR = source.RMR,
        QValue = source.QValue,
        GroundwaterCondition = source.GroundwaterCondition,
        CutMethod = source.CutMethod,
        ExcavationMethod = source.ExcavationMethod,
        DrillingEquipment = source.DrillingEquipment,
        PlannedAdvance = source.PlannedAdvance,
        PlannedSpecificDrilling = source.PlannedSpecificDrilling,
        PlannedSpecificCharge = source.PlannedSpecificCharge,
        TotalHoleCount = source.TotalHoleCount,
        WarningCount = source.WarningCount,
        TunnelDriveAzimuthDeg = source.TunnelDriveAzimuthDeg,
        DominantDipDirectionDeg = source.DominantDipDirectionDeg,
        DominantDipAngleDeg = source.DominantDipAngleDeg,
        StrikeRelationToTunnel = source.StrikeRelationToTunnel,
        DipClass = source.DipClass,
        VulnerableSide = source.VulnerableSide,
        AppliedPullFactor = source.AppliedPullFactor,
        AppliedOverbreakFactor = source.AppliedOverbreakFactor,
        AppliedContourChargeFactor = source.AppliedContourChargeFactor,
        AppliedContourSpacingFactor = source.AppliedContourSpacingFactor
    };

    private TextBox Box(string key, string value, bool multiline = false)
    {
        TextBox box = new() { Anchor = AnchorStyles.Left | AnchorStyles.Right, Text = value, Multiline = multiline, Height = multiline ? 56 : 23 };
        _boxes[key] = box;
        return box;
    }

    private TableLayoutPanel Section(string title)
    {
        TableLayoutPanel table = new()
        {
            Dock = DockStyle.Top,
            ColumnCount = 2,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(4)
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // UI-69: one page per section; the page scrolls vertically only (the table fills the width).
        TabPage page = new(title) { AutoScroll = true, Padding = new Padding(8) };
        page.Controls.Add(table);
        _tabs.TabPages.Add(page);
        _pages[title] = page;
        return table;
    }

    private static void Add(TableLayoutPanel table, string label, Control control)
    {
        int row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(new Label { Text = label, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoSize = false, Height = 24, UseMnemonic = false }, 0, row);
        // UI-69: value controls are centred on their label row and stretch with the page (no Dock = Top offsets).
        if (control.Dock == DockStyle.Top) control.Dock = DockStyle.None;
        if (control is not CheckBox) control.Anchor = control is ComboBox ? AnchorStyles.Left : AnchorStyles.Left | AnchorStyles.Right;
        if (control is ComboBox combo) combo.MinimumSize = new Size(200, 0); // a Width set here came out 0 in the auto-sized table
        control.Margin = new Padding(0, 4, 0, 4);
        table.Controls.Add(control, 1, row);
    }

    private FieldResult ReadResult()
    {
        FieldResult r = Clone(Result);

        r.FaceId = Str("FaceId");
        r.Chainage = Str("Chainage");
        r.BlastDate = ClampDate(_blastDate.Value).Date;
        r.ContractorCrew = Str("ContractorCrew");
        r.Shift = Str("Shift");

        r.DrillJumboType = Str("DrillJumboType");
        r.NumberOfBooms = IntOr("NumberOfBooms", r.NumberOfBooms);
        r.HoleMarkingMethod = Str("HoleMarkingMethod");
        r.DrillingAccuracyRating = NumOr("DrillingAccuracyRating", r.DrillingAccuracyRating);
        r.AverageHoleDeviation = NumOr("AverageHoleDeviation", r.AverageHoleDeviation);

        double planned = NumOr("PlannedAdvance", r.PlannedAdvance > 0 ? r.PlannedAdvance : _plannedAdvance);
        double actual = NumOr("ActualAdvance", r.ActualAdvance);
        r.PlannedAdvance = planned;
        r.ActualAdvance = actual;
        r.PullEfficiency = planned > 0 ? actual / planned : 0;

        r.MeasuredOverbreak = NumOr("MeasuredOverbreak", r.MeasuredOverbreak);
        r.MeasuredOverbreakLeftWall = NumOr("MeasuredOverbreakLeftWall", r.MeasuredOverbreakLeftWall);
        r.MeasuredOverbreakRightWall = NumOr("MeasuredOverbreakRightWall", r.MeasuredOverbreakRightWall);
        r.MeasuredCrownOverbreak = NumOr("MeasuredCrownOverbreak", r.MeasuredCrownOverbreak);
        r.UnderbreakObserved = _underbreak.Checked;

        r.RecordType = _recordType.SelectedItem is RecordType recordType ? recordType : r.RecordType;
        r.ContourQualityRating = _contour.SelectedItem is PerimeterQuality perimeter ? perimeter : r.ContourQualityRating;
        r.FragmentationRating = _fragmentation.SelectedItem is FragmentationQuality fragmentation ? fragmentation : r.FragmentationRating;
        r.MeasuredP50Mm = NumOr("MeasuredP50Mm", r.MeasuredP50Mm);
        r.MeasuredP80Mm = NumOr("MeasuredP80Mm", r.MeasuredP80Mm);
        r.ReblastRequired = _reblast.Checked;
        r.AdditionalSupportRequired = _support.Checked;

        r.DrillingTimeHours = NumOr("DrillingTimeHours", r.DrillingTimeHours);
        r.ChargingTimeHours = NumOr("ChargingTimeHours", r.ChargingTimeHours);
        r.VentilationTimeHours = NumOr("VentilationTimeHours", r.VentilationTimeHours);
        r.MuckingTimeHours = NumOr("MuckingTimeHours", r.MuckingTimeHours);
        r.SupportTimeHours = NumOr("SupportTimeHours", r.SupportTimeHours);

        r.PPVMeasured = NumOr("PPVMeasured", r.PPVMeasured);
        r.PPVMeasuredDistanceM = NumOr("PPVMeasuredDistanceM", r.PPVMeasuredDistanceM);
        r.MaxChargePerDelayActualKg = NumOr("MaxChargePerDelayActualKg", r.MaxChargePerDelayActualKg);

        r.IssuedExplosiveKg = NumOr("IssuedExplosiveKg", r.IssuedExplosiveKg);
        r.UsedExplosiveKg = NumOr("UsedExplosiveKg", r.UsedExplosiveKg);
        r.ReturnedExplosiveKg = NumOr("ReturnedExplosiveKg", r.ReturnedExplosiveKg);
        r.IssuedDetonatorsElectric = IntOr("IssuedDetonatorsElectric", r.IssuedDetonatorsElectric);
        r.UsedDetonatorsElectric = IntOr("UsedDetonatorsElectric", r.UsedDetonatorsElectric);
        r.ReturnedDetonatorsElectric = IntOr("ReturnedDetonatorsElectric", r.ReturnedDetonatorsElectric);
        r.IssuedDetonatorsNonElectric = IntOr("IssuedDetonatorsNonElectric", r.IssuedDetonatorsNonElectric);
        r.UsedDetonatorsNonElectric = IntOr("UsedDetonatorsNonElectric", r.UsedDetonatorsNonElectric);
        r.ReturnedDetonatorsNonElectric = IntOr("ReturnedDetonatorsNonElectric", r.ReturnedDetonatorsNonElectric);
        r.ActualDetonatingCordLengthM = NumOr("ActualDetonatingCordLengthM", r.ActualDetonatingCordLengthM);
        r.WaterConditionAfterBlast = Str("WaterConditionAfterBlast");

        r.TunnelDriveAzimuthDeg = NumOr("TunnelDriveAzimuthDeg", r.TunnelDriveAzimuthDeg);
        r.DominantDipDirectionDeg = NumOr("DominantDipDirectionDeg", r.DominantDipDirectionDeg);
        r.DominantDipAngleDeg = NumOr("DominantDipAngleDeg", r.DominantDipAngleDeg);

        r.VerifiedBy = Str("VerifiedBy");
        r.VerificationDate = ClampDate(_verificationDate.Value).Date;
        r.AbnormalEvent = _abnormal.Checked;
        r.FieldRemarks = Str("FieldRemarks");
        r.AbnormalEventNotes = Str("AbnormalEventNotes");

        return r;
    }

    private string Str(string key) => _boxes.TryGetValue(key, out TextBox? box) ? box.Text.Trim() : "";

    private double NumOr(string key, double fallback)
    {
        string text = Str(key);
        if (string.IsNullOrWhiteSpace(text)) return fallback;
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double invariant)) return invariant;
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out double local)) return local;
        return fallback;
    }

    private int IntOr(string key, int fallback)
    {
        string text = Str(key);
        if (string.IsNullOrWhiteSpace(text)) return fallback;
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int invariant) ? invariant : fallback;
    }

    private static string NumText(double value) =>
        value == 0 || double.IsNaN(value) ? "" : value.ToString(CultureInfo.InvariantCulture);

    private static string IntText(int value) =>
        value > 0 ? value.ToString(CultureInfo.InvariantCulture) : "";

    private static DateTime ClampDate(DateTime value) =>
        value < new DateTime(1900, 1, 1) || value > new DateTime(2200, 1, 1) ? DateTime.Today : value;

    private static FieldResult Clone(FieldResult source)
    {
        FieldResult copy = new();
        foreach (PropertyInfo prop in typeof(FieldResult).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (prop.CanRead && prop.CanWrite)
            {
                prop.SetValue(copy, prop.GetValue(source));
            }
        }
        return copy;
    }
}
