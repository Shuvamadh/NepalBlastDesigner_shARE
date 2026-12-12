using System.Globalization;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.UI;

public sealed class ExplosiveProductDialog : Form
{
    private readonly Dictionary<string, Control> _fields = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ExplosiveProduct> _library;

    public ExplosiveProduct Result { get; private set; }

    private readonly ExplosiveProduct _initial;
    private bool _userPicked;

    public ExplosiveProductDialog(ExplosiveProduct product, IEnumerable<ExplosiveProduct> library)
    {
        Result = Copy(product);
        _initial = Copy(product);
        _library = library.Select(Copy).ToList();
        base.Text = "Explosive Details";
        Width = 820;
        Height = 690;
        MinimumSize = new Size(740, 600);
        StartPosition = FormStartPosition.CenterParent;

        TabControl tabs = new() { Dock = DockStyle.Fill };
        TabPage libraryPage = BuildLibraryTab(), productPage = BuildProductTab(), cartridge = BuildCartridgeTab();
        TabPage suitability = BuildSuitabilityTab(), derived = BuildDerivedTab();
        tabs.TabPages.AddRange([libraryPage, productPage, cartridge, suitability, derived]);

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
        EngineeringDialogStyle.Apply(this, "Round explosive",
            "Select the main explosive product for the round. The engine varies charge quantity and stemming by hole zone; a different product per zone can be set in Charging Adjustments, Products by Zone.", ok);
        // Mockup: ticks and one-line summaries in the page list; a template product is flagged until a datasheet backs it.
        void Summaries()
        {
            ExplosiveProduct p;
            try { p = Read(); } catch (Exception) { return; }
            bool verified = p.VerificationStatus is VerificationStatus.DatasheetVerified or VerificationStatus.SupplierConfirmed;
            EngineeringDialogStyle.SetPageStatus(libraryPage, verified ? PageStatus.Ok : PageStatus.Warning, verified ? "verified" : "not verified");
            EngineeringDialogStyle.SetPageStatus(productPage, string.IsNullOrWhiteSpace(p.ProductName) ? PageStatus.Todo : PageStatus.Ok,
                string.IsNullOrWhiteSpace(p.ProductName) ? "name needed" : $"{p.Density:0} kg/m³");
            EngineeringDialogStyle.SetPageStatus(cartridge, PageStatus.Ok, $"Ø {p.CartridgeDiameter:0.#} mm");
            EngineeringDialogStyle.SetPageStatus(suitability, p.UndergroundSuitable ? PageStatus.Ok : PageStatus.Warning,
                p.UndergroundSuitable ? $"water {p.WaterResistance.ToString().ToLowerInvariant()}" : "not underground");
            (double kgPerM, _) = Derive(p);
            EngineeringDialogStyle.SetPageStatus(derived, PageStatus.Ok, $"{kgPerM:0.00} kg/m");
            // UI-68: the Checks pane says what the page list flags (mockup "Explosive Library").
            List<DialogCheck> checks = [];
            if (!verified)
                checks.Add(new(DialogCheckLevel.Warning, null, $"{p.ProductName} is {ProductStatus.Label(p.VerificationStatus).ToLowerInvariant()}: attach the supplier datasheet before field use."));
            if (_holeDiameterMm > 0 && p.CartridgeDiameter > 0)
            {
                checks.Add(p.CartridgeDiameter < _holeDiameterMm
                    ? new(DialogCheckLevel.Ok, null, $"Cartridge Ø {p.CartridgeDiameter:0.#} mm fits hole Ø {_holeDiameterMm:0.#} mm (coupling d/D {p.CartridgeDiameter / _holeDiameterMm:0.00}).")
                    : new(DialogCheckLevel.Error, null, $"Cartridge Ø {p.CartridgeDiameter:0.#} mm does not fit hole Ø {_holeDiameterMm:0.#} mm."));
            }
            if (!p.UndergroundSuitable)
                checks.Add(new(DialogCheckLevel.Warning, null, $"{p.ProductName} is not marked suitable for underground use."));
            EngineeringDialogStyle.SetChecks(this, checks);
        }
        Summaries();
        tabs.SelectedIndexChanged += (_, _) => Summaries();
        _refreshSummaries = Summaries; // HoleDiameterMm is set after the constructor (object initializer)
    }

    // UI-61: the library page is a grid of products with a filter, the derived values of the highlighted product for
    // the hole diameter of the round, and a notice when the product is not a verified datasheet product.
    private readonly DataGridView _libraryGrid = new() { AllowUserToResizeRows = false };
    private readonly DataGridView _derivedGrid = new() { AllowUserToResizeRows = false };
    private readonly TextBox _filter = new() { Dock = DockStyle.Fill, PlaceholderText = "Filter products: name, maker, type" };
    private readonly CheckBox _undergroundOnly = new() { AutoSize = true, Text = "Underground only", Anchor = AnchorStyles.Left };
    private readonly CheckBox _wetOnly = new() { AutoSize = true, Text = "Wet-hole suitable", Anchor = AnchorStyles.Left };
    private readonly Label _derivedTitle = new() { Dock = DockStyle.Top, AutoSize = false, Height = 34, AutoEllipsis = true, Font = new Font("Segoe UI", 8.25f, FontStyle.Bold), ForeColor = UiPalette.MutedText, Padding = new Padding(0, 0, 0, 3), UseMnemonic = false };
    private readonly ToolTip _tip = new();
    private readonly Label _notice = new() { Dock = DockStyle.Fill, Padding = new Padding(8, 6, 8, 6), BackColor = Color.FromArgb(255, 246, 227), ForeColor = Color.FromArgb(90, 61, 0), UseMnemonic = false, Visible = false };
    private readonly Label _libraryNote = new() { Dock = DockStyle.Fill, ForeColor = UiPalette.MutedText, UseMnemonic = false,
        Text = "The selected product is used for every charged hole in this round; only the quantity changes by zone. Templates may be supplier or product placeholders unless marked datasheet verified." };
    private double _holeDiameterMm;
    private Action? _refreshSummaries;

    /// <summary>
    /// Hole diameter of the round, mm, for the "Derived" grid of the Library page. 0 = not given: the coupling ratio is left out.
    /// Call site (MainForm.OpenExplosiveProductDialog): <c>using ExplosiveProductDialog dialog = new(...) { HoleDiameterMm = _input.HoleDiameter };</c>
    /// </summary>
    public double HoleDiameterMm
    {
        get => _holeDiameterMm;
        set { _holeDiameterMm = value; RefreshDerived(); _refreshSummaries?.Invoke(); }
    }

    private ExplosiveProduct? SelectedLibraryProduct =>
        _libraryGrid.CurrentRow?.Tag as ExplosiveProduct ?? _libraryGrid.SelectedRows.Cast<DataGridViewRow>().FirstOrDefault()?.Tag as ExplosiveProduct;

    private TabPage BuildLibraryTab()
    {
        TableLayoutPanel root = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(10) };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        TableLayoutPanel bar = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 5, RowCount = 1 };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _filter.Margin = new Padding(0, 3, 10, 3);
        _undergroundOnly.Margin = new Padding(0, 3, 10, 3);
        _wetOnly.Margin = new Padding(0, 3, 10, 3);
        Button load = new() { Text = "Load Selected Datasheet Template", AutoSize = true, MinimumSize = new Size(200, 28), Margin = new Padding(0, 0, 0, 0) };
        Label filterLabel = new() { Text = "Filter products", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 3, 6, 3), ForeColor = UiPalette.MutedText };
        bar.Controls.Add(filterLabel, 0, 0);
        bar.Controls.Add(_filter, 1, 0);
        bar.Controls.Add(_undergroundOnly, 2, 0);
        bar.Controls.Add(_wetOnly, 3, 0);
        bar.Controls.Add(load, 4, 0);
        root.Controls.Add(bar, 0, 0);

        EngineeringGrid.Apply(_libraryGrid);
        AddLibraryColumn("Product", "Product", 44, false);
        AddLibraryColumn("Type", "Type", 15, false);
        AddLibraryColumn("Density", "\u03C1 [kg/m\u00B3]", 12, true); // mockup header; "Density" in its tooltip
        _libraryGrid.Columns["Density"]!.ToolTipText = "Density";
        AddLibraryColumn("Diameter", "\u00D8 [mm]", 7, true);
        AddLibraryColumn("VOD", "VOD [m/s]", 9, true);
        AddLibraryColumn("RWS", "RWS [%]", 7, true);
        AddLibraryColumn("Water", "Water", 10, false);
        AddLibraryColumn("Status", "Status", 14, false);
        _libraryGrid.ShowCellToolTips = true;
        _libraryGrid.ScrollBars = ScrollBars.Vertical; // fill columns always fit the width; long names end in "..." with a tooltip
        _libraryGrid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.Value is string text && _libraryGrid.Columns[e.ColumnIndex].Tag is false
                && string.IsNullOrEmpty(_libraryGrid.Rows[e.RowIndex].Cells[e.ColumnIndex].ToolTipText))
                _libraryGrid.Rows[e.RowIndex].Cells[e.ColumnIndex].ToolTipText = text;
        };
        // Short text columns show their whole entry ("CartridgeEmulsion", "Excellent", "Template"); product names take the rest (full text in the tooltip).
        foreach (string name in new[] { "Type", "Water", "Status" })
            _libraryGrid.Columns[name]!.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
        EngineeringDialogStyle.FitGridHeaders(_libraryGrid);
        foreach (DataGridViewColumn column in _libraryGrid.Columns)
            if (column.Tag is true)
            {
                column.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells; // numbers and their header, no more
                column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                column.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
            }
        root.Controls.Add(_libraryGrid, 0, 1);

        // Lower half: derived values of the highlighted product (left), notice (right).
        TableLayoutPanel lower = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 8, 0, 0) };
        lower.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        lower.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        Panel derivedHost = new() { Dock = DockStyle.Fill, Padding = new Padding(0, 0, 10, 0) };
        EngineeringGrid.Apply(_derivedGrid);
        _derivedGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Parameter", HeaderText = "Parameter", FillWeight = 58 });
        _derivedGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Value", HeaderText = "Value", FillWeight = 22 });
        _derivedGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Unit", HeaderText = "Unit", FillWeight = 20 });
        _derivedGrid.ShowCellToolTips = true;
        EngineeringDialogStyle.FitGridHeaders(_derivedGrid);
        _derivedGrid.Columns["Value"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _derivedGrid.Columns["Value"]!.DefaultCellStyle.ForeColor = UiPalette.MutedText; // read-only computed values in grey
        _derivedGrid.Columns["Value"]!.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
        _derivedGrid.Dock = DockStyle.Fill;
        derivedHost.Controls.Add(_derivedGrid);
        derivedHost.Controls.Add(_derivedTitle);
        lower.Controls.Add(derivedHost, 0, 0);
        lower.Controls.Add(_notice, 1, 0);
        root.Controls.Add(lower, 0, 2);
        root.Controls.Add(_libraryNote, 0, 3);
        _libraryNote.AutoSize = true;
        _libraryNote.MaximumSize = new Size(760, 0);

        FillLibraryGrid();
        // A DataGridView makes its first row current when it is first shown, which opened the dialog on "Nepal site
        // supply" instead of the round's product. Re-apply the round's product (or no selection) once it is visible.
        _libraryGrid.VisibleChanged += (_, _) =>
        {
            if (_libraryGrid.Visible && !_userPicked) _libraryGrid.BeginInvoke(FillLibraryGrid);
        };
        _filter.TextChanged += (_, _) => FillLibraryGrid();
        _undergroundOnly.CheckedChanged += (_, _) => FillLibraryGrid();
        _wetOnly.CheckedChanged += (_, _) => FillLibraryGrid();
        _libraryGrid.SelectionChanged += (_, _) => { if (_libraryGrid.Focused) _userPicked = true; RefreshDerived(); };
        void LoadSelected()
        {
            if (SelectedLibraryProduct is not { } selected) return;
            Result = Copy(selected);
            WriteToFields(Result);
        }
        load.Click += (_, _) => LoadSelected();
        _libraryGrid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) LoadSelected(); };
        RefreshDerived();
        return Page("Library", root);
    }

    private void AddLibraryColumn(string name, string header, float weight, bool numeric) =>
        _libraryGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = name, HeaderText = header, FillWeight = weight, Tag = numeric });

    private void FillLibraryGrid()
    {
        ExplosiveProduct? keep = _userPicked ? SelectedLibraryProduct : null;
        ExplosiveProduct? current = keep is null && !_userPicked ? MatchCurrent() : null;
        string text = _filter.Text.Trim();
        _libraryGrid.Rows.Clear();
        foreach (ExplosiveProduct p in _library)
        {
            if (_undergroundOnly.Checked && !p.UndergroundSuitable) continue;
            if (_wetOnly.Checked && !p.WetHoleSuitable) continue;
            if (text.Length > 0 &&
                !(p.ToString().Contains(text, StringComparison.OrdinalIgnoreCase) ||
                  p.ExplosiveType.ToString().Contains(text, StringComparison.OrdinalIgnoreCase) ||
                  p.CartridgeDiameter.ToString("0.###", CultureInfo.InvariantCulture).Contains(text, StringComparison.OrdinalIgnoreCase)))
                continue;
            int row = _libraryGrid.Rows.Add(p.ToString(), ModelTreePanel.Words(p.ExplosiveType.ToString()),
                p.Density.ToString("N0", CultureInfo.InvariantCulture), p.CartridgeDiameter.ToString("0.##", CultureInfo.InvariantCulture),
                p.VOD.ToString("N0", CultureInfo.InvariantCulture), p.RWS.ToString("0.#", CultureInfo.InvariantCulture),
                p.WaterResistance.ToString(), StatusWord(p.VerificationStatus));
            DataGridViewRow gridRow = _libraryGrid.Rows[row];
            gridRow.Cells["Status"].ToolTipText = ProductStatus.Label(p.VerificationStatus);
            gridRow.Cells["Product"].ToolTipText = p.ToString();
            gridRow.Tag = p;
            if (p.VerificationStatus == VerificationStatus.TemplateUnverified) gridRow.Cells["Status"].Style.ForeColor = UiPalette.Stale;
            else if (p.VerificationStatus == VerificationStatus.Retired) gridRow.Cells["Status"].Style.ForeColor = Color.FromArgb(179, 38, 30);
            if ((keep is not null && ReferenceEquals(keep, p)) || (current is not null && ReferenceEquals(current, p))) { gridRow.Selected = true; _libraryGrid.CurrentCell = gridRow.Cells[0]; }
        }
        if (keep is null && current is null && !_userPicked)
        {
            _libraryGrid.CurrentCell = null;
            _libraryGrid.ClearSelection();
        }
        RefreshDerived();
    }

    /// <summary>The library entry that is the round's current product (same name and manufacturer; closest density when several), or null.</summary>
    private ExplosiveProduct? MatchCurrent() => _library
        .Where(p => string.Equals(p.ProductName, _initial.ProductName, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(p.Manufacturer, _initial.Manufacturer, StringComparison.OrdinalIgnoreCase))
        .OrderBy(p => Math.Abs(p.Density - _initial.Density))
        .FirstOrDefault();

    /// <summary>Derived values with the same calculation as the Derived tab: linear charge and energy per metre of a full column.</summary>
    /// <summary>UI-68: one or two words for the Status column (mockup); the full label is the cell's tooltip.</summary>
    private static string StatusWord(VerificationStatus status) => status switch
    {
        VerificationStatus.TemplateUnverified => "Template",
        VerificationStatus.Retired => "Retired",
        _ => ProductStatus.Label(status)
    };

    private static (double KgPerM, double EnergyPerM) Derive(ExplosiveProduct p)
    {
        double diameterM = p.CartridgeDiameter / 1000.0;
        double kgPerM = p.Density * Math.PI * diameterM * diameterM / 4.0;
        return (kgPerM, kgPerM * p.SpecificEnergy);
    }

    private void RefreshDerived()
    {
        _derivedGrid.Rows.Clear();
        ExplosiveProduct? p = SelectedLibraryProduct;
        if (p is null)
        {
            _derivedTitle.Text = _userPicked || MatchCurrent() is not null
                ? "DERIVED (select a product)"
                : $"Current product not in library: {_initial.ProductName}. Select a library product to see its derived values.";
            _notice.Visible = false;
            return;
        }
        string hole = _holeDiameterMm > 0 ? $"\u00D8{_holeDiameterMm:0.##} mm hole" : "hole diameter not given";
        _derivedTitle.Text = $"DERIVED FOR {hole.ToUpperInvariant()}{Environment.NewLine}{p.ProductName}";
        _tip.SetToolTip(_derivedTitle, _derivedTitle.Text);
        (double kgPerM, double energyPerM) = Derive(p);
        if (_holeDiameterMm > 0)
            _derivedGrid.Rows.Add("Coupling ratio d/D (cartridge \u00D8 / hole \u00D8)", (p.CartridgeDiameter / _holeDiameterMm).ToString("0.00", CultureInfo.InvariantCulture), "-");
        _derivedGrid.Rows.Add("Linear charge \u03C1\u00B7\u03C0\u00B7d\u00B2/4, cartridge \u00D8", kgPerM.ToString("0.000", CultureInfo.InvariantCulture), "kg/m");
        _derivedGrid.Rows.Add("Energy concentration", energyPerM.ToString("0.000", CultureInfo.InvariantCulture), "MJ/m");
        double mass = p.CartridgeMass > 0 ? p.CartridgeMass : kgPerM * p.CartridgeLength / 1000.0;
        _derivedGrid.Rows.Add("Cartridge mass", mass.ToString("0.000", CultureInfo.InvariantCulture), "kg");
        if (p.CartridgeLength > 0)
        {
            double perMetre = 1000.0 / p.CartridgeLength;
            _derivedGrid.Rows.Add("Cartridges per metre, end to end", perMetre.ToString("0.0", CultureInfo.InvariantCulture), "pcs/m");
            // Packed string mass (cartridge mass x count) differs from rho*pi*d^2/4 because a cartridge is not a solid cylinder of the stated density.
            _derivedGrid.Rows.Add("Cartridge string mass, end to end (mass \u00D7 pcs/m)", (mass * perMetre).ToString("0.000", CultureInfo.InvariantCulture), "kg/m");
        }

        string? notice = p.VerificationStatus switch
        {
            VerificationStatus.TemplateUnverified => "Template values, not a datasheet. Enter the values of the real product from its supplier datasheet before this round is issued; the round sheet and the approval check will flag it.",
            VerificationStatus.Retired => "This product is marked as retired and is not for use.",
            _ => null
        };
        _notice.Visible = notice is not null;
        if (notice is not null) _notice.Text = "\u25B2  " + notice;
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
        (double kgPerM, double energyPerM) = Derive(p);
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
        // UI-69: enum names shown as words ("NonElectric" -> "Non electric"); the item stays the enum name.
        combo.Format += (_, e) => { if (e.ListItem is string name) e.Value = ModelTreePanel.Words(name); };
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
