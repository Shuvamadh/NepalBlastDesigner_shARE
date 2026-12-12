using System.Drawing;
using System.Windows.Forms;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.UI;

internal sealed class DesignBasisValueChangedEventArgs(string key, double value) : EventArgs
{
    public string Key { get; } = key;
    public double Value { get; } = value;
}

internal sealed class DesignBasisPanel : UserControl
{
    private readonly FlowLayoutPanel _stack = new()
    {
        Dock = DockStyle.Fill,
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        AutoScroll = true,
        Padding = new Padding(8, 6, 8, 8),
        BackColor = UiPalette.Panel
    };

    // Text-derived metrics (UI-28): fixed 22/26/28px rows clipped text when fonts scale.
    private static readonly Font BodyFont = new("Segoe UI", 8.25f);
    private static readonly Font BoldFont = new("Segoe UI", 8.25f, FontStyle.Bold);
    private static readonly Font TitleFont = new("Segoe UI", 9f, FontStyle.Bold);
    private static readonly int RowHeight = BoldFont.Height + 5;
    private static readonly int HeaderHeight = BoldFont.Height + 9;

    private readonly Label _state = new()
    {
        Dock = DockStyle.Bottom,
        Height = BodyFont.Height * 2 + 10,
        TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(8, 0, 8, 0),
        Font = BodyFont,
        BackColor = Color.White,
        ForeColor = UiPalette.MutedText
    };

    public DesignBasisPanel()
    {
        Dock = DockStyle.Fill;
        Width = 345;
        MinimumSize = new Size(315, 0);
        BackColor = UiPalette.Panel;

        Label title = new()
        {
            Dock = DockStyle.Top,
            Height = TitleFont.Height + 14,
            Text = "DESIGN BASIS",
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(9, 0, 0, 0),
            Font = TitleFont,
            ForeColor = UiPalette.Text,
            BackColor = TechnicalChrome.PanelHeaderBar
        };
        title.ForeColor = UiPalette.MutedText;

        BuildHoleProperties();
        _stack.SizeChanged += (_, _) =>
        {
            foreach (Control group in _stack.Controls)
            {
                group.Width = GroupWidth;
                if (_relayouts.TryGetValue(group, out Action? relayout)) relayout(); // UI-58: re-wrap values for the new width
            }
        };
        Controls.Add(_stack);
        Controls.Add(_state);
        Controls.Add(_holeProps);
        Controls.Add(title);
    }

    // UI-60: selected-hole properties (Property | Value | Unit) above the design-basis cards.
    private readonly Panel _holeProps = new() { Dock = DockStyle.Top, Height = 10, BackColor = Color.White };
    private readonly Label _holePropsHeader = TechnicalChrome.CapsHeader("PROPERTIES", "no hole selected");
    private readonly DataGridView _holeGrid = new();

    private void BuildHoleProperties()
    {
        EngineeringGrid.Apply(_holeGrid);
        _holeGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        _holeGrid.ColumnHeadersVisible = true;
        _holeGrid.SelectionMode = DataGridViewSelectionMode.CellSelect;
        _holeGrid.AllowUserToResizeRows = false;
        _holeGrid.ScrollBars = ScrollBars.Vertical;
        _holeGrid.Columns.Add("Property", "Property");
        _holeGrid.Columns.Add("Value", "Value");
        _holeGrid.Columns.Add("Unit", "Unit");
        _holeGrid.Columns["Value"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _holeGrid.Columns["Value"]!.DefaultCellStyle.Font = BoldFont;
        _holeGrid.Columns["Unit"]!.DefaultCellStyle.ForeColor = UiPalette.MutedText;
        _holeGrid.Columns["Property"]!.DefaultCellStyle.ForeColor = UiPalette.MutedText;
        _holeGrid.Resize += (_, _) => FitHoleColumns();
        _holeProps.Controls.Add(_holeGrid);
        _holeProps.Controls.Add(_holePropsHeader);
        _holeGrid.Visible = false;
        _holeProps.Height = _holePropsHeader.Height;
        _holeGrid.AccessibleName = "Selected hole properties";
    }

    /// <summary>Unit and Property fit their widest text (header included); Value takes the rest. Never wider than the
    /// grid, so there is no horizontal scroll bar (it used to clip the Unit column to "Uni" / "kg/r").</summary>
    private void FitHoleColumns()
    {
        int Widest(int column, Font cellFont)
        {
            DataGridViewColumn col = _holeGrid.Columns[column];
            Font headerFont = _holeGrid.ColumnHeadersDefaultCellStyle.Font ?? _holeGrid.Font;
            int width = TextRenderer.MeasureText(col.HeaderText, headerFont).Width;
            foreach (DataGridViewRow row in _holeGrid.Rows)
                width = Math.Max(width, TextRenderer.MeasureText(row.Cells[column].Value?.ToString() ?? "", cellFont).Width);
            return width + LogicalToDeviceUnits(14);
        }

        Font cell = _holeGrid.DefaultCellStyle.Font ?? _holeGrid.Font;
        int available = _holeGrid.ClientSize.Width - 2;
        if (_holeGrid.Controls.OfType<VScrollBar>().Any(s => s.Visible)) available -= SystemInformation.VerticalScrollBarWidth;
        int unit = Widest(2, _holeGrid.Columns["Unit"]!.DefaultCellStyle.Font ?? cell);
        int property = Widest(0, _holeGrid.Columns["Property"]!.DefaultCellStyle.Font ?? cell);
        int value = available - unit - property;
        // A long product name may end in an ellipsis rather than squeeze the labels away.
        int minValue = Math.Min(Widest(1, _holeGrid.Columns["Value"]!.DefaultCellStyle.Font ?? cell), available * 45 / 100);
        if (value < minValue) // narrow panel: the label column gives way first, then the value wraps to ellipsis
        {
            property = Math.Max(LogicalToDeviceUnits(60), available - unit - minValue);
            value = Math.Max(LogicalToDeviceUnits(40), available - unit - property);
        }
        _holeGrid.Columns["Property"]!.Width = property;
        _holeGrid.Columns["Unit"]!.Width = unit;
        _holeGrid.Columns["Value"]!.Width = value;
    }

    /// <summary>
    /// UI-60: shows the selected hole (null clears the grid). Only fields that exist on BlastHole / the design input
    /// are listed; burden and spacing are the production-ring values the layout stored, not recomputed here.
    /// </summary>
    public void SetSelectedHole(BlastHole? hole, BlastDesign? design)
    {
        _holeGrid.Rows.Clear();
        if (hole is null)
        {
            _holePropsHeader.Text = "PROPERTIES   no hole selected";
            _holeGrid.Visible = false;
            _holeProps.Height = _holePropsHeader.Height;
            return;
        }

        _holePropsHeader.Text = $"PROPERTIES · {hole.HoleId}";
        void Row(string property, string value, string unit) => _holeGrid.Rows.Add(property, value, unit);
        Row("Zone", hole.Group == HoleGroupType.Empty ? "Relief (empty)" : hole.Group.ToString(), "");
        Row("Collar X", $"{hole.X:0.000}", "m");
        Row("Collar Y", $"{hole.Y:0.000}", "m");
        if (hole.RealZ != 0) Row("Collar elevation Z", $"{hole.RealZ:0.000}", "m");
        Row("Drilled length", $"{hole.Length:0.00}", "m");
        Row("Diameter", $"{hole.Diameter:0.#}", "mm");
        Row("Lookout angle", $"{hole.Angle:0.##}", "deg");
        if (hole.ProductionRingTargetSpacingM > 0) Row("Ring spacing", $"{hole.ProductionRingTargetSpacingM:0.00}", "m");
        if (hole.ProductionRingIndex >= 0) Row("Ring offset", $"{hole.ProductionRingOffsetM:0.00}", "m");
        if (!hole.IsEmpty)
        {
            Row("Charge", $"{hole.ChargeKg:0.00}", "kg");
            double charged = hole.BottomChargeLength + hole.ColumnChargeLength;
            if (charged > 0) Row("Linear charge", $"{hole.ChargeKg / charged:0.00}", "kg/m");
            Row("Stemming", $"{hole.StemLength:0.00}", "m");
            string product = design?.Input.ExplosiveSnapshot.ProductName ?? "";
            if (!string.IsNullOrWhiteSpace(product)) Row("Product", product, "");
            Row("Delay number", hole.DetonatorLabel.Length > 0 ? $"{hole.DelayNumber} ({hole.DetonatorLabel})" : hole.DelayNumber.ToString(), "");
            Row("Delay time", $"{hole.DelayTimeMs:0}", "ms");
        }
        if (hole.IsManual) Row("Origin", "manual edit", "");

        int rows = Math.Min(_holeGrid.Rows.Count, 11);
        _holeGrid.Visible = true;
        _holeProps.Height = _holePropsHeader.Height + _holeGrid.ColumnHeadersHeight + rows * _holeGrid.RowTemplate.Height + 3;
        FitHoleColumns();
        _holeGrid.ClearSelection();
    }

    /// <summary>UI-46: what still blocks Compute (MainForm.ComputeMissingItems); empty when Compute is possible.</summary>
    public IReadOnlyList<string> MissingItems { get; set; } = [];

    public event EventHandler? ProjectEditRequested;
    public event EventHandler? SectionEditRequested;
    public event EventHandler? RockEditRequested;
    public event EventHandler? DrillingEditRequested;
    public event EventHandler? ExplosiveEditRequested;
    public event EventHandler? FiringEditRequested;
    public event EventHandler? ResultsRequested;
    public event EventHandler? PredictedRequested;
    public event EventHandler<DesignBasisValueChangedEventArgs>? ValueChanged;

    public void LoadDesignBasis(DesignInput input, BlastDesign? design, bool stale)
    {
        _pending.Clear();
        GeometryResult? geometry = TryGeometry(input);
        bool projectComplete = !string.IsNullOrWhiteSpace(input.ProjectName) && !string.IsNullOrWhiteSpace(input.TunnelName);
        AddGroup("Project", projectComplete, ProjectEditRequested, [
            ("Project", Blank(input.ProjectName)),
            ("Tunnel", Blank(input.TunnelName)),
            ("Chainage", Blank(input.Chainage)),
            ("Drawing", Blank(input.DrawingNo)),
            ("Revision", Blank(input.Revision))
        ], notReadyHint: "project name and tunnel name");

        AddGroup("Section", input.SectionDefinitionConfirmed, SectionEditRequested, [
            ("Shape", TunnelSectionCatalog.DisplayName(input.GeometryType)),
            ("Width", $"{input.Width:0.###} m"),
            ("Height", $"{input.Height:0.###} m"),
            ("Advance (m)", $"{input.Advance:0.###}"),
            ("Area", geometry is null ? "-" : $"{geometry.Area:0.###} m²")
        ], new Dictionary<string, InlineNumberSpec>
        {
            ["Advance (m)"] = new("Advance", input.Advance, 0.1m, 15m, 2, 0.1m)
        }, notReadyHint: "shape, size, target advance");

        AddGroup("Rock", input.RockMassQualityConfirmed && BlastabilityMapper.HasRockInput(input), RockEditRequested, [
            ("Rock type", SplitWords(input.RockType.ToString())),
            ("Quality class", DoedClass(input)),
            // Display only: "Medium, from the rock class you chose (class III, DoED Table 6-7 ranges)" -> "Medium - class III (DoED Table 6-7)"
            // so it fits the two-line value cell; the full basis text stays in the reports and calc note.
            ("Charge demand", System.Text.RegularExpressions.Regex.Replace(
                BlastabilityMapper.ResolveChargeDemand(input).BasisText.Replace("Charge demand = ", ""),
                @", from the rock class you chose \((class [IVX]+), (.+?) ranges\)", " - $1 ($2)")),
            ("Q / RMR", $"{ValueOrDash(input.QValue, "0.###")} / {ValueOrDash(input.RMR, "0")}"),
            ("Rock constant c", $"{ResolveRockConstant(input):0.###}")
        ], notReadyHint: "rock type + Q or RMR class");

        AddGroup("Drilling", input.DrillingDetailsConfirmed, DrillingEditRequested, [
            ("Equipment", SplitWords(input.DrillingEquipment.ToString())),
            ("Hole dia (mm)", $"{input.HoleDiameter:0.#}"),
            ("Relief dia/count", $"{input.EmptyHoleDiameter:0.#} mm / {(input.EmptyHoleCount <= 0 ? "auto" : input.EmptyHoleCount)}"),
            ("Accuracy", $"{input.DrillingAccuracyPercent:0.##} %"),
            ("Max depth (m)", $"{input.MaxPracticalDepth:0.##}"),
            ("Lookout (deg)", $"{input.LookoutAngle:0.##}")
        ], new Dictionary<string, InlineNumberSpec>
        {
            ["Hole dia (mm)"] = new("HoleDiameter", input.HoleDiameter, 25m, 102m, 1, 1m),
            ["Max depth (m)"] = new("MaxPracticalDepth", input.MaxPracticalDepth, 0.5m, 15m, 2, 0.1m),
            ["Lookout (deg)"] = new("LookoutAngle", input.LookoutAngle, 0m, 15m, 1, 0.5m)
        }, notReadyHint: "hole dia, relief dia, depth");

        AddGroup("Explosive", input.ExplosiveDetailsConfirmed, ExplosiveEditRequested, [
            ("Product", Blank(input.ExplosiveSnapshot.ProductName)),
            ("Density", $"{input.ExplosiveSnapshot.Density:0.#} kg/m³"),
            ("Cartridge dia", $"{input.ExplosiveSnapshot.CartridgeDiameter:0.#} mm"),
            ("RWS", $"{input.ExplosiveSnapshot.RWS:0.#} %")
        ], notReadyHint: "product + datasheet values");

        AddGroup("Firing", input.FiringDetailsConfirmed, FiringEditRequested, [
            ("Detonator", SplitWords(input.DetonatorSystem.ToString())),
            ("Max kg/delay", $"{input.MaxChargePerDelay:0.##}"),
            ("PPV limit", $"{input.PpvLimit:0.##} mm/s")
        ], new Dictionary<string, InlineNumberSpec>
        {
            ["Max kg/delay"] = new("MaxChargePerDelay", input.MaxChargePerDelay, 0m, 500m, 2, 0.5m)
        }, notReadyHint: "detonator, delays, PPV limit");

        int inputGroups = _pending.Count;
        if (design is not null)
        {
            Dictionary<HoleGroupType, int> counts = design.Pattern.Holes
                .GroupBy(h => h.Group).ToDictionary(g => g.Key, g => g.Count());
            AddGroup("Results", true, ResultsRequested, [
                ("State", stale ? "Stale after edits" : DesignApproval.ShortStatus(design)),
                ("Holes", design.TotalHoles.ToString()),
                ("Drilling", $"{design.TotalDrillingMetres:0.0} m"),
                ("Explosive", $"{design.TotalExplosiveKg:0.0} kg"),
                ("Specific charge", $"{design.SpecificCharge:0.###} kg/m³"),
                .. SpecificChargeTargetRow(design),
                ("Max kg/delay", AgainstLimit(design.MaxChargePerDelayActual, input.MaxChargePerDelay, "kg")),
                ("PPV", AgainstLimit(design.PpvEstimate, input.PpvLimit, "mm/s")),
                ("Cut / Empty", $"{counts.GetValueOrDefault(HoleGroupType.Cut)} / {counts.GetValueOrDefault(HoleGroupType.Empty)}"),
                ("Stoping / Contour", $"{counts.GetValueOrDefault(HoleGroupType.Stoping)} / {counts.GetValueOrDefault(HoleGroupType.Contour)}"),
                ("Lifter", counts.GetValueOrDefault(HoleGroupType.Lifter).ToString())
            ]);
            PredictedOutcomes predicted = design.PredictedOutcomes;
            AddGroup("Predicted", true, PredictedRequested, [
                ("P50/P80", $"{predicted.Fragmentation.P50M:0.###} / {predicted.Fragmentation.P80M:0.###} m"),
                ("Oversize/fines", $"{predicted.Fragmentation.OversizePercent:0.#} / {predicted.Fragmentation.FinesPercent:0.#} %"),
                ("Rd/burden", $"{predicted.Damage.ContourDamageRadiusM:0.###} / {predicted.Damage.ContourBurdenM:0.###} m"),
                ("PPV", $"{predicted.Vibration.PpvMms:0.##} mm/s")
            ]);
        }

        // Mockup: once a round is computed, its results lead the panel and the inputs follow.
        if (_pending.Count > inputGroups)
        {
            List<GroupSpec> results = _pending.GetRange(inputGroups, _pending.Count - inputGroups);
            _pending.RemoveRange(inputGroups, results.Count);
            _pending.InsertRange(0, results);
        }
        MarkNextStep();
        bool allComplete = _pending.Where(g => g.Title is "Project" or "Section" or "Rock" or "Drilling" or "Explosive" or "Firing").All(g => g.Complete);
        if (MissingItems.Count > 0)
        {
            _state.Text = "Needs: " + string.Join("; ", MissingItems.Take(2).Select(PlainMissing));
            _state.ForeColor = UiPalette.MutedText;
        }
        else if (allComplete && (design is null || stale))
        {
            _state.Text = "Ready: press Compute (F5)";
            _state.ForeColor = UiPalette.Accent;
        }
        else
        {
            _state.Text = design is null
                ? "Draft: complete dialogs, then Compute."
                : stale ? "Stale: input changed after compute." : "Computed: review before field use.";
            _state.ForeColor = design is null ? UiPalette.MutedText : stale ? UiPalette.Stale : UiPalette.Ok;
        }
        ShowPendingGroups();
    }

    /// <summary>UI-60: the engine's primary specific-charge target (a MethodTrace entry), shown beside the computed value; none = no row.</summary>
    private static IEnumerable<(string Label, string Value)> SpecificChargeTargetRow(BlastDesign design)
    {
        DesignTraceEntry? target = design.MethodTrace.FirstOrDefault(t => t.Item.StartsWith("Specific charge target (primary", StringComparison.Ordinal));
        if (target is null) yield break;
        string basis = target.Item.Contains("NTNU", StringComparison.Ordinal) ? "NTNU envelope" : target.Item.Contains("V-cut", StringComparison.Ordinal) ? "V-cut anchor" : "";
        yield return ("  Target", $"{target.Value:0.##} {target.Unit.Replace("m3", "m³")}" + (basis.Length > 0 ? $" ({basis})" : ""));
    }

    private static readonly string[] StepOrder = ["Project", "Section", "Rock", "Drilling", "Explosive", "Firing"];

    private static readonly Dictionary<string, string> NextLabels = new()
    {
        ["Project"] = "Next: name the project",
        ["Section"] = "Next: define the section",
        ["Rock"] = "Next: set rock quality",
        ["Drilling"] = "Next: set drilling",
        ["Explosive"] = "Next: choose explosive",
        ["Firing"] = "Next: set delays"
    };

    /// <summary>"Define: Rock Mass Quality." becomes "Rock Mass Quality".</summary>
    private static string PlainMissing(string item)
    {
        string text = item.Trim();
        if (text.StartsWith("Define:", StringComparison.OrdinalIgnoreCase)) text = text[7..].Trim();
        return text.TrimEnd('.');
    }

    /// <summary>UI-46: the first incomplete card in step order carries the accent border and the "Next" button.</summary>
    private void MarkNextStep()
    {
        string? next = StepOrder.FirstOrDefault(step => _pending.Any(g => g.Title == step && !g.Complete));
        for (int i = 0; i < _pending.Count; i++)
            if (_pending[i].Title == next) _pending[i] = _pending[i] with { NextLabel = NextLabels[next] };
    }

    /// <summary>
    /// UI-31: the panel is rebuilt only when its rows change. Otherwise the values are updated in place: a rebuild on
    /// every click of a number box took the focus away and jumped back to the top of the list.
    /// </summary>
    private void ShowPendingGroups()
    {
        string layout = string.Join("\n", _pending.Select(g => $"{g.Title}|{g.Complete}|{string.Join("|", g.Rows.Select(r => r.Label))}|{g.NextLabel}"));
        if (layout == _layout)
        {
            foreach (GroupSpec group in _pending)
                foreach ((string label, string value) in group.Rows)
                    UpdateCell(_cells[(group.Title, label)], value, group.Editable?.GetValueOrDefault(label));
            foreach (Action relayout in _relayouts.Values) relayout(); // UI-58: a changed value may need a different number of lines
            return;
        }

        _layout = layout;
        _cells.Clear();
        _relayouts.Clear();
        Control[] old = _stack.Controls.Cast<Control>().ToArray();
        _stack.SuspendLayout();
        _stack.Controls.Clear();
        foreach (GroupSpec group in _pending) BuildGroup(group);
        _stack.ResumeLayout();
        // Disposed later: this can run inside an event of one of these controls.
        if (IsHandleCreated) BeginInvoke(() => { foreach (Control control in old) control.Dispose(); });
    }

    private void UpdateCell(Control cell, string value, InlineNumberSpec? spec)
    {
        if (cell is NumericUpDown number && spec is not null)
        {
            decimal next = Math.Clamp((decimal)spec.Value, spec.Minimum, spec.Maximum);
            if (number.Value == next) return;
            _updating = true;
            try { number.Value = next; }
            finally { _updating = false; }
            return;
        }
        if (cell.Text == value) return;
        cell.Text = value;
        _cellTips.SetToolTip(cell, value);
    }

    private sealed record GroupSpec(string Title, bool Complete, EventHandler? EditHandler,
        IReadOnlyList<(string Label, string Value)> Rows, IReadOnlyDictionary<string, InlineNumberSpec>? Editable, string? NextLabel = null);

    private readonly List<GroupSpec> _pending = [];
    private readonly Dictionary<(string Group, string Label), Control> _cells = [];
    private readonly Dictionary<Control, Action> _relayouts = []; // UI-58: group panel -> re-measure label column and row heights
    private string? _layout;
    private bool _updating;

    private void AddGroup(string title, bool complete, EventHandler? editHandler,
        IReadOnlyList<(string Label, string Value)> rows,
        IReadOnlyDictionary<string, InlineNumberSpec>? editable = null,
        string notReadyHint = "")
    {
        // Not-yet-defined groups showed a useless "Status | Define..." row that just
        // repeated the Define button. Show what the dialog actually asks for instead.
        if (!complete) rows = [("Needs", string.IsNullOrEmpty(notReadyHint) ? "open the dialog to define" : notReadyHint)];
        _pending.Add(new GroupSpec(title, complete, editHandler, rows, complete ? editable : null));
    }

    private int GroupWidth => Math.Max(260, _stack.ClientSize.Width - 22);

    private void BuildGroup(GroupSpec spec)
    {
        (string title, bool complete, EventHandler? editHandler, IReadOnlyList<(string Label, string Value)> rows,
            IReadOnlyDictionary<string, InlineNumberSpec>? editable, string? nextLabel) = spec;
        int nextHeight = nextLabel is null ? 0 : BodyFont.Height + 12;
        Panel group = new()
        {
            Width = GroupWidth,
            Height = HeaderHeight + rows.Count * RowHeight + 13 + 2 + nextHeight,
            BackColor = Color.White,
            Margin = new Padding(0, 0, 0, 8),
            Padding = new Padding(0),
            BorderStyle = BorderStyle.FixedSingle
        };

        TableLayoutPanel layout = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            Padding = new Padding(8, 5, 8, 8)
        };
        // UI-29: the label column sizes to its longest label ("Rock constant c", "Quality
        // class") instead of a fixed 39%, which cut them to "Rock cons..." / "Quality cl...".
        // UI-58: label column = measured width of the longest label (own font, runtime, DPI-aware); the value column
        // takes the rest and wraps onto a second line instead of an ellipsis (see Relayout below).
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 10));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        List<Control> valueCells = [];
        foreach ((string label, string value) in rows)
        {
            int row = layout.RowCount++;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, RowHeight));
            layout.Controls.Add(Cell(label, true), 0, row);
            Control cell = editable is not null && editable.TryGetValue(label, out InlineNumberSpec? number)
                ? NumberCell(number)
                : Cell(value, false);
            _cells[(title, label)] = cell;
            valueCells.Add(cell);
            layout.Controls.Add(cell, 1, row);
        }

        const int LabelGap = 10, ValueMargin = 3;
        void Relayout()
        {
            int labelWidth = rows.Count == 0 ? 0 : rows.Max(r => TextRenderer.MeasureText(r.Label, BodyFont, new Size(int.MaxValue, 0), TextFormatFlags.SingleLine).Width) + 8; // drawn with the Label's own padding, so measure with it
            layout.ColumnStyles[0].Width = labelWidth + LabelGap;
            int available = group.Width - 2 - layout.Padding.Horizontal - (labelWidth + LabelGap) - ValueMargin;
            int total = 0;
            for (int i = 0; i < valueCells.Count; i++)
            {
                int height = RowHeight;
                if (valueCells[i] is Label valueLabel && available > 20)
                {
                    // Slack of 8 px so the measured line count never undershoots what the Label really draws.
                    Size size = TextRenderer.MeasureText(valueLabel.Text, valueLabel.Font, new Size(available - 8, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
                    // At most two lines in this narrow panel; a longer value ends in an ellipsis and the tooltip has it all.
                    int twoLines = TextRenderer.MeasureText("Ag" + Environment.NewLine + "Ag", valueLabel.Font, new Size(available - 8, int.MaxValue), TextFormatFlags.NoPadding).Height;
                    height = Math.Max(RowHeight, Math.Min(size.Height, twoLines) + 5);
                }
                layout.RowStyles[i].Height = height;
                total += height;
            }
            group.Height = HeaderHeight + total + 13 + 2 + nextHeight;
        }

        Panel header = new()
        {
            Dock = DockStyle.Top,
            Height = HeaderHeight,
            BackColor = UiPalette.PanelHeader
        };
        Label headerLabel = new()
        {
            Dock = DockStyle.Fill,
            Text = complete ? $"✓  {title}" : title,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(8, 0, 0, 0),
            Font = BoldFont,
            ForeColor = complete ? UiPalette.Ok : UiPalette.MutedText
        };
        Button edit = new()
        {
            Dock = DockStyle.Right,
            Width = TextRenderer.MeasureText(complete ? "..." : "Define", BodyFont).Width + 24,
            Text = complete ? "..." : "Define",
            Font = BodyFont,
            AutoEllipsis = false,
            UseMnemonic = false,
            FlatStyle = FlatStyle.Flat,
            BackColor = UiPalette.PanelHeader,
            ForeColor = UiPalette.Accent
        };
        edit.FlatAppearance.BorderSize = 0;
        edit.Click += (_, e) => editHandler?.Invoke(this, e);
        header.Controls.Add(headerLabel);
        header.Controls.Add(edit);

        group.Controls.Add(layout);
        group.Controls.Add(header);
        if (nextLabel is not null)
        {
            Button next = new()
            {
                Dock = DockStyle.Bottom,
                Height = nextHeight,
                Text = nextLabel,
                Font = BoldFont,
                UseMnemonic = false,
                FlatStyle = FlatStyle.Flat,
                BackColor = UiPalette.Accent,
                ForeColor = Color.White,
                Cursor = Cursors.Hand
            };
            next.FlatAppearance.BorderSize = 0;
            next.Click += (_, e) => editHandler?.Invoke(this, e);
            group.Controls.Add(next);
            group.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 4, BackColor = UiPalette.Accent });
        }
        Relayout();
        _relayouts[group] = Relayout;
        _stack.Controls.Add(group);
    }

    private Label Cell(string text, bool label)
    {
        Label cell = CellCore(text, label);
        if (!label) _cellTips.SetToolTip(cell, text); // full value when it is ellipsised
        return cell;
    }

    private readonly ToolTip _cellTips = new();

    private static Label CellCore(string text, bool label) => new()
    {
        Dock = DockStyle.Fill, // UI-58: label fills its measured column; value fills the rest and wraps (no ellipsis)
        AutoSize = false,
        UseMnemonic = false,
        Margin = label ? new Padding(0, 0, 10, 0) : new Padding(3, 0, 0, 0),
        AutoEllipsis = !label, // UI-58: values wrap to two lines, then end in an ellipsis (full text in the tooltip)
        Text = text,
        TextAlign = label ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleRight,
        ForeColor = label ? UiPalette.MutedText : UiPalette.Text,
        Font = label ? BodyFont : BoldFont
    };

    private NumericUpDown NumberCell(InlineNumberSpec spec)
    {
        decimal value = Math.Clamp((decimal)spec.Value, spec.Minimum, spec.Maximum);
        NumericUpDown number = new()
        {
            Dock = DockStyle.Fill,
            Minimum = spec.Minimum,
            Maximum = spec.Maximum,
            DecimalPlaces = spec.DecimalPlaces,
            Increment = spec.Increment,
            Value = value,
            TextAlign = HorizontalAlignment.Right,
            BorderStyle = BorderStyle.FixedSingle,
            Font = BoldFont,
            ForeColor = UiPalette.Text,
            BackColor = Color.White,
            Margin = new Padding(0, 1, 0, 1)
        };
        number.ValueChanged += (_, _) =>
        {
            if (!_updating) ValueChanged?.Invoke(this, new DesignBasisValueChangedEventArgs(spec.Key, (double)number.Value));
        };
        return number;
    }

    private static GeometryResult? TryGeometry(DesignInput input)
    {
        try { return GeometryCalculator.Compute(input); }
        catch { return null; }
    }

    /// <summary>"3.2 kg (limit 4) ✓" or "... ▲" above the limit; no limit set = value only.</summary>
    private static string AgainstLimit(double value, double limit, string unit) =>
        limit > 0 ? $"{value:0.##} {unit}  (limit {limit:0.##}) {(value <= limit ? "✓" : "▲")}" : $"{value:0.##} {unit}";

    /// <summary>Enum names for display: "NonElectric" -> "Non electric".</summary>
    private static string SplitWords(string name)
    {
        string spaced = System.Text.RegularExpressions.Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ");
        return spaced.Length > 1 ? spaced[0] + spaced[1..].ToLowerInvariant() : spaced;
    }

    private static string Blank(string value) => string.IsNullOrWhiteSpace(value) ? "-" : value;

    private static string ValueOrDash(double value, string format) =>
        value > 0 && !double.IsNaN(value) && !double.IsInfinity(value) ? value.ToString(format) : "-";

    private static string DoedClass(DesignInput input)
    {
        int rockClass = BlastabilityMapper.ResolveRockClass(input);
        return rockClass > 0 ? BlastabilityMapper.DescribeRockClass(rockClass) : "Q/RMR pending";
    }

    private static double ResolveRockConstant(DesignInput input)
    {
        if (input.RMR > 0) return Math.Clamp(0.00573 * input.RMR + 0.057, 0.2, 1.0);
        if (input.QValue > 0) return Math.Clamp(0.00573 * (9.0 * Math.Log(input.QValue) + 44.0) + 0.057, 0.2, 1.0);
        return input.SprClass switch
        {
            SprBlastability.Good => 0.30,
            SprBlastability.Poor => 0.50,
            _ => 0.40
        };
    }

    private sealed record InlineNumberSpec(string Key, double Value, decimal Minimum, decimal Maximum,
        int DecimalPlaces, decimal Increment);
}
