using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

// A9 regression: on a small face with Good blastability the parallel cut grows until every row-nearest
// (ring R) station lies within the collar clearance of a cut hole, so ring R places no hole of its own.
// The ring path is then covered by the cut holes; the pattern-quality measurement must say so (and the
// design must trace it) instead of reading 0 % because no hole carries ring index 0.
internal static class RowNearestSmallFaceTests
{
    private static DesignInput Horseshoe(int rockClass, double w = 2.8) => new()
    {
        ProjectName = "A9", TunnelName = "A9", Chainage = "CH 0+000",
        GeometryType = GeometryType.HorseshoeTunnel,
        Width = w, Height = w - 0.2, ArchRadius = w / 2, SidewallHeight = w - 0.2 - w / 2, // ENG-22: was 3.2 x 3.0 under the grown Holmberg cut; the compact NTNU incremental cut reaches ring R on this smaller face
        Advance = 3.0, HoleDiameter = 45, EmptyHoleDiameter = 102, EmptyHoleCount = 0,
        RockMassQualityClass = rockClass,
        SprClass = BlastabilityMapper.ChargeDemandFromRockClass(rockClass),
        RMR = 0, QValue = 0,
        ExplosiveSnapshot = new ExplosiveProduct { Density = 1150, CartridgeDiameter = 32, RWS = 80, VOD = 4500 },
        CutMethod = CutMethod.BurnParallel, BlastDesignMethod = BlastDesignMethod.NTNU,
        DrillingEquipment = DrillingEquipment.BoomJumbo,
        LookoutAngle = 3, MaxPracticalDepth = 6.0, MaxChargePerDelay = 20, RockType = RockType.Gneiss
    };

    public static void RunAll()
    {
        foreach (int rockClass in new[] { 5, 6 })
        {
            BlastDesign d = DesignEngine.Calculate(Horseshoe(rockClass));
            PatternQualityReport q = PatternQualityAnalyzer.Analyze(d);
            int ringHoles = d.Pattern.Holes.Count(h => h.ProductionRingIndex == 0);
            Check.That(ringHoles == 0, $"class {rockClass}: expected a face with no own ring-R hole (premise of the test), got {ringHoles}.");
            Check.That(d.MethodTrace.Any(t => t.Item == "Row-nearest contour ring R covered by cut holes"),
                $"class {rockClass}: the absorbed ring R must be traced.");
            Check.That(q.RowNearestContourCoverageRatio >= 0.90 - 1e-6,
                $"class {rockClass}: row-nearest coverage {q.RowNearestContourCoverageRatio:P0} must be >= 90 % (A9).");
        }

        // A face that builds its own ring R keeps measuring through its own holes.
        BlastDesign own = DesignEngine.Calculate(Horseshoe(1, 3.4));
        Check.That(own.Pattern.Holes.Count(h => h.ProductionRingIndex == 0) >= 2, "a larger face (3.4 m) builds its own ring R.");
        Check.That(!own.MethodTrace.Any(t => t.Item == "Row-nearest contour ring R covered by cut holes"), "class 1 must not trace an absorbed ring R.");
        Check.That(PatternQualityAnalyzer.Analyze(own).RowNearestContourCoverageRatio >= 0.90 - 1e-6, "class 1 keeps A9.");
    }
}
