using NepalBlastDesigner.Core;
using NepalBlastDesigner.Data;
using NepalBlastDesigner.Engine;

// ENG-16 part 2: NTNU zone geometry from 2A-05 Tables 3.2/3.3, the kbl of Figs. 3.10/3.11, the closure check,
// the Fig. 3.7 relief area and the two new inputs. Each new value is asserted together with its trace entry.
internal static class Eng16Part2Tests
{
    private const double Tol = 1e-9;

    private static bool Near(double a, double b, double tol = Tol) => Math.Abs(a - b) <= tol;

    private static DesignTraceEntry Trace(BlastDesign d, string item) =>
        d.MethodTrace.SingleOrDefault(t => t.Item == item) ?? throw new InvalidOperationException($"Missing trace entry '{item}'.");

    private static DesignInput Parallel(double w, double h, double advance, double dMm = 48, SprBlastability spr = SprBlastability.Poor)
    {
        DesignInput input = TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, w, h, advance);
        input.HoleDiameter = dMm;
        input.SprClass = spr;
        // DesignEngine.Calculate derives SprClass from the rock class (Q / RMR), which would override the class set above; the
        // class is therefore set explicitly and Q / RMR are cleared, so that the blastability the test names is the one used.
        input.QValue = 0;
        input.RMR = 0;
        input.RockMassQualityClass = spr switch { SprBlastability.Poor => 2, SprBlastability.Good => 5, _ => 3 };
        input.EmptyHoleDiameter = 127;
        input.EmptyHoleCount = 0;
        input.MaxPracticalDepth = 8.0;
        return input;
    }

    public static void BasisValuesInterpolateInDiameter()
    {
        // 48 mm row, Table 3.2 (PDF p.41): the owner-verified values.
        double Fs(double d, SprBlastability s) => NtnuBurdenSpacingCatalog.StopingAreaAt5m(d, s);
        Check.That(Near(Fs(48, SprBlastability.Good), 1.8) && Near(Fs(48, SprBlastability.Poor), 1.3), "48 mm Fs must be 1.8 / 1.3 m2.");
        Check.That(Near(NtnuBurdenSpacingCatalog.BurdenAt5m(HoleGroupType.Stoping, 48, SprBlastability.Good), Math.Sqrt(1.8 / 1.2)), "48 mm stoping B = sqrt(Fs/1.2).");
        Check.That(Near(NtnuBurdenSpacingCatalog.SpacingAt5m(HoleGroupType.Stoping, 48, SprBlastability.Good), 1.2 * Math.Sqrt(1.8 / 1.2)), "48 mm stoping S = 1.2 B.");
        foreach ((HoleGroupType g, SprBlastability s, double b, double e) in new[]
        {
            (HoleGroupType.Lifter, SprBlastability.Good, 1.0, 1.0), (HoleGroupType.Lifter, SprBlastability.Poor, 0.8, 0.8),
            (HoleGroupType.Auxiliary, SprBlastability.Good, 1.0, 1.1), (HoleGroupType.Auxiliary, SprBlastability.Poor, 0.9, 1.0),
        })
        {
            Check.That(Near(NtnuBurdenSpacingCatalog.BurdenAt5m(g, 48, s), b) && Near(NtnuBurdenSpacingCatalog.SpacingAt5m(g, 48, s), e), $"48 mm {g} {s} must be {b}/{e}.");
        }
        // Contour 48 mm: V 0.8-1.0 good / 0.7-0.9 poor, E 0.7-1.0 good / 0.6-0.9 poor (low end at 20 m2, high end at 120 m2).
        Check.That(Near(NtnuBurdenSpacingCatalog.BurdenAt5m(HoleGroupType.Contour, 48, SprBlastability.Good, 20), 0.8)
            && Near(NtnuBurdenSpacingCatalog.BurdenAt5m(HoleGroupType.Contour, 48, SprBlastability.Poor, 120), 0.9)
            && Near(NtnuBurdenSpacingCatalog.SpacingAt5m(HoleGroupType.Contour, 48, SprBlastability.Poor, 20), 0.6)
            && Near(NtnuBurdenSpacingCatalog.SpacingAt5m(HoleGroupType.Contour, 48, SprBlastability.Good, 120), 1.0), "48 mm contour interval ends.");
        // 64 mm = Table 3.3, unchanged values.
        Check.That(Near(Fs(64, SprBlastability.Good), 2.6) && Near(Fs(64, SprBlastability.Poor), 1.8), "64 mm Fs must stay 2.6 / 1.8 m2.");
        Check.That(Near(NtnuBurdenSpacingCatalog.BurdenAt5m(HoleGroupType.Auxiliary, 64, SprBlastability.Good), 1.3) && Near(NtnuBurdenSpacingCatalog.SpacingAt5m(HoleGroupType.Auxiliary, 64, SprBlastability.Good), 1.4), "64 mm row nearest.");
        // Linear interpolation in diameter: 46.5 mm is half way between 45 and 48; 56 mm half way between 48 and 64.
        Check.That(Near(Fs(46.5, SprBlastability.Good), 0.5 * (1.6 + 1.8)), "46.5 mm Fs interpolates 45 -> 48 mm.");
        Check.That(Near(Fs(56, SprBlastability.Good), 0.5 * (1.8 + 2.6)), "56 mm Fs interpolates 48 -> 64 mm.");
        Check.That(Near(NtnuBurdenSpacingCatalog.BurdenAt5m(HoleGroupType.Lifter, 56, SprBlastability.Good), 0.5 * (1.0 + 1.3)), "56 mm lifter B interpolates 48 -> 64 mm.");
        // Clamped outside 45-64 mm.
        Check.That(Near(Fs(30, SprBlastability.Good), 1.6) && Near(Fs(89, SprBlastability.Good), 2.6), "Fs clamps to the 45 / 64 mm rows.");
        Check.That(NtnuBurdenSpacingCatalog.IsDiameterOutsideTables(44.9) && NtnuBurdenSpacingCatalog.IsDiameterOutsideTables(64.1)
            && !NtnuBurdenSpacingCatalog.IsDiameterOutsideTables(45) && !NtnuBurdenSpacingCatalog.IsDiameterOutsideTables(64), "Clamp flag boundaries.");
    }

    public static void MediumIsTheMidpointOfGoodAndPoor()
    {
        foreach (double d in new[] { 45.0, 48.0, 56.0, 64.0 })
        {
            foreach (HoleGroupType g in new[] { HoleGroupType.Lifter, HoleGroupType.Auxiliary, HoleGroupType.Stoping, HoleGroupType.Contour })
            {
                double bm = NtnuBurdenSpacingCatalog.BurdenAt5m(g, d, SprBlastability.Medium, 50);
                double sm = NtnuBurdenSpacingCatalog.SpacingAt5m(g, d, SprBlastability.Medium, 50);
                double bg = NtnuBurdenSpacingCatalog.BurdenAt5m(g, d, SprBlastability.Good, 50), bp = NtnuBurdenSpacingCatalog.BurdenAt5m(g, d, SprBlastability.Poor, 50);
                double sg = NtnuBurdenSpacingCatalog.SpacingAt5m(g, d, SprBlastability.Good, 50), sp = NtnuBurdenSpacingCatalog.SpacingAt5m(g, d, SprBlastability.Poor, 50);
                if (g == HoleGroupType.Stoping)
                {
                    // Stoping is tabulated as Fs: the midpoint is taken on Fs, then B = sqrt(Fs/1.2).
                    double fs = 0.5 * (NtnuBurdenSpacingCatalog.StopingAreaAt5m(d, SprBlastability.Good) + NtnuBurdenSpacingCatalog.StopingAreaAt5m(d, SprBlastability.Poor));
                    Check.That(Near(NtnuBurdenSpacingCatalog.StopingAreaAt5m(d, SprBlastability.Medium), fs) && Near(bm, Math.Sqrt(fs / 1.2)), $"Medium Fs at {d} mm.");
                }
                else Check.That(Near(bm, 0.5 * (bg + bp)) && Near(sm, 0.5 * (sg + sp)), $"Medium {g} at {d} mm must be the midpoint of Good and Poor.");
                Check.That(bm > bp - Tol && bm < bg + Tol, $"Medium {g} burden lies between Poor and Good.");
            }
        }
        Check.That(Near(NtnuBurdenSpacingCatalog.StopingAreaAt5m(48, SprBlastability.Medium), 1.55), "48 mm Medium Fs = (1.8 + 1.3)/2.");
        // Engine: the stoping Fs of a Medium design is the midpoint and the trace says so.
        BlastDesign medium = DesignEngine.Calculate(Parallel(6.4, 6.15, 3.6, 45, SprBlastability.Medium));
        DesignTraceEntry basis = Trace(medium, "NTNU table hole-diameter basis");
        Check.That(basis.Formula.Contains("midpoint of Good and Poor", StringComparison.Ordinal), "Trace must label Medium as the midpoint.");
    }

    public static void ContourInterpolatesByFaceArea()
    {
        foreach (SprBlastability s in new[] { SprBlastability.Good, SprBlastability.Poor })
        {
            double lo = s == SprBlastability.Good ? 0.8 : 0.7, hi = lo + 0.2; // burden interval, 45/48 mm
            double sLo = s == SprBlastability.Good ? 0.7 : 0.6, sHi = s == SprBlastability.Good ? 1.0 : 0.9;
            Check.That(Near(NtnuBurdenSpacingCatalog.BurdenAt5m(HoleGroupType.Contour, 45, s, 20), lo), $"{s} contour B at 20 m2 = low end.");
            Check.That(Near(NtnuBurdenSpacingCatalog.BurdenAt5m(HoleGroupType.Contour, 45, s, 70), 0.5 * (lo + hi)), $"{s} contour B at 70 m2 = midpoint.");
            Check.That(Near(NtnuBurdenSpacingCatalog.BurdenAt5m(HoleGroupType.Contour, 45, s, 120), hi), $"{s} contour B at 120 m2 = high end.");
            Check.That(Near(NtnuBurdenSpacingCatalog.SpacingAt5m(HoleGroupType.Contour, 45, s, 20), sLo) && Near(NtnuBurdenSpacingCatalog.SpacingAt5m(HoleGroupType.Contour, 45, s, 120), sHi), $"{s} contour S ends.");
            Check.That(Near(NtnuBurdenSpacingCatalog.BurdenAt5m(HoleGroupType.Contour, 45, s, 45), lo + 0.25 * (hi - lo)), $"{s} contour B at 45 m2 is a quarter of the way.");
            Check.That(Near(NtnuBurdenSpacingCatalog.BurdenAt5m(HoleGroupType.Contour, 45, s, 5), lo) && Near(NtnuBurdenSpacingCatalog.BurdenAt5m(HoleGroupType.Contour, 45, s, 400), hi), $"{s} contour B clamps outside 20-120 m2.");
        }
        // The default (no face area) is the interval midpoint, as before.
        Check.That(Near(NtnuBurdenSpacingCatalog.BurdenAt5m(HoleGroupType.Contour, 45, SprBlastability.Good), 0.9), "No face area: midpoint.");
        // Engine: three face sizes, the trace carries the area and the fraction used.
        foreach ((double w, double h) in new[] { (4.0, 3.8), (6.4, 6.15), (11.0, 9.5) })
        {
            BlastDesign d = DesignEngine.Calculate(Parallel(w, h, 3.0, 45, SprBlastability.Good));
            double fraction = Math.Clamp((d.FaceArea - 20.0) / 100.0, 0.0, 1.0);
            DesignTraceEntry s = Trace(d, "Contour spacing S");
            Check.That(s.Formula.Contains($"face area {d.FaceArea:F1} m2 (fraction {fraction:F2})", StringComparison.Ordinal), $"Contour spacing trace must show area {d.FaceArea:F1} and fraction {fraction:F2}: {s.Formula}");
            Check.That(Trace(d, "Contour burden B").Formula.Contains($"fraction {fraction:F2}", StringComparison.Ordinal), "Contour burden trace must show the fraction.");
        }
    }

    public static void KblComesFromTheFig310Inset()
    {
        foreach (DrillingSkillLevel skill in Enum.GetValues<DrillingSkillLevel>())
        {
            DesignInput input = Parallel(6.1, 5.575, 0.90 * 4.3);
            input.SkillLevel = skill;
            BlastDesign d = DesignEngine.Calculate(input);
            double L = Trace(d, "Four-section cut drill depth L").Value;
            DesignTraceEntry kbl = Trace(d, "Kbl length-correction factor");
            Check.That(Near(kbl.Value, Math.Round(NtnuDrillHoleCountCatalog.Kbl(L, skill, 48), 3)), $"{skill}: kbl trace {kbl.Value} must equal the Fig. 3.10 inset value.");
            Check.That(kbl.Formula.Contains(skill.ToString(), StringComparison.Ordinal), "kbl trace names the skill level.");
            Check.That(Near(Trace(d, "Drilling skill level (kbl)").Value, (int)skill), "Skill level trace value.");
        }
        DesignInput lowIn = Parallel(6.1, 5.575, 0.90 * 4.3); lowIn.SkillLevel = DrillingSkillLevel.Low;
        DesignInput highIn = Parallel(6.1, 5.575, 0.90 * 4.3); highIn.SkillLevel = DrillingSkillLevel.High;
        Check.That(Trace(DesignEngine.Calculate(lowIn), "Kbl length-correction factor").Value != Trace(DesignEngine.Calculate(highIn), "Kbl length-correction factor").Value, "Low and High skill must give different kbl at L = 4.3 m.");
        // Outside the plotted inset (Fig. 3.10: 3.0-5.5 m) the trace says so.
        BlastDesign shortRound = DesignEngine.Calculate(Parallel(6.1, 5.575, 2.0));
        Check.That(Trace(shortRound, "Kbl length-correction factor").Formula.Contains("CLAMPED", StringComparison.Ordinal), "A round shorter than the plotted inset is traced as clamped.");
    }

    public static void ClosureCheckTracesNecessaryActualAndDeviation()
    {
        foreach ((ContourQualityClass q, double factor) in new[] { (ContourQualityClass.WaterTunnel, 0.95), (ContourQualityClass.ProductQuality, 1.00), (ContourQualityClass.ContourBlasting, 1.08) })
        {
            DesignInput input = Parallel(6.1, 5.575, 0.90 * 4.3);
            input.SkillLevel = DrillingSkillLevel.High;
            input.ContourQuality = q;
            BlastDesign d = DesignEngine.Calculate(input);
            double L = Trace(d, "Four-section cut drill depth L").Value;
            double expected = NtnuDrillHoleCountCatalog.ChartHoleCount(d.FaceArea, SprBlastability.Poor, 48) * NtnuDrillHoleCountCatalog.Kbl(Math.Round(L, 2) == L ? L : L, DrillingSkillLevel.High, 48) * factor;
            DesignTraceEntry necessary = Trace(d, "NTNU closure: necessary holes N_necessary");
            Check.That(Near(necessary.Value, Math.Round(expected, 1), 0.11), $"{q}: N_necessary {necessary.Value} vs {expected:F2}; area {d.FaceArea}, L {L}, trace: {necessary.Formula}");
            Check.That(necessary.Formula.Contains($"x {factor:F2} ({q})", StringComparison.Ordinal), $"{q}: the quality factor must be traced: {necessary.Formula}");
            int actual = d.Pattern.Holes.Count(h => h.Group != HoleGroupType.Empty);
            DesignTraceEntry act = Trace(d, "NTNU closure: actual holes N_actual");
            Check.That(Near(act.Value, actual), $"{q}: N_actual {act.Value} vs counted {actual}.");
            DesignTraceEntry dev = Trace(d, "NTNU closure: deviation");
            Check.That(Near(dev.Value, Math.Round((actual - necessary.Value) / necessary.Value * 100.0, 1), 0.15), $"{q}: deviation {dev.Value} %.");
            bool warn = Math.Abs(dev.Value) > 10.0 + 0.2;
            bool tooClose = Math.Abs(Math.Abs(dev.Value) - 10.0) <= 0.2;
            Check.That(tooClose || d.Warnings.Any(w => w.Code == "W140") == warn, $"{q}: W140 must fire exactly when |deviation| {dev.Value} % > 10 %.");
        }
    }

    public static void ClosureWarningFiresAndStaysQuiet()
    {
        // Direct: the warning rule is |deviation| > 10 %.
        BlastDesign probe = new();
        NtnuMethodEngine.AddClosureWarning(probe, 10.0);
        NtnuMethodEngine.AddClosureWarning(probe, -9.9);
        Check.That(probe.Warnings.Count == 0, "No W140 at or below 10 %.");
        NtnuMethodEngine.AddClosureWarning(probe, 10.1);
        NtnuMethodEngine.AddClosureWarning(probe, -12.0);
        Check.That(probe.Warnings.Count == 2 && probe.Warnings.All(w => w.Code == "W140"), "W140 above 10 %, both signs.");
        Check.That(!WarningsEngine.IsRaisedByAnalyse("W140") && !WarningsEngine.IsRaisedByAnalyse("W139"), "W139/W140 are carried over by Recalculate, not raised by Analyse.");
        // Engine: over a sweep the W140 flag must agree with the traced deviation.
        int fired = 0, quiet = 0;
        foreach ((double w, double h) in new[] { (4.0, 3.8), (5.5, 5.2), (6.4, 6.15), (8.6, 7.76), (11.0, 9.5) })
        foreach (SprBlastability s in Enum.GetValues<SprBlastability>())
        {
            BlastDesign d = DesignEngine.Calculate(Parallel(w, h, 3.0, 45, s));
            double dev = Trace(d, "NTNU closure: deviation").Value;
            if (Math.Abs(Math.Abs(dev) - 10.0) <= 0.06) continue; // rounding of the traced value
            bool has = d.Warnings.Any(x => x.Code == "W140");
            Check.That(has == Math.Abs(dev) > 10.0, $"{w}x{h} {s}: deviation {dev} % but W140 = {has}.");
            if (has) fired++; else quiet++;
        }
        // Every pattern of this sweep has 18-45 % more holes than 2A-05 asks for, so the engine side only shows the "fires" branch;
        // the quiet branch is the direct call above (a measured finding, reported with ENG-16 part 2).
        Check.That(fired > 0, $"The sweep must show W140 firing (fired {fired}, quiet {quiet}).");
        // The V-cut path has no closure check.
        DesignInput v = TestInputs.Outcome(CutMethod.Wedge, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0);
        Check.That(!DesignEngine.Calculate(v).MethodTrace.Any(t => t.Item.StartsWith("NTNU closure", StringComparison.Ordinal)), "V-cut path must not carry the NTNU closure trace.");
    }

    public static void ReliefAreaComesFromFig37()
    {
        DesignInput input = Parallel(6.1, 5.575, 0.90 * 4.3);
        BlastDesign d = DesignEngine.Calculate(input);
        double L = Trace(d, "Four-section cut drill depth L").Value;
        double need = NtnuReliefAreaCatalog.NecessaryLargeHoleAreaCm2(L, SprBlastability.Poor, 48);
        DesignTraceEntry required = Trace(d, "Required relief-hole area (Fig. 3.7)");
        Check.That(Near(required.Value, Math.Round(need, 0), 1.0), $"Required area {required.Value} vs Fig. 3.7 {need:F1}.");
        Check.That(required.Source.Contains("Fig. 3.7", StringComparison.Ordinal) && required.Formula.Contains("inside the plotted range", StringComparison.Ordinal), "Required area trace cites Fig. 3.7.");
        DesignTraceEntry count = Trace(d, "Relief hole count (auto from required area)");
        double requestedL = input.Advance / 0.90;
        int expectedCount = Math.Clamp(NtnuReliefAreaCatalog.LargeHoleCount(NtnuReliefAreaCatalog.NecessaryLargeHoleAreaCm2(requestedL, SprBlastability.Poor, 48), 127), 1, 4);
        Check.That(Near(count.Value, expectedCount) && d.Pattern.Holes.Count(h => h.Group == HoleGroupType.Empty) == expectedCount, $"Auto relief count {count.Value} vs {expectedCount}.");
        // Medium reads the mean of the two plotted curves, 64 mm holes read the 64 mm family.
        BlastDesign m = DesignEngine.Calculate(Parallel(8.6, 7.76, 0.96 * 5.0, 64, SprBlastability.Medium));
        Check.That(Near(Trace(m, "Required relief-hole area (Fig. 3.7)").Value, Math.Round(NtnuReliefAreaCatalog.NecessaryLargeHoleAreaCm2(Trace(m, "Four-section cut drill depth L").Value, SprBlastability.Medium, 64), 0), 1.0), "64 mm Medium relief area.");
        // Outside the plotted range of the 48 mm curves (2.5-5.0 m) the value is clamped and the trace says so.
        BlastDesign clamped = DesignEngine.Calculate(Parallel(6.1, 5.575, 0.90 * 6.0));
        Check.That(Trace(clamped, "Required relief-hole area (Fig. 3.7)").Formula.Contains("CLAMPED", StringComparison.Ordinal), "A drilled length beyond Fig. 3.7 must be traced as clamped.");
        Check.That(Trace(clamped, "Relief hole count (auto from required area)").Formula.Contains("CLAMPED", StringComparison.Ordinal), "The auto count trace says clamped too.");
        // W114 uses the Fig. 3.7 area.
        DesignInput forced = Parallel(6.1, 5.575, 0.90 * 4.3);
        forced.EmptyHoleCount = 1;
        forced.EmptyHoleDiameter = 76;
        BlastDesign f = DesignEngine.Calculate(forced);
        double supplied = Trace(f, "Supplied relief-hole area").Value, req = Trace(f, "Required relief-hole area (Fig. 3.7)").Value;
        Check.That(supplied < req && f.Warnings.Any(w => w.Code == "W114"), $"One 76 mm hole ({supplied} cm2) is below Fig. 3.7 ({req} cm2): W114 expected.");
    }

    public static void DiameterOutsideTablesIsTracedAndWarned()
    {
        foreach (double dMm in new[] { 38.0, 76.0 })
        {
            BlastDesign d = DesignEngine.Calculate(Parallel(6.4, 6.15, 3.0, dMm, SprBlastability.Medium));
            Check.That(d.Warnings.Count(w => w.Code == "W139") == 1, $"{dMm} mm: W139 expected once.");
            DesignTraceEntry basis = Trace(d, "NTNU table hole-diameter basis");
            Check.That(Near(basis.Value, dMm < 45 ? 45 : 64) && basis.Formula.Contains("CLAMPED", StringComparison.Ordinal), $"{dMm} mm: traced clamp to the nearest row: {basis.Formula}");
        }
        foreach (double dMm in new[] { 45.0, 48.0, 51.0, 64.0 })
        {
            BlastDesign d = DesignEngine.Calculate(Parallel(6.4, 6.15, 3.0, dMm, SprBlastability.Medium));
            Check.That(!d.Warnings.Any(w => w.Code == "W139"), $"{dMm} mm: no W139 inside 45-64 mm.");
            Check.That(Near(Trace(d, "NTNU table hole-diameter basis").Value, dMm), $"{dMm} mm: basis diameter traced.");
        }
    }

    public static void NewInputsDefaultAndRoundTrip()
    {
        DesignInput fresh = new();
        Check.That(fresh.SkillLevel == DrillingSkillLevel.Medium && fresh.ContourQuality == ContourQualityClass.ProductQuality, "Defaults: Medium skill, ProductQuality.");
        string dir = Path.Combine(Path.GetTempPath(), "nbd_eng16p2_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            DesignInput input = Parallel(6.4, 6.15, 3.0);
            input.SkillLevel = DrillingSkillLevel.High;
            input.ContourQuality = ContourQualityClass.ContourBlasting;
            string nbdproj = Path.Combine(dir, "p.nbdproj");
            LocalProjectStore store = new();
            store.SaveProjectAsync(nbdproj, new ProjectDocument { Input = input }).GetAwaiter().GetResult();
            Check.That(File.ReadAllText(nbdproj).Contains("\"ContourBlasting\"", StringComparison.Ordinal), "Enum names are written.");
            ProjectDocument back = store.LoadProjectAsync(nbdproj).GetAwaiter().GetResult();
            Check.That(back.Input is { SkillLevel: DrillingSkillLevel.High, ContourQuality: ContourQualityClass.ContourBlasting }, ".nbdproj round trip of SkillLevel and ContourQuality.");
            string nbddb = Path.Combine(dir, "p.nbddb");
            new SqliteProjectDatabase(nbddb).SaveDocumentAsync(new ProjectDocument { Input = input }).GetAwaiter().GetResult();
            ProjectDocument fromDb = new SqliteProjectDatabase(nbddb).LoadDocumentAsync().GetAwaiter().GetResult();
            Check.That(fromDb.Input is { SkillLevel: DrillingSkillLevel.High, ContourQuality: ContourQualityClass.ContourBlasting }, "SQLite round trip of SkillLevel and ContourQuality.");
            // A file written before these inputs existed loads with the defaults.
            string old = Path.Combine(dir, "old.nbdproj");
            File.WriteAllText(old, """
            { "Format": "nbdproj", "Version": "1.7", "Project": { "ProjectName": "Old" }, "Input": { "ProjectName": "Old", "Advance": 3.0, "SprClass": "Poor" } }
            """);
            ProjectDocument oldBack = store.LoadProjectAsync(old).GetAwaiter().GetResult();
            Check.That(oldBack.Input is { SkillLevel: DrillingSkillLevel.Medium, ContourQuality: ContourQualityClass.ProductQuality }, "An old file gets the defaults.");
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(dir, true);
        }
    }

    public static void RunAll()
    {
        BasisValuesInterpolateInDiameter();
        MediumIsTheMidpointOfGoodAndPoor();
        ContourInterpolatesByFaceArea();
        KblComesFromTheFig310Inset();
        ClosureCheckTracesNecessaryActualAndDeviation();
        ClosureWarningFiresAndStaysQuiet();
        ReliefAreaComesFromFig37();
        DiameterOutsideTablesIsTracedAndWarned();
        NewInputsDefaultAndRoundTrip();
    }
}
