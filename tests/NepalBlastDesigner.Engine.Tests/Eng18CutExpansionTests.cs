using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

// ENG-18: expansion-space control. Worked example = NTNU 2A-05 sec. 6.1/6.12 (30 m2 face, two 127 mm relief holes).
internal static class Eng18CutExpansionTests
{
    private const double Mm2 = 1e-6;

    public static void WorkedExample()
    {
        // 1. Arithmetic on the published areas: R = available / blasted, available = A_prev + A_blasted.
        Check.That(Math.Abs(CutExpansionCheck.Ratio(50.5e3 - 23.6e3, 23.6e3) - 2.14) < 0.005, "first control R must be 2.14");
        Check.That(Math.Abs(CutExpansionCheck.Ratio(50.5e3, 88.8e3) - 1.57) < 0.005, "V1 0.40 m R must be 1.57");
        Check.That(Math.Abs(CutExpansionCheck.Ratio(50.5e3, 60.3e3) - 1.84) < 0.005, "V1 0.30 m R must be 1.84");
        Check.That(CutExpansionCheck.Ratio(50.5e3, 88.8e3) < CutExpansionCheck.MinimumRatio, "V1 0.40 m must fail");
        Check.That(CutExpansionCheck.Ratio(50.5e3, 60.3e3) >= CutExpansionCheck.MinimumRatio, "V1 0.30 m must pass");

        // 2. Convex-hull geometry (approximation of Fig. 3.7/3.8: touching 127 mm relief pair, first holes on the
        // axis 200 mm beyond the relief centres, V1 hole on the cross axis at V1 - 45 mm from the centre line).
        var relief = new List<CutExpansionCheck.Disc> { new(-0.0635, 0, 0.127), new(0.0635, 0, 0.127) };
        var first = new List<(string, CutExpansionCheck.Disc)> { ("A", new(0.2635, 0, 0.048)), ("B", new(-0.2635, 0, 0.048)) };
        var v40 = new List<(string, CutExpansionCheck.Disc)> { ("V", new(0, 0.40 - 0.045, 0.048)) };
        var v30 = new List<(string, CutExpansionCheck.Disc)> { ("V", new(0, 0.30 - 0.045, 0.048)) };
        var pass = CutExpansionCheck.Evaluate(relief, [("MS-3", first), ("MS-6", v30)]);
        var fail = CutExpansionCheck.Evaluate(relief, [("MS-3", first), ("MS-6", v40)]);
        WithinPct(pass[0].BlastedAreaM2 / Mm2, 23.6e3, 10, "first blasted area");
        WithinPct(pass[0].OpeningAreaM2 / Mm2, 50.5e3, 10, "first available area");
        Check.That(pass[0].Ratio >= 1.8, $"first control must pass, R = {pass[0].Ratio:F2}");
        WithinPct(fail[1].BlastedAreaM2 / Mm2, 88.8e3, 10, "V1 0.40 blasted area");
        WithinPct(fail[1].OpeningAreaM2 / Mm2, 139.3e3, 10, "V1 0.40 available area");
        Check.That(fail[1].Ratio < 1.8, $"V1 0.40 must fail, R = {fail[1].Ratio:F2}");
        WithinPct(pass[1].BlastedAreaM2 / Mm2, 60.3e3, 10, "V1 0.30 blasted area");
        WithinPct(pass[1].OpeningAreaM2 / Mm2, 110.8e3, 10, "V1 0.30 available area");
        Check.That(pass[1].Ratio >= 1.8, $"V1 0.30 must pass, R = {pass[1].Ratio:F2}");
    }

    public static void DesignTracesRatiosAndForcedBadCaseWarns()
    {
        BlastDesign d = DesignEngine.Calculate(TestInputs.Shape(GeometryType.HorseshoeTunnel, 6.4, 4.8, 3.0, CutMethod.BurnParallel));
        Check.That(d.MethodTrace.Any(t => t.Item == "Cut expansion R1") && d.MethodTrace.Any(t => t.Item == "Cut expansion R2"), "R1/R2 not traced");
        Check.That(d.MethodTrace.Any(t => t.Item == "Cut expansion minimum R"), "minimum R not traced");

        // Forced bad case: move the first two cut stages far from the relief opening and re-run the check.
        foreach (BlastHole h in d.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut && (h.Remarks.Contains("incremental cut stage 1 ") || h.Remarks.Contains("incremental cut stage 2 "))))
        {
            h.X *= 6; h.Y *= 6;
        }
        d.Warnings.RemoveAll(w => w.Code == "W130");
        d.MethodTrace.RemoveAll(t => t.Item.StartsWith("Cut expansion"));
        CutExpansionCheck.Apply(d);
        DesignWarning? w130 = d.Warnings.FirstOrDefault(w => w.Code == "W130");
        Check.That(w130 is not null && w130.Severity == WarningSeverity.Warning, "forced bad case did not raise W130");
        Check.That(w130!.Recommendation.Contains("burden") && w130.Message.Contains("R ="), "W130 must name ratio and remedies");
    }

    private static void WithinPct(double actual, double expected, double pct, string what) =>
        Check.That(Math.Abs(actual - expected) <= expected * pct / 100.0, $"{what}: {actual:F0} mm2 differs from {expected:F0} by more than {pct} %");
}
