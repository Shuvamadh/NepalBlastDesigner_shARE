namespace NepalBlastDesigner.Core;

/// <summary>
/// ENG-16a: digitized NTNU 2A-05 "Drill and Blast Tunnelling - Blast Design" Fig. 3.7, necessary
/// large-hole (relief) area for a parallel-hole cut versus drilled length, for 48 mm and 64 mm
/// charged holes and Poor/Good blastability, plus the figure's large-hole count columns
/// (76 / 102 / 127 mm).
///
/// Source: NTNU 2A-05 Fig. 3.7, sec. 3.22, PDF p.29 (printed page 26); file
/// "Blast Design Refrences\Blast NTNU\2A-05 DRILL AND BLAST TUNNELLING Blast Design.pdf".
///
/// Not wired into the engine: ENG-16 does that. Callers today are the unit tests only.
/// </summary>
public static class NtnuReliefAreaCatalog
{
    public const string Fig37Citation =
        "NTNU 2A-05 Fig. 3.7 - necessary large hole area and number of large holes for parallel hole cut; sec. 3.22, PDF p.29";

    public const string DigitizationMethod =
        "Fig 3.7 digitized 2026-12-07 from the PDF's own vector paths (scripts/ntnu_2a05_fig37_310_311_extractor.py): " +
        "solid curves are stroked polylines (vertices taken directly); dashed curves are filled dash quadrilaterals " +
        "(dash centre lines joined in x order). Axes calibrated by least squares on the 11 major x gridlines " +
        "(30.38 pt = 1 m) and 12 major y gridlines (29.47 pt = 40 cm2) paired with the figure's own text labels";

    public const string Residual =
        "Gridline calibration residual <=0.012 m (x) and <=0.09 cm2 (y); curve stroke width 1.64 pt = 0.05 m / 2.2 cm2. " +
        "Sampled every 0.25 m between the plotted ends (2.5-5.0 m for 48 mm, 2.5-8.5 m for 64 mm), linear in between";

    public const string AccuracyNote =
        "Worked example 2A-05 sec. 6.12 (4.3 m drilled, Poor blastability, 48 mm): text states 210 cm2 from Fig. 3.7; " +
        "this catalog gives 208.4 cm2 (-0.8 %)";

    /// <summary>Medium blastability: engineering interpolation, mean of the Poor and Good curves
    /// (Fig. 3.7 plots only Poor and Good).</summary>
    public const string MediumBlastabilityNote =
        "Medium blastability = mean of the Poor and Good curves - engineering interpolation, Fig. 3.7 shows Poor/Good only";

    private sealed record Curve((double X, double Y)[] Anchors)
    {
        public double PlottedMin => Anchors[0].X;
        public double PlottedMax => Anchors[^1].X;
    }

    // ---- 48 mm charged holes (x = drilled length m, y = necessary large-hole area cm2) ----
    private static readonly Curve s_48Poor = new(
    [
        (2.508, 79.99), (2.75, 97.72), (3.00, 116.02), (3.25, 133.69), (3.50, 151.35), (3.75, 169.01),
        (4.00, 186.67), (4.25, 204.76), (4.50, 222.88), (4.75, 241.00), (5.012, 259.98)
    ]);

    private static readonly Curve s_48Good = new(
    [
        (2.508, 70.59), (2.75, 85.78), (3.00, 101.05), (3.25, 115.56), (3.50, 129.88), (3.75, 144.10),
        (4.00, 159.67), (4.25, 174.48), (4.50, 189.97), (4.75, 205.40), (5.013, 220.58)
    ]);

    // ---- 64 mm charged holes ----
    private static readonly Curve s_64Poor = new(
    [
        (2.508, 79.99), (2.75, 92.20), (3.00, 104.81), (3.25, 117.04), (3.50, 129.26), (3.75, 141.49),
        (4.00, 153.72), (4.25, 166.24), (4.50, 178.78), (4.75, 191.32), (5.00, 203.86), (5.25, 216.40),
        (5.50, 228.94), (5.75, 241.48), (6.00, 254.02), (6.25, 266.57), (6.50, 279.11), (6.75, 291.65),
        (7.00, 304.19), (7.25, 316.75), (7.50, 329.31), (7.75, 341.87), (8.00, 354.43), (8.25, 367.56),
        (8.487, 379.97)
    ]);

    private static readonly Curve s_64Good = new(
    [
        (2.494, 70.59), (2.75, 80.15), (3.00, 90.22), (3.25, 99.49), (3.50, 109.35), (3.75, 118.70),
        (4.00, 127.72), (4.25, 137.38), (4.50, 146.83), (4.75, 156.75), (5.00, 166.15), (5.25, 176.04),
        (5.50, 185.68), (5.75, 195.31), (6.00, 205.21), (6.25, 214.56), (6.50, 224.51), (6.75, 233.82),
        (7.00, 242.52), (7.25, 252.01), (7.50, 262.62), (7.75, 272.00), (8.00, 282.16), (8.25, 292.28),
        (8.473, 300.56)
    ]);

    /// <summary>Fig. 3.7 has two curve families, 48 mm and 64 mm charged holes. Holes of 56 mm and
    /// more read the 64 mm family (same threshold as <see cref="NtnuNecessaryChargingCatalog.UsesFig43"/>).</summary>
    public static bool Uses64mmCurves(double holeDiameterMm) => holeDiameterMm >= 56.0;

    /// <summary>
    /// Necessary large-hole area (cm2) for a drilled length, blastability and charged-hole
    /// diameter, per Fig. 3.7. Drilled length is clamped to the plotted range of the curve
    /// (48 mm: 2.5-5.0 m, 64 mm: 2.5-8.5 m); check <see cref="IsInPlottedRange"/> first when that
    /// matters. Medium blastability is the mean of Poor and Good (<see cref="MediumBlastabilityNote"/>).
    /// </summary>
    public static double NecessaryLargeHoleAreaCm2(double drilledLengthM, SprBlastability spr, double holeDiameterMm = 48.0)
    {
        (Curve poor, Curve good) = Curves(holeDiameterMm);
        return spr switch
        {
            SprBlastability.Poor => Interpolate(poor.Anchors, drilledLengthM),
            SprBlastability.Good => Interpolate(good.Anchors, drilledLengthM),
            _ => 0.5 * (Interpolate(poor.Anchors, drilledLengthM) + Interpolate(good.Anchors, drilledLengthM))
        };
    }

    /// <summary>True when the drilled length lies inside the plotted range of every curve the
    /// requested blastability reads (both curves for Medium).</summary>
    public static bool IsInPlottedRange(double drilledLengthM, SprBlastability spr, double holeDiameterMm = 48.0)
    {
        (Curve poor, Curve good) = Curves(holeDiameterMm);
        return spr switch
        {
            SprBlastability.Poor => drilledLengthM >= poor.PlottedMin && drilledLengthM <= poor.PlottedMax,
            SprBlastability.Good => drilledLengthM >= good.PlottedMin && drilledLengthM <= good.PlottedMax,
            _ => drilledLengthM >= Math.Max(poor.PlottedMin, good.PlottedMin) && drilledLengthM <= Math.Min(poor.PlottedMax, good.PlottedMax)
        };
    }

    /// <summary>Drilled-length range (m) over which the curve(s) read for this blastability were plotted (Medium: both curves).
    /// Used to redraw Fig. 3.7 in reports; same range test as <see cref="IsInPlottedRange"/>.</summary>
    public static (double Min, double Max) PlottedLengthRangeM(SprBlastability spr, double holeDiameterMm = 48.0)
    {
        (Curve poor, Curve good) = Curves(holeDiameterMm);
        return spr switch
        {
            SprBlastability.Poor => (poor.PlottedMin, poor.PlottedMax),
            SprBlastability.Good => (good.PlottedMin, good.PlottedMax),
            _ => (Math.Max(poor.PlottedMin, good.PlottedMin), Math.Min(poor.PlottedMax, good.PlottedMax))
        };
    }

    /// <summary>The large-hole diameters that Fig. 3.7 gives a count column for.</summary>
    public static IReadOnlyList<double> LargeHoleDiametersMm { get; } = [76.0, 102.0, 127.0];

    /// <summary>
    /// Number of large holes of the given diameter needed to reach the area, as read on the count
    /// columns of Fig. 3.7. The columns are drawn at n x pi d^2 / 4 (the tick marks match that to
    /// within 1 cm2), so the count is the smallest n whose total area is at least the necessary area.
    /// Worked example sec. 6.12: 210 cm2 with 127 mm holes gives 2.
    /// </summary>
    public static int LargeHoleCount(double necessaryAreaCm2, double largeHoleDiameterMm)
    {
#pragma warning disable CA1512 // keep the explicit test: ThrowIfNegativeOrZero treats a NaN by its sign bit, "<= 0" lets NaN through as before
        if (largeHoleDiameterMm <= 0) throw new ArgumentOutOfRangeException(nameof(largeHoleDiameterMm));
#pragma warning restore CA1512
        if (necessaryAreaCm2 <= 0) return 0;
        double single = LargeHoleAreaCm2(largeHoleDiameterMm);
        return (int)Math.Ceiling(necessaryAreaCm2 / single - 1e-9);
    }

    /// <summary>Area of one large hole, cm2.</summary>
    public static double LargeHoleAreaCm2(double largeHoleDiameterMm) =>
        Math.PI * Math.Pow(largeHoleDiameterMm / 10.0, 2) / 4.0;

    private static (Curve Poor, Curve Good) Curves(double holeDiameterMm) =>
        Uses64mmCurves(holeDiameterMm) ? (s_64Poor, s_64Good) : (s_48Poor, s_48Good);

    internal static double Interpolate((double X, double Y)[] anchors, double x)
    {
        if (x <= anchors[0].X) return anchors[0].Y;
        if (x >= anchors[^1].X) return anchors[^1].Y;
        for (int i = 1; i < anchors.Length; i++)
        {
            if (x <= anchors[i].X)
            {
                double t = (x - anchors[i - 1].X) / (anchors[i].X - anchors[i - 1].X);
                return anchors[i - 1].Y + t * (anchors[i].Y - anchors[i - 1].Y);
            }
        }
        return anchors[^1].Y;
    }
}
