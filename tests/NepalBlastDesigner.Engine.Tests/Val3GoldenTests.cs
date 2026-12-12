using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

// VAL-3: the Holmberg (1982) tunnel example - 4.5 m wide, 4.0 m abutment height, 0.5 m arch rise, 19.5 m2 - worked in full in
// Jimeno, Jimeno & Carcedo 1995 "Drilling and Blasting of Rocks" sec. 22.4.1 (pp. 223-224, Fig. 22.16) and re-run with the NTNU
// model by Zare & Bruland 2006 (Tunnelling and Underground Space Technology 21:533-541) sec. 4.6, Tables 6 and 7.
// Published values are never retuned and the engine is never changed to make a row pass; residuals are reported.
internal static class Val3GoldenTests
{
    private sealed record Row(string Item, string Published, string Measured, string Tolerance, bool? Pass);

    private const double DrilledL = 3.2;          // Jimeno 1995 sec. 22.4.1: drilled length L = 3.2 m
    private const double PublishedVolume = 19.5 * 3.0; // Jimeno 1995 sec. 22.4.1: area 19.5 m2 x advance 3.0 m = 58.5 m3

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

    /// <summary>
    /// Shared input. Profile: DShapeTunnel 4.5 x 4.5 m, segmental arch chord 4.5 m / rise 0.5 m -> R = (2.25^2 + 0.5^2) / (2 * 0.5) = 5.3125 m,
    /// abutment (wall) height 4.0 m (Jimeno 1995 sec. 22.4.1 gives 19.5 m2; the engine area is checked in the table).
    /// Rock: TestInputs.Outcome sets QValue = 4 / RMR = 55, and a direct RMR/Q overrides both the SPR class (Class III/IV -> Medium
    /// only by luck) and the Holmberg rock constant (c = 0.00573 RMR + 0.057 = 0.372 for RMR 55, not 0.4). They are cleared and the
    /// engineer-selected rock class 3 is used instead: ChargeDemandFromRockClass(3) = Medium and HolmbergRockConstant maps it to
    /// c = 0.40 (Holmberg 1982 / Jimeno 1995 sec. 22.4.1: c = 0.4; Zare & Bruland 2006 sec. 4.6: Medium blastability).
    /// Cartridge 32 mm (VAL-3b) or 38 mm (VAL-3a, ENG-45) at 1200 kg/m3 (Jimeno 1995 sec. 22.4.1 cartridged explosive density; Zare & Bruland 2006 sec. 4.6 assumption list).
    /// </summary>
    private static BlastDesign Calculate(double cartridgeMm = 32)
    {
        DesignInput input = TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.DShapeTunnel, 4.5, 4.5, 0.90 * DrilledL);
        input.ArchRadius = 5.3125;
        input.SidewallHeight = 4.0;
        input.HoleDiameter = 45;          // Jimeno 1995 sec. 22.4.1; Zare & Bruland 2006 sec. 4.6
        input.EmptyHoleDiameter = 102;    // one empty hole 102 mm, same sources
        input.EmptyHoleCount = 1;
        input.MaxPracticalDepth = 5.0;
        input.SprClass = SprBlastability.Medium;
        input.QValue = 0;
        input.RMR = 0;
        input.RockMassQualityClass = 3;
        // Drilling deviation as in the worked example: Holmberg's B1 = 1.7*D2 - E = 0.17 - 0.05 = 0.12 m, i.e. E = alpha*L + e'
        // with Jimeno's standard alpha = 10 mm/m and collaring error e' = 20 mm (0.01*3.2 + 0.02 = 0.052 m). The engine defaults
        // (0.02 m/m, 0.03 m) give E_p = 0.094 m, which would compare a different drilling quality with the published cut.
        input.AngularDeviationMPerM = 0.01;
        input.CollaringErrorM = 0.02;
        input.ExplosiveSnapshot = new ExplosiveProduct
        {
            ExplosiveType = ExplosiveType.CartridgeEmulsion,
            Density = 1200,
            CartridgeDiameter = cartridgeMm,
            RWS = 80,
            VOD = 4500
        };
        return DesignEngine.Calculate(input);
    }

    private static List<BlastHole> Zone(BlastDesign d, Func<BlastHole, bool> pick) => d.Pattern.Holes.Where(pick).ToList();

    private static bool IsRowNearest(BlastHole h) => (h.Group == HoleGroupType.Stoping || h.Group == HoleGroupType.Auxiliary) && h.ProductionRingIndex == 0;
    private static bool IsEaser(BlastHole h) => (h.Group == HoleGroupType.Stoping || h.Group == HoleGroupType.Auxiliary) && h.ProductionRingIndex != 0;

    private static string N(int n) => n.ToString(CultureInfo.InvariantCulture);

    private static List<Row> HeaderRows(BlastDesign design)
    {
        string cls = ((SprBlastability)(int)TraceValue(design, "SPR blastability class")).ToString();
        return
        [
            Within("Face area within 19.5 +/- 0.2 m2", 19.5, design.FaceArea, 0.2, " m2"), // Jimeno 1995 sec. 22.4.1
            Within("Drilled length L (trace)", DrilledL, TraceValue(design, "Four-section cut drill depth L"), 0.05, " m"),
            Info("SPR blastability class (trace)", "Medium", cls, "Zare sec. 4.6"),
            Info("Holmberg rock constant c (trace)", "0.4", F(TraceValue(design, "Rock constant c"), "0.000"), "Jimeno sec. 22.4.1"),
            Within("Cut drilling deviation E_p (trace)", 0.05, TraceValue(design, "Cut: design drilling deviation E_p"), 0.005, " m") // Jimeno sec. 22.4.1: 1.7*D2 - B1
        ];
    }

    // ---- VAL-3a: Zare & Bruland 2006 sec. 4.6, Table 7 NTNU column ------------------------------------------------
    public static void Val3NtnuModelRound()
    {
        // ENG-45 (owner-approved 2026-12-12): the worked example loads its key holes (lifters, outer cut holes) with 38 mm
        // cartridges at 1.36 kg/m (Jimeno 1995 sec. 22.4.1); the engine takes one main product, so the round uses 38 mm.
        // With 32 mm everywhere the round was compared at about 70 % of the published charge concentration.
        BlastDesign design = Calculate(38);
        List<BlastHole> charged = Zone(design, h => h.Group != HoleGroupType.Empty);
        double drilledMetres = charged.Sum(h => h.Length);
        List<Row> rows = HeaderRows(design);
        rows.AddRange(
        [
            // Zare & Bruland 2006 Table 7, NTNU column: total blast holes 45.
            Relative("Total blast holes (charged)", 45, charged.Count, 0.10),
            // Table 7, NTNU column: specific drilling 2.5. The paper's header says dm/m3, but the Swedish column 2.2 = 128 m / 58.5 m3
            // shows the unit is m/m3. Measured = total drilled metres of all non-empty holes / 58.5 m3 (19.5 m2 x 3.0 m).
            Relative("Specific drilling, published basis", 2.5, drilledMetres / PublishedVolume, 0.10, " m/m3"),
            // Table 7, NTNU column: specific charging 1.7 kg/m3 (published volume 58.5 m3).
            Relative("Specific charging, published basis", 1.7, design.TotalExplosiveKg / PublishedVolume, 0.10, " kg/m3"),
            Info("Specific charge (result, engine advance)", "1.7 kg/m3", F(TraceValue(design, "Specific charge (result)")) + " kg/m3", "0.90 L basis (45 mm)"),
            Info("Specific drilling (result, engine adv.)", "2.5 m/m3", F(TraceValue(design, "Specific drilling (result)")) + " m/m3", "0.90 L basis (45 mm)"),
            // Zare Table 6, NTNU column: cut burdens B1-B4 0.13 / 0.16 / 0.30 / 0.55 m, 4th quadrangle side 1.25 m. ENG-22: the engine now builds the
            // NTNU 2A-05 incremental cut (Fig. 3.8 burden vs basic width), which has its own stage numbering: info only.
            Info("Cut burden, corner stage (NTNU Table 6 B2-B3 0.16-0.30 m)", "0.16-0.30 m", F(TraceValue(design, "Cut stage 2 burden V"), "0.000") + " m", "engine: NTNU incremental cut"),
            Info("Cut burden, outer pair (NTNU Table 6 B4 0.55 m)", "0.55 m", F(TraceValue(design, "Cut stage 3 burden V"), "0.000") + " m", "engine: NTNU incremental cut"),
            Info("Holes - cut", "-", N(Zone(design, h => h.Group == HoleGroupType.Cut).Count)),
            Info("Holes - empty", "1", N(Zone(design, h => h.Group == HoleGroupType.Empty).Count)),
            Info("Holes - lifters", "-", N(Zone(design, h => h.Group == HoleGroupType.Lifter).Count)),
            Info("Holes - contour", "-", N(Zone(design, h => h.Group == HoleGroupType.Contour).Count)),
            Info("Holes - row nearest contour", "-", N(Zone(design, IsRowNearest).Count)),
            Info("Holes - stoping", "-", N(Zone(design, IsEaser).Count)),
            // Zare Table 4 (NTNU burdens, 45 mm, L 5 m; Good / Poor, Medium = midpoint). The engine also applies the kbl
            // L-correction, so L = 3.2 m raises burdens about 3-4 % (Zare sec. 4.2): not a defect, info only.
            Info("Lifter burden B (Table 4)", "0.9 (1.0/0.8)", F(TraceValue(design, "Lifter burden B"), "0.00") + " m", "kbl +3-4 % at L 3.2"),
            Info("Stoping burden B (Table 4)", "1.075 (1.15/1.0)", F(TraceValue(design, "Stoping burden B"), "0.00") + " m", "kbl +3-4 % at L 3.2"),
            Info("Row-nearest-contour burden B (Table 4)", "0.95 (1.0/0.9)", F(TraceValue(design, "Row-nearest-contour burden B"), "0.00") + " m", "kbl +3-4 % at L 3.2"),
            Info("Contour burden B (Table 4)", "0.85 (0.9/0.8)", F(TraceValue(design, "Contour burden B"), "0.00") + " m", "kbl +3-4 % at L 3.2")
        ]);
        PrintAndAssert("VAL-3a Zare & Bruland 2006 sec. 4.6 NTNU model (D-shape 4.5 x 4.5 m, 19.5 m2, Medium, 45 mm, L 3.2 m, 1 x 102 mm)", design, rows);
    }

    // ---- VAL-3b: Holmberg 1982 four-section cut, Jimeno 1995 sec. 22.4.1 ------------------------------------------
    // ENG-22: the NTNU engine no longer builds the Jimeno/Holmberg four-section quadrangle cut (it stays only as the "Cut quadrangle 1
    // burden B1 (Holmberg/Lee cross-check only)" trace row and on the same-size-relief path), so this Holmberg reference stays known-failing.
    public static void Val3HolmbergCut()
    {
        BlastDesign design = Calculate();
        List<BlastHole> cut = Zone(design, h => h.Group == HoleGroupType.Cut);
        List<Row> rows = HeaderRows(design);
        rows.AddRange(
        [
            // Jimeno 1995 sec. 22.4.1: B1 = 1.7 * D2 = 0.17 m less drilling deviation = 0.12 m (practical); B2 0.16; B3 0.37; B4 0.62.
            Within("Cut burden B1", 0.12, TraceValue(design, "Cut quadrangle 1 burden B1"), 0.03, " m"),
            Within("Cut burden B2", 0.16, TraceValue(design, "Cut quadrangle 2 burden B2"), 0.03, " m"),
            Relative("Cut burden B3", 0.37, TraceValue(design, "Cut quadrangle 3 burden B3"), 0.10, " m"),
            Relative("Cut burden B4", 0.62, TraceValue(design, "Cut quadrangle 4 burden B4"), 0.10, " m"),
            // Jimeno 1995 sec. 22.4.1: quadrangle opening widths A'h 0.17 / 0.35 / 0.77 / 1.42 m. Engine "side An" is compared;
            // the 4th side is checked, the others are shown as info.
            Info("Quadrangle side 1st (A'h 0.17)", "0.17 m", F(TraceValue(design, "Cut quadrangle 1 side A1"), "0.000") + " m"),
            Info("Quadrangle side 2nd (A'h 0.35)", "0.35 m", F(TraceValue(design, "Cut quadrangle 2 side A2"), "0.000") + " m"),
            Info("Quadrangle side 3rd (A'h 0.77)", "0.77 m", F(TraceValue(design, "Cut quadrangle 3 side A3"), "0.000") + " m"),
            Relative("Quadrangle side 4th (A'h 1.42)", 1.42, TraceValue(design, "Cut quadrangle 4 side A4"), 0.10, " m"),
            // Jimeno 1995 sec. 22.4.1: 4 holes per quadrangle x 4 = 16 cut holes.
            Within("Cut holes (4 x 4)", 16, cut.Count, 0),
            // Jimeno 1995 sec. 22.4.1: charge per hole by quadrangle 1.59 / 2.62 / 3.67 / 3.67 kg. Engine: charged cut holes sorted
            // by charge, grouped in fours (quadrangle membership is not stored on the hole).
            .. new[] { 1.59, 2.62, 3.67, 3.67 }.Select((pub, i) =>
            {
                List<double> kg = cut.Where(h => h.Group == HoleGroupType.Cut).Select(h => h.ChargeKg).OrderBy(x => x).ToList();
                double m = kg.Count >= 4 * (i + 1) ? kg.Skip(4 * i).Take(4).Average() : double.NaN;
                return Info($"Charge per hole, quadrangle {i + 1}", F(pub) + " kg", F(m) + " kg", "sorted-by-charge proxy");
            }),
            // Jimeno 1995 sec. 22.4.1: cut stemming T = 10 * D = 0.45 m (NTNU uses 0.1 L - different model).
            Info("Cut stemming T", "0.45 m", F(cut.Count == 0 ? double.NaN : cut.Average(h => h.Length - h.BottomChargeLength - h.ColumnChargeLength)) + " m", "NTNU: 0.1 L"),
            // Remainder of the published Swedish design (Jimeno 1995 sec. 22.4.1), engine is NTNU for these zones: info only.
            Info("Lifters, holes (published 5, B 1.14 m)", "5", N(Zone(design, h => h.Group == HoleGroupType.Lifter).Count)),
            Info("Roof contour holes (published 8)", "8", N(Zone(design, h => h.Group == HoleGroupType.Contour).Count), "wall+roof, engine total"),
            Info("Roof contour S 0.68 m / B 0.62 m", "0.68 / 0.62 m", F(TraceValue(design, "Contour spacing S"), "0.00") + " / " + F(TraceValue(design, "Contour burden B"), "0.00") + " m"),
            Info("Wall contour holes (published 6)", "6", "incl. above"),
            Info("Stoping holes (published 5)", "5", N(Zone(design, h => IsRowNearest(h) || IsEaser(h)).Count)),
            Info("Total holes (published 40)", "40", N(design.Pattern.Holes.Count(h => h.Group != HoleGroupType.Empty))),
            Info("Total charge (published 111.6 kg)", "111.6 kg", F(design.TotalExplosiveKg, "0.0") + " kg"),
            Info("Total drilled (published 128 m)", "128 m", F(Zone(design, h => h.Group != HoleGroupType.Empty).Sum(h => h.Length), "0") + " m"),
            Info("Specific charge (published 1.9)", "1.9 kg/m3", F(design.TotalExplosiveKg / PublishedVolume) + " kg/m3", "published basis 58.5 m3"),
            Info("Specific drilling (published 2.2)", "2.2 m/m3", F(Zone(design, h => h.Group != HoleGroupType.Empty).Sum(h => h.Length) / PublishedVolume) + " m/m3", "published basis 58.5 m3")
        ]);
        PrintAndAssert("VAL-3b Holmberg 1982 four-section cut (Jimeno 1995 sec. 22.4.1, 19.5 m2)", design, rows);
    }
}
