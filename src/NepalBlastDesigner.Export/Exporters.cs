using System.Globalization;
using System.Text;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.Export;

public static class CsvExporter
{
    public static string BuildString(BlastDesign design)
    {
        StringBuilder sb = new();
        sb.AppendLine($"# BlastDesignMethod,{design.Input.BlastDesignMethod}");
        sb.AppendLine("HoleID,Group,CollarX_m,CollarY_m,BottomX_m,BottomY_m,BottomAdvance_m,CollarRealX_m,CollarRealY_m,CollarRealZ_m,BottomRealX_m,BottomRealY_m,BottomRealZ_m,Length_m,Diameter_mm,Angle_deg,ChargeKg,ChargeCombination,BottomChargeKg,ColumnChargeKg,BottomChargeLength_m,ColumnChargeLength_m,BottomCartridges,ColumnCartridges,DelayNumber,DelayTime_ms,DetonatorLabel,DetonatorIntervalNumber,StemLength_m,Remarks,IsManual");
        foreach (BlastHole h in design.Pattern.Holes)
        {
            sb.AppendLine(string.Join(",", [
                Csv(h.HoleId), Csv(h.Group.ToString()), F(h.X), F(h.Y), F(h.BottomX), F(h.BottomY), F(h.BottomAdvance), F(h.RealX), F(h.RealY), F(h.RealZ), F(h.BottomRealX), F(h.BottomRealY), F(h.BottomRealZ),
                F(h.Length,2), F(h.Diameter,0), F(h.Angle,1), F(h.ChargeKg,2), Csv(h.ChargeCombinationId), F(h.BottomChargeKg,2), F(h.ColumnChargeKg,2), F(h.BottomChargeLength,2), F(h.ColumnChargeLength,2), F(h.BottomCartridgeCount,1), F(h.ColumnCartridgeCount,1), h.DelayNumber.ToString(CultureInfo.InvariantCulture), F(h.DelayTimeMs,1), Csv(DelayReviewCsvExporter.FormatDetonatorLabel(h)), h.DetonatorIntervalNumber.ToString(CultureInfo.InvariantCulture), F(h.StemLength,2), Csv(h.Remarks), h.IsManual ? "Y" : ""
            ]));
        }
        return sb.ToString();
    }

    public static void Write(string path, BlastDesign design) => OutputStamp.WriteCsv(path, BuildString(design), design);

    private static string Csv(string value) => CsvCell.Escape(value);
    private static string F(double value, int digits = 3) => value.ToString("F" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}

public sealed record DelayReviewRow(
    int Sequence,
    int DelayNumber,
    string DetonatorLabel,
    double TimeMs,
    double IntervalMs,
    int HoleCount,
    double ChargeKg,
    double PpvMmPerSecond,
    string Groups,
    string HoleIds,
    bool MaxChargeOk,
    bool PpvOk,
    string SequenceCheck,
    string Action);

public static class DelayReviewCsvExporter
{
    public static IReadOnlyList<DelayReviewRow> BuildRows(BlastDesign design)
    {
        List<IGrouping<double, BlastHole>> groups = design.Pattern.Holes
            .Where(h => !h.IsEmpty)
            .GroupBy(DelayGroupTime)
            .OrderBy(g => g.Key)
            .ToList();

        List<DelayReviewRow> rows = [];
        double previousTime = 0;
        int previousZoneRank = 0;
        for (int i = 0; i < groups.Count; i++)
        {
            IGrouping<double, BlastHole> group = groups[i];
            List<BlastHole> holes = group.OrderBy(h => h.HoleId, StringComparer.OrdinalIgnoreCase).ToList();
            double charge = group.Sum(h => h.ChargeKg);
            double ppv = DesignEngine.EstimatePpv(design.Input, charge);
            double time = group.Max(h => h.DelayTimeMs > 0 ? h.DelayTimeMs : DetonatorPlanEngine.NominalDelayTimeMs(h));
            double interval = i == 0 ? time : Math.Max(0, time - previousTime);
            int zoneRank = group.Select(h => DelayZoneRank(h.Group)).DefaultIfEmpty(previousZoneRank).Min();
            bool chargeOk = design.Input.MaxChargePerDelay <= 0 || charge <= design.Input.MaxChargePerDelay + 1e-9;
            bool ppvOk = design.Input.PpvLimit <= 0 || ppv <= design.Input.PpvLimit + 1e-9;
            bool sequenceOk = i == 0 || zoneRank >= previousZoneRank;
            bool mixedZones = group.Select(h => h.Group).Distinct().Count() > 1;

            rows.Add(new DelayReviewRow(
                i + 1,
                group.Min(h => h.DelayNumber),
                DelayGroupLabel(holes),
                time,
                interval,
                group.Count(),
                charge,
                ppv,
                string.Join("/", group.Select(h => h.Group.ToString()).Distinct().OrderBy(g => DelayZoneRank(Enum.Parse<HoleGroupType>(g))).ThenBy(g => g)),
                HoleIdSample(holes),
                chargeOk,
                ppvOk,
                sequenceOk ? "OK" : "Review order",
                DelayReviewAction(chargeOk, ppvOk, sequenceOk, mixedZones)));
            previousTime = time;
            previousZoneRank = Math.Max(previousZoneRank, zoneRank);
        }

        return rows;
    }

    public static string BuildString(BlastDesign design)
    {
        StringBuilder sb = new();
        sb.AppendLine("Seq,DelayNumber,Time_ms,Interval_ms,DetonatorLabel,HoleCount,Charge_kg,PPV_mm_s,Groups,HoleIDs,MaxChargeOK,PPVOK,SequenceCheck,Action");
        foreach (DelayReviewRow row in BuildRows(design))
        {
            sb.AppendLine(string.Join(",", [
                row.Sequence.ToString(CultureInfo.InvariantCulture),
                row.DelayNumber.ToString(CultureInfo.InvariantCulture),
                F(row.TimeMs, 1),
                F(row.IntervalMs, 1),
                Csv(row.DetonatorLabel),
                row.HoleCount.ToString(CultureInfo.InvariantCulture),
                F(row.ChargeKg, 2),
                F(row.PpvMmPerSecond, 2),
                Csv(row.Groups),
                Csv(row.HoleIds),
                row.MaxChargeOk ? "TRUE" : "FALSE",
                row.PpvOk ? "TRUE" : "FALSE",
                Csv(row.SequenceCheck),
                Csv(row.Action)
            ]));
        }
        return sb.ToString();
    }

    public static void Write(string path, BlastDesign design) => OutputStamp.WriteCsv(path, BuildString(design), design);

    private static int DelayZoneRank(HoleGroupType group) => group switch
    {
        HoleGroupType.Cut => 1,
        HoleGroupType.Auxiliary => 2,
        HoleGroupType.Stoping => 3,
        HoleGroupType.Contour => 4,
        HoleGroupType.Lifter => 5,
        _ => 9
    };

    private static string HoleIdSample(IReadOnlyList<BlastHole> holes)
    {
        const int take = 20;
        string sample = string.Join(" ", holes.Take(take).Select(h => h.HoleId));
        return holes.Count <= take ? sample : sample + $" +{holes.Count - take}";
    }

    public static string FormatDetonatorLabel(BlastHole hole)
    {
        if (hole.IsEmpty || hole.DelayNumber <= 0) return "Relief";
        return string.IsNullOrWhiteSpace(hole.DetonatorLabel)
            ? $"D{hole.DelayNumber}"
            : hole.DetonatorLabel.Trim();
    }

    private static double DelayGroupTime(BlastHole hole)
    {
        if (hole.DelayTimeMs > 0) return Math.Round(hole.DelayTimeMs, 3);
        return hole.DelayNumber;
    }

    private static string DelayGroupLabel(IReadOnlyList<BlastHole> holes)
    {
        string[] labels = holes
            .Select(FormatDetonatorLabel)
            .Where(label => !string.Equals(label, "Relief", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(label => label, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (labels.Length == 0) return "Relief";
        return labels.Length == 1 ? labels[0] : string.Join("/", labels);
    }

    private static string DelayReviewAction(bool chargeOk, bool ppvOk, bool sequenceOk, bool mixedZones)
    {
        if (!sequenceOk) return "Review firing order before export.";
        if (!chargeOk && !ppvOk) return "Split delay group and reduce charge per delay.";
        if (!chargeOk) return "Split delay or reduce holes in this delay.";
        if (!ppvOk) return "Reduce charge per delay or review vibration constants.";
        if (mixedZones) return "Mixed zones in one delay; acceptable only after review.";
        return "OK for engineering review.";
    }

    private static string Csv(string value) => CsvCell.Escape(value);
    private static string F(double value, int digits = 3) => value.ToString("F" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}

public static class FieldResultCsvExporter
{
    private static readonly CsvColumn[] Columns =
    [
        new("BlastRoundId"),
        new("BlastDate"),
        new("FaceId"),
        new("Chainage"),
        new("ContractorCrew"),
        new("Shift"),
        new("DrillJumboType"),
        new("NumberOfBooms"),
        new("HoleMarkingMethod"),
        new("DrillingAccuracyRating"),
        new("AverageHoleDeviation"),
        new("DrillingTime_h", "DrillingTimeHours"),
        new("ChargingTime_h", "ChargingTimeHours"),
        new("VentilationTime_h", "VentilationTimeHours"),
        new("MuckingTime_h", "MuckingTimeHours"),
        new("SupportTime_h", "SupportTimeHours"),
        new("TotalCycleTime_h", "TotalCycleTimeHours"),
        new("PlannedAdvance_m", "PlannedAdvance"),
        new("ActualAdvance_m", "ActualAdvance"),
        new("PullEfficiency"),
        new("MeasuredOverbreak_m", "MeasuredOverbreak"),
        new("MeasuredOverbreakLeftWall_m", "MeasuredOverbreakLeftWall"),
        new("MeasuredOverbreakRightWall_m", "MeasuredOverbreakRightWall"),
        new("MeasuredCrownOverbreak_m", "MeasuredCrownOverbreak"),
        new("UnderbreakObserved"),
        new("ContourQuality"),
        new("Fragmentation"),
        new("ReblastRequired"),
        new("AdditionalSupportRequired"),
        new("PPVMeasured_mm_s", "PPVMeasured"),
        new("WaterConditionAfterBlast"),
        new("VerifiedBy"),
        new("VerificationDate"),
        new("DataQuality"),
        new("DataQualityNotes"),
        new("AbnormalEvent"),
        new("AbnormalEventNotes"),
        new("TunnelDriveAzimuth_deg", "TunnelDriveAzimuthDeg"),
        new("DominantDipDirection_deg", "DominantDipDirectionDeg"),
        new("DominantDipAngle_deg", "DominantDipAngleDeg"),
        new("StrikeRelationToTunnel"),
        new("DipClass"),
        new("VulnerableSide"),
        new("AppliedPullFactor"),
        new("AppliedOverbreakFactor"),
        new("AppliedCutChargeFactor"),
        new("AppliedStopingChargeFactor"),
        new("AppliedContourChargeFactor"),
        new("AppliedContourSpacingFactor"),
        new("FieldRemarks"),
        new("IssuedExplosive_kg", "IssuedExplosiveKg"),
        new("UsedExplosive_kg", "UsedExplosiveKg"),
        new("ReturnedExplosive_kg", "ReturnedExplosiveKg"),
        new("IssuedDetonatorsElectric"),
        new("UsedDetonatorsElectric"),
        new("ReturnedDetonatorsElectric"),
        new("IssuedDetonatorsNonElectric"),
        new("UsedDetonatorsNonElectric"),
        new("ReturnedDetonatorsNonElectric"),
        new("ActualDetonatingCordLength_m", "ActualDetonatingCordLengthM")
    ];

    // A file without one of these columns is refused; an empty or bad cell in one of them skips the row.
    private static readonly string[] RequiredColumns = ["BlastDate", "ActualAdvance_m"];

    private static readonly string[] Header = [.. Columns.Select(c => c.Name)];

    public static string BuildString(IEnumerable<FieldResult> results, Func<FieldResult, string>? qualitySelector = null)
    {
        StringBuilder sb = new();
        sb.AppendLine(string.Join(",", Header));
        foreach (FieldResult result in results)
        {
            sb.AppendLine(string.Join(",", [
                result.BlastRoundId.ToString(CultureInfo.InvariantCulture),
                Csv(result.BlastDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                Csv(result.FaceId),
                Csv(result.Chainage),
                Csv(result.ContractorCrew),
                Csv(result.Shift),
                Csv(result.DrillJumboType),
                result.NumberOfBooms.ToString(CultureInfo.InvariantCulture),
                Csv(result.HoleMarkingMethod),
                F(result.DrillingAccuracyRating, 2),
                F(result.AverageHoleDeviation, 3),
                F(result.DrillingTimeHours, 2),
                F(result.ChargingTimeHours, 2),
                F(result.VentilationTimeHours, 2),
                F(result.MuckingTimeHours, 2),
                F(result.SupportTimeHours, 2),
                F(result.TotalCycleTimeHours, 2),
                F(result.PlannedAdvance, 3),
                F(result.ActualAdvance, 3),
                F(result.PullEfficiency, 4),
                F(result.MeasuredOverbreak, 3),
                F(result.MeasuredOverbreakLeftWall, 3),
                F(result.MeasuredOverbreakRightWall, 3),
                F(result.MeasuredCrownOverbreak, 3),
                result.UnderbreakObserved ? "TRUE" : "FALSE",
                Csv(result.ContourQualityRating.ToString()),
                Csv(result.FragmentationRating.ToString()),
                result.ReblastRequired ? "TRUE" : "FALSE",
                result.AdditionalSupportRequired ? "TRUE" : "FALSE",
                F(result.PPVMeasured, 3),
                Csv(result.WaterConditionAfterBlast),
                Csv(result.VerifiedBy),
                Csv(result.VerificationDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? ""),
                Csv(qualitySelector?.Invoke(result) ?? ""),
                "",
                result.AbnormalEvent ? "TRUE" : "FALSE",
                Csv(result.AbnormalEventNotes),
                F(result.TunnelDriveAzimuthDeg, 1),
                F(result.DominantDipDirectionDeg, 1),
                F(result.DominantDipAngleDeg, 1),
                Csv(result.StrikeRelationToTunnel),
                Csv(result.DipClass),
                Csv(result.VulnerableSide),
                F(result.AppliedPullFactor, 3),
                F(result.AppliedOverbreakFactor, 3),
                F(result.AppliedCutChargeFactor, 3),
                F(result.AppliedStopingChargeFactor, 3),
                F(result.AppliedContourChargeFactor, 3),
                F(result.AppliedContourSpacingFactor, 3),
                Csv(result.FieldRemarks),
                F(result.IssuedExplosiveKg, 2),
                F(result.UsedExplosiveKg, 2),
                F(result.ReturnedExplosiveKg, 2),
                result.IssuedDetonatorsElectric.ToString(CultureInfo.InvariantCulture),
                result.UsedDetonatorsElectric.ToString(CultureInfo.InvariantCulture),
                result.ReturnedDetonatorsElectric.ToString(CultureInfo.InvariantCulture),
                result.IssuedDetonatorsNonElectric.ToString(CultureInfo.InvariantCulture),
                result.UsedDetonatorsNonElectric.ToString(CultureInfo.InvariantCulture),
                result.ReturnedDetonatorsNonElectric.ToString(CultureInfo.InvariantCulture),
                F(result.ActualDetonatingCordLengthM, 1)
            ]));
        }
        return sb.ToString();
    }

    public static CsvImportResult<FieldResult> ParseStringWithErrors(string csv) =>
        CsvImporter.Run(csv, Columns, RequiredColumns, (row, next) =>
        {
            FieldResult result = new()
            {
                BlastRoundId = row.Int("BlastRoundId", next),
                BlastDate = row.Date("BlastDate", default),
                FaceId = row.Text("FaceId"),
                Chainage = row.Text("Chainage"),
                ContractorCrew = row.Text("ContractorCrew"),
                Shift = row.Text("Shift"),
                DrillJumboType = row.Text("DrillJumboType"),
                NumberOfBooms = row.Int("NumberOfBooms", 0),
                HoleMarkingMethod = row.Text("HoleMarkingMethod"),
                DrillingAccuracyRating = row.Double("DrillingAccuracyRating", 0),
                AverageHoleDeviation = row.Double("AverageHoleDeviation", 0),
                DrillingTimeHours = row.Double("DrillingTime_h", 0),
                ChargingTimeHours = row.Double("ChargingTime_h", 0),
                VentilationTimeHours = row.Double("VentilationTime_h", 0),
                MuckingTimeHours = row.Double("MuckingTime_h", 0),
                SupportTimeHours = row.Double("SupportTime_h", 0),
                PlannedAdvance = row.Double("PlannedAdvance_m", 0),
                ActualAdvance = row.Double("ActualAdvance_m", 0),
                PullEfficiency = row.Double("PullEfficiency", 0),
                MeasuredOverbreak = row.Double("MeasuredOverbreak_m", 0),
                MeasuredOverbreakLeftWall = row.Double("MeasuredOverbreakLeftWall_m", 0),
                MeasuredOverbreakRightWall = row.Double("MeasuredOverbreakRightWall_m", 0),
                MeasuredCrownOverbreak = row.Double("MeasuredCrownOverbreak_m", 0),
                UnderbreakObserved = row.Bool("UnderbreakObserved"),
                ContourQualityRating = row.Enum("ContourQuality", PerimeterQuality.Fair),
                FragmentationRating = row.Enum("Fragmentation", FragmentationQuality.Medium),
                ReblastRequired = row.Bool("ReblastRequired"),
                AdditionalSupportRequired = row.Bool("AdditionalSupportRequired"),
                PPVMeasured = row.Double("PPVMeasured_mm_s", 0),
                WaterConditionAfterBlast = row.Text("WaterConditionAfterBlast"),
                VerifiedBy = row.Text("VerifiedBy"),
                VerificationDate = row.NullableDate("VerificationDate"),
                AbnormalEvent = row.Bool("AbnormalEvent"),
                AbnormalEventNotes = row.Text("AbnormalEventNotes"),
                TunnelDriveAzimuthDeg = row.Double("TunnelDriveAzimuth_deg", 0),
                DominantDipDirectionDeg = row.Double("DominantDipDirection_deg", double.NaN),
                DominantDipAngleDeg = row.Double("DominantDipAngle_deg", double.NaN),
                StrikeRelationToTunnel = row.Text("StrikeRelationToTunnel"),
                DipClass = row.Text("DipClass"),
                VulnerableSide = row.Text("VulnerableSide"),
                AppliedPullFactor = row.Double("AppliedPullFactor", 1.0),
                AppliedOverbreakFactor = row.Double("AppliedOverbreakFactor", 1.0),
                AppliedCutChargeFactor = row.Double("AppliedCutChargeFactor", 1.0),
                AppliedStopingChargeFactor = row.Double("AppliedStopingChargeFactor", 1.0),
                AppliedContourChargeFactor = row.Double("AppliedContourChargeFactor", 1.0),
                AppliedContourSpacingFactor = row.Double("AppliedContourSpacingFactor", 1.0),
                FieldRemarks = row.Text("FieldRemarks"),
                IssuedExplosiveKg = row.Double("IssuedExplosive_kg", 0),
                UsedExplosiveKg = row.Double("UsedExplosive_kg", 0),
                ReturnedExplosiveKg = row.Double("ReturnedExplosive_kg", 0),
                IssuedDetonatorsElectric = row.Int("IssuedDetonatorsElectric", 0),
                UsedDetonatorsElectric = row.Int("UsedDetonatorsElectric", 0),
                ReturnedDetonatorsElectric = row.Int("ReturnedDetonatorsElectric", 0),
                IssuedDetonatorsNonElectric = row.Int("IssuedDetonatorsNonElectric", 0),
                UsedDetonatorsNonElectric = row.Int("UsedDetonatorsNonElectric", 0),
                ReturnedDetonatorsNonElectric = row.Int("ReturnedDetonatorsNonElectric", 0),
                ActualDetonatingCordLengthM = row.Double("ActualDetonatingCordLength_m", 0)
            };
            if (result.PullEfficiency <= 0 && result.PlannedAdvance > 0) result.PullEfficiency = result.ActualAdvance / result.PlannedAdvance;
            return result;
        });

    /// <summary>Rows only. A file that lacks a required column throws; a file with any bad row throws - use ParseStringWithErrors for the row-by-row report.</summary>
    public static List<FieldResult> ParseString(string csv) => CsvImporter.RowsOrThrow(ParseStringWithErrors(csv));

    public static void Write(string path, IEnumerable<FieldResult> results, Func<FieldResult, string>? qualitySelector = null, BlastDesign? design = null) => OutputStamp.WriteCsv(path, BuildString(results, qualitySelector), design);

    public static CsvImportResult<FieldResult> ReadWithErrors(string path) => ParseStringWithErrors(File.ReadAllText(path, Encoding.UTF8));

    public static List<FieldResult> Read(string path) => ParseString(File.ReadAllText(path, Encoding.UTF8));

    private static string Csv(string value) => CsvCell.Escape(value);

    private static string F(double value, int digits = 3) => value.ToString("F" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}

public sealed record LearningQualityRow(
    int BlastRoundId,
    string Chainage,
    DateTime BlastDate,
    DataQualityGrade Quality,
    bool UsedForCalibration,
    string MissingItems,
    string Explanation,
    double PlannedAdvance,
    double ActualAdvance,
    double PullEfficiency,
    double MeasuredOverbreak,
    string RockClass,
    RockType RockType,
    WeatheringGrade WeatheringGrade,
    CutMethod CutMethod,
    DrillingEquipment DrillingEquipment,
    double PlannedSpecificCharge,
    int TotalHoleCount,
    int WarningCount);

public static class LearningQualityCsvExporter
{
    public static IReadOnlyList<LearningQualityRow> BuildRows(BlastDesign design, IEnumerable<FieldResult> results)
    {
        List<LearningQualityRow> rows = [];
        foreach (FieldResult result in results.OrderBy(r => r.BlastDate).ThenBy(r => r.BlastRoundId))
        {
            List<string> missing = MissingItems(design, result);
            DataQualityGrade quality = Score(design, result, missing);
            double planned = result.PlannedAdvance > 0 ? result.PlannedAdvance : design.Input.Advance;
            double pull = result.PullEfficiency > 0 ? result.PullEfficiency : result.ActualAdvance / Math.Max(0.01, planned);
            rows.Add(new LearningQualityRow(
                result.BlastRoundId,
                string.IsNullOrWhiteSpace(result.Chainage) ? design.Input.Chainage : result.Chainage,
                result.BlastDate,
                quality,
                quality is DataQualityGrade.A or DataQualityGrade.B or DataQualityGrade.C,
                missing.Count == 0 ? "-" : string.Join("; ", missing),
                Explain(result, quality, missing),
                planned,
                result.ActualAdvance,
                pull,
                result.MeasuredOverbreak,
                RockClass(design),
                design.Input.RockType,
                design.Input.WeatheringGrade,
                design.CutMethodUsed,
                design.Input.DrillingEquipment,
                design.SpecificCharge,
                design.TotalHoles,
                design.Warnings.Count));
        }
        return rows;
    }

    public static string BuildString(BlastDesign design, IEnumerable<FieldResult> results)
    {
        StringBuilder sb = new();
        sb.AppendLine("BlastRoundId,Chainage,BlastDate,QualityGrade,UsedForCalibration,MissingItems,Explanation,PlannedAdvance_m,ActualAdvance_m,PullEfficiency,MeasuredOverbreak_m,RockClass,RockType,WeatheringGrade,CutMethod,DrillingEquipment,PlannedSpecificCharge_kg_m3,TotalHoleCount,WarningCount");
        foreach (LearningQualityRow row in BuildRows(design, results))
        {
            sb.AppendLine(string.Join(",", [
                row.BlastRoundId.ToString(CultureInfo.InvariantCulture),
                Csv(row.Chainage),
                row.BlastDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                row.Quality.ToString(),
                row.UsedForCalibration ? "TRUE" : "FALSE",
                Csv(row.MissingItems),
                Csv(row.Explanation),
                F(row.PlannedAdvance, 3),
                F(row.ActualAdvance, 3),
                F(row.PullEfficiency, 4),
                F(row.MeasuredOverbreak, 3),
                Csv(row.RockClass),
                row.RockType.ToString(),
                row.WeatheringGrade.ToString(),
                row.CutMethod.ToString(),
                row.DrillingEquipment.ToString(),
                F(row.PlannedSpecificCharge, 3),
                row.TotalHoleCount.ToString(CultureInfo.InvariantCulture),
                row.WarningCount.ToString(CultureInfo.InvariantCulture)
            ]));
        }
        return sb.ToString();
    }

    public static void Write(string path, BlastDesign design, IEnumerable<FieldResult> results) =>
        OutputStamp.WriteCsv(path, BuildString(design, results), design);

    private static DataQualityGrade Score(BlastDesign design, FieldResult result, IReadOnlyCollection<string> missing)
    {
        if (result.AbnormalEvent) return DataQualityGrade.X;
        if (result.ActualAdvance <= 0 || (result.PlannedAdvance <= 0 && design.Input.Advance <= 0)) return DataQualityGrade.X;
        if (string.IsNullOrWhiteSpace(result.VerifiedBy) || result.VerificationDate is null) return DataQualityGrade.D;
        return missing.Count switch
        {
            0 => DataQualityGrade.A,
            1 => DataQualityGrade.B,
            2 => DataQualityGrade.C,
            _ => DataQualityGrade.D
        };
    }

    private static List<string> MissingItems(BlastDesign design, FieldResult result)
    {
        List<string> missing = [];
        if (design.Input.RMR <= 0 && design.Input.QValue <= 0) missing.Add("rock mass class");
        if (result.MeasuredOverbreak <= 0) missing.Add("measured overbreak");
        if (design.TotalHoles <= 0) missing.Add("design hole count");
        if (string.IsNullOrWhiteSpace(result.Shift)) missing.Add("shift");
        if (string.IsNullOrWhiteSpace(result.DrillJumboType)) missing.Add("drill rig");
        if (string.IsNullOrWhiteSpace(result.HoleMarkingMethod)) missing.Add("hole marking method");
        if (result.AverageHoleDeviation <= 0 && result.DrillingAccuracyRating <= 0) missing.Add("drilling accuracy");
        if (result.TotalCycleTimeHours <= 0) missing.Add("cycle time");
        return missing;
    }

    private static string Explain(FieldResult result, DataQualityGrade quality, IReadOnlyCollection<string> missing)
    {
        if (result.AbnormalEvent) return "Excluded: abnormal event";
        if (result.ActualAdvance <= 0) return "Excluded: missing actual advance";
        if (string.IsNullOrWhiteSpace(result.VerifiedBy) || result.VerificationDate is null) return "Low quality: not verified";
        return quality == DataQualityGrade.A ? "Complete verified record" : "Missing " + string.Join(", ", missing);
    }

    private static string RockClass(BlastDesign design)
    {
        if (design.Input.QValue > 0) return design.Input.QValue switch { < 1 => "Q < 1", < 4 => "Q 1-4", < 10 => "Q 4-10", _ => "Q > 10" };
        return design.Input.RMR switch { < 40 => "RMR < 40", < 60 => "RMR 40-60", _ => "RMR > 60" };
    }

    private static string Csv(string value) => CsvCell.Escape(value);
    private static string F(double value, int digits = 3) => value.ToString("F" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}

public sealed record LearningFeatureRow(
    string ProjectName,
    string TunnelName,
    string Chainage,
    GeometryType GeometryType,
    double FaceArea,
    RockType RockType,
    WeatheringGrade WeatheringGrade,
    double RQD,
    double RMR,
    double QValue,
    GroundwaterCondition GroundwaterCondition,
    CutMethod CutMethod,
    ExcavationMethod ExcavationMethod,
    DrillingEquipment DrillingEquipment,
    double PlannedAdvance,
    double PlannedSpecificDrilling,
    double PlannedSpecificCharge,
    int TotalHoleCount,
    int WarningCount,
    double AppliedPullFactor,
    double AppliedOverbreakFactor,
    double AppliedContourChargeFactor,
    double AppliedContourSpacingFactor);

public static class LearningFeatureCsvExporter
{
    public static LearningFeatureRow BuildRow(BlastDesign design) => new(
        design.Input.ProjectName,
        design.Input.TunnelName,
        design.Input.Chainage,
        design.Input.GeometryType,
        design.FaceArea,
        design.Input.RockType,
        design.Input.WeatheringGrade,
        design.Input.RQD,
        design.Input.RMR,
        design.Input.QValue,
        design.Input.Groundwater,
        design.CutMethodUsed,
        design.Input.ExcavationMethod,
        design.Input.DrillingEquipment,
        design.Input.Advance,
        design.SpecificDrilling,
        design.SpecificCharge,
        design.TotalHoles,
        design.Warnings.Count,
        design.GeologyBasis.StructuralAdjustment.PullFactor,
        design.GeologyBasis.StructuralAdjustment.OverbreakFactor,
        design.GeologyBasis.ContourChargeCorrectionFactor,
        design.GeologyBasis.ContourSpacingCorrectionFactor);

    public static string BuildString(BlastDesign design)
    {
        LearningFeatureRow row = BuildRow(design);
        StringBuilder sb = new();
        sb.AppendLine("ProjectName,TunnelName,Chainage,GeometryType,FaceArea_m2,RockType,WeatheringGrade,RQD,RMR,QValue,GroundwaterCondition,CutMethod,ExcavationMethod,DrillingEquipment,PlannedAdvance_m,PlannedSpecificDrilling_m_m3,PlannedSpecificCharge_kg_m3,TotalHoleCount,WarningCount,AppliedPullFactor,AppliedOverbreakFactor,AppliedContourChargeFactor,AppliedContourSpacingFactor");
        sb.AppendLine(string.Join(",", [
            Csv(row.ProjectName),
            Csv(row.TunnelName),
            Csv(row.Chainage),
            row.GeometryType.ToString(),
            F(row.FaceArea),
            row.RockType.ToString(),
            row.WeatheringGrade.ToString(),
            F(row.RQD, 1),
            F(row.RMR, 1),
            F(row.QValue, 3),
            row.GroundwaterCondition.ToString(),
            row.CutMethod.ToString(),
            row.ExcavationMethod.ToString(),
            row.DrillingEquipment.ToString(),
            F(row.PlannedAdvance),
            F(row.PlannedSpecificDrilling),
            F(row.PlannedSpecificCharge),
            row.TotalHoleCount.ToString(CultureInfo.InvariantCulture),
            row.WarningCount.ToString(CultureInfo.InvariantCulture),
            F(row.AppliedPullFactor, 3),
            F(row.AppliedOverbreakFactor, 3),
            F(row.AppliedContourChargeFactor, 3),
            F(row.AppliedContourSpacingFactor, 3)
        ]));
        return sb.ToString();
    }

    public static void Write(string path, BlastDesign design) =>
        OutputStamp.WriteCsv(path, BuildString(design), design);

    private static string Csv(string value) => CsvCell.Escape(value);
    private static string F(double value, int digits = 3) => value.ToString("F" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}

public static class ExplosiveCsvExporter
{
    private static readonly CsvColumn[] Columns =
    [
        new("Id"),
        new("Manufacturer"),
        new("ProductName"),
        new("ExplosiveType"),
        new("Density_kg_m3", "Density"),
        new("CartridgeDiameter_mm", "CartridgeDiameter"),
        new("CartridgeLength_mm", "CartridgeLength"),
        new("CartridgeMass_kg", "CartridgeMass"),
        new("VOD_m_s", "VOD"),
        new("SpecificEnergy_MJ_kg", "SpecificEnergy"),
        new("GasVolume_L_kg", "GasVolume"),
        new("RWS_pct", "RWS"),
        new("RBS_pct", "RBS"),
        new("WaterResistance"),
        new("FumesClass"),
        new("WetHoleSuitable"),
        new("UndergroundSuitable"),
        new("DatasheetReference"),
        new("DatasheetDate"),
        new("VerificationStatus"),
        new("IsUserDefined"),
        new("Notes"),
        // DAT-9: the remaining fields of EXPLOSIVE_DATABASE_STANDARD.md and the audit fields. Optional on import.
        new("CriticalDiameter_mm", "CriticalDiameterMm"),
        new("MinHoleDiameter_mm", "MinHoleDiameterMm"),
        new("ShelfLifeAndStorage"),
        new("Supplier"),
        new("CountryOfManufacture"),
        new("DatasheetRevision"),
        new("EnteredBy"),
        new("EnteredOn"),
        new("CheckedBy")
    ];

    // A file without one of these columns is refused; an empty or bad cell in one of them skips the row.
    private static readonly string[] RequiredColumns = ["ProductName", "ExplosiveType", "Density_kg_m3", "CartridgeDiameter_mm", "VOD_m_s", "SpecificEnergy_MJ_kg", "RWS_pct"];

    private static readonly string[] Header = [.. Columns.Select(c => c.Name)];

    public static string BuildString(IEnumerable<ExplosiveProduct> products)
    {
        StringBuilder sb = new();
        sb.AppendLine(string.Join(",", Header));
        foreach (ExplosiveProduct p in products)
        {
            sb.AppendLine(string.Join(",", [
                p.Id.ToString(CultureInfo.InvariantCulture),
                Csv(p.Manufacturer),
                Csv(p.ProductName),
                Csv(p.ExplosiveType.ToString()),
                F(p.Density),
                F(p.CartridgeDiameter),
                F(p.CartridgeLength),
                F(p.CartridgeMass, 4),
                F(p.VOD),
                F(p.SpecificEnergy, 3),
                F(p.GasVolume),
                F(p.RWS),
                F(p.RBS),
                Csv(p.WaterResistance.ToString()),
                Csv(p.FumesClass),
                p.WetHoleSuitable ? "TRUE" : "FALSE",
                p.UndergroundSuitable ? "TRUE" : "FALSE",
                Csv(p.DatasheetReference),
                Csv(p.DatasheetDate),
                Csv(p.VerificationStatus.ToString()),
                p.IsUserDefined ? "TRUE" : "FALSE",
                Csv(p.Notes),
                F(p.CriticalDiameterMm),
                F(p.MinHoleDiameterMm),
                Csv(p.ShelfLifeAndStorage),
                Csv(p.Supplier),
                Csv(p.CountryOfManufacture),
                Csv(p.DatasheetRevision),
                Csv(p.EnteredBy),
                Csv(p.EnteredOn),
                Csv(p.CheckedBy)
            ]));
        }
        return sb.ToString();
    }

    public static CsvImportResult<ExplosiveProduct> ParseStringWithErrors(string csv) =>
        CsvImporter.Run(csv, Columns, RequiredColumns, (row, next) => new ExplosiveProduct
        {
            Id = row.Int("Id", next),
            Manufacturer = row.Text("Manufacturer", "User Defined"),
            ProductName = row.Text("ProductName"),
            ExplosiveType = row.Enum("ExplosiveType", ExplosiveType.CartridgeEmulsion),
            Density = row.Double("Density_kg_m3", 0),
            CartridgeDiameter = row.Double("CartridgeDiameter_mm", 0),
            CartridgeLength = row.Double("CartridgeLength_mm", 250),
            CartridgeMass = row.Double("CartridgeMass_kg", 0.25),
            VOD = row.Double("VOD_m_s", 0),
            SpecificEnergy = row.Double("SpecificEnergy_MJ_kg", 0),
            GasVolume = row.Double("GasVolume_L_kg", 900),
            RWS = row.Double("RWS_pct", 0),
            RBS = row.Double("RBS_pct", 100),
            WaterResistance = row.Enum("WaterResistance", WaterResistance.Good),
            FumesClass = row.Text("FumesClass", "Check datasheet"),
            WetHoleSuitable = row.Bool("WetHoleSuitable"),
            UndergroundSuitable = row.Bool("UndergroundSuitable"),
            DatasheetReference = row.Text("DatasheetReference", "Imported CSV"),
            DatasheetDate = row.Text("DatasheetDate"),
            VerificationStatus = row.Enum("VerificationStatus", VerificationStatus.UserDefined),
            IsUserDefined = row.Bool("IsUserDefined"),
            Notes = row.Text("Notes"),
            CriticalDiameterMm = row.Double("CriticalDiameter_mm", 0),
            MinHoleDiameterMm = row.Double("MinHoleDiameter_mm", 0),
            ShelfLifeAndStorage = row.Text("ShelfLifeAndStorage"),
            Supplier = row.Text("Supplier"),
            CountryOfManufacture = row.Text("CountryOfManufacture"),
            DatasheetRevision = row.Text("DatasheetRevision"),
            EnteredBy = row.Text("EnteredBy"),
            EnteredOn = row.Text("EnteredOn"),
            CheckedBy = row.Text("CheckedBy")
        });

    /// <summary>Rows only. A file that lacks a required column throws; a file with any bad row throws - use ParseStringWithErrors for the row-by-row report.</summary>
    public static List<ExplosiveProduct> ParseString(string csv) => CsvImporter.RowsOrThrow(ParseStringWithErrors(csv));

    public static void Write(string path, IEnumerable<ExplosiveProduct> products, BlastDesign? design = null) => OutputStamp.WriteCsv(path, BuildString(products), design);

    public static CsvImportResult<ExplosiveProduct> ReadWithErrors(string path) => ParseStringWithErrors(File.ReadAllText(path, Encoding.UTF8));

    public static List<ExplosiveProduct> Read(string path) => ParseString(File.ReadAllText(path, Encoding.UTF8));

    private static string Csv(string value) => CsvCell.Escape(value);

    private static string F(double value, int digits = 3) => value.ToString("F" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}

public static class NepalRockUnitCsvExporter
{
    private static readonly CsvColumn[] Columns =
    [
        new("Id"),
        new("GeologicalUnit"),
        new("RockType"),
        new("WeatheringGrade"),
        new("UCS_MPa", "UCS"),
        new("RMR"),
        new("QValue"),
        new("RQD_pct", "RQD"),
        new("JointSpacing_m", "JointSpacing"),
        new("Groundwater"),
        new("IsFoliated"),
        new("SqueezingRisk"),
        new("SourceReference"),
        new("Notes")
    ];

    // A file without one of these columns is refused; an empty or bad cell in one of them skips the row.
    private static readonly string[] RequiredColumns = ["GeologicalUnit", "RockType", "WeatheringGrade", "UCS_MPa", "RMR", "QValue"];

    private static readonly string[] Header = [.. Columns.Select(c => c.Name)];

    public static string BuildString(IEnumerable<NepalRockUnit> units)
    {
        StringBuilder sb = new();
        sb.AppendLine(string.Join(",", Header));
        foreach (NepalRockUnit u in units)
        {
            sb.AppendLine(string.Join(",", [
                u.Id.ToString(CultureInfo.InvariantCulture),
                Csv(u.GeologicalUnit),
                Csv(u.RockType.ToString()),
                Csv(u.WeatheringGrade.ToString()),
                F(u.UCS),
                F(u.RMR),
                F(u.QValue, 3),
                F(u.RQD),
                F(u.JointSpacing, 3),
                Csv(u.Groundwater.ToString()),
                u.IsFoliated ? "TRUE" : "FALSE",
                u.SqueezingRisk ? "TRUE" : "FALSE",
                Csv(u.SourceReference),
                Csv(u.Notes)
            ]));
        }
        return sb.ToString();
    }

    public static CsvImportResult<NepalRockUnit> ParseStringWithErrors(string csv) =>
        CsvImporter.Run(csv, Columns, RequiredColumns, (row, next) => new NepalRockUnit
        {
            Id = row.Int("Id", next),
            GeologicalUnit = row.Text("GeologicalUnit"),
            RockType = row.Enum("RockType", RockType.Other),
            WeatheringGrade = row.Enum("WeatheringGrade", WeatheringGrade.SlightlyWeathered),
            UCS = row.Double("UCS_MPa", 0),
            RMR = row.Double("RMR", 0),
            QValue = row.Double("QValue", 0),
            RQD = row.Double("RQD_pct", 0),
            JointSpacing = row.Double("JointSpacing_m", 0),
            Groundwater = row.Enum("Groundwater", GroundwaterCondition.Damp),
            IsFoliated = row.Bool("IsFoliated"),
            SqueezingRisk = row.Bool("SqueezingRisk"),
            SourceReference = row.Text("SourceReference", "Imported CSV"),
            Notes = row.Text("Notes")
        });

    /// <summary>Rows only. A file that lacks a required column throws; a file with any bad row throws - use ParseStringWithErrors for the row-by-row report.</summary>
    public static List<NepalRockUnit> ParseString(string csv) => CsvImporter.RowsOrThrow(ParseStringWithErrors(csv));

    public static void Write(string path, IEnumerable<NepalRockUnit> units, BlastDesign? design = null) => OutputStamp.WriteCsv(path, BuildString(units), design);

    public static CsvImportResult<NepalRockUnit> ReadWithErrors(string path) => ParseStringWithErrors(File.ReadAllText(path, Encoding.UTF8));

    public static List<NepalRockUnit> Read(string path) => ParseString(File.ReadAllText(path, Encoding.UTF8));

    private static string Csv(string value) => CsvCell.Escape(value);

    private static string F(double value, int digits = 3) => value.ToString("F" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}

public static class HtmlReportExporter
{
    public static string BuildString(BlastDesign d)
    {
        StringBuilder sb = new();
        sb.AppendLine($"<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>{Branding.ProductName} Report</title>");
        sb.AppendLine("<style>body{font-family:Arial,Helvetica,sans-serif;background:#eef1f4;margin:0;color:#111}.page{background:white;max-width:1100px;margin:18px auto;padding:28px;box-shadow:0 2px 14px #0002}h1{margin:0 0 4px}h2{font-size:15px;margin-top:24px;border-bottom:1px solid #bbb;padding-bottom:5px}table{border-collapse:collapse;width:100%;font-size:12px}td,th{border:1px solid #c8ced6;padding:5px 7px}th{background:#e8ecef}.warn{background:#fff8df;border:1px solid #c18b00;padding:10px;margin-top:16px}.small{color:#555;font-size:12px}.stamp{background:#b3261e;color:white;font-weight:bold;font-size:20px;text-align:center;padding:8px;margin-bottom:14px}.mark{position:fixed;top:38%;left:0;width:100%;text-align:center;font-size:130px;font-weight:bold;color:#b3261e;opacity:0.13;transform:rotate(-30deg);pointer-events:none}</style></head><body><main class=\"page\">");
        string stamp = OutputStamp.Watermark(d);
        if (stamp.Length > 0) sb.AppendLine($"<div class=\"stamp\">{H(stamp)}</div><div class=\"mark\">{H(stamp)}</div>");
        sb.AppendLine($"<h1>{Branding.ProductName}</h1><div class=\"small\">{Branding.Tagline} report</div>");
        sb.AppendLine($"<div class=\"small\"><strong>Design method:</strong> {H(BlastDesignMethodCatalog.DesignModelLine(d))}</div>");
        sb.AppendLine("<h2>Project</h2>" + Table([
            ["Project", d.Input.ProjectName, "Tunnel/Shaft", d.Input.TunnelName],
            ["Chainage", d.Input.Chainage, "Drawing", d.Input.DrawingNo + " Rev. " + d.Input.Revision],
            ["Prepared by", d.Input.PreparedBy, "Checked by", d.Input.CheckedBy],
            ["Approved by", DesignApproval.ApproverText(d), "Design status", DesignApproval.StatusText(d)],
            ["0 Chainage XYZ", $"{F(d.Input.OriginX)}, {F(d.Input.OriginY)}, {F(d.Input.OriginZ)}", "Face Centre XYZ", $"{F(d.Input.FaceCenterX())}, {F(d.Input.FaceCenterY())}, {F(d.Input.FaceCenterZ())}"],
            ["Azimuth", F(d.Input.AzimuthDegrees) + " deg", "Gradient", F(d.Input.GradientPercent) + "%"]
        ]));
        sb.AppendLine("<h2>Design Basis</h2>" + Table([
            ["Geometry", d.Input.GeometryType.ToString(), "Area", F(d.FaceArea,2) + " m2"],
            ["Advance", F(d.Input.Advance,2) + " m", "Excavation Volume", F(d.ExcavationVolume,2) + " m3"],
            ["Rock", d.Input.RockType.ToString(), "RMR / Q", $"{F(d.Input.RMR,0)} / {F(d.Input.QValue,2)}"],
            ["Equipment", d.Input.DrillingEquipment.ToString(), "Cut Method", BlastDesignMethodCatalog.DisplayCut(d.CutMethodUsed)],
            ["Blast design method", d.Input.BlastDesignMethod.ToString(), "Method basis", MethodBasis(d.Input.BlastDesignMethod)],
            ["Supported cuts by method", BlastDesignMethodCatalog.SupportedCutsText(d.Input.BlastDesignMethod), "Selected cut support", BlastDesignMethodCatalog.SupportsCut(d.Input.BlastDesignMethod, d.CutMethodUsed) ? "Supported" : "Not supported"],
            ["Geology model", d.GeologyBasis.ProfileName, "Input model", d.GeologyBasis.SourceInputModel],
            ["Blastability", d.GeologyBasis.BlastabilityClass, "Confidence", d.GeologyBasis.ConfidenceScore.ToString("P0", CultureInfo.InvariantCulture)],
            ["Pull / overbreak risk", $"{d.GeologyBasis.PullRiskClass} / {d.GeologyBasis.OverbreakRiskClass}", "Vulnerable side", string.IsNullOrWhiteSpace(d.GeologyBasis.StructuralAdjustment.VulnerableSide) ? "-" : d.GeologyBasis.StructuralAdjustment.VulnerableSide],
            ["Structural correction factors", $"cut {F(d.GeologyBasis.CutChargeCorrectionFactor,2)}, stoping {F(d.GeologyBasis.StopingChargeCorrectionFactor,2)}, contour {F(d.GeologyBasis.ContourChargeCorrectionFactor,2)}", "Contour spacing / round length", $"{F(d.GeologyBasis.ContourSpacingCorrectionFactor,2)} / {F(d.GeologyBasis.RoundLengthCorrectionFactor,2)}"],
            ["Lookout toe offset", F(d.LookoutAngleResult.ToeOffsetM,3) + " m", "Max recommended advance", F(d.DrillingLengthLimit.MaximumRecommendedAdvance,2) + " m"],
            ["Explosive", d.Input.HasZonePlan() ? d.Input.ZoneProductSummary(p => p.Manufacturer + " - " + ProductStatus.NameWithStatus(p)) : d.Input.ExplosiveSnapshot.Manufacturer + " - " + ProductStatus.NameWithStatus(d.Input.ExplosiveSnapshot), "Detonator", d.Input.DetonatorSystem.ToString()]
        ]));
        sb.AppendLine("<h2>Summary</h2>" + Table([
            ["Total holes", d.TotalHoles.ToString(CultureInfo.InvariantCulture), "Total drilling", F(d.TotalDrillingMetres,1) + " m"],
            ["Total explosive", F(d.TotalExplosiveKg,1) + " kg", "Specific charge", F(d.SpecificCharge,2) + " kg/m3"],
            ["Specific drilling", F(d.SpecificDrilling,2) + " m/m3", "Max charge per delay", F(d.MaxChargePerDelayActual,2) + " kg"],
            ["Specific hole", F(d.SpecificHole,3) + " hole/m3", "Charge concentration", F(d.ChargeConcentration,3) + " kg/m"],
            ["Estimated PPV", F(d.PpvEstimate,2) + " mm/s", "PPV limit", F(d.PpvLimit,1) + " mm/s"],
            ["Vibration basis", $"R={F(d.Input.VibrationDistance,1)} m, K={F(d.Input.PpvSiteConstantK,0)}, alpha={F(d.Input.PpvAttenuationAlpha,2)}", "Warnings", d.Warnings.Count.ToString(CultureInfo.InvariantCulture)]
        ]));
        sb.AppendLine("<h2>Cut Recommendation</h2>" + CutRecommendation(d));
        sb.AppendLine("<h2>Engineering Blast Parameter Schedule</h2>" + BlastParameterSchedule(d));
        sb.AppendLine("<h2>Cut Design Stages</h2>" + CutStageDetails(d));
        sb.AppendLine("<h2>Zone Output Details</h2>" + ZoneOutputDetails(d));
        sb.AppendLine("<h2>Hole Group Summary</h2>" + GroupSummary(d));
        sb.AppendLine("<h2>Charge Combinations</h2>" + ChargeCombinations(d));
        sb.AppendLine("<h2>Firing Delay Review</h2>" + DelayReview(d));
        sb.AppendLine("<h2>Field Material and Approval Record</h2>" + FieldMaterialRecord(d));
        sb.AppendLine("<h2>Drillhole Schedule</h2>" + Schedule(d));
        sb.AppendLine("<h2>Formula Trace (Design Audit)</h2>" + MethodTraceTable(d));
        sb.AppendLine("<h2>Warnings</h2><ul>");
        foreach (DesignWarning warning in d.Warnings) sb.AppendLine($"<li><strong>{H(warning.Code)}</strong> [{warning.Severity}] {H(warning.Message)} {H(warning.Recommendation)}</li>");
        sb.AppendLine("</ul><div class=\"warn\">" + string.Join("<br>", OutputStamp.Lines(d).Select(H)) + "</div></main></body></html>");
        return sb.ToString();
    }

    public static void Write(string path, BlastDesign design) => File.WriteAllText(path, BuildString(design), Encoding.UTF8);

    private static string Schedule(BlastDesign d)
    {
        List<string[]> rows = [["HoleID","Group","Collar X","Collar Y","Bottom X","Bottom Y","Bottom advance","Collar Real X","Collar Real Y","Collar Real Z","Bottom Real X","Bottom Real Y","Bottom Real Z","Length","Dia","Angle","Charge","Comb","Bottom kg","Column kg","Bottom len","Column len","Bottom cartridges","Column cartridges","Delay","Time ms","Detonator","Interval no.","Remarks","Manual"]];
        rows.AddRange(d.Pattern.Holes.Select(h => new[] { h.HoleId, h.Group.ToString(), F(h.X), F(h.Y), F(h.BottomX), F(h.BottomY), F(h.BottomAdvance), F(h.RealX), F(h.RealY), F(h.RealZ), F(h.BottomRealX), F(h.BottomRealY), F(h.BottomRealZ), F(h.Length,2), F(h.Diameter,0), F(h.Angle,1), F(h.ChargeKg,2), h.ChargeCombinationId, F(h.BottomChargeKg,2), F(h.ColumnChargeKg,2), F(h.BottomChargeLength,2), F(h.ColumnChargeLength,2), F(h.BottomCartridgeCount,1), F(h.ColumnCartridgeCount,1), h.DelayNumber.ToString(CultureInfo.InvariantCulture), F(h.DelayTimeMs,1), DelayReviewCsvExporter.FormatDetonatorLabel(h), h.DetonatorIntervalNumber.ToString(CultureInfo.InvariantCulture), h.Remarks, h.IsManual ? "M" : "" }));
        return Table(rows);
    }

    private static string BlastParameterSchedule(BlastDesign d)
    {
        List<string[]> rows =
        [["No.", "Hole zone / stage", "Delay", "Depth m", "Holes", "Explosive", "Cartridge mm", "Cartridges / hole", "Charge / hole kg", "Subtotal kg", "Remarks"]];
        int sequence = 1;
        foreach (BlastParameterRow row in EngineeringBlastParameterSchedule.Build(d))
        {
            rows.Add([
                sequence++.ToString(CultureInfo.InvariantCulture),
                row.Name,
                row.Delay,
                F(row.AverageLengthM, 2),
                row.HoleCount.ToString(CultureInfo.InvariantCulture),
                row.Explosive,
                row.Cartridge,
                row.AverageCartridges > 0 ? F(row.AverageCartridges, 1) : "-",
                row.AverageChargeKg > 0 ? F(row.AverageChargeKg, 2) : "-",
                row.TotalChargeKg > 0 ? F(row.TotalChargeKg, 2) : "-",
                row.Remarks
            ]);
        }
        rows.Add(["", "TOTAL", "", "", d.TotalHoles.ToString(CultureInfo.InvariantCulture), "", "", "", "", F(d.TotalExplosiveKg, 2), $"Area {F(d.FaceArea,2)} m2; advance {F(d.Input.Advance,2)} m; specific charge {F(d.SpecificCharge,2)} kg/m3"]);
        return Table(rows);
    }

    private static string ChargeCombinations(BlastDesign d)
    {
        List<string[]> rows = [["ID", "Holes", "Groups", "Bottom kg/hole", "Column kg/hole", "Bottom len", "Column len", "Bottom cartridges", "Column cartridges"]];
        rows.AddRange(d.Pattern.Holes
            .Where(h => !string.IsNullOrWhiteSpace(h.ChargeCombinationId))
            .GroupBy(h => h.ChargeCombinationId)
            .OrderBy(g => g.Key)
            .Select(g => new[]
            {
                g.Key,
                g.Count().ToString(CultureInfo.InvariantCulture),
                string.Join(", ", g.Select(h => h.Group.ToString()).Distinct().OrderBy(v => v)),
                F(g.Average(h => h.BottomChargeKg), 2),
                F(g.Average(h => h.ColumnChargeKg), 2),
                F(g.Average(h => h.BottomChargeLength), 2),
                F(g.Average(h => h.ColumnChargeLength), 2),
                F(g.Average(h => h.BottomCartridgeCount), 1),
                F(g.Average(h => h.ColumnCartridgeCount), 1)
            }));
        if (rows.Count == 1) rows.Add(["-", "0", "-", "0", "0", "0", "0", "0", "0"]);
        return Table(rows);
    }

    private static string DelayReview(BlastDesign d)
    {
        List<string[]> rows =
        [
            ["Seq", "Delay", "Time ms", "Interval ms", "Detonator", "Holes", "Charge kg", "PPV mm/s", "Groups", "Hole IDs", "Charge OK", "PPV OK", "Sequence", "Action"],
            ["Note", "numbers = MS", "-", "-", "Roman = LP", "-", "-", "-", "-", "-", "-", "-", "-", "Relief holes are uncharged."]
        ];
        foreach (DelayReviewRow row in DelayReviewCsvExporter.BuildRows(d))
        {
            rows.Add([
                row.Sequence.ToString(CultureInfo.InvariantCulture),
                row.DelayNumber > 0 ? $"D{row.DelayNumber}" : "Relief",
                F(row.TimeMs, 1),
                F(row.IntervalMs, 1),
                row.DetonatorLabel,
                row.HoleCount.ToString(CultureInfo.InvariantCulture),
                F(row.ChargeKg, 2),
                F(row.PpvMmPerSecond, 2),
                row.Groups,
                row.HoleIds,
                row.MaxChargeOk ? "Yes" : "No",
                row.PpvOk ? "Yes" : "No",
                row.SequenceCheck,
                row.Action
            ]);
        }
        return Table(rows);
    }

    private static string FieldMaterialRecord(BlastDesign d)
    {
        int chargedHoles = d.Pattern.Holes.Count(h => !h.IsEmpty && h.ChargeKg > 0);
        int reliefHoles = d.Pattern.Holes.Count(h => h.IsEmpty);
        int msIntervals = d.Pattern.Holes
            .Where(h => !h.IsEmpty && IsMsDetonator(h))
            .Select(h => h.DetonatorIntervalNumber)
            .Distinct()
            .Count();
        int lpIntervals = d.Pattern.Holes
            .Where(h => !h.IsEmpty && IsLpDetonator(h))
            .Select(h => h.DetonatorIntervalNumber)
            .Distinct()
            .Count();

        List<string[]> rows =
        [
            ["Record item", "Design quantity", "Issued", "Used", "Returned / remarks"],
            ["Main explosive", F(d.TotalExplosiveKg, 2) + " kg", "", "", d.Input.HasZonePlan() ? d.Input.ZoneProductSummary(ProductStatus.NameWithStatus) : ProductStatus.NameWithStatus(d.Input.ExplosiveSnapshot)],
            ["Charged blast holes", chargedHoles.ToString(CultureInfo.InvariantCulture), "", "", "Exclude relief holes"],
            ["Relief / empty holes", reliefHoles.ToString(CultureInfo.InvariantCulture), "", "", "No charge"],
            ["MS delay intervals", msIntervals.ToString(CultureInfo.InvariantCulture), "", "", "Numbers on drawing = MS"],
            ["LP delay intervals", lpIntervals.ToString(CultureInfo.InvariantCulture), "", "", "Roman numerals on drawing = LP"],
            ["Drilling metres", F(d.TotalDrillingMetres, 1) + " m", "", "", "Verify against field drilling log"],
            ["Round approval", DesignApproval.StatusText(d), "", "", "Engineer review required before field use"],
            ["Prepared / checked / approved", $"{d.Input.PreparedBy} / {d.Input.CheckedBy} / {d.Input.ApprovedBy}", "", "", "Signatures to be completed on site copy"]
        ];
        return Table(rows);
    }

    private static bool IsMsDetonator(BlastHole hole)
    {
        string label = DelayReviewCsvExporter.FormatDetonatorLabel(hole);
        return label.Length > 0 && label.All(char.IsDigit);
    }

    private static bool IsLpDetonator(BlastHole hole)
    {
        string label = DelayReviewCsvExporter.FormatDetonatorLabel(hole);
        return label.Length > 0 && label.All(char.IsLetter);
    }

    private static string GroupSummary(BlastDesign d)
    {
        List<string[]> rows = [["Group", "Hole count", "Drilling m", "Charge kg", "Bottom kg", "Column kg", "Average delay"]];
        rows.AddRange(d.Pattern.Holes
            .GroupBy(h => h.Group)
            .OrderBy(g => g.Key.ToString())
            .Select(g => new[]
            {
                g.Key.ToString(),
                g.Count().ToString(CultureInfo.InvariantCulture),
                F(g.Sum(h => h.Length), 1),
                F(g.Sum(h => h.ChargeKg), 2),
                F(g.Sum(h => h.BottomChargeKg), 2),
                F(g.Sum(h => h.ColumnChargeKg), 2),
                F(g.Where(h => !h.IsEmpty).DefaultIfEmpty().Average(h => h?.DelayNumber ?? 0), 1)
            }));
        return Table(rows);
    }

    private static string ZoneOutputDetails(BlastDesign d)
    {
        List<string[]> rows = [["Zone", "Subsection", "Burden m", "Spacing m", "Rows/Delays", "Holes", "Avg length m", "Charge/hole kg", "Bottom kg", "Column kg", "Total kg", "Cart./hole", "Dia mm", "Notes"]];
        rows.AddRange(DesignEngine.SummarizePatternZones(d).Select(z => new[]
        {
            z.Zone,
            z.Subsection,
            z.BurdenM > 0 ? F(z.BurdenM, 2) : "-",
            z.SpacingM > 0 ? F(z.SpacingM, 2) : "-",
            z.RowOrDelayCount.ToString(CultureInfo.InvariantCulture),
            z.HoleCount.ToString(CultureInfo.InvariantCulture),
            z.AverageLengthM > 0 ? F(z.AverageLengthM, 2) : "-",
            z.AverageChargeKg > 0 ? F(z.AverageChargeKg, 2) : "-",
            z.AverageBottomChargeKg > 0 ? F(z.AverageBottomChargeKg, 2) : "-",
            z.AverageColumnChargeKg > 0 ? F(z.AverageColumnChargeKg, 2) : "-",
            z.TotalChargeKg > 0 ? F(z.TotalChargeKg, 2) : "-",
            z.AverageCartridgeCount > 0 ? F(z.AverageCartridgeCount, 1) : "-",
            z.AverageDiameterMm > 0 ? F(z.AverageDiameterMm, 0) : "-",
            z.Notes
        }));
        return Table(rows);
    }

    private static string CutStageDetails(BlastDesign d)
    {
        List<string[]> rows = [["Stage", "Delay", "Holes", "Side/span m", "Burden m", "Spacing m", "Total charge kg", "Charge/hole kg", "Avg length m", "Dia mm", "Notes"]];
        rows.AddRange(DesignEngine.SummarizeCutStages(d)
            .OrderBy(s => s.StageOrder)
            .Select(s => new[]
            {
                s.StageName,
                s.DelayNumber > 0 ? $"D{s.DelayNumber}" : "Relief",
                s.HoleCount.ToString(CultureInfo.InvariantCulture),
                F(s.SideLengthM, 2),
                s.BurdenM > 0 ? F(s.BurdenM, 2) : "-",
                s.AverageSpacingM > 0 ? F(s.AverageSpacingM, 2) : "-",
                F(s.TotalChargeKg, 2),
                F(s.AverageChargeKg, 2),
                F(s.AverageLengthM, 2),
                F(s.AverageDiameterMm, 0),
                s.Notes
            }));
        if (rows.Count == 1) rows.Add(["-", "-", "0", "-", "-", "-", "0", "0", "0", "0", "No cut-stage details available."]);
        return Table(rows);
    }

    private static string CutRecommendation(BlastDesign d)
    {
        List<string[]> rows =
        [
            ["Selected cut", BlastDesignMethodCatalog.DisplayCut(d.CutMethodUsed), "Recommended cut", BlastDesignMethodCatalog.DisplayCut(d.CutRecommendation.RecommendedMethod)],
            ["Recommendation score", F(d.CutRecommendation.Score, 0) + " / 100", "Reason", d.CutRecommendation.Reason]
        ];
        if (d.CutRecommendation.Scores.Count > 0)
        {
            rows.Add(["Method", "Score / 100", "Engineering note", ""]);
            rows.AddRange(d.CutRecommendation.Scores
                .OrderByDescending(s => s.Score)
                .Select(s => new[] { s.Method.ToString(), F(s.Score, 0), s.Reason, "" }));
        }
        return Table(rows);
    }

    private static string Table(IEnumerable<string[]> rows)
    {
        StringBuilder sb = new("<table>");
        foreach (string[] row in rows)
        {
            sb.Append("<tr>");
            foreach (string cell in row) sb.Append("<td>").Append(H(cell)).Append("</td>");
            sb.Append("</tr>");
        }
        return sb.Append("</table>").ToString();
    }

    private static string H(string value) => value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
    private static int DelayZoneRank(HoleGroupType group) => group switch
    {
        HoleGroupType.Cut => 1,
        HoleGroupType.Auxiliary => 2,
        HoleGroupType.Stoping => 3,
        HoleGroupType.Contour => 4,
        HoleGroupType.Lifter => 5,
        _ => 9
    };

    private static string HoleIdSample(IReadOnlyList<BlastHole> holes)
    {
        const int take = 10;
        string sample = string.Join(", ", holes.Take(take).Select(h => h.HoleId));
        return holes.Count <= take ? sample : sample + $" ... +{holes.Count - take}";
    }

    private static string DelayReviewAction(bool chargeOk, bool ppvOk, bool sequenceOk, bool mixedZones)
    {
        if (!sequenceOk) return "Review firing order before export.";
        if (!chargeOk && !ppvOk) return "Split delay group and reduce charge per delay.";
        if (!chargeOk) return "Split delay or reduce holes in this delay.";
        if (!ppvOk) return "Reduce charge per delay or review vibration constants.";
        if (mixedZones) return "Mixed zones in one delay; acceptable only after review.";
        return "OK for engineering review.";
    }

    private static string MethodBasis(BlastDesignMethod method) => method switch
    {
        BlastDesignMethod.NepalAdaptive => $"{Branding.ShortName} adaptive Nepal hydropower method",
        BlastDesignMethod.NTNU => "NTNU/SINTEF tunnel blasting model style",
        BlastDesignMethod.LangeforsKihlstrom => "Langefors-Kihlstrom burden and charge tradition",
        BlastDesignMethod.HolmbergPersson => "Holmberg-Persson controlled blasting emphasis",
        BlastDesignMethod.Konya => "Konya empirical burden approach",
        BlastDesignMethod.SwedishEmpirical => "Swedish empirical tunnel blast practice",
        BlastDesignMethod.DoEDNepal => "Nepal hydropower blast passport/documentation style",
        BlastDesignMethod.ZareBrulandComparison => "Zare-Bruland comparative model check",
        _ => "User-defined neutral method profile"
    };

    private static string MethodTraceTable(BlastDesign d)
    {
        if (d.MethodTrace.Count == 0)
            return "<p class=\"small\">No formula trace entries recorded.</p>";
        List<string[]> rows = [["#", "Item", "Value", "Unit", "Formula", "Source"]];
        int i = 1;
        foreach (DesignTraceEntry e in d.MethodTrace)
            rows.Add([i++.ToString(CultureInfo.InvariantCulture), e.Item, F(e.Value, 4), e.Unit, e.Formula, e.Source]);
        return Table(rows);
    }

    private static string F(double value, int digits = 3) => value.ToString("F" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}

public static class CalibrationSuggestionCsvExporter
{
    public static string BuildString(IEnumerable<CalibrationSuggestion> suggestions)
    {
        StringBuilder sb = new();
        sb.AppendLine("ParameterName,CurrentValue,SuggestedValue,ConfidenceLevel,BasedOnRoundCount,ApprovalStatus,ApprovedBy,ApprovalDate,ApprovalNote,Reason");
        foreach (CalibrationSuggestion s in suggestions)
        {
            sb.AppendLine(string.Join(",", [
                Csv(s.ParameterName),
                F(s.CurrentValue),
                F(s.SuggestedValue),
                Csv(s.ConfidenceLevel),
                s.BasedOnRoundCount.ToString(CultureInfo.InvariantCulture),
                Csv(s.ApprovalStatus.ToString()),
                Csv(s.ApprovedBy),
                Csv(s.ApprovalDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? ""),
                Csv(s.ApprovalNote),
                Csv(s.Reason)
            ]));
        }
        return sb.ToString();
    }

    public static void Write(string path, IEnumerable<CalibrationSuggestion> suggestions, BlastDesign? design = null) => OutputStamp.WriteCsv(path, BuildString(suggestions), design);

    private static string Csv(string value) => CsvCell.Escape(value);
    private static string F(double value, int digits = 3) => value.ToString("F" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}

public static class ConstructionEntityCsvExporter
{
    public static string BuildString(IEnumerable<ConstructionEntity> entities)
    {
        StringBuilder sb = new();
        sb.AppendLine("No,Type,PointCount,PointsXY_m,LengthOrRadius_m,MetricMeaning,Layer,Notes");
        int index = 1;
        foreach (ConstructionEntity entity in entities)
        {
            sb.AppendLine(string.Join(",", [
                index.ToString(CultureInfo.InvariantCulture),
                Csv(entity.Type.ToString()),
                entity.Points.Count.ToString(CultureInfo.InvariantCulture),
                Csv(FormatPoints(entity)),
                F(ConstructionMetric(entity)),
                Csv(ConstructionMetricLabel(entity)),
                Csv(string.IsNullOrWhiteSpace(entity.Layer) ? "CONSTRUCTION" : entity.Layer),
                Csv(entity.Notes)
            ]));
            index++;
        }
        return sb.ToString();
    }

    public static void Write(string path, IEnumerable<ConstructionEntity> entities, BlastDesign? design = null) => OutputStamp.WriteCsv(path, BuildString(entities), design);

    internal static string FormatPoints(ConstructionEntity entity) =>
        string.Join("; ", entity.Points.Select(p => $"({F(p.X)}, {F(p.Y)})"));

    internal static string ConstructionMetricLabel(ConstructionEntity entity) => entity.Type switch
    {
        ConstructionEntityType.Circle => "Radius from centre to second point",
        ConstructionEntityType.Curve => "Approximate curve length",
        _ => "Line length"
    };

    internal static double ConstructionMetric(ConstructionEntity entity)
    {
        if (entity.Points.Count < 2) return 0;
        ConstructionPoint p0 = entity.Points[0];
        ConstructionPoint p1 = entity.Points[1];
        if (entity.Type is ConstructionEntityType.Line or ConstructionEntityType.Circle)
        {
            return Distance(p0, p1);
        }

        if (entity.Type == ConstructionEntityType.Curve && entity.Points.Count >= 3)
        {
            ConstructionPoint p2 = entity.Points[2];
            double length = 0;
            double previousX = p0.X;
            double previousY = p0.Y;
            for (int i = 1; i <= 32; i++)
            {
                double t = i / 32.0;
                double x = CubicBezier(p0.X, p1.X, p1.X, p2.X, t);
                double y = CubicBezier(p0.Y, p1.Y, p1.Y, p2.Y, t);
                length += Math.Sqrt(Math.Pow(x - previousX, 2) + Math.Pow(y - previousY, 2));
                previousX = x;
                previousY = y;
            }
            return length;
        }

        return 0;
    }

    private static double Distance(ConstructionPoint a, ConstructionPoint b) =>
        Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));

    private static double CubicBezier(double a, double b, double c, double d, double t)
    {
        double u = 1.0 - t;
        return u * u * u * a + 3 * u * u * t * b + 3 * u * t * t * c + t * t * t * d;
    }

    private static string Csv(string value) => CsvCell.Escape(value);
    private static string F(double value, int digits = 3) => value.ToString("F" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}

public static class ReportSetExporter
{
    public static IReadOnlyList<string> Write(
        string basePath,
        BlastDesign design,
        IEnumerable<FieldResult> fieldResults,
        IEnumerable<ExplosiveProduct> explosiveProducts,
        IEnumerable<NepalRockUnit> nepalRockUnits,
        IEnumerable<CalibrationSuggestion> calibrationSuggestions,
        Func<FieldResult, string>? qualitySelector = null,
        IEnumerable<ConstructionEntity>? constructionEntities = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(basePath) ?? ".");
        List<FieldResult> results = fieldResults.ToList();
        List<ExplosiveProduct> explosives = explosiveProducts.ToList();
        List<NepalRockUnit> rocks = nepalRockUnits.ToList();
        List<CalibrationSuggestion> suggestions = calibrationSuggestions.ToList();
        List<ConstructionEntity> construction = (constructionEntities ?? []).ToList();

        List<string> files = [];
        WriteText(basePath + ".html", BuildHtmlWithAnnex(design, results, suggestions, qualitySelector, construction), files);
        PdfReportExporter.Write(basePath + ".pdf", design);
        files.Add(basePath + ".pdf");
        DxfExporter.Write(basePath + ".dxf", design, construction);
        files.Add(basePath + ".dxf");
        files.AddRange(WriteCsvSet(basePath, design, results, explosives, rocks, suggestions, qualitySelector, construction));
        WriteText(basePath + "_decision_support.json", BuildDecisionSupportJson(design, results, suggestions, qualitySelector, construction), files);
        WriteText(basePath + "_manifest.txt", BuildManifest(design, files), files);
        return files;
    }

    /// <summary>EXP-13: the CSV tables of the report set and nothing else. Returns the files written.</summary>
    public static IReadOnlyList<string> WriteCsvSet(
        string basePath,
        BlastDesign design,
        IEnumerable<FieldResult> fieldResults,
        IEnumerable<ExplosiveProduct> explosiveProducts,
        IEnumerable<NepalRockUnit> nepalRockUnits,
        IEnumerable<CalibrationSuggestion> calibrationSuggestions,
        Func<FieldResult, string>? qualitySelector = null,
        IEnumerable<ConstructionEntity>? constructionEntities = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(basePath) ?? ".");
        List<FieldResult> results = fieldResults.ToList();
        List<ExplosiveProduct> explosives = explosiveProducts.ToList();
        List<NepalRockUnit> rocks = nepalRockUnits.ToList();
        List<CalibrationSuggestion> suggestions = calibrationSuggestions.ToList();
        List<ConstructionEntity> construction = (constructionEntities ?? []).ToList();

        List<string> files = [];
        CsvExporter.Write(basePath + ".csv", design);
        files.Add(basePath + ".csv");
        DelayReviewCsvExporter.Write(basePath + "_delay_review.csv", design);
        files.Add(basePath + "_delay_review.csv");
        LearningFeatureCsvExporter.Write(basePath + "_learning_features.csv", design);
        files.Add(basePath + "_learning_features.csv");
        LearningQualityCsvExporter.Write(basePath + "_learning_quality.csv", design, results);
        files.Add(basePath + "_learning_quality.csv");
        ConstructionEntityCsvExporter.Write(basePath + "_construction_geometry.csv", construction, design);
        files.Add(basePath + "_construction_geometry.csv");
        FieldResultCsvExporter.Write(basePath + "_field_results.csv", results, qualitySelector, design);
        files.Add(basePath + "_field_results.csv");
        ExplosiveCsvExporter.Write(basePath + "_explosive_library.csv", explosives, design);
        files.Add(basePath + "_explosive_library.csv");
        NepalRockUnitCsvExporter.Write(basePath + "_nepal_rock_units.csv", rocks, design);
        files.Add(basePath + "_nepal_rock_units.csv");
        CalibrationSuggestionCsvExporter.Write(basePath + "_calibration_suggestions.csv", suggestions, design);
        files.Add(basePath + "_calibration_suggestions.csv");
        return files;
    }

    public static string BuildHtmlWithAnnex(
        BlastDesign design,
        IEnumerable<FieldResult> fieldResults,
        IEnumerable<CalibrationSuggestion> calibrationSuggestions,
        Func<FieldResult, string>? qualitySelector = null,
        IEnumerable<ConstructionEntity>? constructionEntities = null)
    {
        string html = HtmlReportExporter.BuildString(design);
        string annex = BuildFieldAndLearningAnnex(fieldResults, calibrationSuggestions, qualitySelector, constructionEntities ?? []);
        return html.Replace("</body>", annex + Environment.NewLine + "</body>", StringComparison.OrdinalIgnoreCase);
    }

    private static string BuildFieldAndLearningAnnex(
        IEnumerable<FieldResult> fieldResults,
        IEnumerable<CalibrationSuggestion> calibrationSuggestions,
        Func<FieldResult, string>? qualitySelector,
        IEnumerable<ConstructionEntity> constructionEntities)
    {
        List<FieldResult> results = fieldResults.ToList();
        List<CalibrationSuggestion> suggestions = calibrationSuggestions.ToList();
        List<ConstructionEntity> construction = constructionEntities.ToList();
        string fieldRows = results.Count == 0
            ? "<tr><td colspan='12'>No field results have been recorded for this project yet.</td></tr>"
            : string.Join(Environment.NewLine, results.OrderByDescending(r => r.BlastDate).Select(r =>
            {
                string quality = qualitySelector?.Invoke(r) ?? "";
                string notes = QualityNote(r);
                return
                "<tr>" +
                $"<td>{H(r.BlastDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))}</td>" +
                $"<td>{H(r.Chainage)}</td>" +
                $"<td>{H(r.Shift)}</td>" +
                $"<td>{H(r.DrillJumboType)}</td>" +
                $"<td>{F(r.PlannedAdvance, 2)}</td>" +
                $"<td>{F(r.ActualAdvance, 2)}</td>" +
                $"<td>{F(r.PullEfficiency * 100, 0)}%</td>" +
                $"<td>{F(r.MeasuredOverbreak, 2)}</td>" +
                $"<td>{F(r.TotalCycleTimeHours, 1)}</td>" +
                $"<td>{H(quality)}</td>" +
                $"<td>{H(notes)}</td>" +
                $"<td>{H(r.VerifiedBy)}</td>" +
                "</tr>";
            }));

        string calibrationRows = suggestions.Count == 0
            ? "<tr><td colspan='7'>No calibration suggestions are available. Add verified field results to start local learning.</td></tr>"
            : string.Join(Environment.NewLine, suggestions.Select(s =>
                "<tr>" +
                $"<td>{H(s.ParameterName)}</td>" +
                $"<td>{F(s.CurrentValue, 2)}</td>" +
                $"<td>{F(s.SuggestedValue, 2)}</td>" +
                $"<td>{H(s.ConfidenceLevel)}</td>" +
                $"<td>{s.BasedOnRoundCount}</td>" +
                $"<td>{s.ApprovalStatus}</td>" +
                $"<td>{H(string.IsNullOrWhiteSpace(s.ApprovalNote) ? s.Reason : s.ApprovalNote + " | " + s.Reason)}</td>" +
                "</tr>"));

        string constructionRows = construction.Count == 0
            ? "<tr><td colspan='6'>No construction/reference geometry has been drawn for this report set.</td></tr>"
            : string.Join(Environment.NewLine, construction.Select((entity, index) =>
                "<tr>" +
                $"<td>{index + 1}</td>" +
                $"<td>{entity.Type}</td>" +
                $"<td>{H(ConstructionEntityCsvExporter.FormatPoints(entity))}</td>" +
                $"<td>{F(ConstructionEntityCsvExporter.ConstructionMetric(entity), 3)}</td>" +
                $"<td>{H(ConstructionEntityCsvExporter.ConstructionMetricLabel(entity))}</td>" +
                $"<td>{H(entity.Notes)}</td>" +
                "</tr>"));

        return $@"
<section>
  <h2>Field Results and Local Learning Annex</h2>
  <p><strong>Decision-support only.</strong> Field-result trends and calibration suggestions require engineer review and approval before use in future blast designs.</p>
  <h3>Construction / Reference Geometry</h3>
  <table>
    <tr><th>No</th><th>Type</th><th>Local points X,Y m</th><th>Length or radius m</th><th>Metric meaning</th><th>Notes</th></tr>
    {constructionRows}
  </table>
  <h3>Recorded Field Results</h3>
  <table>
    <tr><th>Date</th><th>Chainage</th><th>Shift</th><th>Drill</th><th>Planned advance m</th><th>Actual advance m</th><th>Pull efficiency</th><th>Overbreak m</th><th>Cycle h</th><th>Quality</th><th>Quality notes</th><th>Verified by</th></tr>
    {fieldRows}
  </table>
  <h3>Calibration Suggestions</h3>
  <table>
    <tr><th>Parameter</th><th>Current</th><th>Suggested</th><th>Confidence</th><th>Rounds</th><th>Status</th><th>Reason</th></tr>
    {calibrationRows}
  </table>
</section>";
    }

    private static string BuildManifest(BlastDesign design, IReadOnlyList<string> files)
    {
        StringBuilder sb = new();
        sb.AppendLine($"{Branding.ProductName} Report Set Manifest");
        sb.AppendLine($"GeneratedAt: {DateTime.Now:O}");
        sb.AppendLine($"Project: {design.Input.ProjectName}");
        sb.AppendLine($"Tunnel/Shaft: {design.Input.TunnelName}");
        sb.AppendLine($"Chainage: {design.Input.Chainage}");
        sb.AppendLine($"DrawingNo: {design.Input.DrawingNo} Rev. {design.Input.Revision}");
        sb.AppendLine($"PreparedBy: {design.Input.PreparedBy}");
        sb.AppendLine($"CheckedBy: {design.Input.CheckedBy}");
        sb.AppendLine($"ApprovedBy: {DesignApproval.ApproverText(design)}");
        sb.AppendLine($"TotalHoles: {design.TotalHoles}");
        sb.AppendLine($"TotalExplosiveKg: {F(design.TotalExplosiveKg, 2)}");
        sb.AppendLine();
        sb.AppendLine("Files:");
        foreach (string file in files) sb.AppendLine($"- {Path.GetFileName(file)}");
        sb.AppendLine();
        string stamp = OutputStamp.Watermark(design);
        if (stamp.Length > 0) sb.AppendLine(stamp);
        foreach (string line in OutputStamp.Lines(design)) sb.AppendLine(line);
        return sb.ToString();
    }

    private static string BuildDecisionSupportJson(
        BlastDesign design,
        IEnumerable<FieldResult> fieldResults,
        IEnumerable<CalibrationSuggestion> calibrationSuggestions,
        Func<FieldResult, string>? qualitySelector,
        IEnumerable<ConstructionEntity> constructionEntities)
    {
        StringBuilder sb = new();
        sb.AppendLine("{");
        sb.AppendLine($"  \"format\": \"{Json(Branding.ShortName)}DecisionSupport\",");
        sb.AppendLine("  \"version\": \"1.0\",");
        sb.AppendLine($"  \"generatedAt\": \"{DateTime.Now:O}\",");
        sb.AppendLine($"  \"project\": \"{Json(design.Input.ProjectName)}\",");
        sb.AppendLine($"  \"tunnel\": \"{Json(design.Input.TunnelName)}\",");
        sb.AppendLine($"  \"chainage\": \"{Json(design.Input.Chainage)}\",");
        sb.AppendLine($"  \"blastDesignMethod\": \"{Json(design.Input.BlastDesignMethod.ToString())}\",");
        sb.AppendLine("  \"warnings\": [");
        sb.AppendLine(string.Join("," + Environment.NewLine, design.Warnings.Select(w =>
            $"    {{ \"code\": \"{Json(w.Code)}\", \"severity\": \"{Json(w.Severity.ToString())}\", \"message\": \"{Json(w.Message)}\", \"recommendation\": \"{Json(w.Recommendation)}\" }}")));
        sb.AppendLine("  ],");
        sb.AppendLine("  \"delayReview\": [");
        sb.AppendLine(string.Join("," + Environment.NewLine, DelayReviewCsvExporter.BuildRows(design).Select(r =>
            $"    {{ \"sequence\": {r.Sequence}, \"delayNumber\": {r.DelayNumber}, \"detonatorLabel\": \"{Json(r.DetonatorLabel)}\", \"timeMs\": {F(r.TimeMs, 1)}, \"intervalMs\": {F(r.IntervalMs, 1)}, \"holes\": {r.HoleCount}, \"chargeKg\": {F(r.ChargeKg, 2)}, \"ppvMmPerSecond\": {F(r.PpvMmPerSecond, 2)}, \"groups\": \"{Json(r.Groups)}\", \"holeIds\": \"{Json(r.HoleIds)}\", \"maxChargeOk\": {JsonBool(r.MaxChargeOk)}, \"ppvOk\": {JsonBool(r.PpvOk)}, \"sequenceCheck\": \"{Json(r.SequenceCheck)}\", \"action\": \"{Json(r.Action)}\" }}")));
        sb.AppendLine("  ],");
        LearningFeatureRow features = LearningFeatureCsvExporter.BuildRow(design);
        sb.AppendLine("  \"learningFeatures\": {");
        sb.AppendLine($"    \"geometryType\": \"{Json(features.GeometryType.ToString())}\",");
        sb.AppendLine($"    \"faceArea\": {F(features.FaceArea, 3)},");
        sb.AppendLine($"    \"rockType\": \"{Json(features.RockType.ToString())}\",");
        sb.AppendLine($"    \"weatheringGrade\": \"{Json(features.WeatheringGrade.ToString())}\",");
        sb.AppendLine($"    \"rmr\": {F(features.RMR, 1)},");
        sb.AppendLine($"    \"qValue\": {F(features.QValue, 3)},");
        sb.AppendLine($"    \"groundwaterCondition\": \"{Json(features.GroundwaterCondition.ToString())}\",");
        sb.AppendLine($"    \"cutMethod\": \"{Json(features.CutMethod.ToString())}\",");
        sb.AppendLine($"    \"drillingEquipment\": \"{Json(features.DrillingEquipment.ToString())}\",");
        sb.AppendLine($"    \"plannedAdvance\": {F(features.PlannedAdvance, 3)},");
        sb.AppendLine($"    \"plannedSpecificDrilling\": {F(features.PlannedSpecificDrilling, 3)},");
        sb.AppendLine($"    \"plannedSpecificCharge\": {F(features.PlannedSpecificCharge, 3)},");
        sb.AppendLine($"    \"totalHoleCount\": {features.TotalHoleCount},");
        sb.AppendLine($"    \"warningCount\": {features.WarningCount},");
        sb.AppendLine($"    \"appliedPullFactor\": {F(features.AppliedPullFactor, 3)},");
        sb.AppendLine($"    \"appliedOverbreakFactor\": {F(features.AppliedOverbreakFactor, 3)},");
        sb.AppendLine($"    \"appliedContourChargeFactor\": {F(features.AppliedContourChargeFactor, 3)},");
        sb.AppendLine($"    \"appliedContourSpacingFactor\": {F(features.AppliedContourSpacingFactor, 3)}");
        sb.AppendLine("  },");
        sb.AppendLine("  \"fieldResults\": [");
        sb.AppendLine(string.Join("," + Environment.NewLine, fieldResults.Select(r =>
            $"    {{ \"chainage\": \"{Json(r.Chainage)}\", \"actualAdvance\": {F(r.ActualAdvance, 3)}, \"pullEfficiency\": {F(r.PullEfficiency, 4)}, \"overbreak\": {F(r.MeasuredOverbreak, 3)}, \"cycleHours\": {F(r.TotalCycleTimeHours, 2)}, \"quality\": \"{Json(qualitySelector?.Invoke(r) ?? "")}\", \"qualityNote\": \"{Json(QualityNote(r))}\" }}")));
        sb.AppendLine("  ],");
        sb.AppendLine("  \"learningQuality\": [");
        sb.AppendLine(string.Join("," + Environment.NewLine, LearningQualityCsvExporter.BuildRows(design, fieldResults).Select(r =>
            $"    {{ \"blastRoundId\": {r.BlastRoundId}, \"chainage\": \"{Json(r.Chainage)}\", \"quality\": \"{Json(r.Quality.ToString())}\", \"usedForCalibration\": {JsonBool(r.UsedForCalibration)}, \"missingItems\": \"{Json(r.MissingItems)}\", \"explanation\": \"{Json(r.Explanation)}\", \"rockClass\": \"{Json(r.RockClass)}\", \"pullEfficiency\": {F(r.PullEfficiency, 4)}, \"measuredOverbreak\": {F(r.MeasuredOverbreak, 3)} }}")));
        sb.AppendLine("  ],");
        sb.AppendLine("  \"constructionGeometry\": [");
        sb.AppendLine(string.Join("," + Environment.NewLine, constructionEntities.Select((entity, index) =>
            $"    {{ \"no\": {index + 1}, \"type\": \"{Json(entity.Type.ToString())}\", \"points\": \"{Json(ConstructionEntityCsvExporter.FormatPoints(entity))}\", \"lengthOrRadius\": {F(ConstructionEntityCsvExporter.ConstructionMetric(entity), 3)}, \"metricMeaning\": \"{Json(ConstructionEntityCsvExporter.ConstructionMetricLabel(entity))}\", \"notes\": \"{Json(entity.Notes)}\" }}")));
        sb.AppendLine("  ],");
        sb.AppendLine("  \"calibrationSuggestions\": [");
        sb.AppendLine(string.Join("," + Environment.NewLine, calibrationSuggestions.Select(s =>
            $"    {{ \"parameter\": \"{Json(s.ParameterName)}\", \"current\": {F(s.CurrentValue, 3)}, \"suggested\": {F(s.SuggestedValue, 3)}, \"confidence\": \"{Json(s.ConfidenceLevel)}\", \"rounds\": {s.BasedOnRoundCount}, \"status\": \"{Json(s.ApprovalStatus.ToString())}\", \"reason\": \"{Json(s.Reason)}\" }}")));
        sb.AppendLine("  ],");
        sb.AppendLine($"  \"stamp\": \"{Json(OutputStamp.Watermark(design))}\",");
        sb.AppendLine($"  \"approvalStatus\": \"{Json(DesignApproval.StatusText(design))}\",");
        sb.AppendLine($"  \"producedWith\": \"{Json(BuildInfo.Display)}\",");
        sb.AppendLine($"  \"libraryVersion\": \"{Json(LibraryInfo.Version)}\",");
        sb.AppendLine($"  \"notice\": \"{Json(Branding.DisclaimerText)}\"");
        sb.AppendLine("}");
        return sb.ToString();
    }

    private static void WriteText(string path, string content, List<string> files)
    {
        File.WriteAllText(path, content, Encoding.UTF8);
        files.Add(path);
    }

    private static string H(string value) => value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
    private static string Json(string value) =>
        System.Text.Json.JsonEncodedText.Encode(value, System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping).ToString();
    private static string JsonBool(bool value) => value ? "true" : "false";
    private static string F(double value, int digits = 3) => value.ToString("F" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    private static string QualityNote(FieldResult result)
    {
        List<string> missing = [];
        if (string.IsNullOrWhiteSpace(result.Shift)) missing.Add("shift");
        if (string.IsNullOrWhiteSpace(result.DrillJumboType)) missing.Add("drill");
        if (string.IsNullOrWhiteSpace(result.HoleMarkingMethod)) missing.Add("marking");
        if (result.AverageHoleDeviation <= 0 && result.DrillingAccuracyRating <= 0) missing.Add("accuracy");
        if (result.TotalCycleTimeHours <= 0) missing.Add("cycle");
        return missing.Count == 0 ? "Execution context complete" : "Missing " + string.Join(", ", missing);
    }
}

/// <summary>Extent of one sheet block, in drawing units (metres).</summary>
public sealed record DxfBlockBox(string Name, double MinX, double MinY, double MaxX, double MaxY);

/// <summary>The DXF text plus the measured extents of every block and of the frame.</summary>
public sealed record DxfSheetLayout(string Dxf, IReadOnlyList<DxfBlockBox> Blocks, DxfBlockBox Frame);

public static class DxfExporter
{
    public static string BuildString(BlastDesign design) => BuildString(design, []);

    public static string BuildString(BlastDesign design, IEnumerable<ConstructionEntity> constructionEntities) =>
        BuildLayout(design, constructionEntities).Dxf;

    /// <summary>
    /// Builds the DXF and reports where every sheet block ended up. Each block (title, face view, summary
    /// column, tables, sections, notes, title-block table) is drawn at its own origin, measured, and then
    /// placed in a zone so that no two blocks overlap and the frame always encloses all of them.
    /// </summary>
    public static DxfSheetLayout BuildLayout(BlastDesign design, IEnumerable<ConstructionEntity> constructionEntities)
    {
        using InvariantCultureScope culture = InvariantCultureScope.Enter(); // INF-40
        ExportGeometry g = ExportGeometry.Compute(design.Input);
        List<ConstructionEntity> construction = constructionEntities.ToList();
        List<string> header = [];
        List<string> e; // face view
        header.Add(Text("TITLE_BLOCK", 0, 0.38, 0.22, $"{Branding.ProductName.ToUpperInvariant()} - BLAST DESIGN DRAWING"));
        header.Add(Text("SUMMARY", 0, 0.16, 0.12, $"{design.Input.ProjectName} | {design.Input.TunnelName} | {design.Input.Chainage}"));
        header.Add(Text("SUMMARY", 0, 0, 0.10, $"Drawing {design.Input.DrawingNo} Rev {design.Input.Revision} | Status: {DesignApproval.StatusText(design)}"));
        e = BuildFace(design, g, construction);
        List<string> cutDetail = BuildCutDetail(design);
        List<string> summary = [];
        double x = 0;
        double y = 0;
        foreach (string row in new[]
        {
            "DESIGN SUMMARY",
            $"Area: {F(design.FaceArea,2)} m2",
            $"Advance: {F(design.Input.Advance,2)} m",
            $"Total holes: {design.TotalHoles}",
            $"Drilling: {F(design.TotalDrillingMetres,1)} m",
            $"Explosive: {F(design.TotalExplosiveKg,1)} kg",
            $"Specific charge: {F(design.SpecificCharge,2)} kg/m3",
            $"Max delay charge: {F(design.MaxChargePerDelayActual,2)} kg",
            $"Estimated PPV: {F(design.PpvEstimate,2)} mm/s at {F(design.Input.VibrationDistance,1)} m (limit {F(design.PpvLimit,1)} mm/s)",
            $"Drawing: {design.Input.DrawingNo} Rev {design.Input.Revision}",
            $"Prepared: {design.Input.PreparedBy}",
            $"Checked: {design.Input.CheckedBy}",
            $"Approved: {DesignApproval.ApproverText(design)}",
            $"Status: {DesignApproval.StatusText(design)}",
            $"Face centre E / N / RL: {F(design.Input.FaceCenterX(), 3)}, {F(design.Input.FaceCenterY(), 3)}, {F(design.Input.FaceCenterZ(), 3)}",
            $"Method: {design.Input.BlastDesignMethod}",
            $"Method supports: {BlastDesignMethodCatalog.SupportedCutsText(design.Input.BlastDesignMethod)}",
            $"Cut: {BlastDesignMethodCatalog.DisplayCut(design.CutMethodUsed)}",
            $"Selected cut support: {(BlastDesignMethodCatalog.SupportsCut(design.Input.BlastDesignMethod, design.CutMethodUsed) ? "SUPPORTED" : "NOT SUPPORTED")}",
            $"Cut score: {F(design.CutRecommendation.Score,0)}/100",
            $"RMR/Q: {F(design.Input.RMR,0)}/{F(design.Input.QValue,2)}",
            $"Geology model: {design.GeologyBasis.ProfileName}",
            $"Blastability: {design.GeologyBasis.BlastabilityClass} | confidence {design.GeologyBasis.ConfidenceScore:P0}",
            $"Pull/overbreak risk: {design.GeologyBasis.PullRiskClass}/{design.GeologyBasis.OverbreakRiskClass}",
            $"Vulnerable side: {(string.IsNullOrWhiteSpace(design.GeologyBasis.StructuralAdjustment.VulnerableSide) ? "-" : design.GeologyBasis.StructuralAdjustment.VulnerableSide)}",
            $"Structural factors C/S/Contour: {F(design.GeologyBasis.CutChargeCorrectionFactor,2)}/{F(design.GeologyBasis.StopingChargeCorrectionFactor,2)}/{F(design.GeologyBasis.ContourChargeCorrectionFactor,2)}",
            $"Lookout toe offset: {F(design.LookoutAngleResult.ToeOffsetM,3)} m",
            $"Max recommended advance: {F(design.DrillingLengthLimit.MaximumRecommendedAdvance,2)} m"
        })
        {
            summary.Add(Text("SUMMARY", x, y, 0.10, row));
            y -= 0.22;
        }
        List<string> legend = [];
        AddDrawingLegend(legend, design, 0, 0);
        List<string> parameters = [];
        AddBlastParameterTable(parameters, design, 0, 0);
        List<string> delays = [];
        AddDelayTable(delays, design, 0, 0);
        List<string> notes = [];
        AddEngineeringNotes(notes, design, 0, 0);
        List<string> status = [];
        AddOutputStampLines(status, design, 0, 0);
        List<string> sectionHh = [];
        AddSectionElevationDxf(sectionHh, design, g);
        List<string> sectionVv = [];
        AddVerticalSectionDxf(sectionVv, design, g);
        // OD-19 (2026-12-09): the charge-combination table is on the drawing - the hole labels carry the
        // combination ID and the engineer reads its bottom/column split here.
        List<string> charge = [];
        AddChargeCombinationTable(charge, design, 0, 0);

        // ---- zone layout -------------------------------------------------------------------------------
        // Zones: HEADER on top; FACE (fixed at the model origin) with the right-hand summary columns beside it
        // (legend, parameter and delay tables stack in columns no taller than the face view or 7 m); the lower
        // shelf (sections, charge table, notes, status) wraps at the width of the upper zones; the title-block
        // table and disclaimer strip close the sheet. The frame is the bounding box of everything plus a margin.
        const double gap = 0.3;
        List<(string Name, List<string> Ents)> placed = [];
        DxfBox faceBox = Measure(e)!.Value;
        placed.Add(("FACE", e));
        double headerTextWidth = header.Select(t => Measure([t])!.Value.Width).Max();
        AddStampBox(header, design, headerTextWidth * 1.25 + 0.5);
        List<string> headerPlaced = PlaceBottomLeft(header, faceBox.MinX, faceBox.MaxY + gap);
        placed.Add(("HEADER", headerPlaced));

        double colX = faceBox.MaxX + 2 * gap, colTop = faceBox.MaxY, colY = colTop, colW = 0;
        double colLimit = Math.Max(faceBox.MaxY - faceBox.MinY, 7.0);
        DxfBox? rightZone = null;
        foreach ((string Name, List<string> Ents) block in new[] { ("SUMMARY", summary), ("CUT_DETAIL", cutDetail), ("LEGEND", legend), ("BLAST_PARAMETERS", parameters), ("DELAYS", delays) })
        {
            DxfBox? m = Measure(block.Ents);
            if (m is null) continue;
            DxfBox box = m.Value;
            if (colY < colTop && colTop - (colY - box.Height) > colLimit)
            {
                colX += colW + gap;
                colY = colTop;
                colW = 0;
            }
            placed.Add((block.Name, PlaceTopLeft(block.Ents, colX, colY)));
            colW = Math.Max(colW, box.Width);
            colY -= box.Height + gap;
            DxfBox placedBox = new(colX, colY + gap, colX + box.Width, colY + gap + box.Height);
            rightZone = rightZone is null ? placedBox : rightZone.Value.Union(placedBox);
        }

        DxfBox upper = faceBox.Union(Measure(headerPlaced)!.Value);
        if (rightZone is not null) upper = upper.Union(rightZone.Value);
        double shelfLeft = faceBox.MinX;
        double shelfTop = Math.Min(faceBox.MinY, rightZone?.MinY ?? faceBox.MinY) - gap;
        double shelfWidth = Math.Max(upper.MaxX - shelfLeft, 8.0);
        double sx = shelfLeft, sy = shelfTop, rowHeight = 0;
        foreach ((string Name, List<string> Ents) block in new[] { ("SECTION_HH", sectionHh), ("SECTION_VV", sectionVv), ("CHARGE_COMBINATIONS", charge), ("NOTES", notes), ("STATUS_STAMP", status) })
        {
            DxfBox? m = Measure(block.Ents);
            if (m is null) continue;
            DxfBox box = m.Value;
            if (sx > shelfLeft && sx + box.Width > shelfLeft + shelfWidth)
            {
                sx = shelfLeft;
                sy -= rowHeight + gap;
                rowHeight = 0;
            }
            placed.Add((block.Name, PlaceTopLeft(block.Ents, sx, sy)));
            sx += box.Width + gap;
            rowHeight = Math.Max(rowHeight, box.Height);
        }

        DxfBox content = placed.Select(p => Measure(p.Ents)!.Value).Aggregate((a, b) => a.Union(b));
        const double stripHeight = 0.45, tableHeight = 0.68;
        double disclaimerWidth = 0.16 + EstimateTextWidth(0.08, Branding.DisclaimerText);
        double firstStripWidth = 0.16 + EstimateTextWidth(0.08, DisclaimerLine1);
        // Frame values are rounded outward to the 3 decimals the DXF writes, so a block that spans the frame
        // exactly (title table, disclaimer strip) cannot end up a rounding error outside it.
        double frameMinX = Math.Floor((content.MinX - gap) * 1000) / 1000;
        double frameMaxX = Math.Ceiling((frameMinX + Math.Max(Math.Max(content.Width + 2 * gap, 8.0), Math.Max(disclaimerWidth, firstStripWidth))) * 1000) / 1000;
        double frameMaxY = Math.Ceiling((content.MaxY + gap) * 1000) / 1000;
        double tableTop = Math.Round(content.MinY - gap, 3);
        double tableBottom = Math.Round(tableTop - tableHeight, 3);
        double frameMinY = Math.Round(tableBottom - stripHeight, 3);

        List<string> titleTable = [];
        AddTitleBlockTable(titleTable, design, frameMinX, frameMaxX, tableBottom, tableTop);
        placed.Add(("TITLE_TABLE", titleTable));
        List<string> frame = [];
        AddFrame(frame, frameMinX, frameMinY, frameMaxX, frameMaxY, tableBottom);
        DxfBox frameBox = new(frameMinX, frameMinY, frameMaxX, frameMaxY);
        placed.Add(("DISCLAIMER_STRIP", [.. frame.Skip(5)]));

        List<DxfBlockBox> blocks = placed.Select(p =>
        {
            DxfBox m = Measure(p.Ents)!.Value;
            return new DxfBlockBox(p.Name, m.MinX, m.MinY, m.MaxX, m.MaxY);
        }).ToList();

        List<string> output =
        [
            "0","SECTION","2","HEADER",
            "9","$ACADVER","1","AC1009",
            "9","$INSUNITS","70","6",
            "0","ENDSEC"
        ];
        AddLayerTable(output);
        output.AddRange(new[] { "0", "SECTION", "2", "ENTITIES" });
        output.AddRange(frame.Take(5));
        foreach ((string Name, List<string> Ents) block in placed.Where(p => p.Name != "DISCLAIMER_STRIP")) output.AddRange(block.Ents);
        output.AddRange(frame.Skip(5));
        output.AddRange(["0", "ENDSEC", "0", "EOF"]);
        return new DxfSheetLayout(string.Join("\r\n", output) + "\r\n", blocks,
            new DxfBlockBox("FRAME", frameBox.MinX, frameBox.MinY, frameBox.MaxX, frameBox.MaxY));
    }

    private const string DisclaimerLine1 = "Prepared / Checked / Approved fields are listed in the drawing summary. Verify in field before execution.";

    private readonly record struct DxfBox(double MinX, double MinY, double MaxX, double MaxY)
    {
        public double Width => MaxX - MinX;
        public double Height => MaxY - MinY;
        public DxfBox Union(DxfBox o) => new(Math.Min(MinX, o.MinX), Math.Min(MinY, o.MinY), Math.Max(MaxX, o.MaxX), Math.Max(MaxY, o.MaxY));
    }

    /// <summary>Conservative text width: 0.7 x height per character (wider than most CAD fonts).</summary>
    private static double EstimateTextWidth(double size, string text) => 0.7 * size * text.Length;

    /// <summary>Bounding box of the entities (LINE, CIRCLE, TEXT incl. rotation) or null if there are none.</summary>
    private static DxfBox? Measure(IEnumerable<string> entities)
    {
        bool any = false;
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        void Add(double x, double y)
        {
            any = true;
            minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
            minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
        }
        foreach (string ent in entities)
        {
            string[] c = ent.Split("\r\n");
            string type = c.Length > 1 ? c[1] : "";
            double x1 = 0, y1 = 0, x2 = 0, y2 = 0, size = 0, angle = 0;
            string text = "";
            for (int k = 0; k + 1 < c.Length; k += 2)
            {
                string v = c[k + 1];
                switch (c[k])
                {
                    case "10": x1 = P(v); break;
                    case "20": y1 = P(v); break;
                    case "11": x2 = P(v); break;
                    case "21": y2 = P(v); break;
                    case "40": size = P(v); break;
                    case "50": angle = P(v) * Math.PI / 180.0; break;
                    case "1": text = v; break;
                }
            }
            if (type == "LINE") { Add(x1, y1); Add(x2, y2); }
            else if (type == "CIRCLE") { Add(x1 - size, y1 - size); Add(x1 + size, y1 + size); }
            else if (type == "TEXT")
            {
                double w = EstimateTextWidth(size, text);
                double cos = Math.Cos(angle), sin = Math.Sin(angle);
                foreach ((double dx, double dy) in new[] { (0.0, -0.25 * size), (w, -0.25 * size), (w, size), (0.0, size) })
                {
                    Add(x1 + dx * cos - dy * sin, y1 + dx * sin + dy * cos);
                }
            }
        }
        return any ? new DxfBox(minX, minY, maxX, maxY) : null;

        static double P(string v) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : 0;
    }

    private static List<string> PlaceTopLeft(List<string> ents, double left, double top)
    {
        DxfBox b = Measure(ents)!.Value;
        return Shift(ents, left - b.MinX, top - b.MaxY);
    }

    private static List<string> PlaceBottomLeft(List<string> ents, double left, double bottom)
    {
        DxfBox b = Measure(ents)!.Value;
        return Shift(ents, left - b.MinX, bottom - b.MinY);
    }

    /// <summary>Translates entities by rewriting the X (10, 11) and Y (20, 21) group values.</summary>
    private static List<string> Shift(List<string> ents, double dx, double dy)
    {
        List<string> result = new(ents.Count);
        foreach (string ent in ents)
        {
            string[] c = ent.Split("\r\n");
            for (int k = 0; k + 1 < c.Length; k += 2)
            {
                bool isX = c[k] is "10" or "11", isY = c[k] is "20" or "21";
                if ((isX || isY) && double.TryParse(c[k + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                {
                    c[k + 1] = F(v + (isX ? dx : dy));
                }
            }
            result.Add(string.Join("\r\n", c));
        }
        return result;
    }

    public static void Write(string path, BlastDesign design) => Write(path, design, []);

    public static void Write(string path, BlastDesign design, IEnumerable<ConstructionEntity> constructionEntities) =>
        File.WriteAllBytes(path, Encoding.ASCII.GetBytes(BuildString(design, constructionEntities)));

    /// <summary>EXP-5/EXP-6: status, version and library lines under the notes, and the stamp across the face view.</summary>
    private static void AddOutputStampLines(List<string> e, BlastDesign design, double x, double y)
    {
        foreach (string line in OutputStamp.Lines(design).Take(3))
        {
            e.Add(Text("TITLE_BLOCK", x, y, 0.06, line));
            y -= 0.10;
        }
    }

    private static void AddLayerTable(List<string> e)
    {
        e.AddRange(new[] { "0","SECTION","2","TABLES" });
        e.AddRange(new[]
        {
            "0","TABLE","2","LTYPE","70","3",
            "0","LTYPE","2","CONTINUOUS","70","0","3","Solid line","72","65","73","0","40","0.0",
            "0","LTYPE","2","DASHED","70","0","3","Dashed","72","65","73","2","40","0.15","49","0.1","49","-0.05",
            "0","LTYPE","2","CENTER","70","0","3","Chain","72","65","73","4","40","0.45","49","0.3","49","-0.05","49","0.05","49","-0.05",
            "0","ENDTAB"
        });
        e.AddRange(new[] { "0","TABLE","2","LAYER","70","29" });
        AddLayer(e, "FRAME", 7);
        AddLayer(e, "TITLE_BLOCK", 7);
        AddLayer(e, "OUTLINE", 6);
        AddLayer(e, "CENTERLINE", 8);
        AddLayer(e, "CUT", 1);
        AddLayer(e, "EMPTY", 4);
        AddLayer(e, "STOPING", 2);
        AddLayer(e, "CONTOUR", 3);
        AddLayer(e, "LIFTER", 5);
        AddLayer(e, "AUXILIARY", 7);
        AddLayer(e, "LABELS", 7);
        AddLayer(e, "DELAY_LABELS", 1);
        AddLayer(e, "ZONE_LINES", 8);
        AddLayer(e, "DIMENSIONS", 5);
        AddLayer(e, "DELAYS", 30);
        AddLayer(e, "CHARGING", 40);
        AddLayer(e, "SUMMARY", 7);
        AddLayer(e, "NOTES", 7);
        AddLayer(e, "CONSTRUCTION", 160);
        AddLayer(e, "SECTION_VIEW", 3);
        AddLayer(e, "SECTION_CUT", 4);
        AddLayer(e, "SECTION_STEMMING", 8);
        AddLayer(e, "SECTION_CHARGE", 1);
        AddLayer(e, "SECTION_FACE", 7);
        AddLayer(e, "SECTION_OUTLINE", 6);
        AddLayer(e, "SECTION_ADVANCE", 2);
        AddLayer(e, "SECTION_DIM", 5);
        AddLayer(e, "STAMP", 1);
        AddLayer(e, "DETAIL", 6);
        e.AddRange(new[] { "0","ENDTAB","0","ENDSEC" });
    }

    private static void AddLayer(List<string> e, string name, int colour)
    {
        e.AddRange(new[] { "0","LAYER","2",name,"70","0","62",colour.ToString(CultureInfo.InvariantCulture),"6","CONTINUOUS" });
    }

    /// <summary>First five entries: the frame rectangle and the title-strip line; the rest: the disclaimer text.</summary>
    private static void AddFrame(List<string> e, double minX, double minY, double maxX, double maxY, double stripTopY)
    {
        e.Add(Line("FRAME", minX, minY, maxX, minY));
        e.Add(Line("FRAME", maxX, minY, maxX, maxY));
        e.Add(Line("FRAME", maxX, maxY, minX, maxY));
        e.Add(Line("FRAME", minX, maxY, minX, minY));
        e.Add(Line("TITLE_BLOCK", minX, stripTopY, maxX, stripTopY));
        e.Add(Text("TITLE_BLOCK", minX + 0.08, minY + 0.24, 0.08, DisclaimerLine1));
        e.Add(Text("TITLE_BLOCK", minX + 0.08, minY + 0.10, 0.08, Branding.DisclaimerText));
    }

    private static void AddTitleBlockTable(List<string> e, BlastDesign design, double minX, double maxX, double minY, double maxY)
    {
        double labelX = minX + 0.08;
        double valueX = minX + 1.1;
        double midX = minX + (maxX - minX) * 0.52;
        double midValueX = midX + 1.0;
        e.Add(Line("TITLE_BLOCK", minX, minY, maxX, minY));
        e.Add(Line("TITLE_BLOCK", maxX, minY, maxX, maxY));
        e.Add(Line("TITLE_BLOCK", maxX, maxY, minX, maxY));
        e.Add(Line("TITLE_BLOCK", minX, maxY, minX, minY));
        e.Add(Line("TITLE_BLOCK", midX - 0.12, minY, midX - 0.12, maxY));
        for (int i = 1; i <= 3; i++)
        {
            double y = maxY - i * 0.17;
            e.Add(Line("TITLE_BLOCK", minX, y, maxX, y));
        }

        AddTitlePair(e, labelX, valueX, maxY - 0.12, "Project", design.Input.ProjectName);
        AddTitlePair(e, midX, midValueX, maxY - 0.12, "Drawing", $"{design.Input.DrawingNo} Rev {design.Input.Revision}");
        AddTitlePair(e, labelX, valueX, maxY - 0.29, "Tunnel", design.Input.TunnelName);
        AddTitlePair(e, midX, midValueX, maxY - 0.29, "Chainage", design.Input.Chainage);
        AddTitlePair(e, labelX, valueX, maxY - 0.46, "Prepared", design.Input.PreparedBy);
        AddTitlePair(e, midX, midValueX, maxY - 0.46, "Checked", design.Input.CheckedBy);
        AddTitlePair(e, labelX, valueX, maxY - 0.63, "Approved", DesignApproval.ApproverText(design));
        AddTitlePair(e, midX, midValueX, maxY - 0.63, "Date", design.Input.DesignDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    private static void AddTitlePair(List<string> e, double labelX, double valueX, double y, string label, string value)
    {
        e.Add(Text("TITLE_BLOCK", labelX, y, 0.065, label + ":"));
        e.Add(Text("TITLE_BLOCK", valueX, y, 0.065, string.IsNullOrWhiteSpace(value) ? "-" : value));
    }

    private static void AddScaleBar(List<string> e, double x, double y)
    {
        e.Add(Text("SUMMARY", x, y + 0.12, 0.075, "Scale bar: 1 m"));
        e.Add(Line("FRAME", x, y, x + 1.0, y));
        e.Add(Line("FRAME", x, y - 0.04, x, y + 0.04));
        e.Add(Line("FRAME", x + 0.5, y - 0.03, x + 0.5, y + 0.03));
        e.Add(Line("FRAME", x + 1.0, y - 0.04, x + 1.0, y + 0.04));
        e.Add(Text("SUMMARY", x - 0.02, y - 0.14, 0.06, "0"));
        e.Add(Text("SUMMARY", x + 0.44, y - 0.14, 0.06, "0.5"));
        e.Add(Text("SUMMARY", x + 0.94, y - 0.14, 0.06, "1.0 m"));
    }

    private static void AddDrawingLegend(List<string> e, BlastDesign design, double x, double y)
    {
        Dictionary<HoleGroupType, int> counts = design.Pattern.Holes
            .GroupBy(h => h.Group)
            .ToDictionary(g => g.Key, g => g.Count());
        string status = DrawingReviewStatus(design);

        e.Add(Text("SUMMARY", x, y, 0.10, "DRAWING LEGEND"));
        y -= 0.22;
        AddLegendRow(e, x, y, HoleGroupType.Cut, "C", "Cut holes", counts.GetValueOrDefault(HoleGroupType.Cut)); y -= 0.18;
        AddLegendRow(e, x, y, HoleGroupType.Empty, "E", "Empty / relief holes", counts.GetValueOrDefault(HoleGroupType.Empty)); y -= 0.18;
        AddLegendRow(e, x, y, HoleGroupType.Auxiliary, "A", "Auxiliary easers", counts.GetValueOrDefault(HoleGroupType.Auxiliary)); y -= 0.18;
        AddLegendRow(e, x, y, HoleGroupType.Stoping, "S", "Stoping / production holes", counts.GetValueOrDefault(HoleGroupType.Stoping)); y -= 0.18;
        AddLegendRow(e, x, y, HoleGroupType.Contour, "P", "Perimeter / contour holes", counts.GetValueOrDefault(HoleGroupType.Contour)); y -= 0.18;
        AddLegendRow(e, x, y, HoleGroupType.Lifter, "L", "Lifter / invert holes", counts.GetValueOrDefault(HoleGroupType.Lifter)); y -= 0.23;

        e.Add(Line("CENTERLINE", x + 0.02, y + 0.05, x + 0.18, y + 0.05));
        e.Add(Text("LABELS", x + 0.28, y, 0.075, "CL - tunnel centre line"));
        y -= 0.18;
        e.Add(Line("CONSTRUCTION", x + 0.02, y + 0.05, x + 0.18, y + 0.05));
        e.Add(Text("LABELS", x + 0.28, y, 0.075, "Reference / construction geometry"));
        y -= 0.26;
        e.Add(Line("ZONE_LINES", x + 0.02, y + 0.05, x + 0.18, y + 0.05));
        e.Add(Text("LABELS", x + 0.28, y, 0.075, "Zone / row connection lines"));
        y -= 0.22;

        e.Add(Text("NOTES", x, y, 0.085, $"STATUS: {status}"));
        y -= 0.18;
        e.Add(Text("NOTES", x, y, 0.075, "Delay labels: numbers = MS, Roman = LP"));
        y -= 0.16;
        e.Add(Text("NOTES", x, y, 0.075, $"Cut: {BlastDesignMethodCatalog.DisplayCut(design.CutMethodUsed)} | holes {design.TotalHoles}"));
        y -= 0.16;
        e.Add(Text("NOTES", x, y, 0.075, $"Charge: {F(design.TotalExplosiveKg,1)} kg | SC {F(design.SpecificCharge,2)} kg/m3"));
        y -= 0.16;
        e.Add(Text("NOTES", x, y, 0.075, $"Max/delay: {F(design.MaxChargePerDelayActual,2)} kg | PPV {F(design.PpvEstimate,2)} mm/s"));
        y -= 0.16;
        e.Add(Text("NOTES", x, y, 0.075, $"Warnings: {design.Warnings.Count} ({design.Warnings.Count(w => w.Severity == WarningSeverity.Error)} error, {design.Warnings.Count(w => w.Severity == WarningSeverity.Warning)} warning)"));
    }

    private static void AddLegendRow(List<string> e, double x, double y, HoleGroupType group, string prefix, string label, int count)
    {
        double sx = x + 0.08;
        double sy = y + 0.04;
        if (group == HoleGroupType.Lifter)
        {
            AddSquare(e, "LIFTER", sx, sy, 0.08);
        }
        else
        {
            double radius = group == HoleGroupType.Empty ? 0.055 : group == HoleGroupType.Contour ? 0.032 : 0.042;
            e.Add(Circle(group.ToString().ToUpperInvariant(), sx, sy, radius));
        }
        e.Add(Text("LABELS", x + 0.22, y, 0.075, $"{prefix} - {label}: {count}"));
    }

    private static void AddSquare(List<string> e, string layer, double x, double y, double size)
    {
        double h = size / 2.0;
        e.Add(Line(layer, x - h, y - h, x + h, y - h));
        e.Add(Line(layer, x + h, y - h, x + h, y + h));
        e.Add(Line(layer, x + h, y + h, x - h, y + h));
        e.Add(Line(layer, x - h, y + h, x - h, y - h));
    }

    private static string DrawingReviewStatus(BlastDesign design)
    {
        if (design.Warnings.Any(w => w.Severity == WarningSeverity.Error)) return "NOT READY - RESOLVE ERRORS";
        if (design.Warnings.Any(w => w.Severity == WarningSeverity.Warning)) return "REVIEW REQUIRED";
        return "COMPUTED - ENGINEER APPROVAL REQUIRED";
    }

    private static void AddConstructionEntities(List<string> e, IEnumerable<ConstructionEntity> constructionEntities)
    {
        foreach (ConstructionEntity entity in constructionEntities)
        {
            if (entity.Points.Count < 2) continue;
            ConstructionPoint p0 = entity.Points[0];
            ConstructionPoint p1 = entity.Points[1];
            if (entity.Type == ConstructionEntityType.Line)
            {
                e.Add(Line("CONSTRUCTION", p0.X, p0.Y, p1.X, p1.Y));
                continue;
            }

            if (entity.Type == ConstructionEntityType.Circle)
            {
                double r = Math.Sqrt(Math.Pow(p1.X - p0.X, 2) + Math.Pow(p1.Y - p0.Y, 2));
                if (r > 0) e.Add(Circle("CONSTRUCTION", p0.X, p0.Y, r));
                continue;
            }

            if (entity.Type == ConstructionEntityType.Curve && entity.Points.Count >= 3)
            {
                ConstructionPoint p2 = entity.Points[2];
                double previousX = p0.X;
                double previousY = p0.Y;
                for (int i = 1; i <= 24; i++)
                {
                    double t = i / 24.0;
                    double x = Bezier(p0.X, p1.X, p1.X, p2.X, t);
                    double y = Bezier(p0.Y, p1.Y, p1.Y, p2.Y, t);
                    e.Add(Line("CONSTRUCTION", previousX, previousY, x, y));
                    previousX = x;
                    previousY = y;
                }
            }
        }
    }

    private static double Bezier(double a, double b, double c, double d, double t)
    {
        double u = 1.0 - t;
        return u * u * u * a + 3 * u * u * t * b + 3 * u * t * t * c + t * t * t * d;
    }

    private static void AddZoneConnectionLines(List<string> e, BlastDesign design)
    {
        foreach (List<BlastHole> stage in CutStageGroups(design.Pattern.Holes))
        {
            AddConnectedRun(e, stage, close: stage.Count >= 3);
        }

        foreach (List<BlastHole> row in RowGroups(design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Stoping), 0.25))
        {
            AddSplitRow(e, row);
        }

        foreach (List<BlastHole> row in RowGroups(design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Lifter), 0.25))
        {
            AddConnectedRun(e, row.OrderBy(h => h.X).ToList(), close: false);
        }

        foreach (List<BlastHole> run in PerimeterRuns(design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Contour)))
        {
            AddConnectedRun(e, run, close: false);
        }

        foreach (List<BlastHole> run in PerimeterRuns(design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Auxiliary)))
        {
            AddConnectedRun(e, run, close: false);
        }
    }

    // ---- collision-free drawing helpers ---------------------------------------------------------------

    /// <summary>Boxes already taken on a drawing (text, hole circles, dimension lines) for greedy label placement.</summary>
    private sealed class Occupancy
    {
        private readonly List<DxfBox> _boxes = [];
        public void Add(DxfBox b) => _boxes.Add(b);
        public double MinY => _boxes.Count == 0 ? 0 : _boxes.Min(b => b.MinY);

        /// <summary>Summed overlap area of <paramref name="b"/> (grown by <paramref name="pad"/>) with every taken box.</summary>
        public double Overlap(DxfBox b, double pad = 0.015)
        {
            double sum = 0;
            foreach (DxfBox o in _boxes)
            {
                double w = Math.Min(b.MaxX + pad, o.MaxX) - Math.Max(b.MinX - pad, o.MinX);
                double h = Math.Min(b.MaxY + pad, o.MaxY) - Math.Max(b.MinY - pad, o.MinY);
                if (w > 0 && h > 0) sum += w * h;
            }
            return sum;
        }
    }

    private readonly record struct LabelHole(BlastHole Hole, double X, double Y, double R);

    /// <summary>Placement width: 0.85 x h per character, deliberately wider than the 0.7 x h that <see cref="Measure"/>
    /// and the layout test assume, so that wide fonts (and viewers that do not use a CAD font) still stay clear.</summary>
    private static double PlaceWidth(double size, string text) => 0.85 * size * text.Length;

    /// <summary>Text box from -0.25 h to h vertically, PlaceWidth horizontally.</summary>
    private static DxfBox TextBox(double x, double y, double size, string text) =>
        new(x, y - 0.25 * size, x + PlaceWidth(size, text), y + size);

    private static DxfBox LineBox(double x1, double y1, double x2, double y2, double pad = 0.01) =>
        new(Math.Min(x1, x2) - pad, Math.Min(y1, y2) - pad, Math.Max(x1, x2) + pad, Math.Max(y1, y2) + pad);

    private static void AddText(List<string> e, Occupancy occ, string layer, double x, double y, double size, string text)
    {
        e.Add(Text(layer, x, y, size, text));
        occ.Add(TextBox(x, y, size, text));
    }

    /// <summary>A leader line whose length is registered as a chain of small boxes so that labels keep clear of it.</summary>
    private static void AddLeader(List<string> e, Occupancy occ, string layer, double x1, double y1, double x2, double y2)
    {
        e.Add(Line(layer, x1, y1, x2, y2));
        double len = Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
        int n = Math.Max(1, (int)Math.Ceiling(len / 0.06));
        for (int i = 0; i <= n; i++)
        {
            double x = x1 + (x2 - x1) * i / n, y = y1 + (y2 - y1) * i / n;
            occ.Add(new DxfBox(x - 0.01, y - 0.01, x + 0.01, y + 0.01));
        }
    }

    private static void AddCircleBox(List<string> e, Occupancy occ, string layer, double x, double y, double r)
    {
        e.Add(Circle(layer, x, y, r));
        occ.Add(new DxfBox(x - r, y - r, x + r, y + r));
    }

    /// <summary>Greedy label placer: for each hole (densest first) tries the id line with the delay label under it at
    /// eight positions around the hole, moving outward in steps, and keeps the first one that is clear of every taken
    /// box. If nothing is clear the least-overlapping candidate wins. Deterministic.</summary>
    private static void PlaceHoleLabels(List<string> e, Occupancy occ, IReadOnlyList<LabelHole> holes, double idSize, double delaySize)
    {
        double delayDy = 0.25 * idSize + delaySize + 0.012;
        double densityRadius = 7 * idSize;
        double[] extra = [0, 0.06, 0.12, 0.2, 0.3, 0.42];
        List<(LabelHole H, int Index, int Density)> order = holes
            .Select((h, i) => (H: h, Index: i, Density: holes.Count(o => !ReferenceEquals(o.Hole, h.Hole) && Math.Sqrt(Math.Pow(o.X - h.X, 2) + Math.Pow(o.Y - h.Y, 2)) < densityRadius)))
            .OrderByDescending(t => t.Density).ThenBy(t => t.Index).ToList();
        foreach ((LabelHole lh, _, _) in order)
        {
            BlastHole h = lh.Hole;
            string chargeId = string.IsNullOrWhiteSpace(h.ChargeCombinationId) ? "" : $" {h.ChargeCombinationId}";
            string id = $"{h.HoleId}{chargeId}";
            string? delay = h.IsEmpty ? null : DelayReviewCsvExporter.FormatDetonatorLabel(h);
            double w = Math.Max(PlaceWidth(idSize, id), delay is null ? 0 : PlaceWidth(delaySize, delay));
            double top = idSize;
            double bottom = delay is null ? -0.25 * idSize : -(delayDy + 0.25 * delaySize);
            double bestX = 0, bestY = 0, bestOv = double.MaxValue;
            bool found = false;
            foreach (double d in extra)
            {
                double rr = lh.R + 0.02 + d;
                for (int dir = 0; dir < 8 && !found; dir++)
                {
                    (double x, double y) = dir switch
                    {
                        0 => (lh.X + rr, lh.Y + 0.01 - bottom),
                        1 => (lh.X - rr - w, lh.Y + 0.01 - bottom),
                        2 => (lh.X + rr, lh.Y - 0.01 - top),
                        3 => (lh.X - rr - w, lh.Y - 0.01 - top),
                        4 => (lh.X + rr + 0.02, lh.Y - (top + bottom) / 2),
                        5 => (lh.X - rr - 0.02 - w, lh.Y - (top + bottom) / 2),
                        6 => (lh.X - w / 2, lh.Y + rr - bottom),
                        _ => (lh.X - w / 2, lh.Y - rr - top)
                    };
                    double ov = occ.Overlap(TextBox(x, y, idSize, id)) + (delay is null ? 0 : occ.Overlap(TextBox(x, y - delayDy, delaySize, delay)));
                    if (ov < bestOv) { bestOv = ov; bestX = x; bestY = y; }
                    if (ov <= 0) found = true;
                }
                if (found) break;
            }
            AddText(e, occ, "LABELS", bestX, bestY, idSize, id);
            if (delay is not null) AddText(e, occ, "DELAY_LABELS", bestX, bestY - delayDy, delaySize, delay);
        }
    }

    /// <summary>Puts a text next to an anchor point at the first clear spot of a widening ring of candidates.</summary>
    private static (double X, double Y) PlaceNearPoint(List<string> e, Occupancy occ, string layer, double ax, double ay, double size, string text)
    {
        double w = PlaceWidth(size, text);
        double bestX = ax, bestY = ay, bestOv = double.MaxValue;
        foreach (double d in new[] { 0.05, 0.12, 0.2, 0.3, 0.45, 0.65, 0.9 })
        {
            foreach ((double x, double y) in new[]
            {
                (ax + d, ay + d), (ax - d - w, ay + d), (ax + d, ay - d - size), (ax - d - w, ay - d - size),
                (ax - w / 2, ay + d), (ax - w / 2, ay - d - size)
            })
            {
                double ov = occ.Overlap(TextBox(x, y, size, text));
                if (ov < bestOv) { bestOv = ov; bestX = x; bestY = y; }
                if (ov <= 0) goto done;
            }
        }
        done:
        AddText(e, occ, layer, bestX, bestY, size, text);
        return (bestX, bestY);
    }

    /// <summary>Puts a text at (cx centred, y0) and walks it up or down in steps until it is clear.</summary>
    private static void PlaceStepped(List<string> e, Occupancy occ, string layer, double cx, double y0, double step, double size, string text)
    {
        double w = PlaceWidth(size, text);
        double bestY = y0, bestOv = double.MaxValue;
        for (int i = 0; i < 40; i++)
        {
            double y = y0 + i * step;
            double ov = occ.Overlap(TextBox(cx - w / 2, y, size, text));
            if (ov < bestOv) { bestOv = ov; bestY = y; }
            if (ov <= 0) break;
        }
        AddText(e, occ, layer, cx - w / 2, bestY, size, text);
    }

    private static void AddDashedLine(List<string> e, string layer, double x1, double y1, double x2, double y2, double dash = 0.08, double gap = 0.05)
    {
        double len = Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
        if (len < 1e-9) return;
        double ux = (x2 - x1) / len, uy = (y2 - y1) / len;
        for (double t = 0; t < len; t += dash + gap)
        {
            double t2 = Math.Min(len, t + dash);
            e.Add(Line(layer, x1 + ux * t, y1 + uy * t, x1 + ux * t2, y1 + uy * t2));
        }
    }

    private static void AddDashedRect(List<string> e, string layer, DxfBox b)
    {
        AddDashedLine(e, layer, b.MinX, b.MinY, b.MaxX, b.MinY);
        AddDashedLine(e, layer, b.MaxX, b.MinY, b.MaxX, b.MaxY);
        AddDashedLine(e, layer, b.MaxX, b.MaxY, b.MinX, b.MaxY);
        AddDashedLine(e, layer, b.MinX, b.MaxY, b.MinX, b.MinY);
    }

    private static double HoleRadius(BlastHole h) => h.Group == HoleGroupType.Empty ? h.Diameter / 2000.0 : h.Diameter / 2600.0;

    /// <summary>The face view: outline, holes, labels, callouts, dimensions, scale bar and notes, laid out so that no
    /// text overlaps another text or a hole. Cut and relief holes carry no labels here (see DETAIL A).</summary>
    private static List<string> BuildFace(BlastDesign design, ExportGeometry g, List<ConstructionEntity> construction)
    {
        List<string> e = [];
        Occupancy occ = new();
        double minX = g.Outline.Count > 0 ? g.Outline.Min(p => p.X) : -g.Width / 2.0;
        double maxX = g.Outline.Count > 0 ? g.Outline.Max(p => p.X) : g.Width / 2.0;
        double halfW = g.Width / 2.0;
        List<BlastHole> holes = design.Pattern.Holes.ToList();

        AddOutline(e, g);
        for (int i = 0; i + 1 < g.Outline.Count; i++) occ.Add(LineBox(g.Outline[i].X, g.Outline[i].Y, g.Outline[i + 1].X, g.Outline[i + 1].Y, 0.005));
        e.Add(Line("CENTERLINE", 0, g.FloorY - 0.2, 0, g.CrownY + 0.2));
        foreach (BlastHole h in holes) AddCircleBox(e, occ, h.Group.ToString().ToUpperInvariant(), h.X, h.Y, HoleRadius(h));
        AddConstructionEntities(e, construction);
        AddZoneConnectionLines(e, design);

        AddSectionCutPlaneMarkers(e, g, occ);
        double hDimX = halfW + 0.46;
        double chainX = minX - 0.3;
        AddPrimaryDimensions(e, g, design, occ, hDimX, chainX);

        // Floating dimension lines (their texts are placed after the hole labels).
        (BlastHole A, BlastHole B)? roof = RoofPair(design);
        if (roof is { } rp)
        {
            e.Add(Line("DIMENSIONS", rp.A.X, rp.A.Y, rp.B.X, rp.B.Y));
        }
        (BlastHole A, BlastHole B)? lifter = LifterPair(design);
        if (lifter is { } lp)
        {
            e.Add(Line("DIMENSIONS", lp.A.X, lp.A.Y - 0.10, lp.B.X, lp.B.Y - 0.10));
            occ.Add(LineBox(lp.A.X, lp.A.Y - 0.10, lp.B.X, lp.B.Y - 0.10));
        }

        // DETAIL A: dashed box around the cut region, tag outside it.
        List<BlastHole> cutHoles = holes.Where(h => h.Group is HoleGroupType.Cut or HoleGroupType.Empty).ToList();
        DxfBox? cutBox = null;
        if (cutHoles.Count > 0)
        {
            DxfBox cb = CutRegion(cutHoles);
            cutBox = cb;
            AddDashedRect(e, "DETAIL", cb);
            occ.Add(LineBox(cb.MinX, cb.MinY, cb.MaxX, cb.MinY));
            occ.Add(LineBox(cb.MinX, cb.MaxY, cb.MaxX, cb.MaxY));
            occ.Add(LineBox(cb.MinX, cb.MinY, cb.MinX, cb.MaxY));
            occ.Add(LineBox(cb.MaxX, cb.MinY, cb.MaxX, cb.MaxY));
            const string tag = "DETAIL A";
            const double ts = 0.09;
            double tw = PlaceWidth(ts, tag);
            double bestX = cb.MinX, bestY = cb.MaxY + 0.04, bestOv = double.MaxValue;
            foreach (double d in new[] { 0.04, 0.12, 0.22, 0.34 })
            {
                foreach ((double x, double y) in new[]
                {
                    (cb.MinX, cb.MaxY + d), (cb.MaxX - tw, cb.MaxY + d), (cb.MinX, cb.MinY - d - ts), (cb.MaxX - tw, cb.MinY - d - ts),
                    (cb.MaxX + d, cb.MaxY - ts), (cb.MinX - d - tw, cb.MaxY - ts)
                })
                {
                    double ov = occ.Overlap(TextBox(x, y, ts, tag));
                    if (ov < bestOv) { bestOv = ov; bestX = x; bestY = y; }
                    if (ov <= 0) goto tagDone;
                }
            }
            tagDone:
            AddText(e, occ, "DETAIL", bestX, bestY, ts, tag);
        }

        AddSideCallouts(e, occ, design, cutBox, chainX - 0.35, hDimX + 0.95);

        // Hole labels (everything except the cut region).
        List<LabelHole> labelled = holes.Where(h => h.Group is not (HoleGroupType.Cut or HoleGroupType.Empty))
            .Select(h => new LabelHole(h, h.X, h.Y, HoleRadius(h))).ToList();
        PlaceHoleLabels(e, occ, labelled, 0.085, 0.08);

        if (roof is { } r)
        {
            PlaceStepped(e, occ, "DIMENSIONS", (r.A.X + r.B.X) / 2.0, Math.Max(r.A.Y, r.B.Y) + 0.10, 0.05, 0.08, $"S = {HoleDistance(r.A, r.B) * 1000:F0} TYP");
        }
        if (lifter is { } l)
        {
            string lifterText = $"LIFTER S = {HoleDistance(l.A, l.B) * 1000:F0} TYP";
            double lifterCx = (l.A.X + l.B.X) / 2.0;
            // Keep the text off the centreline and the V-V handle when the dimensioned pair straddles the axis.
            if (Math.Min(l.A.X, l.B.X) < 0 && Math.Max(l.A.X, l.B.X) > 0) lifterCx = 0.12 + PlaceWidth(0.08, lifterText) / 2.0;
            PlaceStepped(e, occ, "DIMENSIONS", lifterCx, Math.Min(l.A.Y, l.B.Y) - 0.20, -0.05, 0.08, lifterText);
        }



        AddLifterCallout(e, occ, design);

        // Below the face: scale bar, then the drilled-length note.
        double barY = occ.MinY - 0.45;
        AddScaleBar(e, minX, barY);
        int drilledMm = (int)Math.Round(design.Pattern.Holes.Where(h => !h.IsEmpty).DefaultIfEmpty().Max(h => h?.Length ?? 0) * 1000);
        e.Add(Text("DIMENSIONS", minX, barY - 0.42, 0.08,
            $"DRILLED LENGTH = {drilledMm}; ADVANCE = {design.Input.Advance * 1000:F0}; LOOKOUT = {design.Input.LookoutAngle:0.#} DEG"));
        return e;
    }

    private static DxfBox CutRegion(IReadOnlyList<BlastHole> cutHoles)
    {
        const double margin = 0.15;
        return new DxfBox(
            cutHoles.Min(h => h.X - HoleRadius(h)) - margin, cutHoles.Min(h => h.Y - HoleRadius(h)) - margin,
            cutHoles.Max(h => h.X + HoleRadius(h)) + margin, cutHoles.Max(h => h.Y + HoleRadius(h)) + margin);
    }

    private static (BlastHole A, BlastHole B)? RoofPair(BlastDesign design)
    {
        List<BlastHole> crownContour = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Contour)
            .OrderByDescending(h => h.Y).Take(5).OrderBy(h => h.X).ToList();
        if (crownContour.Count < 2) return null;
        return crownContour.Zip(crownContour.Skip(1), (a, b) => (A: a, B: b))
            .OrderBy(pair => Math.Abs((pair.A.X + pair.B.X) / 2.0)).First();
    }

    private static (BlastHole A, BlastHole B)? LifterPair(BlastDesign design)
    {
        List<BlastHole> lifters = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Lifter).OrderBy(h => h.X).ToList();
        if (lifters.Count < 2) return null;
        int middle = Math.Max(0, lifters.Count / 2 - 1);
        return (lifters[middle], lifters[Math.Min(lifters.Count - 1, middle + 1)]);
    }

    /// <summary>Left-most x of the profile outline at height y.</summary>
    private static double OutlineLeftX(ExportGeometry g, double y)
    {
        double best = double.MaxValue;
        for (int i = 0; i + 1 < g.Outline.Count; i++)
        {
            ProfilePoint a = g.Outline[i], b = g.Outline[i + 1];
            if (Math.Abs(b.Y - a.Y) < 1e-9 || y < Math.Min(a.Y, b.Y) || y > Math.Max(a.Y, b.Y)) continue;
            best = Math.Min(best, a.X + (y - a.Y) / (b.Y - a.Y) * (b.X - a.X));
        }
        return best == double.MaxValue ? 0.0 : best;
    }

    /// <summary>W and H dimensions, the axis marker above the W dimension, and the row-spacing chain on the left of the profile.</summary>
    private static void AddPrimaryDimensions(List<string> e, ExportGeometry g, BlastDesign design, Occupancy occ, double hDimX, double chainX)
    {
        double halfW = g.Width / 2.0;
        const double gap = 0.06;
        const double ext = 0.05;
        const double tick = 0.04;
        const double dimOffset = 0.46;

        double wDimY = g.CrownY + dimOffset;
        e.Add(Line("DIMENSIONS", -halfW, wDimY, halfW, wDimY));
        e.Add(Line("DIMENSIONS", -halfW, g.CrownY + gap, -halfW, wDimY + ext));
        e.Add(Line("DIMENSIONS", halfW, g.CrownY + gap, halfW, wDimY + ext));
        e.Add(Line("DIMENSIONS", -halfW, wDimY - tick, -halfW, wDimY + tick));
        e.Add(Line("DIMENSIONS", halfW, wDimY - tick, halfW, wDimY + tick));
        occ.Add(LineBox(-halfW, wDimY, halfW, wDimY));
        string widthText = $"W = {(int)Math.Round(g.Width * 1000)} mm";
        AddText(e, occ, "DIMENSIONS", -PlaceWidth(0.09, widthText) / 2.0, wDimY + 0.04, 0.09, widthText);

        // Axis marker above the W dimension.
        double axisY = wDimY + 0.40;
        e.Add(Line("CENTERLINE", -0.35, axisY, 0.35, axisY));
        e.Add(Line("CENTERLINE", 0.35, axisY, 0.25, axisY + 0.07));
        e.Add(Line("CENTERLINE", 0.35, axisY, 0.25, axisY - 0.07));
        const string axisText = "Tunnel axis / advance direction";
        AddText(e, occ, "CENTERLINE", -PlaceWidth(0.075, axisText) / 2.0, axisY + 0.12, 0.075, axisText);

        // Height dimension to the right of the tunnel.
        e.Add(Line("DIMENSIONS", hDimX, g.FloorY, hDimX, g.CrownY));
        e.Add(Line("DIMENSIONS", halfW + gap, g.FloorY, hDimX + ext, g.FloorY));
        e.Add(Line("DIMENSIONS", halfW + gap, g.CrownY, hDimX + ext, g.CrownY));
        e.Add(Line("DIMENSIONS", hDimX - tick, g.FloorY, hDimX + tick, g.FloorY));
        e.Add(Line("DIMENSIONS", hDimX - tick, g.CrownY, hDimX + tick, g.CrownY));
        occ.Add(LineBox(hDimX, g.FloorY, hDimX, g.CrownY));
        AddText(e, occ, "DIMENSIONS", hDimX + 0.06, (g.FloorY + g.CrownY) / 2.0, 0.09, $"H = {(int)Math.Round(g.Height * 1000)} mm");

        // Row-spacing chain through the crown levels, drawn on the left of the profile with extension lines.
        List<double> levels = design.Pattern.Holes
            .Where(h => h.Group == HoleGroupType.Contour || h.ProductionRingIndex >= 0)
            .GroupBy(h => h.Group == HoleGroupType.Contour ? -1 : h.ProductionRingIndex)
            .Select(group => group.Max(h => h.Y))
            .OrderByDescending(value => value)
            .ToList();
        BlastHole? topCut = design.Pattern.Holes.Where(h => h.Group is HoleGroupType.Cut or HoleGroupType.Empty)
            .OrderByDescending(h => h.Y).FirstOrDefault();
        if (topCut is not null) levels.Add(topCut.Y);
        levels = levels.DistinctBy(value => Math.Round(value, 2)).OrderByDescending(value => value).ToList();
        if (levels.Count < 2) return;
        e.Add(Line("DIMENSIONS", chainX, levels[0], chainX, levels[^1]));
        occ.Add(LineBox(chainX, levels[0], chainX, levels[^1], 0.02));
        const string caption = "ROW SPACING";
        AddText(e, occ, "DIMENSIONS", chainX - PlaceWidth(0.06, caption) + 0.1, levels[0] + 0.10, 0.06, caption);
        foreach (double level in levels)
        {
            e.Add(Line("DIMENSIONS", chainX - tick, level, chainX + tick, level));
            double wallX = OutlineLeftX(g, level);
            if (wallX > chainX + 0.1) AddDashedLine(e, "DIMENSIONS", chainX + tick, level, wallX, level, 0.04, 0.05);
        }
        for (int index = 1; index < levels.Count; index++)
        {
            double upper = levels[index - 1], lower = levels[index];
            string t = $"{Math.Abs(upper - lower) * 1000:F0}";
            AddText(e, occ, "DIMENSIONS", chainX - 0.06 - PlaceWidth(0.07, t), (upper + lower) / 2.0 - 0.03, 0.07, t);
        }
    }

    /// <summary>Zone callouts: text outside the profile (left, right or below) with a leader to a point in the zone,
    /// staggered so that the texts never touch each other or any other text. Mirrors BlastCanvasControl.DrawZoneCallouts.</summary>
    private static void AddSideCallouts(List<string> e, Occupancy occ, BlastDesign design, DxfBox? cutBox, double leftEdge, double rightX)
    {
        const double size = 0.09;
        string cutLabel = design.CutMethodUsed == CutMethod.Wedge ? "V-CUT / WEDGE" : "BURN CUT";
        List<BlastHole> all = design.Pattern.Holes.ToList();
        BlastHole? Pick(HoleGroupType group, Func<BlastHole, double> key) => all.Where(h => h.Group == group).OrderByDescending(key).FirstOrDefault();

        // (label, side: -1 left / +1 right, target x, target y, preferred text y)
        List<(string Label, int Side, double TX, double TY)> items = [];
        if (cutBox is { } cb)
        {
            items.Add((cutLabel, -1, cb.MinX, cb.MinY + 0.25 * (cb.MaxY - cb.MinY)));
        }
        if (Pick(HoleGroupType.Empty, h => -h.X) is { } empty) items.Add(("EMPTY / RELIEF HOLES", -1, empty.X - HoleRadius(empty), empty.Y));
        if (Pick(HoleGroupType.Auxiliary, h => -h.X + 0.001 * h.Y) is { } aux) items.Add(("LINE CONTOUR (2ND ROW)", -1, aux.X - HoleRadius(aux), aux.Y));
        if (Pick(HoleGroupType.Contour, h => h.X + h.Y) is { } contour) items.Add(("BLASTING CONTOUR", 1, contour.X + HoleRadius(contour), contour.Y));
        if (Pick(HoleGroupType.Stoping, h => h.X) is { } stoping) items.Add(("STOPING HOLES", 1, stoping.X + HoleRadius(stoping), stoping.Y));

        foreach ((string label, int side, double tx, double ty) in items.OrderBy(i => i.TY))
        {
            double w = PlaceWidth(size, label);
            double x = side < 0 ? leftEdge - w : rightX;
            double bestY = ty - size / 2, bestOv = double.MaxValue;
            for (int i = 0; i < 60; i++)
            {
                double y = ty - size / 2 + (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * 0.13;
                double ov = occ.Overlap(TextBox(x, y, size, label));
                if (ov < bestOv) { bestOv = ov; bestY = y; }
                if (ov <= 0) break;
            }
            AddText(e, occ, "ZONE_LINES", x, bestY, size, label);
            AddLeader(e, occ, "ZONE_LINES", side < 0 ? x + w + 0.04 : x - 0.04, bestY + size / 2, tx, ty);
        }
    }

    /// <summary>Lifter callout below the face, with a vertical leader from a lifter hole whose way down is clear.</summary>
    private static void AddLifterCallout(List<string> e, Occupancy occ, BlastDesign design)
    {
        const double size = 0.09;
        List<BlastHole> all = design.Pattern.Holes.ToList();

        List<BlastHole> lifters = all.Where(h => h.Group == HoleGroupType.Lifter).OrderBy(h => Math.Abs(h.X)).ThenBy(h => h.X).ToList();
        if (lifters.Count == 0) return;
        double textY = occ.MinY - 0.20;
        const string lifterLabel = "LIFTER HOLES";
        BlastHole anchor = lifters[0];
        foreach (BlastHole h in lifters)
        {
            double r = HoleRadius(h);
            DxfBox ray = new(h.X - 0.015, textY, h.X + 0.015, h.Y - r);
            bool clear = true;
            // The ray only has to avoid text; hole circles of its own hole are above it.
            if (occ.Overlap(ray, 0.0) > 0) clear = false;
            if (clear) { anchor = h; break; }
        }
        double lw = PlaceWidth(size, lifterLabel);
        double lx = anchor.X - lw / 2;
        AddText(e, occ, "ZONE_LINES", lx, textY - size, size, lifterLabel);
        e.Add(Line("ZONE_LINES", anchor.X, anchor.Y - HoleRadius(anchor), anchor.X, textY + 0.02));
    }


    /// <summary>DETAIL A: the cut and relief holes redrawn enlarged, each with its id and delay label, the firing
    /// sequence arrows, and the cut dimensions. Empty if the design has no cut holes.</summary>
    private static List<string> BuildCutDetail(BlastDesign design)
    {
        List<string> d = [];
        Occupancy occ = new();
        List<BlastHole> cut = design.Pattern.Holes.Where(h => h.Group is HoleGroupType.Cut or HoleGroupType.Empty).ToList();
        if (cut.Count == 0) return d;
        DxfBox region = CutRegion(cut);
        double cx = (region.MinX + region.MaxX) / 2.0, cy = (region.MinY + region.MaxY) / 2.0;
        double raw = Math.Min(2.75 / Math.Max(region.Width, 0.2), 5.5 / Math.Max(region.Height, 0.2));
        double scale = new[] { 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10, 12, 15, 20 }.OrderBy(n => Math.Abs(n - raw)).First();
        double MX(double x) => (x - cx) * scale;
        double MY(double y) => (y - cy) * scale;
        string scaleText = scale.ToString("0.##", CultureInfo.InvariantCulture);

        foreach (BlastHole h in cut) AddCircleBox(d, occ, h.Group.ToString().ToUpperInvariant(), MX(h.X), MY(h.Y), HoleRadius(h) * scale);
        foreach (List<BlastHole> stage in CutStageGroups(design.Pattern.Holes))
        {
            for (int i = 0; i + 1 < stage.Count + (stage.Count >= 3 ? 1 : 0); i++)
            {
                BlastHole a = stage[i], b = stage[(i + 1) % stage.Count];
                d.Add(Line("ZONE_LINES", MX(a.X), MY(a.Y), MX(b.X), MY(b.Y)));
            }
        }

        // Relief / cut dimensions first so that the hole labels keep clear of their texts.
        BlastHole? relief = cut.FirstOrDefault(h => h.IsEmpty);
        BlastHole? nearestCut = relief is null ? null : cut.Where(h => h.Group == HoleGroupType.Cut).OrderBy(h => HoleDistance(h, relief)).FirstOrDefault();
        string? dimText = null;
        double dimX = 0, dimY = 0;
        if (relief is not null && nearestCut is not null)
        {
            d.Add(Line("DIMENSIONS", MX(relief.X), MY(relief.Y), MX(nearestCut.X), MY(nearestCut.Y)));
            dimText = $"B1 = {HoleDistance(relief, nearestCut) * 1000:F0}";
            dimX = MX((relief.X + nearestCut.X) / 2.0);
            dimY = MY((relief.Y + nearestCut.Y) / 2.0);
        }
        else
        {
            List<BlastHole> vCut = cut.Where(h => h.Group == HoleGroupType.Cut).OrderBy(h => h.X).ToList();
            if (vCut.Count >= 2)
            {
                BlastHole left = vCut.First(), right = vCut.Last();
                d.Add(Line("DIMENSIONS", MX(left.X), MY(left.Y), MX(right.X), MY(right.Y)));
                dimText = $"V COLLAR = {Math.Abs(right.X - left.X) * 1000:F0}";
                dimX = MX((left.X + right.X) / 2.0);
                dimY = MY((left.Y + right.Y) / 2.0);
            }
        }

        PlaceHoleLabels(d, occ, cut.Select(h => new LabelHole(h, MX(h.X), MY(h.Y), HoleRadius(h) * scale)).ToList(), 0.09, 0.085);
        if (dimText is not null) PlaceNearPoint(d, occ, "DIMENSIONS", dimX, dimY, 0.07, dimText);

        // Firing sequence: one representative hole per delay group (nearest the group centre), joined by arrows.
        List<(string Label, BlastHole Rep)> sequence = cut.Where(h => !h.IsEmpty && h.ChargeKg > 0)
            .GroupBy(h => h.DelayTimeMs > 0 ? Math.Round(h.DelayTimeMs, 3) : h.DelayNumber)
            .OrderBy(grp => grp.Key)
            .Select(grp =>
            {
                double gx = grp.Average(h => h.X), gy = grp.Average(h => h.Y);
                return (DelayGroupLabel(grp), grp.OrderBy(h => Math.Pow(h.X - gx, 2) + Math.Pow(h.Y - gy, 2)).ThenBy(h => h.HoleId, StringComparer.Ordinal).First());
            }).ToList();
        for (int i = 1; i < sequence.Count; i++)
        {
            BlastHole a = sequence[i - 1].Rep, b = sequence[i].Rep;
            double ax = MX(a.X), ay = MY(a.Y), bx = MX(b.X), by = MY(b.Y);
            double len = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
            double ra = HoleRadius(a) * scale + 0.03, rb = HoleRadius(b) * scale + 0.03;
            if (len < ra + rb + 0.12) continue;
            double ux = (bx - ax) / len, uy = (by - ay) / len;
            double sx = ax + ux * ra, sy = ay + uy * ra, ex = bx - ux * rb, ey = by - uy * rb;
            d.Add(Line("DELAYS", sx, sy, ex, ey));
            AddArrowHead(d, sx, sy, ex, ey);
            PlaceNearPoint(d, occ, "DELAYS", (sx + ex) / 2.0, (sy + ey) / 2.0, 0.07, $"{sequence[i - 1].Label}>{sequence[i].Label}");
        }

        DxfBox m = Measure(d)!.Value;
        DxfBox frame = new(m.MinX - 0.12, m.MinY - 0.12, m.MaxX + 0.12, m.MaxY + 0.12);
        d.Add(Line("DETAIL", frame.MinX, frame.MinY, frame.MaxX, frame.MinY));
        d.Add(Line("DETAIL", frame.MaxX, frame.MinY, frame.MaxX, frame.MaxY));
        d.Add(Line("DETAIL", frame.MaxX, frame.MaxY, frame.MinX, frame.MaxY));
        d.Add(Line("DETAIL", frame.MinX, frame.MaxY, frame.MinX, frame.MinY));
        d.Add(Text("DETAIL", frame.MinX, frame.MaxY + 0.10, 0.11, $"DETAIL A - CUT (ENLARGED x{scaleText})"));
        double capY = frame.MinY - 0.16;
        if (relief is not null)
        {
            d.Add(Text("NOTES", frame.MinX, capY, 0.075, $"EMPTY / RELIEF DIA {relief.Diameter:0} mm"));
            capY -= 0.14;
        }
        if (sequence.Count > 1) d.Add(Text("NOTES", frame.MinX, capY, 0.075, "FIRING SEQUENCE: arrows show delay order"));
        return d;
    }

    /// <summary>Boxed stamp (DRAFT / NOT READY - NOT FOR CONSTRUCTION) in the header, right of the title text.</summary>
    private static void AddStampBox(List<string> header, BlastDesign design, double x0)
    {
        string stamp = DesignApproval.Stamp(design);
        if (stamp.Length == 0) return;
        string text = stamp + " - NOT FOR CONSTRUCTION";
        const double size = 0.16;
        double w = PlaceWidth(size, text) + 0.3, h = 0.5, y0 = 0.02;
        header.Add(Line("STAMP", x0, y0, x0 + w, y0));
        header.Add(Line("STAMP", x0 + w, y0, x0 + w, y0 + h));
        header.Add(Line("STAMP", x0 + w, y0 + h, x0, y0 + h));
        header.Add(Line("STAMP", x0, y0 + h, x0, y0));
        header.Add(Text("STAMP", x0 + 0.15, y0 + 0.17, size, text));
    }

    /// <summary>Liang-Barsky clip of a segment to a rectangle; false if nothing remains.</summary>
    private static bool ClipLine(ref double x1, ref double y1, ref double x2, ref double y2, double minX, double minY, double maxX, double maxY)
    {
        double t0 = 0, t1 = 1, dx = x2 - x1, dy = y2 - y1;
        bool Clip(double p, double q)
        {
            if (Math.Abs(p) < 1e-12) return q >= 0;
            double r = q / p;
            if (p < 0) { if (r > t1) return false; if (r > t0) t0 = r; }
            else { if (r < t0) return false; if (r < t1) t1 = r; }
            return true;
        }
        if (!(Clip(-dx, x1 - minX) && Clip(dx, maxX - x1) && Clip(-dy, y1 - minY) && Clip(dy, maxY - y1))) return false;
        double nx1 = x1 + t0 * dx, ny1 = y1 + t0 * dy, nx2 = x1 + t1 * dx, ny2 = y1 + t1 * dy;
        x1 = nx1; y1 = ny1; x2 = nx2; y2 = ny2;
        return true;
    }

    private static void AddClippedLine(List<string> e, string layer, double x1, double y1, double x2, double y2, double minX, double minY, double maxX, double maxY)
    {
        if (ClipLine(ref x1, ref y1, ref x2, ref y2, minX, minY, maxX, maxY)) e.Add(Line(layer, x1, y1, x2, y2));
    }


    private static void AddSectionCutPlaneMarkers(List<string> e, ExportGeometry g, Occupancy occ)
    {
        double minX = g.Outline.Count > 0 ? g.Outline.Min(p => p.X) : -g.Width / 2.0;
        double maxX = g.Outline.Count > 0 ? g.Outline.Max(p => p.X) : g.Width / 2.0;
        double minY = g.Outline.Count > 0 ? g.Outline.Min(p => p.Y) : 0.0;
        double maxY = g.Outline.Count > 0 ? g.Outline.Max(p => p.Y) : g.Height;
        const double handle = 0.045;
        const double labelSize = 0.09;

        e.Add(Line("SECTION_CUT", minX, 0, maxX, 0));
        AddCircleBox(e, occ, "SECTION_CUT", minX, 0, handle);
        AddCircleBox(e, occ, "SECTION_CUT", maxX, 0, handle);
        AddText(e, occ, "SECTION_CUT", maxX + 0.12, 0.07, labelSize, "H-H");

        e.Add(Line("SECTION_CUT", 0, minY, 0, maxY));
        AddCircleBox(e, occ, "SECTION_CUT", 0, minY, handle);
        AddCircleBox(e, occ, "SECTION_CUT", 0, maxY, handle);
        AddText(e, occ, "SECTION_CUT", 0.10, maxY + 0.10, labelSize, "V-V");
    }

    private static IEnumerable<List<BlastHole>> CutStageGroups(IEnumerable<BlastHole> holes) =>
        holes.Where(h => h.Group == HoleGroupType.Cut)
            .GroupBy(CutStageKey)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => SortByAngle(g.ToList()));

    private static string CutStageKey(BlastHole hole)
    {
        string remarks = hole.Remarks;
        if (remarks.Contains("first square", StringComparison.OrdinalIgnoreCase)) return "01-first";
        if (remarks.Contains("second square", StringComparison.OrdinalIgnoreCase)) return "02-second";
        if (remarks.Contains("third square", StringComparison.OrdinalIgnoreCase)) return "03-third";
        if (remarks.Contains("fourth square", StringComparison.OrdinalIgnoreCase)) return "04-fourth";
        if (remarks.Contains("wedge", StringComparison.OrdinalIgnoreCase)) return "01-wedge-" + hole.DelayNumber.ToString(CultureInfo.InvariantCulture);
        return "99-cut-" + hole.DelayNumber.ToString(CultureInfo.InvariantCulture);
    }

    private static IEnumerable<List<BlastHole>> RowGroups(IEnumerable<BlastHole> holes, double tolerance)
    {
        double tol = Math.Max(0.05, tolerance);
        return holes
            .GroupBy(h => (int)Math.Round(h.Y / tol))
            .OrderBy(g => g.Average(h => h.Y))
            .Select(g => g.OrderBy(h => h.X).ToList())
            .Where(g => g.Count >= 2);
    }

    private static IEnumerable<List<BlastHole>> PerimeterRuns(IEnumerable<BlastHole> holes)
    {
        List<BlastHole> list = holes.ToList();
        if (list.Count < 2) yield break;

        foreach (IGrouping<string, BlastHole> group in list.GroupBy(PerimeterKey).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            List<BlastHole> sorted = SortByAngle(group.ToList());
            if (sorted.Count >= 2) yield return sorted;
        }
    }

    private static string PerimeterKey(BlastHole hole)
    {
        string remarks = hole.Remarks;
        if (remarks.Contains("second contour", StringComparison.OrdinalIgnoreCase)) return "second-contour";
        if (remarks.Contains("crown", StringComparison.OrdinalIgnoreCase)) return "contour-crown";
        if (remarks.Contains("wall", StringComparison.OrdinalIgnoreCase)) return "contour-wall";
        return hole.Group.ToString();
    }

    private static List<BlastHole> SortByAngle(List<BlastHole> holes)
    {
        if (holes.Count <= 2) return holes.OrderBy(h => h.X).ThenBy(h => h.Y).ToList();
        double cx = holes.Average(h => h.X);
        double cy = holes.Average(h => h.Y);
        return holes.OrderBy(h => Math.Atan2(h.Y - cy, h.X - cx)).ToList();
    }

    private static void AddSplitRow(List<string> e, IReadOnlyList<BlastHole> row)
    {
        if (row.Count < 2) return;
        double[] gaps = row.Zip(row.Skip(1), (a, b) => Math.Abs(b.X - a.X)).Where(g => g > 1e-6).OrderBy(g => g).ToArray();
        double median = gaps.Length == 0 ? 0.0 : gaps[gaps.Length / 2];
        double maxGap = Math.Max(1.6, median * 1.65);
        for (int i = 0; i < row.Count - 1; i++)
        {
            if (Math.Abs(row[i + 1].X - row[i].X) > maxGap) continue;
            e.Add(Line("ZONE_LINES", row[i].X, row[i].Y, row[i + 1].X, row[i + 1].Y));
        }
    }

    private static void AddConnectedRun(List<string> e, IReadOnlyList<BlastHole> holes, bool close)
    {
        if (holes.Count < 2) return;
        for (int i = 0; i < holes.Count - 1; i++)
        {
            e.Add(Line("ZONE_LINES", holes[i].X, holes[i].Y, holes[i + 1].X, holes[i + 1].Y));
        }
        if (close && holes.Count > 2)
        {
            e.Add(Line("ZONE_LINES", holes[^1].X, holes[^1].Y, holes[0].X, holes[0].Y));
        }
    }

    private static string DelayGroupLabel(IEnumerable<BlastHole> holes)
    {
        string[] labels = holes
            .Select(DelayReviewCsvExporter.FormatDetonatorLabel)
            .Where(label => !string.Equals(label, "Relief", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(label => label, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (labels.Length == 0) return "Relief";
        return labels.Length == 1 ? labels[0] : string.Join("/", labels);
    }

    private static void AddArrowHead(List<string> e, double x1, double y1, double x2, double y2)
    {
        double dx = x2 - x1;
        double dy = y2 - y1;
        double length = Math.Sqrt(dx * dx + dy * dy);
        if (length <= 1e-9) return;

        double ux = dx / length;
        double uy = dy / length;
        double size = 0.10;
        double bx = x2 - ux * size;
        double by = y2 - uy * size;
        double nx = -uy;
        double ny = ux;
        e.Add(Line("DELAYS", x2, y2, bx + nx * size * 0.45, by + ny * size * 0.45));
        e.Add(Line("DELAYS", x2, y2, bx - nx * size * 0.45, by - ny * size * 0.45));
    }

    private static void AddDelayTable(List<string> e, BlastDesign design, double x, double y)
    {
        e.Add(Text("DELAYS", x, y, 0.10, "FIRING DELAY REVIEW"));
        y -= 0.18;
        e.Add(Text("DELAYS", x, y, 0.065, "Delay | label | time/int ms | holes | kg | PPV | zones | action"));
        y -= 0.16;
        IReadOnlyList<DelayReviewRow> rows = DelayReviewCsvExporter.BuildRows(design);
        for (int i = 0; i < rows.Count && i < 10; i++)
        {
            DelayReviewRow row = rows[i];
            string delay = row.DelayNumber > 0 ? $"D{row.DelayNumber}" : "Relief";
            e.Add(Text("DELAYS", x, y, 0.062, $"{delay} | {row.DetonatorLabel} | {F(row.TimeMs,0)}/{F(row.IntervalMs,0)} | {row.HoleCount} | {F(row.ChargeKg,2)} | {F(row.PpvMmPerSecond,2)} | {row.Groups} | {row.Action}"));
            y -= 0.145;
            if (i < 4)
            {
                e.Add(Text("DELAYS", x + 0.08, y, 0.055, $"Holes: {row.HoleIds}"));
                y -= 0.12;
            }
        }
        if (rows.Count > 10)
        {
            e.Add(Text("DELAYS", x, y, 0.060, $"See HTML report for {rows.Count - 10} additional delay groups."));
        }
    }

    private static int DxfDelayZoneRank(HoleGroupType group) => group switch
    {
        HoleGroupType.Cut => 1,
        HoleGroupType.Auxiliary => 2,
        HoleGroupType.Stoping => 3,
        HoleGroupType.Contour => 4,
        HoleGroupType.Lifter => 5,
        _ => 9
    };

    private static string DxfHoleIdSample(IReadOnlyList<BlastHole> holes)
    {
        const int take = 8;
        string sample = string.Join(", ", holes.Take(take).Select(h => h.HoleId));
        return holes.Count <= take ? sample : sample + $" ... +{holes.Count - take}";
    }

    private static string DxfDelayReviewAction(bool chargeOk, bool ppvOk, bool sequenceOk, bool mixedZones)
    {
        if (!sequenceOk) return "Review order";
        if (!chargeOk && !ppvOk) return "Split delay/reduce charge";
        if (!chargeOk) return "Split delay";
        if (!ppvOk) return "Reduce charge";
        if (mixedZones) return "Mixed zones - review";
        return "OK";
    }

    private static void AddCutStageTable(List<string> e, BlastDesign design, double x, double y)
    {
        IReadOnlyList<CutStageSummary> stages = DesignEngine.SummarizeCutStages(design);
        e.Add(Text("SUMMARY", x, y, 0.10, "CUT DESIGN STAGES"));
        y -= 0.2;
        if (stages.Count == 0)
        {
            e.Add(Text("SUMMARY", x, y, 0.075, "No staged cut information available."));
            return;
        }

        foreach (CutStageSummary stage in stages.OrderBy(s => s.StageOrder).Take(8))
        {
            string delay = stage.DelayNumber > 0 ? $"D{stage.DelayNumber}" : "Relief";
            string side = stage.SideLengthM > 0 ? $"side {F(stage.SideLengthM,2)} m" : "relief core";
            string burden = stage.BurdenM > 0 ? $"B {F(stage.BurdenM,2)} m" : "B -";
            e.Add(Text("SUMMARY", x, y, 0.075, $"{stage.StageName}: {delay} | {stage.HoleCount} holes | {side} | {burden} | {F(stage.TotalChargeKg,2)} kg"));
            y -= 0.16;
        }

        if (stages.Count > 8)
        {
            e.Add(Text("SUMMARY", x, y, 0.070, $"See report for {stages.Count - 8} additional cut stages."));
        }
    }

    private static void AddGroupQuantityTable(List<string> e, BlastDesign design, double x, double y)
    {
        e.Add(Text("SUMMARY", x, y, 0.10, "HOLE GROUP QUANTITIES"));
        y -= 0.2;
        foreach (IGrouping<HoleGroupType, BlastHole> group in design.Pattern.Holes.GroupBy(h => h.Group).OrderBy(g => g.Key.ToString()))
        {
            e.Add(Text("SUMMARY", x, y, 0.08, $"{group.Key}: {group.Count()} holes | {F(group.Sum(h => h.Length),1)} m | {F(group.Sum(h => h.ChargeKg),2)} kg"));
            y -= 0.16;
        }
    }

    private static void AddBlastParameterTable(List<string> e, BlastDesign design, double x, double y)
    {
        e.Add(Text("CHARGING", x, y, 0.10, "BLAST PARAMETER SCHEDULE / CUT DESIGN STAGES"));
        y -= 0.18;
        e.Add(Text("CHARGING", x, y, 0.060, "ZONE / STAGE | DELAY | DEPTH | HOLES | CART./HOLE | KG/HOLE | SUBTOTAL"));
        y -= 0.15;
        foreach (BlastParameterRow row in EngineeringBlastParameterSchedule.Build(design))
        {
            string cartridges = row.AverageCartridges > 0 ? F(row.AverageCartridges, 1) : "-";
            string charge = row.AverageChargeKg > 0 ? F(row.AverageChargeKg, 2) : "-";
            string subtotal = row.TotalChargeKg > 0 ? F(row.TotalChargeKg, 2) : "-";
            e.Add(Text("CHARGING", x, y, 0.060,
                $"{row.Name} | {row.Delay} | {F(row.AverageLengthM,2)} m | {row.HoleCount} | {cartridges} | {charge} | {subtotal}"));
            y -= 0.14;
        }
        e.Add(Text("CHARGING", x, y, 0.065,
            $"TOTAL: {design.TotalHoles} holes | {F(design.TotalExplosiveKg,2)} kg | SC {F(design.SpecificCharge,2)} kg/m3"));
    }

    private static void AddChargeCombinationTable(List<string> e, BlastDesign design, double x, double y)
    {
        List<IGrouping<string, BlastHole>> combinations = design.Pattern.Holes
            .Where(h => !string.IsNullOrWhiteSpace(h.ChargeCombinationId))
            .GroupBy(h => h.ChargeCombinationId)
            .OrderBy(g => g.Key)
            .ToList();

        e.Add(Text("CHARGING", x, y, 0.10, "CHARGE COMBINATIONS"));
        y -= 0.2;
        if (combinations.Count == 0)
        {
            e.Add(Text("CHARGING", x, y, 0.075, "No charged-hole combinations assigned."));
            return;
        }

        foreach (IGrouping<string, BlastHole> group in combinations.Take(10))
        {
            double bottomKg = group.Average(h => h.BottomChargeKg);
            double columnKg = group.Average(h => h.ColumnChargeKg);
            double bottomLength = group.Average(h => h.BottomChargeLength);
            double columnLength = group.Average(h => h.ColumnChargeLength);
            string groups = string.Join("/", group.Select(h => Prefix(h.Group)).Distinct().OrderBy(v => v));
            e.Add(Text("CHARGING", x, y, 0.075, $"{group.Key}: {group.Count()} holes {groups} | Btm {F(bottomKg,2)} kg/{F(bottomLength,2)} m | Col {F(columnKg,2)} kg/{F(columnLength,2)} m"));
            y -= 0.16;
        }

        if (combinations.Count > 10)
        {
            e.Add(Text("CHARGING", x, y, 0.070, $"See schedule for {combinations.Count - 10} additional charge combinations."));
        }
    }

    private static string Prefix(HoleGroupType group) => group switch
    {
        HoleGroupType.Cut => "Cut",
        HoleGroupType.Empty => "Empty",
        HoleGroupType.Stoping => "Stop",
        HoleGroupType.Contour => "Cont",
        HoleGroupType.Lifter => "Lift",
        _ => group.ToString()
    };

    private static void AddEngineeringNotes(List<string> e, BlastDesign design, double x, double y)
    {
        e.Add(Text("NOTES", x, y, 0.08, "NOTES: Coordinates are face coordinates with real XYZ schedule. Final charging and firing must be approved by competent engineer."));
        e.Add(Text("NOTES", x, y - 0.16, 0.08, "Contour charging, wet-hole explosive suitability, and vibration limits shall be checked against site conditions."));
        e.Add(Text("NOTES", x, y - 0.34, 0.08, $"WARNING COUNT: {design.Warnings.Count} | Decision-support only; review warnings before field execution."));
        double lineY = y - 0.50;
        foreach (DesignWarning warning in design.Warnings.OrderByDescending(w => w.Severity).Take(4))
        {
            e.Add(Text("NOTES", x, lineY, 0.07, $"{warning.Code} [{warning.Severity}] {warning.Message}"));
            lineY -= 0.13;
        }
        if (design.Warnings.Count > 4)
        {
            e.Add(Text("NOTES", x, lineY, 0.07, $"See HTML/PDF report for {design.Warnings.Count - 4} additional warnings."));
        }
    }

    private static double HoleDistance(BlastHole a, BlastHole b) =>
        Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));

    // ---- H-H / V-V sections: a true slice through the cut plane --------------------------------------------
    // Only the holes lying on the plane are drawn (see SectionSlice), as consultant sections show them: charged
    // length as a heavy box, stemming as a dashed line, rock-cut outline and face as heavy lines, the design
    // advance as a chain line with one dimension each for drilled length and advance.

    private const string HoleLayer = "SECTION_STEMMING";

    private static string LineLt(string layer, string lineType, double x1, double y1, double x2, double y2) =>
        $"0\r\nLINE\r\n8\r\n{layer}\r\n6\r\n{lineType}\r\n10\r\n{F(x1)}\r\n20\r\n{F(y1)}\r\n30\r\n0\r\n11\r\n{F(x2)}\r\n21\r\n{F(y2)}\r\n31\r\n0";

    private static void RegisterLine(Occupancy occ, double x1, double y1, double x2, double y2)
    {
        double len = Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
        int n = Math.Max(1, (int)Math.Ceiling(len / 0.05));
        for (int i = 0; i <= n; i++)
        {
            double x = x1 + (x2 - x1) * i / n, y = y1 + (y2 - y1) * i / n;
            occ.Add(new DxfBox(x - 0.01, y - 0.01, x + 0.01, y + 0.01));
        }
    }

    private static double LineOverlap(Occupancy occ, double x1, double y1, double x2, double y2)
    {
        double len = Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
        int n = Math.Max(1, (int)Math.Ceiling(len / 0.05));
        double sum = 0;
        for (int i = 0; i <= n; i++)
        {
            double x = x1 + (x2 - x1) * i / n, y = y1 + (y2 - y1) * i / n;
            sum += occ.Overlap(new DxfBox(x - 0.01, y - 0.01, x + 0.01, y + 0.01), 0.0);
        }
        return sum;
    }

    /// <summary>Extent of the profile outline along the cut plane: x of the crossings with y = 0 (horizontal) or y of the crossings with x = 0.</summary>
    private static (double Min, double Max) PlaneExtents(ExportGeometry g, bool horizontal)
    {
        List<double> hits = [];
        for (int i = 0; i < g.Outline.Count; i++)
        {
            ProfilePoint a = g.Outline[i];
            double av = horizontal ? a.Y : a.X, au = horizontal ? a.X : a.Y;
            if (Math.Abs(av) < 1e-9) hits.Add(au);
            if (i + 1 >= g.Outline.Count) continue;
            ProfilePoint b = g.Outline[i + 1];
            double bv = horizontal ? b.Y : b.X, bu = horizontal ? b.X : b.Y;
            if ((av < 0 && bv > 0) || (av > 0 && bv < 0)) hits.Add(au + (bu - au) * (0 - av) / (bv - av));
        }
        if (hits.Count >= 2) return (hits.Min(), hits.Max());
        if (g.Outline.Count > 0) return horizontal ? (g.Outline.Min(p => p.X), g.Outline.Max(p => p.X)) : (g.Outline.Min(p => p.Y), g.Outline.Max(p => p.Y));
        return horizontal ? (-g.Width / 2.0, g.Width / 2.0) : (0.0, g.Height);
    }

    /// <summary>Thin dimension: line with 45-degree ticks at both ends and its text beside it.</summary>
    private static void AddSectionDim(List<string> e, Occupancy occ, double x1, double y1, double x2, double y2)
    {
        e.Add(Line("SECTION_DIM", x1, y1, x2, y2));
        RegisterLine(occ, x1, y1, x2, y2);
        foreach ((double x, double y) in new[] { (x1, y1), (x2, y2) })
        {
            e.Add(Line("SECTION_DIM", x - 0.04, y - 0.04, x + 0.04, y + 0.04));
        }
    }

    /// <summary>Hole axis (dashed, stemming), charged column (thin closed box) and the label of one sliced hole.</summary>
    private static void AddSectionHole(List<string> e, BlastHole h, double cx, double cy, double bx, double by)
    {
        double dx = bx - cx, dy = by - cy;
        double d = Math.Sqrt(dx * dx + dy * dy);
        if (d < 1e-6) return;
        e.Add(LineLt(HoleLayer, "DASHED", cx, cy, bx, by));
        double drilled = h.Length > 0 ? h.Length : d;
        double t = Math.Min(1.0, Math.Max(0.0, (h.BottomChargeLength + h.ColumnChargeLength) / drilled));
        if (h.IsEmpty || t <= 0) return;
        double tx = bx + (cx - bx) * t, ty = by + (cy - by) * t;
        const double hw = 0.022;
        double nx = -dy / d * hw, ny = dx / d * hw;
        e.Add(Line("SECTION_CHARGE", bx + nx, by + ny, tx + nx, ty + ny));
        e.Add(Line("SECTION_CHARGE", bx - nx, by - ny, tx - nx, ty - ny));
        e.Add(Line("SECTION_CHARGE", bx + nx, by + ny, bx - nx, by - ny));
        e.Add(Line("SECTION_CHARGE", tx + nx, ty + ny, tx - nx, ty - ny));
    }

    private static void AddSectionTitle(List<string> e, Occupancy occ, double x, double y, string title, string plane, BlastDesign design, int count, int total)
    {
        AddText(e, occ, "SECTION_VIEW", x, y, 0.12, title);
        AddText(e, occ, "SECTION_VIEW", x, y - 0.19, 0.08,
            $"SECTION {plane} - holes within +/-{F(SectionSlice.Tolerance(design), 2)} m of the plane: {count} of {total}");
    }

    private static void AddSectionNotes(List<string> e, Occupancy occ, BlastDesign design, double x, double y, int count)
    {
        double yy = y;
        if (count == 0)
        {
            AddText(e, occ, "SECTION_VIEW", x, yy, 0.09, "No holes on this plane");
            yy -= 0.17;
        }
        if (Math.Abs(design.Input.LookoutAngle) > 1e-6)
        {
            AddText(e, occ, "SECTION_VIEW", x, yy, 0.07, $"Lookout {F(design.Input.LookoutAngle, 1)} deg on contour and lifter holes");
            yy -= 0.14;
        }
        AddText(e, occ, "SECTION_VIEW", x, yy, 0.07, "Box = explosive column; dashed = stemming / uncharged");
    }

    private static void AddSectionElevationDxf(List<string> e, BlastDesign design, ExportGeometry g)
    {
        List<BlastHole> all = design.Pattern.Holes;
        double maxAdvance = all.Count == 0 ? 0 : all.Max(h => h.BottomAdvance);
        if (maxAdvance <= 0) return;
        List<BlastHole> slice = SectionSlice.Holes(design, horizontal: true, 0.0);
        Occupancy occ = new();
        (double xl, double xr) = PlaneExtents(g, horizontal: true);
        double adv = Math.Min(Math.Max(design.Input.Advance, 0.0), maxAdvance);
        const double lab = 0.07;

        AddSectionTitle(e, occ, xl - 0.5, 0.75, "H-H SECTION - HOLE PROFILE", "H-H", design, slice.Count, all.Count);

        // Face (heavy), rock-cut walls (heavy) and the advance chain line.
        e.Add(Line("SECTION_FACE", xl - 0.5, 0, xr + 0.5, 0));
        RegisterLine(occ, xl - 0.5, 0, xr + 0.5, 0);
        AddText(e, occ, "SECTION_VIEW", xl - 0.5, 0.08, 0.08, "FACE");
        e.Add(Line("SECTION_OUTLINE", xl, 0, xl, -maxAdvance));
        e.Add(Line("SECTION_OUTLINE", xr, 0, xr, -maxAdvance));
        RegisterLine(occ, xl, 0, xl, -maxAdvance);
        RegisterLine(occ, xr, 0, xr, -maxAdvance);
        e.Add(LineLt("SECTION_ADVANCE", "CENTER", xl - 0.1, -adv, xr + 0.5, -adv));
        RegisterLine(occ, xl - 0.1, -adv, xr + 0.5, -adv);

        // Dimensions: drilled length on the left, advance on the right.
        e.Add(Line("SECTION_DIM", xl - 0.5, -maxAdvance, xl, -maxAdvance));
        AddSectionDim(e, occ, xl - 0.4, 0, xl - 0.4, -maxAdvance);
        string drilled = $"DRILLED {F(maxAdvance, 2)} m";
        AddText(e, occ, "SECTION_DIM", xl - 0.5 - PlaceWidth(0.08, drilled), -maxAdvance / 2.0, 0.08, drilled);
        AddSectionDim(e, occ, xr + 0.4, 0, xr + 0.4, -adv);
        AddText(e, occ, "SECTION_DIM", xr + 0.55, -adv / 2.0, 0.08, $"ADVANCE {F(adv, 2)} m");

        foreach (BlastHole h in slice)
        {
            double depth = h.BottomAdvance > 0 ? h.BottomAdvance : h.Length;
            double bx = h.BottomX, by = -depth;
            AddSectionHole(e, h, h.X, 0, bx, by);
            RegisterLine(occ, h.X, 0, bx, by);
        }
        foreach (BlastHole h in slice)
        {
            double depth = h.BottomAdvance > 0 ? h.BottomAdvance : h.Length;
            double bx = h.BottomX, by = -depth;
            double w = PlaceWidth(lab, h.HoleId);
            double bestCost = double.MaxValue, bestY = by - 0.08 - lab, bestX = bx;
            bool moved = false;
            double[] dxs = [0, -0.15, 0.15, -0.3, 0.3, -0.45, 0.45];
            for (int k = 0; k < 24 && bestCost > 0; k++)
            {
                double y = by - 0.08 - lab - k * 0.1;
                foreach (double sdx in dxs)
                {
                    double cost = occ.Overlap(TextBox(bx + sdx - w / 2.0, y, lab, h.HoleId));
                    if (k > 0 || sdx != 0) cost += LineOverlap(occ, bx, by - 0.02, bx + sdx, y + lab) * 2;
                    if (cost < bestCost) { bestCost = cost; bestY = y; bestX = bx + sdx; moved = k > 0 || sdx != 0; }
                    if (cost <= 0) break;
                }
            }
            if (moved)
            {
                e.Add(Line("SECTION_VIEW", bx, by - 0.02, bestX, bestY + lab));
                RegisterLine(occ, bx, by - 0.02, bestX, bestY + lab);
            }
            AddText(e, occ, "SECTION_VIEW", bestX - w / 2.0, bestY, lab, h.HoleId);
        }
        AddSectionNotes(e, occ, design, xl - 0.5, Math.Min(occ.MinY, -maxAdvance) - 0.3, slice.Count);
    }

    private static void AddVerticalSectionDxf(List<string> e, BlastDesign design, ExportGeometry g)
    {
        List<BlastHole> all = design.Pattern.Holes;
        double maxAdvance = all.Count == 0 ? 0 : all.Max(h => h.BottomAdvance);
        if (maxAdvance <= 0) return;
        List<BlastHole> slice = SectionSlice.Holes(design, horizontal: false, 0.0);
        Occupancy occ = new();
        (double yb, double yt) = PlaneExtents(g, horizontal: false);
        double adv = Math.Min(Math.Max(design.Input.Advance, 0.0), maxAdvance);
        const double lab = 0.07;

        AddSectionTitle(e, occ, -0.5, yt + 1.05, "V-V SECTION - ELEVATION VS DEPTH", "V-V", design, slice.Count, all.Count);

        e.Add(Line("SECTION_FACE", 0, yb - 0.6, 0, yt + 0.5));
        RegisterLine(occ, 0, yb - 0.6, 0, yt + 0.5);
        AddText(e, occ, "SECTION_VIEW", -0.45, (yb + yt) / 2.0, 0.08, "FACE");
        e.Add(Line("SECTION_OUTLINE", 0, yt, maxAdvance, yt));
        e.Add(Line("SECTION_OUTLINE", 0, yb, maxAdvance, yb));
        RegisterLine(occ, 0, yt, maxAdvance, yt);
        RegisterLine(occ, 0, yb, maxAdvance, yb);
        e.Add(LineLt("SECTION_ADVANCE", "CENTER", adv, yb - 0.1, adv, yt + 0.5));
        RegisterLine(occ, adv, yb - 0.1, adv, yt + 0.5);

        // Dimensions: advance above the crown, drilled length below the invert.
        AddSectionDim(e, occ, 0, yt + 0.4, adv, yt + 0.4);
        AddText(e, occ, "SECTION_DIM", 0.1, yt + 0.46, 0.08, $"ADVANCE {F(adv, 2)} m");
        e.Add(Line("SECTION_DIM", maxAdvance, yb, maxAdvance, yb - 0.5));
        AddSectionDim(e, occ, 0, yb - 0.4, maxAdvance, yb - 0.4);
        AddText(e, occ, "SECTION_DIM", 0.1, yb - 0.56, 0.08, $"DRILLED {F(maxAdvance, 2)} m");

        foreach (BlastHole h in slice)
        {
            double depth = h.BottomAdvance > 0 ? h.BottomAdvance : h.Length;
            AddSectionHole(e, h, 0, h.Y, depth, h.BottomY);
            RegisterLine(occ, 0, h.Y, depth, h.BottomY);
        }
        double[] dys = [0, 0.09, -0.09, 0.18, -0.18, 0.27, -0.27, 0.36, -0.36, 0.45, -0.45, 0.54, -0.54];
        foreach (BlastHole h in slice)
        {
            double depth = h.BottomAdvance > 0 ? h.BottomAdvance : h.Length;
            double w = PlaceWidth(lab, h.HoleId);
            double bestCost = double.MaxValue, bestX = 0, bestY = 0, ax = 0, ay = 0, lx = 0;
            for (int side = 0; side < 2 && bestCost > 0; side++)
            {
                double ex = side == 0 ? depth : 0.0, ey = side == 0 ? h.BottomY : h.Y;
                for (int col = 0; col < 3 && bestCost > 0; col++)
                {
                    foreach (double dy in dys)
                    {
                        double x = side == 0 ? ex + 0.06 + col * 0.35 : ex - 0.06 - w - col * 0.35, y = ey - 0.03 + dy;
                        double cost = occ.Overlap(TextBox(x, y, lab, h.HoleId)) + (side == 1 ? 1e-6 : 0);
                        double tx = side == 0 ? x - 0.01 : x + w + 0.01;
                        if (col > 0 || dy != 0) cost += LineOverlap(occ, ex + (side == 0 ? 0.02 : -0.02), ey, tx, y + lab / 3.0) * 2;
                        if (cost < bestCost) { bestCost = cost; bestX = x; bestY = y; ax = ex; ay = ey; lx = tx; }
                        if (cost <= 1e-6) break;
                    }
                }
            }
            bool moved = Math.Abs(bestY - (ay - 0.03)) > 1e-9 || Math.Abs(lx - ax) > 0.09;
            if (moved)
            {
                double sx = ax + (lx > ax ? 0.02 : -0.02);
                e.Add(Line("SECTION_VIEW", sx, ay, lx, bestY + lab / 3.0));
                RegisterLine(occ, sx, ay, lx, bestY + lab / 3.0);
            }
            AddText(e, occ, "SECTION_VIEW", bestX, bestY, lab, h.HoleId);
        }
        AddSectionNotes(e, occ, design, -0.5, Math.Min(occ.MinY, yb - 0.6) - 0.3, slice.Count);
    }

    private static void AddOutline(List<string> e, ExportGeometry g)
    {
        if (g.Outline.Count < 2) return;
        for (int i = 0; i < g.Outline.Count - 1; i++)
        {
            ProfilePoint a = g.Outline[i];
            ProfilePoint b = g.Outline[i + 1];
            e.Add(Line("OUTLINE", a.X, a.Y, b.X, b.Y));
        }
    }

    private static string Line(string layer, double x1, double y1, double x2, double y2) => $"0\r\nLINE\r\n8\r\n{layer}\r\n10\r\n{F(x1)}\r\n20\r\n{F(y1)}\r\n30\r\n0\r\n11\r\n{F(x2)}\r\n21\r\n{F(y2)}\r\n31\r\n0";
    private static string Circle(string layer, double x, double y, double r) => $"0\r\nCIRCLE\r\n8\r\n{layer}\r\n10\r\n{F(x)}\r\n20\r\n{F(y)}\r\n30\r\n0\r\n40\r\n{F(r)}";
    private static string Text(string layer, double x, double y, double size, string value) => $"0\r\nTEXT\r\n8\r\n{layer}\r\n10\r\n{F(x)}\r\n20\r\n{F(y)}\r\n30\r\n0\r\n40\r\n{F(size)}\r\n1\r\n{DxfText(value)}";
    private static string DxfText(string value)
    {
        string clean = new(value.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Select(c => c is >= ' ' and <= '~' ? c : '?').ToArray());
        while (clean.Contains("  ", StringComparison.Ordinal)) clean = clean.Replace("  ", " ", StringComparison.Ordinal);
        return clean.Length <= 240 ? clean : clean[..237] + "...";
    }
    private static string F(double value, int digits = 3) => value.ToString("F" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}

/// <summary>Which holes lie on a section plane: the same rule the app canvas uses for its H-H / V-V slice.</summary>
public static class SectionSlice
{
    /// <summary>Slice tolerance in metres: max(0.25, hole diameter [mm] / 1000 x 8).</summary>
    public static double Tolerance(BlastDesign design) => Math.Max(0.25, design.Input.HoleDiameter / 1000.0 * 8.0);

    /// <summary>Holes whose collar-to-bottom segment passes within <see cref="Tolerance"/> of the plane: the horizontal plane
    /// y = planeCoord (axis Y..BottomY) or the vertical plane x = planeCoord (axis X..BottomX), ordered along the plane.</summary>
    public static List<BlastHole> Holes(BlastDesign design, bool horizontal, double planeCoord)
    {
        double tol = Tolerance(design);
        return design.Pattern.Holes
            .Where(h => AxisDistance(horizontal ? h.Y : h.X, horizontal ? h.BottomY : h.BottomX, planeCoord) <= tol)
            .OrderBy(h => horizontal ? h.X : h.Y)
            .ThenBy(h => h.HoleId, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static double AxisDistance(double a, double b, double value)
    {
        double min = Math.Min(a, b), max = Math.Max(a, b);
        return value >= min && value <= max ? 0 : Math.Min(Math.Abs(value - a), Math.Abs(value - b));
    }
}

internal sealed record ExportGeometry(GeometryType GeometryType, double Width, double Height, double Radius, double Springline, List<ProfilePoint> Outline)
{
    /// <summary>Lowest point of the drawn profile (the profile is not always drawn with its floor at y = 0).</summary>
    public double FloorY => Outline.Count > 0 ? Outline.Min(p => p.Y) : 0.0;
    /// <summary>Highest point of the drawn profile.</summary>
    public double CrownY => Outline.Count > 0 ? Outline.Max(p => p.Y) : Height;

    public static ExportGeometry Compute(DesignInput input)
    {
        TunnelSectionProfile profile = TunnelSectionCatalog.Build(input);
        double radius = profile.Parameters.GetValueOrDefault("Radius", profile.Parameters.GetValueOrDefault("CrownRadius", profile.Width / 2.0));
        double springline = profile.Parameters.GetValueOrDefault("SpringlineY", profile.Parameters.GetValueOrDefault("InvertCornerY", 0));
        return new ExportGeometry(input.GeometryType, profile.Width, profile.Height, radius, springline, profile.SampledBoundary);
    }
}

public static class SampleExporter
{
    public static void ExportSamples(string outputDir, Func<DesignInput, BlastDesign> calculate)
    {
        Directory.CreateDirectory(outputDir);
        Export(outputDir, "sample_horseshoe_burn", new DesignInput(), calculate);
        Export(outputDir, "sample_jackhammer_auto_wedge", new DesignInput { DrawingNo = "DB-JH-001", DrillingEquipment = DrillingEquipment.Jackhammer, Advance = 2.0 }, calculate);
        Export(outputDir, "sample_circular_tunnel", new DesignInput { DrawingNo = "DB-CIR-001", GeometryType = GeometryType.CircularTunnel, Width = 5.5, Height = 5.5 }, calculate);
        Export(outputDir, "sample_rectangular_tunnel", new DesignInput { DrawingNo = "DB-REC-001", GeometryType = GeometryType.RectangularTunnel, Width = 5.2, Height = 4.8, CutMethod = CutMethod.Wedge }, calculate);
        Export(outputDir, "sample_circular_shaft", new DesignInput { DrawingNo = "DB-SH-001", GeometryType = GeometryType.CircularShaft, Width = 5.0, Height = 5.0, DrillingEquipment = DrillingEquipment.ShaftDrill }, calculate);
    }

    private static void Export(string dir, string name, DesignInput input, Func<DesignInput, BlastDesign> calculate)
    {
        BlastDesign design = calculate(input);
        DxfExporter.Write(Path.Combine(dir, name + ".dxf"), design);
        CsvExporter.Write(Path.Combine(dir, name + ".csv"), design);
        HtmlReportExporter.Write(Path.Combine(dir, name + ".html"), design);
        PdfReportExporter.Write(Path.Combine(dir, name + ".pdf"), design);
    }
}

internal static class CsvCell
{
    // Quote cells containing separators and defuse formula starts (= + - @ TAB CR) so free text
    // cannot run as a spreadsheet formula. A cell that is a plain invariant number ("-12.5", "+3")
    // is written unchanged, otherwise every negative coordinate would break. A defused cell gets a
    // leading apostrophe; Unescape removes exactly that one apostrophe on import.
    public static string Escape(string? value)
    {
        value ??= "";
        if (NeedsPrefix(value) && !IsPlainNumber(value))
            value = "'" + value;
        return value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }

    public static string Unescape(string value) =>
        value.Length > 1 && value[0] == '\'' && NeedsPrefix(value[1..]) ? value[1..] : value;

    private static bool IsFormulaStart(char c) => c is '=' or '+' or '-' or '@' or '\t' or '\r';

    // Apostrophes followed by a formula start also need a prefix, so that Unescape(Escape(x)) == x for every x.
    private static bool NeedsPrefix(string value)
    {
        int i = 0;
        while (i < value.Length && value[i] == '\'') i++;
        return i < value.Length && IsFormulaStart(value[i]);
    }

    private static bool IsPlainNumber(string value) =>
        double.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
            CultureInfo.InvariantCulture, out double d) && double.IsFinite(d);
}
