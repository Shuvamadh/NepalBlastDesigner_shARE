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
        ClientSize = new Size(720, 480); // UI-58: room for the four cards below the title (the last one was cut)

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
            RowCount = 1,
            Padding = new Padding(24, 8, 24, 8)
        };
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));

        columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        FlowLayoutPanel actions = new()
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false
        };
        Panel actionHost = new() { Dock = DockStyle.Fill, AutoScroll = true };
        // UI-58: cards take the column's width (they were a fixed 300 px and stopped short of the recent list).
        void FitActionCards()
        {
            foreach (Button card in actions.Controls)
            {
                int width = Math.Max(1, actions.ClientSize.Width - card.Margin.Horizontal - 4);
                int inset = card.LogicalToDeviceUnits(8);
                int textWidth = Math.Max(1, width - card.Padding.Horizontal - inset);
                Size caption = TextRenderer.MeasureText(card.Text, card.Font, new Size(textWidth, int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                card.Size = new Size(width, Math.Max(card.LogicalToDeviceUnits(64), caption.Height + card.Padding.Vertical + inset));
            }
        }
        actions.Resize += (_, _) => FitActionCards();
        Shown += (_, _) => FitActionCards();
        actions.Controls.Add(ActionButton("Start from a template", "Six Nepal design-basis templates give a complete starting design.", StartPageChoice.Template, primary: true));
        actions.Controls.Add(ActionButton("Blank project", "Define the section and each design step yourself.", StartPageChoice.Blank, primary: false));
        actions.Controls.Add(ActionButton("Open a project...", "Open a saved project file.", StartPageChoice.OpenProject, primary: false));
        actions.Controls.Add(ActionButton("Open the demo design", "A complete example you can compute straight away.", StartPageChoice.OpenDemo, primary: false));
        actionHost.Controls.Add(actions);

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
        Control recentColumn = new Panel { Dock = DockStyle.Fill };
        if (_recent.Items.Count > 0)
        {
            recentHost.Controls.Add(_recent);
        }
        else
        {
            _recent.Dispose();
            recentHost.Controls.Add(new Label
            {
                Text = "No recent projects yet.",
                ForeColor = UiPalette.MutedText,
                BackColor = Color.White,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter
            });
        }
        recentColumn.Controls.Add(recentHost);
        recentColumn.Controls.Add(recentTitle);
        columns.Controls.Add(actionHost, 0, 0);
        columns.Controls.Add(recentColumn, 1, 0);

        TableLayoutPanel bottom = new()
        {
            Dock = DockStyle.Bottom,
            Height = 48,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(24, 9, 24, 9)
        };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
        bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _showAtStartup.Checked = UserPreferences.ShowStartPage;
        _showAtStartup.Anchor = AnchorStyles.Left;
        _showAtStartup.Margin = Padding.Empty;
        Button close = new()
        {
            Text = "Close",
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White,
            ForeColor = UiPalette.Text,
            DialogResult = DialogResult.Cancel
        };
        close.FlatAppearance.BorderColor = UiPalette.Border;
        bottom.Controls.Add(_showAtStartup, 0, 0);
        bottom.Controls.Add(close, 1, 0);
        CancelButton = close;

        Controls.Add(columns);
        Controls.Add(bottom);
        Controls.Add(tagline);
        Controls.Add(title);
        FormClosing += (_, _) => UserPreferences.ShowStartPage = _showAtStartup.Checked;
        DialogScreenFit.Attach(this);
        // UI-58: set last so the scaling pass runs once the window has its DPI
        AutoScaleDimensions = new SizeF(96F, 96F);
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
            Height = 64,
            Margin = new Padding(0, 0, 0, 8),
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
