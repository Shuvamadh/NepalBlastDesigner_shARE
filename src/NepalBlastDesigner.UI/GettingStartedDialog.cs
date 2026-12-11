using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.UI;

/// <summary>
/// UI-40: the Help "?" dialog. Replaces the old "planned" notice with the design steps in the order of the
/// Design Basis panel cards, the keyboard shortcuts that are wired in MainForm, and the product version.
/// </summary>
internal sealed class GettingStartedDialog : Form
{
    private static readonly (string Step, string Text)[] Steps =
    [
        ("Project", "Name the project and the tunnel."),
        ("Section", "Define the tunnel section: shape, width, height and the planned advance."),
        ("Rock", "Enter the rock mass quality (Q or RMR) and the rock type."),
        ("Drilling", "Choose the drilling equipment, hole diameter and cut method."),
        ("Explosive", "Pick the explosive product used for charging."),
        ("Firing", "Set the detonator system and the maximum charge per delay."),
        ("Compute", "Press Compute (F5) to generate the blast design."),
        ("Round Sheet", "Review the Round Sheet, then export the PDF, DXF or CSV files.")
    ];

    // Only shortcuts that MainForm actually handles (ProcessCmdKey and the menu bar's ShortcutKeys).
    private static readonly (string Keys, string Action)[] Shortcuts =
    [
        ("F5", "Compute the blast design"),
        ("Ctrl+N / Ctrl+O / Ctrl+S", "New, open and save a project"),
        ("Ctrl+Shift+S", "Save the project under a new name"),
        ("Ctrl+E", "Export the round sheet PDF"),
        ("Ctrl+Z / Ctrl+Y", "Undo and redo a hole edit"),
        ("Ctrl+P", "Save the round sheet as a PDF to print"),
        ("Ctrl+1 ... Ctrl+6", "Go to design step 1 to 6"),
        ("Ctrl+0 / Ctrl+plus / Ctrl+minus", "Zoom the drawing to fit, in and out"),
        ("Ctrl+F1 / Ctrl+F2 / Ctrl+F3", "Show or hide the ribbon, the tables and the Design Basis panel"),
        ("Esc", "Cancel the active drawing or measure tool")
    ];

    public GettingStartedDialog()
    {
        Text = "Getting started";
        Width = 640;
        Height = 640;
        MinimumSize = new Size(560, 520);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;

        TableLayoutPanel content = new()
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            Padding = new Padding(4, 0, 4, 0)
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddHeading(content, "Design steps");
        for (int i = 0; i < Steps.Length; i++) AddRow(content, $"{i + 1}. {Steps[i].Step}", Steps[i].Text);
        AddHeading(content, "Keyboard shortcuts");
        foreach ((string keys, string action) in Shortcuts) AddRow(content, keys, action);
        AddHeading(content, "About");
        AddRow(content, Branding.ProductName, "Version " + BuildInfo.Version);
        AddRow(content, "", "Licence, disclaimer and version details: About.");

        Panel scroller = new() { Dock = DockStyle.Fill, AutoScroll = true };
        scroller.Controls.Add(content);

        FlowLayoutPanel actions = new() { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
        Button ok = new() { Text = "OK", DialogResult = DialogResult.OK, Width = 96 };
        Button guide = new() { Text = "Quick start guide", Width = 130 };
        guide.Click += (_, _) => HelpFiles.Open(this, HelpFiles.QuickStart);
        Button issues = new() { Text = "Known issues", Width = 110 };
        issues.Click += (_, _) => HelpFiles.Open(this, HelpFiles.KnownIssues);
        actions.Controls.Add(ok);
        actions.Controls.Add(guide);
        actions.Controls.Add(issues);
        Controls.Add(scroller);
        Controls.Add(actions);
        AcceptButton = ok;
        CancelButton = ok;
        EngineeringDialogStyle.Apply(this, "Getting started",
            "Work down the Design Basis cards, then compute. Engineering outputs need review and approval by a qualified blasting engineer.", ok);
        // UI-58: information-only dialog; Apply() renames "OK" to "Apply", which is dishonest here. DialogResult.OK is unchanged.
        ok.Text = "Close";
    }

    private static void AddHeading(TableLayoutPanel table, string text)
    {
        int row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Label label = new()
        {
            Text = text,
            AutoSize = true,
            Font = new Font("Segoe UI Semibold", 10.5f),
            ForeColor = UiPalette.Text,
            Margin = new Padding(0, 12, 0, 4)
        };
        table.Controls.Add(label, 0, row);
        table.SetColumnSpan(label, 2);
    }

    private static void AddRow(TableLayoutPanel table, string left, string right)
    {
        int row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(new Label { Text = left, AutoSize = true, Font = new Font("Segoe UI Semibold", 9f), Margin = new Padding(0, 2, 8, 2) }, 0, row);
        table.Controls.Add(new Label { Text = right, AutoSize = true, MaximumSize = new Size(380, 0), ForeColor = UiPalette.MutedText, Margin = new Padding(0, 2, 0, 2) }, 1, row);
    }
}
