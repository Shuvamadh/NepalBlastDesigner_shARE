using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

// ENG-36: contour stations are placed at equal arc steps (built spacing matches the traced S), and
// ENG-35 / NTNU 2A-05 section 3.4: contour spacing follows the bedding direction when one is mapped.
internal static class Eng36ContourSpacingTests
{
    private static DesignInput Horseshoe(bool vcut)
    {
        DesignInput i = vcut
            ? TestInputs.Shape(GeometryType.HorseshoeTunnel, 6.2, 6.5, 3.5, CutMethod.Wedge)
            : TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.2, 6.5, 3.5);
        i.AzimuthDegrees = 90;
        i.IsFoliated = false;
        i.DominantDipDirectionDeg = double.NaN;
        i.DominantDipAngleDeg = double.NaN;
        return i;
    }

    private static DesignInput Bedded(double dd, double dip, bool vcut = false)
    {
        DesignInput i = Horseshoe(vcut);
        i.IsFoliated = true;
        i.DominantDipDirectionDeg = dd;
        i.DominantDipAngleDeg = dip;
        return i;
    }

    private static DesignTraceEntry? Trace(BlastDesign d, string item) => d.MethodTrace.FirstOrDefault(t => t.Item == item);

    // Equal-arc sampling is used for every design (owner decision 2026-12-07, ENG-36), with or without a bedding set.
    public static void BuiltContourSpacingMatchesTracedS()
    {
        foreach (bool vcut in new[] { false, true })
        {
            string tag = vcut ? "V-cut" : "NTNU";
            BlastDesign plain = DesignEngine.Calculate(Horseshoe(vcut));
            Check.That(Trace(plain, "Contour built spacing (mean along perimeter)") is not null, $"{tag}: built-spacing trace missing.");
            Check.That(Trace(plain, "Contour spacing bedding rule (applied)") is null, $"{tag}: bedding rule traced without an orientation.");
            double sPlain = Trace(plain, "Contour spacing S")!.Value;
            double meanPlain = Trace(plain, "Contour built spacing (mean along perimeter)")!.Value;
            Check.That(Math.Abs(meanPlain - sPlain) <= 0.10 * sPlain, $"{tag}: built spacing {meanPlain:F3} not within 10% of S {sPlain:F2} without an orientation.");
            Check.That(meanPlain <= sPlain + 0.02, $"{tag}: built spacing {meanPlain:F3} exceeds S {sPlain:F2} + 2 cm without an orientation.");

            // Bedding rule factors lie in [0.90, 1.10], so the equal-arc mean must sit within 15% of S.
            BlastDesign d = DesignEngine.Calculate(Bedded(0, 60, vcut));
            double s = Trace(d, "Contour spacing S")!.Value;
            double mean = Trace(d, "Contour built spacing (mean along perimeter)")!.Value;
            Check.That(Math.Abs(mean - s) <= 0.15 * s, $"{tag}: equal-arc built spacing {mean:F3} not within 15% of S {s:F2}.");
            Check.That(mean <= 1.10 * s + 0.02, $"{tag}: equal-arc built spacing {mean:F3} exceeds 1.10 S {s:F2} + 2 cm.");
        }
    }

    public static void FlatBeddingTightensWallsRelativeToCrown()
    {
        foreach (bool vcut in new[] { false, true })
        {
            BlastDesign d = DesignEngine.Calculate(Bedded(180, 5, vcut));
            (double crown, double wall) = CrownWall(d);
            Check.That(wall < crown, $"vcut={vcut}: flat bedding wall spacing {wall:F3} not tighter than crown {crown:F3}.");
            DesignTraceEntry? t = Trace(d, "Contour spacing bedding rule (applied)");
            Check.That(t is not null && t.Source.Contains("NTNU 2A-05 section 3.4", StringComparison.Ordinal) && t.Source.Contains("k = 0.10", StringComparison.Ordinal), $"vcut={vcut}: bedding rule trace missing or unlabelled.");
            Check.That(Trace(d, "Contour burden bedding rule (not applied)") is not null, $"vcut={vcut}: burden note missing.");
        }
    }

    public static void SteepBeddingParallelToAxisTightensCrownRelativeToWalls()
    {
        foreach (bool vcut in new[] { false, true })
        {
            BlastDesign d = DesignEngine.Calculate(Bedded(180, 80, vcut));   // DD = azimuth + 90
            (double crown, double wall) = CrownWall(d);
            Check.That(crown < wall, $"vcut={vcut}: steep bedding crown spacing {crown:F3} not tighter than wall {wall:F3}.");
            Check.That(Trace(d, "Contour spacing bedding rule (applied)") is not null, $"vcut={vcut}: bedding rule trace missing.");
        }
    }

    public static void NoOrientationMeansNoBeddingRuleAndLeftRightSymmetry()
    {
        BlastDesign d = DesignEngine.Calculate(Horseshoe(false));
        Check.That(Trace(d, "Contour spacing bedding rule (applied)") is null && Trace(d, "Contour burden bedding rule (not applied)") is null, "Bedding rule traced without an orientation.");
        var contour = d.Pattern.Holes.Where(h => h.Group == HoleGroupType.Contour).ToList();
        Check.That(contour.All(h => contour.Any(o => Math.Abs(o.X + h.X) < 1e-6 && Math.Abs(o.Y - h.Y) < 1e-6)), "Contour holes are not mirror-symmetric.");
    }

    private static (double Mean, int N) MeanOf(List<double> v) => (v.Count == 0 ? 0 : v.Average(), v.Count);

    private static (List<BlastHole> Ring, (double Mean, int N) Mean) Ring(BlastDesign d)
    {
        var ring = d.Pattern.Holes.Where(h => h.Group == HoleGroupType.Contour).ToList();
        double cx = 0, cy = ring.Average(h => h.Y) * 0 + (ring.Min(h => h.Y) + ring.Max(h => h.Y)) / 2;
        ring = ring.OrderBy(h => (Math.Atan2(h.Y - cy, h.X - cx) + Math.PI / 2 + 4 * Math.PI) % (2 * Math.PI)).ToList();
        List<double> gaps = [];
        double s = Trace(d, "Contour spacing S")!.Value;
        for (int i = 1; i < ring.Count; i++)
        {
            double g = Math.Sqrt(Math.Pow(ring[i].X - ring[i - 1].X, 2) + Math.Pow(ring[i].Y - ring[i - 1].Y, 2));
            if (g < 2.2 * s) gaps.Add(g);
        }
        return (ring, MeanOf(gaps));
    }

    private static (double Crown, double Wall) CrownWall(BlastDesign d)
    {
        var ring = Ring(d).Ring;
        double minY = ring.Min(h => h.Y), maxY = ring.Max(h => h.Y);
        // Whole-section extent is a little larger than the contour ring's; use thirds of the ring height.
        double h = maxY - minY;
        List<double> crown = [], wall = [];
        for (int i = 1; i < ring.Count; i++)
        {
            double g = Math.Sqrt(Math.Pow(ring[i].X - ring[i - 1].X, 2) + Math.Pow(ring[i].Y - ring[i - 1].Y, 2));
            double y0 = ring[i].Y - minY, y1 = ring[i - 1].Y - minY;
            if (y0 > 0.85 * h && y1 > 0.85 * h) crown.Add(g);
            else if (y0 < 0.60 * h && y1 < 0.60 * h && y0 > 0.05 * h && y1 > 0.05 * h) wall.Add(g);
        }
        Check.That(crown.Count > 3 && wall.Count > 3, $"Too few crown/wall pairs ({crown.Count}/{wall.Count}).");
        return (crown.Average(), wall.Average());
    }
}
