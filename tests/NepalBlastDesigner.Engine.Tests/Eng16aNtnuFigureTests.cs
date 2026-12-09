using NepalBlastDesigner.Core;

// ENG-16a: NTNU 2A-05 Figs. 3.7, 3.10 and 3.11 digitized from the PDF vector paths.
// Expected values are (a) the sec. 6.1 / 6.2 worked examples, (b) points that can be read straight off
// the printed figures (curve ends that sit on gridline intersections, the kbl = 1.00 / L = 5.0 reference
// lines, the large-hole count ticks) and (c) the cross-check readings recorded in TICKETS_2026-11.md.
internal static class Eng16aNtnuFigureTests
{
    private static void Near(double actual, double expected, double tol, string what) =>
        Check.That(Math.Abs(actual - expected) <= tol,
            $"{what}: expected {expected:0.####} +/- {tol:0.####}, got {actual:0.####}");

    public static void WorkedExamples()
    {
        // Sec. 6.12: 210 cm2 from Fig. 3.7 at 4.3 m, Poor, 48 mm (+/- 5 %); 2 x 127 mm large holes.
        double area = NtnuReliefAreaCatalog.NecessaryLargeHoleAreaCm2(4.3, SprBlastability.Poor, 48);
        Near(area, 210, 0.05 * 210, "Fig 3.7 relief area 4.3 m Poor 48 mm");
        Check.That(NtnuReliefAreaCatalog.LargeHoleCount(area, 127) == 2, "Fig 3.7: 2 x 127 mm large holes in the sec. 6.12 example");
        Check.That(NtnuReliefAreaCatalog.IsInPlottedRange(4.3, SprBlastability.Poor, 48), "4.3 m is inside the plotted 48 mm range");

        // Sec. 6.13: 65 holes at 30 m2, Poor, 48 mm (+/- 2); kbl 0.97 at 4.3 m, Medium skill (+/- 0.01); 65 x 0.97 = 63.
        double chart = NtnuDrillHoleCountCatalog.ChartHoleCount(30, SprBlastability.Poor, 48);
        Near(chart, 65, 2, "Fig 3.10 hole count 30 m2 Poor");
        double kbl = NtnuDrillHoleCountCatalog.Kbl(4.3, DrillingSkillLevel.Medium, 48);
        Near(kbl, 0.97, 0.01, "Fig 3.10 kbl 4.3 m Medium skill");
        double n = NtnuDrillHoleCountCatalog.NecessaryHoleCount(30, SprBlastability.Poor, 4.3, DrillingSkillLevel.Medium, 48);
        Check.That(Math.Round(n) == 63, $"sec. 6.13: necessary holes should round to 63, got {n:0.##}");

        // Sec. 6.23 (ANFO round): 59 m2, Medium to poor, 64 mm, 5.0 m, High skill -> 67 x 1.0 = 67 (Fig. 3.11).
        // "Medium to poor" is read as the mean of the Medium and Poor values.
        double medium = NtnuDrillHoleCountCatalog.ChartHoleCount(59, SprBlastability.Medium, 64);
        double poor = NtnuDrillHoleCountCatalog.ChartHoleCount(59, SprBlastability.Poor, 64);
        Near(0.5 * (medium + poor), 67, 2, "Fig 3.11 hole count 59 m2 Medium-to-poor 64 mm");
        Near(NtnuDrillHoleCountCatalog.Kbl(5.0, DrillingSkillLevel.High, 64), 1.00, 0.01, "Fig 3.11 kbl 5.0 m High skill");
    }

    public static void ReadablePointsOnTheFigures()
    {
        // Fig. 3.7: every curve starts at 2.5 m; Poor at 80 cm2, Good at ~70 cm2. 48 mm ends at 5.0 m
        // (Poor 260, Good 220); 64 mm ends at 8.5 m (Poor 380, Good 300) - all on gridline intersections.
        Near(NtnuReliefAreaCatalog.NecessaryLargeHoleAreaCm2(2.5, SprBlastability.Poor, 48), 80, 2, "Fig 3.7 48 mm Poor start");
        Near(NtnuReliefAreaCatalog.NecessaryLargeHoleAreaCm2(5.0, SprBlastability.Poor, 48), 260, 2, "Fig 3.7 48 mm Poor end");
        Near(NtnuReliefAreaCatalog.NecessaryLargeHoleAreaCm2(5.0, SprBlastability.Good, 48), 220, 2, "Fig 3.7 48 mm Good end");
        Near(NtnuReliefAreaCatalog.NecessaryLargeHoleAreaCm2(2.5, SprBlastability.Poor, 64), 80, 2, "Fig 3.7 64 mm Poor start");
        Near(NtnuReliefAreaCatalog.NecessaryLargeHoleAreaCm2(8.5, SprBlastability.Poor, 64), 380, 2, "Fig 3.7 64 mm Poor end");
        Near(NtnuReliefAreaCatalog.NecessaryLargeHoleAreaCm2(8.5, SprBlastability.Good, 64), 300, 2, "Fig 3.7 64 mm Good end");
        // 64 mm Poor passes 240 cm2 at about 5.7 m and 320 cm2 at about 7.3 m (read on the grid).
        Near(NtnuReliefAreaCatalog.NecessaryLargeHoleAreaCm2(5.7, SprBlastability.Poor, 64), 240, 4, "Fig 3.7 64 mm Poor 5.7 m");
        Near(NtnuReliefAreaCatalog.NecessaryLargeHoleAreaCm2(7.3, SprBlastability.Poor, 64), 320, 4, "Fig 3.7 64 mm Poor 7.3 m");
        // Owner's 2023 trial workbook (TICKETS ENG-16a): Poor 80 cm2 at 2.5 m to 260 cm2 at 5 m - same as above.

        // Fig. 3.7 large-hole columns: ticks at n x pi d^2/4 (76 mm: 1..8, 102 mm: 1..4, 127 mm: 1..3).
        // Tick y positions read from the PDF: 76 mm n=1 at 46 cm2, n=8 at 364 cm2; 127 mm n=1 at 127 cm2, n=3 at 381 cm2.
        Near(1 * NtnuReliefAreaCatalog.LargeHoleAreaCm2(76), 46.1, 1.5, "76 mm column, 1 hole");
        Near(8 * NtnuReliefAreaCatalog.LargeHoleAreaCm2(76), 363.9, 1.5, "76 mm column, 8 holes");
        Near(4 * NtnuReliefAreaCatalog.LargeHoleAreaCm2(102), 327.0, 1.5, "102 mm column, 4 holes (sec. 6.22: 327 cm2)");
        Near(1 * NtnuReliefAreaCatalog.LargeHoleAreaCm2(127), 127.2, 1.5, "127 mm column, 1 hole");
        Near(3 * NtnuReliefAreaCatalog.LargeHoleAreaCm2(127), 380.5, 1.5, "127 mm column, 3 holes");
        Check.That(NtnuReliefAreaCatalog.LargeHoleCount(260, 76) == 6, "260 cm2 needs 6 x 76 mm (5 give 227 cm2)");
        Check.That(NtnuReliefAreaCatalog.LargeHoleCount(0, 102) == 0, "no area, no large holes");

        // Fig. 3.10 / 3.11 main curves: start near 10 m2 and end at 120 m2.
        Near(NtnuDrillHoleCountCatalog.ChartHoleCount(10, SprBlastability.Poor, 48), 36, 1, "Fig 3.10 Poor 10 m2");
        Near(NtnuDrillHoleCountCatalog.ChartHoleCount(10, SprBlastability.Good, 48), 31, 1, "Fig 3.10 Good 10 m2");
        Near(NtnuDrillHoleCountCatalog.ChartHoleCount(120, SprBlastability.Poor, 48), 156, 1, "Fig 3.10 Poor 120 m2");
        Near(NtnuDrillHoleCountCatalog.ChartHoleCount(120, SprBlastability.Good, 48), 129, 1, "Fig 3.10 Good 120 m2");
        Near(NtnuDrillHoleCountCatalog.ChartHoleCount(10, SprBlastability.Poor, 64), 27.6, 1, "Fig 3.11 Poor 10 m2");
        Near(NtnuDrillHoleCountCatalog.ChartHoleCount(10, SprBlastability.Good, 64), 23.6, 1, "Fig 3.11 Good 10 m2");
        Near(NtnuDrillHoleCountCatalog.ChartHoleCount(120, SprBlastability.Poor, 64), 113.5, 1, "Fig 3.11 Poor 120 m2");
        Near(NtnuDrillHoleCountCatalog.ChartHoleCount(120, SprBlastability.Good, 64), 93.6, 1, "Fig 3.11 Good 120 m2");
        // Fig. 3.11 Poor passes 100 holes at 100 m2 (grid intersection).
        Near(NtnuDrillHoleCountCatalog.ChartHoleCount(100, SprBlastability.Poor, 64), 100, 1, "Fig 3.11 Poor 100 m2");

        // Owner's 2023 trial workbook, Fig. 3.10: Poor 36/52/65/75.5, Good 31/43/54/64 holes at 10/20/30/40 m2.
        double[] areas = [10, 20, 30, 40];
        double[] poor = [36, 52, 65, 75.5];
        double[] good = [31, 43, 54, 64];
        for (int i = 0; i < areas.Length; i++)
        {
            Near(NtnuDrillHoleCountCatalog.ChartHoleCount(areas[i], SprBlastability.Poor, 48), poor[i], 1, $"trial workbook Poor {areas[i]} m2");
            Near(NtnuDrillHoleCountCatalog.ChartHoleCount(areas[i], SprBlastability.Good, 48), good[i], 1, $"trial workbook Good {areas[i]} m2");
        }

        // Both insets draw reference lines through kbl = 1.00 at L = 5.0 m; the High-skill curve passes through it.
        Near(NtnuDrillHoleCountCatalog.Kbl(5.0, DrillingSkillLevel.High, 48), 1.00, 0.005, "Fig 3.10 inset High skill at the 5.0 m reference");
        Near(NtnuDrillHoleCountCatalog.Kbl(5.0, DrillingSkillLevel.High, 64), 1.00, 0.005, "Fig 3.11 inset High skill at the 5.0 m reference");
        // Fig. 3.10 inset: Low skill crosses kbl = 1.00 at about 4.5 m; curves end at 5.5 m near 1.14 (Low) / 1.06 (High).
        Near(NtnuDrillHoleCountCatalog.Kbl(4.5, DrillingSkillLevel.Low, 48), 1.00, 0.005, "Fig 3.10 inset Low skill at 4.5 m");
        // Fig. 3.11 inset: High skill ends at about 8.7 m on kbl 1.10; Low-skill solid part ends at 6.83 m near 1.10.
        Near(NtnuDrillHoleCountCatalog.Kbl(8.67, DrillingSkillLevel.High, 64), 1.10, 0.005, "Fig 3.11 inset High skill end");
        Near(NtnuDrillHoleCountCatalog.Kbl(6.83, DrillingSkillLevel.Low, 64), 1.10, 0.006, "Fig 3.11 inset Low skill solid end");

        // TICKETS_2026-11 cross-check readings (+/- 0.005 there; allow 0.01 here), Low/High skill.
        (double L, double Low, double High, double D)[] reads =
        [
            (3.0, 0.95, 0.93, 48), (4.0, 0.98, 0.95, 48), (5.0, 1.05, 1.00, 48), (5.5, 1.14, 1.06, 48),
            (4.0, 1.00, 0.99, 64), (5.0, 1.02, 1.00, 64), (6.0, 1.05, 1.01, 64),
        ];
        foreach ((double l, double low, double high, double d) in reads)
        {
            Near(NtnuDrillHoleCountCatalog.Kbl(l, DrillingSkillLevel.Low, d), low, 0.01, $"kbl Low {d} mm {l} m");
            Near(NtnuDrillHoleCountCatalog.Kbl(l, DrillingSkillLevel.High, d), high, 0.01, $"kbl High {d} mm {l} m");
        }
    }

    public static void KblInsetsAgreeWithFig41ChargingInset()
    {
        // The Fig. 4.1 charging inset (NtnuNecessaryChargingCatalog, Low skill) and the Fig. 3.10 drilling inset
        // are the same curve in the PDF; the two independent digitizations agree to within 0.003 over 3.0-5.5 m.
        for (double l = 3.0; l <= 5.5 + 1e-9; l += 0.25)
        {
            double a = NtnuNecessaryChargingCatalog.KblCharging(l, 48, anfo: false);
            double b = NtnuDrillHoleCountCatalog.Kbl(l, DrillingSkillLevel.Low, 48);
            Near(b, a, 0.006, $"Fig 3.10 vs Fig 4.1 Low-skill kbl at {l:0.00} m");
        }
        // At the worked-example length the difference is under 0.001.
        Near(NtnuDrillHoleCountCatalog.Kbl(4.3, DrillingSkillLevel.Low, 48), NtnuNecessaryChargingCatalog.KblCharging(4.3), 0.001,
            "Fig 3.10 vs Fig 4.1 Low-skill kbl at 4.3 m");
    }

    public static void CurvesAreMonotoneAndClamped()
    {
        foreach (double d in new[] { 48.0, 64.0 })
        foreach (SprBlastability spr in new[] { SprBlastability.Good, SprBlastability.Medium, SprBlastability.Poor })
        {
            double prev = double.NegativeInfinity;
            for (double a = 10; a <= 120; a += 1)
            {
                double v = NtnuDrillHoleCountCatalog.ChartHoleCount(a, spr, d);
                Check.That(v > prev, $"hole count must rise with area ({d} mm {spr} at {a} m2)");
                prev = v;
            }
            Check.That(NtnuDrillHoleCountCatalog.ChartHoleCount(10, SprBlastability.Poor, d) > NtnuDrillHoleCountCatalog.ChartHoleCount(10, SprBlastability.Good, d),
                $"Poor needs more holes than Good ({d} mm)");
            double prevArea = double.NegativeInfinity;
            for (double l = 2.5; l <= (d >= 56 ? 8.4 : 5.0); l += 0.1)
            {
                double v = NtnuReliefAreaCatalog.NecessaryLargeHoleAreaCm2(l, spr, d);
                Check.That(v > prevArea, $"relief area must rise with drilled length ({d} mm {spr} at {l:0.0} m)");
                prevArea = v;
            }
        }
        foreach (double d in new[] { 48.0, 64.0 })
        foreach (DrillingSkillLevel s in new[] { DrillingSkillLevel.Low, DrillingSkillLevel.Medium, DrillingSkillLevel.High })
        {
            double prev = double.NegativeInfinity;
            for (double l = 4.0; l <= 5.5; l += 0.1)
            {
                double v = NtnuDrillHoleCountCatalog.Kbl(l, s, d);
                Check.That(v > prev, $"kbl must rise with drilled length ({d} mm {s} at {l:0.0} m)");
                prev = v;
            }
            Check.That(NtnuDrillHoleCountCatalog.Kbl(4.5, DrillingSkillLevel.Low, d) > NtnuDrillHoleCountCatalog.Kbl(4.5, DrillingSkillLevel.High, d),
                $"Low skill needs a larger kbl than High ({d} mm)");
        }

        // Out-of-range input clamps to the curve ends and is flagged.
        Check.That(NtnuReliefAreaCatalog.NecessaryLargeHoleAreaCm2(6.0, SprBlastability.Poor, 48) ==
                   NtnuReliefAreaCatalog.NecessaryLargeHoleAreaCm2(5.012, SprBlastability.Poor, 48), "48 mm relief area clamps past 5.0 m");
        Check.That(!NtnuReliefAreaCatalog.IsInPlottedRange(6.0, SprBlastability.Poor, 48), "6.0 m is outside the 48 mm plotted range");
        Check.That(NtnuReliefAreaCatalog.IsInPlottedRange(6.0, SprBlastability.Poor, 64), "6.0 m is inside the 64 mm plotted range");
        Check.That(!NtnuDrillHoleCountCatalog.IsAreaInPlottedRange(5, SprBlastability.Poor), "5 m2 is outside Fig 3.10");
        Check.That(NtnuDrillHoleCountCatalog.IsAreaInPlottedRange(30, SprBlastability.Medium), "30 m2 is inside Fig 3.10");
        Check.That(!NtnuDrillHoleCountCatalog.IsDrilledLengthInPlottedRange(7.5, DrillingSkillLevel.Medium, 64),
            "Medium skill at 7.5 m reads the Low curve past its solid end");
        Check.That(NtnuDrillHoleCountCatalog.IsDrilledLengthInPlottedRange(7.5, DrillingSkillLevel.High, 64), "High skill reaches 8.67 m on Fig 3.11");
        Check.That(NtnuDrillHoleCountCatalog.Kbl(7.5, DrillingSkillLevel.Low, 64) == NtnuDrillHoleCountCatalog.Kbl(6.83, DrillingSkillLevel.Low, 64),
            "Fig 3.11 Low skill clamps at the end of the solid curve, the dotted part is not used");
        double? dotted = NtnuDrillHoleCountCatalog.Fig311LowSkillDottedKbl(7.5);
        Check.That(dotted is > 1.14 and < 1.16, $"Fig 3.11 dotted continuation at 7.5 m is about 1.15, got {dotted}");
        Check.That(NtnuDrillHoleCountCatalog.Fig311LowSkillDottedKbl(5.0) is null, "no dotted value before 6.83 m");

        // 56 mm and up read the 64 mm figures, like the Fig. 4.3 switch.
        Check.That(NtnuDrillHoleCountCatalog.UsesFig311(56) && !NtnuDrillHoleCountCatalog.UsesFig311(51), "Fig 3.11 threshold 56 mm");
        Check.That(NtnuReliefAreaCatalog.Uses64mmCurves(64) && !NtnuReliefAreaCatalog.Uses64mmCurves(48), "Fig 3.7 64 mm threshold");

        // Every catalog carries citation, method, residual and accuracy text (ENGINEERING_STANDARDS traceability).
        foreach (string s in new[]
        {
            NtnuReliefAreaCatalog.Fig37Citation, NtnuReliefAreaCatalog.DigitizationMethod, NtnuReliefAreaCatalog.Residual,
            NtnuReliefAreaCatalog.AccuracyNote, NtnuDrillHoleCountCatalog.Fig310Citation, NtnuDrillHoleCountCatalog.Fig311Citation,
            NtnuDrillHoleCountCatalog.DigitizationMethod, NtnuDrillHoleCountCatalog.Residual, NtnuDrillHoleCountCatalog.AccuracyNote,
        })
        {
            Check.That(!string.IsNullOrWhiteSpace(s), "catalog provenance text must not be empty");
        }
        Check.That(NtnuReliefAreaCatalog.Fig37Citation.Contains("PDF p.29"), "Fig 3.7 citation names PDF p.29");
        Check.That(NtnuDrillHoleCountCatalog.Fig310Citation.Contains("PDF p.34") && NtnuDrillHoleCountCatalog.Fig311Citation.Contains("PDF p.35"),
            "Figs 3.10/3.11 citations name PDF p.34/35");
    }
}
