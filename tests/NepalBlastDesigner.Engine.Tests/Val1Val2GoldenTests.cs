using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

// VAL-1 / VAL-2: the two NTNU 2A-05 worked examples (sec. 6.1 cartridged round, sec. 6.2 ANFO round) run
// end to end through DesignEngine and compared with the published values. Both are registered
// KnownFailing("ENG-16"): the table of measured values is printed on every run (it quantifies defect E1),
// a failure is XFAIL, and a pass prints XPASS so the flag gets removed.
// Expected values and tolerances are the ticket's (TICKETS_2026-11.md VAL-1 / VAL-2) - never retune them
// or the engine to make a row pass; report the residual instead.
internal static class Val1Val2GoldenTests
{
    private sealed record Row(string Item, string Published, string Measured, string Tolerance, bool? Pass);

    private sealed record Zones(int Cut, int Empty, int Invert, int Contour, int RowNearest, int Easers, double CutKg, double InvertKg,
        double ContourKg, double RowNearestKg, double EasersKg, double ContourSpacing);

    /// <summary>Everything the table needs, taken from the finished design (hole groups, ring index, charges).</summary>
    private static Zones Classify(BlastDesign design)
    {
        List<BlastHole> holes = design.Pattern.Holes;
        bool IsRowNearest(BlastHole h) => (h.Group == HoleGroupType.Stoping || h.Group == HoleGroupType.Auxiliary) && h.ProductionRingIndex == 0;
        bool IsEaser(BlastHole h) => (h.Group == HoleGroupType.Stoping || h.Group == HoleGroupType.Auxiliary) && h.ProductionRingIndex != 0;
        List<BlastHole> cut = holes.Where(h => h.Group == HoleGroupType.Cut).ToList();
        List<BlastHole> invert = holes.Where(h => h.Group == HoleGroupType.Lifter).ToList();
        List<BlastHole> contour = holes.Where(h => h.Group == HoleGroupType.Contour).ToList();
        List<BlastHole> row = holes.Where(IsRowNearest).ToList();
        List<BlastHole> easers = holes.Where(IsEaser).ToList();

        // Contour E: mean distance to the nearest other contour hole (information only).
        double spacing = contour.Count < 2 ? 0 : contour.Average(h => contour.Where(o => !ReferenceEquals(o, h)).Min(o => Math.Sqrt((o.X - h.X) * (o.X - h.X) + (o.Y - h.Y) * (o.Y - h.Y))));
        return new Zones(cut.Count, holes.Count(h => h.Group == HoleGroupType.Empty), invert.Count, contour.Count, row.Count, easers.Count,
            cut.Sum(h => h.ChargeKg), invert.Sum(h => h.ChargeKg), contour.Sum(h => h.ChargeKg), row.Sum(h => h.ChargeKg), easers.Sum(h => h.ChargeKg), spacing);
    }

    private static double MeanUncharged(IEnumerable<BlastHole> holes)
    {
        List<BlastHole> list = holes.ToList();
        return list.Count == 0 ? double.NaN : list.Average(h => h.Length - h.BottomChargeLength - h.ColumnChargeLength);
    }

    private static double TraceValue(BlastDesign design, string itemPrefix) =>
        design.MethodTrace.FirstOrDefault(t => t.Item.StartsWith(itemPrefix, StringComparison.OrdinalIgnoreCase))?.Value ?? double.NaN;

    private static string F(double v, string fmt = "0.##") => double.IsNaN(v) ? "n/a" : v.ToString(fmt, CultureInfo.InvariantCulture);

    private static Row Within(string item, double published, double measured, double absTol, string unit = "")
        => new(item, F(published) + unit, F(measured) + unit, $"+/- {F(absTol)}{unit}", Math.Abs(measured - published) <= absTol);

    private static Row Relative(string item, double published, double measured, double relTol, string unit = "")
        => new(item, F(published) + unit, F(measured) + unit, $"+/- {relTol * 100:0} %",
            Math.Abs(measured - published) <= relTol * published);

    private static Row Info(string item, string published, string measured, string note = "info only")
        => new(item, published, measured, note, null);

    private static void PrintAndAssert(string title, BlastDesign design, List<Row> rows)
    {
        Console.WriteLine();
        Console.WriteLine($"--- {title} ---");
        Console.WriteLine($"{"Item",-46} {"Published",-14} {"Measured",-14} {"Tolerance",-14} Result");
        foreach (Row r in rows)
        {
            string result = r.Pass is null ? "info" : r.Pass.Value ? "PASS" : "FAIL";
            Console.WriteLine($"{r.Item,-46} {r.Published,-14} {r.Measured,-14} {r.Tolerance,-14} {result}");
        }

        List<Row> failed = rows.Where(r => r.Pass == false).ToList();
        int checkedRows = rows.Count(r => r.Pass is not null);
        Console.WriteLine($"{title}: {checkedRows - failed.Count}/{checkedRows} checked rows within tolerance; warnings {design.Warnings.Count}");
        Check.That(failed.Count == 0, $"{failed.Count}/{checkedRows} rows outside the published tolerance: {string.Join("; ", failed.Select(r => $"{r.Item} {r.Measured} vs {r.Published}"))}");
    }

    private static List<Row> CommonRows(BlastDesign design, Zones z, double areaTarget, double drilledL, int publishedLargeHoles, double publishedLargeDiaMm,
        double necessaryHolesPublished, (int Cut, int Invert, int Contour, int Row, int Easers, int Total) holes,
        (double Cut, double Invert, double Contour, double Row, double Easers, double Total) kg, double scPublished, double scChart,
        double uncharged, double ulCutInvert, double expectedAdvance, DrillingSkillLevel skill, bool checkA1)
    {
        int total = z.Cut + z.Invert + z.Contour + z.RowNearest + z.Easers;
        double chargeKg = design.TotalExplosiveKg;
        double volume = design.FaceArea * expectedAdvance;
        double scOnPublishedBasis = chargeKg / (design.FaceArea * expectedAdvance);
        double minA = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut)
            .Min(c => design.Pattern.Holes.Where(e => e.Group == HoleGroupType.Empty).Min(e => Math.Sqrt((c.X - e.X) * (c.X - e.X) + (c.Y - e.Y) * (c.Y - e.Y)))) * 1000.0;
        double cutHolesLength = design.Pattern.Holes.Where(h => h.Group != HoleGroupType.Empty).Average(h => h.Length);

        List<Row> rows =
        [
            Info("Face area (engine)", F(areaTarget, "0.0") + " m2", F(design.FaceArea, "0.00") + " m2", "profile chosen"),
            Within("Drilled length L (trace)", drilledL, TraceValue(design, "Four-section cut drill depth L"), 0.05, " m"),
            Info("Mean hole length, charged holes", F(drilledL) + " m", F(cutHolesLength) + " m"),
            Within($"Large holes ({publishedLargeDiaMm:0} mm), count", publishedLargeHoles, z.Empty, 0),
            checkA1
                ? Relative("First charged hole c-c from large hole a1", 1.75 * publishedLargeDiaMm, minA, 0.10, " mm")
                : Info("First charged hole c-c from large hole", "1.75 x d (sec. 6.1 rule)", F(minA) + " mm", "no VAL-2 tolerance"),
            Info("Expansion control available/blasted >= 1.8", ">= 1.8", "not evaluated", "after ENG-17/18"),
            Info("Necessary holes (chart x kbl, ENG-16a catalog)", F(necessaryHolesPublished), F(NtnuDrillHoleCountCatalog.NecessaryHoleCount(design.FaceArea,
                design.Input.SprClass, drilledL, skill, design.Input.HoleDiameter)), "info only"),
            Relative("Closure: actual holes vs necessary", necessaryHolesPublished, total, 0.05),
            Info("Holes - cut (published)", holes.Cut.ToString(CultureInfo.InvariantCulture), z.Cut.ToString(CultureInfo.InvariantCulture)),
            new Row("Holes - cut, accepted range", "8-13", z.Cut.ToString(CultureInfo.InvariantCulture), "8 to 13", z.Cut is >= 8 and <= 13),
            Within("Holes - invert (lifters)", holes.Invert, z.Invert, 1),
            Within("Holes - contour", holes.Contour, z.Contour, 3),
            Info("Holes - row nearest contour", holes.Row.ToString(CultureInfo.InvariantCulture), z.RowNearest.ToString(CultureInfo.InvariantCulture)),
            Info("Holes - easers / stoping", holes.Easers.ToString(CultureInfo.InvariantCulture), z.Easers.ToString(CultureInfo.InvariantCulture)),
            Within("Holes - row nearest + easers", holes.Row + holes.Easers, z.RowNearest + z.Easers, 4),
            Within("Holes - total", holes.Total, total, 6),
            Info("Contour spacing E (mean nearest neighbour)", "see Table 3.3", F(z.ContourSpacing, "0.00") + " m"),
            Within("Uncharged length - cut", ulCutInvert, MeanUncharged(design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut)), 0.05, " m"),
            Within("Uncharged length - invert", ulCutInvert, MeanUncharged(design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Lifter)), 0.05, " m"),
            Within("Uncharged length - contour", uncharged, MeanUncharged(design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Contour)), 0.05, " m"),
            Within("Uncharged length - row nearest", uncharged, MeanUncharged(design.Pattern.Holes.Where(h => (h.Group == HoleGroupType.Stoping || h.Group == HoleGroupType.Auxiliary) && h.ProductionRingIndex == 0)), 0.05, " m"),
            Within("Uncharged length - easers", uncharged, MeanUncharged(design.Pattern.Holes.Where(h => (h.Group == HoleGroupType.Stoping || h.Group == HoleGroupType.Auxiliary) && h.ProductionRingIndex != 0)), 0.05, " m"),
            Info("Charge - cut", F(kg.Cut, "0.0") + " kg", F(z.CutKg, "0.0") + " kg"),
            Info("Charge - invert", F(kg.Invert, "0.0") + " kg", F(z.InvertKg, "0.0") + " kg"),
            Info("Charge - contour", F(kg.Contour, "0.0") + " kg", F(z.ContourKg, "0.0") + " kg"),
            Info("Charge - row nearest contour", F(kg.Row, "0.0") + " kg", F(z.RowNearestKg, "0.0") + " kg"),
            Info("Charge - easers / stoping", F(kg.Easers, "0.0") + " kg", F(z.EasersKg, "0.0") + " kg"),
            Relative("Charge per round (total)", kg.Total, chargeKg, 0.10, " kg"),
            Relative("Specific charge (engine, advance basis)", scPublished, design.SpecificCharge, 0.10, " kg/sm3"),
            Info("Specific charge on published basis A*pull*L", F(scPublished, "0.00") + $" (Fig: {F(scChart, "0.00")})", F(scOnPublishedBasis, "0.00") + " kg/sm3", $"volume {F(volume, "0.0")} m3"),
        ];
        return rows;
    }

    // ---- VAL-1: 2A-05 sec. 6.1, cartridged round ----------------------------------------------------------------
    // Profile: HorseshoeTunnel W x H = 6.1 x 5.575 gives an engine area of about 30 m2 (see the printed face-area row; ticket
    // asks 30.0 +/- 0.2). Charging per Table 6.1 through the per-zone multipliers (36 mm cartridge, qFull ~1.17 kg/m):
    // cut 1.28 -> x1.09, invert 1.42 -> x1.21, easers 1.28 -> x1.09 (row nearest 1.20 shares the stoping multiplier -
    // the engine has no separate row-nearest multiplier). Contour 1.45 kg/hole has no per-hole input: left at the engine default.
    // Skill Medium: the SkillLevel input default (ENG-16 part 2).
    public static void Val1CartridgedRound()
    {
        const double W = 6.1, H = 5.575, drilledL = 4.3;
        DesignInput input = TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, W, H, 0.90 * drilledL);
        input.SprClass = SprBlastability.Poor;
        input.RMR = 0; // E23: a non-zero RMR / Q overwrites SprClass (TestInputs.Outcome sets RMR 55, Q 4 = Medium); clear them so Poor really applies
        input.QValue = 0;
        input.HoleDiameter = 48;
        input.EmptyHoleDiameter = 127;
        input.EmptyHoleCount = 0; // automatic
        input.MaxPracticalDepth = 5.0;
        input.ExplosiveSnapshot = new ExplosiveProduct
        {
            ExplosiveType = ExplosiveType.CartridgeEmulsion,
            Density = 1150,
            CartridgeDiameter = 36,
            RWS = 80,
            VOD = 4500
        };
        input.CutChargeMultiplier = 1.28 / 1.17;
        input.LifterChargeMultiplier = 1.42 / 1.17;
        input.StopingChargeMultiplier = 1.28 / 1.17;

        BlastDesign design = DesignEngine.Calculate(input);
        Zones z = Classify(design);
        List<Row> rows = CommonRows(design, z, 30.0, drilledL, 2, 127, 63, (9, 8, 22, 13, 10, 62), (44.5, 44.0, 31.9, 46.8, 38.5, 205.7),
            205.7 / (30 * 0.90 * 4.3), 1.8, 1.3, 0.43, 0.90 * drilledL, DrillingSkillLevel.Medium, true);
        rows.Insert(1, Within("Face area within 30.0 +/- 0.2 m2", 30.0, design.FaceArea, 0.2, " m2"));
        PrintAndAssert($"VAL-1 2A-05 sec. 6.1 (horseshoe {W} x {H} m, Poor, 48 mm, L 4.3 m, 2 x 127 mm)", design, rows);
    }

    // ---- VAL-2: 2A-05 sec. 6.2, ANFO round ----------------------------------------------------------------------
    // Profile: HorseshoeTunnel W x H = 8.6 x 7.76 gives an engine area of about 59 m2 (see the printed face-area row; ticket asks
    // 59.0 +/- 0.3). Blastability "Medium to poor": the engine has only Good/Medium/Poor, Poor is used. Skill High: the
    // SkillLevel input (ENG-16 part 2). Pull 96 %: since ENG-24 the engine applies the 2A-05 sec. 3.33 pull factor by hole diameter (0.96 at 64 mm), so advance = 0.96 x 5.0 gives L = 5.0 m. Large holes: 4 x 102 mm set explicitly (327 cm2).
    // ANFO: ExplosiveType.ANFO product, 64 mm hole diameter, poured density 900 kg/m3 (engine has no 64 mm ANFO product; the
    // Fig. 4.3 necessary-charging curve is selected by the 64 mm hole size). Per-zone multipliers left at 1.0 (Table 6.2 gives no
    // kg/m per zone).
    public static void Val2AnfoRound()
    {
        const double W = 8.6, H = 7.76, drilledL = 5.0;
        DesignInput input = TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, W, H, 0.96 * drilledL);
        input.SprClass = SprBlastability.Poor; // "Medium to poor" in the publication
        input.RMR = 0; // E23: clear RMR / Q, otherwise they overwrite SprClass with Medium
        input.QValue = 0;
        input.SkillLevel = DrillingSkillLevel.High; // the publication's skill level (ENG-16 part 2 input)
        input.HoleDiameter = 64;
        input.EmptyHoleDiameter = 102;
        input.EmptyHoleCount = 4;
        input.MaxPracticalDepth = 5.5;
        input.ExplosiveSnapshot = new ExplosiveProduct
        {
            ExplosiveType = ExplosiveType.ANFO,
            Density = 900,
            CartridgeDiameter = 64,
            RWS = 100,
            VOD = 3800,
            WaterResistance = WaterResistance.Poor,
            WetHoleSuitable = false
        };

        BlastDesign design = DesignEngine.Calculate(input);
        Zones z = Classify(design);
        List<Row> rows = CommonRows(design, z, 59.0, drilledL, 4, 102, 67, (9, 10, 20, 10, 18, 67), (119.3, 132.6, 31.2, 62.6, 184.7, 530.4),
            530.4 / (59 * 5.0 * 0.96), 1.85, 1.5, 0.5, 0.96 * drilledL, DrillingSkillLevel.High, false);
        rows.Insert(1, Within("Face area within 59.0 +/- 0.3 m2", 59.0, design.FaceArea, 0.3, " m2"));
        PrintAndAssert($"VAL-2 2A-05 sec. 6.2 (horseshoe {W} x {H} m, Poor, 64 mm, L 5.0 m, 4 x 102 mm, ANFO)", design, rows);
    }
}
