namespace NepalBlastDesigner.Core;

/// <summary>
/// NTNU guiding burden, spacing and stoping area at the standard drill length of 5 m, by blastability
/// class, for the 45, 48 and 64 mm hole rows, plus the diameter interpolation (ENG-16 part 2).
///
/// Sources:
///  - 45 mm: Sh. Zare, A. Bruland, "Comparison of tunnel blast design models", Tunnelling and
///    Underground Space Technology 21 (2006) 533-541, Table 2 (reproduces NTNU 2A-05, 2006, Table 2);
///    digitization verified against the printed table 2026-07-06 and 2026-09-04 (DEF-3).
///  - 48 mm: NTNU 2A-05 "Drill and Blast Tunnelling - Blast Design", Table 3.2, PDF p.41 (printed
///    p.38); verified from the PDF by the owner (ENG-16 part 2).
///  - 64 mm: NTNU 2A-05 Table 3.3, PDF p.41; equals the earlier Zare &amp; Bruland Table 2 64 mm row.
///
/// Rules (ENG-16 part 2):
///  - Hole diameter is interpolated linearly between the 45, 48 and 64 mm rows; outside 45-64 mm the
///    value is clamped to the nearest row and the engine traces a warning (<see cref="IsDiameterOutsideTables"/>).
///  - The tables give Good and Poor. Medium = midpoint of Good and Poor (engineering interpolation;
///    the tables do not tabulate Medium).
///  - Contour burden and spacing are printed as intervals. They are interpolated linearly by face
///    cross-section from the low end at 20 m2 to the high end at 120 m2, clamped outside (2A-05 sec. 3.46).
///    A caller that does not know the face area gets 70 m2 = the interval midpoint.
///  - Stoping is tabulated as the area Fs = S x B with S/B = 1.2: B = sqrt(Fs / 1.2), S = 1.2 B.
///  - For drill lengths other than 5 m the engine scales B and S by 1/sqrt(kbl), kbl from
///    <see cref="NtnuDrillHoleCountCatalog.Kbl"/> (Fig. 3.10/3.11 inset); that is not done here.
/// </summary>
public static class NtnuBurdenSpacingCatalog
{
    // -------------------------------------------------------------------------
    // Source citations
    // -------------------------------------------------------------------------

    public const string PrimaryCitation =
        "NTNU 2A-05 Table 3.2 (48 mm) and Table 3.3 (64 mm) (PDF p.41, printed p.38); Zare & Bruland 2006 Table 2 " +
        "(45 mm; reproduces NTNU 2A-05, 2006, Table 2), Tunnelling and Underground Space Technology 21 (2006) 533-541; " +
        "linear interpolation in hole diameter between the rows, Medium = midpoint of Good and Poor (engineering interpolation)";

    public const string ContourAreaCitation =
        "NTNU 2A-05 sec. 3.46: contour burden and spacing are tabulated as intervals; linear interpolation by face cross-section " +
        "from the low end at 20 m2 to the high end at 120 m2, clamped (engineering interpolation)";

    // -------------------------------------------------------------------------
    // Parameters of the interpolation
    // -------------------------------------------------------------------------

    public const double MinTableDiameterMm = 45.0;
    public const double MaxTableDiameterMm = 64.0;
    public const double ContourLowAreaM2 = 20.0;
    public const double ContourHighAreaM2 = 120.0;
    /// <summary>Face area assumed when the caller passes none: 70 m2 is the midpoint of 20 and 120 m2.</summary>
    public const double ContourDefaultAreaM2 = 70.0;
    /// <summary>S/B of the stoping (easer) zone in Tables 3.2/3.3.</summary>
    public const double StopingSpacingToBurden = 1.2;

    /// <summary>True when the hole diameter lies outside the tabulated 45-64 mm range (values are clamped).</summary>
    public static bool IsDiameterOutsideTables(double diameterMm) =>
        diameterMm < MinTableDiameterMm || diameterMm > MaxTableDiameterMm;

    /// <summary>Fraction 0..1 of the contour interval: 0 = low end (20 m2 and below), 1 = high end (120 m2 and above).</summary>
    public static double ContourIntervalFraction(double faceAreaM2)
    {
        double a = double.IsNaN(faceAreaM2) ? ContourDefaultAreaM2 : faceAreaM2;
        return Math.Clamp((a - ContourLowAreaM2) / (ContourHighAreaM2 - ContourLowAreaM2), 0.0, 1.0);
    }

    // -------------------------------------------------------------------------
    // The tables (5 m drill length). Interval = (low, high); single printed figures use low == high.
    // -------------------------------------------------------------------------

    private readonly record struct Interval(double Lo, double Hi)
    {
        public static implicit operator Interval(double v) => new(v, v);
        public double At(double t) => Lo + t * (Hi - Lo);
    }

    /// <summary>One Good/Poor column of one table row.</summary>
    private sealed record Column(
        Interval ContourB, Interval ContourS, Interval LifterB, Interval LifterS,
        Interval RowNearB, Interval RowNearS, double Fs);

    private sealed record TableRow(double DiameterMm, Column Good, Column Poor);

    private static readonly TableRow[] s_rows =
    [
        // 45 mm: Zare & Bruland 2006 Table 2
        new(45.0,
            Good: new(new(0.8, 1.0), new(0.7, 1.0), 1.0, 1.0, 1.0, 1.1, 1.6),
            Poor: new(new(0.7, 0.9), new(0.6, 0.9), 0.8, 0.8, 0.9, 1.0, 1.2)),
        // 48 mm: NTNU 2A-05 Table 3.2 (PDF p.41, printed p.38)
        new(48.0,
            Good: new(new(0.8, 1.0), new(0.7, 1.0), 1.0, 1.0, 1.0, 1.1, 1.8),
            Poor: new(new(0.7, 0.9), new(0.6, 0.9), 0.8, 0.8, 0.9, 1.0, 1.3)),
        // 64 mm: NTNU 2A-05 Table 3.3 (PDF p.41); equals Zare & Bruland 2006 Table 2, 64 mm row
        new(64.0,
            Good: new(new(1.0, 1.2), new(0.9, 1.2), 1.3, 1.3, 1.3, 1.4, 2.6),
            Poor: new(new(0.9, 1.1), new(0.8, 1.0), 1.1, 1.1, 1.1, 1.2, 1.8)),
    ];

    /// <summary>Evaluates a column quantity per row, then interpolates in diameter (clamped to 45-64 mm).</summary>
    private static double ByDiameter(double diameterMm, Func<TableRow, double> value)
    {
        double d = Math.Clamp(diameterMm, MinTableDiameterMm, MaxTableDiameterMm);
        for (int i = 1; i < s_rows.Length; i++)
        {
            if (d <= s_rows[i].DiameterMm)
            {
                TableRow a = s_rows[i - 1], b = s_rows[i];
                double t = (d - a.DiameterMm) / (b.DiameterMm - a.DiameterMm);
                return value(a) + t * (value(b) - value(a));
            }
        }
        return value(s_rows[^1]);
    }

    /// <summary>Good, Poor or the midpoint of both (Medium) of a per-column quantity.</summary>
    private static double ByBlastability(TableRow row, SprBlastability blastability, Func<Column, double> value) =>
        blastability switch
        {
            SprBlastability.Good => value(row.Good),
            SprBlastability.Poor => value(row.Poor),
            _ => 0.5 * (value(row.Good) + value(row.Poor))
        };

    private static double Pick(double diameterMm, SprBlastability blastability, Func<Column, double> value) =>
        ByDiameter(diameterMm, row => ByBlastability(row, blastability, value));

    // -------------------------------------------------------------------------
    // Burden, spacing and stoping area at L = 5 m
    // -------------------------------------------------------------------------

    /// <summary>
    /// Guiding burden (m) for the hole type, diameter and blastability at the standard 5 m drill length.
    /// Contour: interval interpolated by <paramref name="faceAreaM2"/> (NaN = 70 m2 = midpoint).
    /// Row nearest contour is HoleGroupType.Auxiliary, invert is HoleGroupType.Lifter. Cut and Empty
    /// holes are not parameterized by burden/spacing in the tables (NaN).
    /// </summary>
    public static double BurdenAt5m(HoleGroupType group, double diameterMm, SprBlastability blastability, double faceAreaM2 = double.NaN)
    {
        double t = ContourIntervalFraction(faceAreaM2);
        return group switch
        {
            HoleGroupType.Contour => Pick(diameterMm, blastability, c => c.ContourB.At(t)),
            HoleGroupType.Lifter => Pick(diameterMm, blastability, c => c.LifterB.At(0)),
            HoleGroupType.Auxiliary => Pick(diameterMm, blastability, c => c.RowNearB.At(0)),
            HoleGroupType.Stoping => Math.Sqrt(StopingAreaAt5m(diameterMm, blastability) / StopingSpacingToBurden),
            _ => double.NaN
        };
    }

    /// <summary>
    /// Guiding spacing (m) at 5 m drill length. Stoping is S = 1.2 B (the tables give Fs and S/B = 1.2).
    /// See <see cref="BurdenAt5m"/> for the other conventions.
    /// </summary>
    public static double SpacingAt5m(HoleGroupType group, double diameterMm, SprBlastability blastability, double faceAreaM2 = double.NaN)
    {
        double t = ContourIntervalFraction(faceAreaM2);
        return group switch
        {
            HoleGroupType.Contour => Pick(diameterMm, blastability, c => c.ContourS.At(t)),
            HoleGroupType.Lifter => Pick(diameterMm, blastability, c => c.LifterS.At(0)),
            HoleGroupType.Auxiliary => Pick(diameterMm, blastability, c => c.RowNearS.At(0)),
            HoleGroupType.Stoping => StopingSpacingToBurden * BurdenAt5m(HoleGroupType.Stoping, diameterMm, blastability),
            _ => double.NaN
        };
    }

    /// <summary>Guiding stoping area Fs = S x B (m2) at 5 m drill length.</summary>
    public static double StopingAreaAt5m(double diameterMm, SprBlastability blastability) =>
        Pick(diameterMm, blastability, c => c.Fs);

    // -------------------------------------------------------------------------
    // Uncharged length (stem) — Zare 2006 sec. 2.3
    // -------------------------------------------------------------------------

    /// <summary>
    /// Returns the uncharged (stemming) length as a fraction of drill hole length.
    /// Cut and lifter holes: UL = 0.1 L. All other holes: UL = 0.3 L.
    /// Source: Zare & Bruland 2006, Section 2.3.
    /// </summary>
    public static double UnchargedFraction(HoleGroupType group) =>
        group is HoleGroupType.Cut or HoleGroupType.Lifter ? 0.10 : 0.30;

    // -------------------------------------------------------------------------
    // Table 1 — distance from empty hole to nearest charged hole
    // -------------------------------------------------------------------------

    /// <summary>
    /// Returns the guiding distance from the empty hole to the nearest charged hole
    /// as a multiplier of the empty hole diameter dg.
    /// 45 mm charged holes: 1.5–2.0 × dg (midpoint 1.75).
    /// 64 mm charged holes: 2.0–2.5 × dg (midpoint 2.25).
    /// Source: NTNU 2A-05 (1995) Table 1, cited in Zare & Bruland 2006 Table 1.
    /// </summary>
    public static double EmptyHoleDistanceMultiplier(double chargedHoleDiameterMm) =>
        chargedHoleDiameterMm <= 52.0 ? 1.75 : 2.25;

}
