using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Engine;

/// <summary>
/// Specific-charge target hierarchy (FABLE5 S1c, owner decision 2026-07-17, supersedes F2 and
/// the F2-era DoED-primary/NTNU-secondary hierarchy): DoED Table 6-9 is an explosive-QUANTITY-
/// ESTIMATION guideline, not a blast DESIGN standard, so it no longer sets the primary target for
/// either cut method. New hierarchy:
///   - NTNU/parallel path: PRIMARY = the NTNU envelope by SPR class (NTNU 2A-05 / Zare - an actual
///     design model), review band +/-25%.
///   - V-cut path: PRIMARY = published V-cut design/field anchors (<see cref="VCutFieldChargeCatalog"/>:
///     Lee 2002 Table 2 + FR-01 Class I-IV), review band +/-30%.
///   - DoED Table 6-9: WARN-ONLY cross-check on BOTH paths - traced for visibility but never
///     contributes to the W106 review-band check. DoED keeps every one of its other design-level
///     roles unchanged (Table 6-5 blastability mapping, 6-7 rock classes, 3-26/27 zone charging
///     rules - the actual charging basis, 3-28 explosive products, 4-2 vibration limits) - only
///     its role as the SC *target* is retired.
/// The 0.65*Lilly(0.004*BI) + 0.35*DoED blend (pre-F2) is retired too. Lilly's blastability index
/// survives only as the Kuz-Ram rock factor A input (0.12*BI, a published use) - see
/// PredictedOutcomesModule.
/// </summary>
internal static class SpecificChargeTargetCalculator
{
    private const string SrcDoed = DoedPowderFactorCatalog.Citation;
    private const string SrcNtnu = "Zare & Bruland 2006 (NTNU/SINTEF blast design model)";
    private const string SrcJakobsen = "Jakobsen et al. 2024, Rock Mechanics and Rock Engineering, DOI 10.1007/s00603-023-03585-9";

    /// <summary>PrimaryKgPerM3/PrimaryToleranceFraction/PrimaryBandLabel drive the W106 review
    /// band (NTNU envelope +/-25% for parallel; V-cut field anchors +/-30% for V-cut).
    /// DoedKgPerM3 is traced for visibility only - it never contributes to the band check.</summary>
    internal sealed record Target(double PrimaryKgPerM3, double PrimaryToleranceFraction, string PrimaryBandLabel, double DoedKgPerM3);

    internal static Target EstimateTarget(DesignInput input, double faceAreaM2, SprBlastability fallbackSpr, double drilledLengthM, List<DesignTraceEntry> trace)
    {
        bool anfo = input.ExplosiveSnapshot.ExplosiveType == ExplosiveType.ANFO;
        int rockClass = BlastabilityMapper.ResolveRockClass(input);
        int doedClass = BlastabilityMapper.DoedPowderFactorClass(rockClass);
        string classBasis = input.QValue > 0 && BlastabilityMapper.RockClassFromQ(input.QValue) == rockClass
            ? $"rock class {rockClass} from Q={input.QValue:0.###}"
            : input.RMR > 0 && BlastabilityMapper.RockClassFromRmr(input.RMR) == rockClass
                ? $"rock class {rockClass} from RMR={input.RMR:0.#}"
                : input.RockMassQualityClass is >= 1 and <= 6
                    ? $"V4 engineer-selected rock class {rockClass}"
                    : "";

        double doedTarget;
        string doedBasis;
        if (doedClass is >= 1 and <= 5)
        {
            doedTarget = DoedPowderFactorCatalog.EstimateByRockClass(faceAreaM2, fallbackSpr, doedClass);
            doedBasis = $"DoED Table 6-9 by face area {faceAreaM2:0.##} m2, SPR {fallbackSpr}, {classBasis}" +
                (rockClass == 6 ? "; Class VI maps to the Class V DoED charging row with escalated review" : "");
        }
        else
        {
            doedTarget = DoedPowderFactorCatalog.EstimateByBlastability(faceAreaM2, fallbackSpr);
            doedBasis = $"DoED Table 6-9 by face area {faceAreaM2:0.##} m2 and SPR {fallbackSpr}; no Q/RMR rock class available";
        }

        trace.Add(new("DoED Table 6-9 quantity-estimation reference (WARN-only, not the target)", Math.Round(doedTarget, 3), "kg/m3",
            doedBasis + "; DoED is an explosive-quantity-ESTIMATION guideline, not a blast design standard - cross-check only, never contributes to the review-band fail",
            SrcDoed));

        bool isVCut = input.CutMethod == CutMethod.Wedge;
        double primaryTarget;
        double toleranceFraction;
        string bandLabel;
        if (isVCut)
        {
            (double vcutSc, string vcutBasis) = VCutFieldChargeCatalog.EstimateTarget(faceAreaM2, rockClass);
            primaryTarget = vcutSc;
            toleranceFraction = 0.30;
            bandLabel = "V-cut field/design anchor";
            trace.Add(new("Specific charge target (primary, V-cut field/design anchor)", Math.Round(primaryTarget, 2), "kg/m3",
                vcutBasis, VCutFieldChargeCatalog.Fr01Citation + "; " + VCutFieldChargeCatalog.LeeCitation));
        }
        else
        {
            double ntnuTarget = NtnuMethodEngine.SpecificChargeTarget(faceAreaM2, fallbackSpr, drilledLengthM, anfo, input.HoleDiameter);
            bool fig43 = NtnuNecessaryChargingCatalog.UsesFig43(input.HoleDiameter, anfo);
            primaryTarget = ntnuTarget;
            toleranceFraction = 0.25;
            bandLabel = "NTNU envelope";
            trace.Add(new("Specific charge target (primary, NTNU envelope)", Math.Round(ntnuTarget, 2), "kg/sm3",
                $"Digitized NTNU 2A-05 {(fig43 ? "Fig. 4.3 (64 mm, ANFO)" : anfo ? "Fig. 4.2 (ANFO)" : "Fig. 4.1 (cartridged)")} necessary-charging envelope by SPR class at area {faceAreaM2:0.##} m2, " +
                $"x {(fig43 ? "Fig. 4.3" : "Fig. 4.1/4.2")} kbl charging factor at drilled length {drilledLengthM:0.##} m",
                (fig43 ? NtnuNecessaryChargingCatalog.Fig43DigitizationMethod + "; " + NtnuNecessaryChargingCatalog.Fig43Citation
                    : NtnuNecessaryChargingCatalog.DigitizationMethod + "; " + NtnuNecessaryChargingCatalog.AccuracyNote + "; " +
                      (anfo ? NtnuNecessaryChargingCatalog.Fig42Citation : NtnuNecessaryChargingCatalog.Fig41Citation))));

            // ENG-25/OD-8: the ENG-15 Option B small-face max(NTNU, DoED) primary target is retired
            // (its field-practice basis was withdrawn by the owner). The NTNU
            // envelope is the primary target on every face size; DoED Table 6-9 stays traced above
            // as a cross-check reference only.
        }

        if (input.RMR > 0 && input.QValue > 0)
        {
            int rmrClass = BlastabilityMapper.RockClassFromRmr(input.RMR);
            trace.Add(new("RMR powder-factor cross-check", rmrClass, "-",
                $"RMR {input.RMR:0.#} maps to {BlastabilityMapper.DescribeRockClass(rmrClass)}; compare with Q/DoED class before approval",
                "DoED Table 6-7; RMR powder-factor model cross-check"));
        }

        trace.Add(new("Modern-round charge trend note", 1, "-",
            "Jakobsen et al. 2024 found modern Norwegian tunnel rounds trend ABOVE the NTNU model's charge predictions (more holes/charge than the model, not less) - undershooting the target band deserves engineering attention, not just overshoot",
            SrcJakobsen));

        return new Target(Math.Round(Math.Max(0.1, primaryTarget), 3), toleranceFraction, bandLabel, Math.Round(Math.Max(0.1, doedTarget), 3));
    }
}
