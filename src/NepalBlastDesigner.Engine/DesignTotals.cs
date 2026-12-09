using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Engine;

/// <summary>
/// UI-21: recomputes the numbers that depend on the hole list (totals, specific figures, PPV,
/// warnings) after a manual hole edit, and keeps every other member of the design.
/// The arithmetic lives once, in <see cref="Compute"/>, which NtnuMethodEngine.Assemble also uses.
/// </summary>
public static class DesignTotals
{
    /// <summary>Hole-dependent totals of a design.</summary>
    internal readonly record struct Totals(
        double Drilling, double Charge, double MaxDelayCharge, double Ppv,
        double SpecificCharge, double SpecificDrilling, double SpecificHole, double ChargeConcentration);

    internal static Totals Compute(IReadOnlyList<BlastHole> holes, double volume, DesignInput input)
    {
        double drilling = holes.Sum(h => h.Length);
        // UI-24: an Empty (relief) hole carries no charge, even if a manual edit left a value in ChargeKg.
        // The engine writes 0 on empty holes, so generated designs are unchanged.
        List<BlastHole> charged = holes.Where(h => !h.IsEmpty).ToList();
        double charge = charged.Sum(h => h.ChargeKg);
        double maxDelayCharge = DesignEngine.MaxChargePerDelay(charged);
        return new Totals(
            drilling, charge, maxDelayCharge, DesignEngine.EstimatePpv(input, maxDelayCharge),
            volume > 0 ? charge / volume : 0,
            volume > 0 ? drilling / volume : 0,
            volume > 0 ? holes.Count / volume : 0,
            drilling > 0 ? charge / drilling : 0);
    }

    /// <summary>
    /// Returns a new design that copies every member of <paramref name="design"/> and recomputes only the
    /// hole-dependent totals, PPV, warnings, <see cref="BlastDesign.HasManualEdits"/> and the approval status
    /// (back to Draft). The method trace is the same list instance.
    /// </summary>
    public static BlastDesign Recalculate(BlastDesign design)
    {
        using InvariantCultureScope culture = InvariantCultureScope.Enter(); // INF-40
        List<BlastHole> holes = design.Pattern.Holes;
        Totals t = Compute(holes, design.ExcavationVolume, design.Input);

        // Analyse appends trace entries, so it runs on a copy that owns a copy of the trace list.
        BlastDesign probe = Build(design, t, [], [.. design.MethodTrace], ApprovalStatus.Draft);
        List<DesignWarning> warnings = WarningsEngine.Analyse(probe);
        warnings.AddRange(design.Warnings.Where(w => !WarningsEngine.IsRaisedByAnalyse(w.Code) && w.Code != ManualEditWarningCode));
        int manual = holes.Count(h => h.IsManual);
        warnings.Add(new(ManualEditWarningCode, WarningSeverity.Warning,
            $"The pattern was edited by hand after Compute; {manual} hole(s) are flagged manual. The method checks and the method trace still describe the computed pattern.",
            "Review the edited holes, then run Compute again if a design that follows the method is needed."));

        return Build(design, t, warnings, design.MethodTrace, ApprovalStatus.Draft);
    }

    internal const string ManualEditWarningCode = "W122";

    private static BlastDesign Build(BlastDesign d, Totals t, List<DesignWarning> warnings, List<DesignTraceEntry> trace, ApprovalStatus approval) => new()
    {
        Input = d.Input,
        Pattern = d.Pattern,
        FaceArea = d.FaceArea,
        ExcavationVolume = d.ExcavationVolume,
        TotalHoles = d.Pattern.Holes.Count,
        TotalDrillingMetres = t.Drilling,
        TotalExplosiveKg = t.Charge,
        SpecificCharge = t.SpecificCharge,
        SpecificDrilling = t.SpecificDrilling,
        SpecificHole = t.SpecificHole,
        ChargeConcentration = t.ChargeConcentration,
        MaxChargePerDelayActual = t.MaxDelayCharge,
        PpvEstimate = t.Ppv,
        PpvLimit = d.Input.PpvLimit,
        CutMethodUsed = d.CutMethodUsed,
        MethodModel = d.MethodModel,
        CutRecommendation = d.CutRecommendation,
        GeologyBasis = d.GeologyBasis,
        DrillingLengthLimit = d.DrillingLengthLimit,
        LookoutAngleResult = d.LookoutAngleResult,
        PredictedOutcomes = d.PredictedOutcomes,
        Warnings = warnings,
        MethodTrace = trace,
        IsComputed = d.IsComputed,
        ComputedAt = d.ComputedAt,
        ApprovalStatus = approval, // EXP-5: name, date and note belong to the design that was approved, so they are not carried
        RequiresApproval = d.RequiresApproval,
        HasManualEdits = true
    };
}
