using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Engine;

/// <summary>
/// Published rules for a parallel-hole (cylinder) cut whose uncharged relief holes are drilled with
/// the same bit as the charged holes - the cut used where no reamer bit for large relief holes is
/// available (common on Nepali sites with 38-51 mm jackleg or jumbo bits).
///
/// Sources (all from Langefors &amp; Kihlstrom, The Modern Technique of Rock Blasting, 3rd ed. 1978,
/// ch. 8 "Parallel hole cuts", unless noted):
///  - Several relief holes act as one opening of equivalent diameter D = d*sqrt(n)
///    (Jimeno et al. 1995 ch. 22; Persson, Holmberg &amp; Lee 1994). Cross-check: Langefors Table 8:4
///    gives about the same 95 % drill depth for 2 x 57 mm as for one 75 mm hole and for 2 x 75 mm as
///    for one 110 mm hole, i.e. D = d*sqrt(2) within 7 %.
///  - Drill depth for 95 % relative advance, four-section cylinder cut, normal drilling deviation:
///    Langefors Table 8:4 (DepthFor95PercentAdvance).
///  - Fig. 8:5: centre distance a &lt; 1.5 phi clean-blasts the opening; 1.5-2.1 phi only breaks;
///    beyond 2.1 phi the rock deforms plastically (the cut "freezes").
///  - Eq. in 8.1a: l = 1.5e-3 (a/phi)^1.5 (a - phi/2) kg/m of LFB dynamite for d = 33 mm, a and phi in
///    mm; the charge grows about in proportion to the charged-hole diameter (8.1e, Table 8:1).
///  - 8.2b: in burn cuts with same-size holes the holes nearest the opening are NOT fully loaded:
///    25 mm cartridges loosely piled, 0.65-0.70 kg dynamite per metre; 8.2: no bottom charge in the
///    6-8 holes nearest the empty holes.
///  - 8.1c flash-over (sympathetic detonation) distance, NG dynamite in granite: 0.3 kg/m - 10 cm,
///    0.7 kg/m - 20 cm, 1.0 kg/m - 25 cm; harder to avoid with small empty holes.
///  - 8.1g ignition: each cut hole on its own delay, nearest holes first, opposite holes in
///    succession; MS and ordinary intervals both work; instantaneous/first detonators near the collar.
///  - Table 8:5: classic burn cuts with 30-38 mm same-size holes reach only about 2.0-2.2 m drill depth
///    at 90 % advance (shown as a cross-check, the cylinder-cut layout is what this engine builds).
/// </summary>
public static class SmallReliefCutRules
{
    public const string Source = "Langefors & Kihlstrom 1978, The Modern Technique of Rock Blasting, ch. 8";
    public const string EquivalentDiameterSource = "Jimeno et al. 1995 ch. 22; Persson, Holmberg & Lee 1994; cross-checked against Langefors & Kihlstrom 1978 Table 8:4";

    /// <summary>Fewest relief holes: one same-size hole gives no usable opening (Langefors Table 8:1 starts at phi = 50 mm).</summary>
    public const int MinReliefHoles = 2;

    /// <summary>Most relief holes the layout places (centre + a ring of 8). A project layout limit, not a published constant.</summary>
    public const int MaxReliefHoles = 9;

    /// <summary>Langefors 8.2b: light load for the holes nearest the opening in a same-size burn cut, kg/m LFB dynamite (upper end of 0.65-0.70).</summary>
    public const double LightLoadCeilingDynamiteKgPerM = 0.70;

    /// <summary>Weight strength of ANFO relative to LFB dynamite, s = 0.84 (Langefors &amp; Kihlstrom 1978; Holmberg 1982).</summary>
    public const double AnfoStrengthRelativeToLfb = 0.84;

    /// <summary>Langefors Fig. 8:5 clean-blast limit, a / phi.</summary>
    public const double CleanBlastRatio = 1.5;

    /// <summary>Langefors Fig. 8:5 plastic-deformation limit, a / phi.</summary>
    public const double PlasticDeformationRatio = 2.1;

    // Langefors Table 8:4, four-section cylinder cut column: empty-hole diameter (mm) -> drilled
    // depth (m) giving 95 % relative advance at the drilling deviation of Table 8:2.
    private static readonly (double PhiMm, double DepthM)[] FourSectionDepth =
    [
        (75, 2.5), (83, 2.7), (100, 3.2), (110, 3.4), (125, 3.8), (150, 4.4), (200, 5.4)
    ];

    /// <summary>Equivalent opening diameter of n relief holes of diameter d (m).</summary>
    public static double EquivalentDiameterM(double reliefDiameterMm, int count) =>
        reliefDiameterMm / 1000.0 * Math.Sqrt(Math.Max(1, count));

    /// <summary>Holmberg drill-depth relation L = 0.15 + 34.1 D - 39.4 D^2 (D in m), as used by the NTNU engine.</summary>
    public static double HolmbergDepthM(double equivalentDiameterM) =>
        0.15 + 34.1 * equivalentDiameterM - 39.4 * equivalentDiameterM * equivalentDiameterM;

    /// <summary>
    /// Langefors Table 8:4 (four-section column) drill depth for 95 % advance, linearly interpolated in
    /// the equivalent diameter. Below 75 mm the depth is scaled in proportion to the diameter, which is
    /// what the Table 8:3 caption states ("the advance is proportional to the diameter of the empty hole").
    /// </summary>
    public static double DepthFor95PercentAdvance(double equivalentDiameterMm)
    {
        double phi = Math.Max(1.0, equivalentDiameterMm);
        if (phi <= FourSectionDepth[0].PhiMm) return FourSectionDepth[0].DepthM * phi / FourSectionDepth[0].PhiMm;
        for (int i = 1; i < FourSectionDepth.Length; i++)
        {
            (double p0, double d0) = FourSectionDepth[i - 1];
            (double p1, double d1) = FourSectionDepth[i];
            if (phi <= p1) return d0 + (d1 - d0) * (phi - p0) / (p1 - p0);
        }
        (double pl, double dl) = FourSectionDepth[^1];
        return dl * phi / pl;
    }

    /// <summary>
    /// Relief-hole counts the automatic choice uses. With same-size holes the collars of the first
    /// cut holes must keep the drillability floor to every relief hole; only these layouts (a ring of 4,
    /// a centre hole with a ring of 4, 6 or 8) leave the four first-quadrangle corners between relief
    /// holes, so the first holes stand within the Langefors breakage band (a &lt; 2.1 phi, Fig. 8:5) with
    /// the default 45 mm bit and 3 cm collaring error. Two or three same-size holes put them at
    /// about 2.1 phi (measured by the ENG-42 probe). Project layout rule, not a published constant;
    /// an engineer-forced count of 2-9 is still built.
    /// </summary>
    public static readonly int[] PreferredCounts = [4, 5, 7, 9];

    /// <summary>
    /// Smallest preferred relief-hole count whose equivalent opening lets both the Holmberg relation
    /// and Langefors Table 8:4 reach the requested drill depth. Returns MaxReliefHoles when even that is
    /// not enough (the engine then shortens the round and says so).
    /// </summary>
    public static int RequiredReliefHoleCount(double requestedDrillDepthM, double reliefDiameterMm)
    {
        foreach (int n in PreferredCounts)
        {
            double dEq = EquivalentDiameterM(reliefDiameterMm, n);
            if (Math.Min(HolmbergDepthM(dEq), DepthFor95PercentAdvance(dEq * 1000.0)) >= requestedDrillDepthM - 1e-9) return n;
        }
        return MaxReliefHoles;
    }

    /// <summary>
    /// Relief-hole positions about the cut centre (m). Holes sit at least one pitch apart: 2-4 holes on a
    /// ring, 5-9 holes as a centre hole plus a ring. The ring is turned so its holes stand as far as
    /// possible from the four diagonals, where the first-quadrangle corner holes are drilled; that
    /// lets the first holes stand closest to the opening (a near 1.5 phi, Langefors Fig. 8:5).
    /// </summary>
    public static List<(double X, double Y)> ReliefLayout(int count, double pitch)
    {
        int n = Math.Clamp(count, 1, MaxReliefHoles);
        if (n == 1) return [(0, 0)];
        bool centreHole = n >= 5;
        int ring = centreHole ? n - 1 : n;
        double chordRadius = pitch / (2.0 * Math.Sin(Math.PI / ring));
        double radius = centreHole ? Math.Max(pitch, chordRadius) : chordRadius;
        double step = 2.0 * Math.PI / ring;

        // Best ring rotation: maximise the smallest angle between a ring hole and a diagonal.
        double bestOffset = 0, bestGap = -1;
        for (int k = 0; k < 360; k++)
        {
            double offset = step * k / 360.0;
            double gap = double.MaxValue;
            for (int i = 0; i < ring; i++)
            {
                double angle = offset + step * i;
                double toDiagonal = Math.Abs(((angle - Math.PI / 4.0) % (Math.PI / 2.0) + Math.PI / 2.0) % (Math.PI / 2.0));
                gap = Math.Min(gap, Math.Min(toDiagonal, Math.PI / 2.0 - toDiagonal));
            }
            if (gap > bestGap + 1e-12) { bestGap = gap; bestOffset = offset; }
        }

        List<(double X, double Y)> points = centreHole ? [(0, 0)] : [];
        for (int i = 0; i < ring; i++)
        {
            double angle = bestOffset + step * i;
            double x = radius * Math.Cos(angle), y = radius * Math.Sin(angle);
            points.Add((Math.Abs(x) < 1e-12 ? 0 : x, Math.Abs(y) < 1e-12 ? 0 : y));
        }
        return points;
    }

    /// <summary>Langefors 8.1a charge concentration (kg/m LFB dynamite) to break from a hole at centre distance a to an opening of diameter phi, scaled from d = 33 mm in proportion to the charged-hole diameter.</summary>
    public static double RequiredChargeDynamiteKgPerM(double centreDistanceMm, double openingDiameterMm, double chargedHoleDiameterMm)
    {
        double a = Math.Max(0.0, centreDistanceMm);
        double phi = Math.Max(1.0, openingDiameterMm);
        double l33 = 1.5e-3 * Math.Pow(a / phi, 1.5) * Math.Max(0.0, a - phi / 2.0);
        return l33 * Math.Max(1.0, chargedHoleDiameterMm) / 33.0;
    }

    /// <summary>Langefors 8.1c flash-over distance (m) for a charge concentration in kg/m LFB dynamite; linear between the three published points, flat below 0.3 kg/m, proportional to the 1.0 kg/m value above it.</summary>
    public static double FlashOverDistanceM(double dynamiteKgPerM)
    {
        double q = Math.Max(0.0, dynamiteKgPerM);
        if (q <= 0.3) return 0.10;
        if (q <= 0.7) return 0.10 + (q - 0.3) / 0.4 * 0.10;
        if (q <= 1.0) return 0.20 + (q - 0.7) / 0.3 * 0.05;
        return 0.25 * q;
    }

    /// <summary>Converts a charge concentration of an explosive with ANFO-relative weight strength sAnfo to LFB-dynamite equivalent kg/m.</summary>
    public static double DynamiteEquivalent(double kgPerM, double sAnfo) =>
        kgPerM * Math.Max(0.05, sAnfo) * AnfoStrengthRelativeToLfb;

    /// <summary>
    /// Adds the same-size relief-hole checks to a finished design: first holes loaded below the
    /// Langefors breaking charge (W138) or above the light-load ceiling (W143), flash-over between
    /// neighbouring charged cut holes (W144) and the plastic-deformation band of the first quadrangle (W137).
    /// </summary>
    internal static void AddChecks(BlastDesign design, DesignInput input, double qCutKgPerM, double sAnfo,
        double equivalentDiameterM, double firstBurdenM, double deviationM, List<DesignTraceEntry> trace)
    {
        double dynamiteEq = DynamiteEquivalent(qCutKgPerM, sAnfo);
        double lRequired = RequiredChargeDynamiteKgPerM(firstBurdenM * 1000.0, equivalentDiameterM * 1000.0, input.HoleDiameter);
        trace.Add(new("Same-size relief cut: Langefors charge for the first holes", Math.Round(lRequired, 2), "kg/m (LFB dynamite)",
            $"l = 1.5e-3*(a/phi)^1.5*(a - phi/2)*d/33 with a = B1 = {firstBurdenM * 1000.0:F0} mm, phi = D = {equivalentDiameterM * 1000.0:F0} mm, d = {input.HoleDiameter:F0} mm; loaded {qCutKgPerM:F2} kg/m = {dynamiteEq:F2} kg/m dynamite-equivalent",
            Source + " sec. 8.1a, 8.1e, Table 8:1"));
        if (dynamiteEq + 1e-9 < lRequired)
        {
            design.Warnings.Add(new("W138", WarningSeverity.Warning,
                $"First cut holes are loaded at {dynamiteEq:F2} kg/m dynamite-equivalent, below the {lRequired:F2} kg/m Langefors needs to break to the relief opening at this distance.",
                "Use a stronger or larger cartridge in the first cut holes, add relief holes so the first holes can stand closer, or shorten the round (Langefors & Kihlstrom 1978 sec. 8.1a, Fig. 8:4)."));
        }
        else if (dynamiteEq > LightLoadCeilingDynamiteKgPerM + 1e-9)
        {
            design.Warnings.Add(new("W143", WarningSeverity.Warning,
                $"First cut holes are loaded at {dynamiteEq:F2} kg/m dynamite-equivalent; with same-size relief holes Langefors loads them lightly (0.65-0.70 kg/m, about {lRequired:F2} kg/m needed here).",
                "Load the 4-8 holes nearest the relief holes with smaller cartridges loosely piled and no bottom charge. Heavier charges freeze ('burn') the opening and shorten the pull (Langefors & Kihlstrom 1978 sec. 8.1b, 8.2b)."));
        }

        List<BlastHole> cut = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut).ToList();
        double nearest = double.MaxValue;
        for (int i = 0; i < cut.Count; i++)
        {
            for (int j = i + 1; j < cut.Count; j++)
            {
                nearest = Math.Min(nearest, Math.Sqrt(Math.Pow(cut[i].X - cut[j].X, 2) + Math.Pow(cut[i].Y - cut[j].Y, 2)));
            }
        }
        if (nearest < double.MaxValue)
        {
            double flash = FlashOverDistanceM(dynamiteEq);
            double worst = Math.Max(0.0, nearest - deviationM);
            trace.Add(new("Same-size relief cut: flash-over distance", Math.Round(flash, 3), "m",
                $"Langefors 8.1c (NG dynamite, granite) at {dynamiteEq:F2} kg/m against the nearest charged cut holes, {nearest:F3} m apart at the collar (information: {worst:F3} m at the bottom if one hole deviates the full E_p = {deviationM:F3} m; Langefors notes flash-over is hard to avoid in small-hole cuts with normal deviation). Modern emulsions are less sensitive than NG dynamite, so this is a conservative check",
                Source + " sec. 8.1c"));
            if (nearest < flash)
            {
                design.Warnings.Add(new("W144", WarningSeverity.Warning,
                    $"Neighbouring cut holes are only {nearest:F2} m apart, inside the {flash:F2} m flash-over distance for this charge.",
                    "Use a less sensitive explosive or lighter charge in the cut, improve drilling accuracy, or shorten the round (Langefors & Kihlstrom 1978 sec. 8.1c)."));
            }
        }

        double ratio = equivalentDiameterM > 0 ? firstBurdenM / equivalentDiameterM : 0;
        double bottomRatio = equivalentDiameterM > 0 ? (firstBurdenM + deviationM) / equivalentDiameterM : 0;
        string band = ratio <= CleanBlastRatio ? "clean-blasted" : ratio <= PlasticDeformationRatio ? "breakage" : "plastic deformation";
        trace.Add(new("Same-size relief cut: first burden / opening", Math.Round(ratio, 2), "a/phi",
            $"B1/D = {ratio:F2} at the collar -> {band} (information: (B1 + E_p)/D = {bottomRatio:F2} if the hole deviates the full E_p at the bottom; Fig. 8:5: < 1.5 clean-blasted, 1.5-2.1 breakage, > 2.1 plastic deformation)",
            Source + " Fig. 8:5"));
        if (ratio > PlasticDeformationRatio)
        {
            design.Warnings.Add(new("W137", WarningSeverity.Warning,
                $"The first cut holes stand {ratio:F1} relief-opening diameters from the opening, beyond the 2.1 limit where the rock deforms instead of breaking.",
                "Add relief holes, improve drilling accuracy (collaring and alignment), or shorten the round (Langefors & Kihlstrom 1978 Fig. 8:5)."));
        }
    }
}
