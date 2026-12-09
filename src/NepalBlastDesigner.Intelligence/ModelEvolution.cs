using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Intelligence;

public sealed class AnonymizedRoundRecord
{
    public string RecordId { get; set; } = "";
    public GeometryType GeometryType { get; set; }
    public double FaceArea { get; set; }
    public RockType RockType { get; set; }
    public WeatheringGrade WeatheringGrade { get; set; }
    public double RQD { get; set; }
    public double RMR { get; set; }
    public double QValue { get; set; }
    public GroundwaterCondition GroundwaterCondition { get; set; }
    public CutMethod CutMethod { get; set; }
    public DrillingEquipment DrillingEquipment { get; set; }
    public double PlannedAdvance { get; set; }
    public double ActualAdvance { get; set; }
    public double PullEfficiency { get; set; }
    public double PlannedSpecificCharge { get; set; }
    public double PlannedSpecificDrilling { get; set; }
    public double MeasuredOverbreak { get; set; }
    public bool UnderbreakObserved { get; set; }
    public bool ReblastRequired { get; set; }
    public bool AbnormalEvent { get; set; }
    public double PPVMeasured { get; set; }
    public int WarningCount { get; set; }
    public DataQualityGrade QualityGrade { get; set; }
}

public sealed class LearningContributionPackage
{
    public string Format { get; set; } = "nbd-learning-package";
    public string Version { get; set; } = "1.1"; // 1.1 (DAT-2): enums as names, checksum over the file text with an empty checksum
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string DatasetId { get; set; } = "";
    public string ChecksumSha256 { get; set; } = "";
    public List<AnonymizedRoundRecord> Records { get; set; } = [];
}

public sealed class ModelUpdateManifest
{
    public string Format { get; set; } = "nbd-model-pack";
    public string ModelPackId { get; set; } = "";
    public string Version { get; set; } = "0.0.0";
    public DateTime ReleaseDateUtc { get; set; }
    public int VerifiedRoundCount { get; set; }
    public string DatasetSummary { get; set; } = "";
    public string ValidationSummary { get; set; } = "";
    public string Limitations { get; set; } = "";
    public List<ModelCalibrationFactor> Factors { get; set; } = [];
}

public sealed record ModelCalibrationFactor(
    string ParameterName,
    string AppliesTo,
    double CurrentValue,
    double UpdatedValue,
    string ConfidenceLevel,
    string Explanation);

public static class LearningContributionExporter
{
    /// <summary>Shown when AllowAnonymizedExport is off (DAT-2). The export is opt-in per project.</summary>
    public const string ExportRefusedMessage =
        "Anonymized learning export is switched off for this project. Enable \"Allow anonymized export\" in Project Settings to create a contribution package.";

    /// <summary>The package as it is written to disk: indented, enums as names, NaN and Infinity as named
    /// literals, numbers and dates in the invariant culture. The same options as every project file.</summary>
    private static JsonSerializerOptions FileOptions => ProjectJson.IndentedOptions;

    /// <summary>Builds the package of Production records graded A, B or C. A trial or excluded record never
    /// leaves the project.</summary>
    public static LearningContributionPackage BuildPackage(IEnumerable<LearningRecord> records)
    {
        List<LearningRecord> source = records.Where(r => r.Result.RecordType == RecordType.Production).ToList();
        List<AnonymizedRoundRecord> anonymized = ToAnonymized(source)
            .Where(r => r.QualityGrade is DataQualityGrade.A or DataQualityGrade.B or DataQualityGrade.C)
            .ToList();

        LearningContributionPackage package = new()
        {
            DatasetId = "NBD-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture),
            Records = anonymized
        };
        package.ChecksumSha256 = ComputeChecksum(package);
        return package;
    }

    /// <summary>The export gate (DAT-2): refuses, with a message, unless the project allows anonymized export.</summary>
    public static bool TryBuildPackage(IEnumerable<LearningRecord> records, ProjectSettings settings, out LearningContributionPackage? package, out string message)
    {
        if (!settings.AllowAnonymizedExport)
        {
            package = null;
            message = ExportRefusedMessage;
            return false;
        }
        package = BuildPackage(records);
        message = "";
        return true;
    }

    /// <summary>The bytes of the file. The checksum is SHA-256 of the UTF-8 bytes of this same text with the
    /// ChecksumSha256 value empty, so a reader can re-verify it with <see cref="Verify"/>.</summary>
    public static string ToJson(LearningContributionPackage package)
    {
        package.ChecksumSha256 = ComputeChecksum(package);
        return JsonSerializer.Serialize(package, FileOptions);
    }

    /// <summary>True when the checksum stored in a package file matches its content.</summary>
    public static bool Verify(string packageJson)
    {
        LearningContributionPackage? package = JsonSerializer.Deserialize<LearningContributionPackage>(packageJson, FileOptions);
        if (package is null || package.ChecksumSha256.Length == 0) return false;
        string stored = package.ChecksumSha256;
        return string.Equals(stored, ComputeChecksum(package), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Lower-level hash used by both writer and verifier: the canonical bytes are the indented file
    /// text with an empty checksum, so there is exactly one form.</summary>
    public static string ComputeChecksum(LearningContributionPackage package)
    {
        string stored = package.ChecksumSha256;
        package.ChecksumSha256 = "";
        try
        {
            // Line endings are normalised to LF first: the writer uses the OS line ending, and a file written on
            // Windows must verify on any other system.
            byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(package, FileOptions).Replace("\r\n", "\n"));
            return Convert.ToHexString(SHA256.HashData(bytes));
        }
        finally
        {
            package.ChecksumSha256 = stored;
        }
    }

    private static List<AnonymizedRoundRecord> ToAnonymized(List<LearningRecord> records)
    {
        List<AnonymizedRoundRecord> list = [];
        Dictionary<string, int> seen = new(StringComparer.Ordinal);
        foreach (LearningRecord record in records)
        {
            string raw = StableRecordKey(record);
            // Two results that are identical in every keyed field still get different ids.
            seen[raw] = seen.TryGetValue(raw, out int n) ? n + 1 : 0;
            list.Add(ToAnonymized(record, seen[raw] == 0 ? raw : raw + "|dup" + seen[raw].ToString(CultureInfo.InvariantCulture)));
        }
        return list;
    }

    private static AnonymizedRoundRecord ToAnonymized(LearningRecord record, string idKey)
    {
        double pull = record.Result.PullEfficiency > 0
            ? record.Result.PullEfficiency
            : record.Result.ActualAdvance / Math.Max(0.01, record.Features.PlannedAdvance);

        return new AnonymizedRoundRecord
        {
            RecordId = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(idKey)))[..16],
            GeometryType = record.Features.GeometryType,
            FaceArea = record.Features.FaceArea,
            RockType = record.Features.RockType,
            WeatheringGrade = record.Features.WeatheringGrade,
            RQD = record.Features.RQD,
            RMR = record.Features.RMR,
            QValue = record.Features.QValue,
            GroundwaterCondition = record.Features.GroundwaterCondition,
            CutMethod = record.Features.CutMethod,
            DrillingEquipment = record.Features.DrillingEquipment,
            PlannedAdvance = record.Features.PlannedAdvance,
            ActualAdvance = record.Result.ActualAdvance,
            PullEfficiency = pull,
            PlannedSpecificCharge = record.Features.PlannedSpecificCharge,
            PlannedSpecificDrilling = record.Features.PlannedSpecificDrilling,
            MeasuredOverbreak = record.Result.MeasuredOverbreak,
            UnderbreakObserved = record.Result.UnderbreakObserved,
            ReblastRequired = record.Result.ReblastRequired,
            AbnormalEvent = record.Result.AbnormalEvent,
            PPVMeasured = record.Result.PPVMeasured,
            WarningCount = record.Features.WarningCount,
            QualityGrade = DataQualityChecker.Score(record.Result, record.Features)
        };
    }

    /// <summary>The text that is hashed to make a RecordId. Every number is written with the invariant culture
    /// ("R" round-trip), so the id is the same on every PC, and it uses the result's own ids and date:
    /// the snapshot's BlastRoundId is not enough (it was 0 for every record).</summary>
    internal static string StableRecordKey(LearningRecord record)
    {
        FieldResult r = record.Result;
        return string.Join("|",
            r.FieldResultId.ToString(CultureInfo.InvariantCulture),
            r.BlastRoundId.ToString(CultureInfo.InvariantCulture),
            r.DesignSnapshotId,
            r.BlastDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            record.Features.GeometryType,
            record.Features.RockType,
            r.ActualAdvance.ToString("R", CultureInfo.InvariantCulture));
    }
}
