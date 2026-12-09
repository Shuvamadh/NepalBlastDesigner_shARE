using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

// ENG-33: the cut that CutSelector resolves for Auto must drive the rules of the engine that builds it,
// so an Auto design that resolves to Wedge is identical to the same input with Wedge chosen.
internal static class Eng33ResolvedCutTests
{
    private const string UsedTraceItem = "Cut method requested and used";

    public static void AutoEqualsResolvedCut()
    {
        // Three faces below 15 m2 where RecommendCut returns Wedge.
        CheckFace("compact 3.8 x 3.8", TestInputs.Compact(CutMethod.Auto), TestInputs.Compact(CutMethod.Wedge), CutMethod.Wedge);
        CheckFace("D 3.0 x 3.0 (2.5 m)", TestInputs.Shape(GeometryType.DShapeTunnel, 3.0, 3.0, 2.5, CutMethod.Auto),
            TestInputs.Shape(GeometryType.DShapeTunnel, 3.0, 3.0, 2.5, CutMethod.Wedge), CutMethod.Wedge);
        CheckFace("D 3.5 x 3.2", TestInputs.Shape(GeometryType.DShapeTunnel, 3.5, 3.2, 3.0, CutMethod.Auto),
            TestInputs.Shape(GeometryType.DShapeTunnel, 3.5, 3.2, 3.0, CutMethod.Wedge), CutMethod.Wedge);
        // Auto that resolves to BurnParallel stays equal to explicit BurnParallel.
        CheckFace("horseshoe 6.4 x 6.15", TestInputs.Shape(GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0, CutMethod.Auto),
            TestInputs.Shape(GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0, CutMethod.BurnParallel), CutMethod.BurnParallel);
    }

    private static void CheckFace(string what, DesignInput auto, DesignInput explicitCut, CutMethod expected)
    {
        Check.That(DesignEngine.RecommendCut(auto).RecommendedMethod == expected, $"{what}: test face no longer resolves to {expected}");
        BlastDesign a = DesignEngine.Calculate(auto);
        BlastDesign e = DesignEngine.Calculate(explicitCut);
        Check.That(a.CutMethodUsed == expected && e.CutMethodUsed == expected, $"{what}: cut used is {a.CutMethodUsed} / {e.CutMethodUsed}, expected {expected}");

        List<BlastHole> ha = a.Pattern.Holes, he = e.Pattern.Holes;
        Check.That(ha.Count == he.Count, $"{what}: Auto has {ha.Count} holes, explicit {expected} has {he.Count}");
        for (int i = 0; i < ha.Count; i++)
        {
            BlastHole x = ha[i], y = he[i];
            Check.That(x.HoleId == y.HoleId && x.X == y.X && x.Y == y.Y && x.Length == y.Length && x.ChargeKg == y.ChargeKg
                       && x.DelayNumber == y.DelayNumber && x.DelayTimeMs == y.DelayTimeMs,
                $"{what}: hole {x.HoleId} differs between Auto and explicit {expected}");
        }

        List<DesignTraceEntry> sa = a.MethodTrace.Where(t => t.Item.StartsWith("Specific charge", StringComparison.Ordinal)).ToList();
        List<DesignTraceEntry> se = e.MethodTrace.Where(t => t.Item.StartsWith("Specific charge", StringComparison.Ordinal)).ToList();
        Check.That(sa.Count > 0 && sa.Count == se.Count, $"{what}: 'Specific charge' trace entries {sa.Count} against {se.Count}");
        for (int i = 0; i < sa.Count; i++)
            Check.That(sa[i].Item == se[i].Item && sa[i].Value == se[i].Value, $"{what}: '{sa[i].Item}' {sa[i].Value} against {se[i].Value}");

        DesignTraceEntry? used = a.MethodTrace.FirstOrDefault(t => t.Item == UsedTraceItem);
        Check.That(used is not null && used.Formula.Contains("requested Auto") && used.Formula.Contains($"used {expected}"),
            $"{what}: trace entry '{UsedTraceItem}' missing or does not name both cuts");
    }
}
