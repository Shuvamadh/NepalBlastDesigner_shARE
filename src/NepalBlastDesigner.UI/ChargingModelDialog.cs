using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Data;
using NepalBlastDesigner.Engine;

namespace NepalBlastDesigner.UI;

public sealed class ChargingModelDialog : Form
{
    private readonly Dictionary<string, Control> _fields = new(StringComparer.OrdinalIgnoreCase);
    private readonly TextBox _preview = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };

    private const string MainExplosiveItem = "(main explosive)";
    private const string NoBottomItem = "(none)";
    private readonly List<ExplosiveProduct> _library;
    private readonly Dictionary<ChargeZone, (ComboBox Product, ComboBox Bottom)> _zoneCombos = [];

    public DesignInput Result { get; private set; }

    public ChargingModelDialog(DesignInput input, IEnumerable<ExplosiveProduct>? library = null)
    {
        Result = Copy(input);
        _library = [.. (library ?? SeedData.Explosives()).Select(CopyProduct)];
        Text = "Charging Adjustments";
        Width = 820;
        Height = 650;
        MinimumSize = new Size(740, 570);
        StartPosition = FormStartPosition.CenterParent;

        TabControl tabs = new() { Dock = DockStyle.Fill };
        tabs.TabPages.Add(BuildGeneralTab());
        tabs.TabPages.Add(BuildGroupMultipliersTab());
        tabs.TabPages.Add(BuildZoneProductsTab());
        tabs.TabPages.Add(BuildPreviewTab());

        FlowLayoutPanel buttons = new() { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
        Button ok = new() { Text = "Apply", Width = 96 };
        Button cancel = new() { Text = "Cancel", Width = 88, DialogResult = DialogResult.Cancel };
        ok.Click += (_, _) => AcceptInput();
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);

        Controls.Add(tabs);
        Controls.Add(buttons);
        AcceptButton = ok;
        CancelButton = cancel;
        EngineeringDialogStyle.Apply(this, "Charging adjustments",
            "The main explosive applies to every zone unless a zone product is chosen on the Products by Zone tab. The engineer-reviewed multipliers adjust the charge quantity assigned to each hole group.", ok);
        UpdatePreview();
    }

    private TabPage BuildGeneralTab()
    {
        TableLayoutPanel table = Table();
        // V6 S7 §5.1/§5.4: hole diameter and advance are set ONLY in Drilling & Cut now -
        // shown here read-only so the two dialogs cannot disagree.
        Add(table, "Explosive", InfoBox($"{Result.ExplosiveSnapshot.Manufacturer} - {Result.ExplosiveSnapshot.ProductName}"));
        Add(table, "Hole diameter, mm (set in Drilling & Cut)", InfoBox(Result.HoleDiameter.ToString("0.#", CultureInfo.InvariantCulture)));
        Add(table, "Cartridge diameter, mm", NumberField("CartridgeDiameter", Result.ExplosiveSnapshot.CartridgeDiameter));
        Add(table, "Coupling ratio (derived)", InfoBox(CouplingRatioText(Result)));
        Add(table, "Advance, m (set in Drilling & Cut)", InfoBox(Result.Advance.ToString("0.##", CultureInfo.InvariantCulture)));
        return Page("Charge Basis", table);
    }

    private TabPage BuildGroupMultipliersTab()
    {
        TableLayoutPanel table = Table();
        Add(table, "Cut charge multiplier", NumberField("CutChargeMultiplier", Result.CutChargeMultiplier));
        Add(table, "Stoping charge multiplier", NumberField("StopingChargeMultiplier", Result.StopingChargeMultiplier));
        Add(table, "Contour charge multiplier", NumberField("ContourChargeMultiplier", Result.ContourChargeMultiplier));
        Add(table, "Lifter charge multiplier", NumberField("LifterChargeMultiplier", Result.LifterChargeMultiplier));
        Add(table, "Engineering note", InfoBox("Multipliers are transparent project/design factors. Keep defaults at 1.00 unless an engineer approves a geology, perimeter-control, or field-calibration adjustment.", multiline: true));
        return Page("Group Multipliers", table);
    }

    private TabPage BuildZoneProductsTab()
    {
        TableLayoutPanel table = Table();
        foreach (ChargeZone zone in Enum.GetValues<ChargeZone>())
        {
            ZoneCharging? entry = Result.ZoneChargingPlan.FirstOrDefault(z => z.Zone == zone);
            ComboBox product = ZoneCombo(MainExplosiveItem, entry?.Product);
            ComboBox bottom = ZoneCombo(NoBottomItem, entry?.BottomProduct);
            _zoneCombos[zone] = (product, bottom);
            TableLayoutPanel pair = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            pair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            pair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            pair.Controls.Add(product, 0, 0);
            pair.Controls.Add(bottom, 1, 0);
            Add(table, ZoneLabel(zone), pair);
        }
        Add(table, "Reading this table", InfoBox("Left: product loaded in the zone; right: separate bottom-charge product (used only by the DoED bottom/column rule, not by the NTNU single-column charge, the cut or the smooth-blasting contour). \"(main explosive)\" keeps the round's main explosive for that zone.", multiline: true));
        return Page("Products by Zone", table);
    }

    private static string ZoneLabel(ChargeZone zone) => zone switch
    {
        ChargeZone.RowNearestContour => "Row nearest contour",
        ChargeZone.Stoping => "Stoping (incl. easers)",
        _ => zone.ToString()
    };

    private ComboBox ZoneCombo(string noneText, ExplosiveProduct? selected)
    {
        ComboBox combo = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        combo.Format += (_, e) =>
        {
            if (e.ListItem is ExplosiveProduct p) e.Value = ProductStatus.WithStatus(p); // DAT-9
        };
        combo.Items.Add(noneText);
        foreach (ExplosiveProduct p in _library) combo.Items.Add(p);
        if (selected == null)
        {
            combo.SelectedIndex = 0;
            return combo;
        }
        ExplosiveProduct? match = _library.FirstOrDefault(p => p.Manufacturer == selected.Manufacturer && p.ProductName == selected.ProductName &&
            p.CartridgeDiameter.Equals(selected.CartridgeDiameter));
        if (match == null)
        {
            // A product stored in the project but absent from the library stays selectable.
            match = CopyProduct(selected);
            combo.Items.Add(match);
        }
        combo.SelectedItem = match;
        return combo;
    }

    private List<ZoneCharging> ReadZonePlan()
    {
        List<ZoneCharging> plan = [];
        foreach (ChargeZone zone in Enum.GetValues<ChargeZone>())
        {
            if (!_zoneCombos.TryGetValue(zone, out (ComboBox Product, ComboBox Bottom) c)) continue;
            ExplosiveProduct? product = c.Product.SelectedItem as ExplosiveProduct;
            ExplosiveProduct? bottom = c.Bottom.SelectedItem as ExplosiveProduct;
            if (product == null && bottom == null) continue; // "(main explosive)" clears the zone entry
            plan.Add(new ZoneCharging
            {
                Zone = zone,
                Product = product == null ? null : CopyProduct(product),
                BottomProduct = bottom == null ? null : CopyProduct(bottom)
            });
        }
        return plan;
    }

    internal static ExplosiveProduct CopyProduct(ExplosiveProduct p) => ProjectJson.DeepClone(p);

    private TabPage BuildPreviewTab()
    {
        Button refresh = new() { Dock = DockStyle.Top, Height = 30, Text = "Refresh Preview" };
        refresh.Click += (_, _) => UpdatePreview();
        Panel panel = new() { Dock = DockStyle.Fill };
        panel.Controls.Add(_preview);
        panel.Controls.Add(refresh);
        return Page("Preview", panel);
    }

    private void UpdatePreview()
    {
        DesignInput input = Read();
        ExplosiveProduct p = input.ExplosiveSnapshot;
        p.CartridgeDiameter = Num("CartridgeDiameter", p.CartridgeDiameter);
        double cartridgeDiameterM = p.CartridgeDiameter / 1000.0;
        double kgPerM = p.Density * Math.PI * cartridgeDiameterM * cartridgeDiameterM / 4.0;
        // Rough preview-only stem estimate (10% of advance); the strict engines compute their own
        // per-zone stem from published rules (10*d / 0.1*L / 0.3*L) - see the Method Trace after
        // Compute for the actual applied values, not this dialog's preview.
        double approxStem = 0.1 * input.Advance;
        double chargeLength = Math.Max(0.2, input.Advance - approxStem);
        double cartridgeMass = p.CartridgeMass > 0 ? p.CartridgeMass : kgPerM * p.CartridgeLength / 1000.0;
        double cartridges = cartridgeMass > 0 ? kgPerM * chargeLength / cartridgeMass : 0;
        BlastDesign previewDesign = DesignEngine.Calculate(input);

        _preview.Text =
            $"Linear charge concentration: {kgPerM:F3} kg/m{Environment.NewLine}" +
            $"Charge length estimate (approx. stem = 10% advance): {chargeLength:F2} m{Environment.NewLine}" +
            $"Estimated cartridge count for full column: {cartridges:F1}{Environment.NewLine}" +
            $"Coupling ratio: {CouplingRatioText(input)}{Environment.NewLine}{Environment.NewLine}" +
            $"Group multipliers: cut {input.CutChargeMultiplier:F2}, stoping {input.StopingChargeMultiplier:F2}, contour {input.ContourChargeMultiplier:F2}, lifter {input.LifterChargeMultiplier:F2}{Environment.NewLine}" +
            $"Preview total explosive: {previewDesign.TotalExplosiveKg:F2} kg{Environment.NewLine}" +
            $"Preview specific charge: {previewDesign.SpecificCharge:F2} kg/m3{Environment.NewLine}" +
            $"Preview max charge per delay: {previewDesign.MaxChargePerDelayActual:F2} kg{Environment.NewLine}{Environment.NewLine}" +
            "Use the Charging Summary tab after Compute for the final group-wise schedule.";
    }

    private static string CouplingRatioText(DesignInput input) =>
        input.HoleDiameter > 0
            ? (input.ExplosiveSnapshot.CartridgeDiameter / input.HoleDiameter).ToString("F2", CultureInfo.InvariantCulture)
            : "n/a";

    private DesignInput Read()
    {
        DesignInput input = Copy(Result);
        // HoleDiameter/Advance are read-only here (set in Drilling & Cut) - input already carries them.
        input.ExplosiveSnapshot.CartridgeDiameter = Num("CartridgeDiameter", input.ExplosiveSnapshot.CartridgeDiameter);
        input.CouplingRatio = input.HoleDiameter > 0 ? input.ExplosiveSnapshot.CartridgeDiameter / input.HoleDiameter : 0;
        input.CutChargeMultiplier = Num("CutChargeMultiplier", input.CutChargeMultiplier);
        input.StopingChargeMultiplier = Num("StopingChargeMultiplier", input.StopingChargeMultiplier);
        input.ContourChargeMultiplier = Num("ContourChargeMultiplier", input.ContourChargeMultiplier);
        input.LifterChargeMultiplier = Num("LifterChargeMultiplier", input.LifterChargeMultiplier);
        if (_zoneCombos.Count > 0) input.ZoneChargingPlan = ReadZonePlan();
        return input;
    }

    private void AcceptInput()
    {
        DesignInput candidate = Read();
        List<string> errors = [];
        if (candidate.HoleDiameter <= 0) errors.Add("Blast-hole diameter must be set in Drilling & Cut before charging.");
        if (candidate.ExplosiveSnapshot.CartridgeDiameter <= 0) errors.Add("Cartridge diameter must be greater than zero.");
        if (candidate.ExplosiveSnapshot.CartridgeDiameter > candidate.HoleDiameter)
            errors.Add("Cartridge diameter cannot exceed blast-hole diameter.");
        if (candidate.Advance <= 0) errors.Add("Round advance must be set in Drilling & Cut before charging.");
        ValidateMultiplier(errors, "Cut", candidate.CutChargeMultiplier);
        ValidateMultiplier(errors, "Stoping", candidate.StopingChargeMultiplier);
        ValidateMultiplier(errors, "Contour", candidate.ContourChargeMultiplier);
        ValidateMultiplier(errors, "Lifter", candidate.LifterChargeMultiplier);
        if (!EngineeringDialogStyle.ShowValidation(this, "Charging Adjustments", errors)) return;

        Result = candidate;
        DialogResult = DialogResult.OK;
        Close();
    }

    private static void ValidateMultiplier(List<string> errors, string zone, double value)
    {
        if (value is < 0.05 or > 3.0) errors.Add($"{zone} charge multiplier must be between 0.05 and 3.00.");
    }

    private static TabPage Page(string title, Control content) => EngineeringDialogStyle.CreateInputPage(title, content);

    private static TableLayoutPanel Table() => EngineeringDialogStyle.CreateInputTable();

    private void Add(TableLayoutPanel table, string label, Control control)
    {
        EngineeringDialogStyle.AddInputRow(table, label, control,
            control.MinimumSize.Height > 40 ? control.MinimumSize.Height + 10 : 38, guideKey: GuideKey(control));
    }

    // UI-33: the guide key of a field is the key it was registered under in _fields; the
    // cartridge diameter here is the explosive product's.
    private string? GuideKey(Control control)
    {
        string? key = _fields.FirstOrDefault(kv => ReferenceEquals(kv.Value, control)).Key;
        return key == "CartridgeDiameter" ? DesignInputGuide.ExplosivePrefix + key : key;
    }

    private TextBox NumberField(string key, double value)
    {
        TextBox box = new() { Dock = DockStyle.Fill, Text = value.ToString("0.###", CultureInfo.InvariantCulture) };
        _fields[key] = box;
        return box;
    }

    private static Label InfoBox(string text, bool multiline = false) => EngineeringDialogStyle.CreateInfoBand(text, multiline);

    private double Num(string key, double fallback) =>
        _fields.TryGetValue(key, out Control? control) && control is TextBox box && double.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : fallback;

    private static DesignInput Copy(DesignInput source)
    {
        DesignInput copy = new()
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
            BlastDesignMethod = source.BlastDesignMethod,
            CutMethod = source.CutMethod,
            VCutStyle = source.VCutStyle,
            HoleDiameter = source.HoleDiameter,
            EmptyHoleDiameter = source.EmptyHoleDiameter,
            MaxPracticalDepth = source.MaxPracticalDepth,
            DrillingAccuracyPercent = source.DrillingAccuracyPercent,
            LookoutAngle = source.LookoutAngle,
            StemLength = source.StemLength,
            CouplingRatio = source.CouplingRatio,
            CutChargeMultiplier = source.CutChargeMultiplier,
            StopingChargeMultiplier = source.StopingChargeMultiplier,
            ContourChargeMultiplier = source.ContourChargeMultiplier,
            LifterChargeMultiplier = source.LifterChargeMultiplier,
            DetonatorSystem = source.DetonatorSystem,
            DelayInterval = source.DelayInterval,
            MaxChargePerDelay = source.MaxChargePerDelay,
            PpvLimit = source.PpvLimit,
            UCS = source.UCS,
            RMR = source.RMR,
            QValue = source.QValue,
            RQD = source.RQD,
            Jn = source.Jn,
            Jr = source.Jr,
            Ja = source.Ja,
            Jw = source.Jw,
            SRF = source.SRF,
            RockType = source.RockType,
            WeatheringGrade = source.WeatheringGrade,
            Groundwater = source.Groundwater,
            IsFoliated = source.IsFoliated
        };
        copy.ExplosiveSnapshot = new ExplosiveProduct
        {
            Id = source.ExplosiveSnapshot.Id,
            Manufacturer = source.ExplosiveSnapshot.Manufacturer,
            ProductName = source.ExplosiveSnapshot.ProductName,
            ExplosiveType = source.ExplosiveSnapshot.ExplosiveType,
            Density = source.ExplosiveSnapshot.Density,
            CartridgeDiameter = source.ExplosiveSnapshot.CartridgeDiameter,
            CartridgeLength = source.ExplosiveSnapshot.CartridgeLength,
            CartridgeMass = source.ExplosiveSnapshot.CartridgeMass,
            VOD = source.ExplosiveSnapshot.VOD,
            SpecificEnergy = source.ExplosiveSnapshot.SpecificEnergy,
            GasVolume = source.ExplosiveSnapshot.GasVolume,
            RWS = source.ExplosiveSnapshot.RWS,
            RBS = source.ExplosiveSnapshot.RBS,
            WaterResistance = source.ExplosiveSnapshot.WaterResistance,
            FumesClass = source.ExplosiveSnapshot.FumesClass,
            WetHoleSuitable = source.ExplosiveSnapshot.WetHoleSuitable,
            UndergroundSuitable = source.ExplosiveSnapshot.UndergroundSuitable,
            DatasheetReference = source.ExplosiveSnapshot.DatasheetReference,
            DatasheetDate = source.ExplosiveSnapshot.DatasheetDate,
            VerificationStatus = source.ExplosiveSnapshot.VerificationStatus,
            Notes = source.ExplosiveSnapshot.Notes,
            IsUserDefined = source.ExplosiveSnapshot.IsUserDefined
        };
        copy.ZoneChargingPlan = [.. source.ZoneChargingPlan.Select(z => new ZoneCharging
        {
            Zone = z.Zone,
            Product = z.Product == null ? null : CopyProduct(z.Product),
            BottomProduct = z.BottomProduct == null ? null : CopyProduct(z.BottomProduct)
        })];
        return copy;
    }
}
