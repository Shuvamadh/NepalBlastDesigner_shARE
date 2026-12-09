using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

// ENG-32: a short round (advance 0.5 to 1.0 m) must not crash the engine on either path.
internal static class Eng32ShortRoundTests
{
    private const string TraceItem = "Stoping burden limit on a short round";

    public static void ShortRoundDoesNotThrow()
    {
        double[] advances = [0.5, 0.6, 0.75, 0.8, 0.9, 1.0];
        CutMethod[] cuts = [CutMethod.BurnParallel, CutMethod.Wedge];
        int designs = 0;
        int w121Count = 0;
        foreach ((double w, double h) in TestInputs.StressFaces)
        foreach (CutMethod cut in cuts)
        foreach (double advance in advances)
        {
            string what = $"{w}x{h} {cut} advance {advance}";
            DesignInput input = TestInputs.Shape(GeometryType.CurvedHorseshoeTunnel, w, h, advance, cut);
            BlastDesign design = null!;
            Check.DoesNotThrow(() => design = DesignEngine.Calculate(input), what);
            designs++;

            Check.That(design.Pattern.Holes.Count > 0, $"{what}: no holes");
            Check.That(double.IsFinite(design.TotalExplosiveKg), $"{what}: total explosive not finite");
            Check.That(double.IsFinite(design.SpecificCharge), $"{what}: specific charge not finite");
            foreach (BlastHole hole in design.Pattern.Holes)
            {
                Check.That(double.IsFinite(hole.Length) && double.IsFinite(hole.ChargeKg), $"{what}: hole {hole.HoleId} length or charge not finite");
            }

            bool hasTrace = design.MethodTrace.Any(t => t.Item == TraceItem);
            bool hasW121 = design.Warnings.Any(x => x.Code == "W121");
            if (hasW121) w121Count++;
            DesignTraceEntry? depth = design.MethodTrace.FirstOrDefault(t => t.Item == "Drill depth (axial)");
            bool expected = cut == CutMethod.Wedge && depth is not null && 0.6 * depth.Value < 0.5;
            if (cut == CutMethod.BurnParallel)
            {
                Check.That(!hasTrace && !hasW121, $"{what}: W121 or trace entry on the parallel path");
            }
            else
            {
                Check.That(hasTrace == hasW121, $"{what}: W121 ({hasW121}) and trace entry ({hasTrace}) disagree");
                Check.That(hasW121 == expected, $"{what}: W121 expected {expected}, got {hasW121}");
            }
        }

        Check.That(designs == 36, $"expected 36 designs, ran {designs}");
        Check.That(w121Count > 0, "W121 never fired: the sweep does not reach the short-round branch");
    }
}
