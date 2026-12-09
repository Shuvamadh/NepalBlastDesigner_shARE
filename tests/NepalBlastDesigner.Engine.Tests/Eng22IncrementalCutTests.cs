using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

// ENG-22: NTNU-faithful incremental cut. Golden case = 2A-05 sec. 6.12 (Poor, 48 mm, 2 x 127 mm, 4.3 m, 30 m2):
// a1 = a2 = 0.22 m, V1 = V2 = V3..V6 = 0.30 m, V7 = V8 = 0.45 m, 9 charged cut holes (Table 6.1, Fig. 6.1).
internal static class Eng22IncrementalCutTests
{
    private static DesignInput Sec612Input()
    {
        const double drilledL = 4.3;
        DesignInput input = TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.1, 5.575, 0.90 * drilledL);
        input.SprClass = SprBlastability.Poor;
        input.RMR = 0; // clear RMR / Q so they do not overwrite SprClass (E23)
        input.QValue = 0;
        input.HoleDiameter = 48;
        input.EmptyHoleDiameter = 127;
        input.EmptyHoleCount = 0;
        input.MaxPracticalDepth = 5.0;
        input.ExplosiveSnapshot = new ExplosiveProduct { ExplosiveType = ExplosiveType.CartridgeEmulsion, Density = 1150, CartridgeDiameter = 36, RWS = 80, VOD = 4500 };
        return input;
    }

    private static double Trace(BlastDesign d, string item) =>
        d.MethodTrace.FirstOrDefault(t => t.Item == item)?.Value ?? throw new InvalidOperationException($"trace item '{item}' missing");

    public static void Sec612GoldenCut()
    {
        BlastDesign d = DesignEngine.Calculate(Sec612Input());
        if (Environment.GetEnvironmentVariable("CUTDUMP") == "1") foreach (DesignTraceEntry t in d.MethodTrace.Where(t => t.Item.StartsWith("Cut stage") || t.Item.StartsWith("SPR"))) Console.WriteLine($"{t.Item} = {t.Value}  {t.Formula}");
        List<BlastHole> cut = d.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut && !h.IsEmpty).ToList();
        List<BlastHole> relief = d.Pattern.Holes.Where(h => h.IsEmpty).ToList();
        Check.That(relief.Count == 2, $"expected 2 large holes, got {relief.Count}");
        Check.That(cut.Count == 9, $"expected 9 charged cut holes (Table 6.1), got {cut.Count}: " +
            string.Join(" | ", d.MethodTrace.Where(t => t.Item.StartsWith("Cut: NTNU incremental cut charged")).Select(t => t.Formula)));
        double cx = relief.Average(h => h.X), cy = relief.Average(h => h.Y);
        BlastHole hole0 = cut.OrderBy(h => Math.Abs(h.X - cx) + Math.Abs(h.Y - cy)).First();
        double a1 = relief.Min(r => Math.Sqrt(Math.Pow(r.X - hole0.X, 2) + Math.Pow(r.Y - hole0.Y, 2)));
        Check.That(Math.Abs(a1 - 0.22) <= 0.02, $"a1 = {a1:0.000} m, expected 0.22");
        double Dist(BlastHole h) => Math.Sqrt(Math.Pow(h.X - hole0.X, 2) + Math.Pow(h.Y - hole0.Y, 2));
        Check.That(Math.Abs(Trace(d, "Cut stage 2 burden V (holes 1 and 2)") - 0.30) <= 0.02, "V1 = V2 should be 0.30 m after the expansion control");
        Check.That(Math.Abs(Trace(d, "Cut stage 3 burden V (corner holes)") - 0.30) <= 0.02, "V3..V6 should be 0.30 m");
        Check.That(Math.Abs(Trace(d, "Cut stage 4 burden V (holes above and below)") - 0.45) <= 0.02, "V7 = V8 should be 0.45 m");
        // Geometry: holes 1, 2 at +/- 0.30 on the horizontal axis; holes 3-6 at +/- 0.362; holes 7, 8 at 0, +/- 0.81 from hole 0.
        List<BlastHole> others = cut.Where(h => !ReferenceEquals(h, hole0)).ToList();
        Check.That(others.Count(h => Math.Abs(Dist(h) - 0.30) <= 0.02 && Math.Abs(h.Y - hole0.Y) < 0.01) == 2, "holes 1 and 2 are not at +/- 0.30 m beside hole 0");
        Check.That(others.Count(h => Math.Abs(Math.Abs(h.X - hole0.X) - 0.362) <= 0.02 && Math.Abs(Math.Abs(h.Y - hole0.Y) - 0.362) <= 0.02) == 4, "holes 3-6 are not at +/- 0.362 m");
        Check.That(others.Count(h => Math.Abs(h.X - hole0.X) < 0.01 && Math.Abs(Math.Abs(h.Y - hole0.Y) - 0.812) <= 0.02) == 2, "holes 7 and 8 are not at +/- 0.81 m above and below");
        // Expansion control of stage 2 passes at 0.30 m (sec. 6.12: 110.8 / 60.3 = 1.84).
        Check.That(Trace(d, "Cut stage 2 expansion control") >= 1.8, "stage 2 expansion control must pass");
        Check.That(d.MethodTrace.Any(t => t.Item.StartsWith("Cut quadrangle 1 burden B1 (Holmberg/Lee cross-check only)")), "Holmberg/Lee B1 must stay as a cross-check");
        Check.That(d.MethodTrace.Any(t => t.Item.StartsWith("Cut: NTNU incremental cut charged") && t.Formula.Contains("engineering approximation")), "stop rule must be labelled an engineering approximation");
        // Firing order: hole 0 first, then holes 1 and 2 one per interval, then the corners.
        Check.That(hole0.DelayNumber == cut.Min(h => h.DelayNumber), "hole 0 does not fire first");
    }

    public static void GeneralisesToOneThreeAndFourLargeHoles()
    {
        foreach (int n in new[] { 1, 3, 4 })
        {
            DesignInput input = Sec612Input();
            input.EmptyHoleCount = n;
            BlastDesign d = DesignEngine.Calculate(input);
            List<BlastHole> cut = d.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut && !h.IsEmpty).ToList();
            Check.That(cut.Count >= 5, $"{n} large holes: only {cut.Count} charged cut holes");
            Check.That(cut.All(h => h.Remarks.StartsWith("NTNU incremental cut")), $"{n} large holes: cut holes are not from the incremental cut");
            Check.That(d.MethodTrace.Any(t => t.Item == "Cut stage 1 pair distance from the cluster centre" && t.Formula.Contains("engineering approximation")),
                $"{n} large holes: generalisation not labelled");
        }
    }
}
