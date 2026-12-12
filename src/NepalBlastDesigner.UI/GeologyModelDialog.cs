using System.Globalization;
using System.Text.RegularExpressions;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

namespace NepalBlastDesigner.UI;

public sealed class GeologyModelDialog : Form
{
    private readonly Dictionary<string, Control> _fields = new(StringComparer.OrdinalIgnoreCase);
    private readonly TextBox _derived = new() { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical };

    /// <summary>Optional numbers where 0 means "not entered / use the engine default" (see InputLimits). They are shown blank
    /// (never as 0, which the shared typical-range check would flag) and a blank box reads back as 0.</summary>
    private static readonly HashSet<string> BlankMeansNotEntered = new(StringComparer.OrdinalIgnoreCase)
    {
        "TensileStrengthMpa", "YoungsModulusGpa", "PWaveVelocityMS", "PoissonsRatio", "Mi", "ProtodyakonovF", "JointSpacing"
    };

    public DesignInput Result { get; private set; }

    public GeologyModelDialog(DesignInput input)
    {
        Result = DesignInputClone.From(input);
        Text = "Rock Properties";
        Width = 860;
        Height = 720;
        MinimumSize = new Size(780, 640);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;

        TabControl tabs = new() { Dock = DockStyle.Fill };
        _pages = [BuildGeneralTab(), BuildStrengthTab(), BuildClassificationTab(), BuildDiscontinuityTab(), BuildDerivedTab()];
        tabs.TabPages.AddRange(_pages);

        Button ok = new() { Text = "Apply", Width = 96 };
        Button cancel = new() { Text = "Cancel", Width = 90, DialogResult = DialogResult.Cancel };
        FlowLayoutPanel buttons = new() { Dock = DockStyle.Bottom, Height = 42, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
        buttons.Controls.Add(ok);   // primary button on the right, as in every dialog
        buttons.Controls.Add(cancel);

        Controls.Add(tabs);
        Controls.Add(buttons);
        AcceptButton = ok;
        CancelButton = cancel;
        ok.Click += (_, _) => AcceptInput();
        EngineeringDialogStyle.Apply(this, "Rock properties",
            "Record the site lithology, strength and discontinuities. The Resolved Basis tab explains which values affect blastability, pull and perimeter-risk checks.", ok);
        UpdateDerived();
        UpdateNavSummaries();
        tabs.SelectedIndexChanged += (_, _) => UpdateNavSummaries();
        foreach (Control field in _fields.Values)
        {
            if (field is ComboBox combo) combo.SelectedIndexChanged += (_, _) => UpdateNavSummaries();
            else if (field is TextBox box) box.Leave += (_, _) => UpdateNavSummaries();
        }
    }

    private TabPage[] _pages = [];

    /// <summary>UI-67: tick and one-line summary per page in the navigation list (mockup "Rock Mass").</summary>
    private void UpdateNavSummaries()
    {
        if (_pages.Length < 5) return;
        DesignInput r;
        try { r = Read(); }
        catch (FormatException) { return; }
        EngineeringDialogStyle.SetPageStatus(_pages[0], PageStatus.Ok, ModelTreePanel.Words(r.RockType.ToString()));
        EngineeringDialogStyle.SetPageStatus(_pages[1], r.UCS > 0 ? PageStatus.Ok : PageStatus.Todo,
            r.UCS > 0 ? $"UCS {r.UCS:0.#}" : "UCS not set");
        int cls = BlastabilityMapper.ResolveRockClass(r);
        EngineeringDialogStyle.SetPageStatus(_pages[2], cls > 0 ? PageStatus.Ok : PageStatus.Todo,
            r.QValue > 0 ? $"Q {r.QValue:0.##}" : r.RMR > 0 ? $"RMR {r.RMR:0}" : "not logged");
        bool structure = !double.IsNaN(r.DominantDipDirectionDeg) && !double.IsNaN(r.DominantDipAngleDeg);
        EngineeringDialogStyle.SetPageStatus(_pages[3], structure ? PageStatus.Ok : PageStatus.Warning,
            structure ? $"{r.DominantDipDirectionDeg:0}/{r.DominantDipAngleDeg:0}" : "DD/DA blank");
        EngineeringDialogStyle.SetPageStatus(_pages[4], cls > 0 ? PageStatus.Ok : PageStatus.Todo,
            cls > 0 ? $"Class {ModelTreePanel.Roman(cls)}" : "not resolved");
    }

    private TabPage BuildGeneralTab()
    {
        TableLayoutPanel table = Table();
        Add(table, "Profile name", TextField("GeologyProfileName", Result.GeologyProfileName));
        Add(table, "Input model type", EnumField("GeologyInputModelType", Result.GeologyInputModelType));
        Add(table, "Rock from catalogue (optional)", RockCatalogField());
        _rockInfo = EngineeringDialogStyle.CreateInfoBand(RockInfoText(RockCatalog.Find(Result.RockCatalogId)), multiline: true);
        EngineeringDialogStyle.AddInputRow(table, "Catalogue values and source", _rockInfo, _rockInfo.MinimumSize.Height + 10);
        Add(table, "Rock type", EnumField("RockType", Result.RockType));
        Add(table, "Lithology description", TextField("LithologyDescription", Result.LithologyDescription));
        Add(table, "Weathering grade", EnumField("WeatheringGrade", Result.WeatheringGrade));
        Add(table, "Groundwater", EnumField("Groundwater", Result.Groundwater));
        Add(table, "Foliated / anisotropic", BoolField("IsFoliated", Result.IsFoliated));
        Add(table, "Squeezing tendency", BoolField("SqueezingRisk", Result.SqueezingRisk));
        return Page("Rock and Water", table);
    }

    private Label? _rockInfo;

    /// <summary>Combo item for "no catalogue rock" - the values stay as entered.</summary>
    private sealed record ManualRock
    {
        public override string ToString() => "(enter values by hand)";
    }

    private ComboBox RockCatalogField()
    {
        ComboBox combo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
        combo.Items.Add(new ManualRock());
        combo.Items.AddRange(RockCatalog.All.Cast<object>().ToArray());
        combo.SelectedItem = (object?)RockCatalog.Find(Result.RockCatalogId) ?? combo.Items[0];
        combo.SelectedIndexChanged += (_, _) =>
        {
            RockCatalogEntry? rock = combo.SelectedItem as RockCatalogEntry;
            if (_rockInfo is not null) _rockInfo.Text = RockInfoText(rock);
            if (rock is null) return;
            // Fill the rock type, description and laboratory values the source publishes; others stay as entered.
            DesignInput probe = Read();
            RockCatalog.ApplyTo(rock, probe);
            if (_fields.TryGetValue("RockType", out Control? rt) && rt is ComboBox rtBox) SelectEnum(rtBox, probe.RockType.ToString());
            SetText("LithologyDescription", probe.LithologyDescription);
            SetNumber("RockDensityGcm3", probe.RockDensityGcm3);
            SetNumber("UCS", probe.UCS);
            SetNumber("TensileStrengthMpa", probe.TensileStrengthMpa);
            SetNumber("YoungsModulusGpa", probe.YoungsModulusGpa);
            SetNumber("PoissonsRatio", probe.PoissonsRatio);
            SetNumber("Mi", probe.Mi);
        };
        _fields["RockCatalogId"] = combo;
        return combo;
    }

    private static string RockInfoText(RockCatalogEntry? rock) => rock is null
        ? "No catalogue rock selected. Site laboratory values always take precedence over catalogue values."
        : $"{rock.Summary()}. Source: {rock.Source}. These values feed predictions only; pattern density follows the rock mass class.";

    private void SetText(string key, string value)
    {
        if (_fields.TryGetValue(key, out Control? c) && c is TextBox box) box.Text = value;
    }

    private void SetNumber(string key, double value) => SetText(key, FormatNumber(key, value));

    private static string FormatNumber(string key, double value) =>
        value == 0 && BlankMeansNotEntered.Contains(key) ? "" : value.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>The catalogue id stays only while every value the entry publishes is still the entered value.</summary>
    private static string CatalogueIdIfUnchanged(RockCatalogEntry? rock, DesignInput input)
    {
        if (rock is null) return "";
        static bool Same(double? published, double entered) => published is not double p || Math.Abs(p - entered) < 1e-6;
        return input.RockType == rock.RockType && Same(rock.DensityGcm3, input.RockDensityGcm3) && Same(rock.UcsMpa, input.UCS) &&
               Same(rock.TensileMpa, input.TensileStrengthMpa) && Same(rock.YoungsModulusGpa, input.YoungsModulusGpa) &&
               Same(rock.PoissonsRatio, input.PoissonsRatio) && Same(rock.Mi, input.Mi)
            ? rock.Id : "";
    }

    private TabPage BuildStrengthTab()
    {
        // V6 S7 §5.3: strength numbers sit in a collapsed "Laboratory values" expander -
        // they feed prediction models only, never the blast pattern itself.
        Panel outer = new() { Dock = DockStyle.Fill };
        TableLayoutPanel table = Table();
        table.Visible = false;
        Add(table, "Rock density g/cm3", NumberField("RockDensityGcm3", Result.RockDensityGcm3));
        Add(table, "UCS MPa", NumberField("UCS", Result.UCS));
        Add(table, "Tensile strength MPa", NumberField("TensileStrengthMpa", Result.TensileStrengthMpa));
        Add(table, "Young's modulus GPa", NumberField("YoungsModulusGpa", Result.YoungsModulusGpa));
        Add(table, "Poisson's ratio", NumberField("PoissonsRatio", Result.PoissonsRatio));
        Add(table, "P-wave velocity m/s", NumberField("PWaveVelocityMS", Result.PWaveVelocityMS));
        Add(table, "Hoek-Brown mi", NumberField("Mi", Result.Mi));
        Add(table, "Disturbance factor D", NumberField("DisturbanceFactorD", Result.DisturbanceFactorD));
        Add(table, "Protodyakonov f", NumberField("ProtodyakonovF", Result.ProtodyakonovF));

        Button toggle = new()
        {
            Text = "▸ Laboratory values (optional — predictions only)", Dock = DockStyle.Top, Height = 28,
            TextAlign = ContentAlignment.MiddleLeft, FlatStyle = FlatStyle.Flat
        };
        toggle.FlatAppearance.BorderSize = 0;
        toggle.Click += (_, _) =>
        {
            table.Visible = !table.Visible;
            toggle.Text = (table.Visible ? "▾ " : "▸ ") + "Laboratory values (optional — predictions only)";
        };
        Label provenance = new()
        {
            Dock = DockStyle.Top, Height = 34, Padding = new Padding(6, 2, 6, 0),
            ForeColor = Color.FromArgb(120, 126, 132), Font = new Font("Segoe UI", 7.8f),
            Text = "These values feed strength-based predictions (overbreak, damage-radius estimates) only - they do not affect the blast pattern, hole count, or charging."
        };
        outer.Controls.Add(table);
        outer.Controls.Add(provenance);
        outer.Controls.Add(toggle);
        return Page("Strength", outer);
    }

    private Label? _classificationInfo;

    private TabPage BuildClassificationTab()
    {
        // V6 S7 §5.1: Q/RMR live ONLY in the Rock Mass Quality dialog now - this tab shows
        // the resolved class read-only with a link, rather than re-asking the same values.
        // (GSI retired as an input basis - S9 (b), 2026-08-24.)
        Panel panel = new() { Dock = DockStyle.Fill, Padding = new Padding(12) };
        LinkLabel link = new()
        {
            Dock = DockStyle.Top, Height = 24, Text = "Edit in Rock Mass Quality…",
            LinkColor = Color.FromArgb(30, 100, 170)
        };
        Label info = new() { Dock = DockStyle.Top, Height = 130, Font = new Font("Segoe UI", 9.5f) };
        _classificationInfo = info;
        RefreshClassificationInfo();
        link.LinkClicked += (_, _) =>
        {
            using RockMassQualityDialog dialog = new(Result);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            Result.RockMassQualityClass = dialog.Result.RockMassQualityClass;
            Result.RockMassQualityConfirmed = dialog.Result.RockMassQualityConfirmed;
            Result.RockMassQualityBasis = dialog.Result.RockMassQualityBasis;
            Result.RockMassQualityOverrideReason = dialog.Result.RockMassQualityOverrideReason;
            Result.RQD = dialog.Result.RQD;
            Result.Jn = dialog.Result.Jn;
            Result.Jr = dialog.Result.Jr;
            Result.Ja = dialog.Result.Ja;
            Result.Jw = dialog.Result.Jw;
            Result.SRF = dialog.Result.SRF;
            Result.QValue = dialog.Result.QValue;
            Result.RMR = dialog.Result.RMR;
            Result.SprClass = dialog.Result.SprClass;
            RefreshClassificationInfo();
            UpdateDerived();
            UpdateNavSummaries();
        };
        panel.Controls.Add(info);
        panel.Controls.Add(link);
        return Page("Q / RMR", panel);
    }

    private void RefreshClassificationInfo()
    {
        if (_classificationInfo is null) return;
        int cls = BlastabilityMapper.ResolveRockClass(Result);
        if (Result.RockMassQualityBasis == RockBasis.Blastability)
        {
            // ENG-28: the blastability class was chosen directly; say so instead of "not resolved".
            _classificationInfo.Text = BlastabilityMapper.ResolveChargeDemand(Result).BasisText + "\n" +
                $"Q = {Result.QValue:0.###}   RMR = {Result.RMR:0} (checked against the choice, not used to set it)";
            return;
        }
        _classificationInfo.Text = cls == 0
            ? "Rock mass class not yet resolved. Use \"Edit in Rock Mass Quality…\" below."
            : $"{BlastabilityMapper.DescribeRockClass(cls)}\n" +
              $"Basis: {(string.IsNullOrEmpty(Result.RockMassQualityBasis) ? "(not recorded)" : Result.RockMassQualityBasis)}\n" +
              $"Q = {Result.QValue:0.###}   RMR = {Result.RMR:0}" +
              (cls == 6 ? "\nClass VI - senior review required." : "");
    }

    private TabPage BuildDiscontinuityTab()
    {
        TableLayoutPanel table = Table();
        Add(table, "Tunnel drive azimuth deg", NumberField("AzimuthDegrees", Result.AzimuthDegrees));
        // UI-33: an unmapped orientation (NaN) used to show as 0 and was read back as a real
        // 0 deg / 0 deg joint set on Apply, silently replacing the "orientation missing" warning
        // with a structural correction for a horizontal joint. Blank now stays "not mapped".
        Add(table, "Dominant dip direction DD deg", OrientationField("DominantDipDirectionDeg", Result.DominantDipDirectionDeg));
        Add(table, "Dominant dip angle DA deg", OrientationField("DominantDipAngleDeg", Result.DominantDipAngleDeg));
        Add(table, "Joint spacing m", NumberField("JointSpacing", Result.JointSpacing));
        Add(table, "Persistence m", NumberField("JointPersistenceM", Result.JointPersistenceM));
        Add(table, "Aperture mm", NumberField("JointApertureMm", Result.JointApertureMm));
        Add(table, "Roughness", TextField("JointRoughness", Result.JointRoughness));
        Add(table, "Infilling", TextField("JointInfilling", Result.JointInfilling));
        Add(table, "Relative importance 0-1", NumberField("DominantStructureWeight", Result.DominantStructureWeight));
        Add(table, "Major lithological contacts", NumberField("MajorLithologicalContacts", Result.MajorLithologicalContacts));
        return Page("Structure", table);
    }

    private TabPage BuildDerivedTab()
    {
        Button refresh = new() { Text = "Refresh Derived Basis", Dock = DockStyle.Top, Height = 30 };
        refresh.Click += (_, _) => { Result = Read(); UpdateDerived(); };
        Panel panel = new() { Dock = DockStyle.Fill };
        panel.Controls.Add(_derived);
        panel.Controls.Add(refresh);
        return Page("Resolved basis", panel);
    }

    private void UpdateDerived()
    {
        GeologyDesignBasis basis = GeologyNormalizer.Normalize(Result);
        _derived.Text =
            $"Blastability: {basis.BlastabilityClass}{Environment.NewLine}" +
            $"Pull risk: {basis.PullRiskClass}{Environment.NewLine}" +
            $"Overbreak risk: {basis.OverbreakRiskClass}{Environment.NewLine}" +
            $"Confidence: {basis.ConfidenceScore:P0}{Environment.NewLine}" +
            $"Corrections: cut {basis.CutChargeCorrectionFactor:F2}, stoping {basis.StopingChargeCorrectionFactor:F2}, contour charge {basis.ContourChargeCorrectionFactor:F2}, contour spacing {basis.ContourSpacingCorrectionFactor:F2}, round length {basis.RoundLengthCorrectionFactor:F2}{Environment.NewLine}" +
            $"Vulnerable side: {basis.StructuralAdjustment.VulnerableSide}{Environment.NewLine}{Environment.NewLine}" +
            "Warnings:" + Environment.NewLine +
            string.Join(Environment.NewLine, basis.Warnings.Select(w => $"{w.Code}: {w.Message}")) +
            Environment.NewLine + Environment.NewLine +
            "Structural notes:" + Environment.NewLine +
            string.Join(Environment.NewLine, basis.StructuralAdjustment.Notes);
    }

    private DesignInput Read()
    {
        DesignInput input = DesignInputClone.From(Result);
        input.GeologyProfileName = TextValue("GeologyProfileName", input.GeologyProfileName);
        input.GeologyInputModelType = EnumValue("GeologyInputModelType", input.GeologyInputModelType);
        input.RockType = EnumValue("RockType", input.RockType);
        input.LithologyDescription = TextValue("LithologyDescription", input.LithologyDescription);
        input.WeatheringGrade = EnumValue("WeatheringGrade", input.WeatheringGrade);
        input.Groundwater = EnumValue("Groundwater", input.Groundwater);
        input.IsFoliated = BoolValue("IsFoliated", input.IsFoliated);
        input.SqueezingRisk = BoolValue("SqueezingRisk", input.SqueezingRisk);
        input.RockDensityGcm3 = Num("RockDensityGcm3", input.RockDensityGcm3);
        input.UCS = Num("UCS", input.UCS);
        input.TensileStrengthMpa = Num("TensileStrengthMpa", input.TensileStrengthMpa);
        input.YoungsModulusGpa = Num("YoungsModulusGpa", input.YoungsModulusGpa);
        input.PoissonsRatio = Num("PoissonsRatio", input.PoissonsRatio);
        input.PWaveVelocityMS = Num("PWaveVelocityMS", input.PWaveVelocityMS);
        input.Mi = Num("Mi", input.Mi);
        input.DisturbanceFactorD = Num("DisturbanceFactorD", input.DisturbanceFactorD);
        input.ProtodyakonovF = Num("ProtodyakonovF", input.ProtodyakonovF);
        // RQD/RMR/QValue/Jn/Jr/Ja/Jw/SRF are edited ONLY in the Rock Mass Quality dialog
        // now (V6 S7 §5.1) - Result already carries whatever that dialog last confirmed.
        input.AzimuthDegrees = Num("AzimuthDegrees", input.AzimuthDegrees);
        input.DominantDipDirectionDeg = Orientation("DominantDipDirectionDeg", input.DominantDipDirectionDeg);
        input.DominantDipAngleDeg = Orientation("DominantDipAngleDeg", input.DominantDipAngleDeg);
        input.JointSpacing = Num("JointSpacing", input.JointSpacing);
        input.JointPersistenceM = Num("JointPersistenceM", input.JointPersistenceM);
        input.JointApertureMm = Num("JointApertureMm", input.JointApertureMm);
        input.JointRoughness = TextValue("JointRoughness", input.JointRoughness);
        input.JointInfilling = TextValue("JointInfilling", input.JointInfilling);
        input.DominantStructureWeight = Num("DominantStructureWeight", input.DominantStructureWeight);
        input.MajorLithologicalContacts = (int)Math.Round(Num("MajorLithologicalContacts", input.MajorLithologicalContacts));
        if (_fields.TryGetValue("RockCatalogId", out Control? rockControl) && rockControl is ComboBox rockCombo)
            input.RockCatalogId = CatalogueIdIfUnchanged(rockCombo.SelectedItem as RockCatalogEntry, input);
        return input;
    }

    private void AcceptInput()
    {
        DesignInput candidate = Read();
        List<string> errors = [];
        if (candidate.RockDensityGcm3 is < 1.0 or > 4.0) errors.Add("Rock density must be between 1.0 and 4.0 g/cm3.");
        if (candidate.UCS <= 0) errors.Add("UCS must be greater than zero.");
        if (candidate.PoissonsRatio is < 0 or >= 0.5) errors.Add("Poisson's ratio must be at least 0 and less than 0.5.");
        if (candidate.JointSpacing < 0) errors.Add("Joint spacing cannot be negative.");
        if (candidate.DominantDipDirectionDeg is < 0 or > 360) errors.Add("Dip direction must be between 0 and 360 degrees.");
        if (candidate.DominantDipAngleDeg is < 0 or > 90) errors.Add("Dip angle must be between 0 and 90 degrees.");
        if (double.IsNaN(candidate.DominantDipDirectionDeg) != double.IsNaN(candidate.DominantDipAngleDeg))
            errors.Add("Enter both dip direction and dip angle of the dominant set, or leave both blank if it is not mapped.");
        if (!EngineeringDialogStyle.ShowValidation(this, "Rock Properties", errors)) return;

        Result = candidate;
        DialogResult = DialogResult.OK;
        Close();
    }

    private static TabPage Page(string title, Control content) => EngineeringDialogStyle.CreateInputPage(title, content);

    private static TableLayoutPanel Table() => EngineeringDialogStyle.CreateInputTable();

    private void Add(TableLayoutPanel table, string label, Control control)
    {
        // The caption-wrap estimate is in device pixels; 96-dpi 250 wrapped "(record only)" captions at 150 % and doubled the row.
        EngineeringDialogStyle.AddInputRow(table, label, control, assumedLabelColumnWidth: (int)Math.Ceiling(340 * DeviceDpi / 96f), guideKey: GuideKey(control));
        // The row stretches the editor to the full cell, so the (centred) caption sits lower than a fixed-height editor.
        // Anchoring left/right instead of docking centres the editor vertically on the caption.
        switch (control)
        {
            case TextBox { Multiline: false } or ComboBox or NumericUpDown:
                control.Dock = DockStyle.None;
                control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
                break;
            case CheckBox:
                control.Dock = DockStyle.None;
                control.Anchor = AnchorStyles.Left;
                break;
        }
    }

    // UI-33: the guide key of a field is the key it was registered under in _fields.
    private string? GuideKey(Control control) => _fields.FirstOrDefault(kv => ReferenceEquals(kv.Value, control)).Key;

    private TextBox TextField(string key, string value)
    {
        TextBox box = new() { Text = value, Dock = DockStyle.Fill };
        _fields[key] = box;
        return box;
    }

    private TextBox OrientationField(string key, double value) =>
        TextField(key, double.IsNaN(value) ? "" : value.ToString("0.###", CultureInfo.InvariantCulture));

    // Blank = not mapped (NaN); anything else must parse.
    private double Orientation(string key, double fallback) =>
        _fields.TryGetValue(key, out Control? c) && c is TextBox box && string.IsNullOrWhiteSpace(box.Text) ? double.NaN : Num(key, fallback);

    private TextBox NumberField(string key, double value)
    {
        TextBox box = new() { Text = FormatNumber(key, value), Dock = DockStyle.Fill };
        if (BlankMeansNotEntered.Contains(key)) box.PlaceholderText = "not entered";
        _fields[key] = box;
        return box;
    }

    private CheckBox BoolField(string key, bool value)
    {
        CheckBox box = new() { Checked = value, Dock = DockStyle.Left };
        _fields[key] = box;
        return box;
    }

    private ComboBox EnumField<T>(string key, T value) where T : struct, Enum
    {
        ComboBox combo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
        // Items show readable names ("Combined advanced"); the enum name stays the bound value.
        combo.Items.AddRange(Enum.GetNames<T>().Select(n => (object)new EnumItem(n)).ToArray());
        SelectEnum(combo, value.ToString());
        _fields[key] = combo;
        return combo;
    }

    /// <summary>A combo entry: the enum member name is the value, <see cref="Humanize"/> is what the user reads.</summary>
    private sealed record EnumItem(string Name)
    {
        public override string ToString() => Humanize(Name);
    }

    private static void SelectEnum(ComboBox combo, string name) =>
        combo.SelectedItem = combo.Items.OfType<EnumItem>().FirstOrDefault(i => i.Name == name);

    /// <summary>"CombinedAdvanced" becomes "Combined advanced"; all-capital words (TBM) are kept.</summary>
    internal static string Humanize(string name)
    {
        string[] words = Regex.Split(name, @"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])");
        return string.Join(" ", words.Select((w, i) => i == 0 || (w.Length > 1 && w.All(char.IsUpper)) ? w : w.ToLowerInvariant()));
    }

    private string TextValue(string key, string fallback) => _fields.TryGetValue(key, out Control? c) && c is TextBox box ? box.Text : fallback;
    private double Num(string key, double fallback)
    {
        if (!_fields.TryGetValue(key, out Control? c) || c is not TextBox box) return fallback;
        if (BlankMeansNotEntered.Contains(key) && string.IsNullOrWhiteSpace(box.Text)) return 0;
        return double.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : fallback;
    }
    private bool BoolValue(string key, bool fallback) => _fields.TryGetValue(key, out Control? c) && c is CheckBox box ? box.Checked : fallback;
    private T EnumValue<T>(string key, T fallback) where T : struct, Enum => _fields.TryGetValue(key, out Control? c) && c is ComboBox combo && combo.SelectedItem is EnumItem item && Enum.TryParse(item.Name, out T value) ? value : fallback;

    private static DesignInput Copy(DesignInput source) => new()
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
        DrawingNo = source.DrawingNo,
        Revision = source.Revision,
        PreparedBy = source.PreparedBy,
        CheckedBy = source.CheckedBy,
        ApprovedBy = source.ApprovedBy,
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
        ExcavationMethod = source.ExcavationMethod,
        RockType = source.RockType,
        GeologyInputModelType = source.GeologyInputModelType,
        GeologyProfileName = source.GeologyProfileName,
        LithologyDescription = source.LithologyDescription,
        WeatheringGrade = source.WeatheringGrade,
        RockDensityGcm3 = source.RockDensityGcm3,
        TensileStrengthMpa = source.TensileStrengthMpa,
        YoungsModulusGpa = source.YoungsModulusGpa,
        PoissonsRatio = source.PoissonsRatio,
        PWaveVelocityMS = source.PWaveVelocityMS,
        Mi = source.Mi,
        DisturbanceFactorD = source.DisturbanceFactorD,
        UCS = source.UCS,
        ProtodyakonovF = source.ProtodyakonovF,
        RMR = source.RMR,
        QValue = source.QValue,
        RQD = source.RQD,
        Jn = source.Jn,
        Jr = source.Jr,
        Ja = source.Ja,
        Jw = source.Jw,
        SRF = source.SRF,
        JointSpacing = source.JointSpacing,
        JointPersistenceM = source.JointPersistenceM,
        JointApertureMm = source.JointApertureMm,
        JointRoughness = source.JointRoughness,
        JointInfilling = source.JointInfilling,
        DominantDipDirectionDeg = source.DominantDipDirectionDeg,
        DominantDipAngleDeg = source.DominantDipAngleDeg,
        DominantStructureWeight = source.DominantStructureWeight,
        MajorLithologicalContacts = source.MajorLithologicalContacts,
        Groundwater = source.Groundwater,
        IsFoliated = source.IsFoliated,
        SqueezingRisk = source.SqueezingRisk,
        DrillingEquipment = source.DrillingEquipment,
        BlastDesignMethod = source.BlastDesignMethod,
        HoleDiameter = source.HoleDiameter,
        EmptyHoleDiameter = source.EmptyHoleDiameter,
        MaxPracticalDepth = source.MaxPracticalDepth,
        CollaringErrorM = source.CollaringErrorM,
        AngularDeviationMPerM = source.AngularDeviationMPerM,
        BoundaryClearanceM = source.BoundaryClearanceM,
        VCutAngleAxisDeg = source.VCutAngleAxisDeg,
        VCutStyle = source.VCutStyle,
        DrillingAccuracyPercent = source.DrillingAccuracyPercent,
        LookoutAngle = source.LookoutAngle,
        ExplosiveProductId = source.ExplosiveProductId,
        ExplosiveSnapshot = source.ExplosiveSnapshot,
        CouplingRatio = source.CouplingRatio,
        StemLength = source.StemLength,
        CutChargeMultiplier = source.CutChargeMultiplier,
        StopingChargeMultiplier = source.StopingChargeMultiplier,
        ContourChargeMultiplier = source.ContourChargeMultiplier,
        LifterChargeMultiplier = source.LifterChargeMultiplier,
        DetonatorSystem = source.DetonatorSystem,
        DelayInterval = source.DelayInterval,
        MaxChargePerDelay = source.MaxChargePerDelay,
        VibrationDistance = source.VibrationDistance,
        PpvSiteConstantK = source.PpvSiteConstantK,
        PpvAttenuationAlpha = source.PpvAttenuationAlpha,
        PpvLimit = source.PpvLimit,
        CutMethod = source.CutMethod
    };
}
