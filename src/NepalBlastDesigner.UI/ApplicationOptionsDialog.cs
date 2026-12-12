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
        Text = "Application options";
        // UI-69: content-sized (was 620 x 520, which the extra AutoScaleDimensions below Apply scaled a second time).
        Width = 600;
        Height = 440;
        MinimumSize = new Size(540, 400);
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
        tabs.TabPages.Add(_displayPage);
        tabs.TabPages.Add(_autosavePage);
        _displayPage.Controls.Add(DisplayPanel());
        _autosavePage.Controls.Add(AutosavePanel());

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
            "Display and recovery preferences for this computer.", ok, withChecks: true);
        // UI-69: Apply sets the 96-dpi basis; setting AutoScaleDimensions again after it scaled the dialog twice at 150 %.
        foreach (CheckBox box in new[] { _ids, _delays, _zones, _grid, _legend, _contours }) box.CheckedChanged += (_, _) => UpdateSummaries();
        _autosave.ValueChanged += (_, _) => UpdateSummaries();
        UpdateSummaries();
    }

    private readonly TabPage _displayPage = new("Display");
    private readonly TabPage _autosavePage = new("Autosave");

    /// <summary>UI-69: page-list summaries and Checks lines, as in the other engineering dialogs.</summary>
    private void UpdateSummaries()
    {
        int on = new[] { _ids, _delays, _zones, _grid, _legend, _contours }.Count(b => b.Checked);
        EngineeringDialogStyle.SetPageStatus(_displayPage, PageStatus.Ok, $"{on} of 6 on");
        int minutes = (int)_autosave.Value;
        EngineeringDialogStyle.SetPageStatus(_autosavePage, PageStatus.Ok, $"every {minutes} min");
        List<DialogCheck> checks =
        [
            new(DialogCheckLevel.Ok, null, $"A recovery copy is written every {minutes} min while the project has unsaved changes."),
            new(DialogCheckLevel.Info, null, "These settings change the view and recovery only. The design and the project file are not changed.")
        ];
        if (!_ids.Checked && !_delays.Checked)
            checks.Insert(0, new(DialogCheckLevel.Info, null, "Hole IDs and delay numbers are both hidden on the canvas."));
        EngineeringDialogStyle.SetChecks(this, checks);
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

    private Control AutosavePanel()
    {
        FlowLayoutPanel panel = Stack();
        panel.Controls.Add(Row("Recovery copy interval (minutes)", _autosave));
        return panel;
    }

    private static FlowLayoutPanel Stack() => new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(18), AutoScroll = true };
    private static Control Row(string label, Control value)
    {
        FlowLayoutPanel row = new() { Width = 430, Height = 32, WrapContents = false };
        row.Controls.Add(new Label { Text = label, Width = 220, TextAlign = ContentAlignment.MiddleLeft, Height = 26 });
        value.AccessibleName = label;
        value.Width = 130;
        row.Controls.Add(value);
        return row;
    }
}
