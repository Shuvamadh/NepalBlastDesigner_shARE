using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.UI;

internal sealed class StagedExcavationDialog : Form
{
    private readonly ComboBox _method = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    public StagedExcavationDialog(ExcavationMethod current)
    {
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Heading and Benching";
        Width = 470;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        Font = new Font("Segoe UI", 9f);
        _method.Items.AddRange([ExcavationMethod.FullFace, ExcavationMethod.TopHeadingAndBench, ExcavationMethod.PilotAndSlash]);
        _method.SelectedItem = _method.Items.Contains(current) ? current : ExcavationMethod.FullFace;
        const string noteText = "Stage-specific blast patterns are reserved for a later release. This selection is saved with the project; Version 1.0 computes a full-face pattern only.";
        const int titleHeight = 30;
        const int noteHeight = 96;
        Panel body = new() { Dock = DockStyle.Fill, Padding = new Padding(18) };
        body.Controls.Add(new Label { Dock = DockStyle.Bottom, Height = noteHeight, Text = noteText, Padding = new Padding(0, 8, 0, 0), ForeColor = UiPalette.MutedText });
        body.Controls.Add(_method);
        body.Controls.Add(new Label { Dock = DockStyle.Top, Height = titleHeight, Text = "Excavation concept", Font = new Font("Segoe UI", 9f, FontStyle.Bold) });
        FlowLayoutPanel actions = new() { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
        Button cancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 82 };
        Button ok = new() { Text = "OK", DialogResult = DialogResult.OK, Width = 82 };
        actions.Controls.Add(cancel);
        actions.Controls.Add(ok);
        Controls.Add(body);
        Controls.Add(actions);
        AcceptButton = ok;
        CancelButton = cancel;
        EngineeringDialogStyle.Apply(this, "Heading and benching",
            "Choose the excavation concept for staged rounds. Version 1.0 computes a full-face pattern only.", ok);

        // The fixed Height=240 was sized for the plain (pre-EngineeringDialogStyle) layout;
        // once the header banner was added on top, the remaining space collapsed and clipped
        // the combo box and note below the title - found via --screenshot-input-dialogs
        // (18_staged_excavation, 2026-09-23). Derive the window height from the actual content
        // (header + inner body content + button row) instead of a stale constant.
        int headerHeight = Controls.OfType<Panel>().First(p => p.Dock == DockStyle.Top).Height;
        int innerBodyContent = titleHeight + Math.Max(_method.Height, 26) + noteHeight + body.Padding.Vertical;
        ClientSize = new Size(ClientSize.Width, headerHeight + innerBodyContent + actions.Height + 12);
    }
    public ExcavationMethod ExcavationMethod => _method.SelectedItem is ExcavationMethod method ? method : ExcavationMethod.FullFace;
}
