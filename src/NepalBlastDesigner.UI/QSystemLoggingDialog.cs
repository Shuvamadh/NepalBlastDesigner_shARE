using System.Globalization;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.UI;

/// <summary>
/// Optional Q-value estimation from tunnel face logging (Barton Q-system).
/// Q = (RQD/Jn) * (Jr/Ja) * (Jw/SRF). The result maps to the blastability class used by
/// the design engines. All six inputs have field-friendly hints; nothing here is mandatory -
/// users who skip this simply pick a general class in the wizard.
/// </summary>
public sealed class QSystemLoggingDialog : Form
{
    private readonly TextBox _rqd = new();
    private readonly TextBox _jn = new();
    private readonly TextBox _jr = new();
    private readonly TextBox _ja = new();
    private readonly TextBox _jw = new();
    private readonly TextBox _srf = new();
    private readonly Label _qResult = new() { Dock = DockStyle.Top, Height = 30, Font = new Font("Segoe UI", 10, FontStyle.Bold) };
    private readonly Label _classResult = new() { Dock = DockStyle.Top, Height = 60 };
    private readonly Button _ok = new() { Text = "Use This Estimate", Width = 140, DialogResult = DialogResult.OK };
    private readonly Button _cancel = new() { Text = "Cancel", Width = 90, DialogResult = DialogResult.Cancel };

    public double Rqd { get; private set; }
    public double Jn { get; private set; }
    public double Jr { get; private set; }
    public double Ja { get; private set; }
    public double Jw { get; private set; }
    public double Srf { get; private set; }
    public double QValue { get; private set; }
    public SprBlastability MappedClass { get; private set; } = SprBlastability.Medium;

    public QSystemLoggingDialog(DesignInput seed)
    {
        Text = "Q-System Face Logging";
        Width = 720;
        Height = 610;
        MinimumSize = new Size(650, 540);
        StartPosition = FormStartPosition.CenterParent;
        AcceptButton = _ok;
        CancelButton = _cancel;

        TableLayoutPanel root = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(12) };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        Controls.Add(root);

        TableLayoutPanel grid = new() { Dock = DockStyle.Fill, ColumnCount = 3, AutoSize = true };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddRow(grid, "RQD (%)", _rqd, "Rock Quality Designation, 10-100. Crushed rock ~10, massive ~100.");
        AddRow(grid, "Jn (joint sets)", _jn, "0.5 massive ... 2 one set, 4 two sets, 9 three sets, 15+ crushed.");
        AddRow(grid, "Jr (roughness)", _jr, "4 discontinuous, 3 rough undulating, 2 smooth undulating, 1 smooth planar, 0.5 slickensided.");
        AddRow(grid, "Ja (alteration)", _ja, "0.75-1 unaltered, 2 slightly altered, 4 clay coatings, 8+ thick clay fillings.");
        AddRow(grid, "Jw (water)", _jw, "1 dry, 0.66 medium inflow, 0.5 large inflow, 0.33 exceptional inflow.");
        AddRow(grid, "SRF (stress)", _srf, "1 medium stress, 2.5 low stress near surface, 5-10 squeezing/weakness zones.");
        root.Controls.Add(grid, 0, 0);

        Panel result = new() { Dock = DockStyle.Fill };
        result.Controls.Add(_classResult);
        result.Controls.Add(_qResult);
        root.Controls.Add(result, 0, 1);

        FlowLayoutPanel buttons = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        buttons.Controls.Add(_cancel);
        buttons.Controls.Add(_ok);
        root.Controls.Add(buttons, 0, 2);

        _rqd.Text = N(seed.RQD > 0 ? seed.RQD : 65);
        _jn.Text = N(seed.Jn > 0 ? seed.Jn : 6);
        _jr.Text = N(seed.Jr > 0 ? seed.Jr : 2);
        _ja.Text = N(seed.Ja > 0 ? seed.Ja : 2);
        _jw.Text = N(seed.Jw > 0 ? seed.Jw : 1);
        _srf.Text = N(seed.SRF > 0 ? seed.SRF : 2.5);

        foreach (TextBox box in new[] { _rqd, _jn, _jr, _ja, _jw, _srf })
        {
            box.TextChanged += (_, _) => Recalculate();
        }
        EngineeringDialogStyle.Apply(this, "Q-system face logging",
            "Enter the six Barton Q-system terms from face mapping. The result updates rock-mass quality and blastability guidance; it does not silently approve the blast design.", _ok);
        Recalculate();
    }

    private void Recalculate()
    {
        Rqd = TryNum(_rqd);
        Jn = TryNum(_jn);
        Jr = TryNum(_jr);
        Ja = TryNum(_ja);
        Jw = TryNum(_jw);
        Srf = TryNum(_srf);
        QValue = BlastabilityMapper.ComputeQ(Rqd, Jn, Jr, Ja, Jw, Srf);
        if (QValue <= 0)
        {
            _qResult.Text = "Q = (enter all six values)";
            _classResult.Text = "";
            _ok.Enabled = false;
            return;
        }
        MappedClass = BlastabilityMapper.FromQ(QValue);
        int rockClass = BlastabilityMapper.RockClassFromQ(QValue);
        _qResult.Text = $"Q = (RQD/Jn) x (Jr/Ja) x (Jw/SRF) = {QValue:0.###}";
        _classResult.Text = $"{BlastabilityMapper.DescribeRockClass(rockClass)} (DoED guideline Table 6-7)\n" +
                            $"{BlastabilityMapper.DescribeQClass(QValue)}\nMapped blastability class: {MappedClass}";
        _ok.Enabled = true;
    }

    private static void AddRow(TableLayoutPanel grid, string label, TextBox box, string hint)
    {
        int row = grid.RowCount++;
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        grid.Controls.Add(new Label { Text = label, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, row);
        box.Dock = DockStyle.Top;
        grid.Controls.Add(box, 1, row);
        grid.Controls.Add(new Label
        {
            Text = hint,
            Dock = DockStyle.Fill,
            ForeColor = Color.FromArgb(110, 116, 124),
            Font = new Font("Segoe UI", 8),
            TextAlign = ContentAlignment.MiddleLeft
        }, 2, row);
    }

    private static double TryNum(TextBox box) =>
        double.TryParse(box.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0;

    private static string N(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}
