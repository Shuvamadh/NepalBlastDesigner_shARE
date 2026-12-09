using System.Globalization;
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
    private readonly TextBox _overrideReason = new() { Dock = DockStyle.Fill, Visible = false };
    private readonly Label _overrideLabel = new() { Text = "Reason for override (required):", Dock = DockStyle.Left, Width = 190, Visible = false, TextAlign = ContentAlignment.MiddleLeft };

    // Q tab
    private readonly TextBox _rqd = new();
    private readonly TextBox _jn = new();
    private readonly TextBox _jr = new();
    private readonly TextBox _ja = new();
    private readonly TextBox _jw = new();
    private readonly TextBox _srf = new();
    private readonly Label _qValue = new() { Dock = DockStyle.Top, Height = 26, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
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
        Width = 780;
        Height = 760;
        MinimumSize = new Size(720, 600);
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9f);

        // -- Class cards (primary surface) -----------------------------------------------------
        FlowLayoutPanel cardStrip = new()
        {
            Dock = DockStyle.Top,
            Height = 336,
            Padding = new Padding(12, 8, 12, 4),
            WrapContents = true,
            AutoScroll = false
        };
        for (int i = 0; i < 6; i++)
        {
            int cls = i + 1;
            Button card = new()
            {
                Width = 232,
                Height = 100,
                Margin = new Padding(4),
                Tag = cls,
                FlatStyle = FlatStyle.Flat,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 8.25f),
                BackColor = SystemColors.Control,
                Text = $"Class {Roman(cls)}  -  {ClassShortNames[i]}\n\nQ  {QRanges[i]}\nRMR  {RmrRanges[i]}"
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
        blastRow.Controls.Add(new Label { Text = "Or choose the blastability class directly:", AutoSize = false, Width = 260, Height = 26, TextAlign = ContentAlignment.MiddleLeft });
        for (int b = 0; b < 3; b++)
        {
            SprBlastability choice = BlastChoices[b];
            RadioButton radio = new() { Text = choice.ToString(), AutoSize = false, Width = 90, Height = 26, TextAlign = ContentAlignment.MiddleLeft };
            radio.CheckedChanged += (_, _) => OnBlastRadioChanged(choice, radio);
            _blastRadios[b] = radio;
            blastRow.Controls.Add(radio);
        }

        FlowLayoutPanel overrideRow = new() { Dock = DockStyle.Top, Height = 30, Padding = new Padding(12, 0, 12, 4) };
        overrideRow.Controls.Add(_overrideLabel);
        _overrideReason.Width = 480;
        overrideRow.Controls.Add(_overrideReason);

        // -- Advanced expander (collapsed by default) ----------------------------------------
        _advancedToggle.FlatAppearance.BorderColor = UiPalette.Border;
        _advancedToggle.CheckedChanged += (_, _) =>
        {
            _advancedPanel.Visible = _advancedToggle.Checked;
            _advancedToggle.Text = _advancedToggle.Checked ? "  Advanced logging  -  hide  ▴" : "  Advanced logging  (resolve the class from Q or RMR)  ▾";
            Height = _advancedToggle.Checked ? 970 : 760;
        };

        TabPage qTab = new("Q") { Padding = new Padding(10) };
        qTab.Controls.Add(BuildQTab());
        TabPage rmrTab = new("RMR") { Padding = new Padding(10) };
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

        _rqd.Text = N(source.RQD > 0 ? source.RQD : 65);
        _jn.Text = N(source.Jn > 0 ? source.Jn : 6);
        _jr.Text = N(source.Jr > 0 ? source.Jr : 2);
        _ja.Text = N(source.Ja > 0 ? source.Ja : 2);
        _jw.Text = N(source.Jw > 0 ? source.Jw : 1);
        _srf.Text = N(source.SRF > 0 ? source.SRF : 2.5);
        _rmr.Value = (decimal)Math.Clamp(source.RMR, 0, 100);

        foreach (TextBox box in new[] { _rqd, _jn, _jr, _ja, _jw, _srf }) box.TextChanged += (_, _) => RecalculateQ();
        _rmr.ValueChanged += (_, _) => RecalculateRmr();

        int selected = source.RockMassQualityClass is >= 1 and <= 6 ? source.RockMassQualityClass : BlastabilityMapper.ResolveRockClass(source);
        _basis = source.RockMassQualityBasis is RockBasis.Q or RockBasis.Rmr or RockBasis.Direct or RockBasis.Blastability ? source.RockMassQualityBasis : "";
        if (_basis == RockBasis.Blastability) SetBlastChoiceProgrammatically(source.SprClass);
        if (_basis == RockBasis.Direct)
        {
            _overrideLabel.Visible = true;
            _overrideReason.Visible = true;
            _overrideReason.Text = source.RockMassQualityOverrideReason;
        }
        if (_basis is RockBasis.Q or RockBasis.Rmr)
        {
            _advancedToggle.Checked = true;
            _advancedPanel.Visible = true;
        }

        Controls.Add(_advancedPanel);
        Controls.Add(_advancedToggle);
        Controls.Add(overrideRow);
        Controls.Add(sourceRow);
        Controls.Add(blastRow);
        Controls.Add(cardStrip);
        Controls.Add(_designUses);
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
        TableLayoutPanel root = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));

        TableLayoutPanel grid = new() { Dock = DockStyle.Top, ColumnCount = 3, AutoSize = true };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddQRow(grid, "RQD (%)", _rqd, "Rock Quality Designation, 10-100. Crushed rock ~10, massive ~100.");
        AddQRow(grid, "Jn (joint sets)", _jn, "0.5 massive ... 2 one set, 4 two sets, 9 three sets, 15+ crushed.");
        AddQRow(grid, "Jr (roughness)", _jr, "4 discontinuous, 3 rough undulating, 2 smooth undulating, 1 smooth planar, 0.5 slickensided.");
        AddQRow(grid, "Ja (alteration)", _ja, "0.75-1 unaltered, 2 slightly altered, 4 clay coatings, 8+ thick clay fillings.");
        AddQRow(grid, "Jw (water)", _jw, "1 dry, 0.66 medium inflow, 0.5 large inflow, 0.33 exceptional inflow.");
        AddQRow(grid, "SRF (stress)", _srf, "1 medium stress, 2.5 low stress near surface, 5-10 squeezing/weakness zones.");
        root.Controls.Add(grid, 0, 0);
        root.Controls.Add(_qValue, 0, 1);
        root.Controls.Add(_qEquivalent, 0, 2);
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

    private static void AddQRow(TableLayoutPanel grid, string label, TextBox box, string hint)
    {
        int row = grid.RowCount++;
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        grid.Controls.Add(new Label { Text = label, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, row);
        box.Dock = DockStyle.Top;
        grid.Controls.Add(box, 1, row);
        grid.Controls.Add(new Label
        {
            Text = hint, Dock = DockStyle.Fill, ForeColor = Color.FromArgb(110, 116, 124),
            Font = new Font("Segoe UI", 7.8f), TextAlign = ContentAlignment.MiddleLeft
        }, 2, row);
    }

    private void RecalculateQ()
    {
        double q = BlastabilityMapper.ComputeQ(TryNum(_rqd), TryNum(_jn), TryNum(_jr), TryNum(_ja), TryNum(_jw), TryNum(_srf));
        if (q <= 0)
        {
            _qValue.Text = "Q = (enter all six values)";
            _qEquivalent.Text = "";
            return;
        }
        int cls = BlastabilityMapper.RockClassFromQ(q);
        _qValue.Text = $"Q = (RQD/Jn) x (Jr/Ja) x (Jw/SRF) = {q:0.###}  ->  {BlastabilityMapper.DescribeRockClass(cls)}";
        _qEquivalent.Text = "";
        if (_initializing) return;
        SetClassProgrammatically(cls);
        ClearBlastRadios();
        _basis = RockBasis.Q;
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
        ClearBlastRadios();
        _basis = RockBasis.Rmr;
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
        ClearBlastRadios();
        _overrideLabel.Visible = true;
        _overrideReason.Visible = true;
        UpdateResolved();
    }

    private void OnBlastRadioChanged(SprBlastability choice, RadioButton radio)
    {
        if (_settingBlastProgrammatically || !radio.Checked) return;
        _blastChoice = choice;
        _basis = RockBasis.Blastability;
        SelectCard(0); // no rock class card is highlighted: the design no longer uses one
        _overrideLabel.Visible = false;
        _overrideReason.Visible = false;
        UpdateResolved();
    }

    private void SetBlastChoiceProgrammatically(SprBlastability choice)
    {
        _blastChoice = choice;
        _settingBlastProgrammatically = true;
        for (int b = 0; b < 3; b++) _blastRadios[b].Checked = BlastChoices[b] == choice;
        _settingBlastProgrammatically = false;
    }

    private void ClearBlastRadios()
    {
        _settingBlastProgrammatically = true;
        foreach (RadioButton radio in _blastRadios) radio.Checked = false;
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
        Result.RQD = TryNum(_rqd);
        Result.Jn = TryNum(_jn);
        Result.Jr = TryNum(_jr);
        Result.Ja = TryNum(_ja);
        Result.Jw = TryNum(_jw);
        Result.SRF = TryNum(_srf);
        Result.QValue = BlastabilityMapper.ComputeQ(Result.RQD, Result.Jn, Result.Jr, Result.Ja, Result.Jw, Result.SRF);
        Result.RMR = (double)_rmr.Value;
        Result.SprClass = _basis == RockBasis.Blastability ? _blastChoice : BlastabilityMapper.ChargeDemandFromRockClass(cls);
        DialogResult = DialogResult.OK;
    }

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
        if (_basis == RockBasis.Blastability)
        {
            _resolved.ForeColor = UiPalette.Text;
            _resolved.Text = $"Charge demand: {_blastChoice} (chosen directly).\nRock class, Q and RMR are not used to set it; the design warns if they disagree with this choice.";
            ResizeResolvedBand();
            return;
        }
        if (cls == 0) { _resolved.Text = "Select a Class I-VI card, or resolve it from the Q or RMR tab."; return; }
        double rmr = _basis == RockBasis.Rmr ? (double)_rmr.Value
            : Result.QValue > 0 ? 9.0 * Math.Log(Math.Max(0.01, Result.QValue)) + 44.0
            : cls switch { 1 => 85, 2 => 70, 3 => 50, 4 => 30, 5 => 15, _ => 5 };
        double c = Math.Clamp(0.00573 * rmr + 0.057, 0.2, 1.0);
        SprBlastability demand = BlastabilityMapper.ChargeDemandFromRockClass(cls);
        double area = 0;
        try { area = GeometryCalculator.Compute(Result).Area; } catch { }
        int doedClass = BlastabilityMapper.DoedPowderFactorClass(cls);
        double powderFactor = area > 0 ? DoedPowderFactorCatalog.EstimateByRockClass(area, demand, doedClass) : 0;
        _resolved.ForeColor = cls == 6 ? Color.FromArgb(165, 70, 25) : UiPalette.Text;
        _resolved.Text = $"{BlastabilityMapper.DescribeRockClass(cls)}\n" +
            $"Charge demand: {demand} | Rock constant c: {c:0.###} | PF target: {(powderFactor > 0 ? powderFactor.ToString("0.###") : "-")} kg/m3\n" +
            $"Source: DoED Nepal Table 6-9, Class {Roman(doedClass)}" +
            (cls == 6 ? " fallback; senior review required." : ".") +
            (_basis == RockBasis.Direct ? $"  [Override: {_overrideReason.Text}]" : "");
        ResizeResolvedBand();
        // Also fill Q range / RMR range hints for the tab not currently governing.
        _qEquivalent.Text = _basis == RockBasis.Q ? "" : $"Q range for Class {Roman(cls)}: {QRanges[cls - 1]}";
        _rmrEquivalent.Text = _basis == RockBasis.Rmr ? "" : $"RMR range for Class {Roman(cls)}: {RmrRanges[cls - 1]}";
    }

    /// <summary>ENG-28: the one line that always says which input drives the design and what charge demand it gives.</summary>
    private void UpdateDesignUses(int cls)
    {
        double q = BlastabilityMapper.ComputeQ(TryNum(_rqd), TryNum(_jn), TryNum(_jr), TryNum(_ja), TryNum(_jw), TryNum(_srf));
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
        using Bitmap probe = new(1, 1);
        using Graphics g = Graphics.FromImage(probe);
        SizeF measured = g.MeasureString(_resolved.Text, _resolved.Font, width - _resolved.Padding.Horizontal, StringFormat.GenericTypographic);
        _resolved.Height = Math.Max(72, (int)Math.Ceiling(measured.Height) + _resolved.Padding.Vertical + 12);
    }

    private int SelectedClass()
    {
        for (int i = 0; i < 6; i++)
            if (_classCards[i].FlatAppearance.BorderColor == CardBorderSelected && _classCards[i].Tag is int cls)
                return cls;
        return 0;
    }

    private static string Roman(int value) => value switch { 1 => "I", 2 => "II", 3 => "III", 4 => "IV", 5 => "V", 6 => "VI", _ => "-" };
    private static double TryNum(TextBox box) =>
        double.TryParse(box.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0;
    private static string N(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}
