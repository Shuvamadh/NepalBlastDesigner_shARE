namespace NepalBlastDesigner.UI;

public sealed class DrillingExplosiveWorkflowDialog : Form
{
    private readonly Func<string> _statusProvider;
    private readonly TextBox _statusBox = new();

    public DrillingExplosiveWorkflowDialog(
        Action openDrilling,
        Action openExplosives,
        Action openCharging,
        Action openFiring,
        Func<string> statusProvider)
    {
        _statusProvider = statusProvider;
        Text = "Drilling and Charging Basis";
        Width = 760;
        Height = 600;
        MinimumSize = new Size(700, 540);
        StartPosition = FormStartPosition.CenterParent;

        TableLayoutPanel root = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(8)
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 230));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        Controls.Add(root);

        TableLayoutPanel actions = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            Padding = new Padding(0, 4, 0, 4)
        };
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        actions.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        actions.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        root.Controls.Add(actions, 0, 0);

        actions.Controls.Add(ActionButton("1  Drilling and Cut", "Rig, hole diameters, advance, accuracy and cut geometry", openDrilling), 0, 0);
        actions.Controls.Add(ActionButton("2  Round Explosive", "One product, verified datasheet values and wet-hole suitability", openExplosives), 1, 0);
        actions.Controls.Add(ActionButton("3  Charging Adjustments", "Zone quantity multipliers; the explosive product remains unchanged", openCharging), 0, 1);
        actions.Controls.Add(ActionButton("4  Initiation and Vibration", "Delay family, charge per delay and site PPV parameters", openFiring), 1, 1);

        GroupBox statusGroup = new()
        {
            Text = "Current drilling, charging and firing basis",
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 8, 10, 10)
        };
        _statusBox.Dock = DockStyle.Fill;
        _statusBox.Multiline = true;
        _statusBox.ReadOnly = true;
        _statusBox.ScrollBars = ScrollBars.Vertical;
        _statusBox.BorderStyle = BorderStyle.FixedSingle;
        _statusBox.BackColor = Color.White;
        _statusBox.Font = new Font("Segoe UI", 9);
        statusGroup.Controls.Add(_statusBox);
        root.Controls.Add(statusGroup, 0, 1);

        FlowLayoutPanel footer = new()
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 8, 0, 0)
        };
        Button close = new() { Text = "Done", Width = 96, DialogResult = DialogResult.OK };
        Button refresh = new() { Text = "Refresh", Width = 88 };
        refresh.Click += (_, _) => RefreshStatus();
        footer.Controls.Add(close);
        footer.Controls.Add(refresh);
        root.Controls.Add(footer, 0, 2);
        AcceptButton = close;
        CancelButton = close;
        EngineeringDialogStyle.Apply(this, "Drilling and charging basis",
            "Complete the four input groups in order. One explosive product applies to the full round; the charging model varies only quantity and stemming by hole zone.", close);
        RefreshStatus();
    }

    private Button ActionButton(string title, string description, Action action)
    {
        Button button = new()
        {
            Dock = DockStyle.Fill,
            Text = $"{title}\r\n{description}",
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(12),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9f)
        };
        button.Click += (_, _) =>
        {
            action();
            RefreshStatus();
        };
        return button;
    }

    private void RefreshStatus()
    {
        _statusBox.Text = _statusProvider().Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
    }
}
