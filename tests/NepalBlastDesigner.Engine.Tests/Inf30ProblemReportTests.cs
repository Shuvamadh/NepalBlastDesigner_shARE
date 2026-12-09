using System.IO.Compression;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Data;

// INF-30: the problem report zip holds the project, the logs, the version and the screenshot, and needs no network.
internal static class Inf30ProblemReportTests
{
    public static void All()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nbd_inf30_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string project = Path.Combine(dir, "round.nbdproj"), log = Path.Combine(dir, "RoundCAD.crash.log");
            File.WriteAllText(project, "{}");
            File.WriteAllText(log, "boom");
            byte[] png = [0x89, (byte)'P', (byte)'N', (byte)'G'];
            string zip = ProblemReport.Create(Path.Combine(dir, "out", "report.zip"), project, [log], png);

            using ZipArchive archive = ZipFile.OpenRead(zip);
            string[] names = archive.Entries.Select(e => e.FullName).ToArray();
            Check.That(names.Contains(ProblemReport.ProjectFolder + "round.nbdproj"), "The zip has no project file.");
            Check.That(names.Contains(ProblemReport.LogFolder + "1_RoundCAD.crash.log"), "The zip has no log.");
            Check.That(names.Contains(ProblemReport.ScreenshotEntry), "The zip has no screenshot.");
            Check.That(names.Contains(ProblemReport.VersionEntry), "The zip has no version.txt.");
            using StreamReader reader = new(archive.GetEntry(ProblemReport.VersionEntry)!.Open());
            string version = reader.ReadToEnd();
            Check.That(version.Contains(BuildInfo.Version) && version.Contains(BuildInfo.Commit) && version.Contains(LibraryInfo.Version), "version.txt lacks version, commit or library version.");

            string bare = ProblemReport.Create(Path.Combine(dir, "bare.zip"), null, [], null);
            using ZipArchive minimal = ZipFile.OpenRead(bare);
            using StreamReader note = new(minimal.GetEntry(ProblemReport.VersionEntry)!.Open());
            Check.That(note.ReadToEnd().Contains("Not included: project file", StringComparison.Ordinal), "A missing project must be said in version.txt.");
        }
        finally { Directory.Delete(dir, true); }
    }
}
