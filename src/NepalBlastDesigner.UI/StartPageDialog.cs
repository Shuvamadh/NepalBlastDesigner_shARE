using System.Drawing;
using System.Windows.Forms;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.UI;

internal enum StartPageChoice
{
    None,
    Template,
    Blank,
    OpenProject,
    OpenDemo,
    OpenRecent
}

/// <summary>
/// UI-47: the start page shown at launch and after File > New. It only reports the choice; MainForm performs it
/// after the dialog has closed.
/// </summary>
internal sealed class StartPageDialog : Form
{
    private static readonly Font BodyFont = new("Segoe UI", 9f);
    private static readonly Font BoldFont = new("Segoe UI", 9f, FontStyle.Bold);
    private readonly ListBox _recent = new()
    {
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.None,
        DrawMode = DrawMode.OwnerDrawFixed,
        IntegralHeight = false,
        BackColor = Color.White,
        Font = BodyFont
    };
    private readonly CheckBox _showAtStartup = new()
    {
        Text = "Show this page at startup",
        AutoSize = true,
        Font = BodyFont,
        ForeColor = UiPalette.Text
    };

    public StartPageDialog(IReadOnlyList<string> recentProjects)
    {
        Text = Branding.ProductName;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = BodyFont;
        BackColor = UiPalette.Panel;
        ClientSize = new Size(720, 440);

        Label title = new()
        {
            Text = Branding.ProductName,
            Font = new Font("Segoe UI Semibold", 20f),
            ForeColor = UiPalette.Accent,
            AutoSize = false,
            Dock = DockStyle.Top,
            Height = 52,
            Padding = new Padding(24, 12, 0, 0)
        };
        Label tagline = new()
        {
            Text = Branding.Tagline,
            ForeColor = UiPalette.MutedText,
            AutoSize = false,
            Dock = DockStyle.Top,
            Height = 28,
            Padding = new Padding(26, 0, 0, 0)
        };

        TableLayoutPanel columns = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            Padding = new Padding(24, 8, 24, 8)
        };
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));

        FlowLayoutPanel actions = new()
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false
        };
        actions.Controls.Add(ActionButton("Start from a template", "Six Nepal design-basis templates give a complete starting design.", StartPageChoice.Template, primary: true));
        actions.Controls.Add(ActionButton("Blank project", "Define the section and each design step yourself.", StartPageChoice.Blank, primary: false));
        actions.Controls.Add(ActionButton("Open a project...", "Open a saved project file.", StartPageChoice.OpenProject, primary: false));
        actions.Controls.Add(ActionButton("Open the demo design", "A complete example you can compute straight away.", StartPageChoice.OpenDemo, primary: false));

        Label recentTitle = new()
        {
            Text = "Recent projects",
            Font = new Font("Segoe UI Semibold", 10f),
            ForeColor = UiPalette.Text,
            AutoSize = false,
            Dock = DockStyle.Top,
            Height = 28
        };
        Panel recentHost = new() { Dock = DockStyle.Fill, Padding = new Padding(1), BackColor = UiPalette.Border };
        _recent.ItemHeight = BodyFont.Height + BoldFont.Height + 10;
        foreach (string path in recentProjects.Take(8)) _recent.Items.Add(path);
        _recent.DrawItem += DrawRecent;
        _recent.DoubleClick += (_, _) => OpenSelectedRecent();
        _recent.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.Handled = true;
            e.SuppressKeyPress = true;
            OpenSelectedRecent();
        };
        recentHost.Controls.Add(_recent);
        Control recentColumn = new Panel { Dock = DockStyle.Fill };
        if (_recent.Items.Count == 0)
        {
            recentHost.Controls.Add(new Label
            {
                Text = "No recent projects yet.",
                ForeColor = UiPalette.MutedText,
                BackColor = Color.White,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter
            });
            recentHost.Controls.SetChildIndex(recentHost.Controls[^1], 0);
        }
        recentColumn.Controls.Add(recentHost);
        recentColumn.Controls.Add(recentTitle);
        columns.Controls.Add(actions, 0, 0);
        columns.Controls.Add(recentColumn, 1, 0);

        Panel bottom = new() { Dock = DockStyle.Bottom, Height = 48, Padding = new Padding(24, 0, 24, 0) };
        _showAtStartup.Checked = UserPreferences.ShowStartPage;
        _showAtStartup.Location = new Point(24, 14);
        Button close = new()
        {
            Text = "Close",
            Width = 96,
            Height = 30,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White,
            ForeColor = UiPalette.Text,
            DialogResult = DialogResult.Cancel,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(720 - 24 - 96, 9)
        };
        close.FlatAppearance.BorderColor = UiPalette.Border;
        bottom.Controls.Add(_showAtStartup);
        bottom.Controls.Add(close);
        CancelButton = close;

        Controls.Add(columns);
        Controls.Add(bottom);
        Controls.Add(tagline);
        Controls.Add(title);
        FormClosing += (_, _) => UserPreferences.ShowStartPage = _showAtStartup.Checked;
    }

    public StartPageChoice Choice { get; private set; } = StartPageChoice.None;

    /// <summary>Set when <see cref="Choice"/> is <see cref="StartPageChoice.OpenRecent"/>.</summary>
    public string? SelectedRecentPath { get; private set; }

    private Button ActionButton(string text, string hint, StartPageChoice choice, bool primary)
    {
        Button button = new()
        {
            Text = text + "\n" + hint,
            Width = 300,
            Height = 66,
            Margin = new Padding(0, 0, 0, 10),
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(12, 0, 8, 0),
            FlatStyle = FlatStyle.Flat,
            UseMnemonic = false,
            Font = BodyFont,
            BackColor = primary ? UiPalette.Accent : Color.White,
            ForeColor = primary ? Color.White : UiPalette.Text
        };
        button.FlatAppearance.BorderColor = primary ? UiPalette.Accent : UiPalette.Border;
        button.Click += (_, _) => Finish(choice, null);
        return button;
    }

    private void OpenSelectedRecent()
    {
        if (_recent.SelectedItem is string path) Finish(StartPageChoice.OpenRecent, path);
    }

    private void Finish(StartPageChoice choice, string? path)
    {
        Choice = choice;
        SelectedRecentPath = path;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void DrawRecent(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || _recent.Items[e.Index] is not string path) return;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        using SolidBrush back = new(selected ? UiPalette.GridSelection : Color.White);
        e.Graphics.FillRectangle(back, e.Bounds);
        Rectangle name = new(e.Bounds.X + 10, e.Bounds.Y + 3, e.Bounds.Width - 20, BoldFont.Height);
        Rectangle folder = new(e.Bounds.X + 10, name.Bottom + 1, e.Bounds.Width - 20, BodyFont.Height);
        const TextFormatFlags flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.Left;
        TextRenderer.DrawText(e.Graphics, Path.GetFileName(path), BoldFont, name, UiPalette.Text, flags);
        TextRenderer.DrawText(e.Graphics, Path.GetDirectoryName(path) ?? "", BodyFont, folder, UiPalette.MutedText, flags | TextFormatFlags.PathEllipsis);
    }
}
