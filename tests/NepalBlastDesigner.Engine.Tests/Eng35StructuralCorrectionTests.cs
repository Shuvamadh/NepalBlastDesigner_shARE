using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

// ENG-35: structural correction factors from the dominant joint orientation are applied to the
// design and traced, not only reported.
internal static class Eng35StructuralCorrectionTests
{
    private static DesignInput Face(double dipDirection, double dipAngle, CutMethod cut = CutMethod.BurnParallel)
    {
        DesignInput i = cut == CutMethod.Wedge
            ? TestInputs.Shape(GeometryType.DShapeTunnel, 4.3, 4.0, 3.0, CutMethod.Wedge)
            : TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.2, 6.5, 3.5);
        i.AzimuthDegrees = 90;
        i.IsFoliated = true;
        i.DominantDipDirectionDeg = dipDirection;
        i.DominantDipAngleDeg = dipAngle;
        return i;
    }

    private static double Kg(BlastDesign d, HoleGroupType g) => d.Pattern.Holes.Where(h => h.Group == g).Sum(h => h.ChargeKg);
    private static int Count(BlastDesign d, HoleGroupType g) => d.Pattern.Holes.Count(h => h.Group == g);
    private static DesignTraceEntry? Trace(BlastDesign d, string item) => d.MethodTrace.FirstOrDefault(t => t.Item == item);

    public static void SteepParallelShortensRoundAndRaisesCutCharge()
    {
        // Strike 090 = the drive azimuth (DD 180), dip 75: RMR89 very unfavourable (-12) ->
        // cut x1.05, round x0.90 (pull x0.90); stoping and contour unchanged.
        DesignInput input = Face(180, 75);
        BlastDesign d = DesignEngine.Calculate(input);
        Check.That(Math.Abs(input.Advance - 3.5) < 1e-9 && Math.Abs(input.CutChargeMultiplier - 1.0) < 1e-9, "Calculate changed the caller's input.");
        Check.That(Math.Abs(d.Input.Advance - 3.5 * 0.90) < 0.006, $"Round not shortened by 0.90: {d.Input.Advance}");
        Check.That(Math.Abs(d.Input.CutChargeMultiplier - 1.05) < 1e-9, $"Cut charge factor not applied: {d.Input.CutChargeMultiplier}");
        foreach (string item in new[] { "Structural orientation class (RMR89, Bieniawski 1989)", "Structural cut charge factor (applied)", "Structural round length factor (applied)" })
            Check.That(Trace(d, item) is { } t && t.Source == StructuralCorrection.Source, $"Missing or unlabelled trace entry: {item}");
    }

    public static void SteepAcrossWithDipChangesOnlyStopingCharge()
    {
        foreach (CutMethod cut in new[] { CutMethod.BurnParallel, CutMethod.Wedge })
        {
            // Strike 000 across the 090 drive, DD 090 (with dip), dip 75: very favourable (0), stoping x0.95 only.
            BlastDesign none = DesignEngine.Calculate(Unfoliated(Face(double.NaN, double.NaN, cut)));
            BlastDesign across = DesignEngine.Calculate(Face(90, 75, cut));
            Check.That(Trace(across, "Structural contour spacing factor (applied)") is null, $"{cut}: contour spacing must not change.");
            Check.That(Trace(across, "Structural contour charge factor (applied)") is null, $"{cut}: contour charge must not change.");
            Check.That(Trace(across, "Structural stoping charge factor (applied)")?.Value is 0.95, $"{cut}: stoping charge factor not traced as 0.95.");
            Check.That(Trace(across, "Structural orientation class (RMR89, Bieniawski 1989)")?.Value is 0, $"{cut}: orientation class not traced with adjustment 0.");
            Check.That(Math.Abs(across.Input.Advance - none.Input.Advance) < 1e-9, $"{cut}: advance changed.");
            double sNone = none.MethodTrace.First(t => t.Item == "Contour spacing S").Value;
            double sAcross = across.MethodTrace.First(t => t.Item == "Contour spacing S").Value;
            Check.That(Math.Abs(sAcross - sNone) < 1e-9, $"{cut}: contour spacing changed {sNone} -> {sAcross}.");
        }
    }

    public static void SevenOrientationClassesHaveExpectedAdjustmentAndFactors()
    {
        // Drive azimuth 090. Strike = DD - 90. DD 090 = with dip across; DD 270 = against dip across; DD 180 = strike parallel.
        (double dd, double dip, string cls, int adj, double pull, double round, double cut, double stope)[] cases =
        [
            (90, 75, "very favourable", 0, 1, 1, 1, 0.95),
            (90, 30, "favourable", -2, 1, 1, 1, 1),
            (270, 75, "fair", -5, 1, 1, 1, 1),
            (270, 30, "unfavourable", -10, 0.95, 0.95, 1, 1),
            (180, 75, "very unfavourable", -12, 0.90, 0.90, 1.05, 1),
            (180, 30, "fair", -5, 1, 1, 1, 1),
            (90, 10, "fair", -5, 1, 1, 1, 1),
        ];
        foreach (var c in cases)
        {
            StructuralOrientationResult r = StructuralOrientationAnalyzer.Analyse(90, new DiscontinuitySet { DipDirectionDeg = c.dd, DipAngleDeg = c.dip, IsDominant = true });
            string id = $"DD {c.dd}/DA {c.dip}";
            Check.That(r.OrientationClass == c.cls, $"{id}: class {r.OrientationClass}, expected {c.cls}.");
            Check.That(r.RmrOrientationAdjustment == c.adj, $"{id}: adjustment {r.RmrOrientationAdjustment}, expected {c.adj}.");
            Check.That(Math.Abs(r.PullFactor - c.pull) < 1e-9 && Math.Abs(r.RoundLengthFactor - c.round) < 1e-9 &&
                       Math.Abs(r.CutChargeFactor - c.cut) < 1e-9 && Math.Abs(r.StopingChargeFactor - c.stope) < 1e-9, $"{id}: factors wrong.");
            Check.That(r.OverbreakFactor == 1.0 && r.ContourChargeFactor == 1.0 && r.ContourSpacingFactor == 1.0, $"{id}: overbreak/contour factors must stay 1.0.");
            Check.That(r.Notes.Count > 0 && r.Notes.All(n => n.StartsWith($"RMR89 orientation: {c.cls} ({c.adj}). ", StringComparison.Ordinal)), $"{id}: note missing class prefix.");
            Check.That(r.Basis.Contains("Table 3-8", StringComparison.Ordinal), $"{id}: basis missing.");
        }
        Check.That(StructuralOrientationAnalyzer.Analyse(90, new DiscontinuitySet { DipDirectionDeg = 90, DipAngleDeg = 75 }).DrivesWithDip, "DrivesWithDip should be true for DD along the drive.");
        Check.That(!StructuralOrientationAnalyzer.Analyse(90, new DiscontinuitySet { DipDirectionDeg = 270, DipAngleDeg = 75 }).DrivesWithDip, "DrivesWithDip should be false against the drive.");
    }

    public static void NoOrientationMeansNoCorrection()
    {
        BlastDesign d = DesignEngine.Calculate(Unfoliated(Face(double.NaN, double.NaN)));
        Check.That(!d.MethodTrace.Any(t => t.Item.StartsWith("Structural", StringComparison.Ordinal)), "A structural factor was applied without a mapped orientation.");
        Check.That(Math.Abs(d.Input.Advance - 3.5) < 1e-9, "Advance changed without a mapped orientation.");
    }

    private static DesignInput Unfoliated(DesignInput i)
    {
        i.IsFoliated = false;
        return i;
    }
}
