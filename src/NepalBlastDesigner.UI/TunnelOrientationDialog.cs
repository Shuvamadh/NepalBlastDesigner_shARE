using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.UI;

internal sealed class TunnelOrientationDialog : Form
{
    private readonly NumericUpDown _gradient = new() { DecimalPlaces = 3, Minimum = -30, Maximum = 30, Increment = 0.1m };
    private readonly NumericUpDown _azimuth = new() { DecimalPlaces = 2, Minimum = 0, Maximum = 359.99m, Increment = 1 };

    public TunnelOrientationDialog(DesignInput input)
    {
        Text = "Tunnel Orientation";
        Width = 520;
        Height = 330;
        MinimumSize = new Size(480, 300);
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9f);
        _gradient.Value = (decimal)Math.Clamp(input.GradientPercent, -30, 30);
        _azimuth.Value = (decimal)Math.Clamp(input.AzimuthDegrees, 0, 359.99);
        TableLayoutPanel table = new() { Dock = DockStyle.Top, Height = 100, ColumnCount = 2, Padding = new Padding(14) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        Add(table, "Gradient (%)", _gradient);
        Add(table, "Azimuth (degrees)", _azimuth);
        FlowLayoutPanel actions = new() { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
        Button cancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 82 };
        Button ok = new() { Text = "Apply", DialogResult = DialogResult.OK, Width = 96 };
        actions.Controls.Add(cancel);
        actions.Controls.Add(ok);
        Controls.Add(table);
        Controls.Add(actions);
        AcceptButton = ok;
        CancelButton = cancel;
        EngineeringDialogStyle.Apply(this, "Tunnel orientation",
            "Set the tunnel-axis azimuth and gradient used for project-coordinate schedules. These values do not move the shape-local blast face away from (0,0).", ok);
    }
    public double GradientPercent => (double)_gradient.Value;
    public double AzimuthDegrees => (double)_azimuth.Value;
    private static void Add(TableLayoutPanel table, string label, Control control) { int row = table.RowCount++; table.RowStyles.Add(new RowStyle(SizeType.Absolute, 32)); table.Controls.Add(new Label { Text = label, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, row); control.Dock = DockStyle.Fill; table.Controls.Add(control, 1, row); }
}
