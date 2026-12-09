using System.Globalization;
using System.Text;

namespace NepalBlastDesigner.Intelligence;

/// <summary>
/// CSV export for the FieldResultAnalyzer learning summaries (FABLE5 W2 item 4/5: "learning
/// dashboards ... as data services + CSV export (dashboard UI comes later via the ribbon Results
/// tab)"). This project has no UI dependency, so export lives here as plain data services rather
/// than in NepalBlastDesigner.Export (which is Codex-owned this round) - a future ribbon Results
/// tab can call FieldResultAnalyzer directly for in-app display and these methods when the
/// engineer wants a CSV to take away.
/// </summary>
public static class LearningSummaryCsvExporter
{
    public static string BuildPullEfficiencyByRockClassCsv(IEnumerable<PullEfficiencySummary> summaries) =>
        BuildPullStyleCsv("RockClass", summaries);

    public static string BuildCutMethodPerformanceCsv(IEnumerable<PullEfficiencySummary> summaries) =>
        BuildPullStyleCsv("CutMethod/Equipment", summaries);

    public static string BuildOverbreakByGeologyCsv(IEnumerable<OverbreakSummary> summaries)
    {
        StringBuilder sb = new();
        sb.AppendLine("Geology,Count,AverageOverbreakM,DataQuality");
        foreach (OverbreakSummary s in summaries)
        {
            sb.AppendLine(string.Join(",", Csv(s.GroupName), s.Count.ToString(CultureInfo.InvariantCulture),
                s.AverageOverbreak.ToString("F3", CultureInfo.InvariantCulture), s.Quality));
        }
        return sb.ToString();
    }

    public static string BuildCycleTimeByEquipmentCsv(IEnumerable<CycleTimeSummary> summaries)
    {
        StringBuilder sb = new();
        sb.AppendLine("Equipment/CutMethod,Count,AverageCycleTimeHours,DataQuality");
        foreach (CycleTimeSummary s in summaries)
        {
            sb.AppendLine(string.Join(",", Csv(s.GroupName), s.Count.ToString(CultureInfo.InvariantCulture),
                s.AverageCycleTimeHours.ToString("F2", CultureInfo.InvariantCulture), s.Quality));
        }
        return sb.ToString();
    }

    public static string BuildWarningAccuracyCsv(IEnumerable<WarningAccuracySummary> summaries)
    {
        StringBuilder sb = new();
        sb.AppendLine("Group,Count,AveragePullEfficiency,AverageOverbreakM,AbnormalEventRate,DataQuality");
        foreach (WarningAccuracySummary s in summaries)
        {
            sb.AppendLine(string.Join(",", Csv(s.GroupName), s.Count.ToString(CultureInfo.InvariantCulture),
                s.AveragePullEfficiency.ToString("F3", CultureInfo.InvariantCulture),
                s.AverageOverbreak.ToString("F3", CultureInfo.InvariantCulture),
                s.AbnormalEventRate.ToString("P1", CultureInfo.InvariantCulture), s.Quality));
        }
        return sb.ToString();
    }

    /// <summary>Every summary in one CSV (blank line + a header row between sections), for a
    /// single "download everything" action rather than five separate files.</summary>
    public static string BuildCombinedCsv(IEnumerable<LearningRecord> records)
    {
        List<LearningRecord> source = [.. records];
        StringBuilder sb = new();
        sb.AppendLine("# Pull efficiency by rock class");
        sb.Append(BuildPullEfficiencyByRockClassCsv(FieldResultAnalyzer.PullEfficiencyByRockClass(source)));
        sb.AppendLine();
        sb.AppendLine("# Overbreak by geology");
        sb.Append(BuildOverbreakByGeologyCsv(FieldResultAnalyzer.OverbreakByGeology(source)));
        sb.AppendLine();
        sb.AppendLine("# Cut-method performance");
        sb.Append(BuildCutMethodPerformanceCsv(FieldResultAnalyzer.CutMethodPerformance(source)));
        sb.AppendLine();
        sb.AppendLine("# Cycle time by equipment");
        sb.Append(BuildCycleTimeByEquipmentCsv(FieldResultAnalyzer.CycleTimeByEquipment(source)));
        sb.AppendLine();
        sb.AppendLine("# Warning accuracy");
        sb.Append(BuildWarningAccuracyCsv(FieldResultAnalyzer.WarningAccuracy(source)));
        return sb.ToString();
    }

    private static string BuildPullStyleCsv(string groupHeader, IEnumerable<PullEfficiencySummary> summaries)
    {
        StringBuilder sb = new();
        sb.AppendLine($"{groupHeader},Count,AveragePullEfficiency,DataQuality");
        foreach (PullEfficiencySummary s in summaries)
        {
            sb.AppendLine(string.Join(",", Csv(s.GroupName), s.Count.ToString(CultureInfo.InvariantCulture),
                s.AveragePullEfficiency.ToString("F3", CultureInfo.InvariantCulture), s.Quality));
        }
        return sb.ToString();
    }

    private static string Csv(string value) =>
        value.Contains(',') || value.Contains('"')
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;
}
