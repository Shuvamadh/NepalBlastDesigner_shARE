namespace NepalBlastDesigner.UI;

public enum DesignWorkflowStepStatus
{
    Missing,
    Complete,
    Warning,
    Computed
}

public sealed record DesignWorkflowStepDefinition(
    string Title,
    string Description,
    Action EditAction,
    Func<DesignWorkflowStepStatus> StatusProvider,
    Func<IReadOnlyList<string>>? MissingProvider = null,
    string Group = "Input");

public sealed class DesignWorkflowDialog : Form
{
    private readonly IReadOnlyList<DesignWorkflowStepDefinition> _steps;
    private readonly Action _computeAction;
    private readonly Func<bool> _canCompute;
    private readonly ListView _stepList = new();
    private readonly Label _title = new();
    private readonly Label _progress = new();
    private readonly ProgressBar _progressBar = new() { Height = 8, Dock = DockStyle.Bottom, Maximum = 100 };
    private readonly Label _status = new();
    private readonly Label _nextAction = new();
    private readonly TextBox _description = new();
    private readonly ListBox _missing = new();
    private readonly ToolTip _toolTip = new();
    private readonly Button _back = new() { Text = "Back", Width = 82 };
    private readonly Button _next = new() { Text = "Next", Width = 82 };
    private readonly Button _edit = new() { Text = "Open Step...", Width = 112 };
    private readonly Button _editNext = new() { Text = "Next Required Input", Width = 146 };
    private readonly Button _compute = new() { Text = "Compute Design", Width = 116 };

    public DesignWorkflowDialog(IReadOnlyList<DesignWorkflowStepDefinition> steps, Action computeAction, Func<bool> canCompute)
    {
        _steps = steps;
        _computeAction = computeAction;
        _canCompute = canCompute;
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Design Workflow Manager";
        Width = 860;
        Height = 560;
        MinimumSize = new Size(760, 500);
        StartPosition = FormStartPosition.CenterParent;
        Build();
        RefreshSteps();
        if (_stepList.Items.Count > 0)
        {
            int focusIndex = FirstActionableIndex();
            _stepList.Items[focusIndex].Selected = true;
            _stepList.Items[focusIndex].EnsureVisible();
        }
        // UI-58: set last so the scaling pass runs once the window has its DPI
        AutoScaleDimensions = new SizeF(96F, 96F);
        DialogScreenFit.Attach(this);
    }

    private void Build()
    {
        TableLayoutPanel root = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 3,
            Padding = new Padding(8)
        };
        // UI-58: wider step list (was 300) and taller header so the subtitle is not clipped; both scale with DPI via AutoScaleDimensions.
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 360));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        Controls.Add(root);

        Panel header = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(235, 238, 241), Padding = new Padding(10, 6, 10, 6) };
        TableLayoutPanel headerText = new()
        {
            Dock = DockStyle.Fill, // UI-58: was a fixed 470 px, which wrapped/clipped the subtitle
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent
        };
        headerText.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        headerText.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Label heading = new()
        {
            Text = "Guided Blast Design Workflow",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 12, FontStyle.Bold)
        };
        Label subtitle = new()
        {
            Text = "Project setup › Geometry › Geology › Drilling & Explosives › Compute › Results", // UI-58: was ASCII arrows
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.TopLeft,
            ForeColor = Color.FromArgb(75, 85, 95),
            Font = new Font("Segoe UI", 8.5f),
            // Without UseMnemonic=false the "&" is swallowed as a mnemonic-escape marker
            // (same root cause as RibbonShellControl/EngineeringDialogStyle). AutoEllipsis
            // makes the width-overflow visible instead of silently clipping mid-word when the
            // full breadcrumb does not fit - found via --screenshot-ui-audit.
            UseMnemonic = false,
            AutoEllipsis = true
        };
        headerText.Controls.Add(heading, 0, 0);
        headerText.Controls.Add(subtitle, 0, 1);
        _progress.Dock = DockStyle.Right;
        _progress.Width = 290;
        _progress.TextAlign = ContentAlignment.TopRight;
        // UI-58: Fill control first so the Right/Bottom docked controls are laid out before it
        header.Controls.Add(headerText);
        header.Controls.Add(_progress);
        header.Controls.Add(_progressBar);
        root.SetColumnSpan(header, 2);
        root.Controls.Add(header, 0, 0);

        _stepList.Dock = DockStyle.Fill;
        _stepList.View = View.Details;
        _stepList.FullRowSelect = true;
        _stepList.MultiSelect = false;
        _stepList.Columns.Add("Step", 166);
        _stepList.Columns.Add("Group", 62);
        _stepList.Columns.Add("Status", 70);
        // UI-58: columns sized from their text; Step takes the remaining width
        _stepList.Resize += (_, _) => FitStepColumns();
        Shown += (_, _) => FitStepColumns();
        _stepList.SelectedIndexChanged += (_, _) => RefreshSelectedStep();
        _stepList.DoubleClick += (_, _) => EditSelectedStep();
        root.Controls.Add(_stepList, 0, 1);

        Panel detail = new() { Dock = DockStyle.Fill, Padding = new Padding(14, 8, 8, 8), BackColor = Color.White };
        _title.Dock = DockStyle.Top;
        _title.Height = 36;
        _title.Font = new Font("Segoe UI", 13, FontStyle.Bold);
        _status.Dock = DockStyle.Top;
        _status.Height = 28;
        _status.TextAlign = ContentAlignment.MiddleLeft;
        _status.Font = new Font("Segoe UI", 9, FontStyle.Bold);
        _nextAction.Dock = DockStyle.Top;
        _nextAction.Height = 32;
        _nextAction.TextAlign = ContentAlignment.MiddleLeft;
        _nextAction.Font = new Font("Segoe UI", 9, FontStyle.Bold);
        _nextAction.ForeColor = Color.FromArgb(38, 81, 130);
        _description.Dock = DockStyle.Top;
        _description.Height = 112;
        _description.Multiline = true;
        _description.ReadOnly = true;
        _description.BorderStyle = BorderStyle.None;
        _description.BackColor = Color.White;
        _description.Font = new Font("Segoe UI", 9);
        Label missingLabel = new()
        {
            Text = "Missing / Next Checks",
            Dock = DockStyle.Top,
            Height = 24,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 9, FontStyle.Bold)
        };
        _missing.Dock = DockStyle.Fill;
        _missing.BorderStyle = BorderStyle.FixedSingle;
        _missing.Font = new Font("Segoe UI", 9);
        detail.Controls.Add(_missing);
        detail.Controls.Add(missingLabel);
        detail.Controls.Add(_description);
        detail.Controls.Add(_nextAction);
        detail.Controls.Add(_status);
        detail.Controls.Add(_title);
        root.Controls.Add(detail, 1, 1);

        FlowLayoutPanel buttons = new()
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 8, 0, 0)
        };
        Button close = new() { Text = "Close", Width = 82, DialogResult = DialogResult.OK };
        _back.Click += (_, _) => MoveSelection(-1);
        _next.Click += (_, _) => MoveSelection(1);
        _edit.Click += (_, _) => EditSelectedStep();
        _editNext.Click += (_, _) => EditNextMissingStep();
        _compute.Click += (_, _) =>
        {
            _computeAction();
            RefreshSteps();
        };
        buttons.Controls.Add(close);
        buttons.Controls.Add(_compute);
        buttons.Controls.Add(_editNext);
        buttons.Controls.Add(_edit);
        buttons.Controls.Add(_next);
        buttons.Controls.Add(_back);
        root.SetColumnSpan(buttons, 2);
        root.Controls.Add(buttons, 0, 2);
        AcceptButton = _edit;
        CancelButton = close;
    }

    private void RefreshSteps()
    {
        int selected = _stepList.SelectedIndices.Count > 0 ? _stepList.SelectedIndices[0] : 0;
        _stepList.Items.Clear();
        int complete = 0;
        foreach (DesignWorkflowStepDefinition step in _steps)
        {
            DesignWorkflowStepStatus status = step.StatusProvider();
            ListViewItem item = new(step.Title);
            item.SubItems.Add(step.Group);
            item.SubItems.Add(StatusText(status));
            item.BackColor = StatusBackColor(status);
            item.ForeColor = Color.Black;
            _stepList.Items.Add(item);
            if (status is DesignWorkflowStepStatus.Complete or DesignWorkflowStepStatus.Computed) complete++;
        }
        _progress.Text = $"{complete}/{_steps.Count} workflow steps complete";
        FitStepColumns(); // UI-58
        if (_stepList.Items.Count > 0)
        {
            selected = Math.Clamp(selected, 0, _stepList.Items.Count - 1);
            _stepList.Items[selected].Selected = true;
        }
        _compute.Enabled = _canCompute();
        _compute.BackColor = _compute.Enabled ? Color.FromArgb(226, 242, 229) : SystemColors.Control;
        bool hasActionableStep = _steps.Any(s => s.StatusProvider() is DesignWorkflowStepStatus.Missing or DesignWorkflowStepStatus.Warning);
        _editNext.Enabled = hasActionableStep;
        _compute.Text = _canCompute() ? "Compute Design" : "Compute Locked";
        _toolTip.SetToolTip(_compute, _compute.Enabled ? "Run the blast design calculation." : "Complete required project, geometry, geology, drilling and explosive inputs first.");
        _toolTip.SetToolTip(_editNext, hasActionableStep ? "Open the next missing or warning step." : "No missing workflow inputs.");
        _progressBar.Value = _steps.Count == 0 ? 0 : Math.Clamp((int)Math.Round(100.0 * complete / _steps.Count), 0, 100);
        RefreshSelectedStep();
    }

    // UI-58
    private void FitStepColumns()
    {
        if (_stepList.Columns.Count < 3) return;
        Font font = _stepList.Font;
        int pad = TextRenderer.MeasureText("MMM", font).Width;
        int Widest(int column, string header, IEnumerable<string> extra)
        {
            int w = TextRenderer.MeasureText(header, font).Width;
            foreach (string s in extra) w = Math.Max(w, TextRenderer.MeasureText(s, font).Width);
            foreach (ListViewItem item in _stepList.Items) w = Math.Max(w, TextRenderer.MeasureText(item.SubItems[column].Text, font).Width);
            return w + pad;
        }

        int group = Widest(1, "Group", []);
        int status = Widest(2, "Status", ["Complete", "Computed", "Warning", "Missing"]);
        int rest = _stepList.ClientSize.Width - group - status;
        int stepMin = Widest(0, "Step", []);
        _stepList.Columns[1].Width = group;
        _stepList.Columns[2].Width = status;
        _stepList.Columns[0].Width = Math.Max(rest, stepMin);
    }

    private void RefreshSelectedStep()
    {
        int index = SelectedIndex();
        if (index < 0)
        {
            _title.Text = "";
            _description.Text = "";
            return;
        }

        DesignWorkflowStepDefinition step = _steps[index];
        DesignWorkflowStepStatus status = step.StatusProvider();
        _title.Text = $"{index + 1}. {step.Title}";
        _status.Text = $"{step.Group} | {StatusText(status)}";
        _status.BackColor = StatusBackColor(status);
        _nextAction.Text = StatusInstruction(status);
        _description.Text = step.Description + Environment.NewLine + Environment.NewLine +
            "Open the step to enter or review values. The workflow keeps calculation inputs separate from output review.";
        _missing.Items.Clear();
        IReadOnlyList<string> missing = step.MissingProvider?.Invoke() ?? [];
        if (missing.Count == 0)
        {
            _missing.Items.Add(status == DesignWorkflowStepStatus.Missing ? "No detailed check is available for this step." : "No blocking items for this step.");
        }
        else
        {
            foreach (string item in missing) _missing.Items.Add(item);
        }
        _back.Enabled = index > 0;
        _next.Enabled = index < _steps.Count - 1;
    }

    private void EditSelectedStep()
    {
        int index = SelectedIndex();
        if (index < 0) return;
        _steps[index].EditAction();
        RefreshSteps();
    }

    private void EditNextMissingStep()
    {
        int index = _steps.ToList().FindIndex(s => s.StatusProvider() is DesignWorkflowStepStatus.Missing or DesignWorkflowStepStatus.Warning);
        if (index < 0) return;
        _stepList.Items[index].Selected = true;
        _stepList.Items[index].EnsureVisible();
        _steps[index].EditAction();
        RefreshSteps();
    }

    private int SelectedIndex() => _stepList.SelectedIndices.Count > 0 ? _stepList.SelectedIndices[0] : -1;

    private int FirstActionableIndex()
    {
        int missing = _steps.ToList().FindIndex(s => s.StatusProvider() == DesignWorkflowStepStatus.Missing);
        if (missing >= 0) return missing;

        int warning = _steps.ToList().FindIndex(s => s.StatusProvider() == DesignWorkflowStepStatus.Warning);
        if (warning >= 0) return warning;

        int compute = _steps.ToList().FindIndex(s => string.Equals(s.Group, "Compute", StringComparison.OrdinalIgnoreCase));
        return compute >= 0 ? compute : 0;
    }

    private void MoveSelection(int delta)
    {
        int index = SelectedIndex();
        if (index < 0) return;
        index = Math.Clamp(index + delta, 0, _steps.Count - 1);
        _stepList.Items[index].Selected = true;
        _stepList.Items[index].EnsureVisible();
    }

    private static string StatusText(DesignWorkflowStepStatus status) => status switch
    {
        DesignWorkflowStepStatus.Complete => "Complete",
        DesignWorkflowStepStatus.Warning => "Warning",
        DesignWorkflowStepStatus.Computed => "Computed",
        _ => "Missing"
    };

    private static string StatusInstruction(DesignWorkflowStepStatus status) => status switch
    {
        DesignWorkflowStepStatus.Complete => "Ready. Review this step if required, then continue to the next input.",
        DesignWorkflowStepStatus.Warning => "Review recommended. The design can continue, but this step has advisory checks.",
        DesignWorkflowStepStatus.Computed => "Computed. Review schedules, warnings, report preview, and exports.",
        _ => "Required. Open this step and complete the listed inputs before computing."
    };

    private static Color StatusBackColor(DesignWorkflowStepStatus status) => status switch
    {
        DesignWorkflowStepStatus.Complete => Color.FromArgb(226, 242, 229),
        DesignWorkflowStepStatus.Warning => Color.FromArgb(255, 244, 211),
        DesignWorkflowStepStatus.Computed => Color.FromArgb(222, 235, 247),
        _ => Color.FromArgb(250, 250, 250)
    };
}
