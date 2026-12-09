namespace NepalBlastDesigner.Core;

/// <summary>Features of one design as the learning code sees them. There is one builder, so the
/// SQLite store, the UI and the tests all read the same fields (DAT-2).</summary>
public static class LearningFeatures
{
    public static LearningFeatureSnapshot FromDesign(BlastDesign design, int blastRoundId = 0) => new()
    {
        BlastRoundId = blastRoundId,
        GeometryType = design.Input.GeometryType,
        FaceArea = design.FaceArea,
        RockType = design.Input.RockType,
        WeatheringGrade = design.Input.WeatheringGrade,
        RQD = design.Input.RQD,
        RMR = design.Input.RMR,
        QValue = design.Input.QValue,
        GroundwaterCondition = design.Input.Groundwater,
        CutMethod = design.CutMethodUsed,
        ExcavationMethod = design.Input.ExcavationMethod,
        DrillingEquipment = design.Input.DrillingEquipment,
        PlannedAdvance = design.Input.Advance,
        PlannedSpecificDrilling = design.SpecificDrilling,
        PlannedSpecificCharge = design.SpecificCharge,
        TotalHoleCount = design.TotalHoles,
        WarningCount = design.Warnings.Count,
        TunnelDriveAzimuthDeg = design.Input.AzimuthDegrees,
        DominantDipDirectionDeg = design.Input.DominantDipDirectionDeg,
        DominantDipAngleDeg = design.Input.DominantDipAngleDeg,
        StrikeRelationToTunnel = design.GeologyBasis.DiscontinuitySets.FirstOrDefault()?.OrientationResult.StrikeRelationToTunnel ?? "",
        DipClass = design.GeologyBasis.DiscontinuitySets.FirstOrDefault()?.OrientationResult.DipClass ?? "",
        VulnerableSide = design.GeologyBasis.StructuralAdjustment.VulnerableSide,
        AppliedPullFactor = design.GeologyBasis.StructuralAdjustment.PullFactor,
        AppliedOverbreakFactor = design.GeologyBasis.StructuralAdjustment.OverbreakFactor,
        AppliedContourChargeFactor = design.GeologyBasis.ContourChargeCorrectionFactor,
        AppliedContourSpacingFactor = design.GeologyBasis.ContourSpacingCorrectionFactor
    };

    /// <summary>The only features a result carries by itself: its planned advance. It has no rock mass
    /// class, so the result is NOT usable for calibration; this exists only so a grade can still be
    /// shown for a result that is not bound to a design snapshot.</summary>
    public static LearningFeatureSnapshot FromResultOnly(FieldResult result) => new()
    {
        BlastRoundId = result.BlastRoundId,
        PlannedAdvance = result.PlannedAdvance
    };
}

/// <summary>The one data-quality scorer (DAT-2). It used to exist twice, in SqliteProjectDatabase and in
/// the learning engine; a third copy still sits in the learning-quality CSV exporter (open item).</summary>
public static class DataQualityChecker
{
    public static DataQualityGrade Score(FieldResult result, LearningFeatureSnapshot features)
    {
        if (result.AbnormalEvent) return DataQualityGrade.X;
        if (result.ActualAdvance <= 0 || features.PlannedAdvance <= 0) return DataQualityGrade.X;
        if (string.IsNullOrWhiteSpace(result.VerifiedBy) || result.VerificationDate is null) return DataQualityGrade.D;
        int missing = MissingItems(result, features).Count;
        return missing switch
        {
            0 => DataQualityGrade.A,
            1 => DataQualityGrade.B,
            2 => DataQualityGrade.C,
            _ => DataQualityGrade.D
        };
    }

    public static List<string> MissingItems(FieldResult result, LearningFeatureSnapshot features)
    {
        List<string> missing = [];
        if (features.RMR <= 0 && features.QValue <= 0) missing.Add("rock mass class");
        if (result.MeasuredOverbreak <= 0) missing.Add("measured overbreak");
        if (features.TotalHoleCount <= 0) missing.Add("design hole count");
        if (string.IsNullOrWhiteSpace(result.Shift)) missing.Add("shift");
        if (string.IsNullOrWhiteSpace(result.DrillJumboType)) missing.Add("drill rig");
        if (string.IsNullOrWhiteSpace(result.HoleMarkingMethod)) missing.Add("hole marking method");
        if (result.AverageHoleDeviation <= 0 && result.DrillingAccuracyRating <= 0) missing.Add("drilling accuracy");
        if (result.TotalCycleTimeHours <= 0) missing.Add("cycle time");
        return missing;
    }

    public static string Explain(FieldResult result, LearningFeatureSnapshot features)
    {
        if (result.RecordType != RecordType.Production) return $"Excluded: record type {result.RecordType}";
        if (result.AbnormalEvent) return "Excluded: abnormal event";
        if (result.ActualAdvance <= 0 || features.PlannedAdvance <= 0) return "Excluded: missing advance";
        if (string.IsNullOrWhiteSpace(result.VerifiedBy) || result.VerificationDate is null) return "Low quality: not verified";
        List<string> missing = MissingItems(result, features);
        return missing.Count == 0 ? "Complete verified record" : "Missing " + string.Join(", ", missing);
    }

    public static bool IsCalibrationGrade(DataQualityGrade grade) =>
        grade is DataQualityGrade.A or DataQualityGrade.B or DataQualityGrade.C;

    /// <summary>A result calibrates only when it is a Production record and grades A, B or C.</summary>
    public static bool IsCalibrationEligible(FieldResult result, LearningFeatureSnapshot features) =>
        result.RecordType == RecordType.Production && IsCalibrationGrade(Score(result, features));
}

/// <summary>Unique ids for field results and rounds (DAT-2). The ids were Count + 1, which repeats an
/// existing id after a delete, and FieldResultId was never assigned at all. The next id is the
/// largest id still in the list plus one, so it is unique among the live results. Deleting the
/// highest id and adding again reuses that number; nothing keys on it, because a result is bound to
/// its design by snapshot id.</summary>
public static class FieldResultIds
{
    public static int NextResultId(IEnumerable<FieldResult> results) => results.Select(r => r.FieldResultId).DefaultIfEmpty(0).Max() + 1;

    public static int NextRoundId(IEnumerable<FieldResult> results) => results.Select(r => r.BlastRoundId).DefaultIfEmpty(0).Max() + 1;

    /// <summary>Gives every result a positive, unique FieldResultId and BlastRoundId. The first holder of
    /// an id keeps it; a zero or a repeat (files written by the Count + 1 code, or by the CSV import)
    /// gets the next free number. Returns how many ids were assigned.</summary>
    public static int Normalize(IList<FieldResult> results)
    {
        int assigned = 0;
        HashSet<int> seenResult = [];
        HashSet<int> seenRound = [];
        int nextResult = NextResultId(results);
        int nextRound = NextRoundId(results);
        foreach (FieldResult result in results)
        {
            if (result.FieldResultId <= 0 || !seenResult.Add(result.FieldResultId))
            {
                result.FieldResultId = nextResult++;
                seenResult.Add(result.FieldResultId);
                assigned++;
            }
            if (result.BlastRoundId <= 0 || !seenRound.Add(result.BlastRoundId))
            {
                result.BlastRoundId = nextRound++;
                seenRound.Add(result.BlastRoundId);
                assigned++;
            }
        }
        return assigned;
    }
}
