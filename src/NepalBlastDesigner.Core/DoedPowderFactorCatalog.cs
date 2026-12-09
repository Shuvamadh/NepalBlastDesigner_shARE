namespace NepalBlastDesigner.Core;

/// <summary>
/// Digitized DoED Nepal powder-factor guidance.
///
/// Source citation:
/// Government of Nepal, Ministry of Energy, Water Resources, and Irrigation,
/// Department of Electricity Development, "Guidelines for Estimation of Explosive
/// Quantity for Hydro Tunnel Construction", March 2025, Table 6-9, pages 177-178
/// in the supplied markdown extraction.
///
/// Values are kg/m3 and are used for independent cross-check warnings only. The
/// calculation engines do not auto-adjust their pattern or charge from this table.
///
/// CORRECTED 2026-08-22: Good/Poor blastability columns were transposed (data was correct,
/// labels were swapped) - verified against Table 6-6's explicit header ("...curve of poor
/// blastability rocks [value] ... curve of good blastability rocks [value]") and cross-checked
/// against Table 6-9 row 1 showing the identical value pair in the identical order: poor=10.39,
/// good=12.26 at 1.00 m diameter. Prior code had Good=10.39/Poor=12.26 for every row - the exact
/// reverse. Class I-V per-rock-class columns were not touched by this fix; see
/// docs/reference/DOED_CATALOG_VERIFICATION.md for that separate, still-open question.
/// </summary>
public static class DoedPowderFactorCatalog
{
    public const string Citation =
        "DoED Nepal Guidelines for Estimation of Explosive Quantity for Hydro Tunnel Construction, March 2025, Table 6-9, pp. 177-178";

    public static IReadOnlyList<DoedPowderFactorPoint> Points { get; } =
    [
        new(0.79, 12.26, 10.39, 32.88, 27.13, 21.44, 15.86, 5.59, 16.99, 16.05, 15.15, 14.34, 18.1),
        new(1.77, 7.66, 7.09, 18.58, 15.53, 12.49, 9.48, 3.88, 11.3, 10.5, 9.72, 8.95, 9.44),
        new(2.01, 7.11, 6.67, 16.96, 14.21, 11.47, 8.74, 3.66, 10.59, 9.82, 9.05, 8.3, 8.52),
        new(2.27, 6.62, 6.3, 15.57, 13.07, 10.58, 8.09, 3.46, 9.96, 9.21, 8.47, 7.74, 7.73),
        new(2.54, 6.2, 5.97, 14.37, 12.08, 9.8, 7.52, 3.29, 9.41, 8.68, 7.96, 7.24, 7.05),
        new(2.83, 5.82, 5.67, 13.32, 11.22, 9.12, 7.03, 3.13, 8.91, 8.2, 7.5, 6.8, 6.46),
        new(3.14, 5.49, 5.4, 12.39, 10.45, 8.52, 6.58, 2.99, 8.46, 7.77, 7.09, 6.41, 5.95),
        new(3.46, 5.18, 5.16, 11.57, 9.77, 7.98, 6.19, 2.86, 8.05, 7.39, 6.72, 6.05, 5.51),
        new(3.8, 4.91, 4.94, 10.83, 9.17, 7.5, 5.83, 2.74, 7.69, 7.03, 6.39, 5.74, 5.11),
        new(4.15, 4.67, 4.73, 10.18, 8.62, 7.07, 5.51, 2.64, 7.35, 6.72, 6.08, 5.45, 4.76),
        new(4.52, 4.44, 4.55, 9.58, 8.13, 6.68, 5.22, 2.54, 7.04, 6.42, 5.8, 5.18, 4.44),
        new(4.91, 4.24, 4.38, 9.05, 7.69, 6.33, 4.96, 2.45, 6.76, 6.15, 5.55, 4.94, 4.16),
        new(5.31, 4.05, 4.22, 8.56, 7.29, 6.01, 4.72, 2.36, 6.5, 5.91, 5.32, 4.72, 3.91),
        new(5.72, 3.87, 4.07, 8.12, 6.92, 5.71, 4.5, 2.28, 6.26, 5.68, 5.1, 4.52, 3.68),
        new(6.15, 3.71, 3.93, 7.71, 6.58, 5.44, 4.3, 2.21, 6.03, 5.47, 4.9, 4.33, 3.47),
        new(6.6, 3.57, 3.8, 7.34, 6.27, 5.19, 4.11, 2.14, 5.82, 5.27, 4.72, 4.16, 3.28),
        new(7.07, 3.43, 3.68, 7, 5.98, 4.96, 3.94, 2.08, 5.63, 5.09, 4.55, 4, 3.11),
        new(7.54, 3.3, 3.57, 6.68, 5.72, 4.75, 3.78, 2.01, 5.44, 4.91, 4.38, 3.85, 2.95),
        new(8.04, 3.18, 3.47, 6.39, 5.47, 4.55, 3.63, 1.96, 5.27, 4.75, 4.23, 3.71, 2.8),
        new(8.55, 3.07, 3.37, 6.12, 5.25, 4.37, 3.49, 1.9, 5.11, 4.6, 4.09, 3.58, 2.67),
        new(9.07, 2.96, 3.27, 5.87, 5.04, 4.2, 3.36, 1.85, 4.96, 4.46, 3.96, 3.46, 2.54),
        new(9.62, 2.87, 3.19, 5.63, 4.84, 4.04, 3.24, 1.81, 4.82, 4.33, 3.84, 3.34, 2.43),
        new(10.17, 2.77, 3.1, 5.42, 4.66, 3.89, 3.12, 1.76, 4.68, 4.2, 3.72, 3.24, 2.32),
        new(10.75, 2.69, 3.02, 5.21, 4.48, 3.75, 3.02, 1.72, 4.56, 4.08, 3.61, 3.13, 2.22),
        new(11.34, 2.61, 2.95, 5.02, 4.32, 3.62, 2.92, 1.68, 4.44, 3.97, 3.51, 3.04, 2.13),
        new(11.94, 2.53, 2.88, 4.84, 4.17, 3.5, 2.82, 1.64, 4.32, 3.87, 3.41, 2.95, 2.04),
        new(12.56, 2.46, 2.81, 4.67, 4.03, 3.38, 2.73, 1.6, 4.21, 3.76, 3.32, 2.86, 1.96),
        new(13.2, 2.39, 2.74, 4.51, 3.89, 3.27, 2.65, 1.57, 4.11, 3.67, 3.23, 2.78, 1.88),
        new(13.85, 2.32, 2.68, 4.36, 3.77, 3.17, 2.57, 1.53, 4.01, 3.58, 3.14, 2.71, 1.81),
        new(14.51, 2.26, 2.62, 4.22, 3.65, 3.07, 2.49, 1.5, 3.92, 3.49, 3.06, 2.63, 1.74),
        new(15.2, 2.2, 2.57, 4.08, 3.53, 2.98, 2.42, 1.47, 3.83, 3.41, 2.99, 2.56, 1.68),
        new(15.9, 2.14, 2.51, 3.96, 3.42, 2.89, 2.35, 1.44, 3.74, 3.33, 2.91, 2.5, 1.62),
        new(16.61, 2.09, 2.46, 3.83, 3.32, 2.81, 2.29, 1.41, 3.66, 3.25, 2.85, 2.43, 1.57),
        new(17.34, 2.04, 2.41, 3.72, 3.23, 2.73, 2.23, 1.38, 3.58, 3.18, 2.78, 2.37, 1.51),
        new(18.09, 1.99, 2.36, 3.61, 3.13, 2.65, 2.17, 1.36, 3.51, 3.11, 2.72, 2.32, 1.46),
        new(18.85, 1.94, 2.32, 3.51, 3.05, 2.58, 2.11, 1.33, 3.43, 3.04, 2.65, 2.26, 1.41),
        new(19.63, 1.9, 2.27, 3.41, 2.96, 2.51, 2.06, 1.31, 3.37, 2.98, 2.6, 2.21, 1.37),
        new(20.42, 1.85, 2.23, 3.32, 2.88, 2.45, 2.01, 1.29, 3.3, 2.92, 2.54, 2.16, 1.33),
        new(21.23, 1.81, 2.19, 3.23, 2.81, 2.39, 1.96, 1.26, 3.24, 2.86, 2.49, 2.11, 1.29),
        new(22.05, 1.77, 2.15, 3.14, 2.73, 2.33, 1.91, 1.24, 3.17, 2.8, 2.44, 2.06, 1.25),
        new(22.89, 1.73, 2.12, 3.06, 2.66, 2.27, 1.87, 1.22, 3.11, 2.75, 2.39, 2.02, 1.21),
        new(23.75, 1.7, 2.08, 2.98, 2.6, 2.21, 1.83, 1.2, 3.06, 2.7, 2.34, 1.98, 1.18),
        new(24.62, 1.66, 2.04, 2.91, 2.53, 2.16, 1.78, 1.18, 3, 2.65, 2.29, 1.94, 1.14),
        new(25.5, 1.63, 2.01, 2.84, 2.47, 2.11, 1.74, 1.16, 2.95, 2.6, 2.25, 1.9, 1.11),
        new(26.41, 1.6, 1.98, 2.77, 2.42, 2.06, 1.71, 1.14, 2.9, 2.55, 2.21, 1.86, 1.08),
        new(27.33, 1.56, 1.95, 2.7, 2.36, 2.02, 1.67, 1.13, 2.85, 2.51, 2.17, 1.82, 1.05),
        new(28.26, 1.53, 1.92, 2.64, 2.31, 1.97, 1.63, 1.11, 2.8, 2.46, 2.13, 1.79, 1.02),
        new(29.21, 1.5, 1.89, 2.58, 2.25, 1.93, 1.6, 1.09, 2.76, 2.42, 2.09, 1.75, 1),
        new(30.18, 1.48, 1.86, 2.52, 2.2, 1.89, 1.57, 1.08, 2.71, 2.38, 2.05, 1.72, 0.97),
        new(31.16, 1.45, 1.83, 2.46, 2.16, 1.85, 1.54, 1.06, 2.67, 2.34, 2.02, 1.69, 0.95),
        new(32.15, 1.42, 1.8, 2.41, 2.11, 1.81, 1.51, 1.05, 2.63, 2.3, 1.98, 1.66, 0.92),
        new(33.17, 1.4, 1.78, 2.36, 2.06, 1.77, 1.48, 1.03, 2.58, 2.27, 1.95, 1.63, 0.9),
        new(34.19, 1.37, 1.75, 2.31, 2.02, 1.74, 1.45, 1.02, 2.55, 2.23, 1.92, 1.6, 0.88),
        new(35.24, 1.35, 1.73, 2.26, 1.98, 1.7, 1.42, 1.01, 2.51, 2.19, 1.88, 1.57, 0.86),
        new(36.3, 1.33, 1.7, 2.21, 1.94, 1.67, 1.39, 0.99, 2.47, 2.16, 1.85, 1.55, 0.84),
        new(37.37, 1.3, 1.68, 2.17, 1.9, 1.64, 1.37, 0.98, 2.43, 2.13, 1.82, 1.52, 0.82),
        new(38.47, 1.28, 1.66, 2.12, 1.86, 1.61, 1.34, 0.97, 2.4, 2.1, 1.8, 1.49, 0.8),
        new(39.57, 1.26, 1.63, 2.08, 1.83, 1.58, 1.32, 0.95, 2.37, 2.07, 1.77, 1.47, 0.78),
        new(40.69, 1.24, 1.61, 2.04, 1.79, 1.55, 1.3, 0.94, 2.33, 2.04, 1.74, 1.45, 0.76),
        new(41.83, 1.22, 1.59, 2, 1.76, 1.52, 1.27, 0.93, 2.3, 2.01, 1.72, 1.42, 0.75),
        new(42.99, 1.2, 1.57, 1.96, 1.73, 1.49, 1.25, 0.92, 2.27, 1.98, 1.69, 1.4, 0.73),
        new(44.16, 1.18, 1.55, 1.93, 1.7, 1.46, 1.23, 0.91, 2.24, 1.95, 1.67, 1.38, 0.71),
        new(45.34, 1.17, 1.53, 1.89, 1.67, 1.44, 1.21, 0.9, 2.21, 1.92, 1.64, 1.36, 0.7),
        new(46.54, 1.15, 1.51, 1.86, 1.64, 1.41, 1.19, 0.89, 2.18, 1.9, 1.62, 1.34, 0.69),
        new(47.76, 1.13, 1.49, 1.82, 1.61, 1.39, 1.17, 0.88, 2.15, 1.87, 1.59, 1.32, 0.67),
        new(48.99, 1.11, 1.48, 1.79, 1.58, 1.37, 1.15, 0.87, 2.12, 1.85, 1.57, 1.3, 0.66),
        new(50.24, 1.1, 1.46, 1.76, 1.55, 1.34, 1.14, 0.86, 2.1, 1.82, 1.55, 1.28, 0.64),
        new(56.72, 1.02, 1.38, 1.62, 1.43, 1.24, 1.05, 0.81, 1.97, 1.71, 1.45, 1.19, 0.58),
        new(63.59, 0.96, 1.31, 1.49, 1.32, 1.15, 0.98, 0.77, 1.86, 1.61, 1.36, 1.12, 0.53),
        new(70.85, 0.9, 1.24, 1.38, 1.22, 1.07, 0.91, 0.73, 1.76, 1.52, 1.28, 1.05, 0.49),
        new(78.5, 0.85, 1.18, 1.28, 1.14, 1, 0.86, 0.7, 1.68, 1.44, 1.21, 0.99, 0.45),
        new(94.99, 0.76, 1.08, 1.12, 1, 0.88, 0.76, 0.64, 1.52, 1.31, 1.09, 0.88, 0.39),
        new(113.04, 0.69, 1, 0.99, 0.89, 0.78, 0.68, 0.59, 1.39, 1.19, 0.99, 0.8, 0.34),
        new(132.67, 0.63, 0.92, 0.89, 0.8, 0.7, 0.61, 0.55, 1.29, 1.1, 0.91, 0.73, 0.3),
    ];

    public static double EstimateByBlastability(double faceAreaM2, SprBlastability blastability)
    {
        double good = Interpolate(faceAreaM2, p => p.GoodBlastabilityKgPerM3);
        double poor = Interpolate(faceAreaM2, p => p.PoorBlastabilityKgPerM3);
        return blastability switch
        {
            SprBlastability.Good => good,
            SprBlastability.Poor => poor,
            _ => (good + poor) / 2.0
        };
    }

    public static double EstimateByRockClass(double faceAreaM2, SprBlastability blastability, int rockClass)
    {
        int index = Math.Clamp(rockClass, 1, 5) - 1;
        return blastability switch
        {
            SprBlastability.Good => Interpolate(faceAreaM2, p => p.GoodRockClassKgPerM3[index]),
            SprBlastability.Poor => Interpolate(faceAreaM2, p => p.PoorRockClassKgPerM3[index]),
            _ => (Interpolate(faceAreaM2, p => p.GoodRockClassKgPerM3[index]) +
                  Interpolate(faceAreaM2, p => p.PoorRockClassKgPerM3[index])) / 2.0
        };
    }

    private static double Interpolate(double areaM2, Func<DoedPowderFactorPoint, double> selector)
    {
        if (areaM2 <= Points[0].AreaM2) return selector(Points[0]);
        if (areaM2 >= Points[^1].AreaM2) return selector(Points[^1]);

        for (int i = 1; i < Points.Count; i++)
        {
            DoedPowderFactorPoint upper = Points[i];
            if (areaM2 > upper.AreaM2) continue;
            DoedPowderFactorPoint lower = Points[i - 1];
            double t = (areaM2 - lower.AreaM2) / (upper.AreaM2 - lower.AreaM2);
            return selector(lower) + (selector(upper) - selector(lower)) * t;
        }

        return selector(Points[^1]);
    }
}

public sealed record DoedPowderFactorPoint(
    double AreaM2,
    double GoodBlastabilityKgPerM3,
    double PoorBlastabilityKgPerM3,
    double GoodClassIKgPerM3,
    double GoodClassIIKgPerM3,
    double GoodClassIIIKgPerM3,
    double GoodClassIVKgPerM3,
    double GoodClassVKgPerM3,
    double PoorClassIKgPerM3,
    double PoorClassIIKgPerM3,
    double PoorClassIIIKgPerM3,
    double PoorClassIVKgPerM3,
    double PoorClassVKgPerM3)
{
    public double[] GoodRockClassKgPerM3 { get; } =
        [GoodClassIKgPerM3, GoodClassIIKgPerM3, GoodClassIIIKgPerM3, GoodClassIVKgPerM3, GoodClassVKgPerM3];

    public double[] PoorRockClassKgPerM3 { get; } =
        [PoorClassIKgPerM3, PoorClassIIKgPerM3, PoorClassIIIKgPerM3, PoorClassIVKgPerM3, PoorClassVKgPerM3];
}
