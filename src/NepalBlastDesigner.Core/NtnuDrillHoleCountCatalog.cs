namespace NepalBlastDesigner.Core;

/// <summary>Crew skill level as used by the NTNU 2A-05 kbl insets (Figs. 3.10/3.11, 4.1-4.3).
/// The figures plot Low and High; Medium is the mean of the two (engineering interpolation).</summary>
public enum DrillingSkillLevel { Low, Medium, High }

/// <summary>
/// ENG-16a: digitized NTNU 2A-05 "Drill and Blast Tunnelling - Blast Design" Figs. 3.10 and 3.11,
/// necessary number of drill holes (excluding large holes) versus cross-section for a standard
/// 5.0 m drilled round, by Poor/Good blastability, and their kbl insets (correction factor for
/// drilled length, by Low/High skill level).
///
/// Use per 2A-05 sec. 6.13: N = N_chart(area, blastability) x kbl(drilled length, skill).
///
/// Sources: Fig. 3.10 = 48 mm holes, sec. 3.3, PDF p.34 (printed 31); Fig. 3.11 = 64 mm holes,
/// PDF p.35 (printed 32); file "Blast Design Refrences\Blast NTNU\2A-05 DRILL AND BLAST TUNNELLING
/// Blast Design.pdf".
///
/// Not wired into the engine: ENG-16 does that. Callers today are the unit tests only.
/// </summary>
public static class NtnuDrillHoleCountCatalog
{
    public const string Fig310Citation =
        "NTNU 2A-05 Fig. 3.10 - necessary number of 48 mm drill holes, excluding large holes, 5.0 m drilled round, with kbl inset; PDF p.34";

    public const string Fig311Citation =
        "NTNU 2A-05 Fig. 3.11 - necessary number of 64 mm drill holes, excluding large holes, 5.0 m drilled round, with kbl inset; PDF p.35";

    public const string DigitizationMethod =
        "Figs 3.10/3.11 digitized 2026-12-07 from the PDF's own vector paths (scripts/ntnu_2a05_fig37_310_311_extractor.py). " +
        "Fig 3.10: solid curves are stroked polylines, dashed curves are filled dash quadrilaterals (centre lines joined); " +
        "axes calibrated by least squares on the major gridlines paired with the figure's text labels " +
        "(main 28.2 pt = 10 m2, 28.6 pt = 10 holes; inset frame 54.0 pt = 1 m, 122.4 pt = 0.25 kbl). " +
        "Fig 3.11: curves are stroked cubic Beziers, sampled exactly; its labels are split glyphs, so the gridline-value " +
        "pairing was read once on a 130 dpi render (main 13.9 pt = 5 m2 / 5 holes; inset 55.6 pt = 1 m, 27.75 pt = 0.05 kbl)";

    public const string Residual =
        "Gridline calibration residual: Fig 3.10 main <=0.14 m2 / <=0.14 holes (the printed grid itself alternates 28.0/28.7 pt), " +
        "inset <=0.005 m / <0.0001 kbl; Fig 3.11 main <=0.008 m2 / <=0.006 holes, inset <=0.0001 m / <0.0001 kbl. " +
        "Main curves sampled every 5 m2, insets every 0.1 m, linear in between";

    public const string AccuracyNote =
        "Worked example 2A-05 sec. 6.13 (30 m2, Poor, 48 mm, 4.3 m, Medium skill): text states 65 holes (Fig. 3.10) and " +
        "kbl 0.97, 65 x 0.97 = 63; this catalog gives 64.8 holes and kbl 0.975 (Low 0.991 / High 0.958), 63.2 holes. " +
        "Sec. 6.23 (59 m2, Medium to poor, 64 mm, 5.0 m, High skill): text states 67 x 1.0 = 67 (Fig. 3.11); this catalog " +
        "gives 67.8 holes (mean of Medium 65.2 and Poor 70.5) and kbl 1.000";

    public const string MediumNote =
        "Medium blastability = mean of the Poor and Good curves; Medium skill = mean of the Low and High kbl curves - " +
        "engineering interpolation, Figs. 3.10/3.11 plot only Poor/Good and Low/High";

    public const string Fig311DottedNote =
        "Fig. 3.11 inset: the Low-skill curve is solid to 6.83 m and continues as a thin dotted line to 7.75 m. The dotted part " +
        "is the author's extrapolation and is not used; it is kept in the catalog for reference only";

    private sealed record Curve((double X, double Y)[] Anchors)
    {
        public double PlottedMin => Anchors[0].X;
        public double PlottedMax => Anchors[^1].X;
    }

    // ---- Fig. 3.10 main: necessary number of 48 mm holes vs cross-section m2 (5.0 m round) ----
    private static readonly Curve s_310Poor = new(
    [
        (9.893, 36.24), (10, 36.40), (15, 44.20), (20, 51.88), (25, 58.75), (30, 64.83), (35, 70.58),
        (40, 75.50), (45, 80.98), (50, 86.23), (55, 91.44), (60, 96.40), (65, 101.86), (70, 106.82),
        (75, 111.76), (80, 116.71), (85, 122.22), (90, 127.43), (95, 132.34), (100, 136.76),
        (105, 141.72), (110, 146.66), (115, 151.33), (120, 156.01), (120.105, 156.11)
    ]);

    private static readonly Curve s_310Good = new(
    [
        (9.893, 30.66), (10, 30.79), (15, 36.76), (20, 43.07), (25, 48.84), (30, 54.34), (35, 59.42),
        (40, 64.09), (45, 68.76), (50, 73.15), (55, 77.56), (60, 81.93), (65, 86.03), (70, 89.96),
        (75, 93.89), (80, 98.05), (85, 102.13), (90, 106.04), (95, 110.28), (100, 114.19),
        (105, 118.16), (110, 122.16), (115, 125.83), (119.967, 129.33)
    ]);

    // ---- Fig. 3.10 kbl inset (48 mm): kbl vs drilled length m ----
    private static readonly Curve s_310KblLow = new(
    [
        (3.0, 0.9495), (3.1, 0.9515), (3.2, 0.9535), (3.3, 0.9557), (3.4, 0.9581), (3.5, 0.9604),
        (3.6, 0.9640), (3.7, 0.9676), (3.8, 0.9713), (3.9, 0.9751), (4.0, 0.9789), (4.1, 0.9828),
        (4.2, 0.9869), (4.3, 0.9912), (4.4, 0.9960), (4.5, 1.0019), (4.6, 1.0084), (4.7, 1.0159),
        (4.8, 1.0236), (4.9, 1.0350), (5.0, 1.0469), (5.1, 1.0622), (5.2, 1.0804), (5.3, 1.1017),
        (5.4, 1.1216), (5.503, 1.1412)
    ]);

    private static readonly Curve s_310KblHigh = new(
    [
        (3.0, 0.9287), (3.1, 0.9310), (3.2, 0.9326), (3.3, 0.9349), (3.4, 0.9366), (3.5, 0.9387),
        (3.6, 0.9410), (3.7, 0.9435), (3.8, 0.9458), (3.9, 0.9484), (4.0, 0.9504), (4.1, 0.9527),
        (4.2, 0.9552), (4.3, 0.9582), (4.4, 0.9612), (4.5, 0.9655), (4.6, 0.9713), (4.7, 0.9771),
        (4.8, 0.9832), (4.9, 0.9922), (5.0, 1.0012), (5.1, 1.0120), (5.2, 1.0253), (5.3, 1.0386),
        (5.4, 1.0516), (5.484, 1.0626)
    ]);

    // ---- Fig. 3.11 main: necessary number of 64 mm holes vs cross-section m2 (5.0 m round) ----
    private static readonly Curve s_311Poor = new(
    [
        (10.017, 27.59), (15, 33.25), (20, 38.05), (25, 42.67), (30, 47.11), (35, 51.33), (40, 55.40),
        (45, 59.42), (50, 63.40), (55, 67.33), (60, 71.23), (65, 75.08), (70, 78.89), (75, 82.63),
        (80, 86.30), (85, 89.91), (90, 93.47), (95, 96.96), (100, 100.40), (105, 103.77),
        (110, 107.09), (115, 110.36), (119.936, 113.52)
    ]);

    private static readonly Curve s_311Good = new(
    [
        (9.915, 23.55), (10, 23.64), (15, 28.13), (20, 32.18), (25, 36.15), (30, 40.07), (35, 43.88),
        (40, 47.51), (45, 50.95), (50, 54.22), (55, 57.40), (60, 60.55), (65, 63.78), (70, 66.95),
        (75, 70.04), (80, 73.04), (85, 75.93), (90, 78.72), (95, 81.42), (100, 84.04),
        (105, 86.58), (110, 89.04), (115, 91.40), (119.898, 93.62)
    ]);

    // ---- Fig. 3.11 kbl inset (64 mm) ----
    private static readonly Curve s_311KblLow = new(
    [
        (3.902, 0.9967), (4.0, 0.9985), (4.1, 1.0004), (4.2, 1.0025), (4.3, 1.0045), (4.4, 1.0067),
        (4.5, 1.0090), (4.6, 1.0113), (4.7, 1.0138), (4.8, 1.0163), (4.9, 1.0189), (5.0, 1.0216),
        (5.1, 1.0244), (5.2, 1.0272), (5.3, 1.0300), (5.4, 1.0330), (5.5, 1.0361), (5.6, 1.0393),
        (5.7, 1.0428), (5.8, 1.0464), (5.9, 1.0503), (6.0, 1.0545), (6.1, 1.0588), (6.2, 1.0632),
        (6.3, 1.0678), (6.4, 1.0726), (6.5, 1.0775), (6.6, 1.0828), (6.7, 1.0885), (6.8, 1.0945),
        (6.830, 1.0964)
    ]);

    /// <summary>Fig. 3.11 Low-skill thin dotted continuation (author's extrapolation, not used).</summary>
    private static readonly Curve s_311KblLowDotted = new(
    [
        (6.830, 1.0964), (6.9, 1.1009), (7.0, 1.1079), (7.1, 1.1153), (7.2, 1.1232), (7.3, 1.1314),
        (7.4, 1.1400), (7.5, 1.1489), (7.6, 1.1581), (7.7, 1.1677), (7.751, 1.1728)
    ]);

    private static readonly Curve s_311KblHigh = new(
    [
        (3.910, 0.9861), (4.0, 0.9872), (4.1, 0.9885), (4.2, 0.9897), (4.3, 0.9909), (4.4, 0.9922),
        (4.5, 0.9934), (4.6, 0.9947), (4.7, 0.9959), (4.8, 0.9972), (4.9, 0.9985), (5.0, 0.9997),
        (5.1, 1.0010), (5.2, 1.0023), (5.3, 1.0036), (5.4, 1.0048), (5.5, 1.0061), (5.6, 1.0075),
        (5.7, 1.0089), (5.8, 1.0103), (5.9, 1.0118), (6.0, 1.0133), (6.1, 1.0149), (6.2, 1.0166),
        (6.3, 1.0182), (6.4, 1.0199), (6.5, 1.0218), (6.6, 1.0237), (6.7, 1.0257), (6.8, 1.0278),
        (6.9, 1.0302), (7.0, 1.0327), (7.1, 1.0355), (7.2, 1.0384), (7.3, 1.0415), (7.4, 1.0447),
        (7.5, 1.0480), (7.6, 1.0515), (7.7, 1.0550), (7.8, 1.0587), (7.9, 1.0625), (8.0, 1.0664),
        (8.1, 1.0705), (8.2, 1.0749), (8.3, 1.0795), (8.4, 1.0844), (8.5, 1.0897), (8.6, 1.0955),
        (8.671, 1.0999)
    ]);

    /// <summary>Holes of 56 mm and more read Fig. 3.11 (64 mm); smaller holes read Fig. 3.10 (48 mm).
    /// Same threshold as <see cref="NtnuNecessaryChargingCatalog.UsesFig43"/>.</summary>
    public static bool UsesFig311(double holeDiameterMm) => holeDiameterMm >= 56.0;

    /// <summary>
    /// Necessary number of drill holes (excluding large holes) read from Fig. 3.10/3.11 for a standard
    /// 5.0 m drilled round, unrounded. Area is clamped to the plotted range (about 10-120 m2).
    /// Medium blastability = mean of Poor and Good (<see cref="MediumNote"/>).
    /// </summary>
    public static double ChartHoleCount(double areaM2, SprBlastability spr, double holeDiameterMm = 48.0)
    {
        (Curve poor, Curve good) = MainCurves(holeDiameterMm);
        return spr switch
        {
            SprBlastability.Poor => NtnuReliefAreaCatalog.Interpolate(poor.Anchors, areaM2),
            SprBlastability.Good => NtnuReliefAreaCatalog.Interpolate(good.Anchors, areaM2),
            _ => 0.5 * (NtnuReliefAreaCatalog.Interpolate(poor.Anchors, areaM2) + NtnuReliefAreaCatalog.Interpolate(good.Anchors, areaM2))
        };
    }

    /// <summary>
    /// kbl, the correction factor for drilled length, from the Fig. 3.10 (48 mm) or Fig. 3.11 (64 mm)
    /// inset. Drilled length is clamped to the plotted range of the curve(s) read: Fig. 3.10 3.0-5.5 m;
    /// Fig. 3.11 Low 3.9-6.83 m (solid part only), High 3.9-8.67 m. Medium skill = mean of Low and High.
    /// </summary>
    public static double Kbl(double drilledLengthM, DrillingSkillLevel skill, double holeDiameterMm = 48.0)
    {
        (Curve low, Curve high) = KblCurves(holeDiameterMm);
        return skill switch
        {
            DrillingSkillLevel.Low => NtnuReliefAreaCatalog.Interpolate(low.Anchors, drilledLengthM),
            DrillingSkillLevel.High => NtnuReliefAreaCatalog.Interpolate(high.Anchors, drilledLengthM),
            _ => 0.5 * (NtnuReliefAreaCatalog.Interpolate(low.Anchors, drilledLengthM) + NtnuReliefAreaCatalog.Interpolate(high.Anchors, drilledLengthM))
        };
    }

    /// <summary>Necessary number of holes for the drilled length, N = N_chart x kbl (2A-05 sec. 6.13),
    /// unrounded. The worked example rounds 65 x 0.97 = 63.05 to 63.</summary>
    public static double NecessaryHoleCount(double areaM2, SprBlastability spr, double drilledLengthM,
        DrillingSkillLevel skill, double holeDiameterMm = 48.0) =>
        ChartHoleCount(areaM2, spr, holeDiameterMm) * Kbl(drilledLengthM, skill, holeDiameterMm);

    /// <summary>The thin dotted continuation of the Fig. 3.11 Low-skill kbl curve (6.83-7.75 m), for reference
    /// only; null outside that range. See <see cref="Fig311DottedNote"/>.</summary>
    public static double? Fig311LowSkillDottedKbl(double drilledLengthM) =>
        drilledLengthM < s_311KblLowDotted.PlottedMin || drilledLengthM > s_311KblLowDotted.PlottedMax
            ? null
            : NtnuReliefAreaCatalog.Interpolate(s_311KblLowDotted.Anchors, drilledLengthM);

    /// <summary>True when the area lies inside the plotted range of every main curve the blastability reads.</summary>
    public static bool IsAreaInPlottedRange(double areaM2, SprBlastability spr, double holeDiameterMm = 48.0)
    {
        (Curve poor, Curve good) = MainCurves(holeDiameterMm);
        return InRange(areaM2, spr == SprBlastability.Good ? null : poor, spr == SprBlastability.Poor ? null : good);
    }

    /// <summary>True when the drilled length lies inside the plotted range of every kbl curve the skill level reads.</summary>
    public static bool IsDrilledLengthInPlottedRange(double drilledLengthM, DrillingSkillLevel skill, double holeDiameterMm = 48.0)
    {
        (Curve low, Curve high) = KblCurves(holeDiameterMm);
        return InRange(drilledLengthM, skill == DrillingSkillLevel.High ? null : low, skill == DrillingSkillLevel.Low ? null : high);
    }

    /// <summary>Cross-section range (m2) over which the main curve(s) read for this blastability were plotted (Medium: both).
    /// Used to redraw Fig. 3.10/3.11 in reports; same range test as <see cref="IsAreaInPlottedRange"/>.</summary>
    public static (double Min, double Max) PlottedAreaRangeM2(SprBlastability spr, double holeDiameterMm = 48.0)
    {
        (Curve poor, Curve good) = MainCurves(holeDiameterMm);
        return spr switch
        {
            SprBlastability.Poor => (poor.PlottedMin, poor.PlottedMax),
            SprBlastability.Good => (good.PlottedMin, good.PlottedMax),
            _ => (Math.Max(poor.PlottedMin, good.PlottedMin), Math.Min(poor.PlottedMax, good.PlottedMax))
        };
    }

    /// <summary>Drilled-length range (m) of the kbl inset curve(s) a skill level reads (Medium: both). Used to redraw the inset in reports.</summary>
    public static (double Min, double Max) PlottedDrilledLengthRangeM(DrillingSkillLevel skill, double holeDiameterMm = 48.0)
    {
        (Curve low, Curve high) = KblCurves(holeDiameterMm);
        return skill switch
        {
            DrillingSkillLevel.Low => (low.PlottedMin, low.PlottedMax),
            DrillingSkillLevel.High => (high.PlottedMin, high.PlottedMax),
            _ => (Math.Max(low.PlottedMin, high.PlottedMin), Math.Min(low.PlottedMax, high.PlottedMax))
        };
    }

    private static bool InRange(double x, Curve? a, Curve? b) =>
        (a is null || (x >= a.PlottedMin && x <= a.PlottedMax)) && (b is null || (x >= b.PlottedMin && x <= b.PlottedMax));

    private static (Curve Poor, Curve Good) MainCurves(double holeDiameterMm) =>
        UsesFig311(holeDiameterMm) ? (s_311Poor, s_311Good) : (s_310Poor, s_310Good);

    private static (Curve Low, Curve High) KblCurves(double holeDiameterMm) =>
        UsesFig311(holeDiameterMm) ? (s_311KblLow, s_311KblHigh) : (s_310KblLow, s_310KblHigh);
}
