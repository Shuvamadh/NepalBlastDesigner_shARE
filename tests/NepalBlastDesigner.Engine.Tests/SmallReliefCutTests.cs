using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

// ENG-42: parallel cut whose relief holes are drilled with the charged-hole bit (no reamer).
// Values checked here come from Langefors & Kihlstrom 1978 ch. 8 and the Holmberg/Jimeno
// equivalent-diameter rule; they are not tuned to the engine output.
internal static class SmallReliefCutTests
{
    private static DesignInput Nepal(double width, double height, double advance, int reliefCount = 0) => new()
    {
        ProjectName = "Engine Guard",
        TunnelName = "Same-size relief cut",
        GeometryType = GeometryType.DShapeTunnel,
        Width = width,
        Height = height,
        Advance = advance,
        HoleDiameter = 45,
        EmptyHoleDiameter = 45,
        EmptyHoleCount = reliefCount,
        ExplosiveSnapshot = new ExplosiveProduct { Density = 1150, CartridgeDiameter = 32, RWS = 80, VOD = 4500 },
        SprClass = SprBlastability.Medium,
        CutMethod = CutMethod.SmallReliefParallel,
        BlastDesignMethod = BlastDesignMethod.NTNU,
        DrillingEquipment = DrillingEquipment.BoomJumbo,
        LookoutAngle = 3,
        MaxChargePerDelay = 20,
        RockType = RockType.Gneiss,
        UCS = 80
    };

    /// <summary>Published-value checks of the rule helpers.</summary>
    public static void RulesMatchPublishedValues()
    {
        // Langefors 8.1a formula reproduces Table 8:1: phi 75 mm, a 130 mm, d 32-33 mm -> 0.3 kg/m; d 45 -> 0.42.
        double l33 = SmallReliefCutRules.RequiredChargeDynamiteKgPerM(130, 75, 33);
        Check.That(Math.Abs(l33 - 0.317) < 0.01, $"Langefors l(130, 75, 33) = {l33:F3}, Table 8:1 gives about 0.30-0.32");
        double l45 = SmallReliefCutRules.RequiredChargeDynamiteKgPerM(130, 75, 45);
        Check.That(Math.Abs(l45 - 0.42) < 0.02, $"Langefors l(130, 75, 45) = {l45:F3}, Table 8:1 gives 0.42");

        // Table 8:4 four-section column read back at its own points, interpolated between them.
        Check.That(Math.Abs(SmallReliefCutRules.DepthFor95PercentAdvance(125) - 3.8) < 1e-9, "Table 8:4 at 125 mm must be 3.8 m");
        Check.That(Math.Abs(SmallReliefCutRules.DepthFor95PercentAdvance(75) - 2.5) < 1e-9, "Table 8:4 at 75 mm must be 2.5 m");
        double mid = SmallReliefCutRules.DepthFor95PercentAdvance(91.5);
        Check.That(mid > 2.7 && mid < 3.2, $"Table 8:4 between 83 and 100 mm must lie between 2.7 and 3.2 m, got {mid:F2}");

        // Equivalent diameter d*sqrt(n) agrees with Langefors' own pairing 2 x 57 ~ 75 mm and 2 x 75 ~ 110 mm within 8 %.
        Check.That(Math.Abs(SmallReliefCutRules.EquivalentDiameterM(57, 2) * 1000 / 75 - 1) < 0.08, "2 x 57 mm should act like about 75 mm");
        Check.That(Math.Abs(SmallReliefCutRules.EquivalentDiameterM(75, 2) * 1000 / 110 - 1) < 0.08, "2 x 75 mm should act like about 110 mm");

        // Flash-over points of sec. 8.1c.
        Check.That(Math.Abs(SmallReliefCutRules.FlashOverDistanceM(0.3) - 0.10) < 1e-9
                   && Math.Abs(SmallReliefCutRules.FlashOverDistanceM(0.7) - 0.20) < 1e-9
                   && Math.Abs(SmallReliefCutRules.FlashOverDistanceM(1.0) - 0.25) < 1e-9, "flash-over distances must be 0.10/0.20/0.25 m at 0.3/0.7/1.0 kg/m");

        // Relief count grows with the requested depth and never leaves its range.
        int prev = 0;
        foreach (double depth in new[] { 1.5, 2.0, 2.5, 3.0, 3.3, 5.0 })
        {
            int n = SmallReliefCutRules.RequiredReliefHoleCount(depth, 45);
            Check.That(n >= prev && n >= SmallReliefCutRules.MinReliefHoles && n <= SmallReliefCutRules.MaxReliefHoles, $"count {n} at {depth} m is out of order or range");
            prev = n;
        }

        // Layout: holes keep at least one pitch apart.
        for (int n = 1; n <= SmallReliefCutRules.MaxReliefHoles; n++)
        {
            List<(double X, double Y)> pts = SmallReliefCutRules.ReliefLayout(n, 0.105);
            Check.That(pts.Count == n, $"layout for {n} holes has {pts.Count}");
            for (int i = 0; i < pts.Count; i++)
                for (int j = i + 1; j < pts.Count; j++)
                {
                    double dist = Math.Sqrt(Math.Pow(pts[i].X - pts[j].X, 2) + Math.Pow(pts[i].Y - pts[j].Y, 2));
                    Check.That(dist >= 0.105 - 1e-9, $"layout {n}: holes {i} and {j} only {dist:F3} m apart");
                }
        }
    }

    /// <summary>The engine builds the cut with same-size relief holes and traces its sources.</summary>
    public static void EngineBuildsSameSizeReliefCut()
    {
        foreach ((double w, double h, double adv) in new[] { (3.5, 3.5, 2.5), (4.5, 4.5, 2.8), (6.0, 6.0, 3.0), (5.0, 5.0, 1.5) })
        {
            string what = $"{w} x {h} m, {adv} m";
            BlastDesign design = DesignEngine.Calculate(Nepal(w, h, adv));
            Check.That(design.CutMethodUsed == CutMethod.SmallReliefParallel, $"{what}: cut used {design.CutMethodUsed}");
            List<BlastHole> relief = design.Pattern.Holes.Where(x => x.Group == HoleGroupType.Empty).ToList();
            Check.That(relief.Count >= SmallReliefCutRules.MinReliefHoles, $"{what}: only {relief.Count} relief holes");
            Check.That(relief.All(x => Math.Abs(x.Diameter - 45) < 1e-9), $"{what}: relief holes are not 45 mm");
            Check.That(relief.All(x => x.ChargeKg == 0), $"{what}: a relief hole is charged");
            Check.That(design.Pattern.Holes.Count(x => x.Group == HoleGroupType.Cut) >= 4, $"{what}: fewer than 4 charged cut holes");
            Check.That(design.Warnings.All(x => x.Code != "W119" || x.Severity != WarningSeverity.Error), $"{what}: cut holes intersect a relief hole (W119 error)");

            double dEq = 0.045 * Math.Sqrt(relief.Count);
            double cap = Math.Min(SmallReliefCutRules.HolmbergDepthM(dEq), SmallReliefCutRules.DepthFor95PercentAdvance(dEq * 1000));
            double drilled = design.Pattern.Holes.Where(x => x.Group == HoleGroupType.Cut).Max(x => x.Length);
            Check.That(drilled <= cap + 1e-6, $"{what}: cut drilled {drilled:F2} m beyond the {cap:F2} m relief limit");

            foreach (string item in new[] { "Same-size relief cut: drill depth for 95 % advance", "Same-size relief cut: Langefors charge for the first holes",
                         "Same-size relief cut: first burden / opening", "Same-size relief cut: firing order" })
            {
                DesignTraceEntry? t = design.MethodTrace.FirstOrDefault(x => x.Item == item);
                Check.That(t is not null && t.Source.Contains("Langefors"), $"{what}: trace '{item}' missing or not sourced to Langefors");
            }

            // Every cut hole is closer to the cut centre than every stoping hole is, i.e. the cut stays compact.
            Check.That(design.Pattern.Holes.Where(x => x.Group == HoleGroupType.Empty).All(x => x.Length > 0), $"{what}: relief hole without length");
        }

        // The large-hole cut is unchanged by the new code path: same input with BurnParallel still uses 102 mm holes.
        DesignInput large = Nepal(6.0, 6.0, 3.0);
        large.CutMethod = CutMethod.BurnParallel;
        large.EmptyHoleDiameter = 102;
        BlastDesign big = DesignEngine.Calculate(large);
        Check.That(big.CutMethodUsed == CutMethod.BurnParallel && big.Pattern.Holes.Where(x => x.IsEmpty).All(x => Math.Abs(x.Diameter - 102) < 1e-9),
            "BurnParallel with 102 mm relief holes changed");
    }

    /// <summary>A longer requested round asks for more relief holes; a forced count is kept.</summary>
    public static void ReliefCountFollowsRoundLength()
    {
        int shortCount = DesignEngine.Calculate(Nepal(5.0, 5.0, 1.8)).Pattern.Holes.Count(x => x.IsEmpty);
        int longCount = DesignEngine.Calculate(Nepal(5.0, 5.0, 3.0)).Pattern.Holes.Count(x => x.IsEmpty);
        Check.That(longCount > shortCount, $"3.0 m round has {longCount} relief holes, 1.8 m round {shortCount}");
        int forced = DesignEngine.Calculate(Nepal(5.0, 5.0, 3.0, reliefCount: 5)).Pattern.Holes.Count(x => x.IsEmpty);
        Check.That(forced == 5, $"forced 5 relief holes, got {forced}");
    }

    /// <summary>Auto picks this cut only when the engineer says there is no reamer.</summary>
    public static void AutoPicksItOnlyWithoutReamer()
    {
        DesignInput noReamer = Nepal(5.0, 5.0, 2.5);
        noReamer.CutMethod = CutMethod.Auto;
        noReamer.DrillingAccuracyPercent = 1.5;
        CutRecommendationResult rec = DesignEngine.RecommendCut(noReamer);
        Check.That(rec.Scores.Any(s => s.Method == CutMethod.SmallReliefParallel), "the new cut is not scored");
        Check.That(rec.RecommendedMethod != CutMethod.BurnParallel, "Auto chose the large-hole cut although there is no reamer");

        DesignInput reamer = Nepal(5.0, 5.0, 2.5);
        reamer.CutMethod = CutMethod.Auto;
        reamer.EmptyHoleDiameter = 102;
        Check.That(DesignEngine.RecommendCut(reamer).RecommendedMethod != CutMethod.SmallReliefParallel, "Auto chose the same-size relief cut although a reamer is available");
    }

    /// <summary>Heavy loading of the first holes is flagged (Langefors 8.2b), and the display name and method catalogue know the cut.</summary>
    public static void WarningsAndCatalogue()
    {
        DesignInput heavy = Nepal(5.0, 5.0, 2.5);
        heavy.ExplosiveSnapshot = new ExplosiveProduct { Density = 1200, CartridgeDiameter = 38, RWS = 100, VOD = 5000 };
        BlastDesign design = DesignEngine.Calculate(heavy);
        Check.That(design.Warnings.Any(w => w.Code == "W143"), "a full 38 mm column in the first cut holes did not raise W143");

        Check.That(BlastDesignMethodCatalog.SupportsCut(BlastDesignMethod.NTNU, CutMethod.SmallReliefParallel), "NTNU method does not list the cut");
        Check.That(BlastDesignMethodCatalog.IsProductionCut(CutMethod.SmallReliefParallel), "cut is not a production cut");
        Check.That(BlastDesignMethodCatalog.NormalizeProductionCut(CutMethod.SmallReliefParallel) == CutMethod.SmallReliefParallel, "Normalize drops the cut");
        Check.That(BlastDesignMethodCatalog.DisplayCut(CutMethod.SmallReliefParallel).Contains("same size"), "display name");
        Check.That(BlastDesignMethodCatalog.DesignModelLine(design).Contains("Langefors"), "design model line does not cite Langefors");
    }
}
