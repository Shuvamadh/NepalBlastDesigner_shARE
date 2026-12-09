namespace NepalBlastDesigner.Core;

/// <summary>
/// Digitized DoED Nepal tunnel charging guidance for future charge-model alignment.
///
/// Source citation:
/// Government of Nepal, Ministry of Energy, Water Resources, and Irrigation,
/// Department of Electricity Development, "Guidelines for Estimation of Explosive
/// Quantity for Hydro Tunnel Construction", March 2025, Tables 3-26 and 3-27,
/// page 103 in the supplied markdown extraction.
/// </summary>
public static class DoedLinearChargeCatalog
{
    public const string Citation =
        "DoED Nepal Guidelines for Estimation of Explosive Quantity for Hydro Tunnel Construction, March 2025, Tables 3-26 and 3-27, p. 103";

    public static IReadOnlyList<DoedHoleTypeChargeRule> HoleTypeRules { get; } =
    [
        new("Lifter", 1.0, 1.1, 1.0 / 3.0, 1.0, 1.0, 0.2),
        new("Wall", 0.9, 1.1, 1.0 / 6.0, 1.0, 0.4, 0.5),
        new("Roof", 0.9, 1.1, 1.0 / 6.0, 1.0, 0.36, 0.5),
        new("Upwards", 1.0, 1.1, 1.0 / 3.0, 1.0, 0.5, 0.5),
        new("Horizontal", 1.0, 1.1, 1.0 / 3.0, 1.0, 0.5, 0.5),
        new("Downwards", 1.0, 1.2, 1.0 / 3.0, 1.0, 0.5, 0.5),
    ];

    public static IReadOnlyList<DoedStopingChargePoint> StopingChargeTable { get; } =
    [
        new(0.25, [0.30, 0.26, 0.22, 0.18, null, null, null]),
        new(0.30, [0.50, 0.35, 0.31, 0.26, 0.22, 0.18, null]),
        new(0.35, [0.65, 0.45, 0.40, 0.35, 0.30, 0.25, null]),
        new(0.40, [0.90, 0.70, 0.60, 0.50, 0.40, 0.30, 0.24]),
        new(0.50, [1.60, 1.30, 1.00, 0.70, 0.60, 0.50, 0.36]),
        new(0.60, [2.20, 1.90, 1.60, 1.30, 1.00, 0.70, 0.52]),
        new(0.70, [null, 2.50, 2.20, 1.80, 1.30, 0.90, 0.70]),
        new(0.80, [null, null, 3.20, 2.40, 1.80, 1.40, 1.00]),
    ];

    public static IReadOnlyList<double> StopingExtensionColumnsM { get; } = [0.25, 0.30, 0.35, 0.40, 0.50, 0.60, 0.80];

    public static bool TryNearestStopingChargeConcentration(double burdenM, double extensionM, out double kgPerM)
    {
        kgPerM = 0;
        if (StopingChargeTable.Count == 0) return false;
        if (burdenM > StopingChargeTable[^1].MaxBurdenM)
        {
            return false;
        }

        DoedStopingChargePoint? row = StopingChargeTable
            .Where(r => burdenM <= r.MaxBurdenM)
            .OrderBy(r => r.MaxBurdenM)
            .FirstOrDefault();
        if (row is null) return false;

        int columnIndex = 0;
        double bestDelta = double.MaxValue;
        for (int i = 0; i < StopingExtensionColumnsM.Count; i++)
        {
            double delta = Math.Abs(StopingExtensionColumnsM[i] - extensionM);
            if (delta < bestDelta)
            {
                bestDelta = delta;
                columnIndex = i;
            }
        }

        double? value = row.ChargeConcentrationKgPerMByExtension[columnIndex];
        if (value is null)
        {
            for (int offset = 1; offset < StopingExtensionColumnsM.Count; offset++)
            {
                int left = columnIndex - offset;
                if (left >= 0 && row.ChargeConcentrationKgPerMByExtension[left] is double leftValue)
                {
                    kgPerM = leftValue;
                    return true;
                }

                int right = columnIndex + offset;
                if (right < row.ChargeConcentrationKgPerMByExtension.Length && row.ChargeConcentrationKgPerMByExtension[right] is double rightValue)
                {
                    kgPerM = rightValue;
                    return true;
                }
            }

            return false;
        }

        kgPerM = value.Value;
        return true;
    }
}

public sealed record DoedHoleTypeChargeRule(
    string HoleType,
    double BurdenFactor,
    double SpacingFactor,
    double BottomChargeLengthFactor,
    double BottomChargeConcentrationFactor,
    double ColumnChargeConcentrationFactor,
    double StemmingFactor);

public sealed record DoedStopingChargePoint(double MaxBurdenM, double?[] ChargeConcentrationKgPerMByExtension);
