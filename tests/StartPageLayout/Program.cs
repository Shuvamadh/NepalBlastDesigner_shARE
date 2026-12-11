using NepalBlastDesigner.UI;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetHighDpiMode(args.Contains("unaware") ? HighDpiMode.DpiUnaware : HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Verify("1920x1008", false, []);
        Verify("1920x1008", false, [@"C:\Example\Example.nbdproj"]);
        Verify("800x430", true, []);
        Verify("800x430", true, [@"C:\Example\Example.nbdproj"]);
        VerifyModalKeys(openRecent: false);
        VerifyModalKeys(openRecent: true);
    }

    private static void VerifyModalKeys(bool openRecent)
    {
        const string selectedPath = @"C:\Example\Second.nbdproj";
        using StartPageDialog dialog = new([@"C:\Example\First.nbdproj", selectedPath]);
        dialog.Shown += (_, _) => dialog.BeginInvoke(() =>
        {
            var list = Descendants(dialog).OfType<ListBox>().Single();
            list.SelectedIndex = 1;
            list.Focus();
            var key = openRecent ? Keys.Enter : Keys.Escape;
            var message = Message.Create(list.Handle, 0x0100 /* WM_KEYDOWN */, (IntPtr)key, IntPtr.Zero);
            if (!list.PreProcessMessage(ref message))
                SendMessage(list.Handle, message.Msg, message.WParam, message.LParam);
            // An unhandled key should fail the check without leaving a modal window open.
            if (dialog.DialogResult == DialogResult.None) dialog.DialogResult = DialogResult.Abort;
        });
        var result = dialog.ShowDialog();
        if (result != (openRecent ? DialogResult.OK : DialogResult.Cancel) ||
            dialog.Choice != (openRecent ? StartPageChoice.OpenRecent : StartPageChoice.None) ||
            dialog.SelectedRecentPath != (openRecent ? selectedPath : null))
            throw new InvalidOperationException($"Unexpected modal keyboard result {result}, choice {dialog.Choice}.");
        Console.WriteLine($"PASS modal keyboard action: {result}.");
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr key, IntPtr flags);

    private static void Verify(string area, bool expectScroll, string[] recents)
    {
        Environment.SetEnvironmentVariable("ROUNDCAD_WORKAREA", area);
        using StartPageDialog dialog = new(recents);
        dialog.Show();
        Application.DoEvents();
        Console.WriteLine($"Bounds {dialog.Bounds}; client {dialog.ClientSize}.");
        var close = (Button)dialog.CancelButton!;
        var footer = close.Parent!;
        if (!dialog.ClientRectangle.Contains(footer.Bounds) || !footer.ClientRectangle.Contains(close.Bounds) || close.Width < 60)
            throw new InvalidOperationException($"Close button falls outside footer at {dialog.DeviceDpi} DPI and {area}: {close.Bounds}, footer {footer.ClientRectangle}.");
        var host = (Panel)dialog.Controls.OfType<TableLayoutPanel>().Single(panel => panel.Dock == DockStyle.Fill).GetControlFromPosition(0, 0)!;
        var cards = host.Controls.OfType<FlowLayoutPanel>().Single();
        if (cards.Controls.Count != 4 || host.VerticalScroll.Visible != expectScroll)
            throw new InvalidOperationException($"Unexpected scrolling at {dialog.DeviceDpi} DPI and {area}: host {host.ClientSize}, cards {cards.Size}, scroll {host.VerticalScroll.Visible}.");
        var last = cards.Controls[^1];
        foreach (Button card in cards.Controls)
        {
            int textWidth = card.ClientSize.Width - card.Padding.Horizontal - 8;
            var textSize = TextRenderer.MeasureText(card.Text, card.Font, new Size(textWidth, int.MaxValue), TextFormatFlags.WordBreak);
            if (card.ClientSize.Height < textSize.Height + card.Padding.Vertical)
                throw new InvalidOperationException($"Card caption clipped at {dialog.DeviceDpi} DPI in {area}: '{card.Text}' needs {textSize.Height}px, available {card.ClientSize.Height}px.");
        }
        var tabKey = typeof(Form).GetMethod("ProcessDialogKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var recentLists = Descendants(dialog).OfType<ListBox>().ToArray();
        if (recentLists.Length != Math.Min(1, recents.Length))
            throw new InvalidOperationException("Recent-project list should be present only when populated.");
        Control[] expected = [.. cards.Controls.Cast<Button>(), close, footer.Controls.OfType<CheckBox>().Single(), .. recentLists];
        foreach (var key in new[] { Keys.Tab, Keys.Shift | Keys.Tab })
        {
            close.Focus();
            var visited = new HashSet<Control>();
            for (int step = 0; step <= expected.Length; step++)
            {
                tabKey.Invoke(dialog, [key]);
                var focused = expected.SingleOrDefault(control => control.Focused);
                if (focused is not null) visited.Add(focused);
            }
            if (!expected.All(visited.Contains)) throw new InvalidOperationException($"Incomplete focus traversal for {key}.");
        }
        host.ScrollControlIntoView(last);
        if (!host.ClientRectangle.Contains(host.RectangleToClient(last.RectangleToScreen(last.ClientRectangle))))
            throw new InvalidOperationException("Last action card cannot be brought fully into view.");
        if (Environment.GetEnvironmentVariable("START_PAGE_SCREENSHOTS") is { Length: > 0 } output)
        {
            Directory.CreateDirectory(output);
            host.ScrollControlIntoView(cards.Controls[0]);
            using Bitmap image = new(dialog.Width, dialog.Height);
            dialog.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
            image.Save(Path.Combine(output, $"start-{dialog.DeviceDpi}-{area}-{recents.Length}.png"));
        }
        Console.WriteLine($"PASS {dialog.DeviceDpi} DPI, {area}, scroll {host.VerticalScroll.Visible}, recent projects {recents.Length}.");
        dialog.Close();
    }

    private static IEnumerable<Control> Descendants(Control parent) =>
        parent.Controls.Cast<Control>().SelectMany(child => Descendants(child).Prepend(child));
}

namespace NepalBlastDesigner.UI
{
    // Keep test runs independent of the user's saved preferences.
    internal static class UserPreferences
    {
        public static bool ShowStartPage { get; set; } = true;
    }
}
