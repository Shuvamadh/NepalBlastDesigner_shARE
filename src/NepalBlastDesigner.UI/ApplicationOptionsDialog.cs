namespace NepalBlastDesigner.UI;

internal sealed class ApplicationOptionsDialog : Form
{
    private readonly CheckBox _ids = new() { Text = "Show hole IDs", AutoSize = true };
    private readonly CheckBox _delays = new() { Text = "Show delay numbers", AutoSize = true };
    private readonly CheckBox _zones = new() { Text = "Show zone lines", AutoSize = true };
    private readonly CheckBox _grid = new() { Text = "Show grid", AutoSize = true };
    private readonly CheckBox _legend = new() { Text = "Show symbol legend on the Design View", AutoSize = true };
    private readonly CheckBox _contours = new() { Text = "Show timing contours (Delay view)", AutoSize = true };
    private readonly NumericUpDown _autosave = new() { Minimum = 1, Maximum = 60, Value = 5 };

    public ApplicationOptionsDialog(CanvasDisplayOptions current, int autosaveMinutes)
    {
        Text = "Options";
        Width = 620;
        Height = 520;
        MinimumSize = new Size(560, 470);
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9f);

        _unlisted = current & ~Listed;
        _ids.Checked = current.HasFlag(CanvasDisplayOptions.HoleLabels);
        _delays.Checked = current.HasFlag(CanvasDisplayOptions.DetonatorLabels);
        _zones.Checked = current.HasFlag(CanvasDisplayOptions.ZoneLines);
        _grid.Checked = current.HasFlag(CanvasDisplayOptions.Grid);
        _legend.Checked = current.HasFlag(CanvasDisplayOptions.ScreenLegend);
        _contours.Checked = current.HasFlag(CanvasDisplayOptions.TimingContours);
        _autosave.Value = Math.Clamp(autosaveMinutes, 1, 60);

        TabControl tabs = new() { Dock = DockStyle.Fill };
        tabs.TabPages.Add(new TabPage("Colours") { Controls = { Info("Neutral engineering theme with one blue accent. Additional themes are planned.") } });
        tabs.TabPages.Add(new TabPage("Display") { Controls = { DisplayPanel() } });
        tabs.TabPages.Add(new TabPage("General") { Controls = { GeneralPanel() } });

        FlowLayoutPanel actions = new() { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
        Button cancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 82 };
        Button ok = new() { Text = "Apply", DialogResult = DialogResult.OK, Width = 96 };
        actions.Controls.Add(cancel);
        actions.Controls.Add(ok);
        Controls.Add(tabs);
        Controls.Add(actions);
        AcceptButton = ok;
        CancelButton = cancel;
        EngineeringDialogStyle.Apply(this, "Application options",
            "Control the drawing display and local autosave behavior. Project-specific engineering settings are kept in Project Settings.", ok);
    }

    // UI-31: options this dialog does not list (rulers, damage zones, hole bottoms ...) keep their current state.
    private const CanvasDisplayOptions Listed = CanvasDisplayOptions.HoleLabels | CanvasDisplayOptions.DetonatorLabels | CanvasDisplayOptions.ZoneLines |
        CanvasDisplayOptions.Grid | CanvasDisplayOptions.ScreenLegend | CanvasDisplayOptions.TimingContours;

    private readonly CanvasDisplayOptions _unlisted;

    public CanvasDisplayOptions DisplayOptions =>
        _unlisted |
        (_ids.Checked ? CanvasDisplayOptions.HoleLabels : 0) |
        (_delays.Checked ? CanvasDisplayOptions.DetonatorLabels : 0) |
        (_zones.Checked ? CanvasDisplayOptions.ZoneLines : 0) |
        (_grid.Checked ? CanvasDisplayOptions.Grid : 0) |
        (_legend.Checked ? CanvasDisplayOptions.ScreenLegend : 0) |
        (_contours.Checked ? CanvasDisplayOptions.TimingContours : 0);

    public int AutosaveMinutes => (int)_autosave.Value;

    private Control DisplayPanel()
    {
        FlowLayoutPanel panel = Stack();
        panel.Controls.AddRange([_ids, _delays, _zones, _grid, _legend, _contours]);
        return panel;
    }

    private Control GeneralPanel()
    {
        FlowLayoutPanel panel = Stack();
        panel.Controls.Add(Row("Autosave interval (min)", _autosave));
        panel.Controls.Add(Info("Language: English (Version 1.0). All internal units are SI metric."));
        return panel;
    }

    private static FlowLayoutPanel Stack() => new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(18), AutoScroll = true };
    private static Control Row(string label, Control value)
    {
        FlowLayoutPanel row = new() { Width = 430, Height = 32, WrapContents = false };
        row.Controls.Add(new Label { Text = label, Width = 220, TextAlign = ContentAlignment.MiddleLeft, Height = 26 });
        value.Width = 130;
        row.Controls.Add(value);
        return row;
    }
    private static Label Info(string text) => new() { Dock = DockStyle.Fill, Text = text, Padding = new Padding(18), ForeColor = UiPalette.MutedText };
}
