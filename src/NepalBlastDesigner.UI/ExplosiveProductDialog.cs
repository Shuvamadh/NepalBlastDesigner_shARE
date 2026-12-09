using System.Globalization;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.UI;

public sealed class ExplosiveProductDialog : Form
{
    private readonly Dictionary<string, Control> _fields = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ExplosiveProduct> _library;

    public ExplosiveProduct Result { get; private set; }

    public ExplosiveProductDialog(ExplosiveProduct product, IEnumerable<ExplosiveProduct> library)
    {
        Result = Copy(product);
        _library = library.Select(Copy).ToList();
        base.Text = "Explosive Details";
        Width = 820;
        Height = 690;
        MinimumSize = new Size(740, 600);
        StartPosition = FormStartPosition.CenterParent;

        TabControl tabs = new() { Dock = DockStyle.Fill };
        tabs.TabPages.Add(BuildLibraryTab());
        tabs.TabPages.Add(BuildProductTab());
        tabs.TabPages.Add(BuildCartridgeTab());
        tabs.TabPages.Add(BuildSuitabilityTab());
        tabs.TabPages.Add(BuildDerivedTab());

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
        EngineeringDialogStyle.Apply(this, "Round explosive",
            "Select the main explosive product for the round. The engine varies charge quantity and stemming by hole zone; a different product per zone can be set in Charging Adjustments, Products by Zone.", ok);
    }

    private TabPage BuildLibraryTab()
    {
        TableLayoutPanel table = Table();
        ComboBox combo = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        combo.DataSource = _library;
        combo.Format += (_, e) =>
        {
            if (e.ListItem is ExplosiveProduct product) e.Value = ProductStatus.WithStatus(product); // DAT-9
        };
        Button load = new() { Text = "Load Selected Datasheet Template", Dock = DockStyle.Top, Height = 30 };
        load.Click += (_, _) =>
        {
            if (combo.SelectedItem is not ExplosiveProduct selected) return;
            Result = Copy(selected);
            WriteToFields(Result);
        };
        Add(table, "Library product", combo);
        Add(table, "", load);
        Add(table, "Library note", InfoBox("Templates may be supplier/product placeholders unless marked datasheet verified. The selected product is used for every charged hole in this round; only the quantity changes by zone.", multiline: true));
        return Page("Library", table);
    }

    private TabPage BuildProductTab()
    {
        TableLayoutPanel table = Table();
        Add(table, "Manufacturer", TextField("Manufacturer", Result.Manufacturer));
        Add(table, "Product name", TextField("ProductName", Result.ProductName));
        Add(table, "Explosive type", EnumField("ExplosiveType", Result.ExplosiveType));
        Add(table, "Verification status", EnumField("VerificationStatus", Result.VerificationStatus));
        Add(table, "Datasheet reference", TextField("DatasheetReference", Result.DatasheetReference));
        Add(table, "Datasheet date", TextField("DatasheetDate", Result.DatasheetDate));
        return Page("Product", table);
    }

    private TabPage BuildCartridgeTab()
    {
        TableLayoutPanel table = Table();
        Add(table, "Density, kg/m3", NumberField("Density", Result.Density));
        Add(table, "Cartridge diameter, mm", NumberField("CartridgeDiameter", Result.CartridgeDiameter));
        Add(table, "Cartridge length, mm", NumberField("CartridgeLength", Result.CartridgeLength));
        Add(table, "Cartridge mass, kg", NumberField("CartridgeMass", Result.CartridgeMass));
        Add(table, "VOD, m/s", NumberField("VOD", Result.VOD));
        Add(table, "Specific energy, MJ/kg", NumberField("SpecificEnergy", Result.SpecificEnergy));
        Add(table, "RWS, %", NumberField("RWS", Result.RWS));
        Add(table, "RBS, %", NumberField("RBS", Result.RBS));
        Add(table, "Gas volume, L/kg", NumberField("GasVolume", Result.GasVolume));
        return Page("Energy / Cartridge", table);
    }

    private TabPage BuildSuitabilityTab()
    {
        TableLayoutPanel table = Table();
        Add(table, "Water resistance", EnumField("WaterResistance", Result.WaterResistance));
        Add(table, "Wet-hole suitable", BoolField("WetHoleSuitable", Result.WetHoleSuitable));
        Add(table, "Underground suitable", BoolField("UndergroundSuitable", Result.UndergroundSuitable));
        Add(table, "Fumes class", TextField("FumesClass", Result.FumesClass));
        Add(table, "Notes", TextField("Notes", Result.Notes, multiline: true));
        return Page("Suitability", table);
    }

    private TabPage BuildDerivedTab()
    {
        TextBox box = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
        ExplosiveProduct p = Read();
        double diameterM = p.CartridgeDiameter / 1000.0;
        double kgPerM = p.Density * Math.PI * diameterM * diameterM / 4.0;
        double energyPerM = kgPerM * p.SpecificEnergy;
        box.Text =
            $"Linear charge concentration: {kgPerM:F3} kg/m{Environment.NewLine}" +
            $"Energy concentration: {energyPerM:F3} MJ/m{Environment.NewLine}" +
            $"Cartridge mass estimate: {(p.CartridgeMass > 0 ? p.CartridgeMass : kgPerM * p.CartridgeLength / 1000.0):F3} kg{Environment.NewLine}" +
            $"Verification: {p.VerificationStatus}{Environment.NewLine}{Environment.NewLine}" +
            "Use supplier datasheets for final values. This dialog stores the design snapshot used for calculations and reports.";
        return Page("Derived", box);
    }

    private ExplosiveProduct Read()
    {
        ExplosiveProduct p = Copy(Result);
        p.Manufacturer = TextValue("Manufacturer", p.Manufacturer);
        p.ProductName = TextValue("ProductName", p.ProductName);
        p.ExplosiveType = EnumValue("ExplosiveType", p.ExplosiveType);
        p.VerificationStatus = EnumValue("VerificationStatus", p.VerificationStatus);
        p.DatasheetReference = TextValue("DatasheetReference", p.DatasheetReference);
        p.DatasheetDate = TextValue("DatasheetDate", p.DatasheetDate);
        p.Density = Num("Density", p.Density);
        p.CartridgeDiameter = Num("CartridgeDiameter", p.CartridgeDiameter);
        p.CartridgeLength = Num("CartridgeLength", p.CartridgeLength);
        p.CartridgeMass = Num("CartridgeMass", p.CartridgeMass);
        p.VOD = Num("VOD", p.VOD);
        p.SpecificEnergy = Num("SpecificEnergy", p.SpecificEnergy);
        p.RWS = Num("RWS", p.RWS);
        p.RBS = Num("RBS", p.RBS);
        p.GasVolume = Num("GasVolume", p.GasVolume);
        p.WaterResistance = EnumValue("WaterResistance", p.WaterResistance);
        p.WetHoleSuitable = Bool("WetHoleSuitable", p.WetHoleSuitable);
        p.UndergroundSuitable = Bool("UndergroundSuitable", p.UndergroundSuitable);
        p.FumesClass = TextValue("FumesClass", p.FumesClass);
        p.Notes = TextValue("Notes", p.Notes);
        p.IsUserDefined = p.VerificationStatus is VerificationStatus.UserDefined or VerificationStatus.TemplateUnverified;
        return p;
    }

    private void AcceptInput()
    {
        ExplosiveProduct candidate = Read();
        List<string> errors = [];
        if (string.IsNullOrWhiteSpace(candidate.Manufacturer)) errors.Add("Manufacturer or supplier is required.");
        if (string.IsNullOrWhiteSpace(candidate.ProductName)) errors.Add("Product name is required.");
        if (candidate.Density is < 500 or > 2000) errors.Add("Density must be between 500 and 2,000 kg/m3.");
        if (candidate.CartridgeDiameter is < 10 or > 150) errors.Add("Cartridge diameter must be between 10 and 150 mm.");
        bool bulkProduct = candidate.ExplosiveType is ExplosiveType.ANFO or ExplosiveType.BulkEmulsion;
        if (!bulkProduct && candidate.CartridgeLength <= 0) errors.Add("Cartridge length must be greater than zero for a packaged product.");
        if (candidate.VOD <= 0) errors.Add("Velocity of detonation must be greater than zero.");
        if (candidate.RWS <= 0) errors.Add("Relative weight strength must be greater than zero.");
        if (!EngineeringDialogStyle.ShowValidation(this, "Explosive Details", errors)) return;

        Result = candidate;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void WriteToFields(ExplosiveProduct p)
    {
        SetText("Manufacturer", p.Manufacturer);
        SetText("ProductName", p.ProductName);
        SetEnum("ExplosiveType", p.ExplosiveType);
        SetEnum("VerificationStatus", p.VerificationStatus);
        SetText("DatasheetReference", p.DatasheetReference);
        SetText("DatasheetDate", p.DatasheetDate);
        SetText("Density", p.Density);
        SetText("CartridgeDiameter", p.CartridgeDiameter);
        SetText("CartridgeLength", p.CartridgeLength);
        SetText("CartridgeMass", p.CartridgeMass);
        SetText("VOD", p.VOD);
        SetText("SpecificEnergy", p.SpecificEnergy);
        SetText("RWS", p.RWS);
        SetText("RBS", p.RBS);
        SetText("GasVolume", p.GasVolume);
        SetEnum("WaterResistance", p.WaterResistance);
        SetBool("WetHoleSuitable", p.WetHoleSuitable);
        SetBool("UndergroundSuitable", p.UndergroundSuitable);
        SetText("FumesClass", p.FumesClass);
        SetText("Notes", p.Notes);
    }

    private static TabPage Page(string title, Control content) => EngineeringDialogStyle.CreateInputPage(title, content);

    private static TableLayoutPanel Table() => EngineeringDialogStyle.CreateInputTable();

    private void Add(TableLayoutPanel table, string label, Control control)
    {
        int height = control is TextBox { Multiline: true } ? 96 :
            control.MinimumSize.Height > 40 ? control.MinimumSize.Height + 10 : 38;
        EngineeringDialogStyle.AddInputRow(table, label, control, height, guideKey: GuideKey(control));
    }

    // UI-33: product fields are listed in the input guide under the Explosive. prefix.
    private string? GuideKey(Control control)
    {
        string? key = _fields.FirstOrDefault(kv => ReferenceEquals(kv.Value, control)).Key;
        return key is null ? null : DesignInputGuide.ExplosivePrefix + key;
    }

    private TextBox TextField(string key, string value, bool multiline = false)
    {
        TextBox box = new() { Dock = DockStyle.Fill, Text = value, Multiline = multiline, ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None };
        _fields[key] = box;
        return box;
    }

    private TextBox NumberField(string key, double value) => TextField(key, value.ToString("0.###", CultureInfo.InvariantCulture));
    private static Label InfoBox(string text, bool multiline = false) => EngineeringDialogStyle.CreateInfoBand(text, multiline);

    private CheckBox BoolField(string key, bool value)
    {
        CheckBox box = new() { Checked = value, Dock = DockStyle.Left };
        _fields[key] = box;
        return box;
    }

    private ComboBox EnumField<T>(string key, T value) where T : struct, Enum
    {
        ComboBox combo = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        combo.Items.AddRange(Enum.GetNames<T>());
        combo.SelectedItem = value.ToString();
        _fields[key] = combo;
        return combo;
    }

    private string TextValue(string key, string fallback) => _fields.TryGetValue(key, out Control? control) && control is TextBox box ? box.Text.Trim() : fallback;
    private double Num(string key, double fallback) => double.TryParse(TextValue(key, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : fallback;
    private bool Bool(string key, bool fallback) => _fields.TryGetValue(key, out Control? control) && control is CheckBox box ? box.Checked : fallback;
    private T EnumValue<T>(string key, T fallback) where T : struct, Enum => _fields.TryGetValue(key, out Control? control) && control is ComboBox combo && combo.SelectedItem is string text && Enum.TryParse(text, out T value) ? value : fallback;

    private void SetText(string key, object value)
    {
        if (_fields.TryGetValue(key, out Control? control) && control is TextBox box) box.Text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
    }

    private void SetEnum<T>(string key, T value) where T : struct, Enum
    {
        if (_fields.TryGetValue(key, out Control? control) && control is ComboBox combo) combo.SelectedItem = value.ToString();
    }

    private void SetBool(string key, bool value)
    {
        if (_fields.TryGetValue(key, out Control? control) && control is CheckBox box) box.Checked = value;
    }

    // DAT-9: a full copy, so fields the dialog does not edit (datasheet revision, supplier, who entered it ...) are kept.
    private static ExplosiveProduct Copy(ExplosiveProduct source) => ProjectJson.DeepClone(source);
}
