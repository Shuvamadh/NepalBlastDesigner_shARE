using NepalBlastDesigner.Core;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.Engine;

/// <summary>
/// NTNU prediction-model based parallel-cut tunnel blast design.
///
/// Published anchors (every value is recorded in BlastDesign.MethodTrace):
///  - NTNU model standard: 48 mm charge holes, 5.0 m standard drill length, pull = 90 % (48 mm) to 96 % (64 mm) of drilled length, 2A-05 sec. 3.33 (ENG-24).
///    [Zare 2007, 2A-05 Drill and Blast Tunnelling - Blast Design; Jakobsen et al. 2024, RMRE 57, 10.1007/s00603-023-03585-9 (NTNU model validity)]
///  - SPR blastability classes good/medium/poor (Johannessen 1973 qualitative description).
///  - Necessary uncharged (relief) hole area for 5.0 m drill length: 165 cm2 (good) to 270 cm2 (poor).
///    [NTNU 2A-05, Zare 2007]
///  - Specific charge envelope 1.05-3.25 kg/sm3 for 10-120 m2 cross sections depending on SPR.
///    [NTNU 2A-05, Zare 2007]  (log-linear interpolation between published endpoints - marked as interpolation in the trace)
///  - Contour spacing max 0.7 m (normal) / 0.5 m (strict smooth blasting) per Norwegian Vegnormal N500 (2022),
///    with a reduced-charge second contour row.
///  - Cut charging: uniform full cartridge-column charge over the charged length (UL = 0.1*lh),
///    same concentration as easer/invert zones - NTNU 2A-05 sec. 3.21 ("charged lightly over the
///    whole length"; no extra bottom charge) and Table 6.1 worked example (~1.28 kg/m over the cut
///    holes' charged length). [Zare 2007, 2A-05 sec. 3.21 and Table 6.1; user-approved 2026-09-24]
///  - Cut square expansion geometry per Persson/Holmberg/Lee (1994) ch. 19 (the NTNU model prescribes a
///    parallel large-hole cut; the quadrangle geometry is the standard published construction).
/// </summary>
public static class NtnuMethodEngine
{
    private const string SrcNtnu = "NTNU 2A-05 (Zare 2007)";
    private const string SrcDoedCharge = "DoED Guideline Table 3-26/3-27";

    public static BlastDesign Calculate(DesignInput input)
    {
        ValidationResult validation = DesignEngine.Validate(input);
        if (!validation.IsValid) throw new InvalidOperationException(string.Join(Environment.NewLine, validation.Errors));

        List<DesignTraceEntry> trace = [];
        bool sameSizeRelief = input.CutMethod == CutMethod.SmallReliefParallel;
        trace.Add(new("MethodModel", 1, "-",
            sameSizeRelief
                ? "Selected production method = NTNU parallel-hole round with a cylinder cut whose relief holes are the same size as the charged holes (no reamer)"
                : "Selected production method = NTNU parallel-hole cut model",
            sameSizeRelief
                ? "Parallel cut with same-size relief holes - Langefors & Kihlstrom 1978 ch. 8; Holmberg 1982; round per NTNU 2A-05 (Zare 2007)"
                : "NTNU parallel-hole cut model - Zare 2007 2A-05; validity: Jakobsen et al. 2024"));
        GeometryResult geometry = GeometryCalculator.Compute(input);
        TunnelSectionProfile section = TunnelSectionCatalog.Build(input);
        double area = geometry.Area;
        double d = input.HoleDiameter / 1000.0;
        SprBlastability spr = input.SprClass;
        if (input.RockMassQualityClass is >= 1 and <= 6)
        {
            trace.Add(new("Rock mass quality class", input.RockMassQualityClass, "class",
                $"Class {Roman(input.RockMassQualityClass)} -> {spr} SPR charge demand" +
                (input.RockMassQualityClass == 6 ? "; DoED Class V PF row with exceptional-ground review" : ""),
                "UI_SPEC_V4_FINAL section 3; DoED Nepal Table 6-9"));
        }
        trace.Add(new("SPR blastability class", (int)spr, "-", $"{spr} (single geology input; good=0 medium=1 poor=2)", SrcNtnu));
        double c = HolmbergRockConstant.Resolve(input, trace);
        if (input.QValue > 0)
        {
            trace.Add(new("Q-value (tunnel logging)", Math.Round(input.QValue, 3), "-",
                "Q = (RQD/Jn)*(Jr/Ja)*(Jw/SRF); charge-demand mapping when Q is the basis: class I-II (Q >= 10) Poor, III-IV (Q 0.1-10) Medium, V-VI (Q < 0.1) Good",
                "Barton et al. 1974; project mapping (BlastabilityMapper)"));
        }

        double requestedAdvance = Math.Max(0.1, input.Advance);
        double pullFactor = NtnuPullFactor.ForDiameterMm(input.HoleDiameter); // ENG-24: 2A-05 sec. 3.33, 90 % at 48 mm .. 96 % at 64 mm
        double requestedL = requestedAdvance / pullFactor;
        // ENG-20: no silent input substitutions. Every substitution is traced and warned (W131-W134).
        List<DesignWarning> inputNotes = [];
        double largeDiaMm;
        if (sameSizeRelief)
        {
            largeDiaMm = input.HoleDiameter; // ENG-42: relief holes drilled with the charged-hole bit
        }
        else if (input.EmptyHoleDiameter <= 0)
        {
            largeDiaMm = 102;
            trace.Add(new("Relief hole diameter (default)", largeDiaMm, "mm",
                "No relief-hole diameter entered (<= 0); default 102 mm used", "ENG-20 default; NTNU 2A-05 large-hole practice (102 mm)"));
            inputNotes.Add(new("W131", WarningSeverity.Info,
                "No relief-hole diameter was entered; the default 102 mm was used.",
                "Enter the actual relief-hole diameter if it differs."));
        }
        else
        {
            largeDiaMm = input.EmptyHoleDiameter; // ENG-20: used as entered, never replaced
            if (largeDiaMm < 76)
            {
                inputNotes.Add(new("W132", WarningSeverity.Warning,
                    $"Relief-hole diameter {largeDiaMm:0.#} mm is below 76 mm; the pull relation H = 0.15 + 34.1 D2 - 39.4 D2^2 is calibrated for large relief holes (>= 76 mm).",
                    "Use the diameter as entered with caution, or enter a relief hole of 76 mm or larger."));
            }
        }
        int reliefCount;
        if (sameSizeRelief)
        {
            trace.Add(new("Relief-hole diameter (same bit as the charged holes)", largeDiaMm, "mm",
                "No reamer: the relief holes are drilled with the charged-hole bit; the EmptyHoleDiameter input is not used by this cut",
                SmallReliefCutRules.Source + " sec. 8.2b"));
            if (input.EmptyHoleCount >= 1)
            {
                reliefCount = Math.Clamp(input.EmptyHoleCount, SmallReliefCutRules.MinReliefHoles, SmallReliefCutRules.MaxReliefHoles);
                trace.Add(new("Relief hole count (engineer)", reliefCount, "-",
                    $"EmptyHoleCount = {input.EmptyHoleCount}, kept within {SmallReliefCutRules.MinReliefHoles}-{SmallReliefCutRules.MaxReliefHoles} same-size holes", "input; layout limit"));
            }
            else
            {
                reliefCount = SmallReliefCutRules.RequiredReliefHoleCount(requestedL, largeDiaMm);
                trace.Add(new("Relief hole count (auto from requested drill depth)", reliefCount, "-",
                    $"smallest n of {string.Join("/", SmallReliefCutRules.PreferredCounts)} (layouts that keep the first holes between relief holes) with min(Holmberg 0.15 + 34.1 D - 39.4 D^2, Langefors Table 8:4 95 % depth) >= {requestedL:F2} m, D = d*sqrt(n)",
                    SmallReliefCutRules.EquivalentDiameterSource));
            }
        }
        else if (input.EmptyHoleCount >= 1)
        {
            reliefCount = Math.Min(input.EmptyHoleCount, 4);
            if (input.EmptyHoleCount > 4)
            {
                trace.Add(new("Relief hole count (clamped)", reliefCount, "-",
                    $"Entered {input.EmptyHoleCount} relief holes; clamped to 4 (cluster layouts exist for 1-4)", "ENG-20; engine cluster layouts 1-4"));
                inputNotes.Add(new("W133", WarningSeverity.Warning,
                    $"{input.EmptyHoleCount} relief holes were entered; the design uses 4 (cluster layouts exist for 1-4 holes).",
                    "Use a larger relief-hole diameter instead of more than four holes."));
            }
        }
        else
        {
            double autoAreaCm2 = NtnuReliefAreaCatalog.NecessaryLargeHoleAreaCm2(requestedL, spr, input.HoleDiameter);
            int autoCount = Math.Max(1, NtnuReliefAreaCatalog.LargeHoleCount(autoAreaCm2, largeDiaMm));
            reliefCount = Math.Clamp(autoCount, 1, 4);
            trace.Add(new("Relief hole count (auto from required area)", reliefCount, "-",
                $"Count = ceil(Fig. 3.7 necessary large-hole area / single relief-hole area) = ceil({autoAreaCm2:F0} cm2 / {NtnuReliefAreaCatalog.LargeHoleAreaCm2(largeDiaMm):F0} cm2) = {autoCount}, limited to the engine's cluster range 1-4" +
                $"; area read at L~{requestedL:F2} m, {spr}, {(NtnuReliefAreaCatalog.Uses64mmCurves(input.HoleDiameter) ? 64 : 48)} mm curves" +
                (NtnuReliefAreaCatalog.IsInPlottedRange(requestedL, spr, input.HoleDiameter) ? "" : "; L is OUTSIDE the plotted range of Fig. 3.7, the curve is CLAMPED to its end value"),
                NtnuReliefAreaCatalog.Fig37Citation));
        }
        double d2 = largeDiaMm / 1000.0 * Math.Sqrt(reliefCount);
        if (!sameSizeRelief && (d2 < 0.05 || d2 > 0.25))
        {
            inputNotes.Add(new("W134", WarningSeverity.Warning,
                $"Equivalent relief diameter D2 = {d2:0.###} m is outside 0.05-0.25 m; the pull relation is extrapolated.",
                "Treat the predicted pull with caution."));
        }
        trace.Add(new("Equivalent empty-hole diameter D2", Math.Round(d2, 3), "m",
            "D2 = d2 * sqrt(n), using relief-hole diameter and count", sameSizeRelief ? SmallReliefCutRules.EquivalentDiameterSource : "Jimeno et al. 1995, Drilling and Blasting of Rocks ch.22"));
        double theoreticalL = 0.15 + 34.1 * d2 - 39.4 * d2 * d2;
        if (sameSizeRelief)
        {
            double langeforsL = SmallReliefCutRules.DepthFor95PercentAdvance(d2 * 1000.0);
            trace.Add(new("Same-size relief cut: drill depth for 95 % advance", Math.Round(langeforsL, 2), "m",
                $"Langefors Table 8:4 four-section cylinder cut at phi = D2 = {d2 * 1000.0:F0} mm (interpolated; below 75 mm proportional to phi per the Table 8:3 caption); Holmberg relation gives {theoreticalL:F2} m; the smaller governs",
                SmallReliefCutRules.Source + " Tables 8:3, 8:4"));
            trace.Add(new("Same-size relief cut: classic burn-cut reach (cross-check only)", 2.2, "m",
                "Burn cuts with 30-38 mm same-size holes and heavy cut charges: about 2.0-2.2 m drill depth at 90 % advance; the light-charge cylinder layout built here reaches further",
                SmallReliefCutRules.Source + " Table 8:5"));
            theoreticalL = Math.Min(theoreticalL, langeforsL);
        }
        double maxPracticalL = input.MaxPracticalDepth > 0 ? input.MaxPracticalDepth : theoreticalL;
        double L = Math.Min(Math.Min(theoreticalL, maxPracticalL), requestedL);
        double advanceNtnu = pullFactor * L;
        double advanceJimeno = 0.95 * L;
        double advance = advanceNtnu;
        trace.Add(new("Requested advance", Math.Round(requestedAdvance, 2), "m",
            "User target pull per round; NTNU relation is treated as an upper-bound capability, not an instruction to exceed the requested round length",
            "Zare & Bruland 2006 sec. 2.1; Jakobsen et al. 2024 NTNU validation"));
        trace.Add(new("Theoretical pull from empty-hole diameter", Math.Round(0.95 * theoreticalL, 2), "m",
            "I_D2 = 0.95*(0.15 + 34.1*D2 - 39.4*D2^2)",
            "Jimeno et al. 1995 ch.22; Zare & Bruland 2006 sec. 2.1"));
        trace.Add(new("Four-section cut drill depth L", Math.Round(L, 2), "m",
            "L = min(0.15 + 34.1*D2 - 39.4*D2^2, max practical depth, requested advance/pull factor)", "Jimeno et al. 1995 ch.22; Holmberg four-section cut; Zare & Bruland 2006 sec. 2.1"));
        trace.Add(new("Expected advance I (NTNU pull basis, applied)", Math.Round(advanceNtnu, 2), "m",
            $"I = {pullFactor:0.###} * L; NTNU 2A-05 sec. 3.33: \"The pull is presupposed to be 90 % of drillhole length for 48 mm drill hole diameter and 96 % for 64 mm drill hole diameter\"; linear between 48 and 64 mm, clamped outside = engineering approximation (hole diameter {input.HoleDiameter:0.#} mm)", SrcNtnu));
        trace.Add(new("NTNU pull factor", Math.Round(pullFactor, 3), "-", "Fraction of drilled length obtained as advance, by charged-hole diameter", NtnuPullFactor.Source));
        trace.Add(new("Expected advance I (Jimeno 0.95L basis, cross-check only)", Math.Round(advanceJimeno, 2), "m",
            "I = 0.95 * L (Jimeno four-section basis; traced for comparison, not applied)", "Jimeno et al. 1995 ch.22"));

        double suppliedReliefAreaCm2 = reliefCount * (Math.PI / 4.0 * largeDiaMm * largeDiaMm / 100.0);
        double requiredReliefAreaCm2 = NtnuReliefAreaCatalog.NecessaryLargeHoleAreaCm2(L, spr, input.HoleDiameter);
        bool reliefAreaClamped = !NtnuReliefAreaCatalog.IsInPlottedRange(L, spr, input.HoleDiameter);
        trace.Add(new("Supplied relief-hole area", Math.Round(suppliedReliefAreaCm2, 0), "cm2",
            $"{reliefCount} x pi/4*dg^2, dg = {largeDiaMm:F0} mm", "computed"));
        trace.Add(new("Required relief-hole area (Fig. 3.7)", Math.Round(requiredReliefAreaCm2, 0), "cm2",
            $"Fig. 3.7 necessary large-hole area at L = {L:F2} m, {spr}, {(NtnuReliefAreaCatalog.Uses64mmCurves(input.HoleDiameter) ? 64 : 48)} mm curves" +
            (reliefAreaClamped ? "; L is OUTSIDE the plotted range of Fig. 3.7, the curve is CLAMPED to its end value" : "; inside the plotted range") +
            (spr == SprBlastability.Medium ? "; Medium = mean of the Poor and Good curves (engineering interpolation)" : ""),
            NtnuReliefAreaCatalog.Fig37Citation));

        // ---- Charging -----------------------------------------------------------------------
        double qAvail = PatternLayoutUtil.LinearCharge(input.ExplosiveSnapshot);
        double sAnfo = input.ExplosiveSnapshot.RWS > 0 ? input.ExplosiveSnapshot.RWS / 100.0 : 1.0;
        // ENG-23: the cut is loaded and its geometry basis computed with the Cut-zone product; qAvail/sAnfo
        // (main explosive) stay for the shared energy correction fE below, which scales three zones at once.
        ExplosiveProduct cutProduct = input.ProductFor(ChargeZone.Cut);
        double qAvailCut = PatternLayoutUtil.LinearCharge(cutProduct);
        double sAnfoCut = cutProduct.RWS > 0 ? cutProduct.RWS / 100.0 : 1.0;
        double qCutLeeEq3 = 240.0 * d * d2 * c / sAnfoCut;
        double qCutEq7CrossCheck = 1000.0 * c * d * d / sAnfoCut;
        const double fauskeStringAnchor = 0.90;
        // Decoupled 2026-09-24 (main-session review of 0a7de02, ENG-4/ENG-1): the cut SQUARE-
        // EXPANSION GEOMETRY (Jimeno/Holmberg/Lee bn burden progression in BuildParallelCut) is a
        // Langefors/Lee-style charge-coupling formula, not a charge-quantity decision - NTNU 2A-05
        // sets cut geometry by distance rules instead (sec. 3.23 Table 3.1 spacing a = 1.5-2.0*dg,
        // burden vs established opening Fig. 3.8). qCutGeometryBasis keeps feeding that geometry
        // formula the same max(Lee Eq.3, Fauske 0.90 kg/m) value it used before the cut-charge
        // decision below, so cut hole positions are unaffected by the charge-quantity change.
        double qCutGeometryBasis = Math.Max(qCutLeeEq3, fauskeStringAnchor);
        // Governing charge quantity (user-approved 2026-09-24, ENG-4/ENG-1): NTNU 2A-05 sec. 3.21
        // prescribes a uniform, lightly-loaded charge over the whole charged length of the cut
        // holes - not a concentrated bottom charge - and Table 6.1's worked example loads every
        // cut hole with a full cartridge column at the same concentration as the easer/invert
        // zones. Freezing (sintering/blowout) is controlled by geometry (2A-05 sec. 3.23 Table 3.1
        // spacing a = 1.5-2.0*dg, and burden vs established opening per Fig. 3.8), which this
        // engine already applies via qCutGeometryBasis above and the relief-hole/Kbl burden-
        // spacing model - not by boosting the charge concentration. This qCut is the quantity of
        // explosive LOADED into the cut holes; it does not feed the geometry formula. Lee Eq.3 and
        // Fauske are retained below purely as traced comparison/cross-check entries.
        double qCut = qAvailCut;
        trace.Add(new("Available fully coupled cartridge concentration qf", Math.Round(qAvail, 2), "kg/m",
            "qf = explosive density * pi * cartridge diameter^2 / 4", SrcDoedCharge));
        trace.Add(new("Cut charge concentration", Math.Round(qCut, 2), "kg/m",
            "qCut = qf (full cartridge-column charge, uniform over the charged length, UL = 0.1*lh) - governing per 2A-05 sec. 3.21 (\"charged lightly over the whole length\"; no extra bottom concentration) " +
            "and Table 6.1 worked example (~1.28 kg/m over the cut holes' charged length); freezing safety comes from geometry (2A-05 sec. 3.23), not charge concentration. " +
            "This is the LOADED charge quantity only - cut square-expansion geometry is decoupled and still driven by qCutGeometryBasis below (unchanged from before this decision), per NTNU 2A-05's distance-based cut-geometry rules",
            "NTNU 2A-05 (Zare 2007) sec. 3.21 and Table 6.1; user-approved 2026-09-24"));
        trace.Add(new("Cut geometry basis concentration (drives square-expansion burden only, not the loaded charge)", Math.Round(qCutGeometryBasis, 2), "kg/m",
            "qCutGeometryBasis = max(240*d*phi*c/S_ANFO, 0.90 kg/m Fauske string-charge anchor) - feeds only the Jimeno/Holmberg/Lee bn cut-square-expansion burden formula in BuildParallelCut, decoupled from the loaded cut charge (qCut) above; unchanged from the pre-2026-09-24 (0a7de02) behavior so cut hole positions are unaffected by the cut-charge decision",
            "Lee, Jong, Kim, Choi & Jeon 2002, Eq. (3); Fauske 2002; engineering approximation"));
        trace.Add(new("Cut charge concentration (Lee Eq.3 cross-check only, not applied)", Math.Round(qCutLeeEq3, 2), "kg/m",
            "qCutLeeEq3 = 240*d*phi*c/S_ANFO - traced for comparison only; superseded as the loaded cut charge by the 2A-05 sec. 3.21/Table 6.1 uniform full-column rule above (still used, via qCutGeometryBasis, to drive cut geometry)",
            "Lee, Jong, Kim, Choi & Jeon 2002, Eq. (3)"));
        trace.Add(new("Cut charge concentration (Fauske string-charge anchor, cross-check only, not applied)", fauskeStringAnchor, "kg/m",
            "0.90 kg/m string-charge anchor - traced for comparison only; superseded as the loaded cut charge by the 2A-05 sec. 3.21/Table 6.1 uniform full-column rule above (still used, via qCutGeometryBasis, to drive cut geometry)",
            "Fauske 2002; engineering approximation"));
        trace.Add(new("Cut charge concentration (Eq. 7 cross-check only)", Math.Round(qCutEq7CrossCheck, 2), "kg/m",
            "q_l = 1000*c*d^2/s; Lee et al. assign this expression to V-cut holes, so it is retained here only as an audit cross-check",
            "Lee, Jong, Kim, Choi & Jeon 2002, Eq. (7)"));

        SpecificChargeTargetCalculator.Target scTarget = SpecificChargeTargetCalculator.EstimateTarget(input, area, spr, L, trace);

        // ---- Zone geometry: NTNU catalog (Zare & Bruland 2006 Table 2) is the primary source ----
        // ENG-16 step 2 (finding E1): NTNU corrects the AREA per hole by the inverse of kbl from the
        // Fig. 3.10/3.11 inset, so burden and spacing each scale by 1/sqrt(kbl). The engine used to
        // multiply B and S by an approximate "empty-hole area ratio" (0.75 at 3 m), which made short
        // rounds far denser - the opposite of NTNU (shorter rounds need slightly fewer holes).
        double kbl = NtnuDrillHoleCountCatalog.Kbl(L, input.SkillLevel, input.HoleDiameter);
        double lengthScale = 1.0 / Math.Sqrt(Math.Max(0.05, kbl));
        bool kblClamped = !NtnuDrillHoleCountCatalog.IsDrilledLengthInPlottedRange(L, input.SkillLevel, input.HoleDiameter);
        trace.Add(new("Drilling skill level (kbl)", (int)input.SkillLevel, "-",
            $"{input.SkillLevel} (input; Low=0 Medium=1 High=2); Medium = mean of the Low and High kbl curves (engineering interpolation)",
            NtnuDrillHoleCountCatalog.Fig310Citation));
        trace.Add(new("Kbl length-correction factor", Math.Round(kbl, 3), "-",
            $"kbl(L={L:F2} m, {input.SkillLevel} skill, {(NtnuDrillHoleCountCatalog.UsesFig311(input.HoleDiameter) ? "Fig. 3.11" : "Fig. 3.10")} inset) = {kbl:F3}" +
            (kblClamped ? ", L is OUTSIDE the plotted range of the inset, CLAMPED to its end value" : "") +
            $"; area per hole = table area / kbl, so B and S x 1/sqrt(kbl) = {lengthScale:F3}",
            "NTNU 2A-05 sec. 3.46 and Figs. 3.10/3.11 (kbl inset); worked example sec. 6.13; Zare & Bruland 2006 sec. 2.2; ENG-16"));

        // ENG-16 step 3 (finding E2, owner decision OD-1 = B): the 45-48 mm table values presume the
        // loading of the NTNU worked example. A hole that carries less energy per metre breaks a
        // proportionally smaller area. Not applied to the contour, nor to the 64 mm table row.
        bool smallHoleRow = input.HoleDiameter <= 52.0;
        double energyRatioRaw = smallHoleRow
            ? qAvail * sAnfo / (NtnuTableBasisChargeKgPerM * NtnuTableBasisWeightStrength)
            : 1.0;
        double energySane = Math.Clamp(energyRatioRaw, 0.5, 1.5);
        // ENG-45 (owner-approved 2026-12-12): the correction only densifies. Loading weaker than the NTNU basis breaks a
        // smaller area per hole (OD-1 option B); loading at or above the basis keeps the NTNU table geometry, because
        // NTNU's burdens depend on hole diameter and blastability only (Zare & Bruland 2006 Table 4) and its explosive
        // effect is carried by the necessary charging (Figs 4/5). Before ENG-45, ANFO in 45 mm holes (fE 1.19) got a
        // sparser pattern than NTNU: 33 holes for the Zare & Bruland sec. 4.6 face where NTNU needs 45.
        double energyRatio = Math.Min(1.0, energySane);
        bool energyCapped = energySane > 1.0;
        double energyScale = Math.Sqrt(energyRatio);
        trace.Add(new("NTNU energy correction fE", Math.Round(energyRatio, 3), "-",
            smallHoleRow
                ? $"fE = (q*s)_actual / (q*s)_basis = ({qAvail:F2} kg/m x {sAnfo:F2}) / ({NtnuTableBasisChargeKgPerM:F2} kg/m x {NtnuTableBasisWeightStrength:F2}) = {energyRatioRaw:F3}" +
                  (Math.Abs(energyRatioRaw - energySane) > 1e-9 ? ", CLAMPED to 0.5-1.5 - check the explosive data" : "") +
                  (energyCapped ? $"; CAPPED at 1.000: loading at or above the NTNU basis keeps the table geometry (ENG-45)" : "") +
                  $"; area per hole x fE, so B and S x sqrt(fE) = {energyScale:F3} for lifters, easers and the row nearest the contour; never for the contour. " +
                  $"Basis = NTNU worked example (Kemix A, aluminised cartridged emulsion); its weight strength {NtnuTableBasisWeightStrength:F2} relative to ANFO is DERIVED with the Langefors formula from the manufacturer's energy 3.7 MJ/kg and gas volume 1040 dm3/kg (ENGINEERING APPROXIMATION: present-day product data)"
                : "not applied: the 64 mm table row (2A-05 Table 3.3) is taken as it stands (engineering approximation - no basis loading is recorded for it)",
            "NTNU 2A-05 sec. 6.14 and Table 6.1 (Kemix A, easers 3.85 kg over 3.0 m = 1.28 kg/m); FORCIT product catalogue 2026 (Kemix A, ANFO); Langefors & Kihlstrom 1963 (weight strength; burden proportional to sqrt(q*s)); roadmap OD-1 option B; ENG-16; cap at 1.0 ENG-45 (owner-approved 2026-12-12)"));

        double zoneScale = lengthScale * energyScale;
        bool diameterClamped = NtnuBurdenSpacingCatalog.IsDiameterOutsideTables(input.HoleDiameter);
        double contourAreaFraction = NtnuBurdenSpacingCatalog.ContourIntervalFraction(area);
        trace.Add(new("NTNU table hole-diameter basis", Math.Round(Math.Clamp(input.HoleDiameter, NtnuBurdenSpacingCatalog.MinTableDiameterMm, NtnuBurdenSpacingCatalog.MaxTableDiameterMm), 1), "mm",
            $"5 m basis values interpolated linearly in hole diameter between the 45, 48 and 64 mm rows; hole diameter {input.HoleDiameter:F1} mm" +
            (diameterClamped ? $" is OUTSIDE 45-64 mm, the nearest row is used (CLAMPED, warning W139)" : " is inside 45-64 mm") +
            $"; {spr}" + (spr == SprBlastability.Medium ? " = midpoint of Good and Poor (engineering interpolation)" : ""),
            NtnuBurdenSpacingCatalog.PrimaryCitation));
        double bLift = NtnuBurdenSpacingCatalog.BurdenAt5m(HoleGroupType.Lifter, input.HoleDiameter, spr) * zoneScale;
        double sLift = NtnuBurdenSpacingCatalog.SpacingAt5m(HoleGroupType.Lifter, input.HoleDiameter, spr) * zoneScale;
        double bRowNear = NtnuBurdenSpacingCatalog.BurdenAt5m(HoleGroupType.Auxiliary, input.HoleDiameter, spr) * zoneScale;
        double sRowNear = NtnuBurdenSpacingCatalog.SpacingAt5m(HoleGroupType.Auxiliary, input.HoleDiameter, spr) * zoneScale;

        double bStopeCatalog = NtnuBurdenSpacingCatalog.BurdenAt5m(HoleGroupType.Stoping, input.HoleDiameter, spr) * zoneScale;
        double sStopeCatalog = NtnuBurdenSpacingCatalog.SpacingAt5m(HoleGroupType.Stoping, input.HoleDiameter, spr) * zoneScale;
        double practicalStopeCap = Math.Min(1.25, 0.6 * L);
        double bStope = Math.Min(bStopeCatalog, Math.Max(0.35, practicalStopeCap));
        double stopeCapRatio = bStopeCatalog > 0 ? bStope / bStopeCatalog : 1.0;
        double sStope = sStopeCatalog * stopeCapRatio;

        double bContourCatalog = NtnuBurdenSpacingCatalog.BurdenAt5m(HoleGroupType.Contour, input.HoleDiameter, spr, area) * lengthScale;
        double sContourCatalog = NtnuBurdenSpacingCatalog.SpacingAt5m(HoleGroupType.Contour, input.HoleDiameter, spr, area) * lengthScale;
        // OD-9 (docs/DECISIONS_2026-12-08.md): the 0.7 m / 15 d cap is a smooth-blasting rule (Persson et al.;
        // Vegnormal N500), not an NTNU one. It applies only when the engineer specifies contour blasting;
        // otherwise the NTNU 2A-05 sec. 3.46 table value by area stands.
        bool contourCapApplies = input.ContourQuality == ContourQualityClass.ContourBlasting;
        double sContour = contourCapApplies ? Math.Min(sContourCatalog, Math.Min(0.7, 15.0 * d)) : sContourCatalog;
        double contourCapRatio = sContourCatalog > 0 ? sContour / sContourCatalog : 1.0;
        double bContour = bContourCatalog * contourCapRatio;
        // ENG-35: structural orientation tightens contour spacing (burden unchanged).
        double structuralSpacing = StructuralCorrection.ContourSpacingFactor(input);
        if (Math.Abs(structuralSpacing - 1.0) > 1e-9)
        {
            trace.Add(new("Structural contour spacing factor (applied)", Math.Round(structuralSpacing, 3), "x",
                $"S_contour {sContour:F2} m x {structuralSpacing:0.00} = {sContour * structuralSpacing:F2} m", StructuralCorrection.Source));
            sContour *= structuralSpacing;
        }

        // Retained as a traced cross-check only, per AGENTS.md (not used for pattern geometry).
        // ENG-32: Math.Clamp throws when min > max, which happened for L below 0.917 m; the lower limit now
        // never exceeds the upper one (identical result for every L of 0.917 m or more).
        double bStopeLangeforsHi = Math.Min(1.25, 0.6 * L);
        double bStopeLangeforsLo = Math.Min(0.55, bStopeLangeforsHi);
        ExplosiveProduct stopeProduct = input.ProductFor(ChargeZone.Stoping);
        double bStopeLangefors = Math.Clamp(HolmbergBurden(PatternLayoutUtil.LinearCharge(stopeProduct),
            stopeProduct.RWS > 0 ? stopeProduct.RWS / 100.0 : 1.0, c, 1.45, 1.25), bStopeLangeforsLo, bStopeLangeforsHi);

        // NOTE: "Stoping burden B", "Stoping spacing S", and "Contour burden B" are load-bearing
        // trace item names — ChargingQualityModule, PatternQualityAnalyzer, and
        // PredictedOutcomesModule look them up by exact Item string to recover the applied
        // geometry. Do not rename them; put provenance detail in the Formula/Source fields.
        trace.Add(new("Lifter burden B", Math.Round(bLift, 2), "m",
            $"Tables 3.2/3.3 invert value ({spr}, {input.HoleDiameter:F0} mm) x {lengthScale:F3} (1/sqrt(kbl)) x {energyScale:F3} (sqrt(fE))", NtnuBurdenSpacingCatalog.PrimaryCitation));
        trace.Add(new("Lifter spacing S", Math.Round(sLift, 2), "m",
            $"Tables 3.2/3.3 invert value ({spr}, {input.HoleDiameter:F0} mm) x {lengthScale:F3} (1/sqrt(kbl)) x {energyScale:F3} (sqrt(fE))", NtnuBurdenSpacingCatalog.PrimaryCitation));
        trace.Add(new("Stoping burden B", Math.Round(bStope, 2), "m",
            $"B = sqrt(Fs/1.2) at 5 m x {lengthScale:F3} (1/sqrt(kbl)) x {energyScale:F3} (sqrt(fE)), capped at min(1.25 m, 0.6*L) practical drill-depth limit", NtnuBurdenSpacingCatalog.PrimaryCitation));
        trace.Add(new("Stoping spacing S", Math.Round(sStope, 2), "m",
            "S = 1.2B (Table 3 S/B ratio), same cap ratio applied as burden", NtnuBurdenSpacingCatalog.PrimaryCitation));
        trace.Add(new("Stoping area check Fs", Math.Round(bStope * sStope, 3), "m2",
            $"B*S at applied geometry vs catalog Fs x fE / kbl = {NtnuBurdenSpacingCatalog.StopingAreaAt5m(input.HoleDiameter, spr) * zoneScale * zoneScale:F3} m2 (residual only if the practical-depth cap engaged)",
            NtnuBurdenSpacingCatalog.PrimaryCitation));
        trace.Add(new("Row-nearest-contour burden B", Math.Round(bRowNear, 2), "m",
            $"Tables 3.2/3.3 'row nearest contour' value ({spr}, {input.HoleDiameter:F0} mm) x {lengthScale:F3} (1/sqrt(kbl)) x {energyScale:F3} (sqrt(fE))", NtnuBurdenSpacingCatalog.PrimaryCitation));
        trace.Add(new("Row-nearest-contour spacing S", Math.Round(sRowNear, 2), "m",
            $"Tables 3.2/3.3 'row nearest contour' value ({spr}, {input.HoleDiameter:F0} mm) x {lengthScale:F3} (1/sqrt(kbl)) x {energyScale:F3} (sqrt(fE))", NtnuBurdenSpacingCatalog.PrimaryCitation));
        trace.Add(new("Contour burden B", Math.Round(bContour, 2), "m",
            $"Tables 3.2/3.3 contour burden interval interpolated by face area {area:F1} m2 (fraction {contourAreaFraction:F2} between 20 and 120 m2, 2A-05 sec. 3.46) x {lengthScale:F3} (1/sqrt(kbl); no energy correction), scaled down with spacing if capped by Vegnormal N500 (contour blasting only, OD-9)", NtnuBurdenSpacingCatalog.PrimaryCitation + "; " + NtnuBurdenSpacingCatalog.ContourAreaCitation));
        trace.Add(new("Contour spacing S", Math.Round(sContour, 2), "m",
            contourCapApplies
                ? $"min(Tables 3.2/3.3 contour spacing interval interpolated by face area {area:F1} m2 (fraction {contourAreaFraction:F2}) x {lengthScale:F3} (1/sqrt(kbl)), 15*d, 0.7 m) - cap applied because contour quality = ContourBlasting (OD-9); catalog value {sContourCatalog:F3} m"
                : $"Tables 3.2/3.3 contour spacing interval interpolated by face area {area:F1} m2 (fraction {contourAreaFraction:F2}) x {lengthScale:F3} (1/sqrt(kbl)); no 0.7 m / 15*d smooth-blasting cap because contour quality = {input.ContourQuality} (OD-9)",
            NtnuBurdenSpacingCatalog.PrimaryCitation + "; " + NtnuBurdenSpacingCatalog.ContourAreaCitation + (contourCapApplies ? "; Vegnormal N500 smooth blasting" : "")));
        trace.Add(new("Stoping burden B (Langefors cross-check only, not applied)", Math.Round(bStopeLangefors, 2), "m",
            "B = 0.9*sqrt(q_b*s/(c*f*(S/B))), f=1.45, S/B=1.25 - retained per AGENTS.md as a traced cross-check, not used for pattern geometry",
            "Jimeno et al. 1995 ch.22; Langefors & Kihlstrom 1963; Lee/Kim 2005"));

        // The cut uses the NTNU string-charge stem. ChargingModule is the sole authority for
        // all non-cut stems and traces the applicable DoED or contour-mode rule after charging.
        double stemCut = 0.1 * L;
        double stem = 0.3 * L;
        trace.Add(new("Cut stemming (NTNU string mode)", Math.Round(stemCut, 2), "m", "UL_cut = 0.1 * L; non-cut stemming is assigned later by ChargingModule", "Zare & Bruland 2006 sec. 2.3"));

        // ---- Build pattern --------------------------------------------------------------------
        List<BlastHole> holes = [];
        ProfilePoint cutCenter = PatternLayoutUtil.CutCenter(section);
        double firstBurden = BuildParallelCut(input, section, holes, cutCenter, d2, largeDiaMm, reliefCount, L, stemCut, qCut, qCutGeometryBasis, sAnfoCut, c, d, trace, sameSizeRelief);
        BuildLifters(input, section, holes, bLift, sLift, L, PatternLayoutUtil.LinearCharge(input.ProductFor(ChargeZone.Lifter)), trace);
        BuildContour(input, section, holes, sContour, bContour, bStope, sLift, L, PatternLayoutUtil.LinearCharge(input.ProductFor(ChargeZone.Contour)), trace);
        ContourParallelRingGenerator.CutEnvelope cutGuard = ContourParallelRingGenerator.EnvelopeFromHoles(
            holes.Where(h => h.Group is HoleGroupType.Cut or HoleGroupType.Empty), cutCenter, 0.5 * bStope);
        ContourParallelRingGenerator.Generate(new ContourParallelRingGenerator.Request(
            input, section, holes, cutGuard,
            ContourCollarOffset: 0.10,
            ContourBurden: bContour,
            StopingBurden: bStope,
            RowNearestSpacing: sRowNear,
            StopingSpacing: sStope,
            HoleLength: L,
            LinearChargeKgPerM: PatternLayoutUtil.LinearCharge(stopeProduct),
            MethodLabel: "NTNU",
            Trace: trace,
            FillFloorBand: true));

        ChargingModule.ApplyDoedCharging(input, holes, new ZoneChargeBurdens(bLift, bStope, bRowNear, bContour), qCut, trace,
            ntnuZoneCharging: true);
        PatternLayoutUtil.NumberHoles(holes);
        DesignEngine.AssignChargeCombinationIds(holes);
        double closureDeviationPercent = AddClosureTrace(input, area, spr, kbl, holes, trace);
        DetonatorPlanEngine.Apply(holes, trace, input);
        PatternLayoutUtil.ApplyPerimeterLookoutAngles(input, holes);
        trace.Add(new("Hole bottom coordinate model", 1, "-",
            "BottomX/BottomY/BottomAdvance are computed from hole length and lookout angle; contour/lifter holes use the outward section normal, cut/stoping holes use the drill azimuth in the face plane",
            $"{Branding.ShortName} engine geometry convention"));
        PatternLayoutUtil.AssignGlobalCoordinates(input, holes);

        BlastDesign result = Assemble(input, geometry, holes, advance, trace, sameSizeRelief ? CutMethod.SmallReliefParallel : CutMethod.BurnParallel,
            sameSizeRelief
                ? "Parallel cut with relief holes of the charged-hole size (no reamer), on the NTNU round."
                : "NTNU parallel large-hole cut is the prescribed cut for this method.");
        CutValidityModule.Apply(result);
        CutExpansionCheck.Apply(result);
        result.Warnings.AddRange(inputNotes); // ENG-20
        AddPoorRockMassWarning(input, result);
        AddSpecificChargeReviewWarning(result, scTarget);
        AddNtnuAdvanceLimitWarning(result, requestedAdvance, advance, pullFactor * theoreticalL, pullFactor * maxPracticalL);
        AddReliefAreaWarning(result, input.EmptyHoleCount >= 1, suppliedReliefAreaCm2, requiredReliefAreaCm2);
        if (sameSizeRelief)
        {
            double ep = Math.Max(0, input.AngularDeviationMPerM) * L + Math.Max(0, input.CollaringErrorM);
            SmallReliefCutRules.AddChecks(result, input, qCut, sAnfoCut, d2, firstBurden, ep, result.MethodTrace);
        }
        AddHoleDiameterWarning(result, input.HoleDiameter);
        AddClosureWarning(result, closureDeviationPercent);
        return result;
    }

    /// <summary>
    /// ENG-16 step 4: closure check of 2A-05 sec. 3.32 / 6.13. N_necessary = N_chart(area) x kbl x contour-quality
    /// factor; N_actual = holes of the pattern except the large (empty) holes. Returns the deviation in percent
    /// of N_necessary (actual above necessary is positive). Traces all three values.
    /// </summary>
    private static double AddClosureTrace(DesignInput input, double area, SprBlastability spr, double kbl, List<BlastHole> holes, List<DesignTraceEntry> trace)
    {
        double chartN = NtnuDrillHoleCountCatalog.ChartHoleCount(area, spr, input.HoleDiameter);
        double quality = NtnuClosureCheck.ContourQualityFactor(input.ContourQuality);
        double necessary = chartN * kbl * quality;
        int actual = holes.Count(h => h.Group != HoleGroupType.Empty);
        double deviationPercent = necessary > 0 ? (actual - necessary) / necessary * 100.0 : 0.0;
        bool areaClamped = !NtnuDrillHoleCountCatalog.IsAreaInPlottedRange(area, spr, input.HoleDiameter);
        trace.Add(new("NTNU closure: necessary holes N_necessary", Math.Round(necessary, 1), "-",
            $"N_necessary = N_chart(A = {area:F1} m2, {spr}, {(NtnuDrillHoleCountCatalog.UsesFig311(input.HoleDiameter) ? "Fig. 3.11" : "Fig. 3.10")}) x kbl x contour-quality factor = {chartN:F1} x {kbl:F3} x {quality:F2} ({input.ContourQuality})" +
            (areaClamped ? "; the face area is OUTSIDE the plotted range of the figure, the curve is CLAMPED to its end value" : "") +
            (spr == SprBlastability.Medium ? "; Medium = mean of the Poor and Good curves (engineering interpolation)" : "") +
            $"; skill {input.SkillLevel}",
            NtnuClosureCheck.Citation));
        trace.Add(new("NTNU closure: actual holes N_actual", actual, "-",
            "N_actual = charged holes of the pattern, large (empty) holes excluded", NtnuClosureCheck.Citation));
        trace.Add(new("NTNU closure: deviation", Math.Round(deviationPercent, 1), "%",
            $"(N_actual - N_necessary) / N_necessary = ({actual} - {necessary:F1}) / {necessary:F1}; warning W140 when |deviation| > {NtnuClosureCheck.WarnDeviationPercent:F0} %",
            NtnuClosureCheck.Citation));
        return deviationPercent;
    }

    /// <summary>W139: the hole diameter is outside the 45-64 mm of the NTNU burden/spacing tables, so the nearest row was used.</summary>
    public static void AddHoleDiameterWarning(BlastDesign design, double holeDiameterMm)
    {
        if (!NtnuBurdenSpacingCatalog.IsDiameterOutsideTables(holeDiameterMm)) return;
        design.Warnings.Add(new("W139", WarningSeverity.Warning,
            $"Hole diameter {holeDiameterMm:0.#} mm is outside the 45-64 mm range of the NTNU burden/spacing tables; the values of the nearest row were used (clamped).",
            "Check burden and spacing against a published basis for this hole diameter before using the pattern."));
    }

    /// <summary>W140: the number of charged holes deviates from the NTNU necessary number by more than 10 %.</summary>
    public static void AddClosureWarning(BlastDesign design, double deviationPercent)
    {
        if (Math.Abs(deviationPercent) <= NtnuClosureCheck.WarnDeviationPercent) return;
        design.Warnings.Add(new("W140", WarningSeverity.Warning,
            $"The pattern has {Math.Abs(deviationPercent):0.#} % {(deviationPercent > 0 ? "more" : "fewer")} charged holes than the NTNU 2A-05 necessary number (closure check, limit {NtnuClosureCheck.WarnDeviationPercent:0} %).",
            "Review the burden/spacing basis, the drilling skill level and the contour quality class, or accept the deviation with a documented reason. See the closure entries of the method trace."));
    }

    /// <summary>Low charge demand does not mean easy tunnelling: Q &lt; 1 ground needs short rounds and quick support.</summary>
    internal static void AddPoorRockMassWarning(DesignInput input, BlastDesign design)
    {
        int rockClass = BlastabilityMapper.ResolveRockClass(input);
        if (rockClass == 6)
        {
            design.Warnings.Add(new("W116", WarningSeverity.Error,
                "Class VI exceptional ground: the calculated blast pattern requires senior geotechnical and blasting-engineer review before use.",
                "Use a forced short round, confirm immediate support and groundwater controls, and obtain documented senior approval. Class V DoED charging is used only as an advisory basis."));
            design.MethodTrace.Add(new("Rock mass quality class", 6, "class",
                "V4 Class VI; DoED Table 6-9 Class V powder-factor row used with escalated review",
                "UI_SPEC_V4_FINAL section 3; DoED Nepal Table 6-9 five-class charging basis"));
        }
        if (input.QValue > 0 && input.QValue < 1)
        {
            design.Warnings.Add(new("W103", WarningSeverity.Info, // ENG-29: advice on the entered rock class, not a finding
                $"Very poor rock mass (Q = {input.QValue:0.###}). Blastability mapping reduces charge, but round length and support need separate review.",
                "Consider reducing the advance per round and confirm support installation timing with the geotechnical engineer."));
        }
    }

    /// <summary>Relief-hole area below the SPR-class requirement only warns when the engineer forced the hole count; the auto path already sizes to the requirement.</summary>
    internal static void AddReliefAreaWarning(BlastDesign design, bool userForcedCount, double suppliedAreaCm2, double requiredAreaCm2)
    {
        if (!userForcedCount) return;
        if (suppliedAreaCm2 >= requiredAreaCm2) return;
        design.Warnings.Add(new("W114", WarningSeverity.Warning,
            $"Supplied relief-hole area ({suppliedAreaCm2:0} cm2) is below the SPR-class requirement ({requiredAreaCm2:0} cm2) at this drilled length.",
            "Increase relief-hole diameter or count, or accept reduced cut performance/pull. See NTNU 2A-05 necessary uncharged-area guidance (Zare 2007)."));
    }

    /// <summary>
    /// Unified specific-charge review warning (FABLE5 S1c, supersedes F2). Checks ONLY the
    /// primary band (NTNU envelope +/-25% for parallel; V-cut field/design anchors +/-30% for
    /// V-cut, both set by SpecificChargeTargetCalculator per the cut method). DoED Table 6-9 is
    /// traced for visibility but is WARN-only by design - it never contributes to this check,
    /// per the 2026-07-17 owner decision that DoED is an explosive-quantity-estimation guideline,
    /// not a blast design standard. W104 remains retired; W106 is the sole specific-charge review
    /// warning.
    /// </summary>
    internal static void AddSpecificChargeReviewWarning(BlastDesign design, SpecificChargeTargetCalculator.Target target)
    {
        double sc = design.SpecificCharge;
        if (target.PrimaryKgPerM3 <= 0) return;
        double lo = (1 - target.PrimaryToleranceFraction) * target.PrimaryKgPerM3;
        double hi = (1 + target.PrimaryToleranceFraction) * target.PrimaryKgPerM3;
        if (sc >= lo && sc <= hi) return;

        design.Warnings.Add(new("W106", WarningSeverity.Warning,
            $"Computed specific charge ({sc:0.##} kg/m3) falls outside the {target.PrimaryBandLabel} band {lo:0.##}-{hi:0.##} kg/m3 " +
            $"(target {target.PrimaryKgPerM3:0.##}; DoED Table 6-9 reference {target.DoedKgPerM3:0.##} kg/m3, cross-check only, never fails).",
            "Cross-check only: review the design method's own target band, explosive cartridge diameter, charge concentration, and hole count. The software has not auto-adjusted the design. Jakobsen et al. 2024 found modern Norwegian rounds trend above the NTNU model - undershooting the band deserves engineering attention too, not just overshoot."));
    }

    private static void AddNtnuAdvanceLimitWarning(BlastDesign design, double requestedAdvance, double computedAdvance,
        double reliefHoleCapability, double practicalCapability)
    {
        if (requestedAdvance <= computedAdvance + 0.02) return;

        string limitingBasis = reliefHoleCapability <= practicalCapability
            ? "equivalent empty-hole diameter"
            : "maximum practical drill depth";
        design.Warnings.Add(new("W111", WarningSeverity.Info,
            $"Requested NTNU advance was reduced from {requestedAdvance:0.##} m to {computedAdvance:0.##} m by the {limitingBasis} limit.",
            "Increase relief-hole diameter/count or drilling depth if a longer parallel-cut round is required, then review the Method Trace before approval."));
    }

    internal static BlastDesign Assemble(DesignInput input, GeometryResult geometry, List<BlastHole> holes, double advance,
        List<DesignTraceEntry> trace, CutMethod cutUsed, string cutReason)
    {
        MethodModel methodModel = cutUsed == CutMethod.Wedge ? MethodModel.SwedishLangefors : MethodModel.NtnuModel;
        string modelSource = methodModel == MethodModel.SwedishLangefors
            ? "Corrected Swedish/Holmberg/Langefors V-cut model - Langefors & Kihlstrom (1963); Holmberg (1982); Olofsson (1990); Lee et al. (2002)"
            : "Corrected four-section Holmberg parallel cut model - Jimeno et al. (1995) ch.22; Holmberg (1982); Lee et al. (2002)";
        if (!trace.Any(t => t.Item.Equals("MethodModel", StringComparison.OrdinalIgnoreCase)))
        {
            trace.Insert(0, new("MethodModel", (int)methodModel, "-", modelSource, modelSource));
        }

        double volume = geometry.Area * advance;
        DesignTotals.Totals totals = DesignTotals.Compute(holes, volume, input);
        double drilling = totals.Drilling;
        double charge = totals.Charge;
        trace.Add(new("Specific charge (result)", Math.Round(volume > 0 ? charge / volume : 0, 2), "kg/m3", "total charge / (face area * advance)", "computed"));
        trace.Add(new("Specific drilling (result)", Math.Round(volume > 0 ? drilling / volume : 0, 2), "m/m3", "total drilled metres / (face area * advance)", "computed"));
        trace.Add(new("Specific hole (result)", Math.Round(volume > 0 ? holes.Count / volume : 0, 3), "hole/m3", "total holes / (face area * advance) - FR-01-style summary strip metric", "computed"));
        trace.Add(new("Charge concentration (result)", Math.Round(drilling > 0 ? charge / drilling : 0, 3), "kg/m", "total charge / total drilled metres, round-wide average - FR-01-style summary strip metric", "computed"));

        input.Advance = Math.Round(advance, 2);
        input.CutMethod = cutUsed;

        BlastDesign design = new()
        {
            Input = input,
            Pattern = new BlastPattern { Holes = holes },
            FaceArea = geometry.Area,
            ExcavationVolume = volume,
            TotalHoles = holes.Count,
            TotalDrillingMetres = drilling,
            TotalExplosiveKg = charge,
            SpecificCharge = totals.SpecificCharge,
            SpecificDrilling = totals.SpecificDrilling,
            SpecificHole = totals.SpecificHole,
            ChargeConcentration = totals.ChargeConcentration,
            MaxChargePerDelayActual = totals.MaxDelayCharge,
            PpvEstimate = totals.Ppv,
            PpvLimit = input.PpvLimit,
            CutMethodUsed = cutUsed,
            MethodModel = methodModel,
            CutRecommendation = new CutRecommendationResult { RecommendedMethod = cutUsed, Score = 1, Reason = cutReason },
            GeologyBasis = GeologyNormalizer.Normalize(input),
            DrillingLengthLimit = DrillingLengthLimiter.Evaluate(input, geometry, cutUsed),
            LookoutAngleResult = LookoutAngleCalculator.Evaluate(input, advance),
            MethodTrace = trace,
            IsComputed = true,
            ComputedAt = DateTime.Now
        };
        design.Warnings.AddRange(WarningsEngine.Analyse(design));
        ChargingQualityModule.Apply(design);
        PredictedOutcomesModule.Apply(design);
        PatternQualityModule.Apply(design);
        return design;
    }

    /// <summary>
    /// Specific-charge target = digitized NTNU 2A-05 Fig. 4.1/4.2 necessary-charging envelope
    /// (kg/sm3, by cross-section area and blastability, cartridged or ANFO) x the Fig. 4.1/4.2
    /// kbl charging correction for drilled length. Replaces the earlier crude log-linear
    /// 10-120 m2 line; see <see cref="NtnuNecessaryChargingCatalog"/> for the digitized anchors
    /// and citations.
    /// </summary>
    internal static double SpecificChargeTarget(double area, SprBlastability spr, double drilledLengthM, bool anfo, double holeDiameterMm = 48.0)
    {
        double necessaryCharge = NtnuNecessaryChargingCatalog.NecessaryChargeKgPerSm3(area, spr, anfo, holeDiameterMm);
        double kbl = NtnuNecessaryChargingCatalog.KblCharging(drilledLengthM, holeDiameterMm, anfo);
        return necessaryCharge * kbl;
    }

    private static string Roman(int value) => value switch
    {
        1 => "I", 2 => "II", 3 => "III", 4 => "IV", 5 => "V", 6 => "VI", _ => "-"
    };

    private static double BuildParallelCut(DesignInput input, TunnelSectionProfile section, List<BlastHole> holes,
        ProfilePoint center, double d2Equivalent, double largeDiaMm, int reliefCount, double L, double stem, double qCut,
        double qCutGeometryBasis, double sAnfo, double c, double d, List<DesignTraceEntry> trace, bool sameSizeRelief = false)
    {
        double dg = largeDiaMm / 1000.0;

        // Jimeno / Holmberg four-section quadrangle expansion with Lee et al. rock correction.
        double b1Uncorrected = 1.5 * d2Equivalent;
        double b1Corrected = 1.5 * d2Equivalent * (0.35 / c);
        double b1Nominal = Math.Min(b1Corrected, 1.7 * d2Equivalent);

        // ENG-19 step 1: drilling deviation at the hole bottom.
        double ep = Math.Max(0, input.AngularDeviationMPerM) * L + Math.Max(0, input.CollaringErrorM);
        trace.Add(new("Cut: design drilling deviation E_p", Math.Round(ep, 3), "m",
            "E_p = AngularDeviationMPerM x L + CollaringErrorM", "Jimeno et al. 1995 ch.22; input values"));

        // ENG-19 step 2: practical first burden where drilling is not accurate.
        bool deviationRule = input.AngularDeviationMPerM > 0.01;
        double b1Practical = deviationRule ? Math.Min(b1Nominal, 1.7 * d2Equivalent - ep) : b1Nominal;

        // ENG-19 step 0 and addenda (a), (b): every first-quadrangle hole keeps the NTNU Table 3.1
        // distance to its NEAREST relief hole (table midpoint), and a rock bridge of at least E_p.
        // Neither the Lee rock factor nor the deviation rule may bring a charged hole closer.
        bool smallHole = input.HoleDiameter <= 52.0;
        double aMinDg = sameSizeRelief ? SmallReliefCutRules.CleanBlastRatio : smallHole ? 1.5 : 2.0;
        double aMaxDg = sameSizeRelief ? SmallReliefCutRules.PlasticDeformationRatio : smallHole ? 2.0 : 2.5;
        // Same-size relief holes: NTNU Table 3.1 is for large relief holes. To a single small hole
        // Langefors Fig. 8:5 clean-blasts up to a = 1.5 phi, which is used as the target here.
        double aTargetDg = sameSizeRelief ? SmallReliefCutRules.CleanBlastRatio : NtnuBurdenSpacingCatalog.EmptyHoleDistanceMultiplier(input.HoleDiameter);
        double aBridge = ep + dg / 2.0 + d / 2.0;
        // Same-size relief holes: Langefors designs the first holes at a <= 1.5-2.1 phi from the opening
        // and accounts for drilling deviation through the drill depth (Tables 8:2-8:4, Fig. 8:7), not by
        // moving the collars out by E_p - with small holes that would put every first hole in the
        // plastic-deformation band. The collars keep the cut-cluster drillability floor instead
        // (hole diameter + 2x collaring error, centre to centre); the ENG-26 guard still reports a rock
        // bridge thinner than E_p (W119).
        double aDrill = d + 2 * Math.Max(0, input.CollaringErrorM);
        if (sameSizeRelief) aBridge = Math.Max(ReliefClusterWebM + dg / 2.0 + d / 2.0, aDrill);
        double aRequired = Math.Max(aTargetDg * dg, aBridge);
        // Relief holes in a compact symmetric cluster.
        // ENG-19: NTNU Table 3.1 gives the distance from an empty hole to the FIRST CHARGED hole.
        // It was used here as the pitch between relief holes, which spread the cluster so far
        // that the first quadrangle landed on it (DEF-13). The relief holes now sit close together
        // on their own layout rule and Table 3.1 is applied to the charged holes below.
        // Same-size relief holes: the web between neighbouring holes is the cut-cluster drillability
        // floor (hole diameter + 2x collaring error) used for the quadrangles below, so neighbouring
        // small holes neither break into each other at the collar nor need a template.
        // ENG-22: on the NTNU path two large holes stand above and below the first charged hole (hole 0, 2A-05 sec. 6.12,
        // Fig. 6.1), each at the Table 3.1 distance a from it, so their pitch is 2a.
        bool holeZeroBetween = !sameSizeRelief && reliefCount == 2;
        double pitch = sameSizeRelief ? dg + Math.Max(ReliefClusterWebM, 2 * Math.Max(0, input.CollaringErrorM))
            : holeZeroBetween ? Math.Max(2.0 * aRequired, dg + ReliefClusterWebM)
            : dg + ReliefClusterWebM;
        trace.Add(new("Relief-hole cluster pitch", Math.Round(pitch, 3), "m",
            sameSizeRelief
                ? $"pitch = d + max({ReliefClusterWebM:0.00} m, 2 x collaring error) between neighbouring same-size relief holes (project layout rule = the cut-cluster drillability floor, not a published constant); the cluster acts as one opening of equivalent diameter D2 = d*sqrt(n)"
                : holeZeroBetween
                    ? $"pitch = max(2 x a_req, dg + {ReliefClusterWebM:0.00} m) = 2 x {aRequired:0.000} m: the two large holes stand above and below the first charged hole (hole 0), each at the Table 3.1 distance a (2A-05 sec. 6.12, Fig. 6.1); the cluster acts as one opening of equivalent diameter D2 = dg*sqrt(n)"
                : $"pitch = dg + {ReliefClusterWebM:0.00} m web between neighbouring relief holes (project layout rule, not a published constant); " +
                  "the cluster acts as one opening of equivalent diameter D2 = dg*sqrt(n)",
            sameSizeRelief ? "ENG-19 drillability floor; equivalent diameter: " + SmallReliefCutRules.EquivalentDiameterSource : "ENG-19 layout rule; equivalent diameter: Jimeno et al. 1995 ch.22"));
        List<(double X, double Y)> reliefs = sameSizeRelief ? SmallReliefCutRules.ReliefLayout(reliefCount, pitch) : reliefCount switch
        {
            1 => [(0, 0)],
            2 => holeZeroBetween ? [(0, -pitch / 2), (0, pitch / 2)] : [(-pitch / 2, 0), (pitch / 2, 0)],
            // ENG-19: equilateral triangle on the cluster centre, so the equivalent opening D2 is
            // centred where the first quadrangle is measured from (was an isosceles triangle whose
            // centroid sat pitch/6 below the cut centre).
            3 => [(-pitch / 2, -pitch / (2 * Math.Sqrt(3.0))), (pitch / 2, -pitch / (2 * Math.Sqrt(3.0))), (0, pitch / Math.Sqrt(3.0))],
            _ => [(-pitch / 2, -pitch / 2), (pitch / 2, -pitch / 2), (pitch / 2, pitch / 2), (-pitch / 2, pitch / 2)]
        };
        foreach ((double rx, double ry) in reliefs)
        {
            PatternLayoutUtil.AddHole(holes, input, HoleGroupType.Empty, center.X + rx, center.Y + ry, largeDiaMm, L, 0, 0, 0, 0,
                sameSizeRelief ? "Parallel cut relief hole, same bit as the charged holes (uncharged)" : "Four-section parallel cut relief hole (uncharged)");
        }


        double radiusFloor = FirstQuadrangleRadiusFloor(reliefs, aRequired);
        double b1 = Math.Max(b1Practical, radiusFloor);
        string b1Governs = b1Practical >= radiusFloor
            ? (deviationRule && b1Practical < b1Nominal ? "deviation rule 1.7*D2 - E_p" : "Holmberg/Lee burden")
            : sameSizeRelief
                ? (aBridge > aTargetDg * dg ? "cut-cluster drillability floor d + 2 x collaring error to the nearest relief hole" : "Langefors 1.5 phi to the nearest relief hole")
                : (aBridge > aTargetDg * dg ? "rock bridge >= E_p to the nearest relief hole" : "NTNU Table 3.1 distance to the nearest relief hole");
        double side = Math.Sqrt(2.0) * b1;
        double stopSide = Math.Sqrt(Math.Max(0.1, L));
        trace.Add(new("Cut: required charged-to-relief distance", Math.Round(aRequired, 3), "m",
            (sameSizeRelief
                ? $"a_req = max({aTargetDg:0.00} dg (Langefors Fig. 8:5 clean-blast limit; breakage up to {aMaxDg:0.0} dg), drillability floor d + 2 x collaring error = {aBridge:0.000} m) = {aRequired / dg:0.00} dg; drilling deviation E_p = {ep:0.000} m is carried by the Langefors Table 8:4 drill depth"
                : $"a_req = max({aTargetDg:0.00} dg (Table 3.1 range {aMinDg:0.0}-{aMaxDg:0.0} dg, midpoint), E_p + dg/2 + d/2 = {aBridge:0.000} m) = {aRequired / dg:0.00} dg") +
            (aRequired > aMaxDg * dg + 1e-9 ? "; ABOVE the Table 3.1 range - the drilling deviation is larger than this cut tolerates, improve drilling accuracy or shorten the round" : ""),
            sameSizeRelief ? SmallReliefCutRules.Source + " Fig. 8:5; Jimeno et al. 1995 ch.22; ENG-19 rock bridge" : "NTNU 2A-05 (1995) Table 3.1; Zare & Bruland 2006 Table 1; Jimeno et al. 1995 ch.22"));
        if (!sameSizeRelief)
        {
            // ENG-22: the NTNU path builds the incremental cut of 2A-05 sec. 3.2 / 6.12. The Holmberg / Lee burden
            // stays as a traced cross-check only.
            trace.Add(new("Cut quadrangle 1 burden B1 (Holmberg/Lee cross-check only)", Math.Round(b1, 3), "m",
                $"B1 = max(practical burden {b1Practical:0.000} m, radius {radiusFloor:0.000} m that keeps every corner a_req from its nearest relief hole); not applied, the NTNU incremental cut below sets the geometry",
                "Lee, Jong, Kim, Choi & Jeon 2002 Eq. (2); Jimeno et al. 1995 ch.22; ENG-22"));
            return BuildNtnuIncrementalCut(input, section, holes, center, reliefs, holeZeroBetween, dg, aRequired, pitch, L, stem, qCut, trace);
        }
        trace.Add(new("Cut quadrangle 1 burden B1", Math.Round(b1, 3), "m",
            $"B1 = max(practical burden {b1Practical:0.000} m, radius {radiusFloor:0.000} m that keeps every corner a_req from its nearest relief hole); " +
            $"practical burden = min(1.5*D2*(0.35/c), 1.7*D2{(deviationRule ? ", 1.7*D2 - E_p" : "")}); governed by: {b1Governs}. Measured from the cluster centre to the corner holes",
            "Lee, Jong, Kim, Choi & Jeon 2002 Eq. (2); Jimeno et al. 1995 ch.22; NTNU 2A-05 (1995) Table 3.1; ENG-19"));
        trace.Add(new("Cut quadrangle 1 worst-case burden at the hole bottom", Math.Round(b1 + ep, 3), "m",
            $"B1 + E_p, against the plastic-deformation limit 1.7*D2 = {1.7 * d2Equivalent:0.000} m (information: above the limit the first holes may not break clean to the opening if the drilling deviates fully)",
            "Jimeno et al. 1995 ch.22; Holmberg 1982"));
        double sAnfoSafe = Math.Max(0.05, sAnfo);
        double q1CrossCheck = 55.0 * d * Math.Pow(b1 / d2Equivalent, 1.5) * (b1 - d2Equivalent / 2.0) * (c / 0.4) / sAnfoSafe;
        trace.Add(new("Cut quadrangle 1 charge concentration (cross-check only)", Math.Round(Math.Max(0, q1CrossCheck), 2), "kg/m",
            "q1 = 55*d*(B/D2)^1.5*(B - D2/2)*(c/0.4)/s; not applied", "Jimeno et al. 1995 ch.22 (book pp. 220-221)"));
        trace.Add(new("Cut quadrangle 1 burden B1 (uncorrected cross-check only)", Math.Round(b1Uncorrected, 3), "m",
            "B1 = 1.5*D2; retained as the previous Jimeno/Holmberg four-section cross-check, not applied",
            "Jimeno et al. 1995 ch.22"));
        trace.Add(new("Cut quadrangle 1 side A1", Math.Round(side, 3), "m",
            "A1 = sqrt(2)*B1", "Jimeno et al. 1995 ch.22"));

        double previousSide = 0;
        double maxCutRadius = section.Width <= 7.0 ? 0.90 : 1.10;
        double maxCutSide = maxCutRadius * Math.Sqrt(2.0);
        // A quadrangle turned onto the axes puts a hole straight below the cut centre. It must keep
        // the minimum production collar clearance to the lifter row (matrix check A3), so the room
        // between the cut centre and the lifter row limits the radius of every later quadrangle.
        double lifterRowY = PatternLayoutUtil.LifterY(section, center.X, 0.12);
        double roomRadius = center.Y - lifterRowY - PatternLayoutUtil.MinimumCollarClearance(input);
        double roomSide = roomRadius > 0 ? roomRadius * Math.Sqrt(2.0) : double.MaxValue;
        trace.Add(new("Cut: radius limit from the lifter row", Math.Round(Math.Max(0, roomRadius), 3), "m",
            "cut centre height above the lifter row less the minimum production collar clearance; a quadrangle beyond it is capped to this radius",
            "geometry; minimum production collar clearance (PatternLayoutUtil); ENG-19 follow-up"));
        string[] stages = ["first", "second", "third", "fourth"];
        double lastBuiltSide = 0;
        int builtCount = 0;
        bool usedTraced = false;
        bool lastBuiltRotated = false;
        trace.Add(new("Cut quadrangle orientation", 45, "deg",
            "Each quadrangle is turned 45 deg from the one inside it: its four holes stand opposite the sides of the previous square at the burden Bn, " +
            "which is the layout the side formula An = sqrt(2)*(Bn + A(n-1)/2) describes. Quadrangles 1 and 3 have their holes on the diagonals, 2 and 4 on the axes",
            "Jimeno et al. 1995 ch.22 (four-section cut figure); Holmberg 1982; ENG-19"));
        for (int j = 0; j < 4; j++)
        {
            bool cappedOuterSquare = false;
            if (j > 0)
            {
                // ENG-19 step 3: the opening the next holes break to is the previous square less the
                // drilling deviation, and the burden actually drilled is the computed one less E_p.
                double ah = Math.Max(0.05, side - Math.Sqrt(2.0) * ep);
                double bnComputed = 0.088 * Math.Sqrt(Math.Max(0.0, ah * qCutGeometryBasis * sAnfo / (d * c)));
                double bn = Math.Min(bnComputed, 2.0 * ah);
                double bnPractical = Math.Max(0.0, bn - ep);
                double bnLeeCrossCheck = 1.02 * Math.Sqrt(Math.Max(0.0, ah * d2Equivalent));
                previousSide = side;
                side = Math.Sqrt(2.0) * (bnPractical + previousSide / 2.0);
                trace.Add(new($"Cut quadrangle {j + 1} opening width A_h", Math.Round(ah, 3), "m",
                    "A_h = sqrt(2)*(B(n-1) - E_p) = previous square side - sqrt(2)*E_p", "Jimeno et al. 1995 ch.22"));
                trace.Add(new($"Cut quadrangle {j + 1} burden B{j + 1}", Math.Round(bnPractical, 3), "m",
                    $"practical burden = Bn - E_p, Bn = 0.088*sqrt(A_h*q_l*s/(d*c)) = {bnComputed:0.000} m" +
                    (bnComputed > 2.0 * ah ? $", capped at 2*A_h = {2.0 * ah:0.000} m (plastic deformation limit)" : "") +
                    (bn <= 0.5 * ah ? "; Bn <= 0.5*A_h, so the opening angle exceeds 90 deg" : ""),
                    "Jimeno et al. 1995 ch.22 (book pp. 220-221)"));
                trace.Add(new($"Cut quadrangle {j + 1} burden B{j + 1} (Lee Eq. 4 cross-check only)", Math.Round(bnLeeCrossCheck, 3), "m",
                    "Bn = 1.02*sqrt(A(n-1)*phi); retained as a Lee 2002 quadrangle progression cross-check, not applied",
                    "Lee, Jong, Kim, Choi & Jeon 2002, Eq. (4)"));
                trace.Add(new($"Cut quadrangle {j + 1} side A{j + 1}", Math.Round(side, 3), "m",
                    "An = sqrt(2)*(Bn + A(n-1)/2)", "Jimeno et al. 1995 ch.22"));
                if (j >= 3)
                {
                    trace.Add(new($"Cut quadrangle {j + 1} side A{j + 1} (Lee Eq. 5 cross-check only)", Math.Round(2.0 * previousSide, 3), "m",
                        "An = 2*A(n-1) for fourth and later sections; retained as a Lee 2002 cross-check, not applied unless a future audit approves switching layout progression",
                        "Lee, Jong, Kim, Choi & Jeon 2002, Eq. (5)"));
                }
            }

            if (j >= 1 && side > roomSide && !(j >= 3 && maxCutSide <= roomSide && side > maxCutSide))
            {
                side = roomSide;
                cappedOuterSquare = true;
                trace.Add(new($"Cut quadrangle {j + 1} capped by the lifter row", Math.Round(roomRadius, 3), "m",
                    "radius limited so that its lowest hole keeps the minimum production collar clearance to the lifter row", "geometry; ENG-19 follow-up"));
            }
            else if (j >= 3 && side > maxCutSide)
            {
                side = maxCutSide;
                cappedOuterSquare = true;
                trace.Add(new("Cut quadrangle compact cap", Math.Round(maxCutRadius, 2), "m",
                    "Cap the outer quadrangle radius to the corrected compact-cut limit for this face size", "Lee/Kim 2005 corrected Langefors tunnel-blast method; ENGINE_ACCEPTANCE_CHECKLIST.md"));
            }

            if (j > 0)
            {
                // Drillability floor (hole diameter + 2x collaring error), not the wider
                // production-zone PatternLayoutUtil.MinimumCollarClearance (0.30 m / 8d): a burn
                // cut is deliberately the densest zone on the face, and the legitimate Jimeno/
                // Holmberg corner steps (~0.27-0.34 m here) are well below that production floor
                // but still perfectly drillable. Only a step that collapses onto the previous
                // quadrangle's own collars is degenerate.
                double cutClusterFloor = input.HoleDiameter / 1000.0 + 2 * input.CollaringErrorM;
                double growth = side - lastBuiltSide;
                // Collar-to-collar distance from a hole of this quadrangle to the nearest hole of the
                // quadrangle already drilled (same radius formula for both; they differ by 45 deg when
                // one is turned and the other is not).
                double radius = side / Math.Sqrt(2.0);
                double builtRadius = lastBuiltSide / Math.Sqrt(2.0);
                bool turned = (j % 2 == 1) != lastBuiltRotated;
                double cornerStep = turned
                    ? Math.Sqrt(Math.Max(0.0, radius * radius + builtRadius * builtRadius - Math.Sqrt(2.0) * radius * builtRadius))
                    : radius - builtRadius;
                // ENG-19 addendum (c): the 0.30 m side-growth rule belongs to the compact cap (a capped
                // outer square that collapses onto the one inside it). An uncapped quadrangle is
                // omitted only when its corners would collide with the square already drilled, and
                // then the expansion carries on from it instead of ending the cut.
                if (cappedOuterSquare && (growth < 0.30 || cornerStep < cutClusterFloor))
                {
                    trace.Add(new($"Cut quadrangle {j + 1} omitted", Math.Round(growth, 3), "m",
                        "quadrangle degenerate under compact cap - side growth below the practical minimum, or corner step below the cut-cluster drillability floor; omitted",
                        "Lee/Kim 2005 corrected Langefors compact-cut limit; drillability floor = hole diameter + 2x collaring error"));
                    trace.Add(new("Cut quadrangles used", builtCount, "-",
                        "Expansion stops when the compact cap collapses the next quadrangle onto the previous one", "Lee/Kim 2005 corrected Langefors tunnel-blast method"));
                    usedTraced = true;
                    break;
                }

                if (cornerStep < cutClusterFloor)
                {
                    trace.Add(new($"Cut quadrangle {j + 1} omitted", Math.Round(growth, 3), "m",
                        "collar distance to the quadrangle already drilled is below the cut-cluster drillability floor; not drilled, the next quadrangle is computed from it",
                        "drillability floor = hole diameter + 2x collaring error; ENG-19"));
                    continue;
                }
            }

            bool rotated = j % 2 == 1;
            double cornerRadius = side / Math.Sqrt(2.0);
            IEnumerable<(double X, double Y)> corners = rotated
                ?
                [
                    (0.0, -cornerRadius),
                    (cornerRadius, 0.0),
                    (0.0, cornerRadius),
                    (-cornerRadius, 0.0)
                ]
                :
                [
                    (-side / 2.0, -side / 2.0),
                    (side / 2.0, -side / 2.0),
                    (side / 2.0, side / 2.0),
                    (-side / 2.0, side / 2.0)
                ];

            foreach ((double cx, double cy) in corners)
            {
                double x = center.X + cx;
                double y = center.Y + cy;
                if (!TunnelSectionCatalog.Contains(section, x, y)) continue;
                PatternLayoutUtil.AddHole(holes, input, HoleGroupType.Cut, x, y, input.HoleDiameter, L, qCut, 1.0, 0, stem,
                    $"Four-section parallel cut {stages[Math.Min(builtCount, stages.Length - 1)]} quadrangle; side {side:F2} m; q_l {qCut:F2} kg/m");
            }

            lastBuiltSide = side;
            lastBuiltRotated = rotated;
            builtCount++;
            if (side >= stopSide)
            {
                usedTraced = true;
                trace.Add(new("Cut quadrangles used", builtCount, "-",
                    "Expansion stops when quadrangle side reaches sqrt(L)", "Jimeno et al. 1995 ch.22"));
                break;
            }

            if (cappedOuterSquare)
            {
                usedTraced = true;
                trace.Add(new("Cut quadrangles used", builtCount, "-",
                    "Expansion stops after the compact capped outer quadrangle", "Lee/Kim 2005 corrected Langefors tunnel-blast method"));
                break;
            }
        }

        if (!usedTraced)
        {
            trace.Add(new("Cut quadrangles used", builtCount, "-",
                "All four sections of the four-section cut are drilled", "Jimeno et al. 1995 ch.22"));
        }

        trace.Add(new(CutValidityModule.OuterSideTraceItem, Math.Round(lastBuiltSide, 3), "m",
            "side of the last cut quadrangle actually built (read by the ENG-26 cut validity guard)", "geometry; ENG-26"));
        if (sameSizeRelief)
        {
            trace.Add(new("Same-size relief cut: firing order", 1, "-",
                "Each cut hole on its own delay, holes nearest the relief holes first and opposite holes in succession so the broken rock is thrown out through the opening; MS or ordinary intervals both work; keep the first detonators near the collar and the others at the bottom",
                SmallReliefCutRules.Source + " sec. 8.1g, 8.2"));
        }
        return b1;
    }

    /// <summary>
    /// ENG-22: NTNU 2A-05 sec. 3.2 "Other Cut Holes" and the sec. 6.12 worked cut (Fig. 6.1). Cut holes are placed stage by
    /// stage against the basic width Wb of the opening established so far: V = Fig. 3.8 (Wb, blastability), rounded to the
    /// book's 0.05 m reading step. The first two stages are checked for expansion space (available / blasted area >= 1.8,
    /// 80 % swell) and V is reduced in 0.05 m steps until the check passes, never below the cut-cluster drillability floor.
    /// Returns the first burden (V1, or the first pair distance).
    /// </summary>
    private static double BuildNtnuIncrementalCut(DesignInput input, TunnelSectionProfile section, List<BlastHole> holes,
        ProfilePoint center, IReadOnlyList<(double X, double Y)> reliefs, bool holeZero, double dg, double aRequired, double pitch,
        double L, double stem, double qCut, List<DesignTraceEntry> trace)
    {
        SprBlastability spr = input.SprClass;
        double d = input.HoleDiameter / 1000.0;
        double floorV = d + 2.0 * Math.Max(0, input.CollaringErrorM);
        const double step = NtnuBurdenWidthCatalog.ReadingStepM;
        const double minRatio = CutExpansionCheck.MinimumRatio;
        const string figSrc = "NTNU 2A-05 (1995) Fig. 3.8, sec. 3.2 'Other Cut Holes' and sec. 6.12; ENG-22";
        string mediumNote = spr == SprBlastability.Medium ? "; " + NtnuBurdenWidthCatalog.MediumBlastabilityNote : "";
        double maxCutRadius = section.Width <= 7.0 ? 0.90 : 1.10;
        double lifterRowY = PatternLayoutUtil.LifterY(section, center.X, 0.12);
        double roomRadius = center.Y - lifterRowY - PatternLayoutUtil.MinimumCollarClearance(input);
        double downLimit = roomRadius > 0 ? Math.Min(maxCutRadius, roomRadius) : maxCutRadius;
        double areaLarge = Math.PI * dg * dg / 4.0;
        double areaSmall = Math.PI * d * d / 4.0;

        trace.Add(new("Cut: NTNU incremental cut", 1, "-",
            "Cut holes are placed one stage at a time: the first charged hole(s) at the Table 3.1 distance a from the relief holes, every later stage at the burden V = Fig. 3.8 (basic width Wb of the opening established so far, " +
            $"{spr}, rounded to the book's {step:0.00} m reading step); the first two stages are checked for expansion space (available / blasted area >= {minRatio:0.0}) and V is reduced in {step:0.00} m steps until they pass, " +
            $"never below the drillability floor d + 2 x collaring error = {floorV:0.000} m" + mediumNote,
            figSrc + "; " + NtnuBurdenWidthCatalog.Fig38Citation));
        trace.Add(new("Cut: Fig. 3.8 reading (engineering approximation)", step, "m",
            "the book reads Fig. 3.8 to about 0.05 m (0.40, 0.30 and 0.45 m in sec. 6.12); the engine rounds the digitized curve to the same step. " + NtnuBurdenWidthCatalog.DigitizationMethod + ". " + NtnuBurdenWidthCatalog.AccuracyNote,
            NtnuBurdenWidthCatalog.Fig38Citation + "; ENG-22 engineering approximation"));

        int holeNo = holeZero ? 0 : 1;
        int rank = 0;
        int built = 0;
        bool Fits(double x, double y)
        {
            if (Math.Sqrt(x * x + y * y) > maxCutRadius + 1e-9) return false;
            if (-y > downLimit + 1e-9) return false;
            return TunnelSectionCatalog.Contains(section, center.X + x, center.Y + y);
        }
        void Place(double x, double y, double v)
        {
            PatternLayoutUtil.AddHole(holes, input, HoleGroupType.Cut, center.X + x, center.Y + y, input.HoleDiameter, L, qCut, 1.0, 0, stem,
                $"NTNU incremental cut stage {rank} (hole {holeNo}); burden V {v:F2} m; q_l {qCut:F2} kg/m");
            holeNo++;
            built++;
        }
        (double V, double Ratio, double Blasted, double Avail, bool FloorHit, string Trials) Control(double wb, double vStart, double aPrev, int k, bool reduce)
        {
            double v = vStart;
            string trials = "";
            while (true)
            {
                double tri = wb / 2.0 * v;
                double blasted = tri - aPrev / k;
                double avail = tri + aPrev / k;
                double ratio = blasted <= 1e-9 ? double.PositiveInfinity : avail / blasted;
                trials += $"V {v:0.000} m: blasted {blasted * 1e6:0} / available {avail * 1e6:0} (x1000 mm2) = {(double.IsInfinity(ratio) ? "no area to blast" : ratio.ToString("0.00"))}; ";
                if (ratio >= minRatio - 1e-9 || !reduce) return (v, ratio, blasted, avail, false, trials);
                if (v <= floorV + 1e-9) return (v, ratio, blasted, avail, true, trials);
                v = Math.Max(floorV, v - step);
            }
        }
        void TraceStage(string name, double wb, double vFig, double vFinal, string basis)
        {
            trace.Add(new($"Cut stage {rank} basic width Wb", Math.Round(wb, 3), "m", basis, figSrc));
            trace.Add(new($"Cut stage {rank} burden V ({name})", Math.Round(vFinal, 3), "m",
                $"Fig. 3.8 at Wb {wb:0.000} m = {NtnuBurdenWidthCatalog.BurdenM(wb, spr):0.000} m, read {vFig:0.00} m" +
                (Math.Abs(vFinal - vFig) > 1e-9 ? $", reduced to {vFinal:0.000} m by the expansion control" : "") + mediumNote, figSrc));
        }
        void TraceControl(double wb, double aPrev, int k, (double V, double Ratio, double Blasted, double Avail, bool FloorHit, string Trials) r, bool reduce)
        {
            trace.Add(new($"Cut stage {rank} expansion control", double.IsInfinity(r.Ratio) ? 99 : Math.Round(r.Ratio, 2), "-",
                $"to be blasted per hole = Wb/2 x V - A_prev/{k}; available = Wb/2 x V + A_prev/{k}; Wb {wb:0.000} m, A_prev {aPrev * 1e6:0} x1000 mm2; need available >= {minRatio:0.0} x blasted (80 % swell); " +
                r.Trials + (r.Ratio < minRatio - 1e-9 ? (r.FloorHit ? "the drillability floor is reached and the ratio is still below the limit: V kept at the floor (cut expansion warning from the ENG-18 check applies)" : "below the limit (information only)") : "passes") +
                (reduce ? "" : "; not iterated (the book judges this stage visually)"),
                CutExpansionCheck.Source));
        }

        // ---- Stage 0 (two large holes only): hole 0 between the large holes --------------------------------------
        double r1;          // half-distance of the first pair of holes from the cluster centre
        double aAfterStage1;
        double vFirst;
        if (holeZero)
        {
            rank++;
            double a = pitch / 2.0;
            double trap = (dg + d) / 2.0 * a;
            double blasted0 = 2.0 * trap - areaLarge - areaSmall;
            double avail0 = 2.0 * trap + areaLarge;
            double ratio0 = blasted0 <= 1e-9 ? double.PositiveInfinity : avail0 / blasted0;
            Place(0, 0, a);
            trace.Add(new("Cut stage 1 hole 0 distance a to the large holes", Math.Round(a, 3), "m",
                $"a1 = a2 = Table 3.1 distance = {a / dg:0.00} dg (a_req above); hole 0 sits between the two large holes. Expansion control: to be blasted = 2 x (dg + d)/2 x a - pi dg2/4 - pi d2/4 = {blasted0 * 1e6:0} x1000 mm2, " +
                $"available = 2 x (dg + d)/2 x a + pi dg2/4 = {avail0 * 1e6:0} x1000 mm2, ratio {(double.IsInfinity(ratio0) ? "n/a" : ratio0.ToString("0.00"))} (need {minRatio:0.0}; the distance is fixed by Table 3.1)",
                "NTNU 2A-05 (1995) Table 3.1 and sec. 6.12 (control of expansion)"));

            // ---- Stage 2: holes 1 and 2 at +/- V1 --------------------------------------------------------------
            rank++;
            double wb1 = pitch + dg;
            double vFig = NtnuBurdenWidthCatalog.BurdenReadM(wb1, spr);
            var ctl = Control(wb1, vFig, avail0, 2, true);
            TraceStage("holes 1 and 2", wb1, vFig, ctl.V, "Wb = a1 + a2 + dg (width of the existing opening perpendicular to the blasting direction, sec. 6.12)");
            TraceControl(wb1, avail0, 2, ctl, true);
            if (!NtnuBurdenWidthCatalog.IsInPlottedRange(wb1))
                trace.Add(new($"Cut stage {rank} Wb outside Fig. 3.8", Math.Round(wb1, 3), "m", $"Wb is outside the plotted range {NtnuBurdenWidthCatalog.PlottedMinWidthM:0.00}-{NtnuBurdenWidthCatalog.PlottedMaxWidthM:0.00} m; the curve end value is used", figSrc));
            r1 = ctl.V;
            vFirst = ctl.V;
            if (!Fits(r1, 0) || !Fits(-r1, 0)) return StopEarly(trace, built, r1, "holes 1 and 2 outside the cut-zone limit");
            Place(r1, 0, ctl.V);
            Place(-r1, 0, ctl.V);
            aAfterStage1 = wb1 * ctl.V;
        }
        else
        {
            // ---- Stage 1: first pair at the Table 3.1 distance, on opposite sides of the cluster -------------------
            rank++;
            double reach = 0;
            foreach ((double rx, double ry) in reliefs)
            {
                double disc = aRequired * aRequired - ry * ry;
                if (disc > 0) reach = Math.Max(reach, Math.Abs(rx) + Math.Sqrt(disc));
            }
            r1 = Math.Max(reach, floorV);
            vFirst = r1;
            double extent = reliefs.Count == 1 ? dg : reliefs.Max(q => q.Y) - reliefs.Min(q => q.Y) + dg;
            trace.Add(new("Cut stage 1 pair distance from the cluster centre", Math.Round(r1, 3), "m",
                $"{reliefs.Count} large hole(s) (Fig. 3.7): first two charged holes on opposite sides at +/- {r1:0.000} m, so that each keeps a_req = {aRequired:0.000} m (Table 3.1) from its nearest relief hole. Cluster extent perpendicular to the blasting direction {extent:0.000} m, " +
                $"Fig. 3.8 reading at that width {NtnuBurdenWidthCatalog.BurdenReadM(extent, spr):0.00} m (cross-check only). Generalisation for {reliefs.Count} large holes is an engineering approximation: 2A-05 sec. 6.12 works out two large holes only",
                "NTNU 2A-05 (1995) Table 3.1, Fig. 3.7, Fig. 3.8; ENG-22 engineering approximation"));
            double trap = (dg + d) / 2.0 * r1;
            double blasted0 = trap - areaLarge / 2.0 - areaSmall / 2.0;
            double avail0 = trap + areaLarge / 2.0;
            trace.Add(new("Cut stage 1 expansion control (information)", blasted0 <= 1e-9 ? 99 : Math.Round(avail0 / blasted0, 2), "-",
                $"per hole: to be blasted = (dg + d)/2 x a - pi dg2/4 / 2 - pi d2/4 / 2 = {blasted0 * 1e6:0} x1000 mm2, available = (dg + d)/2 x a + pi dg2/4 / 2 = {avail0 * 1e6:0} x1000 mm2 (need {minRatio:0.0}); the distance is fixed by Table 3.1 and is not reduced",
                CutExpansionCheck.Source + "; ENG-22 engineering approximation (sec. 6.12 control applied per hole)"));
            if (!Fits(r1, 0) || !Fits(-r1, 0)) return StopEarly(trace, built, r1, "the first pair is outside the cut-zone limit");
            Place(r1, 0, r1);
            Place(-r1, 0, r1);
            aAfterStage1 = 2.0 * r1 * r1;
        }

        // ---- Corner stage: four holes at the burden V from the diamond (hole 1, large hole, hole 2, large hole) ---
        rank++;
        double wbC = Math.Sqrt(2.0) * r1;
        double vFigC = NtnuBurdenWidthCatalog.BurdenReadM(wbC, spr);
        var ctlC = Control(wbC, vFigC, aAfterStage1, 4, !holeZero);
        TraceStage("corner holes", wbC, vFigC, ctlC.V, "Wb = sqrt(2) x r1, the side of the diamond through the first pair of holes and the relief opening (sec. 6.12, holes 3-6)");
        TraceControl(wbC, aAfterStage1, 4, ctlC, !holeZero);
        double s = (r1 + Math.Sqrt(2.0) * ctlC.V) / 2.0;
        (double X, double Y)[] corners = [(s, -s), (-s, s), (s, s), (-s, -s)];
        string stop;
        if (!corners.All(q => Fits(q.X, q.Y)))
        {
            stop = $"the corner holes (+/- {s:0.000} m) would leave the cut-zone limit (radius {maxCutRadius:0.00} m, room above the lifter row {Math.Max(0, roomRadius):0.000} m)";
            return Finish(trace, built, vFirst, stop, 2.0 * r1, 2.0 * r1);
        }
        foreach ((double x, double y) in corners) Place(x, y, ctlC.V);

        // ---- Later stages: pairs on alternating axes, Wb = the opening's extent across the blasting direction ------
        double hw = s, hh = s;
        bool vertical = true;
        stop = "";
        for (int guard = 0; guard < 6; guard++)
        {
            rank++;
            double wb = vertical ? 2.0 * hw : 2.0 * hh;
            if (wb > NtnuBurdenWidthCatalog.PlottedMaxWidthM + 1e-9)
            {
                rank--;
                stop = $"next stage basic width {wb:0.00} m exceeds the Fig. 3.8 plotted range ({NtnuBurdenWidthCatalog.PlottedMaxWidthM:0.00} m); the opening is {2 * hw:0.00} x {2 * hh:0.00} m";
                break;
            }
            double vFig = NtnuBurdenWidthCatalog.BurdenReadM(wb, spr);
            double reachNew = (vertical ? hh : hw) + vFig;
            (double X, double Y) p1 = vertical ? (0, reachNew) : (reachNew, 0);
            (double X, double Y) p2 = vertical ? (0, -reachNew) : (-reachNew, 0);
            if (!Fits(p1.X, p1.Y) || !Fits(p2.X, p2.Y))
            {
                rank--;
                stop = $"next holes at {reachNew:0.000} m from the cut centre would leave the cut-zone limit (radius {maxCutRadius:0.00} m, room above the lifter row {Math.Max(0, roomRadius):0.000} m)";
                break;
            }
            TraceStage(vertical ? "holes above and below" : "holes left and right", wb, vFig, vFig, "Wb = width of the opening across the direction of blasting (sec. 6.12, holes 7 and 8)");
            Place(p1.X, p1.Y, vFig);
            Place(p2.X, p2.Y, vFig);
            if (vertical) hh = reachNew; else hw = reachNew;
            vertical = !vertical;
        }
        return Finish(trace, built, vFirst, stop == "" ? "stage limit reached" : stop, 2.0 * hw, 2.0 * hh);
    }

    private static double StopEarly(List<DesignTraceEntry> trace, int built, double first, string reason) =>
        Finish(trace, built, first, reason, 0, 0);

    private static double Finish(List<DesignTraceEntry> trace, int built, double first, string reason, double width, double height)
    {
        trace.Add(new("Cut: NTNU incremental cut charged holes", built, "-",
            $"stop rule (engineering approximation, not a published rule): no further stage when the next basic width exceeds the Fig. 3.8 plotted range ({NtnuBurdenWidthCatalog.PlottedMaxWidthM:0.00} m) or the next holes would leave the cut-zone limits (compact radius, room above the lifter row). Stopped: {reason}. " +
            "The sec. 6.12 cut stops at an opening of about 0.72 x 1.62 m with 9 holes (Table 6.1)",
            "NTNU 2A-05 (1995) sec. 3.2, sec. 6.12, Table 6.1; ENG-22 engineering approximation"));
        trace.Add(new("Cut: opening width x height built", Math.Round(height, 3), "m",
            $"opening {width:0.000} x {height:0.000} m after the last stage",
            "geometry; ENG-22"));
        trace.Add(new(CutValidityModule.OuterSideTraceItem, Math.Round(width, 3), "m",
            "width of the opening after the last NTNU cut stage (read by the ENG-26 cut validity guard)", "geometry; ENG-26; ENG-22"));
        return first;
    }

    /// <summary>
    /// ENG-19: smallest corner radius (cluster centre to a first-quadrangle corner hole) at which
    /// every corner is at least <paramref name="required"/> from every relief hole centre. The
    /// corners lie on the four diagonals; for each relief hole the far root of
    /// |R*u - r| = required along each diagonal u is taken, so the corners clear the cluster outward.
    /// </summary>
    public static double FirstQuadrangleRadiusFloor(IReadOnlyList<(double X, double Y)> reliefs, double required)
    {
        double inv = 1.0 / Math.Sqrt(2.0);
        (double X, double Y)[] diagonals = [(inv, inv), (-inv, inv), (-inv, -inv), (inv, -inv)];
        double floor = 0;
        foreach ((double rx, double ry) in reliefs)
        {
            foreach ((double ux, double uy) in diagonals)
            {
                double along = rx * ux + ry * uy;
                double perpSq = rx * rx + ry * ry - along * along;
                double disc = required * required - perpSq;
                if (disc <= 0) continue;
                floor = Math.Max(floor, along + Math.Sqrt(disc));
            }
        }
        return floor;
    }

    /// <summary>ENG-16: charge concentration behind the 45-48 mm table values - NTNU 2A-05 Table 6.1
    /// loads the easers with 3.85 kg over 3.0 m of charged length.</summary>
    internal const double NtnuTableBasisChargeKgPerM = 3.85 / 3.0;

    /// <summary>ENG-16: Langefors weight strength, relative to ANFO, of the explosive in that example
    /// (Kemix A, an aluminised cartridged emulsion). Derived, not printed in NTNU 2A-05:
    /// s = 5/6 Q/5.5 + 1/6 V/850 with the manufacturer's Q = 3.7 MJ/kg, V = 1040 dm3/kg gives 0.765;
    /// ANFO (Q = 4.0 MJ/kg, V = 1052 dm3/kg) gives 0.812; ratio 0.94. Product data: FORCIT product
    /// catalogue 2026 (Kemix A; ANFO). ENGINEERING APPROXIMATION in that present-day product data
    /// is applied to the 1995 example; the manufacturer's own effective-energy rating would put the
    /// ratio at 1.03 (119 % against 115 % for standard ANFO).</summary>
    internal const double NtnuTableBasisWeightStrength = 0.94;

    /// <summary>ENG-19: rock web left between neighbouring relief holes (project layout rule).</summary>
    internal const double ReliefClusterWebM = 0.02;

    /// <summary>ENG-44: the lifter spacing may exceed the table S by this fraction rather than add a hole (2A-05 sec. 6.13 / 3.47 item 8).</summary>
    internal const double LifterSpacingOvershoot = 0.05;

    private static void BuildLifters(DesignInput input, TunnelSectionProfile section, List<BlastHole> holes,
        double bLift, double sLift, double L, double qFull, List<DesignTraceEntry> trace)
    {
        (double left, double right) = PatternLayoutUtil.LifterSpan(section, 0.12);
        double gamma = Math.Max(2, input.LookoutAngle) * Math.PI / 180.0;
        double stem = 0.2 * bLift;
        double q = qFull * Math.Max(0, input.LifterChargeMultiplier);
        // S9 item (d): the first and last station are the corner lifters - the only holes the
        // pattern puts at the invert corners. Tagged here so the drawing, the round sheet and a
        // reader of the hole table can all tell which two they are; BuildContour and
        // DetonatorPlanEngine identify them geometrically (outermost X) rather than by this text.
        // ENG-44: 2A-05 sec. 6.13 rounds the invert to a whole number of holes ("adjust the recommended burden and
        // spacing to get an integer number of holes"; 8 invert holes at E = 0.8 m over the 6.1 m invert, i.e. 0.83 m).
        // A spacing up to 5 % over the table value is accepted before another hole is added (5 % = the hole-number
        // tolerance of sec. 3.47 item 8).
        List<double> xs = PatternLayoutUtil.EvenPositions(left + 0.15, right - 0.15, sLift, LifterSpacingOvershoot);
        for (int i = 0; i < xs.Count; i++)
        {
            bool isCorner = i == 0 || i == xs.Count - 1;
            PatternLayoutUtil.AddHole(holes, input, HoleGroupType.Lifter, xs[i], PatternLayoutUtil.LifterY(section, xs[i], 0.12), input.HoleDiameter,
                L / Math.Cos(gamma), q, BottomShare(L, stem, 1.0 / 3.0), -input.LookoutAngle, stem,
                $"NTNU lifter; B = {bLift:F2} m, S = {sLift:F2} m (Table 2); DoED Table 3-26 bottom qf over L/3, column qf, stem 0.2B" +
                (isCorner ? "; corner lifter (invert corner terminus, fires last)" : ""));
        }

        trace.Add(new("Lifter row span (wall to wall)", Math.Round(right - left, 2), "m",
            $"Single lifter row at invert + 0.12 m running the full invert width: {xs.Count} collars evenly spaced at {(xs.Count > 1 ? (xs[^1] - xs[0]) / (xs.Count - 1) : 0):F2} m " +
            $"(<= S x 1.05 = {sLift * (1 + LifterSpacingOvershoot):F2} m: rounded to a whole number of holes, 2A-05 sec. 6.13), " +
            "outermost collar 0.15 m inside each wall foot. The two end collars are the corner lifters - they are the only holes at the invert " +
            "corners (the wall contour terminus is suppressed there, see 'Wall-contour terminus omitted at invert corner') and they fire last.",
            PatternLayoutUtil.LifterFullSpanCitation));
    }

    private static void BuildContour(DesignInput input, TunnelSectionProfile section, List<BlastHole> holes,
        double sContour, double bContour, double bStope, double sLift, double L, double qFull, List<DesignTraceEntry> trace)
    {
        (double _, double minY, double _, double maxY) = PatternLayoutUtil.Bounds(section);
        double stem = 0.5 * bContour;
        double q = qFull * Math.Max(0, input.ContourChargeMultiplier);
        double contourClearance = 0.45 * bStope;
        // S9 item (d): the wall contour ring terminates just above the invert corner, where the
        // corner lifter already sits. The pre-existing guards did not catch that pair - they are
        // Contour<->Contour (0.45B) and an all-holes 0.6*S_contour test, both well below one
        // lifter spacing - so every small face shipped two charged collars at one invert corner
        // (0.364 m at 3.2x3.0, against A3's own 0.360 m floor). The corner is a single station in
        // the lifter row: drop the colliding contour terminus and let the corner lifter cover it.
        // Snapshot the corner lifters before the loop so the rule stays exactly mirror-symmetric
        // regardless of the order stations are placed in.
        List<BlastHole> cornerLifters = PatternLayoutUtil.CornerLifters(holes);
        double cornerClearance = PatternLayoutUtil.CornerLifterClearance(input, sContour);
        int cornerOmissions = 0;
        ContourBeddingRule? beddingRule = ContourBeddingRule.Resolve(input);
        BoundaryArcSampler.Result stations = PatternLayoutUtil.ContourStations(section, sContour, beddingRule);
        int slidCount = 0;
        foreach (ProfilePoint station in stations.Points)
        {
            ProfilePoint boundary = station;
            string zone = PatternLayoutUtil.BoundaryZone(boundary, minY, maxY);
            if (zone == "invert") continue;
            (double x, double y) = PatternLayoutUtil.OffsetInside(section, boundary, 0.10);
            if (!TunnelSectionCatalog.Contains(section, x, y)) continue;
            if (ContourTooClose(holes, x, y, contourClearance)) continue;
            if (PatternLayoutUtil.TooClose(holes, x, y, sContour * 0.6))
            {
                if (!PatternLayoutUtil.TooCloseToNonContour(holes, x, y, sContour * 0.6)) continue;
                if (!PatternLayoutUtil.TrySlideStation(section, boundary, sContour, minY, maxY,
                        (b, cx, cy) => !ContourTooClose(holes, cx, cy, contourClearance) &&
                                       !PatternLayoutUtil.TooClose(holes, cx, cy, sContour * 0.6) &&
                                       !(PatternLayoutUtil.BoundaryZone(b, minY, maxY) == "wall" && PatternLayoutUtil.TooClose(cornerLifters, cx, cy, cornerClearance)),
                        out boundary, out x, out y)) continue;
                slidCount++;
                zone = PatternLayoutUtil.BoundaryZone(boundary, minY, maxY);
            }
            if (zone == "wall" && PatternLayoutUtil.TooClose(cornerLifters, x, y, cornerClearance))
            {
                cornerOmissions++;
                continue;
            }
            PatternLayoutUtil.AddHole(holes, input, HoleGroupType.Contour, x, y, input.HoleDiameter, L,
                q, BottomShare(L, stem, 1.0 / 6.0), input.LookoutAngle, stem,
                $"NTNU smooth-blasting {zone} contour; S = {sContour:F2} m; DoED Table 3-26 roof charge");
        }

        int wallFoot = PatternLayoutUtil.FillWallFoot(holes, section, sContour, cornerClearance, (x, y) =>
            PatternLayoutUtil.AddHole(holes, input, HoleGroupType.Contour, x, y, input.HoleDiameter, L,
                q, BottomShare(L, stem, 1.0 / 6.0), input.LookoutAngle, stem,
                $"NTNU smooth-blasting wall contour (wall foot, ENG-46); S = {sContour:F2} m; DoED Table 3-26 roof charge"));
        trace.Add(PatternLayoutUtil.SlidTrace(slidCount));
        trace.Add(PatternLayoutUtil.WallFootTrace(wallFoot, sContour, cornerClearance));
        PatternLayoutUtil.AddContourSpacingTraces(trace, section, holes, sContour, stations, beddingRule, "Zare & Bruland 2006 Table 2; Vegnormal N500 smooth blasting");
        trace.Add(new("Wall-contour terminus omitted at invert corner", cornerOmissions, "-",
            $"Corner clearance = max({PatternLayoutUtil.WallFootClearanceFactor:0.##} x S_contour {PatternLayoutUtil.WallFootClearanceFactor * sContour:F2} m, minimum production collar clearance {PatternLayoutUtil.MinimumCollarClearance(input):F2} m) " +
            $"= {cornerClearance:F2} m. A wall-contour station closer than that to a corner lifter would put two charged collars at one invert " +
            "corner; the corner is a single station in the lifter row, so the contour terminus is dropped and the corner lifter covers it. " +
            "A value of 0 means no station was close enough for the rule to fire on this section.",
            "S9_IMPLEMENTATION_PLAN_2026-08-23.md item (d), threshold approved by the owner 2026-08-25, revised to 0.75 x S_contour by ENG-46 (2026-12-12) - project layout rule, not a published " +
            "constant; corner-is-one-station basis: " + PatternLayoutUtil.LifterFullSpanCitation));
    }

    private static bool ContourTooClose(IEnumerable<BlastHole> holes, double x, double y, double clearance)
    {
        return holes.Any(h =>
            h.Group == HoleGroupType.Contour &&
            Math.Sqrt(Math.Pow(h.X - x, 2) + Math.Pow(h.Y - y, 2)) < clearance);
    }

    private static bool IsTooCloseToNonContourHole(IEnumerable<BlastHole> holes, double x, double y, double clearance) =>
        holes.Any(h => h.Group is not HoleGroupType.Contour and not HoleGroupType.Auxiliary &&
                       Math.Sqrt(Math.Pow(h.X - x, 2) + Math.Pow(h.Y - y, 2)) < clearance);

    private static bool CanPlaceStoping(TunnelSectionProfile section, IEnumerable<BlastHole> holes, double x, double y, double bStope, double bContour) =>
        TunnelSectionCatalog.Contains(section, x, y) &&
        TunnelSectionCatalog.SignedDistanceToBoundary(section, x, y) >= bContour * 0.35 &&
        PatternLayoutUtil.IsClearOfOtherZones(holes, HoleGroupType.Stoping, x, y,
            Math.Max(0.45 * bStope, holes.Where(h => !h.IsEmpty).Select(h => h.Diameter).DefaultIfEmpty(45).Max() / 1000.0 * 8.0));

    private static void TryAddStoping(DesignInput input, TunnelSectionProfile section, List<BlastHole> holes,
        double x, double y, double bStope, double sStope, double bContour, double L, double qFull, int row)
    {
        if (!CanPlaceStoping(section, holes, x, y, bStope, bContour)) return;
        AddStoping(input, section, holes, x, y, bStope, sStope, L, qFull, row);
    }

    private static void AddStoping(DesignInput input, TunnelSectionProfile section, List<BlastHole> holes, double x, double y, double bStope, double sStope, double L, double qFull, int row)
    {
        double stem = 0.5 * bStope;
        double q = qFull * Math.Max(0, input.StopingChargeMultiplier);
        BlastHole hole = PatternLayoutUtil.AddHole(holes, input, HoleGroupType.Stoping, x, y, input.HoleDiameter, L,
            q, BottomShare(L, stem, 1.0 / 3.0), 0, stem,
            $"NTNU stoping; B = {bStope:F2} m, S = {sStope:F2} m; DoED Table 3-26 horizontal charge{(row % 2 == 1 ? "; staggered row" : "")}");
    }

    private static double BottomShare(double length, double stem, double bottomLengthFactor)
    {
        double chargeable = Math.Max(0.01, length - stem);
        return Math.Clamp(length * bottomLengthFactor / chargeable, 0, 1);
    }

    private static double HolmbergBurden(double q, double sAnfo, double c, double f, double sOverB) =>
        0.9 * Math.Sqrt(q * sAnfo / (Math.Max(0.05, c) * f * sOverB));

}
