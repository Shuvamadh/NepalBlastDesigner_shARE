using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

namespace NepalBlastDesigner.UI;

public sealed class DrillingEquipmentDialog : Form
{
    private readonly Dictionary<string, Control> _fields = new(StringComparer.OrdinalIgnoreCase);
    private Label? _rigInfo;

    /// <summary>Combo item for "no catalogue rig" - the fields stay as entered by hand.</summary>
    private sealed record ManualRig
    {
        public override string ToString() => "(not in the list - enter by hand)";
    }

    public DesignInput Result { get; private set; }

    public DrillingEquipmentDialog(DesignInput input)
    {
        Result = Copy(input);
        Text = "Drilling and Cut Details";
        Width = 760;
        Height = 640;
        MinimumSize = new Size(700, 560);
        StartPosition = FormStartPosition.CenterParent;

        TabControl tabs = new() { Dock = DockStyle.Fill };
        TabPage equipment = BuildEquipmentTab(), accuracy = BuildAccuracyTab(), cut = BuildCutGeometryTab(), derived = BuildDerivedTab();
        tabs.TabPages.AddRange([equipment, accuracy, cut, derived]);

        FlowLayoutPanel buttons = new() { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
        Button ok = new() { Text = "Apply", Width = 96 };
        Button cancel = new() { Text = "Cancel", Width = 88, DialogResult = DialogResult.Cancel };
        ok.Click += (_, _) => AcceptInput();
        buttons.Controls.Add(ok);   // primary button on the right, as in every dialog
        buttons.Controls.Add(cancel);

        Controls.Add(tabs);
        Controls.Add(buttons);
        AcceptButton = ok;
        CancelButton = cancel;
        EngineeringDialogStyle.Apply(this, "Drilling and cut details",
            "Define the rig, hole geometry, drilling tolerance and selected cut. Derived checks show whether the requested advance is practical.", ok);

        // Mockup: each page in the left list carries a tick and a one-line summary of its values.
        void Summaries()
        {
            DesignInput p;
            try { p = Read(); } catch (Exception) { return; }   // a half-typed number: keep the last summaries
            EngineeringDialogStyle.SetPageStatus(equipment, PageStatus.Ok, $"Ø {p.HoleDiameter:0.#} mm");
            EngineeringDialogStyle.SetPageStatus(accuracy, PageStatus.Ok, $"{p.LookoutAngle:0.#}° lookout");
            EngineeringDialogStyle.SetPageStatus(cut, PageStatus.Ok, p.CutMethod == CutMethod.Wedge ? "V-cut" : "parallel");
            try
            {
                var limit = DrillingLengthLimiter.Evaluate(p, GeometryCalculator.Compute(p), p.CutMethod);
                int n = limit.Warnings.Count;
                EngineeringDialogStyle.SetPageStatus(derived, n == 0 ? PageStatus.Ok : PageStatus.Warning, n == 0 ? "advance OK" : $"{n} warning{(n == 1 ? "" : "s")}");
            }
            catch (Exception) { EngineeringDialogStyle.SetPageStatus(derived, PageStatus.None, null); }
        }
        Summaries();
        tabs.SelectedIndexChanged += (_, _) => Summaries();
    }

    private TabPage BuildEquipmentTab()
    {
        TableLayoutPanel table = Table();
        Add(table, "Drill rig (catalogue)", RigField());
        _rigInfo = InfoBox(RigInfoText(DrillRigCatalog.Find(Result.DrillRigId)), multiline: true);
        Add(table, "Rig data and source", _rigInfo);
        Add(table, "Drilling equipment", EnumField("DrillingEquipment", Result.DrillingEquipment));
        Add(table, "Blast hole diameter, mm", NumberField("HoleDiameter", Result.HoleDiameter));
        Add(table, "Empty / relief hole diameter, mm", NumberField("EmptyHoleDiameter", Result.EmptyHoleDiameter));
        Add(table, "Relief hole count (0 = automatic)", IntegerField("EmptyHoleCount", Result.EmptyHoleCount));
        Add(table, "Maximum practical depth, m", NumberField("MaxPracticalDepth", Result.MaxPracticalDepth));
        // V6 S7 §5.1/§5.4: round advance is set ONLY in Define Tunnel Section now (click 1's
        // "size" step) - shown read-only here so the two dialogs cannot disagree.
        Add(table, "Planned round advance, m (set in Define Tunnel Section)", InfoBox(Result.Advance.ToString("0.##", CultureInfo.InvariantCulture)));
        Add(table, "Boundary clearance, m", NumberField("BoundaryClearanceM", Result.BoundaryClearanceM));
        return Page("Equipment", table);
    }

    private TabPage BuildAccuracyTab()
    {
        TableLayoutPanel table = Table();
        Add(table, "Drilling crew skill (NTNU kbl)", EnumField("SkillLevel", Result.SkillLevel));
        Add(table, "Drilling accuracy, %", NumberField("DrillingAccuracyPercent", Result.DrillingAccuracyPercent));
        Add(table, "Collaring error, m", NumberField("CollaringErrorM", Result.CollaringErrorM));
        Add(table, "Angular deviation, m/m", NumberField("AngularDeviationMPerM", Result.AngularDeviationMPerM));
        Add(table, "Lookout angle, deg", NumberField("LookoutAngle", Result.LookoutAngle));
        Add(table, "Overbreak allowance, m", NumberField("OverbreakAllowance", Result.OverbreakAllowance));
        return Page("Accuracy and lookout", table);
    }

    private TabPage BuildCutGeometryTab()
    {
        TableLayoutPanel table = Table();
        Add(table, "Cut method", EnumField("CutMethod", Result.CutMethod));
        Add(table, "V-cut style", EnumField("VCutStyle", Result.VCutStyle));
        Add(table, "V-cut angle to tunnel axis, deg (wide V only)", NumberField("VCutAngleAxisDeg", Result.VCutAngleAxisDeg));
        Add(table, "Contour charging mode", EnumField("ContourChargingMode", Result.ContourChargingMode));
        Add(table, "Contour quality requirement (NTNU)", EnumField("ContourQuality", Result.ContourQuality));
        Add(table, "Contour charging guidance", InfoBox("Auto (default) = SmoothBlasting on every design path. DoedPractice = DoED roof rule (bottom + 0.36 column, heaviest). SmoothBlasting = light decoupled full-column string charge, q = 90*d^2 (Persson/Holmberg/Lee) - closest to FR-02 practice (~0.5 kg per perimeter hole). Nepal25mmPractice = 25 mm cartridge contour (~0.35-0.40 kg/m).", multiline: true));
        Add(table, "V-cut style guidance", InfoBox("Auto = Nepal field V below 25 m2 (close collars ~0.70 m apart, holes ~85 deg to the face, full round depth; two stages on faces 4.2 m wide or more, as in FR-02), textbook wide V (apex 60-90 deg, advance <= half the width) above. NepalField / WideApex force one style.", multiline: true));
        Add(table, "Equipment guidance", InfoBox("Use lower advance and inclined cut checks for jackhammer drilling; parallel-hole burn cuts are more sensitive to hole deviation and empty-hole diameter.", multiline: true));
        return Page("Cut geometry", table);
    }

    private TabPage BuildDerivedTab()
    {
        TextBox box = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
        DesignInput preview = Read();
        GeometryResult geometry = GeometryCalculator.Compute(preview);
        var limit = DrillingLengthLimiter.Evaluate(preview, geometry, preview.CutMethod);
        box.Text =
            $"Recommended maximum advance: {limit.MaximumRecommendedAdvance:F2} m{Environment.NewLine}" +
            $"Actual design advance: {preview.Advance:F2} m{Environment.NewLine}" +
            $"Lookout toe offset: {preview.Advance * Math.Tan(preview.LookoutAngle * Math.PI / 180.0):F3} m{Environment.NewLine}" +
            $"Hole deviation estimate: {(preview.CollaringErrorM + preview.AngularDeviationMPerM * preview.Advance):F3} m{Environment.NewLine}{Environment.NewLine}" +
            "Warnings:" + Environment.NewLine +
            string.Join(Environment.NewLine, limit.Warnings.Select(w => $"{w.Code}: {w.Message}"));
        return Page("Derived checks", box);
    }

    private ComboBox RigField()
    {
        ComboBox combo = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        combo.Items.Add(new ManualRig());
        combo.Items.AddRange(DrillRigCatalog.All.Cast<object>().ToArray());
        combo.SelectedItem = (object?)DrillRigCatalog.Find(Result.DrillRigId) ?? combo.Items[0];
        combo.SelectedIndexChanged += (_, _) =>
        {
            DrillRigEntry? rig = combo.SelectedItem as DrillRigEntry;
            if (_rigInfo is not null) _rigInfo.Text = RigInfoText(rig);
            if (rig is null) return;
            // Copy the rig's published figures into the fields below; the engineer can still edit them.
            DesignInput probe = Read();
            DrillRigCatalog.ApplyTo(rig, probe);
            if (_fields.TryGetValue("DrillingEquipment", out Control? eq) && eq is ComboBox eqBox) eqBox.SelectedItem = probe.DrillingEquipment.ToString();
            if (_fields.TryGetValue("HoleDiameter", out Control? dia) && dia is TextBox diaBox) diaBox.Text = probe.HoleDiameter.ToString("0.###", CultureInfo.InvariantCulture);
            if (_fields.TryGetValue("MaxPracticalDepth", out Control? depth) && depth is TextBox depthBox) depthBox.Text = probe.MaxPracticalDepth.ToString("0.###", CultureInfo.InvariantCulture);
        };
        _fields["DrillRigId"] = combo;
        return combo;
    }

    private static string RigInfoText(DrillRigEntry? rig) => rig is null
        ? "No catalogue rig selected. Enter the equipment, hole diameter and practical depth by hand."
        : $"{rig.Summary()} {rig.Notes} Source: {rig.Source}.";

    private DesignInput Read()
    {
        DesignInput input = Copy(Result);
        input.DrillRigId = _fields.TryGetValue("DrillRigId", out Control? rigControl) && rigControl is ComboBox rigCombo
            ? (rigCombo.SelectedItem as DrillRigEntry)?.Id ?? ""
            : input.DrillRigId;
        input.DrillingEquipment = EnumValue("DrillingEquipment", input.DrillingEquipment);
        input.HoleDiameter = Num("HoleDiameter", input.HoleDiameter);
        input.EmptyHoleDiameter = Num("EmptyHoleDiameter", input.EmptyHoleDiameter);
        input.EmptyHoleCount = Math.Max(0, (int)Math.Round(Num("EmptyHoleCount", input.EmptyHoleCount)));
        input.MaxPracticalDepth = Num("MaxPracticalDepth", input.MaxPracticalDepth);
        // Advance is read-only here (set in Define Tunnel Section) - input already carries it.
        input.BoundaryClearanceM = Num("BoundaryClearanceM", input.BoundaryClearanceM);
        input.DrillingAccuracyPercent = Num("DrillingAccuracyPercent", input.DrillingAccuracyPercent);
        input.CollaringErrorM = Num("CollaringErrorM", input.CollaringErrorM);
        input.AngularDeviationMPerM = Num("AngularDeviationMPerM", input.AngularDeviationMPerM);
        input.LookoutAngle = Num("LookoutAngle", input.LookoutAngle);
        input.OverbreakAllowance = Num("OverbreakAllowance", input.OverbreakAllowance);
        input.CutMethod = EnumValue("CutMethod", input.CutMethod);
        input.VCutStyle = EnumValue("VCutStyle", input.VCutStyle);
        input.VCutAngleAxisDeg = Num("VCutAngleAxisDeg", input.VCutAngleAxisDeg);
        input.ContourChargingMode = EnumValue("ContourChargingMode", input.ContourChargingMode);
        input.SkillLevel = EnumValue("SkillLevel", input.SkillLevel);
        input.ContourQuality = EnumValue("ContourQuality", input.ContourQuality);
        return input;
    }

    private void AcceptInput()
    {
        DesignInput candidate = Read();
        List<string> errors = [];
        if (candidate.HoleDiameter is < 25 or > 102) errors.Add("Blast-hole diameter must be between 25 and 102 mm.");
        if (candidate.EmptyHoleDiameter < candidate.HoleDiameter) errors.Add("Relief-hole diameter must be at least the blast-hole diameter.");
        if (candidate.Advance <= 0) errors.Add("Planned round advance must be set in Define Tunnel Section before drilling.");
        if (candidate.MaxPracticalDepth <= 0) errors.Add("Maximum practical drilling depth must be greater than zero.");
        // Rig mismatches (face too large, holes outside the rig range) are warnings (W123), not input errors.
        if (candidate.Advance > candidate.MaxPracticalDepth) errors.Add("Planned advance (set in Define Tunnel Section) cannot exceed the entered practical drilling depth.");
        if (candidate.CollaringErrorM < 0 || candidate.AngularDeviationMPerM < 0) errors.Add("Drilling error values cannot be negative.");
        if (candidate.LookoutAngle is < 0 or > 15) errors.Add("Lookout angle must be between 0 and 15 degrees.");
        if (candidate.CutMethod == CutMethod.Wedge && candidate.VCutAngleAxisDeg is < 20 or > 60)
            errors.Add("V-cut angle to the tunnel axis must be between 20 and 60 degrees.");
        if (!EngineeringDialogStyle.ShowValidation(this, "Drilling and Cut Details", errors)) return;

        Result = candidate;
        DialogResult = DialogResult.OK;
        Close();
    }

    private static TabPage Page(string title, Control content) => EngineeringDialogStyle.CreateInputPage(title, content);

    private static TableLayoutPanel Table() => EngineeringDialogStyle.CreateInputTable();

    private void Add(TableLayoutPanel table, string label, Control control)
    {
        EngineeringDialogStyle.AddInputRow(table, label, control,
            control.MinimumSize.Height > 40 ? control.MinimumSize.Height + 10 : 38, guideKey: GuideKey(control));
    }

    // UI-33: the guide key of a field is the key it was registered under in _fields.
    private string? GuideKey(Control control) => _fields.FirstOrDefault(kv => ReferenceEquals(kv.Value, control)).Key;

    private TextBox NumberField(string key, double value)
    {
        TextBox box = new() { Dock = DockStyle.Fill, Text = value.ToString("0.###", CultureInfo.InvariantCulture) };
        _fields[key] = box;
        return box;
    }

    private TextBox IntegerField(string key, int value)
    {
        TextBox box = new() { Dock = DockStyle.Fill, Text = value.ToString(CultureInfo.InvariantCulture) };
        _fields[key] = box;
        return box;
    }

    private static Label InfoBox(string text, bool multiline = false) => EngineeringDialogStyle.CreateInfoBand(text, multiline);

    private ComboBox EnumField<T>(string key, T value) where T : struct, Enum
    {
        ComboBox combo = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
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
            combo.SelectedItem = value;
        }
        else
        {
            combo.Items.AddRange(Enum.GetNames<T>());
            combo.SelectedItem = value.ToString();
            combo.Format += (_, e) => { if (e.ListItem is string name) e.Value = ModelTreePanel.Words(name); }; // UI-69
        }
        _fields[key] = combo;
        return combo;
    }

    private double Num(string key, double fallback) =>
        _fields.TryGetValue(key, out Control? control) && control is TextBox box && double.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : fallback;

    private T EnumValue<T>(string key, T fallback) where T : struct, Enum
    {
        if (!_fields.TryGetValue(key, out Control? control) || control is not ComboBox combo) return fallback;
        if (combo.SelectedItem is T typed) return typed;
        return combo.SelectedItem is string text && Enum.TryParse(text, out T value) ? value : fallback;
    }

    private static DesignInput Copy(DesignInput source) => new()
    {
        ProjectName = source.ProjectName,
        TunnelName = source.TunnelName,
        Chainage = source.Chainage,
        GeometryType = source.GeometryType,
        Width = source.Width,
        Height = source.Height,
        ArchRadius = source.ArchRadius,
        SidewallHeight = source.SidewallHeight,
        InvertDish = source.InvertDish,
        SidewallRadius = source.SidewallRadius,
        FlatInvert = source.FlatInvert,
        Advance = source.Advance,
        OverbreakAllowance = source.OverbreakAllowance,
        DrillingEquipment = source.DrillingEquipment,
        DrillRigId = source.DrillRigId,
        BlastDesignMethod = source.BlastDesignMethod,
        CutMethod = source.CutMethod,
        HoleDiameter = source.HoleDiameter,
        EmptyHoleDiameter = source.EmptyHoleDiameter,
        EmptyHoleCount = source.EmptyHoleCount,
        MaxPracticalDepth = source.MaxPracticalDepth,
        CollaringErrorM = source.CollaringErrorM,
        AngularDeviationMPerM = source.AngularDeviationMPerM,
        BoundaryClearanceM = source.BoundaryClearanceM,
        VCutAngleAxisDeg = source.VCutAngleAxisDeg,
        VCutStyle = source.VCutStyle,
        DrillingAccuracyPercent = source.DrillingAccuracyPercent,
        LookoutAngle = source.LookoutAngle,
        ContourChargingMode = source.ContourChargingMode,
        SkillLevel = source.SkillLevel,
        ContourQuality = source.ContourQuality
    };
}
