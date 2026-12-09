using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Intelligence;

public sealed record LearningRecord(LearningFeatureSnapshot Features, FieldResult Result);
public sealed record PullEfficiencySummary(string GroupName, int Count, double AveragePullEfficiency, DataQualityGrade Quality);
public sealed record OverbreakSummary(string GroupName, int Count, double AverageOverbreak, DataQualityGrade Quality);
public sealed record CycleTimeSummary(string GroupName, int Count, double AverageCycleTimeHours, DataQualityGrade Quality);
public sealed record WarningAccuracySummary(string GroupName, int Count, double AveragePullEfficiency, double AverageOverbreak, double AbnormalEventRate, DataQualityGrade Quality);

/// <summary>A result paired with the features of the design it was fired under (DAT-2). Results that are
/// not bound to a design snapshot cannot be paired; they are counted, never guessed.</summary>
public sealed record LearningPairing(List<LearningRecord> Records, int UnboundCount);

public static class LearningPairer
{
    /// <summary>Pairs each result with the features its own snapshot gives. A result with no snapshot (old
    /// file, or the snapshot is gone) is left out and counted. FieldResult carries only PlannedAdvance
    /// and structural fields, no rock mass class, so there is nothing safe to fall back to.</summary>
    public static LearningPairing Pair(IEnumerable<FieldResult> results, Func<FieldResult, LearningFeatureSnapshot?> featuresFor)
    {
        List<LearningRecord> records = [];
        int unbound = 0;
        foreach (FieldResult result in results)
        {
            LearningFeatureSnapshot? features = featuresFor(result);
            if (features is null) { unbound++; continue; }
            records.Add(new LearningRecord(features, result));
        }
        return new LearningPairing(records, unbound);
    }
}

public static class FieldResultAnalyzer
{
    public static List<PullEfficiencySummary> PullEfficiencyByRockClass(IEnumerable<LearningRecord> records)
    {
        return records
            .Where(r => DataQualityChecker.IsCalibrationEligible(r.Result, r.Features))
            .GroupBy(r => RockClass(r.Features))
            .Select(g => new PullEfficiencySummary(g.Key, g.Count(), g.Average(r => Pull(r)), Quality(g.Count())))
            .OrderBy(r => r.GroupName)
            .ToList();
    }

    public static List<OverbreakSummary> OverbreakByGeology(IEnumerable<LearningRecord> records)
    {
        return records
            .Where(r => DataQualityChecker.IsCalibrationEligible(r.Result, r.Features))
            .GroupBy(r => $"{r.Features.RockType} / {r.Features.WeatheringGrade}")
            .Select(g => new OverbreakSummary(g.Key, g.Count(), g.Average(r => Math.Max(0, r.Result.MeasuredOverbreak)), Quality(g.Count())))
            .OrderBy(r => r.GroupName)
            .ToList();
    }

    public static List<PullEfficiencySummary> CutMethodPerformance(IEnumerable<LearningRecord> records)
    {
        return records
            .Where(r => DataQualityChecker.IsCalibrationEligible(r.Result, r.Features))
            .GroupBy(r => $"{r.Features.CutMethod} / {r.Features.DrillingEquipment}")
            .Select(g => new PullEfficiencySummary(g.Key, g.Count(), g.Average(r => Pull(r)), Quality(g.Count())))
            .OrderByDescending(r => r.AveragePullEfficiency)
            .ToList();
    }

    public static List<CycleTimeSummary> CycleTimeByEquipment(IEnumerable<LearningRecord> records)
    {
        return records
            .Where(r => r.Result.TotalCycleTimeHours > 0)
            .Where(r => DataQualityChecker.IsCalibrationEligible(r.Result, r.Features))
            .GroupBy(r => $"{Display(r.Result.DrillJumboType, r.Features.DrillingEquipment.ToString())} / {r.Features.CutMethod}")
            .Select(g => new CycleTimeSummary(g.Key, g.Count(), g.Average(r => r.Result.TotalCycleTimeHours), Quality(g.Count())))
            .OrderBy(r => r.AverageCycleTimeHours)
            .ToList();
    }

    /// <summary>Do the engine's own design warnings (LearningFeatureSnapshot.WarningCount, captured
    /// at compute time) actually predict worse field outcomes? Groups verified records into "had
    /// design warnings" vs "no design warnings" and compares pull efficiency, overbreak, and the
    /// raw abnormal-event rate between the two groups - unlike the other summaries, records with
    /// AbnormalEvent=true are deliberately INCLUDED here (in the denominator and the rate itself),
    /// not excluded as low-quality, since the abnormal-event rate is exactly the signal being
    /// checked. If warnings are doing their job, the "had warnings" group should show a
    /// meaningfully worse abnormal-event rate and/or lower average pull efficiency than "no
    /// warnings" - this summary does not itself judge that; it just reports the comparable numbers
    /// for an engineer to read (FABLE5 W2 item 4/5).</summary>
    public static List<WarningAccuracySummary> WarningAccuracy(IEnumerable<LearningRecord> records)
    {
        return records
            .Where(r => r.Result.RecordType == RecordType.Production)
            .Where(r => !string.IsNullOrWhiteSpace(r.Result.VerifiedBy) && r.Result.VerificationDate is not null)
            .GroupBy(r => r.Features.WarningCount > 0 ? "Had design warnings" : "No design warnings")
            .Select(g => new WarningAccuracySummary(
                g.Key,
                g.Count(),
                g.Where(r => !r.Result.AbnormalEvent && r.Result.ActualAdvance > 0 && r.Features.PlannedAdvance > 0)
                    .Select(Pull).DefaultIfEmpty(0).Average(),
                g.Where(r => r.Result.MeasuredOverbreak > 0).Select(r => r.Result.MeasuredOverbreak).DefaultIfEmpty(0).Average(),
                g.Count(r => r.Result.AbnormalEvent) / (double)g.Count(),
                Quality(g.Count())))
            .OrderBy(r => r.GroupName)
            .ToList();
    }

    private static double Pull(LearningRecord record) =>
        record.Result.PullEfficiency > 0 ? record.Result.PullEfficiency : record.Result.ActualAdvance / Math.Max(0.01, record.Features.PlannedAdvance);

    private static string RockClass(LearningFeatureSnapshot f)
    {
        if (f.QValue > 0) return f.QValue switch { < 1 => "Q < 1", < 4 => "Q 1-4", < 10 => "Q 4-10", _ => "Q > 10" };
        return f.RMR switch { < 40 => "RMR < 40", < 60 => "RMR 40-60", _ => "RMR > 60" };
    }

    private static DataQualityGrade Quality(int count) => count >= 20 ? DataQualityGrade.A : count >= 10 ? DataQualityGrade.B : count >= 5 ? DataQualityGrade.C : DataQualityGrade.D;

    private static string Display(string value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
}

public static class CalibrationSuggestionEngine
{
    /// <summary>Default minimum number of rounds behind a suggestion; the project setting
    /// ProjectSettings.MinimumCalibrationRounds replaces it.</summary>
    public const int DefaultMinimumRounds = 5;

    public static List<CalibrationSuggestion> Suggest(IEnumerable<LearningRecord> records, int projectId = 0, int tunnelId = 0) =>
        Suggest(records, DefaultMinimumRounds, projectId, tunnelId);

    /// <summary>Suggestions under the project's learning settings (DAT-2): none at all when
    /// EnableLocalLearning is off, and no group with fewer than MinimumCalibrationRounds rounds.</summary>
    public static List<CalibrationSuggestion> Suggest(IEnumerable<LearningRecord> records, ProjectSettings settings, int projectId = 0, int tunnelId = 0) =>
        settings.EnableLocalLearning
            ? Suggest(records, Math.Max(1, settings.MinimumCalibrationRounds), projectId, tunnelId)
            : [];

    private static List<CalibrationSuggestion> Suggest(IEnumerable<LearningRecord> records, int minimumRounds, int projectId, int tunnelId)
    {
        List<CalibrationSuggestion> suggestions = [];
        List<LearningRecord> source = records.ToList();
        foreach (PullEfficiencySummary summary in FieldResultAnalyzer.PullEfficiencyByRockClass(source))
        {
            if (summary.Count < minimumRounds) continue;
            if (summary.AveragePullEfficiency < 0.9)
            {
                suggestions.Add(new CalibrationSuggestion
                {
                    ProjectId = projectId,
                    TunnelId = tunnelId,
                    ParameterName = $"Advance efficiency factor ({summary.GroupName})",
                    CurrentValue = 1.0,
                    SuggestedValue = Math.Round(summary.AveragePullEfficiency, 2),
                    ConfidenceLevel = Confidence(summary.Count),
                    BasedOnRoundCount = summary.Count,
                    Reason = $"Verified rounds in {summary.GroupName} achieved average pull efficiency of {summary.AveragePullEfficiency:P0}. Review planned advance or cut/charge assumptions."
                });
            }
        }
        foreach (OverbreakSummary summary in FieldResultAnalyzer.OverbreakByGeology(source))
        {
            if (summary.Count < minimumRounds) continue;
            if (summary.AverageOverbreak > 0.20)
            {
                suggestions.Add(new CalibrationSuggestion
                {
                    ProjectId = projectId,
                    TunnelId = tunnelId,
                    ParameterName = $"Perimeter control review ({summary.GroupName})",
                    CurrentValue = Math.Round(summary.AverageOverbreak, 2),
                    SuggestedValue = Math.Round(Math.Max(0.08, summary.AverageOverbreak * 0.8), 2),
                    ConfidenceLevel = Confidence(summary.Count),
                    BasedOnRoundCount = summary.Count,
                    Reason = $"Verified rounds in {summary.GroupName} show average overbreak of {summary.AverageOverbreak:F2} m. Review contour spacing, decoupled charge, lookout, and perimeter delay practice."
                });
            }
        }
        foreach (CycleTimeSummary summary in FieldResultAnalyzer.CycleTimeByEquipment(source))
        {
            if (summary.Count < minimumRounds) continue;
            if (summary.AverageCycleTimeHours > 8.0)
            {
                suggestions.Add(new CalibrationSuggestion
                {
                    ProjectId = projectId,
                    TunnelId = tunnelId,
                    ParameterName = $"Cycle time benchmark ({summary.GroupName})",
                    CurrentValue = Math.Round(summary.AverageCycleTimeHours, 2),
                    SuggestedValue = Math.Round(summary.AverageCycleTimeHours * 0.9, 2),
                    ConfidenceLevel = Confidence(summary.Count),
                    BasedOnRoundCount = summary.Count,
                    Reason = $"Recorded cycle time for {summary.GroupName} averages {summary.AverageCycleTimeHours:F1} h. Review drilling time, charging logistics, ventilation, mucking, and support sequence before changing blast constants."
                });
            }
        }
        return suggestions;
    }

    private static string Confidence(int count) => count >= 30 ? "High" : count >= 15 ? "Medium" : "Low";
}
