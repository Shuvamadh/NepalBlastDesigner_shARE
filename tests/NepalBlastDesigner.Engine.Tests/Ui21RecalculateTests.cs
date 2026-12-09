using System.Reflection;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

// UI-21: DesignTotals.Recalculate keeps the whole design after a manual hole edit.
internal static class Ui21RecalculateTests
{
    private static readonly HashSet<string> Recomputed =
    [
        nameof(BlastDesign.TotalHoles), nameof(BlastDesign.TotalDrillingMetres), nameof(BlastDesign.TotalExplosiveKg),
        nameof(BlastDesign.SpecificCharge), nameof(BlastDesign.SpecificDrilling), nameof(BlastDesign.SpecificHole),
        nameof(BlastDesign.ChargeConcentration), nameof(BlastDesign.MaxChargePerDelayActual), nameof(BlastDesign.PpvEstimate),
        nameof(BlastDesign.PpvLimit), nameof(BlastDesign.Warnings), nameof(BlastDesign.HasManualEdits), nameof(BlastDesign.ApprovalStatus)
    ];

    private static List<string> Codes(BlastDesign d) => [.. d.Warnings.Select(w => w.Code).OrderBy(c => c, StringComparer.Ordinal)];

    private static BlastDesign Horseshoe(CutMethod cut) => DesignEngine.Calculate(
        TestInputs.Outcome(cut, cut == CutMethod.Wedge ? BlastDesignMethod.LangeforsKihlstrom : BlastDesignMethod.NTNU,
            GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0));

    public static void UneditedDesignsKeepTotalsWarningsAndTrace()
    {
        foreach (CutMethod cut in new[] { CutMethod.BurnParallel, CutMethod.Wedge })
        {
            BlastDesign before = Horseshoe(cut);
            int traceCount = before.MethodTrace.Count;
            BlastDesign after = DesignTotals.Recalculate(before);
            string l = cut.ToString();
            Check.That(Math.Abs(after.TotalDrillingMetres - before.TotalDrillingMetres) < 1e-9, $"{l}: drilling.");
            Check.That(Math.Abs(after.TotalExplosiveKg - before.TotalExplosiveKg) < 1e-9, $"{l}: explosive.");
            Check.That(Math.Abs(after.SpecificCharge - before.SpecificCharge) < 1e-9, $"{l}: specific charge.");
            Check.That(Math.Abs(after.SpecificDrilling - before.SpecificDrilling) < 1e-9, $"{l}: specific drilling.");
            Check.That(Math.Abs(after.SpecificHole - before.SpecificHole) < 1e-9, $"{l}: specific hole.");
            Check.That(Math.Abs(after.ChargeConcentration - before.ChargeConcentration) < 1e-9, $"{l}: charge concentration.");
            Check.That(Math.Abs(after.MaxChargePerDelayActual - before.MaxChargePerDelayActual) < 1e-9, $"{l}: max charge per delay.");
            Check.That(Math.Abs(after.PpvEstimate - before.PpvEstimate) < 1e-9, $"{l}: PPV.");
            Check.That(after.TotalHoles == before.TotalHoles && after.PpvLimit == before.PpvLimit, $"{l}: holes or PPV limit.");
            List<string> expected = Codes(before);
            expected.Add("W122");
            expected.Sort(StringComparer.Ordinal);
            Check.That(Codes(after).SequenceEqual(expected),
                $"{l}: warning codes [{string.Join(",", Codes(after))}] expected [{string.Join(",", expected)}].");
            Check.That(ReferenceEquals(after.MethodTrace, before.MethodTrace) && after.MethodTrace.Count == traceCount, $"{l}: trace list changed.");
            Check.That(ReferenceEquals(after.Pattern, before.Pattern) && ReferenceEquals(after.Input, before.Input), $"{l}: pattern or input not carried.");
            Check.That(ReferenceEquals(after.GeologyBasis, before.GeologyBasis) && ReferenceEquals(after.DrillingLengthLimit, before.DrillingLengthLimit)
                && ReferenceEquals(after.LookoutAngleResult, before.LookoutAngleResult) && ReferenceEquals(after.PredictedOutcomes, before.PredictedOutcomes)
                && ReferenceEquals(after.CutRecommendation, before.CutRecommendation), $"{l}: carried members not reference-equal.");
            Check.That(after.MethodModel == before.MethodModel && after.CutMethodUsed == before.CutMethodUsed && after.HasManualEdits, $"{l}: method model, cut or manual flag.");
        }
    }

    public static void EveryBlastDesignPropertyIsRecomputedOrCarried()
    {
        BlastDesign before = Horseshoe(CutMethod.BurnParallel);
        before.ApprovalStatus = ApprovalStatus.Approved;
        BlastDesign after = DesignTotals.Recalculate(before);
        Check.That(after.ApprovalStatus == ApprovalStatus.Draft, "Approval status must return to Draft.");
        foreach (PropertyInfo p in typeof(BlastDesign).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.SetMethod is null || Recomputed.Contains(p.Name)) continue;
            object? a = p.GetValue(before), b = p.GetValue(after);
            Check.That(Equals(a, b), $"BlastDesign.{p.Name} is neither recomputed nor copied by DesignTotals.Recalculate.");
        }
    }

    public static void RecalculateKeepsW119Error()
    {
        DesignInput input = TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0);
        input.EmptyHoleCount = 3;
        input.RMR = 75;
        input.QValue = 0;
        input.MaxPracticalDepth = 6.0;
        input.MaxChargePerDelay = 500;
        BlastDesign before = DesignEngine.Calculate(input);
        // ENG-19: the engine no longer produces this error on its own (the cut holes clear the relief
        // holes), so a method error is placed on the computed design the way CutValidityModule adds it.
        // Recalculate must carry it through a manual edit once, not drop or duplicate it.
        Check.That(!before.Warnings.Any(w => w.Code == "W119"), "Precondition: the corrected cut raises no W119 at RMR 75, 3 x 102 mm.");
        before.Warnings.Add(new("W119", WarningSeverity.Error, "Cut hole C01 and relief hole E01 intersect at the collar (test fixture).", "test fixture"));
        BlastDesign after = DesignTotals.Recalculate(before);
        Check.That(after.Warnings.Count(w => w.Code == "W119" && w.Severity == WarningSeverity.Error) == 1, "W119 Error lost or duplicated after Recalculate.");
    }

    public static void MovingACollarOutsideRaisesAndClearsBoundaryWarning()
    {
        BlastDesign design = Horseshoe(CutMethod.BurnParallel);
        BlastDesign clean = DesignTotals.Recalculate(design);
        Check.That(!clean.Warnings.Any(w => w.Code == "W072"), "Precondition: no boundary warning on the computed pattern.");
        BlastHole hole = design.Pattern.Holes.First(h => h.Group == HoleGroupType.Stoping);
        (double x, double rx) = (hole.X, hole.RealX);
        hole.X = 100;
        hole.RealX = 100;
        hole.IsManual = true;
        BlastDesign moved = DesignTotals.Recalculate(design);
        Check.That(moved.Warnings.Any(w => w.Code == "W072"), "Collar outside the section did not raise W072.");
        hole.X = x;
        hole.RealX = rx;
        BlastDesign back = DesignTotals.Recalculate(moved);
        Check.That(!back.Warnings.Any(w => w.Code == "W072"), "W072 still present after moving the collar back.");
    }

    public static void RepeatedRecalculateDoesNotGrowTraceOrDuplicateWarnings()
    {
        BlastDesign d = Horseshoe(CutMethod.Wedge);
        int trace = d.MethodTrace.Count;
        BlastDesign r1 = DesignTotals.Recalculate(d);
        BlastDesign r2 = DesignTotals.Recalculate(r1);
        BlastDesign r3 = DesignTotals.Recalculate(r2);
        Check.That(r3.MethodTrace.Count == trace, $"Trace grew from {trace} to {r3.MethodTrace.Count}.");
        Check.That(Codes(r3).SequenceEqual(Codes(r1)), "Warning codes changed between recalculations.");
        Check.That(r3.Warnings.Count(w => w.Code == "W122") == 1, "W122 duplicated.");
    }

    public static void AnalyseNeverRaisesCarriedCodes()
    {
        (GeometryType Shape, double W, double H)[] shapes =
        [
            (GeometryType.DShapeTunnel, 3.8, 3.8), (GeometryType.CircularTunnel, 4.5, 4.5), (GeometryType.CircularHorseshoeTunnel, 6.4, 6.15),
            (GeometryType.HorseshoeTunnel, 6.4, 6.15), (GeometryType.CurvedHorseshoeTunnel, 7.0, 6.8), (GeometryType.HorseshoeTunnel, 8.6, 7.76)
        ];
        int n = 0;
        foreach ((GeometryType shape, double w, double h) in shapes)
        foreach (double advance in new[] { 1.8, 2.4, 3.0 })
        foreach (CutMethod cut in new[] { CutMethod.BurnParallel, CutMethod.Wedge })
        {
            BlastDesign design = DesignEngine.Calculate(TestInputs.Shape(shape, w, h, advance, cut));
            foreach (DesignWarning x in WarningsEngine.Analyse(design))
                Check.That(WarningsEngine.IsRaisedByAnalyse(x.Code), $"{shape} {w}x{h} adv {advance} {cut}: Analyse raised {x.Code}, which is in the carried set.");
            n++;
        }
        Check.That(n == 36, $"Swept {n} designs, expected 36.");
    }
}
