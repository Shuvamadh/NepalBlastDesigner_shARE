using NepalBlastDesigner.Core;
using NepalBlastDesigner.Export;

namespace NepalBlastDesigner.UI;

/// <summary>EXP-5 and UI-35: approval of the round, and what the title bar says.</summary>
public sealed partial class MainForm
{
    private void OpenApprovalDialog()
    {
        if (_design is null || _designStale)
        {
            MessageBox.Show(this, _design is null ? "Compute a design first." : "The input changed after the last computation. Compute again, then set the approval.",
                "Approval", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using ApprovalDialog dialog = new(_design);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        SetApproval(dialog.Status, dialog.By, dialog.Note, dialog.Date);
    }

    private void SetApproval(ApprovalStatus status, string by, string note, DateTime date)
    {
        DesignApproval.Set(_design!, status, by, note, date);
        MarkDirty();
        RefreshAfterStatusChange();
        _statusText.Text = $"Status of this round: {DesignApproval.StatusText(_design!)}";
    }

    /// <summary>The project rule is copied to the design, so that exporters need no project settings.</summary>
    private void ApplyApprovalRule()
    {
        if (_design is null || _design.RequiresApproval == _projectSettings.RequireEngineerApprovalForExports) return;
        _design.RequiresApproval = _projectSettings.RequireEngineerApprovalForExports;
        RefreshAfterStatusChange();
    }

    private void RefreshAfterStatusChange()
    {
        if (_design is null) return;
        _outputPage.LoadDesign(_design, _designStale);
        UpdateReportPreview(_design);
        RefreshDesignBasis();
        _canvas.Invalidate();
    }

    /// <summary>For example "*headrace - Project / Tunnel - RoundCAD 0.9.0-beta.1". The star marks unsaved changes (UI-35, UI-41).</summary>
    private void UpdateTitle()
    {
        string file = _projectPath is not null ? Path.GetFileNameWithoutExtension(_projectPath) : _suggestedFileName is not null ? Path.GetFileNameWithoutExtension(_suggestedFileName) : "Untitled";
        string project = _input.ProjectName.Trim();
        string tunnel = _input.TunnelName.Trim();
        if (project.Equals(file, StringComparison.OrdinalIgnoreCase)) project = "";
        string names = project.Length > 0 && tunnel.Length > 0 ? $"{project} / {tunnel}" : project.Length > 0 ? project : tunnel;
        string title = names.Length == 0 ? file : $"{file} - {names}";
        string text = $"{(_isDirty ? "*" : "")}{title} - {Branding.ProductName} {BuildInfo.Version}";
        if (Text != text) Text = text;
    }

    private void ShowAbout()
    {
        using AboutDialog dialog = new(mustAccept: false);
        dialog.ShowDialog(this);
    }

    private void CopyCanvasToClipboard()
    {
        using Bitmap picture = new(_canvas.Width, _canvas.Height);
        _canvas.DrawToBitmap(picture, new Rectangle(Point.Empty, picture.Size));
        if (_design is null) Clipboard.SetImage(picture);
        else
        {
            using Bitmap stamped = OutputStampPainter.WithStamp(picture, _design);
            Clipboard.SetImage(stamped);
        }
        _statusText.Text = "Drawing copied to the clipboard.";
    }

    /// <summary>A copied table carries the same four lines as a CSV file.</summary>
    private string WithTableTrailer(string table) =>
        table + Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, OutputStamp.Lines(_design));
}
