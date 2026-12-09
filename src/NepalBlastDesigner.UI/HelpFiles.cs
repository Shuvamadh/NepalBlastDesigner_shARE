using System.Diagnostics;

namespace NepalBlastDesigner.UI;

/// <summary>DOC-9: opens the help files that ship next to the exe. Offline: a local file only, no network.</summary>
internal static class HelpFiles
{
    public const string QuickStart = "QUICK_START.md";
    public const string KnownIssues = "KNOWN_ISSUES.md";

    public static string PathOf(string name) => Path.Combine(AppContext.BaseDirectory, name);

    /// <summary>Opens the file with the program Windows associates with .md; if there is none, with Notepad.</summary>
    public static void Open(IWin32Window? owner, string name)
    {
        string path = PathOf(name);
        if (!File.Exists(path))
        {
            MessageBox.Show(owner, $"The help file {name} is missing from the program folder ({AppContext.BaseDirectory}).", "Help", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            try { Process.Start(new ProcessStartInfo("notepad.exe", $"\"{path}\"") { UseShellExecute = true }); }
            catch (Exception inner) when (inner is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                MessageBox.Show(owner, $"Could not open {name}: {inner.Message}{Environment.NewLine}Open it from {path}.", "Help", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
