namespace NepalBlastDesigner.Core;

/// <summary>
/// Digitized NTNU 2A-05 "Drill and Blast Tunnelling - Blast Design" necessary-charging
/// envelopes: Fig. 4.1 (48 mm holes, parallel cut, CARTRIDGED explosives, 5.0 m drilled
/// round), Fig. 4.2 (48 mm, ANFO) and Fig. 4.3 (64 mm, ANFO), each with their main (necessary charging kg/sm3 vs.
/// cross-section m2, by Poor/Good blastability) and inset (kbl charging factor vs. drilled
/// length m, by Low/High skill level) curves.
///
/// Source: NTNU 2A-05, PDF p.49 = Fig. 4.1, PDF p.50 = Fig. 4.2 (file
/// "Blast Design Refrences\Blast NTNU\2A-05 DRILL AND BLAST TUNNELLING Blast Design.pdf").
///
/// Digitization method: pixel-space tracing of the published raster curves with a
/// least-squares axis calibration fit (ntnu41_extractor.py); reported fit residuals are
/// x&lt;=0.127 m2, y&lt;=0.0024 kg/sm3 (Fig. 4.1) and x&lt;=0.129 m2, y&lt;=0.0016 kg/sm3 (Fig. 4.2),
/// with per-point axis-fit error claimed &lt;=0.003 kg/sm3 on the main curves.
///
/// Validated against the PDF's own worked example, p.64 (30 m2 cross-section, Poor
/// blastability, cartridged explosive): the text states Fig. 4.1 gives 1.8 kg/sm3; this
/// catalog's digitized value at 30 m2/Poor/cartridged is 1.778 kg/sm3, i.e. within the
/// claimed axis-fit tolerance once the PDF's one-decimal rounding of "1.8" is accounted for.
/// </summary>
public static class NtnuNecessaryChargingCatalog
{
    // -------------------------------------------------------------------------
    // Citations (per task: figure number, PDF page, digitization method, accuracy)
    // -------------------------------------------------------------------------

    public const string Fig41Citation =
        "NTNU 2A-05 Fig. 4.1 - 48 mm holes, parallel cut, CARTRIDGED explosives, 5.0 m drilled round; PDF p.49";

    public const string Fig42Citation =
        "NTNU 2A-05 Fig. 4.2 - 48 mm holes, parallel cut, ANFO; PDF p.50";

    public const string Fig43Citation =
        "NTNU 2A-05 Fig. 4.3 - 64 mm holes, parallel cut, ANFO, 5.0 m drilled round; PDF p.51";

    public const string Fig43DigitizationMethod =
        "Fig 4.3 digitized 2026-09-27 from the PDF's own vector paths (Bezier curves sampled directly; the figure's " +
        "text labels are font-encoded glyphs, so axes were calibrated on the major gridlines read against a 130 dpi " +
        "render: 13.87 pt = 5 m2, 13.96 pt = 0.1 kg/sm3; inset 55.42 pt = 1 m, 27.93 pt = 0.05 kbl); gridline " +
        "calibration error <0.2 pt = <0.1 m2 / <0.002 kg/sm3";

    public const string DigitizationMethod =
        "Pixel-space curve trace of the published raster figure with least-squares axis calibration " +
        "(ntnu41_extractor.py / ntnu_fig41_42_digitized.txt); fit residual x<=0.127 m2, y<=0.0024 kg/sm3 (Fig 4.1), " +
        "x<=0.129 m2, y<=0.0016 kg/sm3 (Fig 4.2)";

    public const string AccuracyNote =
        "Validated against the PDF worked example p.64 (30 m2, Poor blastability, cartridged): PDF text states " +
        "1.8 kg/sm3, digitized catalog gives 1.778 kg/sm3 - axis-fit error <=0.003 kg/sm3 as claimed by the digitizer, " +
        "consistent with the PDF's one-decimal rounding of its stated value";

    // -------------------------------------------------------------------------
    // Curve storage
    // -------------------------------------------------------------------------

    /// <summary>An anchor curve plus the x-range it was actually plotted over in the source figure
    /// (before any endpoint extrapolation/clamping is applied for out-of-range queries).</summary>
    private sealed record Curve((double X, double Y)[] Anchors, double PlottedMin, double PlottedMax);

    // ---- Fig. 4.1 (cartridged) main curves: necessary charging kg/sm3 vs. cross-section m2 ----
    // Raw digitized anchors (page 49 solid_main = Poor, dash_main = Good), plotted x-range from
    // the digitized-file header. 6 m2 and 120 m2 endpoints are added below by ExtendEndpoints
    // (linear extrapolation from the nearest two anchors, clamped to the plotted range).
    private static readonly Curve s_fig41Poor = ExtendEndpoints(
        [(6, 3.620), (8, 3.209), (10, 2.925), (12, 2.719), (15, 2.462), (20, 2.104), (25, 1.903),
         (30, 1.778), (35, 1.675), (40, 1.599), (45, 1.532), (50, 1.479), (60, 1.402), (70, 1.343),
         (80, 1.284), (90, 1.235), (100, 1.189), (110, 1.158)],
        plottedMin: 5.97, plottedMax: 119.87);

    private static readonly Curve s_fig41Good = ExtendEndpoints(
        [(8, 2.905), (10, 2.652), (12, 2.465), (15, 2.240), (20, 1.922), (25, 1.754), (30, 1.651),
         (35, 1.554), (40, 1.480), (45, 1.416), (50, 1.368), (60, 1.276), (70, 1.211), (80, 1.159),
         (90, 1.116), (100, 1.077), (110, 1.053)],
        plottedMin: 6.21, plottedMax: 116.67);

    // ---- Fig. 4.2 (ANFO) main curves ----
    private static readonly Curve s_fig42Poor = ExtendEndpoints(
        [(12, 3.076), (15, 2.834), (20, 2.462), (25, 2.209), (30, 2.030), (35, 1.861), (40, 1.732),
         (45, 1.630), (50, 1.558), (60, 1.472), (70, 1.413), (80, 1.376), (90, 1.339), (100, 1.306),
         (110, 1.275)],
        plottedMin: 10.09, plottedMax: 119.87);

    private static readonly Curve s_fig42Good = ExtendEndpoints(
        [(12, 2.744), (15, 2.482), (20, 2.132), (25, 1.912), (30, 1.754), (35, 1.610), (40, 1.493),
         (45, 1.406), (50, 1.343), (60, 1.266), (70, 1.222), (80, 1.189), (90, 1.156), (100, 1.116),
         (110, 1.082)],
        plottedMin: 10.50, plottedMax: 117.95);

    // ---- Fig. 4.3 (64 mm, ANFO) main curves - vector-path digitization, PDF p.51 ----
    private static readonly Curve s_fig43Poor = ExtendEndpoints(
        [(10, 4.804), (12, 4.364), (15, 3.831), (20, 3.282), (25, 2.906), (30, 2.631), (35, 2.402), (40, 2.217),
         (45, 2.089), (50, 1.999), (60, 1.886), (70, 1.815), (80, 1.763), (90, 1.718), (100, 1.674), (110, 1.634)],
        plottedMin: 9.62, plottedMax: 119.89);

    private static readonly Curve s_fig43Good = ExtendEndpoints(
        [(10, 4.287), (12, 3.802), (15, 3.324), (20, 2.859), (25, 2.551), (30, 2.300), (35, 2.086), (40, 1.924),
         (45, 1.820), (50, 1.739), (60, 1.632), (70, 1.564), (80, 1.513), (90, 1.467), (100, 1.425), (110, 1.387),
         (120, 1.354)],
        plottedMin: 9.87, plottedMax: 120.15);

    // Fig. 4.3 has its own kbl inset (plotted 3.9-6.83 m for Low skill; the thin dotted continuation
    // past 6.83 m is the author's extrapolation and is not used). Low skill, same conservative choice
    // as the 48 mm inset.
    private static readonly (double L, double Kbl)[] s_kbl43LowSkill =
    [
        (3.90, 0.998), (4.00, 0.999), (4.50, 1.009), (5.00, 1.022), (5.50, 1.037), (6.00, 1.055), (6.50, 1.078), (6.83, 1.098)
    ];
    private const double Kbl43PlottedMin = 3.90;
    private const double Kbl43PlottedMax = 6.83;

    /// <summary>Fig. 4.3 (64 mm) applies to ANFO in holes nearer 64 mm than 48 mm (&gt;= 56 mm).
    /// NTNU 2A-05 publishes no 64 mm cartridged figure, so 64 mm cartridged keeps Fig. 4.1.</summary>
    public static bool UsesFig43(double holeDiameterMm, bool anfo) => anfo && holeDiameterMm >= 56.0;

    // ---- Kbl charging inset: kbl vs. drilled length m, by skill level ----
    // Fig. 4.1 and Fig. 4.2 insets are near-identical (both cartridged and ANFO rounds are drilled
    // the same way; the skill-level effect on the necessary-charge cut-yield is not explosive-type
    // dependent), so a single pair of curves (digitized from the Fig. 4.1 / page 49 inset, which
    // matches the Fig. 4.2 / page 50 inset to within ~0.001) is used for both. KblCharging() below
    // takes no anfo parameter for this reason.
    private static readonly (double L, double Kbl)[] s_kblLowSkill =
    [
        (3.00, 0.950), (3.25, 0.955), (3.50, 0.960), (3.75, 0.969), (4.00, 0.979), (4.25, 0.989),
        (4.50, 1.003), (4.75, 1.020), (5.00, 1.047), (5.25, 1.091), (5.50, 1.141)
    ];

    private static readonly (double L, double Kbl)[] s_kblHighSkill =
    [
        (3.25, 0.933), (3.50, 0.938), (3.75, 0.944), (4.00, 0.950), (4.25, 0.957), (4.50, 0.966),
        (4.75, 0.981), (5.00, 1.001), (5.25, 1.032)
    ];

    /// <summary>Plotted x-range of the kbl inset curves (both Fig. 4.1 and Fig. 4.2 digitize to
    /// approximately 3.0-5.5 m); KblCharging() clamps its input to this range because the inset
    /// was only plotted/digitized over this span - there is no published basis to extrapolate
    /// kbl charging outside it.</summary>
    private const double KblPlottedMin = 3.0;
    private const double KblPlottedMax = 5.5;

    // -------------------------------------------------------------------------
    // Public API
    // -------------------------------------------------------------------------

    /// <summary>
    /// Necessary charging (kg/sm3) for the given cross-section area, blastability class, and
    /// explosive type (ANFO vs. cartridged), per NTNU 2A-05 Fig. 4.1/4.2. Area is clamped to the
    /// plotted x-range of the relevant curve; use <see cref="IsInPlottedRange"/> to check the raw
    /// value first if that distinction matters to the caller.
    ///
    /// SprBlastability.Medium is computed as the arithmetic mean of Good and Poor at that area -
    /// engineering interpolation - figure shows Good/Poor only (Fig. 4.1/4.2 plot only two curves,
    /// Poor and Good; there is no third published Medium curve).
    /// </summary>
    public static double NecessaryChargeKgPerSm3(double areaM2, SprBlastability spr, bool anfo, double holeDiameterMm = 48.0)
    {
        (Curve poor, Curve good) = Curves(anfo, holeDiameterMm);
        return spr switch
        {
            SprBlastability.Poor => Interpolate(poor.Anchors, areaM2),
            SprBlastability.Good => Interpolate(good.Anchors, areaM2),
            // Medium: engineering interpolation - figure shows Good/Poor only.
            _ => 0.5 * (Interpolate(poor.Anchors, areaM2) + Interpolate(good.Anchors, areaM2))
        };
    }

    /// <summary>
    /// Kbl charging factor for drilled length (m), per NTNU 2A-05 Fig. 4.1/4.2 inset. Uses the
    /// Low-skill-level curve deliberately: it is the conservative choice (Low-skill kbl sits at or
    /// above High-skill kbl across the digitized range, i.e. it demands more/equal necessary charge
    /// per unit volume, which is the safer assumption absent a documented crew-skill input on the
    /// design). Drilled length is clamped to [3.0, 5.5] m because that is the plotted x-range of
    /// the digitized inset curve - Fig. 4.1/4.2 do not publish kbl charging outside this span.
    /// </summary>
    public static double KblCharging(double drilledLengthM, double holeDiameterMm = 48.0, bool anfo = false)
    {
        if (UsesFig43(holeDiameterMm, anfo))
            return Interpolate(s_kbl43LowSkill, Math.Clamp(drilledLengthM, Kbl43PlottedMin, Kbl43PlottedMax));
        double l = Math.Clamp(drilledLengthM, KblPlottedMin, KblPlottedMax);
        return Interpolate(s_kblLowSkill, l);
    }

    /// <summary>
    /// True if areaM2 falls inside the plotted x-range of the relevant main curve(s) BEFORE
    /// clamping. For SprBlastability.Medium (which blends Good and Poor), this reports true only
    /// if areaM2 is inside the plotted range of BOTH curves, since the blended value otherwise
    /// mixes one plotted and one extrapolated/clamped endpoint.
    /// </summary>
    public static bool IsInPlottedRange(double areaM2, SprBlastability spr, bool anfo, double holeDiameterMm = 48.0)
    {
        (Curve poor, Curve good) = Curves(anfo, holeDiameterMm);
        return spr switch
        {
            SprBlastability.Poor => areaM2 >= poor.PlottedMin && areaM2 <= poor.PlottedMax,
            SprBlastability.Good => areaM2 >= good.PlottedMin && areaM2 <= good.PlottedMax,
            _ => areaM2 >= Math.Max(poor.PlottedMin, good.PlottedMin) && areaM2 <= Math.Min(poor.PlottedMax, good.PlottedMax)
        };
    }

    /// <summary>Cross-section range (m2) over which the curve(s) read for this blastability were plotted (Medium: both).
    /// Used to redraw Figs. 4.1-4.3 in reports; same range test as <see cref="IsInPlottedRange"/>.</summary>
    public static (double Min, double Max) PlottedAreaRangeM2(SprBlastability spr, bool anfo, double holeDiameterMm = 48.0)
    {
        (Curve poor, Curve good) = Curves(anfo, holeDiameterMm);
        return spr switch
        {
            SprBlastability.Poor => (poor.PlottedMin, poor.PlottedMax),
            SprBlastability.Good => (good.PlottedMin, good.PlottedMax),
            _ => (Math.Max(poor.PlottedMin, good.PlottedMin), Math.Min(poor.PlottedMax, good.PlottedMax))
        };
    }

    /// <summary>Drilled-length range (m) over which the kbl charging inset read by <see cref="KblCharging"/> was plotted
    /// (the input is clamped to it).</summary>
    public static (double Min, double Max) KblChargingPlottedRangeM(double holeDiameterMm = 48.0, bool anfo = false) =>
        UsesFig43(holeDiameterMm, anfo) ? (Kbl43PlottedMin, Kbl43PlottedMax) : (KblPlottedMin, KblPlottedMax);

    private static (Curve Poor, Curve Good) Curves(bool anfo, double holeDiameterMm) =>
        UsesFig43(holeDiameterMm, anfo) ? (s_fig43Poor, s_fig43Good)
        : anfo ? (s_fig42Poor, s_fig42Good) : (s_fig41Poor, s_fig41Good);

    // -------------------------------------------------------------------------
    // Interpolation / extrapolation helpers
    // -------------------------------------------------------------------------

    /// <summary>Piecewise-linear interpolation between anchor points; clamps to the first/last
    /// anchor's Y value outside the anchor array's own x-range (the array already includes the
    /// 6/120 m2 endpoints added by ExtendEndpoints for the main curves).</summary>
    private static double Interpolate((double X, double Y)[] anchors, double x)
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

    /// <summary>Adds 6 m2 and 120 m2 endpoints to a digitized anchor array by linear extrapolation
    /// from the nearest two anchors, unless the target lies outside the curve's plotted x-range, in
    /// which case the endpoint is clamped to the plotted range boundary instead (and extrapolated
    /// only as far as that boundary). If an anchor already exists at or beyond the target, no
    /// endpoint is added.</summary>
    private static Curve ExtendEndpoints((double X, double Y)[] anchors, double plottedMin, double plottedMax)
    {
        List<(double X, double Y)> list = [.. anchors];

        double lowTarget = Math.Max(6.0, plottedMin); // clamp to plotted range if 6 m2 is outside it
        if (list[0].X > lowTarget + 1e-9)
        {
            (double X, double Y) p0 = list[0], p1 = list[1];
            double slope = (p1.Y - p0.Y) / (p1.X - p0.X);
            list.Insert(0, (lowTarget, p0.Y + slope * (lowTarget - p0.X)));
        }

        double highTarget = Math.Min(120.0, plottedMax); // clamp to plotted range if 120 m2 is outside it
        if (list[^1].X < highTarget - 1e-9)
        {
            (double X, double Y) pN = list[^1], pN1 = list[^2];
            double slope = (pN.Y - pN1.Y) / (pN.X - pN1.X);
            list.Add((highTarget, pN.Y + slope * (highTarget - pN.X)));
        }

        return new Curve([.. list], plottedMin, plottedMax);
    }
}
