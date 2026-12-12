using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

namespace NepalBlastDesigner.UI;

public sealed class DetonatorDelayDialog : Form
{
    private readonly Dictionary<string, Control> _fields = new(StringComparer.OrdinalIgnoreCase);
    private readonly TextBox _preview = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };

    public DesignInput Result { get; private set; }

    public DetonatorDelayDialog(DesignInput input)
    {
        Result = Copy(input);
        Text = "Initiation and Vibration";
        Width = 760;
        Height = 680;
        MinimumSize = new Size(680, 520);
        StartPosition = FormStartPosition.CenterParent;

        TabControl tabs = new() { Dock = DockStyle.Fill };
        TabPage system = BuildSystemTab(), series = BuildSeriesTab(), vibration = BuildValidationTab();
        tabs.TabPages.AddRange([system, series, vibration, BuildDamageTab(), BuildPreviewTab()]);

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
        EngineeringDialogStyle.Apply(this, "Initiation and vibration",
            "Define the detonator family, the delay series and - if you want - the delay numbers you already have on site. The engine assigns cut, production, contour and lifter intervals in sequence and checks charge per delay.", ok);
        UpdatePreview();

        // Mockup: ticks and one-line summaries in the page list.
        void Summaries()
        {
            DesignInput p;
            try { p = Read(); } catch (Exception) { return; }
            EngineeringDialogStyle.SetPageStatus(system, PageStatus.Ok, $"{p.MaxChargePerDelay:0.#} kg/delay");
            bool stock = !string.IsNullOrWhiteSpace(p.SiteStockMsNumbers) || !string.IsNullOrWhiteSpace(p.SiteStockLpNumbers);
            EngineeringDialogStyle.SetPageStatus(series, PageStatus.Ok, stock ? "site stock" : "full series");
            EngineeringDialogStyle.SetPageStatus(vibration, p.PpvLimit > 0 ? PageStatus.Ok : PageStatus.Todo, p.PpvLimit > 0 ? $"limit {p.PpvLimit:0.#} mm/s" : "set a limit");
        }
        Summaries();
        tabs.SelectedIndexChanged += (_, _) => Summaries();
    }

    private TabPage BuildSystemTab()
    {
        TableLayoutPanel table = Table();
        Add(table, "Detonator system", EnumField("DetonatorSystem", Result.DetonatorSystem));
        Add(table, "Maximum charge per delay, kg", NumberField("MaxChargePerDelay", Result.MaxChargePerDelay));
        Add(table, "Cut delay interval, ms", CutIntervalField("CutIntervalMs", Result.CutIntervalMs));
        Add(table, "Verification note", InfoBox("Manufacturer delay series must be verified from supplier datasheets before final use. Choose the series and your site stock on the Delay series and stock page.", multiline: true));
        return Page("System", table);
    }

    private TabPage BuildSeriesTab()
    {
        TableLayoutPanel table = Table();
        Add(table, "Short-delay (MS) series for the cut", SeriesField("MsDetonatorSeriesId", DetonatorSeriesCatalog.ShortDelaySeries(Result), Result.MsDetonatorSeriesId));
        Add(table, "Long-period (LP) series for the rest", SeriesField("LpDetonatorSeriesId", DetonatorSeriesCatalog.LongPeriodSeries(Result), Result.LpDetonatorSeriesId));
        Add(table, "Custom MS series, number=ms (only if Custom is chosen)", MultilineField("CustomMsSeriesDefinition", Result.CustomMsSeriesDefinition, "1=25, 2=50, 3=75"));
        Add(table, "Custom LP series, number=ms (only if Custom is chosen)", MultilineField("CustomLpSeriesDefinition", Result.CustomLpSeriesDefinition, "1=100, 2=200, 3=300"));
        CheckBox useStock = new() { Text = "Design with the delay numbers I have on site", Checked = Result.UseSiteDelayStock, Dock = DockStyle.Fill, AutoSize = false };
        _fields["UseSiteDelayStock"] = useStock;
        Add(table, "Site delay stock", useStock);
        Add(table, "MS numbers on site, e.g. 1-10, 12", TextField("SiteStockMsNumbers", Result.SiteStockMsNumbers));
        Add(table, "LP numbers on site, e.g. 1-12", TextField("SiteStockLpNumbers", Result.SiteStockLpNumbers));
        Add(table, "How it works", InfoBox(
            "Leave the site stock unticked to let the program choose the best numbers from the series. " +
            "Tick it to use only the numbers you have: the firing order stays the same, each interval gets the earliest stocked number " +
            "that keeps the DoED gaps (cut 75 ms aim, 60 ms minimum; 100 ms after the cut). If numbers run short, groups of the same zone " +
            "are combined first (W126), then groups share a number (W124, error). An empty number box means every number of the series. " +
            "Series times must match your supplier's box label or datasheet.", multiline: true));
        return Page("Delay series and stock", table);
    }

    private TabPage BuildValidationTab()
    {
        TableLayoutPanel table = Table();
        Add(table, "PPV distance, m", NumberField("VibrationDistance", Result.VibrationDistance));
        Add(table, "Site PPV constant K", NumberField("PpvSiteConstantK", Result.PpvSiteConstantK));
        Add(table, "PPV attenuation alpha", NumberField("PpvAttenuationAlpha", Result.PpvAttenuationAlpha));
        Add(table, "PPV limit, mm/s", NumberField("PpvLimit", Result.PpvLimit));
        return Page("Vibration", table);
    }

    // UI-33: these predictions inputs were read by the engine but had no field anywhere, so the
    // engineer could neither see nor change them. Defaults are unchanged.
    private TabPage BuildDamageTab()
    {
        TableLayoutPanel table = Table();
        Add(table, "Critical damage PPV", NumberField("DamageCriticalPpvMms", Result.DamageCriticalPpvMms));
        Add(table, "Damage model constant k", NumberField("DamagePpvConstantK", Result.DamagePpvConstantK));
        Add(table, "Damage model charge exponent a", NumberField("DamagePpvExponentA", Result.DamagePpvExponentA));
        Add(table, "Damage model distance exponent b", NumberField("DamagePpvExponentB", Result.DamagePpvExponentB));
        Add(table, "Mucking oversize limit", NumberField("MuckingOversizeLimitM", Result.MuckingOversizeLimitM));
        Add(table, "Note", InfoBox("These values drive the predicted damage zone (Holmberg-Persson) and the fragmentation/oversize prediction. They do not change the hole layout or charges. Set Critical damage PPV to 0 to derive it from the rock tensile strength, P-wave velocity and Young's modulus entered in Rock Properties.", multiline: true));
        return Page("Damage and fragmentation", table);
    }

    private TabPage BuildPreviewTab()
    {
        Button refresh = new() { Dock = DockStyle.Top, Height = 30, Text = "Refresh Preview" };
        refresh.Click += (_, _) => UpdatePreview();
        Panel panel = new() { Dock = DockStyle.Fill };
        panel.Controls.Add(_preview);
        panel.Controls.Add(refresh);
        return Page("Delay preview", panel);
    }

    private void UpdatePreview()
    {
        DesignInput input = Read();
        DetonatorSeriesDefinition ms = DetonatorSeriesCatalog.ResolveShortDelay(input);
        DetonatorSeriesDefinition lp = DetonatorSeriesCatalog.ResolveLongPeriod(input);
        List<string> lines =
        [
            $"System: {input.DetonatorSystem}",
            $"Max charge per delay limit: {input.MaxChargePerDelay:F2} kg",
            "",
            DetonatorSeriesCatalog.IsDefaultPlan(input)
                ? "Firing plan: best delays chosen by the program (generic MS25 / LP250 series)."
                : input.UseSiteDelayStock
                    ? "Firing plan: only the delay numbers you have on site."
                    : "Firing plan: best delays chosen by the program from the selected series.",
            "",
            .. SeriesLines(ms, input.UseSiteDelayStock ? input.SiteStockMsNumbers : ""),
            "",
            .. SeriesLines(lp, input.UseSiteDelayStock ? input.SiteStockLpNumbers : ""),
            "",
            "Validation:",
            input.DetonatorSystem == DetonatorSystem.Electric && input.Groundwater is GroundwaterCondition.Dripping or GroundwaterCondition.Flowing
                ? "Warning: electric detonators require special review in wet/flowing conditions."
                : "No system-condition warning from the current inputs."
        ];
        _preview.Text = string.Join(Environment.NewLine, lines);
    }

    private static IEnumerable<string> SeriesLines(DetonatorSeriesDefinition series, string stockText)
    {
        yield return $"{series.DisplayName}";
        yield return $"  Source: {series.Source}";
        SortedSet<int> stock = DetonatorSeriesCatalog.ParseNumberSet(stockText, out _);
        IEnumerable<DetonatorDelayStep> steps = series.Steps.Take(series.IsGeneric ? 12 : 60);
        string prefix = series.Kind == DetonatorSeriesKind.ShortDelay ? "MS" : "LP";
        string row = string.Join("  ", steps.Select(s =>
            $"{prefix}-{s.Number}={s.NominalMs:0}{(stock.Count > 0 && !stock.Contains(s.Number) ? "(not on site)" : "")}"));
        yield return row.Length > 0 ? "  " + row + (series.IsGeneric ? "  ..." : "") : "  (no numbers entered)";
    }

    private DesignInput Read()
    {
        DesignInput input = Copy(Result);
        input.DetonatorSystem = EnumValue("DetonatorSystem", input.DetonatorSystem);
        input.MsDetonatorSeriesId = SeriesValue("MsDetonatorSeriesId", input.MsDetonatorSeriesId);
        input.LpDetonatorSeriesId = SeriesValue("LpDetonatorSeriesId", input.LpDetonatorSeriesId);
        input.CustomMsSeriesDefinition = TextValue("CustomMsSeriesDefinition", input.CustomMsSeriesDefinition);
        input.CustomLpSeriesDefinition = TextValue("CustomLpSeriesDefinition", input.CustomLpSeriesDefinition);
        input.UseSiteDelayStock = _fields.TryGetValue("UseSiteDelayStock", out Control? stockBox) && stockBox is CheckBox box ? box.Checked : input.UseSiteDelayStock;
        input.SiteStockMsNumbers = TextValue("SiteStockMsNumbers", input.SiteStockMsNumbers);
        input.SiteStockLpNumbers = TextValue("SiteStockLpNumbers", input.SiteStockLpNumbers);
        input.MaxChargePerDelay = Num("MaxChargePerDelay", input.MaxChargePerDelay);
        input.CutIntervalMs = CutIntervalValue("CutIntervalMs", input.CutIntervalMs);
        input.VibrationDistance = Num("VibrationDistance", input.VibrationDistance);
        input.PpvSiteConstantK = Num("PpvSiteConstantK", input.PpvSiteConstantK);
        input.PpvAttenuationAlpha = Num("PpvAttenuationAlpha", input.PpvAttenuationAlpha);
        input.PpvLimit = Num("PpvLimit", input.PpvLimit);
        input.DamageCriticalPpvMms = Num("DamageCriticalPpvMms", input.DamageCriticalPpvMms);
        input.DamagePpvConstantK = Num("DamagePpvConstantK", input.DamagePpvConstantK);
        input.DamagePpvExponentA = Num("DamagePpvExponentA", input.DamagePpvExponentA);
        input.DamagePpvExponentB = Num("DamagePpvExponentB", input.DamagePpvExponentB);
        input.MuckingOversizeLimitM = Num("MuckingOversizeLimitM", input.MuckingOversizeLimitM);
        return input;
    }

    private void AcceptInput()
    {
        DesignInput candidate = Read();
        List<string> errors = [];
        if (candidate.MaxChargePerDelay <= 0) errors.Add("Maximum charge per delay must be greater than zero.");
        if (candidate.VibrationDistance <= 0) errors.Add("Receiver distance must be greater than zero.");
        if (candidate.PpvSiteConstantK <= 0) errors.Add("Site PPV constant K must be greater than zero.");
        if (candidate.PpvAttenuationAlpha is < 0.5 or > 3.0) errors.Add("PPV attenuation alpha must be between 0.5 and 3.0.");
        if (candidate.PpvLimit <= 0) errors.Add("PPV limit must be greater than zero.");
        if (candidate.DamageCriticalPpvMms < 0) errors.Add("Critical damage PPV cannot be negative (0 = derive from rock properties).");
        if (candidate.DamagePpvConstantK <= 0) errors.Add("Damage model constant k must be greater than zero.");
        if (candidate.DamagePpvExponentA is <= 0 or > 2) errors.Add("Damage model charge exponent a must be above 0 and at most 2.");
        if (candidate.DamagePpvExponentB is <= 0 or > 3) errors.Add("Damage model distance exponent b must be above 0 and at most 3.");
        if (candidate.MuckingOversizeLimitM <= 0) errors.Add("Mucking oversize limit must be greater than zero.");
        ValidateSeries(candidate, errors);
        if (!EngineeringDialogStyle.ShowValidation(this, "Initiation and Vibration", errors)) return;

        Result = candidate;
        DialogResult = DialogResult.OK;
        Close();
    }

    private static void ValidateSeries(DesignInput candidate, List<string> errors)
    {
        if (candidate.MsDetonatorSeriesId == DetonatorSeriesCatalog.CustomMsId)
        {
            List<DetonatorDelayStep> steps = DetonatorSeriesCatalog.ParseSeriesDefinition(candidate.CustomMsSeriesDefinition, out List<string> problems);
            errors.AddRange(problems.Select(p => "Custom MS series: " + p));
            if (steps.Count == 0) errors.Add("Custom MS series: enter at least one number=ms pair from your supplier datasheet.");
        }
        if (candidate.LpDetonatorSeriesId == DetonatorSeriesCatalog.CustomLpId)
        {
            List<DetonatorDelayStep> steps = DetonatorSeriesCatalog.ParseSeriesDefinition(candidate.CustomLpSeriesDefinition, out List<string> problems);
            errors.AddRange(problems.Select(p => "Custom LP series: " + p));
            if (steps.Count == 0) errors.Add("Custom LP series: enter at least one number=ms pair from your supplier datasheet.");
        }
        if (candidate.UseSiteDelayStock)
        {
            DetonatorSeriesCatalog.ParseNumberSet(candidate.SiteStockMsNumbers, out List<string> msProblems);
            DetonatorSeriesCatalog.ParseNumberSet(candidate.SiteStockLpNumbers, out List<string> lpProblems);
            errors.AddRange(msProblems.Select(p => "MS numbers on site: " + p));
            errors.AddRange(lpProblems.Select(p => "LP numbers on site: " + p));
        }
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

    private TextBox TextField(string key, string value)
    {
        TextBox box = new() { Dock = DockStyle.Fill, Text = value };
        _fields[key] = box;
        return box;
    }

    private TextBox MultilineField(string key, string value, string placeholder)
    {
        TextBox box = new() { Dock = DockStyle.Fill, Text = value, Multiline = true, ScrollBars = ScrollBars.Vertical, PlaceholderText = placeholder, MinimumSize = new Size(0, 56) };
        _fields[key] = box;
        return box;
    }

    private ComboBox SeriesField(string key, IReadOnlyList<DetonatorSeriesDefinition> series, string selectedId)
    {
        ComboBox combo = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        combo.Items.AddRange(series.Cast<object>().ToArray());
        combo.SelectedItem = series.FirstOrDefault(s => s.Id.Equals(selectedId, StringComparison.OrdinalIgnoreCase)) ?? series[0];
        _fields[key] = combo;
        return combo;
    }

    private string SeriesValue(string key, string fallback) =>
        _fields.TryGetValue(key, out Control? control) && control is ComboBox combo && combo.SelectedItem is DetonatorSeriesDefinition series ? series.Id : fallback;

    private string TextValue(string key, string fallback) =>
        _fields.TryGetValue(key, out Control? control) && control is TextBox box ? box.Text.Trim() : fallback;

    private static Label InfoBox(string text, bool multiline = false) => EngineeringDialogStyle.CreateInfoBand(text, multiline);

    private ComboBox EnumField<T>(string key, T value) where T : struct, Enum
    {
        ComboBox combo = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        combo.Items.AddRange(Enum.GetNames<T>());
        combo.SelectedItem = value.ToString();
        // UI-69: enum names shown as words ("NonElectric" -> "Non electric"); the item stays the enum name.
        combo.Format += (_, e) => { if (e.ListItem is string name) e.Value = ModelTreePanel.Words(name); };
        _fields[key] = combo;
        return combo;
    }

    // ENG-17b: "Default" = 0 (method default); otherwise 50, 75 or 100 ms.
    private ComboBox CutIntervalField(string key, int value)
    {
        ComboBox combo = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        combo.Items.AddRange(["Default", "50", "75", "100"]);
        combo.SelectedItem = value is 50 or 75 or 100 ? value.ToString(CultureInfo.InvariantCulture) : "Default";
        _fields[key] = combo;
        return combo;
    }

    private int CutIntervalValue(string key, int fallback) =>
        _fields.TryGetValue(key, out Control? control) && control is ComboBox combo && combo.SelectedItem is string text
            ? (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int ms) ? ms : 0)
            : fallback;

    private double Num(string key, double fallback) =>
        _fields.TryGetValue(key, out Control? control) && control is TextBox box && double.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : fallback;

    private T EnumValue<T>(string key, T fallback) where T : struct, Enum =>
        _fields.TryGetValue(key, out Control? control) && control is ComboBox combo && combo.SelectedItem is string text && Enum.TryParse(text, out T value) ? value : fallback;

    private static DesignInput Copy(DesignInput source) => new()
    {
        DetonatorSystem = source.DetonatorSystem,
        DelayInterval = source.DelayInterval,
        MaxChargePerDelay = source.MaxChargePerDelay,
        CutIntervalMs = source.CutIntervalMs,
        VibrationDistance = source.VibrationDistance,
        PpvSiteConstantK = source.PpvSiteConstantK,
        PpvAttenuationAlpha = source.PpvAttenuationAlpha,
        PpvLimit = source.PpvLimit,
        DamageCriticalPpvMms = source.DamageCriticalPpvMms,
        DamagePpvConstantK = source.DamagePpvConstantK,
        DamagePpvExponentA = source.DamagePpvExponentA,
        DamagePpvExponentB = source.DamagePpvExponentB,
        DamageChargeSegmentLengthM = source.DamageChargeSegmentLengthM,
        MuckingOversizeLimitM = source.MuckingOversizeLimitM,
        Groundwater = source.Groundwater,
        MsDetonatorSeriesId = source.MsDetonatorSeriesId,
        LpDetonatorSeriesId = source.LpDetonatorSeriesId,
        CustomMsSeriesDefinition = source.CustomMsSeriesDefinition,
        CustomLpSeriesDefinition = source.CustomLpSeriesDefinition,
        UseSiteDelayStock = source.UseSiteDelayStock,
        SiteStockMsNumbers = source.SiteStockMsNumbers,
        SiteStockLpNumbers = source.SiteStockLpNumbers
    };
}
