using System.Text;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Export;

/// <summary>
/// ENG-21: reads a detonator series CSV (the columns of Core/Library/detonator_series.csv, one row per delay number) into
/// series definitions. All or nothing (DAT-8): a bad cell, a series whose rows disagree on kind, name or source, a repeated
/// number or an id that a shipped, generic or custom series already has leaves <see cref="CsvImportResult{T}.CanImport"/> false.
/// </summary>
public static class DetonatorSeriesCsv
{
    private static readonly CsvColumn[] Columns =
    [
        new("SeriesId"), new("Kind"), new("DisplayName"), new("Number"), new("NominalMs"), new("Source")
    ];

    private static readonly string[] RequiredColumns = ["SeriesId", "Kind", "DisplayName", "Number", "NominalMs", "Source"];

    private sealed record Row(int Line, string Id, DetonatorSeriesKind Kind, string Name, int Number, double Ms, string Source);

    public static CsvImportResult<DetonatorSeriesDefinition> ParseStringWithErrors(string csv)
    {
        CsvImportResult<Row> rows = CsvImporter.Run(csv, Columns, RequiredColumns, (r, next) =>
        {
            int number = r.Int("Number", 0);
            double ms = r.Double("NominalMs", 0);
            if (number < 0) r.AddProblem("Number", "must be 0 or more");
            if (ms < 0) r.AddProblem("NominalMs", "must be 0 or more");
            return new Row(next, r.Text("SeriesId"), r.Enum("Kind", DetonatorSeriesKind.ShortDelay), r.Text("DisplayName"), number, ms, r.Text("Source"));
        });

        CsvImportResult<DetonatorSeriesDefinition> result = new() { Refused = rows.Refused };
        result.Errors.AddRange(rows.Errors);
        if (rows.Refused) return result;

        HashSet<string> reserved = new(DetonatorSeriesCatalog.ReservedIds(), StringComparer.OrdinalIgnoreCase);
        foreach (IGrouping<string, Row> group in rows.Rows.GroupBy(r => r.Id, StringComparer.OrdinalIgnoreCase))
        {
            List<string> problems = [];
            Row first = group.First();
            if (reserved.Contains(group.Key)) problems.Add("that id belongs to a shipped, generic or custom series; use another id");
            if (group.Any(r => r.Kind != first.Kind)) problems.Add("its rows disagree on Kind");
            if (group.Any(r => r.Name != first.Name)) problems.Add("its rows disagree on DisplayName");
            if (group.Any(r => r.Source != first.Source)) problems.Add("its rows disagree on Source");
            if (group.GroupBy(r => r.Number).Any(g => g.Count() > 1)) problems.Add("a Number is listed twice");
            if (problems.Count > 0)
            {
                result.Errors.Add($"Series '{group.Key}': {string.Join("; ", problems)}.");
                continue;
            }
            result.Rows.Add(new DetonatorSeriesDefinition(first.Id, first.Name, first.Kind,
                [.. group.OrderBy(r => r.Number).Select(r => new DetonatorDelayStep(r.Number, r.Ms))], first.Source));
        }
        return result;
    }

    public static CsvImportResult<DetonatorSeriesDefinition> ReadWithErrors(string path) =>
        ParseStringWithErrors(File.ReadAllText(path, Encoding.UTF8));

    /// <summary>One line for the import preview.</summary>
    public static string Describe(DetonatorSeriesDefinition s) =>
        $"{s.DisplayName} [{s.Id}] - {(s.Kind == DetonatorSeriesKind.ShortDelay ? "short delay" : "long period")}, {s.Steps.Count} numbers" +
        (s.Steps.Count > 0 ? $" ({s.Steps.Min(x => x.NominalMs):0}-{s.Steps.Max(x => x.NominalMs):0} ms)" : "");
}
