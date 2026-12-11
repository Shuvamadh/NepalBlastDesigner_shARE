﻿using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

namespace NepalBlastDesigner.UI;

/// <summary>
/// Rock Mass Quality = a CLASS-FIRST picker (six selectable Class I-VI cards) with an optional
/// collapsed "Advanced logging" expander holding two tabs - [Q] and [RMR] - each an independent
/// way to resolve the same governing class. Rebuilt per S9 (b) (2026-08-24): the earlier
/// three-tab [Q][RMR][GSI] layout is retired. GSI is gone entirely - it is a Hoek-Brown strength
/// index correlated to RMR only above GSI 25, so it added a hop and an uncertainty band without
/// adding information the engine needs; the class the engine actually consumes is resolved from
/// Q or RMR directly. Spec: THREE_CLICK_TEMPLATES_AND_INPUT_V6.md sec. 2 (REVISED 2026-07-20).
/// Q/RMR live ONLY here - Rock Properties (<see cref="GeologyModelDialog"/>) shows the resolved
/// class read-only instead of re-asking these values (V6 S7 sec. 5.1).
/// </summary>
internal sealed class RockMassQualityDialog : Form
{
    private static readonly string[] QRanges = ["> 40", "10 - 40", "1 - 10", "0.1 - 1", "0.01 - 0.1", "< 0.01"];
    private static readonly string[] RmrRanges = ["> 80", "60 - 80", "40 - 60", "20 - 40", "10 - 20", "< 10"];
    private static readonly string[] ClassShortNames = ["Very Good Rock", "Good Rock", "Fair Rock", "Poor Rock", "Very Poor Rock", "Exceptional Ground"];

    private static readonly Color CardBorder = Color.FromArgb(190, 200, 210);
    private static readonly Color CardBorderSelected = Color.FromArgb(30, 100, 170);
    private static readonly Color CardFillSelected = Color.FromArgb(225, 238, 250);

    private readonly Button[] _classCards = new Button[6];
    private readonly Label _classSource = new() { Dock = DockStyle.Fill, ForeColor = Color.FromArgb(110, 116, 124), Font = new Font("Segoe UI", 8f), TextAlign = ContentAlignment.MiddleLeft };
    private readonly TextBox _overrideReason = new() { Dock = DockStyle.Fill };
    private readonly Label _overrideLabel = new() { Text = "Reason for override (required)", Dock = DockStyle.Left, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
    // Shown only while a direct class override is the governing basis; it takes no space otherwise.
    private readonly Panel _overrideRow = new() { Dock = DockStyle.Top, Visible = false, Padding = new Padding(12, 2, 12, 4) };
    private readonly Label _blastLabel = new() { AutoSize = false, Height = 26, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
    private readonly ToolTip _tips = new() { AutoPopDelay = 30000 };
    private readonly Font _boldFont = new("Segoe UI", 9f, FontStyle.Bold);
    private readonly Font _headFont = new("Segoe UI", 8.5f, FontStyle.Bold);
    private bool _loaded;
    private bool _fitting;

    // Q tab
    // UI-62: the six Q parameters are one Parameter | Value | Rating description | Range grid (shared with the face-logging dialog).
    private readonly QLoggingPanel _logging = new();
    private readonly Label _qValue = new() { Dock = DockStyle.Top, Height = 26, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
    // UI-62: read-only "Resolved design value" grid (Value | Unit | Basis), rebuilt by UpdateResolved.
    private readonly TableLayoutPanel _resolvedGrid = new() { Dock = DockStyle.Bottom, AutoSize = false, ColumnCount = 4, BackColor = Color.White, CellBorderStyle = TableLayoutPanelCellBorderStyle.Single, Padding = new Padding(0) };
    private readonly Label _qEquivalent = new() { Dock = DockStyle.Top, Height = 20, ForeColor = Color.FromArgb(120, 126, 132), Font = new Font("Segoe UI", 8f) };

    // RMR tab
    private readonly NumericUpDown _rmr = new() { DecimalPlaces = 0, Minimum = 0, Maximum = 100 };
    private List<ComboBox> _rmrComponentPickers = [];
    private readonly Label _rmrEquivalent = new() { Dock = DockStyle.Top, Height = 20, ForeColor = Color.FromArgb(120, 126, 132), Font = new Font("Segoe UI", 8f) };

    private readonly CheckBox _advancedToggle = new()
    {
        Appearance = Appearance.Button,
        Dock = DockStyle.Top,
        Height = 34,
        Margin = new Padding(12, 4, 12, 4),
        TextAlign = ContentAlignment.MiddleLeft,
        FlatStyle = FlatStyle.Flat,
        BackColor = Color.FromArgb(238, 241, 244),
        Padding = new Padding(10, 0, 0, 0),
        Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
        Text = "  Advanced logging  (resolve the class from Q or RMR)  ▾"
    };
    private readonly Panel _advancedPanel = new() { Dock = DockStyle.Fill, Visible = false, Padding = new Padding(0, 4, 0, 0) };
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    // ENG-28: blastability class chosen directly (Good / Medium / Poor), and the always-visible "what drives the design" line.
    private readonly RadioButton[] _blastRadios = new RadioButton[3];
    private static readonly SprBlastability[] BlastChoices = [SprBlastability.Good, SprBlastability.Medium, SprBlastability.Poor];
    private SprBlastability _blastChoice = SprBlastability.Medium;
    private bool _settingBlastProgrammatically;
    private readonly Label _designUses = new() { Dock = DockStyle.Top, Height = 30, Padding = new Padding(12, 6, 12, 0), Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = CardBorderSelected };
    private readonly Label _resolved = new() { Dock = DockStyle.Bottom, Height = 72, Padding = new Padding(10), BackColor = Color.FromArgb(245, 247, 249) };

    /// <summary>One of <see cref="RockBasis"/>: Q, RMR, Direct (class card), Blastability (Good/Medium/Poor), or "" until chosen.</summary>
    private string _basis = "";
    private bool _settingClassProgrammatically;
    private bool _initializing;

    public RockMassQualityDialog(DesignInput source)
    {
        Result = DesignInputClone.From(source);
        Text = "Rock Mass Quality";
        Width = 880;
        Height = 700;
        MinimumSize = new Size(820, 300); // height follows the content (see FitAdvanced), so no tall floor
        Load += (_, _) => { _loaded = true; FitAdvanced(); }; // before Apply() so DialogScreenFit clamps afterwards
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9f);

        // -- Class cards (primary surface) -----------------------------------------------------
        FlowLayoutPanel cardStrip = new()
        {
            Dock = DockStyle.Top,
            Height = 92,
            Padding = new Padding(12, 8, 12, 4),
            WrapContents = false,
            AutoScroll = false
        };
        for (int i = 0; i < 6; i++)
        {
            int cls = i + 1;
            Button card = new()
            {
                Width = 132,
                Height = 78,
                Margin = new Padding(3),
                Tag = cls,
                FlatStyle = FlatStyle.Flat,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 8f),
                BackColor = SystemColors.Control,
                Text = $"Class {Roman(cls)}\n{ClassShortNames[i]}\nQ  {QRanges[i]}\nRMR  {RmrRanges[i]}"
            };
            card.FlatAppearance.BorderSize = 1;
            card.FlatAppearance.BorderColor = CardBorder;
            card.Click += (_, _) => OnClassCardClicked(cls);
            _classCards[i] = card;
            cardStrip.Controls.Add(card);
        }

        TableLayoutPanel sourceRow = new() { Dock = DockStyle.Top, Height = 22, ColumnCount = 1, Padding = new Padding(14, 0, 12, 2) };
        sourceRow.Controls.Add(_classSource);

        FlowLayoutPanel blastRow = new() { Dock = DockStyle.Top, Height = 34, Padding = new Padding(12, 4, 12, 0), WrapContents = false };
        blastRow.Controls.Add(_blastLabel);
        for (int b = 0; b < 3; b++)
        {
            SprBlastability choice = BlastChoices[b];
            RadioButton radio = new() { Text = choice.ToString(), AutoSize = false, Width = 90, Height = 26, TextAlign = ContentAlignment.MiddleLeft };
            radio.CheckedChanged += (_, _) => OnBlastRadioChanged(choice, radio);
            // A radio that already shows the resolved demand raises no CheckedChanged when clicked: a click still means "use this directly".
            radio.Click += (_, _) => OnBlastRadioChanged(choice, radio);
            _blastRadios[b] = radio;
            blastRow.Controls.Add(radio);
        }

        _overrideRow.Controls.Add(_overrideReason);
        _overrideRow.Controls.Add(_overrideLabel);
        _overrideRow.Height = Math.Max(_overrideReason.PreferredHeight, Font.Height + 8) + _overrideRow.Padding.Vertical;
        _overrideLabel.Width = TextRenderer.MeasureText(_overrideLabel.Text, Font).Width + 16;
        _overrideReason.TextChanged += (_, _) => { if (_loaded) UpdateResolved(); };
        UpdateBlastLabel();

        // -- Advanced expander (collapsed by default) ----------------------------------------
        _advancedToggle.FlatAppearance.BorderColor = UiPalette.Border;
        _advancedToggle.CheckedChanged += (_, _) =>
        {
            _advancedPanel.Visible = _advancedToggle.Checked;
            _advancedToggle.Text = _advancedToggle.Checked ? "  Advanced logging  -  hide  ▴" : "  Advanced logging  (resolve the class from Q or RMR)  ▾";
            FitAdvanced();
        };

        TabPage qTab = new("Q") { Padding = new Padding(10, 6, 10, 4) };
        qTab.Controls.Add(BuildQTab());
        TabPage rmrTab = new("RMR") { Padding = new Padding(10), AutoScroll = true };
        rmrTab.Controls.Add(BuildRmrTab());
        _tabs.TabPages.Add(qTab);
        _tabs.TabPages.Add(rmrTab);
        _advancedPanel.Controls.Add(_tabs);

        FlowLayoutPanel actions = new() { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
        Button cancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 82 };
        Button ok = new() { Text = "Apply", Width = 96 };
        ok.Click += (_, _) => AcceptSelection();
        actions.Controls.Add(cancel);
        actions.Controls.Add(ok);

        _logging.SetValues(source.RQD > 0 ? source.RQD : 65, source.Jn > 0 ? source.Jn : 6, source.Jr > 0 ? source.Jr : 2,
            source.Ja > 0 ? source.Ja : 2, source.Jw > 0 ? source.Jw : 1, source.SRF > 0 ? source.SRF : 2.5);
        _rmr.Value = (decimal)Math.Clamp(source.RMR, 0, 100);

        _logging.ValuesChanged += (_, _) => RecalculateQ();
        _rmr.ValueChanged += (_, _) => RecalculateRmr();

        int selected = source.RockMassQualityClass is >= 1 and <= 6 ? source.RockMassQualityClass : BlastabilityMapper.ResolveRockClass(source);
        _basis = source.RockMassQualityBasis is RockBasis.Q or RockBasis.Rmr or RockBasis.Direct or RockBasis.Blastability ? source.RockMassQualityBasis : "";
        if (_basis == RockBasis.Blastability) SetBlastChoiceProgrammatically(source.SprClass);
        if (_basis == RockBasis.Direct)
        {
            _overrideRow.Visible = true;
            _overrideReason.Text = source.RockMassQualityOverrideReason;
        }
        if (_basis is RockBasis.Q or RockBasis.Rmr)
        {
            _advancedToggle.Checked = true;
            _advancedPanel.Visible = true;
        }

        Controls.Add(_advancedPanel);
        Controls.Add(_advancedToggle);
        Controls.Add(_overrideRow);
        Controls.Add(sourceRow);
        Controls.Add(blastRow);
        Controls.Add(cardStrip);
        Controls.Add(_designUses);
        Controls.Add(_resolvedGrid);
        Controls.Add(_resolved);
        Controls.Add(actions);
        AcceptButton = ok;
        CancelButton = cancel;
        EngineeringDialogStyle.Apply(this, "Rock mass quality",
            "Pick the governing Class I-VI directly, or open Advanced logging to resolve it from Q or RMR. " +
            "The resolved class sets the DoED powder-factor basis and charge-demand class.", ok);
        _initializing = true;
        RecalculateQ();
        RecalculateRmr();
        _initializing = false;
        if (selected is >= 1 and <= 6 && _basis != RockBasis.Blastability) SetClassProgrammatically(selected);
        UpdateResolved();
    }

    public DesignInput Result { get; }

    private Control BuildQTab()
    {
        // The grid, formula read-out (with the three quotients) and the log-scale class bar come from QLoggingPanel.
        // Q value and the class Q range share one line (value left, range right) so the whole tab fits at 150 % without a scrollbar.
        Panel root = new() { Dock = DockStyle.Fill, AutoScroll = true };
        Panel qLine = new() { Dock = DockStyle.Top, Height = _qValue.Height };
        _qValue.Dock = DockStyle.Fill;
        _qEquivalent.Dock = DockStyle.Right;
        _qEquivalent.AutoSize = true;
        _qEquivalent.TextAlign = ContentAlignment.MiddleRight;
        qLine.Controls.Add(_qValue);
        qLine.Controls.Add(_qEquivalent);
        root.Controls.Add(qLine);
        root.Controls.Add(_logging);
        return root;
    }

    private Control BuildRmrTab()
    {
        TableLayoutPanel root = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        FlowLayoutPanel row = new() { Dock = DockStyle.Top, Height = 40, Padding = new Padding(0, 8, 0, 4) };
        row.Controls.Add(new Label { Text = "Measured RMR (0-100)", Width = 150, Height = 25, TextAlign = ContentAlignment.MiddleLeft });
        row.Controls.Add(_rmr);
        root.Controls.Add(row, 0, 0);
        Label rmrClass = new() { Dock = DockStyle.Top, Height = 26, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
        rmrClass.Name = "rmrClassLabel";
        root.Controls.Add(rmrClass, 0, 1);
        root.Controls.Add(_rmrEquivalent, 0, 2);
        // ENG-10 (2026-09-26): six-rating RMR89 breakdown from Rmr89Catalog (Bieniawski 1989 as
        // reproduced in Sandvik Rock Excavation Handbook Table 2.5.-1, p.52). Picking a band in any
        // component writes the summed RMR into the measured-RMR box; a directly typed total still
        // works and is not overwritten until a component is changed.
        TableLayoutPanel components = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        components.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
        components.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        List<ComboBox> pickers = [];
        foreach (Rmr89Catalog.Parameter parameter in Rmr89Catalog.All)
        {
            int r = components.RowCount++;
            components.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            components.Controls.Add(new Label { Text = parameter.Name, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 8.25f) }, 0, r);
            ComboBox combo = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 8.25f) };
            foreach (Rmr89Catalog.Band band in parameter.Bands) combo.Items.Add($"{band.Label}  ({band.Rating:+0;-0;0})");
            combo.SelectedIndex = parameter.Bands.Count / 2;
            components.Controls.Add(combo, 1, r);
            pickers.Add(combo);
        }
        _rmrComponentPickers = pickers;
        foreach (ComboBox combo in pickers)
            combo.SelectedIndexChanged += (_, _) =>
                _rmr.Value = Rmr89Catalog.Total([.. pickers.Select(p => p.SelectedIndex)]);
        root.RowCount = 5;
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(components, 0, 4);
        Label note = new()
        {
            Dock = DockStyle.Top, Height = 34, ForeColor = Color.FromArgb(110, 116, 124), Font = new Font("Segoe UI", 7.5f),
            Text = "Enter the total RMR89 directly, or pick the six component ratings below to build it (" + Rmr89Catalog.Citation + ")."
        };
        root.Controls.Add(note, 0, 3);
        return root;
    }

    private void RecalculateQ()
    {
        double q = LoggedQ();
        if (q <= 0)
        {
            _qValue.Text = "Q = (enter all six values)";
            _qEquivalent.Text = "";
            return;
        }
        int cls = BlastabilityMapper.RockClassFromQ(q);
        _qValue.Text = $"Q = {q:0.###}  ->  {BlastabilityMapper.DescribeRockClass(cls)}";
        _qEquivalent.Text = "";
        if (_initializing) return;
        SetClassProgrammatically(cls);
        _basis = RockBasis.Q;
        _overrideRow.Visible = false;
        UpdateResolved();
    }

    private void RecalculateRmr()
    {
        if (_rmr.Value <= 0)
        {
            SetSiblingLabel("RMR", "rmrClassLabel", "");
            return;
        }
        int cls = BlastabilityMapper.RockClassFromRmr((double)_rmr.Value);
        SetSiblingLabel("RMR", "rmrClassLabel", $"RMR {_rmr.Value:0} -> {BlastabilityMapper.DescribeRockClass(cls)}");
        if (_initializing) return;
        SetClassProgrammatically(cls);
        _basis = RockBasis.Rmr;
        _overrideRow.Visible = false;
        UpdateResolved();
    }

    private void SetSiblingLabel(string tabName, string controlName, string text)
    {
        foreach (Control page in _tabs.TabPages.Cast<TabPage>().Where(p => p.Text == tabName))
        {
            Control? label = FindByName(page, controlName);
            if (label is Label l) l.Text = text;
        }
    }

    private static Control? FindByName(Control root, string name)
    {
        foreach (Control child in root.Controls)
        {
            if (child.Name == name) return child;
            Control? found = FindByName(child, name);
            if (found is not null) return found;
        }
        return null;
    }

    private void SetClassProgrammatically(int cls)
    {
        if (cls is < 1 or > 6) return;
        _settingClassProgrammatically = true;
        SelectCard(cls);
        _settingClassProgrammatically = false;
    }

    private void SelectCard(int cls)
    {
        for (int i = 0; i < 6; i++)
        {
            bool on = i + 1 == cls;
            _classCards[i].FlatAppearance.BorderColor = on ? CardBorderSelected : CardBorder;
            _classCards[i].FlatAppearance.BorderSize = on ? 2 : 1;
            _classCards[i].BackColor = on ? CardFillSelected : SystemColors.Control;
        }
    }

    private void OnClassCardClicked(int cls)
    {
        SelectCard(cls);
        if (_settingClassProgrammatically) { UpdateResolved(); return; }
        _basis = RockBasis.Direct;
        _overrideRow.Visible = true;
        UpdateResolved();
    }

    private void OnBlastRadioChanged(SprBlastability choice, RadioButton radio)
    {
        if (_settingBlastProgrammatically || !radio.Checked) return;
        if (_basis == RockBasis.Blastability && _blastChoice == choice) return;
        _blastChoice = choice;
        _basis = RockBasis.Blastability;
        SelectCard(0); // no rock class card is highlighted: the design no longer uses one
        _overrideRow.Visible = false;
        UpdateResolved();
    }

    private void SetBlastChoiceProgrammatically(SprBlastability choice)
    {
        _blastChoice = choice;
        _settingBlastProgrammatically = true;
        for (int b = 0; b < 3; b++) _blastRadios[b].Checked = BlastChoices[b] == choice;
        _settingBlastProgrammatically = false;
    }

    private void AcceptSelection()
    {
        int cls = SelectedClass();
        if (cls == 0 && _basis != RockBasis.Blastability)
        {
            MessageBox.Show(this, "Select a Class I-VI card, or resolve it from the Q or RMR tab.", "Rock Mass Quality", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (_basis == RockBasis.Direct && string.IsNullOrWhiteSpace(_overrideReason.Text))
        {
            MessageBox.Show(this, "A direct class override requires a recorded reason.", "Rock Mass Quality", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        // ENG-28: a card picked while the basis was still blank (an old file) is a direct class choice.
        if (_basis == "") _basis = RockBasis.Direct;
        Result.RockMassQualityClass = cls; // 0 when the blastability class was chosen directly
        Result.RockMassQualityConfirmed = true;
        Result.RockMassQualityBasis = _basis;
        Result.RockMassQualityOverrideReason = _basis == RockBasis.Direct ? _overrideReason.Text.Trim() : "";
        Result.RQD = _logging.RqdValue;
        Result.Jn = _logging.JnValue;
        Result.Jr = _logging.JrValue;
        Result.Ja = _logging.JaValue;
        Result.Jw = _logging.JwValue;
        Result.SRF = _logging.SrfValue;
        Result.QValue = BlastabilityMapper.ComputeQ(Result.RQD, Result.Jn, Result.Jr, Result.Ja, Result.Jw, Result.SRF);
        Result.RMR = (double)_rmr.Value;
        Result.SprClass = _basis == RockBasis.Blastability ? _blastChoice : BlastabilityMapper.ChargeDemandFromRockClass(cls);
        DialogResult = DialogResult.OK;
    }

    private int Px(int logical) => (int)Math.Ceiling(logical * DeviceDpi / 96f);

    private void UpdateResolved()
    {
        int cls = SelectedClass();
        _classSource.Text = _basis switch
        {
            RockBasis.Q => "Governing basis: Q tab",
            RockBasis.Rmr => "Governing basis: RMR tab",
            RockBasis.Direct => "Governing basis: direct class selection",
            RockBasis.Blastability => "Governing basis: blastability class chosen directly",
            _ => ""
        };
        UpdateDesignUses(cls);
        // The radios always show the charge demand in force. When a class, Q or RMR governs, the radio is only a read-out
        // of that demand (the basis is unchanged); clicking one makes the blastability choice the governing basis.
        ReflectDemandInRadios(cls);
        UpdateBlastLabel();
        if (_basis == RockBasis.Blastability)
        {
            _resolved.ForeColor = UiPalette.Text;
            _resolved.Text = $"Charge demand: {_blastChoice} (chosen directly).\nRock class, Q and RMR are not used to set it; the design warns if they disagree with this choice.";
            (double cDirect, string cBasisDirect) = DesignRockConstant(0, _blastChoice);
            SetResolvedRows(
            [
                ("Charge demand", _blastChoice.ToString(), "-", "Blastability class chosen directly (ENG-28)"),
                ("Rock constant c", N(cDirect), "kg/m\u00B3", cBasisDirect)
            ]);
            ResizeResolvedBand();
            RefitIfExpanded();
            return;
        }
        if (cls == 0)
        {
            _resolved.Text = "Select a Class I-VI card, or resolve it from the Q or RMR tab.";
            SetResolvedRows([]);
            ResizeResolvedBand();
            RefitIfExpanded();
            return;
        }
        SprBlastability demand = BlastabilityMapper.ChargeDemandFromRockClass(cls);
        // The constant the design will actually use (same resolver as the engine and the Design Basis panel).
        (double c, string cBasis) = DesignRockConstant(cls, demand);
        double area = 0;
        try { area = GeometryCalculator.Compute(Result).Area; } catch { }
        int doedClass = BlastabilityMapper.DoedPowderFactorClass(cls);
        double powderFactor = area > 0 ? DoedPowderFactorCatalog.EstimateByRockClass(area, demand, doedClass) : 0;
        string overrideNote = _basis == RockBasis.Direct && !string.IsNullOrWhiteSpace(_overrideReason.Text) ? $"  [Override: {_overrideReason.Text.Trim()}]" : "";
        _resolved.ForeColor = cls == 6 ? Color.FromArgb(165, 70, 25) : UiPalette.Text;
        _resolved.Text = $"{BlastabilityMapper.DescribeRockClass(cls)}\n" +
            $"Charge demand: {demand} | Rock constant c: {c:0.###} | PF target: {(powderFactor > 0 ? powderFactor.ToString("0.###") : "-")} kg/m\u00B3\n" +
            $"Source: DoED Nepal Table 6-9, Class {Roman(doedClass)}" +
            (cls == 6 ? " fallback; senior review required." : ".") + overrideNote;
        ResizeResolvedBand();
        string basisText = _basis switch { RockBasis.Q => "From logged Q", RockBasis.Rmr => "From logged RMR", RockBasis.Direct => "Direct class selection (override)", _ => "Class card" };
        List<(string, string, string, string)> rows =
        [
            ("Rock class", $"Class {Roman(cls)}", "-", basisText),
            ("Charge demand", demand.ToString(), "-", "Class to charge-demand mapping (BlastabilityMapper)"),
            ("DoED class (record only)", $"Class {Roman(doedClass)}", "-", "DoED Nepal Table 6-9 powder-factor class; recorded, not a design input"),
        ];
        double q = LoggedQ();
        bool rmrEntered = _rmr.Value > 0;
        if (rmrEntered) rows.Add(("RMR (logged)", _rmr.Value.ToString("0"), "-", "RMR89 as entered on the RMR tab"));
        if (q > 0)
        {
            double rmrFromQ = 9.0 * Math.Log(Math.Max(0.01, q)) + 44.0;
            rows.Add(("RMR from Q (cross-check)", rmrFromQ.ToString("0"), "-",
                rmrEntered ? "RMR = 9 ln Q + 44; cross-check only, the logged RMR governs c" : "RMR = 9 ln Q + 44; used for c because no RMR is entered"));
        }
        rows.Add(("Rock constant c", N(c), "kg/m\u00B3", cBasis));
        if (powderFactor > 0) rows.Add(("PF target", N(powderFactor), "kg/m\u00B3", $"DoED Nepal Table 6-9, Class {Roman(doedClass)}"));
        SetResolvedRows(rows);
        // Also fill Q range / RMR range hints for the tab not currently governing.
        _qEquivalent.Text = _basis == RockBasis.Q ? "" : $"Q range for Class {Roman(cls)}: {QRanges[cls - 1]}";
        _rmrEquivalent.Text = _basis == RockBasis.Rmr ? "" : $"RMR range for Class {Roman(cls)}: {RmrRanges[cls - 1]}";
        RefitIfExpanded();
    }

    /// <summary>
    /// The rock constant c exactly as the engine will resolve it: the dialog's pending choices are applied to a copy of the
    /// design input (as <see cref="AcceptSelection"/> would) and passed to the public geology normalizer, which uses the
    /// same resolver as the Holmberg/NTNU engines. Returns c and a plain-language basis. Nothing is re-derived here.
    /// </summary>
    private (double C, string Basis) DesignRockConstant(int cls, SprBlastability demand)
    {
        DesignInput d = DesignInputClone.From(Result);
        d.RQD = _logging.RqdValue; d.Jn = _logging.JnValue; d.Jr = _logging.JrValue; d.Ja = _logging.JaValue; d.Jw = _logging.JwValue; d.SRF = _logging.SrfValue;
        d.QValue = LoggedQ();
        d.RMR = (double)_rmr.Value;
        d.RockMassQualityClass = _basis == RockBasis.Blastability ? 0 : cls;
        d.RockMassQualityBasis = _basis;
        d.SprClass = _basis == RockBasis.Blastability ? _blastChoice : demand;
        double c = 0;
        try { c = GeologyNormalizer.Normalize(d).RockConstantC ?? 0; } catch { }

        const string limits = "limited to 0.2 - 1.0 (Lee et al. 2002)";
        string basis;
        if (d.RMR > 0)
        {
            basis = $"From RMR {d.RMR:0.#}: c = 0.00573 x RMR + 0.057, {limits}";
            if (d.QValue > 0) basis += "; RMR governs over Q";
            int cClass = BlastabilityMapper.RockClassFromRmr(d.RMR);
            if (cls > 0 && Math.Abs(cClass - cls) > 1) basis += $". Note: this RMR is class {Roman(cClass)}, the charge demand follows class {Roman(cls)}";
        }
        else if (d.QValue > 0)
            basis = $"From Q {d.QValue:0.###} via RMR = 9 ln Q + 44 = {9.0 * Math.Log(d.QValue) + 44.0:0.#}: c = 0.00573 x RMR + 0.057, {limits}";
        else if (d.RockMassQualityClass is >= 1 and <= 6)
            basis = $"Class {Roman(d.RockMassQualityClass)} fallback ({demand} charge demand): fixed c by demand class (no RMR or Q entered)";
        else if (d.RockMassQualityBasis == RockBasis.Blastability)
            basis = $"Blastability class {d.SprClass} chosen directly: fixed c by demand class (no RMR or Q entered)";
        else
            basis = $"Rock-type default for {d.RockType} (enter RMR or Q to replace it)";
        return (c, basis);
    }

    /// <summary>Checks the radio for the charge demand in force without touching the governing basis.</summary>
    private void ReflectDemandInRadios(int cls)
    {
        if (_basis == RockBasis.Blastability) return; // already bound to the chosen class
        SprBlastability? shown = cls > 0 ? BlastabilityMapper.ChargeDemandFromRockClass(cls) : null;
        _settingBlastProgrammatically = true;
        for (int b = 0; b < 3; b++) _blastRadios[b].Checked = shown == BlastChoices[b];
        _settingBlastProgrammatically = false;
    }

    private void UpdateBlastLabel()
    {
        _blastLabel.Text = _basis == RockBasis.Blastability
            ? "Blastability class (chosen directly):"
            : "Charge demand from the class above (click to set it directly):";
        _blastLabel.Width = TextRenderer.MeasureText(_blastLabel.Text, _blastLabel.Font).Width + Px(8);
    }

    /// <summary>Re-fits the dialog when the resolved block changed height while the Advanced section is open.</summary>
    private void RefitIfExpanded()
    {
        if (_loaded && _advancedToggle.Checked) FitAdvanced();
    }

    /// <summary>
    /// Sizes the dialog to its content: nothing empty while Advanced logging is collapsed, and room for the whole Q grid
    /// (6 rows), formula read-out and scale bar when it is open. Heights come from Font.Height / DeviceDpi, and the result
    /// is clamped to the screen working area by <see cref="DialogHeightFit"/> (the tab then scrolls instead).
    /// </summary>
    private void FitAdvanced()
    {
        if (!_loaded || _fitting || _advancedPanel.Parent is not { } host) return;
        _fitting = true;
        try
        {
            // The summary band repeats what the Resolved design value grid already lists (class, charge demand, c, PF, source).
            // With Advanced logging open the dialog runs into the screen height at 150 %, so the band gives its room to the Q tab.
            _resolved.Visible = !_advancedToggle.Checked;
            if (!_advancedToggle.Checked) { DialogHeightFit.SetFreeHeight(this, host, 0); return; }
            PerformLayout();
            TabPage q = _tabs.TabPages[0];
            int chrome = Math.Max(0, _tabs.Height - q.ClientSize.Height);
            int needed = chrome + q.Padding.Vertical + (_qValue.Parent?.Height ?? _qValue.Height) + _logging.PreferredTotalHeight
                + _advancedPanel.Padding.Vertical + Px(6);
            int extra = Math.Max(0, DialogHeightFit.FreeHeight(host) - _advancedPanel.Height); // margins around the Fill panel
            DialogHeightFit.SetFreeHeight(this, host, needed + extra);
        }
        finally { _fitting = false; }
    }

    /// <summary>Rebuilds the read-only Resolved design value grid (Value | Unit | Basis) with columns sized to their text.</summary>
    private void SetResolvedRows(IReadOnlyList<(string Parameter, string Value, string Unit, string Basis)> rows)
    {
        TableLayoutPanel grid = _resolvedGrid;
        grid.SuspendLayout();
        foreach (Control old in grid.Controls.Cast<Control>().ToList()) { grid.Controls.Remove(old); old.Dispose(); }
        grid.RowStyles.Clear();
        grid.ColumnStyles.Clear();
        string[] heads = ["Resolved design value", "Value", "Unit", "Basis"];
        int pad = Px(14);
        int w0 = Math.Max(TextRenderer.MeasureText(heads[0], _headFont).Width, rows.Count == 0 ? 0 : rows.Max(r => TextRenderer.MeasureText(r.Parameter, Font).Width)) + pad;
        int w1 = Math.Max(TextRenderer.MeasureText(heads[1], _headFont).Width, rows.Count == 0 ? 0 : rows.Max(r => TextRenderer.MeasureText(r.Value, _boldFont).Width)) + pad;
        int w2 = Math.Max(TextRenderer.MeasureText(heads[2], _headFont).Width, rows.Count == 0 ? 0 : rows.Max(r => TextRenderer.MeasureText(r.Unit, Font).Width)) + pad;
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, w0));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, w1));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, w2));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        int rowH = Font.Height + Px(6);
        grid.RowCount = rows.Count + 1;
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, rowH));
        for (int c = 0; c < 4; c++)
            grid.Controls.Add(new Label { Text = heads[c], Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = _headFont, BackColor = Color.FromArgb(238, 241, 244), Margin = Padding.Empty, UseMnemonic = false }, c, 0);
        for (int r = 0; r < rows.Count; r++)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, rowH));
            string[] cells = [rows[r].Parameter, rows[r].Value, rows[r].Unit, rows[r].Basis];
            for (int c = 0; c < 4; c++)
            {
                Label cell = new()
                {
                    Text = cells[c], Dock = DockStyle.Fill, AutoEllipsis = true, Margin = Padding.Empty, UseMnemonic = false,
                    TextAlign = c == 1 ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft,
                    ForeColor = c == 0 ? UiPalette.Text : UiPalette.MutedText,
                    Font = c == 1 ? _boldFont : Font
                };
                if (c == 3) _tips.SetToolTip(cell, cells[c]);
                grid.Controls.Add(cell, c, r + 1);
            }
        }
        // Explicit height (rows + the 1 px cell borders): no AutoSize table that could collapse or lag a layout pass.
        grid.Height = (rows.Count + 1) * rowH + rows.Count + 2 + grid.Padding.Vertical;
        grid.ResumeLayout(true);
    }

    /// <summary>ENG-28: the one line that always says which input drives the design and what charge demand it gives.</summary>
    private void UpdateDesignUses(int cls)
    {
        double q = LoggedQ();
        _designUses.Text = _basis switch
        {
            RockBasis.Blastability => $"Design uses: blastability class {_blastChoice} -> charge demand {_blastChoice}",
            RockBasis.Q when q > 0 => $"Design uses: Q = {q:0.###} (class {Roman(cls)}) -> charge demand {BlastabilityMapper.ChargeDemandFromRockClass(cls)}",
            RockBasis.Rmr => $"Design uses: RMR = {_rmr.Value:0} (class {Roman(cls)}) -> charge demand {BlastabilityMapper.ChargeDemandFromRockClass(cls)}",
            RockBasis.Direct when cls > 0 => $"Design uses: rock class {Roman(cls)} -> charge demand {BlastabilityMapper.ChargeDemandFromRockClass(cls)}",
            _ when cls > 0 => $"Design uses: rock class {Roman(cls)} (no basis chosen yet) -> charge demand {BlastabilityMapper.ChargeDemandFromRockClass(cls)}",
            _ => "Design uses: nothing chosen yet - pick a class, log Q or RMR, or choose Good / Medium / Poor"
        };
    }

    /// <summary>
    /// _resolved is a Dock=Bottom band with a fixed Height=72 chosen for the shortest case (no
    /// override note). Once an override reason is appended, or on a narrower/scaled layout, the
    /// three-line text wraps past that and the last line (the "Source: DoED..." citation) was
    /// silently clipped - found via --screenshot-input-dialogs (04_rock_mass_quality,
    /// 2026-09-23). Measure the actual wrapped height at the label's real width and grow the
    /// band to fit, the same approach CreateInfoBand uses for other dialogs' note bands.
    /// </summary>
    private void ResizeResolvedBand()
    {
        int width = Math.Max(200, _resolved.Width > 0 ? _resolved.Width : ClientSize.Width - 24);
        // GDI measure at the label's own font and DPI (a 96-dpi probe bitmap under-measures at 150 %).
        Size measured = TextRenderer.MeasureText(_resolved.Text, _resolved.Font, new Size(width - _resolved.Padding.Horizontal, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
        _resolved.Height = Math.Max(Px(48), measured.Height + _resolved.Padding.Vertical + Px(2));
    }

    private int SelectedClass()
    {
        for (int i = 0; i < 6; i++)
            if (_classCards[i].FlatAppearance.BorderColor == CardBorderSelected && _classCards[i].Tag is int cls)
                return cls;
        return 0;
    }

    private static string Roman(int value) => value switch { 1 => "I", 2 => "II", 3 => "III", 4 => "IV", 5 => "V", 6 => "VI", _ => "-" };
    private double LoggedQ() => BlastabilityMapper.ComputeQ(_logging.RqdValue, _logging.JnValue, _logging.JrValue, _logging.JaValue, _logging.JwValue, _logging.SrfValue);
    private static string N(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}
