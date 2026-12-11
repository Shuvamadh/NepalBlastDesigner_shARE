using System.Text;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.UI;

/// <summary>UI-36: About, and the same page at the first start of each version, where it must be accepted.</summary>
internal sealed class AboutDialog : Form
{
    private readonly CheckBox? _agree;

    public static string LicenceText { get; } = ReadText("BetaLicence.txt");

    public static Icon AppIcon { get; } = ReadIcon();

    public AboutDialog(bool mustAccept)
    {
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = mustAccept ? $"Welcome to {Branding.ProductName}" : $"About {Branding.ProductName}";
        Icon = AppIcon;
        Font = new Font("Segoe UI", 9f);
        ClientSize = new Size(640, 560);
        FormBorderStyle = FormBorderStyle.Sizable; // resizable: on some screens the content came out wider than the window
        StartPosition = mustAccept ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = mustAccept;

        TableLayoutPanel layout = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(16) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);

        layout.Controls.Add(new Label
        {
            Text = Branding.ProductName, Font = new Font("Segoe UI", 18f, FontStyle.Bold), ForeColor = UiPalette.Accent, AutoSize = true
        }, 0, 0);
        layout.Controls.Add(new TextBox
        {
            Text = VersionText, ReadOnly = true, Multiline = true, BorderStyle = BorderStyle.None, BackColor = BackColor,
            Dock = DockStyle.Fill, Height = Font.Height * 4 + 6, TabStop = false
        }, 0, 1);
        TextBox licenceBox = new()
        {
            Text = $"DISCLAIMER{Environment.NewLine}{Environment.NewLine}{Branding.DisclaimerText}{Environment.NewLine}{Environment.NewLine}{LicenceText}",
            ReadOnly = true, Multiline = true, WordWrap = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.White, Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 8), TabStop = false
        };
        layout.Controls.Add(licenceBox, 0, 2);

        // Anchored, not docked: a docked AutoSize flow panel in an AutoSize row collapsed to zero height, hiding Start/Exit.
        // Left-aligned: on a friend's 125 % laptop the right edge was cut off, taking Start with it.
        FlowLayoutPanel buttons = new() { Anchor = AnchorStyles.Left, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0, 8, 0, 0) };
        Button ok = new() { Text = mustAccept ? "Start" : "Close", AutoSize = true, MinimumSize = new Size(90, 28), DialogResult = DialogResult.OK };
        if (mustAccept)
        {
            _agree = new CheckBox { Text = "I have read the disclaimer and the evaluation licence, and I agree (then press Start or Enter).", AutoSize = true, Margin = new Padding(0, 4, 0, 4) };
            _agree.CheckedChanged += (_, _) => ok.Enabled = _agree.Checked;
            ok.Enabled = false;
            layout.Controls.Add(_agree, 0, 3);
            Button exit = new() { Text = "Exit", AutoSize = true, MinimumSize = new Size(90, 28), DialogResult = DialogResult.Cancel };
            buttons.Controls.AddRange([ok, exit]);
            CancelButton = exit;
        }
        else
        {
            Button copy = new() { Text = "Copy version", AutoSize = true, MinimumSize = new Size(90, 28) };
            copy.Click += (_, _) => Clipboard.SetText(VersionText);
            Button issues = new() { Text = "Known issues", AutoSize = true, MinimumSize = new Size(90, 28) };
            issues.Click += (_, _) => HelpFiles.Open(this, HelpFiles.KnownIssues);
            buttons.Controls.AddRange([ok, copy, issues]);
            CancelButton = ok;
        }
        AcceptButton = ok;
        layout.Controls.Add(buttons, 0, 4);

        // A read-only TextBox takes focus first and selects all of its text; start on a button
        // (or the agree box) instead and clear any selection.
        Control initial = _agree ?? (Control)ok;
        ActiveControl = initial;
        Shown += (_, _) =>
        {
            licenceBox.SelectionStart = 0;
            licenceBox.SelectionLength = 0;
            initial.Focus();
        };
        // UI-58: set last so the scaling pass runs once the window has its DPI
        AutoScaleDimensions = new SizeF(96F, 96F);
        DialogScreenFit.Attach(this);
    }

    internal static string VersionText =>
        $"{Branding.Tagline}{Environment.NewLine}Version {BuildInfo.Version}, build {BuildInfo.BuildId}, commit {BuildInfo.Commit}{Environment.NewLine}" +
        $"Library version {LibraryInfo.Version} ({LibraryInfo.Date}){Environment.NewLine}Data folder: {Data.AppPaths.DataRoot}";

    /// <summary>True when the user may go on: this version was accepted before, or is accepted now.</summary>
    public static bool EnsureAccepted(Func<DialogResult>? show = null)
    {
        if (UserPreferences.AcceptedLicenceVersion == BuildInfo.Version) return true;
        DialogResult result;
        if (show is not null) result = show();
        else
        {
            using AboutDialog dialog = new(mustAccept: true);
            result = dialog.ShowDialog();
        }
        if (result != DialogResult.OK) return false;
        UserPreferences.AcceptedLicenceVersion = BuildInfo.Version;
        return true;
    }

    private static Stream Resource(string name) =>
        typeof(AboutDialog).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"The program file is incomplete: {name} is missing.");

    internal static string ReadText(string name)
    {
        using StreamReader reader = new(Resource(name), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static Icon ReadIcon()
    {
        using Stream stream = Resource("TUNDRA.ico");
        return new Icon(stream);
    }
}
