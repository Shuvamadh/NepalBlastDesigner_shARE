using NepalBlastDesigner.Core;
using NepalBlastDesigner.Data;

namespace NepalBlastDesigner.UI;

/// <summary>UI-34: lists the autosaves of sessions that ended without a save.</summary>
internal sealed class RecoveryDialog : Form
{
    private readonly ListView _list = new()
    {
        Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false
    };

    /// <summary>The round to open. Null = not now.</summary>
    public RecoverableRound? Selected { get; private set; }

    public RecoveryDialog(IReadOnlyList<RecoverableRound> rounds)
    {
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Recover Unsaved Work";
        Font = new Font("Segoe UI", 9f);
        ClientSize = new Size(760, 320);
        MinimumSize = new Size(560, 260);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;

        TableLayoutPanel layout = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);
        layout.Controls.Add(new Label
        {
            Text = $"{Branding.ProductName} closed without saving this work. Open it to continue, or leave it for later.",
            AutoSize = true, Margin = new Padding(0, 0, 0, 8)
        }, 0, 0);

        _list.Columns.Add("Project", 220);
        _list.Columns.Add("Autosaved", 140);
        _list.Columns.Add("Project file", 360);
        foreach (RecoverableRound r in rounds)
            _list.Items.Add(new ListViewItem([r.ProjectName, r.SavedAt.ToString("yyyy-MM-dd HH:mm"), r.OriginalPath ?? "never saved"]) { Tag = r });
        _list.Items[0].Selected = true;
        _list.DoubleClick += (_, _) => Accept();
        layout.Controls.Add(_list, 0, 1);

        FlowLayoutPanel buttons = new() { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0, 8, 0, 0) };
        Button later = DialogButton("Not now");
        later.DialogResult = DialogResult.Cancel;
        Button open = DialogButton("Open");
        open.Click += (_, _) => Accept();
        Button delete = DialogButton("Delete");
        delete.Click += (_, _) => DeleteSelected();
        buttons.Controls.AddRange([later, open, delete]);
        layout.Controls.Add(buttons, 0, 2);
        AcceptButton = open;
        CancelButton = later;
        _list.SelectedIndexChanged += (_, _) => open.Enabled = delete.Enabled = _list.SelectedItems.Count == 1;
    }

    private static Button DialogButton(string text) => new() { Text = text, AutoSize = true, MinimumSize = new Size(90, 28) };

    private void Accept()
    {
        if (_list.SelectedItems.Count != 1) return;
        Selected = (RecoverableRound)_list.SelectedItems[0].Tag!;
        DialogResult = DialogResult.OK;
    }

    private void DeleteSelected()
    {
        if (_list.SelectedItems.Count != 1) return;
        ListViewItem item = _list.SelectedItems[0];
        RecoverableRound round = (RecoverableRound)item.Tag!;
        if (MessageBox.Show(this, $"Delete the unsaved work of {round.ProjectName}, {round.SavedAt:yyyy-MM-dd HH:mm}? This cannot be undone.",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        try
        {
            AutosaveStore.Delete(round);
            _list.Items.Remove(item);
            if (_list.Items.Count == 0) DialogResult = DialogResult.Cancel;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CrashLog.Write(ex);
            MessageBox.Show(this, $"The autosave was not deleted.\n\n{ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
