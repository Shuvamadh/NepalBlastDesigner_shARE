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

    private readonly DataGridView _zoneGrid = new() { AllowUserToResizeRows = false };
    private readonly Label _zoneNote = new() { AutoSize = false, Padding = new Padding(2, 8, 2, 8), ForeColor = UiPalette.MutedText, UseMnemonic = false };
    private readonly TableLayoutPanel _zoneLayout = CreateZoneLayout();

    private static TableLayoutPanel CreateZoneLayout()
    {
        TableLayoutPanel layout = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(10) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        return layout;
    }

    /// <summary>Note row height = the wrapped text at the current width.</summary>
    private void FitZoneNote()
    {
        int width = Math.Max(100, _zoneLayout.ClientSize.Width - _zoneLayout.Padding.Horizontal);
        Size text = TextRenderer.MeasureText(_zoneNote.Text, _zoneNote.Font, new Size(width - _zoneNote.Padding.Horizontal, int.MaxValue), TextFormatFlags.WordBreak);
        int height = text.Height + _zoneNote.Padding.Vertical + _zoneNote.Font.Height / 2; // Label draws with its own margins
        _zoneNote.Size = new Size(width, height);
        _zoneLayout.RowStyles[1].Height = height;
    }
    private readonly ZoneChargeSchematic _schematic = new() { Dock = DockStyle.Fill };
    private BlastDesign? _design;

    /// <summary>
    /// UI-61: the computed design the "Charge by zone" page reads per-hole charges from. Null = nothing computed yet.
    /// Call site (MainForm.OpenChargingModelDialog): <c>using ChargingModelDialog dialog = new(...) { Design = _design };</c>
    /// </summary>
    public BlastDesign? Design
    {
        get => _design;
        set { _design = value; FillZoneGrid(); if (_zonePage is not null) UpdateNavSummaries(); }
    }

    public ChargingModelDialog(DesignInput input, IEnumerable<ExplosiveProduct>? library = null)
    {
        Result = Copy(input);
        _library = [.. (library ?? SeedData.Explosives()).Select(CopyProduct)];
        Text = "Charging Adjustments";
        Width = 1080; // room for the full zone and product names in the Charge by Zone table
        Height = 650;
        MinimumSize = new Size(740, 570);
        StartPosition = FormStartPosition.CenterParent;

        TabControl tabs = new() { Dock = DockStyle.Fill };
        tabs.TabPages.Add(_zonePage = BuildZoneTab());
        tabs.TabPages.Add(_basisPage = BuildGeneralTab());
        tabs.TabPages.Add(_multiplierPage = BuildGroupMultipliersTab());
        tabs.TabPages.Add(_productsPage = BuildZoneProductsTab());
        tabs.TabPages.Add(_previewPage = BuildPreviewTab());
        tabs.SelectedIndexChanged += (_, _) => { if (tabs.SelectedIndex == 0) FillZoneGrid(); }; // multipliers may have been edited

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
        EngineeringDialogStyle.Apply(this, "Charging adjustments",
            "The main explosive applies to every zone unless a zone product is chosen on the Products by Zone tab. The engineer-reviewed multipliers adjust the charge quantity assigned to each hole group.", ok);
        UpdatePreview();
        UpdateNavSummaries();
        tabs.SelectedIndexChanged += (_, _) => UpdateNavSummaries();
    }

    private readonly TabPage _zonePage, _basisPage, _multiplierPage, _productsPage, _previewPage;

    /// <summary>Mockup: each page in the left list shows a tick and a one-line summary of what it holds.</summary>
    private void UpdateNavSummaries()
    {
        if (_design is null)
            EngineeringDialogStyle.SetPageStatus(_zonePage, PageStatus.Todo, "compute first");
        else
        {
            int zones = _design.Pattern.Holes.Where(h => h.ChargeKg > 0).Select(h => h.Group).Distinct().Count();
            EngineeringDialogStyle.SetPageStatus(_zonePage, PageStatus.Ok, $"{zones} zones");
        }
        int adjusted = new[] { "CutChargeMultiplier", "StopingChargeMultiplier", "ContourChargeMultiplier", "LifterChargeMultiplier" }
            .Count(key => Math.Abs(Num(key, 1.0) - 1.0) > 1e-9);
        EngineeringDialogStyle.SetPageStatus(_multiplierPage, PageStatus.Ok, adjusted == 0 ? "all 1.00" : $"{adjusted} adjusted");
        int zoneProducts = _zoneCombos.Values.Count(c => c.Product.SelectedIndex > 0);
        EngineeringDialogStyle.SetPageStatus(_productsPage, PageStatus.Ok, zoneProducts == 0 ? "main only" : $"{zoneProducts} set");
        // UI-68: the basis page shows the cartridge against the hole, the preview page what it needs.
        double cartridge = Num("CartridgeDiameter", Result.ExplosiveSnapshot.CartridgeDiameter);
        bool fits = cartridge > 0 && Result.HoleDiameter > 0 && cartridge < Result.HoleDiameter;
        EngineeringDialogStyle.SetPageStatus(_basisPage, fits ? PageStatus.Ok : PageStatus.Warning,
            fits ? $"Ø {cartridge:0.#} in Ø {Result.HoleDiameter:0.#}" : $"Ø {cartridge:0.#} vs hole Ø {Result.HoleDiameter:0.#}");
        if (_design is not null)
            EngineeringDialogStyle.SetPageStatus(_previewPage, PageStatus.None, $"{_design.TotalExplosiveKg:0.0} kg");
        else
            EngineeringDialogStyle.SetPageStatus(_previewPage, PageStatus.Todo, "compute first");
    }

    private TabPage BuildZoneTab()
    {
        EngineeringGrid.Apply(_zoneGrid);
        void Col(string name, string header, float weight, bool numeric)
        {
            _zoneGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = name, HeaderText = header, FillWeight = weight });
            if (!numeric) return;
            _zoneGrid.Columns[name]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            _zoneGrid.Columns[name]!.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
        }
        Col("Zone", "Zone", 17, false);
        Col("Holes", "Holes", 6, true);
        Col("Product", "Product", 17, false);
        Col("Bottom", "Bottom [m]", 8, true);
        Col("Qb", "qb [kg/m]", 8, true);
        Col("Column", "Column [m]", 8, true);
        Col("Qc", "qc [kg/m]", 8, true);
        Col("Stem", "Stem [m]", 7, true);
        Col("PerHole", "Per hole [kg]", 9, true);
        Col("Total", "Total [kg]", 8, true);
        Col("Mult", "Mult. [-]", 7, true);
        // Zone and product names take their full text width ("Row nearest contour", "Cartridge Emulsion 32 mm"); the numeric columns share the rest.
        _zoneGrid.Columns["Product"]!.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
        _zoneGrid.Columns["Zone"]!.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
        _zoneGrid.ShowCellToolTips = true;
        _zoneGrid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex == _zoneGrid.Columns["Product"]!.Index && e.Value is string text) _zoneGrid.Rows[e.RowIndex].Cells[e.ColumnIndex].ToolTipText = text;
        };
        EngineeringDialogStyle.FitGridHeaders(_zoneGrid);
        _zoneGrid.Columns["Mult"]!.DefaultCellStyle.ForeColor = UiPalette.MutedText; // edited on the Group Multipliers page
        // The grid is sized to its rows; the space below shows the note and a per-zone charge column schematic.
        // Rows of a table, not three docked controls: with docking, the AutoSize note and the grid overlapped at 150 %
        // (the grid was hidden behind the note and the schematic) and the note ran off the right edge on one line.
        _zoneLayout.Controls.Add(_zoneGrid, 0, 0);
        _zoneLayout.Controls.Add(_zoneNote, 0, 1);
        _zoneLayout.Controls.Add(_schematic, 0, 2);
        _zoneGrid.Dock = DockStyle.Fill;
        _zoneGrid.Margin = Padding.Empty;
        _zoneGrid.ScrollBars = ScrollBars.None;
        _zoneNote.Dock = DockStyle.None;
        _zoneNote.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        _zoneNote.Margin = Padding.Empty;
        _schematic.Margin = Padding.Empty;
        _zoneLayout.SizeChanged += (_, _) => FitZoneNote();
        _zoneGrid.HandleCreated += (_, _) => FitZoneGrid(); // row and header heights are final (DPI-scaled) by now
        FillZoneGrid();
        return Page("Charge by Zone", _zoneLayout);
    }

    /// <summary>
    /// One row per zone from the charges the engine put on each hole (BlastHole.BottomChargeLength/Kg, ColumnChargeLength/Kg,
    /// StemLength, ChargeKg). kg/m is charge divided by charge length, summed over the zone, so it is the applied average of
    /// the method trace. Multipliers are read live from the Group Multipliers page. Specific charge is the engine's own value.
    /// </summary>
    private void FillZoneGrid()
    {
        _zoneGrid.Rows.Clear();
        _schematic.Zones = [];
        if (_design is null || _design.Pattern.Holes.Count == 0)
        {
            _zoneNote.Text = "No computed design yet. Compute the round to see the bottom and column charge of every zone here.";
            FitZoneGrid();
            return;
        }
        DesignInput basis = _design.Input;
        int totalHoles = 0;
        double totalKg = 0;
        List<(string Zone, double Stem, double Column, double Bottom)> schematic = [];
        foreach (ChargeZone zone in Enum.GetValues<ChargeZone>())
        {
            List<BlastHole> holes = [.. _design.Pattern.Holes.Where(h => !h.IsEmpty && ZoneChargingPlanExtensions.ZoneOf(h) == zone)];
            if (holes.Count == 0) continue;
            List<BlastHole> charged = [.. holes.Where(h => h.ChargeKg > 0)];
            double sumKg = holes.Sum(h => h.ChargeKg);
            double bottomLen = charged.Sum(h => h.BottomChargeLength), bottomKg = charged.Sum(h => h.BottomChargeKg);
            double columnLen = charged.Sum(h => h.ColumnChargeLength), columnKg = charged.Sum(h => h.ColumnChargeKg);
            string Avg(double sum, int n, string f) => n > 0 ? (sum / n).ToString(f, CultureInfo.InvariantCulture) : "-";
            string PerM(double kg, double len) => len > 0 ? (kg / len).ToString("0.000", CultureInfo.InvariantCulture) : "-";
            double multiplier = zone switch
            {
                ChargeZone.Cut => Num("CutChargeMultiplier", basis.CutChargeMultiplier),
                ChargeZone.Stoping => Num("StopingChargeMultiplier", basis.StopingChargeMultiplier),
                ChargeZone.Lifter => Num("LifterChargeMultiplier", basis.LifterChargeMultiplier),
                _ => Num("ContourChargeMultiplier", basis.ContourChargeMultiplier)
            };
            _zoneGrid.Rows.Add(ZoneLabel(zone), holes.Count, basis.ProductFor(zone).ProductName,
                Avg(bottomLen, charged.Count, "0.00"), PerM(bottomKg, bottomLen),
                Avg(columnLen, charged.Count, "0.00"), PerM(columnKg, columnLen),
                Avg(charged.Sum(h => h.StemLength), charged.Count, "0.00"),
                Avg(sumKg, charged.Count, "0.00"), sumKg.ToString("0.00", CultureInfo.InvariantCulture),
                multiplier.ToString("0.00", CultureInfo.InvariantCulture));
            if (charged.Count > 0)
                schematic.Add((ZoneLabel(zone), charged.Average(h => h.StemLength), charged.Average(h => h.ColumnChargeLength), charged.Average(h => h.BottomChargeLength)));
            totalHoles += holes.Count;
            totalKg += sumKg;
        }
        int sigma = _zoneGrid.Rows.Add("\u03A3", totalHoles, "", "", "", "", "", "", "", totalKg.ToString("0.00", CultureInfo.InvariantCulture), "");
        DataGridViewRow total = _zoneGrid.Rows[sigma];
        total.DefaultCellStyle.BackColor = Color.FromArgb(245, 247, 249);
        total.DefaultCellStyle.Font = new Font(_zoneGrid.Font, FontStyle.Bold);
        _zoneNote.Text =
            $"Specific charge {_design.SpecificCharge.ToString("0.000", CultureInfo.InvariantCulture)} kg/m\u00B3 = {_design.TotalExplosiveKg.ToString("0.00", CultureInfo.InvariantCulture)} kg / " +
            $"{_design.ExcavationVolume.ToString("0.0", CultureInfo.InvariantCulture)} m\u00B3 excavated volume (as the engine defines it). " +
            "Values are from the last Compute; bottom, column and stem are averages over the charged holes of the zone. Multipliers and zone products are edited on the next pages and apply at the next Compute.";
        _schematic.Zones = schematic;
        FitZoneGrid();
    }

    /// <summary>Grid height = header + rows (no empty space below the last row).</summary>
    private void FitZoneGrid()
    {
        int rows = _zoneGrid.Rows.Count;
        int rowsHeight = rows > 0 ? _zoneGrid.Rows.GetRowsHeight(DataGridViewElementStates.Visible) : _zoneGrid.RowTemplate.Height;
        int height = _zoneGrid.ColumnHeadersHeight + rowsHeight + 3;
        _zoneGrid.Height = height;
        _zoneLayout.RowStyles[0].Height = height + _zoneGrid.Margin.Vertical; // the cell holds the grid's margin too (the sum row was cut off)
        FitZoneNote();
    }

    /// <summary>Compact charge column per zone: stem, column charge and bottom charge as bars of the zone's average lengths (same data as the grid).</summary>
    private sealed class ZoneChargeSchematic : Control
    {
        private IReadOnlyList<(string Zone, double Stem, double Column, double Bottom)> _zones = [];

        public ZoneChargeSchematic()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            Font = new Font("Segoe UI", 8.25f);
        }

        public IReadOnlyList<(string Zone, double Stem, double Column, double Bottom)> Zones
        {
            get => _zones;
            set { _zones = value; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            if (_zones.Count == 0) return;
            const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
            int Px(int v) => LogicalToDeviceUnits(v);
            int titleH = Font.Height + Px(4);
            TextRenderer.DrawText(g, "Charge column per zone (average over charged holes; collar at left; \u03A3 = stem + charges)", Font, new Rectangle(0, 0, Width, titleH), UiPalette.MutedText, flags);
            int labelW = Px(130), valueW = Px(90), pad = Px(8);
            int barX = labelW + pad, barW = Math.Max(Px(60), Width - labelW - valueW - 2 * pad);
            double max = _zones.Max(z => z.Stem + z.Column + z.Bottom);
            if (max <= 0) return;
            int legendH = Font.Height + Px(6);
            int rowH = Math.Clamp((Height - titleH - legendH) / _zones.Count, Px(14), Px(26));
            int y = titleH;
            Color stem = Color.FromArgb(176, 184, 192), column = UiPalette.Accent, bottom = Color.FromArgb(217, 119, 6);
            foreach (var z in _zones)
            {
                TextRenderer.DrawText(g, z.Zone, Font, new Rectangle(0, y, labelW, rowH), UiPalette.Text, flags);
                int x = barX, barH = rowH - Px(6), by = y + Px(3);
                foreach ((double len, Color c) in new[] { (z.Stem, stem), (z.Column, column), (z.Bottom, bottom) })
                {
                    int w = (int)Math.Round(len / max * barW);
                    if (w <= 0) continue;
                    using SolidBrush b = new(c);
                    g.FillRectangle(b, x, by, w, barH);
                    x += w;
                }
                TextRenderer.DrawText(g, $"\u03A3 {z.Stem + z.Column + z.Bottom:0.00} m", Font, new Rectangle(barX + barW + pad, y, valueW, rowH), UiPalette.MutedText, flags);
                y += rowH;
            }
            int lx = barX;
            foreach ((string text, Color c) in new[] { ("Stem", stem), ("Column charge", column), ("Bottom charge", bottom) })
            {
                using (SolidBrush b = new(c)) g.FillRectangle(b, lx, y + Px(6), Px(10), Px(10));
                int tw = TextRenderer.MeasureText(text, Font).Width;
                TextRenderer.DrawText(g, text, Font, new Rectangle(lx + Px(14), y + Px(2), tw + Px(4), legendH), UiPalette.Text, flags);
                lx += Px(14) + tw + Px(16);
            }
        }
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
        return Page("Charge basis", table);
    }

    private TabPage BuildGroupMultipliersTab()
    {
        TableLayoutPanel table = Table();
        Add(table, "Cut charge multiplier", NumberField("CutChargeMultiplier", Result.CutChargeMultiplier));
        Add(table, "Stoping charge multiplier", NumberField("StopingChargeMultiplier", Result.StopingChargeMultiplier));
        Add(table, "Contour charge multiplier", NumberField("ContourChargeMultiplier", Result.ContourChargeMultiplier));
        Add(table, "Lifter charge multiplier", NumberField("LifterChargeMultiplier", Result.LifterChargeMultiplier));
        Add(table, "Engineering note", InfoBox("Multipliers are transparent project/design factors. Keep defaults at 1.00 unless an engineer approves a geology, perimeter-control, or field-calibration adjustment.", multiline: true));
        return Page("Group multipliers", table);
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
