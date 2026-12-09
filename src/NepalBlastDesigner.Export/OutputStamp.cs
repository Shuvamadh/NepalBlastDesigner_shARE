using System.Text;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Export;

/// <summary>
/// EXP-6: the items every output must carry: approval status, program version and build, library version and the
/// full disclaimer. Every exporter takes them from here, so an output cannot show a shorter or older text.
/// </summary>
public static class OutputStamp
{
    /// <summary>Text drawn across the output: "DRAFT", "NOT READY" or empty.</summary>
    public static string Watermark(BlastDesign design) => DesignApproval.Stamp(design);

    public static string StatusLine(BlastDesign? design) => design is null
        ? "Status: project data, not a blast design"
        : $"Status: {DesignApproval.StatusText(design)}";

    public static string ProgramLine => $"Produced with: {BuildInfo.Display}";
    public static string LibraryLine => $"Library version: {LibraryInfo.Version}";
    public static string DisclaimerLine => $"Disclaimer: {Branding.DisclaimerText}";

    /// <summary>The four items, one per line, in a fixed order. No design = a library or record list.</summary>
    public static IReadOnlyList<string> Lines(BlastDesign? design) => [StatusLine(design), ProgramLine, LibraryLine, DisclaimerLine];

    /// <summary>Appends the items after the table. Each line is one cell that starts with '#'; <see cref="CsvImporter"/> skips such rows.</summary>
    public static string WithCsvTrailer(string csv, BlastDesign? design)
    {
        StringBuilder sb = new(csv);
        if (csv.Length > 0 && csv[^1] != '\n') sb.AppendLine();
        sb.AppendLine();
        foreach (string line in Lines(design))
            sb.Append("\"# ").Append(line.Replace("\"", "\"\"").Replace('\r', ' ').Replace('\n', ' ')).AppendLine("\"");
        return sb.ToString();
    }

    internal static void WriteCsv(string path, string csv, BlastDesign? design) =>
        File.WriteAllText(path, WithCsvTrailer(csv, design), Encoding.UTF8);
}
