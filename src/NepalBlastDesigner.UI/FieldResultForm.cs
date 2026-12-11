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
    private readonly Label _header = new()
    {
        Dock = DockStyle.Top,
        Height = 40,
        BorderStyle = BorderStyle.FixedSingle,
        BackColor = Color.FromArgb(245, 245, 235),
        Padding = new Padding(8),
        TextAlign = ContentAlignment.MiddleLeft,
        AutoEllipsis = true
    };
    private readonly Label _qualityPreview = new()
    {
        Dock = DockStyle.Bottom,
        Height = 54,
        BorderStyle = BorderStyle.FixedSingle,
        Padding = new Padding(8),
        TextAlign = ContentAlignment.MiddleLeft
    };
    private FlowLayoutPanel _host = null!;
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
        AutoScaleMode = AutoScaleMode.Dpi;
        _plannedAdvance = plannedAdvance;
        _chainage = chainage;
        _learningFeatures = learningFeatures ?? new LearningFeatureSnapshot
        {
            PlannedAdvance = plannedAdvance,
            TotalHoleCount = 1
        };
        Result = existing is null ? new FieldResult() : Clone(existing);
        Text = existing is null ? "Add Field Result" : "Edit Field Result";
        Width = 620;
        Height = 860;
        MinimumSize = new Size(620, 500);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimizeBox = false;
        Build();
        // UI-58: set last. Setting it marks the form for one scaling pass at the next layout; set before the
        // controls exist, that pass ran before the window had its DPI (factor 1) and the sizes never grew.
        AutoScaleDimensions = new SizeF(96F, 96F);
        DialogScreenFit.Attach(this);
    }

    private void Build()
    {
        _host = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(12)
        };

        _header.Text = BuildHeaderText();

        // Identity
        TableLayoutPanel identity = Section("Identity");
        Add(identity, "Face ID / Round", Box("FaceId", Result.FaceId));
        Add(identity, "Chainage", Box("Chainage", string.IsNullOrWhiteSpace(Result.Chainage) ? _chainage : Result.Chainage));
        _blastDate.Value = ClampDate(Result.BlastDate);
        Add(identity, "Blast date", _blastDate);
        Add(identity, "Contractor / crew", Box("ContractorCrew", Result.ContractorCrew));
        Add(identity, "Shift", Box("Shift", Result.Shift));
        // Items.AddRange before SelectedItem, as for the two ratings below. Only Production calibrates.
        _recordType.Items.AddRange(Enum.GetValues(typeof(RecordType)).Cast<object>().ToArray());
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
        _contour.Items.AddRange(Enum.GetValues(typeof(PerimeterQuality)).Cast<object>().ToArray());
        _fragmentation.Items.AddRange(Enum.GetValues(typeof(FragmentationQuality)).Cast<object>().ToArray());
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

        FlowLayoutPanel buttons = new() { Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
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

        // Docking order: Fill first, then edges claimed outside-in (buttons then preview at
        // the bottom, header at the top).
        Controls.Add(_host);
        Controls.Add(buttons);
        Controls.Add(_qualityPreview);
        Controls.Add(_header);

        AcceptButton = ok;
        CancelButton = cancel;
    }

    private string BuildHeaderText()
    {
        string chain = string.IsNullOrWhiteSpace(_chainage) ? "(chainage n/a)" : _chainage.Trim();
        double planned = _learningFeatures.PlannedAdvance > 0 ? _learningFeatures.PlannedAdvance : _plannedAdvance;
        int holes = _learningFeatures.TotalHoleCount > 0 ? _learningFeatures.TotalHoleCount : 0;
        double pf = _learningFeatures.PlannedSpecificCharge > 0 ? _learningFeatures.PlannedSpecificCharge : 0;
        string cut = _learningFeatures.CutMethod.ToString();
        return $"Reconciling: {chain} · planned advance {planned:F2} m · {holes} holes · design PF {pf:F2} kg/m³ · {cut}";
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
        _qualityPreview.Text = $"Data quality: {grade} | Used for calibration: {(usedForCalibration ? "Yes" : "No")}\r\n{explanation}";
        _qualityPreview.BackColor = grade switch
        {
            DataQualityGrade.A => Color.FromArgb(220, 242, 224),
            DataQualityGrade.B => Color.FromArgb(235, 247, 221),
            DataQualityGrade.C => Color.FromArgb(255, 247, 206),
            DataQualityGrade.D => Color.FromArgb(255, 230, 190),
            _ => Color.FromArgb(255, 218, 218)
        };
        _qualityPreview.ForeColor = grade is DataQualityGrade.X ? Color.DarkRed : Color.Black;
    }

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
        TextBox box = new() { Dock = DockStyle.Top, Text = value, Multiline = multiline, Height = multiline ? 56 : 23 };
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
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 380));

        GroupBox group = new()
        {
            Text = title.Replace("&", "&&"), // render literal ampersands, not mnemonics
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(8, 4, 8, 8),
            Margin = new Padding(0, 0, 0, 10),
            MinimumSize = new Size(584, 0)
        };
        group.Controls.Add(table);
        _host.Controls.Add(group);
        return table;
    }

    private static void Add(TableLayoutPanel table, string label, Control control)
    {
        int row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(new Label { Text = label, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoSize = false, Height = 24 }, 0, row);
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
