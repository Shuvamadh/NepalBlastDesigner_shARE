using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.UI;

/// <summary>EXP-5: sets Draft, Pending review or Approved, with name, date and note. Shows why an approval is not possible.</summary>
internal sealed class ApprovalDialog : Form
{
    private readonly ComboBox _status = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly TextBox _by = new() { Dock = DockStyle.Fill };
    private readonly DateTimePicker _date = new() { Dock = DockStyle.Fill, Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd" };
    private readonly TextBox _note = new() { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical, Height = 70 };
    private readonly CheckBox _confirm = new() { AutoSize = true, Text = "I am a qualified blasting engineer and I have checked this round." };
    private readonly Label _problem = new() { AutoSize = true, ForeColor = Color.FromArgb(179, 38, 30), MaximumSize = new Size(500, 0) };
    private readonly Button _ok = new() { Text = "Set status", AutoSize = true, MinimumSize = new Size(90, 28) };
    private readonly IReadOnlyList<string> _blockers;

    private static readonly (string Text, ApprovalStatus Status)[] Choices =
    [
        ("Draft", ApprovalStatus.Draft), ("Pending review", ApprovalStatus.PendingReview), ("Approved", ApprovalStatus.Approved)
    ];

    public ApprovalStatus Status => Choices[Math.Max(0, _status.SelectedIndex)].Status;
    public string By => _by.Text.Trim();
    public string Note => _note.Text.Trim();
    public DateTime Date => _date.Value.Date;

    public ApprovalDialog(BlastDesign design)
    {
        _blockers = DesignApproval.Blockers(design);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Approval of This Round";
        Font = new Font("Segoe UI", 9f);
        ClientSize = new Size(540, 400);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;

        TableLayoutPanel table = new() { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(14) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(table);
        void Row(string label, Control control)
        {
            table.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 7, 12, 0) });
            table.Controls.Add(control);
        }
        void Wide(Control control)
        {
            table.Controls.Add(control);
            table.SetColumnSpan(control, 2);
        }

        Wide(new Label
        {
            AutoSize = true, MaximumSize = new Size(500, 0), Margin = new Padding(0, 0, 0, 8),
            Text = $"Now: {DesignApproval.StatusText(design)}\nA new computation or a hole edit returns the round to Draft." +
                (design.RequiresApproval ? "\nWhile it is not approved, every output is stamped DRAFT." : "\nThis project does not require approval, so outputs carry no DRAFT stamp.")
        });
        _status.Items.AddRange([.. Choices.Select(c => (object)c.Text)]);
        _status.SelectedIndex = Math.Max(0, Array.FindIndex(Choices, c => c.Status == design.ApprovalStatus));
        _by.Text = design.ApprovalBy.Length > 0 ? design.ApprovalBy : design.Input.ApprovedBy;
        _date.Value = design.ApprovalDate ?? DateTime.Today;
        _note.Text = design.ApprovalNote;
        Row("Status", _status);
        Row("Engineer", _by);
        Row("Date", _date);
        Row("Note", _note);
        Wide(_confirm);
        Wide(_problem);

        FlowLayoutPanel buttons = new() { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(14, 6, 14, 10) };
        Button cancel = new() { Text = "Cancel", AutoSize = true, MinimumSize = new Size(90, 28), DialogResult = DialogResult.Cancel };
        _ok.DialogResult = DialogResult.OK;
        buttons.Controls.AddRange([cancel, _ok]);
        Controls.Add(buttons);
        AcceptButton = _ok;
        CancelButton = cancel;

        _status.SelectedIndexChanged += (_, _) => Check();
        _by.TextChanged += (_, _) => Check();
        _confirm.CheckedChanged += (_, _) => Check();
        Check();
        // UI-58: set last so the scaling pass runs once the window has its DPI
        AutoScaleDimensions = new SizeF(96F, 96F);
        DialogScreenFit.Attach(this);
    }

    private void Check()
    {
        bool draft = Status == ApprovalStatus.Draft, approve = Status == ApprovalStatus.Approved;
        _by.Enabled = _date.Enabled = !draft;
        _confirm.Visible = approve;
        string problem = approve && _blockers.Count > 0 ? "This round cannot be approved:\n" + string.Join("\n", _blockers)
            : !draft && By.Length == 0 ? "Enter the name of the engineer."
            : "";
        _problem.Text = problem;
        _ok.Enabled = problem.Length == 0 && (!approve || _confirm.Checked);
    }
}
