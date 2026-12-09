using System.IO.Compression;
using System.Text;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Data;

/// <summary>
/// INF-30: builds the one zip a tester sends by hand when something goes wrong: the project, the log files, the
/// version and a screenshot of the window. Nothing is sent anywhere; the zip is written to a folder the user chooses.
/// </summary>
public static class ProblemReport
{
    public const string VersionEntry = "version.txt";
    public const string ScreenshotEntry = "screenshot.png";
    public const string ProjectFolder = "project/";
    public const string LogFolder = "logs/";

    public static string DefaultFileName() => $"RoundCAD_problem_report_{DateTime.Now:yyyyMMdd_HHmmss}.zip";

    /// <summary>Version, build, commit and library version, one item per line.</summary>
    public static string VersionText(string? notes = null)
    {
        StringBuilder sb = new();
        sb.AppendLine($"Program: {BuildInfo.Display}");
        sb.AppendLine($"Version: {BuildInfo.Version}");
        sb.AppendLine($"Build: {BuildInfo.BuildId}");
        sb.AppendLine($"Commit: {BuildInfo.Commit}");
        sb.AppendLine($"Library version: {LibraryInfo.Version}");
        sb.AppendLine($"Created: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"Operating system: {Environment.OSVersion}");
        if (!string.IsNullOrWhiteSpace(notes)) sb.AppendLine().AppendLine(notes);
        return sb.ToString();
    }

    /// <summary>The log files of this program: the crash log beside the program and the files in the log folder.</summary>
    public static IReadOnlyList<string> FindLogs()
    {
        List<string> logs = [];
        try
        {
            string beside = Path.Combine(AppContext.BaseDirectory, "RoundCAD.crash.log");
            if (File.Exists(beside)) logs.Add(beside);
            if (Directory.Exists(AppPaths.LogRoot))
                logs.AddRange(Directory.GetFiles(AppPaths.LogRoot, "*.log"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return logs.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Writes the zip. <paramref name="projectFile"/> is a copy the caller saved; a missing one (or missing screenshot) is
    /// left out and said so in version.txt. Returns <paramref name="zipPath"/>.
    /// </summary>
    public static string Create(string zipPath, string? projectFile, IEnumerable<string> logFiles, byte[]? screenshotPng, string? notes = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(zipPath))!);
        if (File.Exists(zipPath)) File.Delete(zipPath);
        List<string> missing = [];
        using (ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            if (projectFile is not null && File.Exists(projectFile)) AddFile(zip, ProjectFolder + Path.GetFileName(projectFile), projectFile);
            else missing.Add("project file");

            int n = 0;
            foreach (string log in logFiles)
            {
                try { AddFile(zip, $"{LogFolder}{++n}_{Path.GetFileName(log)}", log); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { missing.Add($"log {Path.GetFileName(log)}"); }
            }
            if (n == 0) AddText(zip, LogFolder + "no_logs.txt", "No log file exists yet: the program has not recorded an error.");

            if (screenshotPng is { Length: > 0 })
            {
                using Stream s = zip.CreateEntry(ScreenshotEntry).Open();
                s.Write(screenshotPng);
            }
            else missing.Add("screenshot");

            string extra = missing.Count == 0 ? "" : "Not included: " + string.Join(", ", missing) + ".";
            AddText(zip, VersionEntry, VersionText(string.Join(Environment.NewLine, new[] { notes, extra }.Where(t => !string.IsNullOrWhiteSpace(t)))));
        }
        return zipPath;
    }

    private static void AddFile(ZipArchive zip, string name, string path)
    {
        using FileStream input = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using Stream output = zip.CreateEntry(name).Open();
        input.CopyTo(output);
    }

    private static void AddText(ZipArchive zip, string name, string text)
    {
        using Stream s = zip.CreateEntry(name).Open();
        s.Write(new UTF8Encoding(false).GetBytes(text));
    }
}
