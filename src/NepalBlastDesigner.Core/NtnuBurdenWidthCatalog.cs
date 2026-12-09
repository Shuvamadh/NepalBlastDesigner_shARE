namespace NepalBlastDesigner.Core;

/// <summary>
/// ENG-22: digitized NTNU 2A-05 "Drill and Blast Tunnelling - Blast Design" Fig. 3.8, guiding burden V
/// for the cut holes versus the basic width Wb of the existing opening, by Poor and Good blastability.
/// 2A-05 sec. 3.2 ("Other Cut Holes"): the burden V is set in relation to the basic width Wb of the
/// established opening (the width of the opening perpendicular to the direction of blasting).
///
/// Source: NTNU 2A-05 Fig. 3.8, sec. 3.2, PDF p.31 (printed page 28). Pixel scan at 300 dpi, axes
/// calibrated from the tick-label positions, reading error about +/- 0.01 m. Plotted range 0.10-1.30 m.
/// </summary>
public static class NtnuBurdenWidthCatalog
{
    public const string Fig38Citation =
        "NTNU 2A-05 Fig. 3.8 - guiding burden as function of basic width of existing opening; sec. 3.2 'Other Cut Holes', PDF p.31";

    public const string DigitizationMethod =
        "Fig 3.8 digitized 2026-12-08 by pixel scan at 300 dpi, axes calibrated from the tick-label positions; " +
        "reading error about +/- 0.01 m; anchors every 0.10 m between 0.20 and 1.20 m, plus 0.15 and 1.25 m; " +
        "the 0.10 m and 1.30 m ends are linear extrapolations of the end slopes (engineering approximation)";

    public const string MediumBlastabilityNote =
        "Medium blastability = mean of the Poor and Good curves - engineering interpolation, Fig. 3.8 shows Poor/Good only";

    public const string AccuracyNote =
        "Worked example 2A-05 sec. 6.12 (Poor): Wb 0.42 m reads 0.30 m (book 0.30), Wb 0.72 m reads 0.465 m (book 0.45), " +
        "Wb 0.57 m reads 0.389 m (book 0.40, then reduced to 0.30 by the expansion control)";

    /// <summary>The book reads the figure to about 0.05 m (0.40, 0.30, 0.45 in sec. 6.12); the engine rounds to this step.</summary>
    public const double ReadingStepM = 0.05;

    /// <summary>Lower end of the plotted basic-width range, m.</summary>
    public const double PlottedMinWidthM = 0.10;

    /// <summary>Upper end of the plotted basic-width range, m.</summary>
    public const double PlottedMaxWidthM = 1.30;

    private static readonly (double X, double Y)[] s_poor =
    [
        (0.10, 0.135), (0.15, 0.163), (0.20, 0.191), (0.30, 0.247), (0.40, 0.300), (0.50, 0.353), (0.60, 0.404),
        (0.70, 0.455), (0.80, 0.505), (0.90, 0.553), (1.00, 0.600), (1.10, 0.647), (1.20, 0.693), (1.25, 0.716),
        (1.30, 0.739)
    ];

    private static readonly (double X, double Y)[] s_good =
    [
        (0.10, 0.145), (0.15, 0.178), (0.20, 0.211), (0.30, 0.276), (0.40, 0.340), (0.50, 0.405), (0.60, 0.468),
        (0.70, 0.529), (0.80, 0.589), (0.90, 0.641), (1.00, 0.694), (1.10, 0.747), (1.20, 0.799), (1.25, 0.822),
        (1.30, 0.845)
    ];

    /// <summary>True when the basic width lies inside the plotted range 0.10-1.30 m.</summary>
    public static bool IsInPlottedRange(double basicWidthM) =>
        basicWidthM >= PlottedMinWidthM && basicWidthM <= PlottedMaxWidthM;

    /// <summary>
    /// Guiding burden V (m) for a basic width, per Fig. 3.8, unrounded. A width outside 0.10-1.30 m is
    /// clamped to the plotted ends (check <see cref="IsInPlottedRange"/> when that matters). Medium
    /// blastability is the mean of Poor and Good (<see cref="MediumBlastabilityNote"/>).
    /// </summary>
    public static double BurdenM(double basicWidthM, SprBlastability spr) => spr switch
    {
        SprBlastability.Poor => Interpolate(s_poor, basicWidthM),
        SprBlastability.Good => Interpolate(s_good, basicWidthM),
        _ => 0.5 * (Interpolate(s_poor, basicWidthM) + Interpolate(s_good, basicWidthM))
    };

    /// <summary>The Fig. 3.8 burden rounded to the book's reading step of 0.05 m.</summary>
    public static double BurdenReadM(double basicWidthM, SprBlastability spr) =>
        Math.Round(BurdenM(basicWidthM, spr) / ReadingStepM, MidpointRounding.AwayFromZero) * ReadingStepM;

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
