using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

// ENG-45 (owner-approved 2026-12-12): the NTNU explosive-energy correction fE only densifies; loading at or above the
// Table 6.1 basis keeps the NTNU table geometry. ENG-46 (owner 2026-12-12): the contour runs down to each invert corner
// at about its normal spacing, with one charged hole per corner.
internal static class Eng45Eng46Tests
{
    private static DesignTraceEntry? Trace(BlastDesign d, string item) => d.MethodTrace.FirstOrDefault(t => t.Item == item);

    /// <summary>Zare &amp; Bruland 2006 sec. 4.6 face (same input as VAL-3a) with ANFO in 45 mm holes.</summary>
    private static BlastDesign ZareFace(ExplosiveProduct product)
    {
        DesignInput z = TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.DShapeTunnel, 4.5, 4.5, 0.9 * 3.2);
        z.ArchRadius = 5.3125;
        z.SidewallHeight = 4.0;
        z.HoleDiameter = 45;
        z.EmptyHoleDiameter = 102;
        z.EmptyHoleCount = 1;
        z.MaxPracticalDepth = 5;
        z.SprClass = SprBlastability.Medium;
        z.QValue = 0;
        z.RMR = 0;
        z.RockMassQualityClass = 3;
        z.ExplosiveSnapshot = product;
        return DesignEngine.Calculate(z);
    }

    public static void AnfoKeepsNtnuTableGeometry()
    {
        BlastDesign anfo = ZareFace(new ExplosiveProduct { ExplosiveType = ExplosiveType.ANFO, Density = 900, CartridgeDiameter = 45, RWS = 100, VOD = 3200 });
        DesignTraceEntry fe = Trace(anfo, "NTNU energy correction fE") ?? throw new InvalidOperationException("fE trace missing");
        Check.That(Math.Abs(fe.Value - 1.0) < 1e-9, $"ANFO fE must be capped at 1.0, got {fe.Value}");
        Check.That(fe.Formula.Contains("CAPPED at 1.000", StringComparison.Ordinal), "the fE trace must say the correction was capped");
        int holes = anfo.Pattern.Holes.Count(h => !h.IsEmpty);
        Check.That(holes >= 39, $"ANFO round on the Zare face must keep the NTNU table geometry (about 40 holes, 33 before ENG-45), got {holes}");
        Check.That(!anfo.Warnings.Any(w => w.Code == "W140"), "W140 (pattern well below the NTNU necessary number) must not fire for ANFO after ENG-45");

        // A 40 mm cartridge is exactly at the basis (fE 1.0) and must give the same geometry as ANFO.
        BlastDesign basis = ZareFace(new ExplosiveProduct { ExplosiveType = ExplosiveType.CartridgeEmulsion, Density = 1200, CartridgeDiameter = 40, RWS = 80, VOD = 4500 });
        Check.That(basis.Pattern.Holes.Count(h => !h.IsEmpty) == holes, "loading at and above the basis must give the same hole count");

        // Weaker loading still densifies (OD-1 option B is unchanged).
        BlastDesign weak = ZareFace(new ExplosiveProduct { ExplosiveType = ExplosiveType.CartridgeEmulsion, Density = 1200, CartridgeDiameter = 32, RWS = 80, VOD = 4500 });
        Check.That((Trace(weak, "NTNU energy correction fE")?.Value ?? 1) < 0.9, "32 mm cartridges must still get fE below 1");
        Check.That(weak.Pattern.Holes.Count(h => !h.IsEmpty) > holes, "32 mm cartridges must still get a denser pattern than the basis");
    }

    public static void WallFootWithinContourBand()
    {
        foreach (GeometryType g in new[] { GeometryType.DShapeTunnel, GeometryType.RectangularTunnel, GeometryType.HorseshoeTunnel, GeometryType.DSectionTunnel })
        foreach (bool vcut in new[] { false, true })
        foreach (double size in new[] { 3.0, 5.0, 8.0 })
        {
            DesignInput input = vcut
                ? TestInputs.Shape(g, size, size, size <= 3 ? 2.5 : 3.5, CutMethod.Wedge)
                : TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, g, size, size, size <= 3 ? 2.5 : 3.5);
            BlastDesign d = DesignEngine.Calculate(input);
            double s = Trace(d, "Contour spacing S")?.Value ?? double.NaN;
            List<BlastHole> lifters = [.. d.Pattern.Holes.Where(h => h.Group == HoleGroupType.Lifter).OrderBy(h => h.X)];
            List<BlastHole> contour = [.. d.Pattern.Holes.Where(h => h.Group == HoleGroupType.Contour)];
            Check.That(!double.IsNaN(s) && lifters.Count >= 2 && contour.Count > 0, $"{g} {size} m {(vcut ? "V-cut" : "parallel")}: no lifter row or contour");
            foreach (BlastHole corner in new[] { lifters[0], lifters[^1] })
            {
                double nearest = contour.Min(h => Math.Sqrt(Math.Pow(h.X - corner.X, 2) + Math.Pow(h.Y - corner.Y, 2)));
                Check.That(nearest >= 0.75 * s - 0.05 && nearest <= 1.5 * s + 0.05,
                    $"{g} {size} m {(vcut ? "V-cut" : "parallel")}: corner lifter to nearest contour {nearest:F2} m, want {0.75 * s:F2}-{1.5 * s:F2} m (S {s:F2})");
            }
        }
    }
}
