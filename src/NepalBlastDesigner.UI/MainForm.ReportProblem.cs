using System.Drawing.Imaging;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Data;

namespace NepalBlastDesigner.UI;

/// <summary>INF-30: "Report a problem" writes one zip with the project, the logs, the version and a screenshot. No network call.</summary>
public sealed partial class MainForm
{
    private void ReportProblem()
    {
        using FolderBrowserDialog dialog = new()
        {
            Description = "Choose the folder for the problem report (a zip file). Send it to the developer by hand.",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            SelectedPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        RunCommand("Report a problem", () =>
        {
            string zip = ReportProblemTo(dialog.SelectedPath);
            if (!UnattendedMode)
                MessageBox.Show(this, $"The problem report was written to:\n{zip}\n\nNothing was sent. Please send this file to the developer by hand.",
                    "Report a problem", MessageBoxButtons.OK, MessageBoxIcon.Information);
        });
    }

    /// <summary>Writes the report zip into <paramref name="folder"/> and returns its path.</summary>
    internal string ReportProblemTo(string folder)
    {
        string temp = Path.Combine(Path.GetTempPath(), "roundcad_report_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            // The same serialisation as autosave, so an unsaved project is included as it stands.
            string? project = null;
            string? note = null;
            try
            {
                _input = ReadInput();
                ProjectDocument document = BuildProjectDocument();
                string name = SafeFileName(string.IsNullOrWhiteSpace(_input.ProjectName) ? "project" : _input.ProjectName) + ".nbdproj";
                project = Path.Combine(temp, name);
                Task.Run(() => new LocalProjectStore().SaveProjectAsync(project, document)).GetAwaiter().GetResult();
                note = _projectPath is null ? "Project: not saved to a file yet; serialised from the open design." : $"Project file on disk: {_projectPath}";
            }
            catch (Exception ex)
            {
                project = null;
                note = "Project could not be serialised: " + ex.Message;
            }

            byte[]? png = null;
            try
            {
                using Bitmap shot = new(Math.Max(1, Width), Math.Max(1, Height));
                DrawToBitmap(shot, new Rectangle(Point.Empty, shot.Size));
                using MemoryStream ms = new();
                shot.Save(ms, ImageFormat.Png);
                png = ms.ToArray();
            }
            catch (Exception ex) when (ex is ArgumentException or System.Runtime.InteropServices.ExternalException) { }

            return ProblemReport.Create(Path.Combine(folder, ProblemReport.DefaultFileName()), project, ProblemReport.FindLogs(), png, note);
        }
        finally
        {
            try { Directory.Delete(temp, true); } catch (IOException) { }
        }
    }
}
