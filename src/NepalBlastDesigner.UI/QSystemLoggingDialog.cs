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
    private readonly QLoggingPanel _panel = new();
    private readonly Label _qResult = new() { Dock = DockStyle.Top, Height = 30, Font = new Font("Segoe UI", 10, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _classResult = new() { Dock = DockStyle.Top, Height = 60, AutoEllipsis = true };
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
        Width = 900; // the longest SRF rating description fits on one line
        Height = 560;
        MinimumSize = new Size(700, 300);
        StartPosition = FormStartPosition.CenterParent;
        AcceptButton = _ok;
        CancelButton = _cancel;

        // No empty band: the result sits directly under the scale bar and the dialog is sized to its content on
        // Load (after DPI scaling), measured from the laid-out bounds rather than a fixed pixel height.
        Panel content = new() { Dock = DockStyle.Fill, Padding = new Padding(12, 8, 12, 4) };
        _classResult.Padding = new Padding(2, 2, 0, 0);
        content.Controls.Add(_classResult);
        content.Controls.Add(_qResult);
        content.Controls.Add(_panel);

        FlowLayoutPanel buttons = new() { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
        buttons.Controls.Add(_ok);   // primary button on the right, as in every dialog
        buttons.Controls.Add(_cancel);
        Controls.Add(content);
        Controls.Add(buttons);
        Load += (_, _) =>
        {
            _qResult.Height = _qResult.Font.Height + 10;
            _classResult.Height = 3 * Font.Height + 10;
            DialogHeightFit.SetFreeHeight(this, content, 0);
            // The shared footer (Help / Cancel / OK) sits over the bottom of the content panel; grow the dialog until the
            // result text clears it (its last line was hidden behind the footer at both 100 % and 150 %).
            if (_ok.Parent?.Parent is { Parent: not null } footer && _classResult.Parent is { } holder)
            {
                int textBottom = PointToClient(holder.PointToScreen(new Point(0, _classResult.Bottom))).Y;
                int footerTop = PointToClient(footer.Parent.PointToScreen(new Point(0, footer.Top))).Y;
                if (textBottom > footerTop) Height += textBottom - footerTop + LogicalToDeviceUnits(4);
            }
        };

        _panel.SetValues(seed.RQD > 0 ? seed.RQD : 65, seed.Jn > 0 ? seed.Jn : 6, seed.Jr > 0 ? seed.Jr : 2,
            seed.Ja > 0 ? seed.Ja : 2, seed.Jw > 0 ? seed.Jw : 1, seed.SRF > 0 ? seed.SRF : 2.5);
        _panel.ValuesChanged += (_, _) => Recalculate();
        EngineeringDialogStyle.Apply(this, "Q-system face logging",
            "Enter the six Barton Q-system terms from face mapping. The result updates rock-mass quality and blastability guidance; it does not silently approve the blast design.", _ok);
        Recalculate();
    }

    private void Recalculate()
    {
        Rqd = _panel.RqdValue;
        Jn = _panel.JnValue;
        Jr = _panel.JrValue;
        Ja = _panel.JaValue;
        Jw = _panel.JwValue;
        Srf = _panel.SrfValue;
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
        _qResult.Text = $"Q = {QValue:0.###}";
        // Two lines: the third line was cut off at the bottom of the dialog at 150 %.
        _classResult.Text = $"{BlastabilityMapper.DescribeRockClass(rockClass)} (DoED guideline Table 6-7)\n" +
                            $"{BlastabilityMapper.DescribeQClass(QValue)}  ·  mapped blastability class: {MappedClass}";
        _ok.Enabled = true;
    }
}
