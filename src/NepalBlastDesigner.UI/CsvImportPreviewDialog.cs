namespace NepalBlastDesigner.UI;

/// <summary>DAT-8: shows what a CSV import would add (rows that read cleanly) and every row-by-row error.
/// Import is enabled only when there is no error and at least one row; the import is all or nothing.</summary>
internal sealed class CsvImportPreviewDialog : Form
{
    public CsvImportPreviewDialog(string title, IReadOnlyList<string> rowDescriptions, IReadOnlyList<string> errors, string report)
    {
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = title;
        Width = 760;
        Height = 560;
        MinimumSize = new Size(560, 400);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;

        Label heading = new() { Dock = DockStyle.Top, Height = 54, Padding = new Padding(8), Text = report.Split('\n')[0].TrimEnd('\r') };
        DataGridView grid = new()
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        };
        grid.Columns.Add("Row", "Row");
        grid.Columns.Add("Status", "Status");
        grid.Columns.Add("Detail", "Detail");
        grid.Columns[0].FillWeight = 10;
        grid.Columns[1].FillWeight = 12;
        grid.Columns[2].FillWeight = 78;
        foreach (string error in errors) grid.Rows.Add("", "Error", error);
        for (int i = 0; i < rowDescriptions.Count; i++) grid.Rows.Add((i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), "OK", rowDescriptions[i]);
        foreach (DataGridViewRow row in grid.Rows)
            if ((string?)row.Cells[1].Value == "Error") row.DefaultCellStyle.ForeColor = Color.Firebrick;

        FlowLayoutPanel buttons = new() { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
        Button import = new() { Text = "Import", Width = 96, DialogResult = DialogResult.OK, Enabled = errors.Count == 0 && rowDescriptions.Count > 0 };
        Button cancel = new() { Text = "Cancel", Width = 88, DialogResult = DialogResult.Cancel };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(import);

        Controls.Add(grid);
        Controls.Add(heading);
        Controls.Add(buttons);
        AcceptButton = import.Enabled ? import : null;
        CancelButton = cancel;
        // UI-58: set last so the scaling pass runs once the window has its DPI
        AutoScaleDimensions = new SizeF(96F, 96F);
        DialogScreenFit.Attach(this);
    }
}
