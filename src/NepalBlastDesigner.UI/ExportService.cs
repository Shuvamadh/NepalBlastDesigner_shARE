using NepalBlastDesigner.Export;

namespace NepalBlastDesigner.UI;

internal static class ExportService
{
    public static bool TryPickSavePath(IWin32Window owner, string filter, string suggestedFileName, out string path)
    {
        using SaveFileDialog dialog = new() { Filter = filter, FileName = suggestedFileName };
        if (dialog.ShowDialog(owner) != DialogResult.OK)
        {
            path = "";
            return false;
        }
        path = dialog.FileName;
        return true;
    }

    /// <summary>Opens a folder in the file explorer. Never throws; a folder that is gone is ignored.</summary>
    public static void OpenFolder(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = folder, UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { CrashLog.Write(ex); }
    }

    public static bool TryPickOpenPath(IWin32Window owner, string filter, out string path)
    {
        using OpenFileDialog dialog = new() { Filter = filter };
        if (dialog.ShowDialog(owner) != DialogResult.OK)
        {
            path = "";
            return false;
        }
        path = dialog.FileName;
        return true;
    }

    /// <summary>
    /// Reads a CSV with an importer that reports row errors (DAT-8: all or nothing). The preview dialog lists the rows
    /// that read cleanly and every row error; Import is enabled only when there are no errors. A refused file, a file with
    /// any bad row, an empty file or Cancel imports nothing and returns false.
    /// </summary>
    public static bool TryImportCsv<T>(IWin32Window owner, string filter, Func<string, CsvImportResult<T>> read,
        string failedTitle, string emptyTitle, string emptyMessage, out List<T> imported, Func<T, string>? describe = null)
    {
        imported = [];
        if (!TryPickOpenPath(owner, filter, out string path)) return false;

        string nl = Environment.NewLine + Environment.NewLine;
        CsvImportResult<T> result;
        try
        {
            result = read(path);
        }
        catch (Exception ex)
        {
            MessageBox.Show(failedTitle + nl + ex.Message, "Import Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }

        if (result.Refused)
        {
            MessageBox.Show(failedTitle + nl + result.ErrorSummary(), "Import Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }

        if (result.Rows.Count == 0 && result.Errors.Count == 0)
        {
            MessageBox.Show(emptyMessage, emptyTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        using CsvImportPreviewDialog preview = new(emptyTitle + " - preview",
            [.. result.Rows.Select(r => describe?.Invoke(r) ?? r?.ToString() ?? "")], result.Errors, result.Report());
        if (preview.ShowDialog(owner) != DialogResult.OK || !result.CanImport) return false;

        imported = result.Rows;
        return true;
    }
}
