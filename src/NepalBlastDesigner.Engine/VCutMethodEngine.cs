using NepalBlastDesigner.Core;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.Engine;

/// <summary>
/// Conventional wedge / V-cut tunnel blast design.
///
/// Published rules (recorded in BlastDesign.MethodTrace):
///  - Apex angle of each V must be >= 60 degrees to avoid plastic deformation without breakage.
///    [Holmberg 1982; Olofsson 1990]
///  - Advance per round is limited to about half the tunnel width by drilling geometry.
///    [Holmberg 1982; Persson/Holmberg/Lee 1994]
///  - Production (stoping/lifter) burden from the Langefors relation B = 0.9*sqrt(q*s/(c_hat*f*(S/B))).
///    [Langefors & Kihlstrom 1963]
///  - Bottom charge 1.25*B, column charge 50% (stoping) / 70% (lifter) of bottom concentration, stemming 10*d.
///    [Persson/Holmberg/Lee 1994 ch.19]
///  - Smooth-blasting contour: S = 15*d, S/B = 0.8, q >= 90*d^2. [Persson/Holmberg/Lee 1994]
///  - Langefors rock constant c mapped from SPR blastability class: good=0.3, medium=0.4, poor=0.5
///    (project mapping assumption, recorded in the trace).
/// </summary>
public static class VCutMethodEngine
{
    private const string SrcHolmberg = "Holmberg 1982";
    private const string SrcOlofsson = "Olofsson 1990";
    private const string SrcLangefors = "Langefors & Kihlstrom 1963";
    private const string SrcPHL = "Persson/Holmberg/Lee 1994 ch.19";
    internal const string ApexTraceItemName = "V-cut apex angle (outermost pair)";

    public static BlastDesign Calculate(DesignInput input)
    {
        ValidationResult validation = DesignEngine.Validate(input);
        if (!validation.IsValid) throw new InvalidOperationException(string.Join(Environment.NewLine, validation.Errors));

        List<DesignTraceEntry> trace = [];
        trace.Add(new("MethodModel", 1, "-",
            "Selected production method = Swedish/Langefors wedge V-cut model",
            "Swedish/Langefors V-cut model - Langefors & Kihlstrom 1963; Holmberg 1982; Olofsson 1990"));
        if (input.RockMassQualityClass is >= 1 and <= 6)
        {
            trace.Add(new("Rock mass quality class", input.RockMassQualityClass, "class",
                $"Class {Roman(input.RockMassQualityClass)} -> {input.SprClass} SPR charge demand" +
                (input.RockMassQualityClass == 6 ? "; DoED Class V PF row with exceptional-ground review" : ""),
                "UI_SPEC_V4_FINAL section 3; DoED Nepal Table 6-9"));
        }
        GeometryResult geometry = GeometryCalculator.Compute(input);
        TunnelSectionProfile section = TunnelSectionCatalog.Build(input);
        double d = input.HoleDiameter / 1000.0;

        // ---- V-cut style ---------------------------------------------------------------------
        bool fieldStyle = IsNepalFieldStyle(input, geometry.Area);
        trace.Add(new(StyleTraceItemName, fieldStyle ? 1 : 2, "-",
            fieldStyle
                ? $"NepalField (input {input.VCutStyle}, face {geometry.Area:0.0} m2): near-parallel V - collars ~{2 * FieldCollarHalfSpreadM:0.00} m apart, holes ~85 deg to face, tips {2 * FieldTipHalfGapM:0.00} m apart at full round depth; no 60 deg apex / half-width advance cap"
                : $"WideApex (input {input.VCutStyle}, face {geometry.Area:0.0} m2): textbook V with apex >= 60 deg and advance <= half the heading width",
            fieldStyle ? FieldSource : "Holmberg 1982; Olofsson 1990"));

        // ---- Advance limit -------------------------------------------------------------------
        double requestedAdvance = Math.Max(0.1, input.Advance);
        double maxAdvance = fieldStyle ? requestedAdvance : 0.5 * geometry.Width;
        double advance = Math.Min(requestedAdvance, maxAdvance);
        trace.Add(new("Requested advance", Math.Round(requestedAdvance, 2), "m",
            "User target pull per round; V-cut geometry is capped by half the heading width",
            "Holmberg 1982; Olofsson 1990"));
        if (!fieldStyle)
            trace.Add(new("Max advance for V-cut", Math.Round(maxAdvance, 2), "m", "I_max = 0.5 * tunnel width (drilling geometry limit)", SrcHolmberg));
        double L = advance / 0.95;
        double maxPracticalL = input.MaxPracticalDepth > 0 ? input.MaxPracticalDepth : L;
        L = Math.Min(L, maxPracticalL);
        advance = Math.Min(advance, 0.95 * L);
        trace.Add(new("Drill depth (axial)", Math.Round(L, 2), "m", "L = min(I/0.95, max practical depth)", SrcPHL));
        trace.Add(new("Expected advance I", Math.Round(advance, 2), "m", "I = 0.95 * L", SrcPHL));

        // ---- Rock constant and charging --------------------------------------------------------
        double c = HolmbergRockConstant.Resolve(input, trace);
        if (input.QValue > 0)
        {
            trace.Add(new("Q-value (tunnel logging)", Math.Round(input.QValue, 3), "-",
                "Q = (RQD/Jn)*(Jr/Ja)*(Jw/SRF); charge-demand mapping: Q >= 10 Poor, 1-10 Medium, < 1 Good",
                "Barton et al. 1974; project mapping (BlastabilityMapper)"));
        }
        double sAnfo = input.ExplosiveSnapshot.RWS > 0 ? input.ExplosiveSnapshot.RWS / 100.0 : 1.0;
        double qAvail = PatternLayoutUtil.LinearCharge(input.ExplosiveSnapshot);
        trace.Add(new("Available charge concentration", Math.Round(qAvail, 2), "kg/m", "q = rho * pi * d_c^2 / 4 (fully coupled cartridge)", SrcLangefors));
        // ENG-23: cut charge uses the Cut-zone product's weight strength, stoping burden the Stoping
        // product's q and RWS; qAvail/sAnfo (main explosive) remain the traced reference concentration.
        ExplosiveProduct cutProduct = input.ProductFor(ChargeZone.Cut);
        ExplosiveProduct stopeProduct = input.ProductFor(ChargeZone.Stoping);
        double qStope = PatternLayoutUtil.LinearCharge(stopeProduct);
        double sAnfoStope = stopeProduct.RWS > 0 ? stopeProduct.RWS / 100.0 : 1.0;
        double qCutProduct = PatternLayoutUtil.LinearCharge(cutProduct);
        double sAnfoCut = cutProduct.RWS > 0 ? cutProduct.RWS / 100.0 : 1.0;
        double qLifterProduct = PatternLayoutUtil.LinearCharge(input.ProductFor(ChargeZone.Lifter));
        double qCut = 1000.0 * c * d * d / sAnfoCut;
        trace.Add(new("Cut charge concentration", Math.Round(qCut, 2), "kg/m",
            "q_l = 1000*c*d^2/s, where c is Lee/Kim rock constant and s is relative weight strength; applies to V-cut holes",
            "Lee, Jong, Kim, Choi & Jeon 2002 automated tunnel blasting program, Eq. (7)"));
        double stem = 10.0 * d;

        // ---- V-cut geometry --------------------------------------------------------------------
        // Apex requirement (Holmberg 1982; Olofsson 1990): apex = 2*atan(x/L) >= 60 deg, i.e. the
        // collar half-spread x must satisfy x >= L*tan(30 deg). Lee et al. 2002 Eq. (6) (21.5*d*(0.35/c))
        // is a cut BURDEN between V-planes, not a collar half-spread - it must not drive x. It is kept
        // below only as a cited, non-binding cross-check trace value.
        PatternLayoutUtil.TryHorizontalSpan(section, PatternLayoutUtil.CutCenter(section).Y, out double clLeft, out double clRight);
        double boundaryClearance = Math.Clamp(input.BoundaryClearanceM, 0.2, 0.7);
        double usableHalf = Math.Max(0.5, Math.Min(Math.Abs(clLeft), clRight) - boundaryClearance);
        trace.Add(new("V-cut boundary clearance", Math.Round(boundaryClearance, 2), "m",
            "input.BoundaryClearanceM (clamped 0.2-0.7 m), subtracted from the section clear half-width to keep the wedge collar off the wall",
            "FABLE5 F5 input-honesty pass - now wired into the layout clearance it always should have used"));
        const double minHalfAngleDeg = 30.1; // 0.1 degree construction margin above apex >= 60 deg
        double requestedHalfAngleDeg = Math.Clamp(input.VCutAngleAxisDeg, 5.0, 45.0);
        bool axisAngleOverridden = requestedHalfAngleDeg < minHalfAngleDeg;
        double targetHalfAngleDeg = axisAngleOverridden
            ? (input.DrillingEquipment == DrillingEquipment.Jackhammer ? 38.0 : 35.0)
            : requestedHalfAngleDeg;
        trace.Add(new("V-cut target half-angle from axis", Math.Round(targetHalfAngleDeg, 1), "deg",
            axisAngleOverridden
                ? $"input.VCutAngleAxisDeg = {input.VCutAngleAxisDeg:0.#} deg would give apex = {2 * requestedHalfAngleDeg:0.#} deg, below the 60 deg minimum; overridden to the equipment-based default half-angle so apex >= 60 deg"
                : $"input.VCutAngleAxisDeg = {input.VCutAngleAxisDeg:0.#} deg used directly as the target half-angle; apex = {2 * requestedHalfAngleDeg:0.#} deg satisfies the >= 60 deg minimum",
            "Holmberg 1982; Olofsson 1990; project equipment-angle default"));

        const double maximumCutHalfOpeningM = 1.50;
        double apexHalfWidthLimit = Math.Min(usableHalf, maximumCutHalfOpeningM);
        double requiredLForMinApex = apexHalfWidthLimit / Math.Tan(minHalfAngleDeg * Math.PI / 180.0);
        if (!fieldStyle && L > requiredLForMinApex + 1e-9)
        {
            double oldL = L;
            L = requiredLForMinApex;
            advance = 0.95 * L;
            trace.Add(new("Drill depth reduced for V-cut apex limit", Math.Round(L, 2), "m",
                $"L reduced from {oldL:F2} m to {L:F2} m because compact cut half-opening {apexHalfWidthLimit:F2} m cannot support apex >= 60 deg (half-angle >= 30 deg) at the original depth",
                "Holmberg 1982; Olofsson 1990"));
            trace.Add(new("Expected advance I (apex-limited)", Math.Round(advance, 2), "m", "I = 0.95 * L, apex-limited", SrcPHL));
        }

        // Two-stage field V where the drawings use one: faces >= 4.2 m wide (FR-02 and FR-05
        // July 2023, both 4.3 m); the 3.15-3.9 m faces (FR-03, FR-04, FR-05) use a single stage.
        bool twoStageField = fieldStyle && input.Width >= FieldTwoStageMinWidthM;
        if (fieldStyle)
        {
            trace.Add(new("Field V stages", twoStageField ? 2 : 1, "-",
                twoStageField
                    ? $"Two stages because face width {input.Width:0.00} m >= {FieldTwoStageMinWidthM:0.0} m: short inner V (collars +/-{FieldCollarHalfSpreadM:0.00} m, depth {FieldStage1DepthFraction:0.00}L) fires first, full-depth outer V (collars ~+/-{FieldStage2CollarHalfSpreadM:0.00} m) fires on the next cut delay into its cavity"
                    : $"Single stage because face width {input.Width:0.00} m < {FieldTwoStageMinWidthM:0.0} m (as drawn at FR-03, FR-04, FR-05)",
                FieldSource));
        }
        double xTargetForAngle = L * Math.Tan(targetHalfAngleDeg * Math.PI / 180.0);
        double minimumSpreadForApex = L * Math.Tan(minHalfAngleDeg * Math.PI / 180.0);
        double cutOpeningLimit = Math.Min(usableHalf, Math.Clamp(minimumSpreadForApex, 0.80, maximumCutHalfOpeningM));
        bool widthLimited = xTargetForAngle > cutOpeningLimit + 1e-9;
        double halfSpread = widthLimited ? cutOpeningLimit : xTargetForAngle;
        if (fieldStyle)
        {
            // Field V: collar half-spread from the owner's drawings (0.30-0.40 m), tips 0.20 m apart
            // at full depth. Angle to face is checked against the drawn 78-88 deg band; on very short
            // rounds the collar spread is narrowed so the hole never flattens below 78 deg.
            widthLimited = false;
            double collar = twoStageField ? FieldStage2CollarHalfSpreadM : FieldCollarHalfSpreadM;
            double travel = Math.Min(collar - FieldTipHalfGapM, L * Math.Tan(12.0 * Math.PI / 180.0));
            halfSpread = Math.Min(usableHalf, FieldTipHalfGapM + travel);
            trace.Add(new(twoStageField ? "Field V stage-2 (outer) collar half-spread" : "Field V collar half-spread", Math.Round(halfSpread, 2), "m",
                $"x = tip half-gap {FieldTipHalfGapM:0.00} + min(collar travel {collar - FieldTipHalfGapM:0.00}, L*tan12deg); angle to face = 90 - atan((x - {FieldTipHalfGapM:0.00})/L)",
                FieldSource));
        }
        if (widthLimited)
        {
            trace.Add(new("V-cut collar half-spread limited by section width", Math.Round(halfSpread, 2), "m",
                $"Target half-spread from {targetHalfAngleDeg:0.#} deg half-angle would be {xTargetForAngle:F2} m; clamped to compact cut half-opening {cutOpeningLimit:F2} m",
                SrcOlofsson));
        }
        trace.Add(new("V collar half-spread", Math.Round(halfSpread, 2), "m",
            "x = min(L*tan(target half-angle), usable clear half-width, clamp(L*tan30deg, 0.80 m, 1.50 m)); L is reduced first if the 1.50 m cap would violate apex >= 60deg",
            "Holmberg 1982; Olofsson 1990; PATTERN_GEOMETRY_REWRITE_SPEC compact central wedge requirement"));
        double bCutLee = 21.5 * d * (0.35 / c);
        trace.Add(new("V-plane cut burden", Math.Round(bCutLee, 2), "m",
            "B_cut = 21.5*d*(0.35/c); applied as the vertical plane spacing between stacked V pairs, not as collar half-spread",
            "Lee, Jong, Kim, Choi & Jeon 2002 automated tunnel blasting program, Eq. (6)"));
        double vTravel = fieldStyle ? halfSpread - FieldTipHalfGapM : halfSpread;
        double vHoleLength = Math.Sqrt(L * L + vTravel * vTravel);
        double vAngleDeg = Math.Atan(vTravel / L) * 180.0 / Math.PI;
        double achievedApexDeg = 2.0 * vAngleDeg;
        trace.Add(new("V hole length", Math.Round(vHoleLength, 2), "m",
            fieldStyle ? "l = sqrt(L^2 + (x - tip half-gap)^2)" : "l = sqrt(L^2 + x^2)", fieldStyle ? FieldSource : SrcHolmberg));
        trace.Add(new(ApexTraceItemName, Math.Round(achievedApexDeg, 1), "deg",
            fieldStyle
                ? $"field V: angle between the pair = 2*atan((x - tip half-gap)/L); each hole {90 - vAngleDeg:0.0} deg to the face (drawings: 78-88 deg)"
                : "apex = 2*atan(x/L) from the built outermost V-pair collar half-spread x and drill depth L",
            fieldStyle ? FieldSource : "Holmberg 1982; Olofsson 1990"));

        double vPairSpacing = fieldStyle ? (twoStageField ? FieldTwoStagePairSpacingM : FieldPairSpacingM) : bCutLee;
        trace.Add(new("V pair vertical spacing", Math.Round(vPairSpacing, 2), "m",
            fieldStyle ? (twoStageField ? "field V two-stage: pair pitch as drawn (FR-02 0.60 m, FR-05 round 2 0.50 m)" : "field V: vertical spacing between stacked pairs as drawn (0.30-0.33 m)") : "Vertical spacing = B_cut = 21.5*d*(0.35/c)",
            fieldStyle ? FieldSource : "Lee, Jong, Kim, Choi & Jeon 2002 automated tunnel blasting program, Eq. (6)"));

        // ---- Production zone parameters ---------------------------------------------------------
        // ENG-32: the 0.6 L limit wins over the 0.5 m minimum burden when the round is short (L < 0.833 m).
        double bStopeHi = Math.Min(1.2, 0.6 * L);
        double bStopeLo = Math.Min(0.5, bStopeHi);
        bool shortRoundBurdenLimit = 0.6 * L < 0.5;
        double bStope = Math.Clamp(LangeforsBurden(qStope, sAnfoStope, c, 1.45, 1.25), bStopeLo, bStopeHi);
        if (shortRoundBurdenLimit)
        {
            trace.Add(new("Stoping burden limit on a short round", Math.Round(bStopeHi, 2), "m",
                "0.6*L governs below the 0.5 m minimum burden",
                "engine rule, engineering approximation"));
        }
        if (geometry.Area < 15.0 && input.CutMethod == CutMethod.Wedge)
        {
            double baseB = bStope;
            bStope = Math.Max(0.55, 0.742 * bStope);
            trace.Add(new("Compact-heading stoping burden factor", Math.Round(bStope / baseB, 2), "-",
                "B_compact = max(0.55 m, 0.742*B) for V-cut faces below 15 m2 to increase deterministic production-hole coverage where the full Langefors burden leaves too few stoping holes",
                "Owner engineering decision for compact Nepal hydropower headings; to be calibrated against field results"));
        }
        double sStope = 1.25 * bStope;
        double bLifter = bStope;
        double sLifter = bStope;
        double bRowNear = bStope;
        double sRowNear = 1.10 * bStope;
        trace.Add(new("Stoping burden B", Math.Round(bStope, 2), "m", "B = 0.9*sqrt(q_b*s/(c_hat*f*(S/B))), f=1.45, S/B=1.25, capped 0.6*L", SrcLangefors));
        trace.Add(new("Stoping spacing S", Math.Round(sStope, 2), "m", "S = 1.25B", SrcLangefors));
        trace.Add(new("Lifter burden B", Math.Round(bLifter, 2), "m", "B_lifter = Langefors production burden B", SrcLangefors));
        trace.Add(new("Lifter spacing S", Math.Round(sLifter, 2), "m", "S_lifter = B_lifter", SrcLangefors));
        trace.Add(new("Row-nearest-contour burden B", Math.Round(bRowNear, 2), "m", "B_wall = B_stoping", SrcLangefors));
        trace.Add(new("Row-nearest-contour spacing S", Math.Round(sRowNear, 2), "m", "S_wall = 1.10*B_wall", SrcLangefors));
        double sContour = 15.0 * d;
        double bContour = sContour / 0.8;
        // ENG-35: structural orientation tightens contour spacing (burden unchanged).
        double structuralSpacing = StructuralCorrection.ContourSpacingFactor(input);
        if (Math.Abs(structuralSpacing - 1.0) > 1e-9)
        {
            trace.Add(new("Structural contour spacing factor (applied)", Math.Round(structuralSpacing, 3), "x",
                $"S_contour {sContour:F2} m x {structuralSpacing:0.00} = {sContour * structuralSpacing:F2} m", StructuralCorrection.Source));
            sContour *= structuralSpacing;
        }
        double qContour = Math.Max(90.0 * d * d, 0.2);
        trace.Add(new("Contour burden B", Math.Round(bContour, 2), "m", "B = S/0.8", SrcPHL));
        trace.Add(new("Contour spacing S", Math.Round(sContour, 2), "m", "S = 15 * d", SrcPHL));
        trace.Add(new("Contour linear charge", Math.Round(qContour, 2), "kg/m", "q = 90 * d^2", SrcPHL));
        SpecificChargeTargetCalculator.Target scTarget = SpecificChargeTargetCalculator.EstimateTarget(input, geometry.Area, input.SprClass, L, trace);

        // ---- Build pattern -----------------------------------------------------------------------
        List<BlastHole> holes = [];
        ProfilePoint center = PatternLayoutUtil.CutCenter(section);
        if (fieldStyle)
            BuildNepalFieldCut(input, section, holes, center, halfSpread, vHoleLength, vAngleDeg, L, vPairSpacing, twoStageField, stem, qCutProduct, trace);
        else
            BuildVCut(input, section, holes, center, halfSpread, vHoleLength, vAngleDeg, targetHalfAngleDeg, usableHalf, L, vPairSpacing, advance, stem, qCutProduct, trace);
        BuildEasers(input, section, holes, center, halfSpread, bStope, L, stem, qStope);
        BuildLifters(input, section, holes, sLifter, L, qLifterProduct, bLifter, trace);
        BuildContour(input, section, holes, sContour, sLifter, L, stem, qContour, trace);
        // EXPERIMENT 2026-08-22 (N1 investigation): BuildCutSpreaders existed but was never
        // called - real FR-01 field practice drills spreader holes around the wedge before
        // stoping (audit finding N1), and this also lets the cut-exclusion envelope below be
        // driven by real drilled geometry instead of an arbitrary aspect-ratio floor. Placed
        // AFTER lifters/contour (not before, as first tried) - BuildCutSpreaders checks
        // IsClearOfOtherZones against already-placed holes, but BuildLifters has no such check
        // of its own, so lifters placed after spreaders were getting silently duplicate-
        // rejected by AddHole's own proximity guard on small faces.
        // Two-stage field V: the outer stage is the spreader stage (FR-02 drills no spreader
        // ring between it and the row-nearest-contour ring), so the generic spreader ring is skipped.
        if (!twoStageField)
            BuildCutSpreaders(input, section, holes, center, halfSpread, bStope, L, stem, qCutProduct, trace);
        List<BlastHole> vCutDevelopmentHoles = holes.Where(h => h.Group is HoleGroupType.Cut or HoleGroupType.Empty ||
            (h.Group == HoleGroupType.Auxiliary && h.Remarks.Contains("wedge", StringComparison.OrdinalIgnoreCase))).ToList();
        ContourParallelRingGenerator.CutEnvelope cutGuard = ContourParallelRingGenerator.VCutEnvelopeFromHoles(
            vCutDevelopmentHoles,
            center,
            bStope);
        trace.Add(new("V-cut production exclusion envelope", Math.Round(cutGuard.HalfWidth, 2), "m",
            $"Elliptical wedge guard: Rx = max outer collar |x-xc| + 0.10B = {cutGuard.HalfWidth:F2} m; " +
            $"Ry = max(observed |y-yc| + 0.10B, 0.64Rx) = {cutGuard.HalfHeight:F2} m; production stations inside are omitted",
            "PATTERN_GEOMETRY_REWRITE_SPEC.md: cut/exclusion envelope and generation-time cross-zone clearance"));
        ContourParallelRingGenerator.Generate(new ContourParallelRingGenerator.Request(
            input, section, holes, cutGuard,
            ContourCollarOffset: 0.10,
            ContourBurden: bContour,
            StopingBurden: bStope,
            RowNearestSpacing: sRowNear,
            StopingSpacing: sStope,
            HoleLength: L,
            LinearChargeKgPerM: qStope,
            MethodLabel: "Langefors V-cut",
            Trace: trace));

        ChargingModule.ApplyDoedCharging(input, holes, new ZoneChargeBurdens(bStope, bStope, bStope, bContour), qCut, trace);
        PatternLayoutUtil.NumberHoles(holes);
        DesignEngine.AssignChargeCombinationIds(holes);
        DetonatorPlanEngine.Apply(holes, trace, input);
        PatternLayoutUtil.ApplyPerimeterLookoutAngles(input, holes);
        trace.Add(new("Hole bottom coordinate model", 1, "-",
            "BottomX/BottomY/BottomAdvance are computed from hole length and lookout angle; contour/lifter holes use the outward section normal, V-cut holes use the drill azimuth toward the apex",
            $"{Branding.ShortName} engine geometry convention"));
        PatternLayoutUtil.AssignGlobalCoordinates(input, holes);

        BlastDesign design = NtnuMethodEngine.Assemble(input, geometry, holes, advance, trace, CutMethod.Wedge,
            "Wedge/V-cut per Holmberg (1982) and Olofsson (1990); suited to short rounds and small faces.");
        NtnuMethodEngine.AddSpecificChargeReviewWarning(design, scTarget);
        if (!fieldStyle && advance > 0.45 * geometry.Width)
        {
            design.Warnings.Add(new("W102", WarningSeverity.Info,
                "Advance is near the V-cut geometric limit (half the tunnel width).",
                "Consider the NTNU parallel-cut method for longer rounds."));
        }
        if (shortRoundBurdenLimit)
        {
            design.Warnings.Add(new("W121", WarningSeverity.Warning,
                "The round is shorter than the range the burden rules were written for; the pattern uses the 0.6 L burden limit instead of the 0.5 m minimum burden.",
                "Review the stoping pattern by hand, or design a longer round."));
        }
        AddVCutAdvanceLimitWarning(design, requestedAdvance, advance, maxAdvance, 0.95 * maxPracticalL, 0.95 * requiredLForMinApex);
        NtnuMethodEngine.AddPoorRockMassWarning(input, design);
        return design;
    }

    // Field V constants read from the owner's Nepali V-cut drawings (DWG, reviewed 2026-09-25):
    // FR-03 (collars 0.60 m, 85 deg, 3.0 m, pair pitch 0.33 m), FR-04 and FR-05 (0.80 m, 85 deg,
    // 3.0 m, pitch 0.30 m), FR-02 stage 1 (0.70 m, 81 deg). Tips 0.1-0.3 m apart.
    internal const double FieldCollarHalfSpreadM = 0.35;
    internal const double FieldTipHalfGapM = 0.10;
    internal const double FieldPairSpacingM = 0.33;
    internal const double FieldStyleMaxAreaM2 = 25.0;
    // Two-stage field V (FR-02: inner +/-0.35 m 1.57 m deep, outer +/-0.75 m 3.06 m at 78 deg,
    // pitch 0.60 m; FR-05 (2023 round): inner +/-0.40, outer +/-0.85, pitch 0.50 m).
    internal const double FieldTwoStageMinWidthM = 4.2;
    internal const double FieldStage2CollarHalfSpreadM = 0.75;
    internal const double FieldStage1DepthFraction = 0.55;
    internal const double FieldTwoStagePairSpacingM = 0.55;
    private const string FieldSource = "Owner field V-cut drawings: FR-03, FR-04, FR-05, FR-02 (2021); Bhandari 1997 Fig 13.10 draw cut";

    /// <summary>True when the near-parallel Nepali field V is used: explicit NepalField, or Auto on a
    /// face below 25 m2 (all owner field drawings are 8-17 m2; FR-01 45 m2 headrace uses a wide V).</summary>
    public static bool IsNepalFieldStyle(DesignInput input, double faceAreaM2) =>
        input.VCutStyle == VCutStyle.NepalField ||
        (input.VCutStyle == VCutStyle.Auto && faceAreaM2 < FieldStyleMaxAreaM2);

    internal const string StyleTraceItemName = "V-cut style";

    /// <summary>True when this design was built with the near-parallel field V.</summary>
    public static bool UsedFieldStyle(BlastDesign design) =>
        design.MethodTrace.Any(t => t.Item == StyleTraceItemName && Math.Abs(t.Value - 1) < 1e-9);

    /// <summary>Acceptable angle between a V pair: 60-90 deg for the textbook wide V; 4-24 deg for the
    /// field V (each hole 78-88 deg to the face, as drawn in the owner's designs).</summary>
    public static (double Min, double Max) ApexRangeDeg(BlastDesign design) =>
        UsedFieldStyle(design) ? (4.0, 24.0) : (60.0, 90.0);

    private static void BuildNepalFieldCut(DesignInput input, TunnelSectionProfile section, List<BlastHole> holes, ProfilePoint center,
        double halfSpread, double vHoleLength, double vAngleDeg, double L, double pitch, bool twoStage, double stem, double qAvail, List<DesignTraceEntry> trace)
    {
        int added = 0;
        void AddPairs(int pairs, double collar, double length, double angleDeg, double depth, string label)
        {
            double firstY = center.Y - pitch * (pairs - 1) / 2.0;
            for (int i = 0; i < pairs; i++)
            {
                double y = firstY + i * pitch;
                foreach (int sign in new[] { -1, 1 })
                {
                    double x = sign * collar;
                    if (!TunnelSectionCatalog.Contains(section, x, y)) continue;
                    PatternLayoutUtil.AddHole(holes, input, HoleGroupType.Cut, x, y, input.HoleDiameter,
                        length, qAvail, 0.5, sign * -angleDeg, stem,
                        $"{label} pair {i + 1}; collars {2 * collar:F2} m apart, {90 - angleDeg:F0} deg to face, tips {2 * FieldTipHalfGapM:F2} m apart at {depth:F2} m");
                    added++;
                }
            }
        }

        if (!twoStage)
        {
            // 3 stacked pairs on low faces (FR-03, 3.0 m high), 4 on taller faces (FR-04, FR-05).
            int pairs = input.Height < 3.1 ? 3 : 4;
            AddPairs(pairs, halfSpread, vHoleLength, vAngleDeg, L, "Field V");
            trace.Add(new("Number of V pairs", pairs, "-",
                $"Field V: {pairs} stacked pairs ({added} holes) at {pitch:0.00} m pitch; 3 pairs if face height < 3.1 m else 4 (as drawn)",
                FieldSource));
            return;
        }

        // Stage 1: short inner V (4 pairs), fires first. Stage 2: full-depth outer V (5 pairs; its rows
        // interleave with stage 1 because the odd pair count centres a row on the cut centre, as drawn at
        // FR-02), fires on the next cut delay into the stage-1 cavity.
        double l1 = FieldStage1DepthFraction * L;
        double travel1 = Math.Min(FieldCollarHalfSpreadM - FieldTipHalfGapM, l1 * Math.Tan(12.0 * Math.PI / 180.0));
        double collar1 = FieldTipHalfGapM + travel1;
        double angle1 = Math.Atan(travel1 / l1) * 180.0 / Math.PI;
        AddPairs(4, collar1, Math.Sqrt(l1 * l1 + travel1 * travel1), angle1, l1, "Field V stage 1 (inner)");
        int stage1 = added;
        AddPairs(5, halfSpread, vHoleLength, vAngleDeg, L, "Field V stage 2 (outer)");
        trace.Add(new("Number of V pairs", 9, "-",
            $"Two-stage field V: stage 1 = 4 pairs ({stage1} holes) at +/-{collar1:0.00} m, {l1:0.00} m deep, {90 - angle1:0} deg to face; " +
            $"stage 2 = 5 pairs ({added - stage1} holes) at +/-{halfSpread:0.00} m, {L:0.00} m deep, {90 - vAngleDeg:0} deg; pitch {pitch:0.00} m",
            FieldSource));
    }

    private static string Roman(int value) => value switch
    {
        1 => "I", 2 => "II", 3 => "III", 4 => "IV", 5 => "V", 6 => "VI", _ => "-"
    };

    private static void AddVCutAdvanceLimitWarning(BlastDesign design, double requestedAdvance, double computedAdvance,
        double widthCapability, double practicalCapability, double apexCapability)
    {
        if (requestedAdvance <= computedAdvance + 0.02) return;

        (double Capability, string Basis)[] limits =
        [
            (widthCapability, "half-heading-width V-cut geometry"),
            (practicalCapability, "maximum practical drill depth"),
            (apexCapability, "V-cut apex-angle limit (usable section width cannot keep a >= 60 deg apex at the requested depth)")
        ];
        string limitingBasis = limits.OrderBy(l => l.Capability).First().Basis;
        design.Warnings.Add(new("W112", WarningSeverity.Info,
            $"Requested V-cut advance was reduced from {requestedAdvance:0.##} m to {computedAdvance:0.##} m by the {limitingBasis}{(limitingBasis.Contains("limit", StringComparison.OrdinalIgnoreCase) ? "" : " limit")}.",
            "Use a shorter V-cut round or select the NTNU parallel-hole method for longer pulls, then review the Method Trace before approval."));
    }

    private static double LangeforsBurden(double q, double sAnfo, double c, double f, double sOverB)
    {
        double b = 1.0;
        for (int i = 0; i < 4; i++)
        {
            double cHat = b >= 1.4 ? c + 0.05 : c + 0.07 / Math.Max(0.3, b);
            b = 0.9 * Math.Sqrt(q * sAnfo / (cHat * f * sOverB));
        }
        return b;
    }

    private static void BuildVCut(DesignInput input, TunnelSectionProfile section, List<BlastHole> holes, ProfilePoint center,
        double halfSpread, double vHoleLength, double vAngleDeg, double targetHalfAngleDeg, double usableHalf,
        double L, double bCut, double advance, double stem, double qAvail, List<DesignTraceEntry> trace)
    {
        // Stacked V pairs, symmetric about the centreline, centred on the cut centre. Progressive
        // FR-01-style depth: the innermost pair (i=0) is shortest/narrowest, the outermost pair
        // (i=pairs-1) is drilled to the full advance depth L at the traced apex half-spread; each
        // pair keeps the same target half-angle so every pair independently satisfies apex >= 60 deg.
        int pairs = advance < 2.05 || section.Width < 4.5 ? 2 : 3;
        trace.Add(new("Number of V pairs", pairs, "-",
            "Compact V-cut layout: 2 pairs for short/small headings, 3 pairs for larger headings, plus one helper V; progressive depth from innermost (shortest) to outermost (full L, widest), field-confirmed pattern per FR-01 field round sheet",
            "Olofsson 1990"));
        double firstY = center.Y - bCut * (pairs - 1) / 2.0;
        for (int i = 0; i < pairs; i++)
        {
            double y = firstY + i * bCut;
            bool isOutermost = i == pairs - 1;
            double depthFraction = (i + 1.0) / pairs;
            double rowL = isOutermost ? L : L * depthFraction;
            double rowHalfSpread = isOutermost
                ? halfSpread
                : Math.Min(rowL * Math.Tan(targetHalfAngleDeg * Math.PI / 180.0), usableHalf);
            double rowLength = isOutermost ? vHoleLength : Math.Sqrt(rowL * rowL + rowHalfSpread * rowHalfSpread);
            double rowAngleDeg = isOutermost ? vAngleDeg : Math.Atan(rowHalfSpread / Math.Max(0.1, rowL)) * 180.0 / Math.PI;
            string depthLabel = isOutermost ? "outer full-depth" : i == 0 ? "primary" : "outer widening";
            foreach (int sign in new[] { -1, 1 })
            {
                double x = sign * rowHalfSpread;
                if (!TunnelSectionCatalog.Contains(section, x, y)) continue;
                BlastHole hole = PatternLayoutUtil.AddHole(holes, input, HoleGroupType.Cut, x, y, input.HoleDiameter,
                    rowLength, qAvail, 0.5, sign * -rowAngleDeg, stem,
                    $"Holmberg wedge {depthLabel} V pair {i + 1}; progressive depth {rowL:F2} m of {L:F2} m; collar spread {rowHalfSpread:F2} m; apex {2 * rowAngleDeg:F0} deg");
            }

            // Baby (helper) V inside the main V for reliable breakout on deeper rounds - the short
            // inner V ahead of its own row's progressive main pair.
            // Only on the middle pair - one helper V is standard practice (Olofsson 1990).
            if (advance > 1.6 && i == pairs / 2)
            {
                double babyDepth = rowL * 0.75;
                double babySpread = rowHalfSpread * 0.45;
                double babyLength = Math.Sqrt(babyDepth * babyDepth + babySpread * babySpread);
                double babyAngle = Math.Atan(babySpread / Math.Max(0.1, babyDepth)) * 180.0 / Math.PI;
                foreach (int sign in new[] { -1, 1 })
                {
                    double x = sign * babySpread;
                    if (!TunnelSectionCatalog.Contains(section, x, y)) continue;
                    if (PatternLayoutUtil.TooClose(holes, x, y, 0.25)) continue;
                    BlastHole baby = PatternLayoutUtil.AddHole(holes, input, HoleGroupType.Cut, x, y, input.HoleDiameter,
                        babyLength, qAvail, 0.5, sign * -babyAngle, stem,
                        $"Holmberg wedge helper V pair {i + 1} (baby V)");
                }
            }
        }
    }

    private static void BuildEasers(DesignInput input, TunnelSectionProfile section, List<BlastHole> holes, ProfilePoint center,
        double halfSpread, double bStope, double L, double stem, double qAvail)
    {
        // Symmetric easers just outside the V shoulders; centreline remains available for regular stoping rows.
        double shoulderOffset = Math.Clamp(bStope * 0.70, 0.45, 0.70);
        double xOff = halfSpread + shoulderOffset;
        double yTop = holes.Where(h => h.Group == HoleGroupType.Cut).Select(h => h.Y).DefaultIfEmpty(center.Y).Max();
        double yBot = holes.Where(h => h.Group == HoleGroupType.Cut).Select(h => h.Y).DefaultIfEmpty(center.Y).Min();
        List<(double X, double Y, string Label)> spots;
        if (input.Width < 4.5)
        {
            (double _, double minY, double _, double _) = PatternLayoutUtil.Bounds(section);
            double firstStopingY = minY + 0.12 + bStope;
            double lowerShoulderY = firstStopingY + bStope;
            double upperShoulderY = firstStopingY + 2.0 * bStope;
            spots =
            [
                (-xOff, lowerShoulderY, "left wedge shoulder easer"),
                (xOff, lowerShoulderY, "right wedge shoulder easer"),
                (-xOff, upperShoulderY, "left upper wedge easer"),
                (xOff, upperShoulderY, "right upper wedge easer")
            ];
        }
        else
        {
            spots =
            [
                (-xOff, center.Y, "left wedge shoulder easer"),
                (xOff, center.Y, "right wedge shoulder easer"),
                (-xOff, (center.Y + yTop) / 2 + bStope * 0.4, "left upper wedge easer"),
                (xOff, (center.Y + yTop) / 2 + bStope * 0.4, "right upper wedge easer")
            ];
        }
        foreach ((double x, double y, string label) in spots)
        {
            if (!TunnelSectionCatalog.Contains(section, x, y)) continue;
            if (TunnelSectionCatalog.SignedDistanceToBoundary(section, x, y) < 0.4) continue;
            double clearance = Math.Max(PatternLayoutUtil.MinimumCollarClearance(input), bStope * 0.6);
            // DEF-1: IsClearOfOtherZones deliberately skips same-group pairs (by design, for
            // zones whose own generator loop already guarantees pitch) - but easers are placed
            // as four discrete, uncoordinated spots, and this project also places cut-spreader
            // holes (BuildCutSpreaders, same Auxiliary group) afterward without knowledge of
            // these positions. Nothing was enforcing the drillability floor between them, which
            // let two Auxiliary collars land 0.16-0.19 m apart (A3 finding). TooClose checks
            // against every hole regardless of group, closing that gap.
            if (PatternLayoutUtil.TooClose(holes, x, y, clearance)) continue;
            if (!PatternLayoutUtil.IsClearOfOtherZones(holes, HoleGroupType.Auxiliary, x, y, clearance)) continue;
            PatternLayoutUtil.AddHole(holes, input, HoleGroupType.Auxiliary, x, y, input.HoleDiameter, L,
                qAvail, 0.45, 0, stem, $"Holmberg wedge auxiliary {label}");
        }
    }

    /// <summary>
    /// Field-observed transition layer (FR-01 field round sheet, Class I round): a ring of shallower
    /// "cut spreader" holes around the wedge, breaking the collar-disturbed zone before full-depth
    /// stoping takes over. The source PDF's exact hole count/positions could not be verified directly
    /// in this sandboxed session (E:\ reference library unreachable); this reproduces the described
    /// ring using the project's own burden/spacing geometry as an engineering approximation, flagged
    /// for verification against the source PDF in a future session with library access.
    /// </summary>
    private static void BuildCutSpreaders(DesignInput input, TunnelSectionProfile section, List<BlastHole> holes,
        ProfilePoint center, double halfSpread, double bStope, double L, double stem, double qAvail, List<DesignTraceEntry> trace)
    {
        List<BlastHole> cutHoles = [.. holes.Where(h => h.Group == HoleGroupType.Cut)];
        if (cutHoles.Count == 0) return;

        double cutTop = cutHoles.Max(h => h.Y);
        double cutBottom = cutHoles.Min(h => h.Y);
        double floorExclusionY = PatternLayoutUtil.Bounds(section).MinY + 0.12 + PatternLayoutUtil.MinimumCollarClearance(input);
        double ringSpacing = Math.Max(0.35, 0.55 * bStope);
        // Two concentric shells around the collar - not a single thin line - matching the described
        // transition-layer role. Drilled to the same round depth L as every other production/easer
        // hole (standard practice: only the angled V-cut holes have a longer diagonal length than L;
        // "shallower" in the field description reads as shallower than that diagonal cut-hole length,
        // not shallower than the round's drilled depth).
        (double Radius, double Depth)[] shells =
        [
            (halfSpread + 0.20, L),
            (halfSpread + 0.20 + ringSpacing * 1.2, L)
        ];
        int added = 0;
        foreach ((double radius, double depth) in shells)
        {
            for (double y = cutBottom - ringSpacing; y <= cutTop + ringSpacing + 1e-6; y += ringSpacing)
            {
                if (y < floorExclusionY) continue;
                foreach (int sign in new[] { -1, 1 })
                {
                    double x = sign * radius;
                    if (!TunnelSectionCatalog.Contains(section, x, y)) continue;
                    if (TunnelSectionCatalog.SignedDistanceToBoundary(section, x, y) < 0.15) continue;
                    double spreaderClearance = Math.Max(PatternLayoutUtil.MinimumCollarClearance(input), ringSpacing * 0.6);
                    // DEF-1: see the matching note in BuildEasers - this ring geometry has no
                    // knowledge of where BuildEasers already placed its four Auxiliary spots, and
                    // IsClearOfOtherZones alone does not guard same-group pairs.
                    if (PatternLayoutUtil.TooClose(holes, x, y, spreaderClearance)) continue;
                    if (!PatternLayoutUtil.IsClearOfOtherZones(holes, HoleGroupType.Auxiliary, x, y, spreaderClearance)) continue;
                    PatternLayoutUtil.AddHole(holes, input, HoleGroupType.Auxiliary, x, y, input.HoleDiameter,
                        depth, qAvail, 0.45, 0, stem,
                        "Cut spreader; shallower transition ring around the wedge before stoping (field pattern, FR-01 field round sheet)");
                    added++;
                }
            }
        }
        if (added > 0)
        {
            trace.Add(new("Cut spreader holes added", added, "-",
                "Shallower ring of holes around the widened V-cut collar, transitioning to full-depth stoping; positions from project burden/spacing geometry, not the source PDF's exact layout",
                "Field pattern per FR-01 field round sheet (engineering approximation); Olofsson 1990"));
        }
    }

    private static void BuildLifters(DesignInput input, TunnelSectionProfile section, List<BlastHole> holes,
        double sLift, double L, double qAvail, double bStope, List<DesignTraceEntry> trace)
    {
        (double left, double right) = PatternLayoutUtil.LifterSpan(section, 0.12);
        double bottomLen = 1.25 * bStope;
        // S9 item (d): first and last station are the corner lifters - see NtnuMethodEngine.BuildLifters.
        List<double> xs = PatternLayoutUtil.EvenPositions(left + 0.15, right - 0.15, sLift * 0.85);
        for (int i = 0; i < xs.Count; i++)
        {
            bool isCorner = i == 0 || i == xs.Count - 1;
            PatternLayoutUtil.AddHole(holes, input, HoleGroupType.Lifter, xs[i], PatternLayoutUtil.LifterY(section, xs[i], 0.12), input.HoleDiameter,
                L + 0.1, qAvail, Math.Min(0.9, bottomLen / Math.Max(0.3, L - 10.0 * input.HoleDiameter / 1000.0)),
                -3, 10.0 * input.HoleDiameter / 1000.0,
                "Langefors lifter; bottom charge 1.25*B, column 70%" +
                (isCorner ? "; corner lifter (invert corner terminus, fires last)" : ""));
        }

        trace.Add(new("Lifter row span (wall to wall)", Math.Round(right - left, 2), "m",
            $"Single lifter row at invert + 0.12 m running the full invert width: {xs.Count} collars evenly spaced at <= 0.85*S_lifter " +
            $"= {sLift * 0.85:F2} m (S_lifter = B_lifter = {sLift:F2} m; the 0.85 factor is this engine's in-row packing allowance, not the " +
            "published spacing). Outermost collar 0.15 m inside each wall foot. The two end collars are the corner lifters - they are the only " +
            "holes at the invert corners (the wall contour terminus is suppressed there, see 'Wall-contour terminus omitted at invert corner') " +
            "and they fire last.",
            PatternLayoutUtil.LifterFullSpanCitation));
    }

    private static void BuildContour(DesignInput input, TunnelSectionProfile section, List<BlastHole> holes,
        double sContour, double sLift, double L, double stem, double qContour, List<DesignTraceEntry> trace)
    {
        (double _, double minY, double _, double maxY) = PatternLayoutUtil.Bounds(section);
        // S9 item (d), mirror of NtnuMethodEngine.BuildContour: the existing all-holes guard is
        // the flat production collar clearance (0.36 m at 45 mm), which is far below one lifter
        // spacing - so the wall contour terminus still landed beside the corner lifter and made
        // the invert corner a doubled charged pair. Suppress the terminus; the corner lifter
        // covers it.
        List<BlastHole> cornerLifters = PatternLayoutUtil.CornerLifters(holes);
        double cornerClearance = PatternLayoutUtil.CornerLifterClearance(input, sContour);
        int cornerOmissions = 0;
        ContourBeddingRule? beddingRule = ContourBeddingRule.Resolve(input);
        BoundaryArcSampler.Result stations = PatternLayoutUtil.ContourStations(section, sContour, beddingRule);
        int slidCount = 0;
        double collarClearance = PatternLayoutUtil.MinimumCollarClearance(input);
        foreach (ProfilePoint station in stations.Points)
        {
            ProfilePoint boundary = station;
            string zone = PatternLayoutUtil.BoundaryZone(boundary, minY, maxY);
            if (zone == "invert") continue;
            (double x, double y) = PatternLayoutUtil.OffsetInside(section, boundary, 0.10);
            if (!TunnelSectionCatalog.Contains(section, x, y)) continue;
            if (PatternLayoutUtil.TooClose(holes, x, y, collarClearance))
            {
                if (!PatternLayoutUtil.TooCloseToNonContour(holes, x, y, collarClearance)) continue;
                if (!PatternLayoutUtil.TrySlideStation(section, boundary, sContour, minY, maxY,
                        (b, cx, cy) => !PatternLayoutUtil.TooClose(holes, cx, cy, collarClearance) &&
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
                qContour, 1.0, input.LookoutAngle, stem,
                $"Smooth-blasting {zone} contour; S = {sContour:F2} m, q = {qContour:F2} kg/m");
        }

        int wallFoot = PatternLayoutUtil.FillWallFoot(holes, section, sContour, cornerClearance, (x, y) =>
            PatternLayoutUtil.AddHole(holes, input, HoleGroupType.Contour, x, y, input.HoleDiameter, L,
                qContour, 1.0, input.LookoutAngle, stem,
                $"Smooth-blasting wall contour (wall foot, ENG-46); S = {sContour:F2} m, q = {qContour:F2} kg/m"));
        trace.Add(PatternLayoutUtil.SlidTrace(slidCount));
        trace.Add(PatternLayoutUtil.WallFootTrace(wallFoot, sContour, cornerClearance));
        PatternLayoutUtil.AddContourSpacingTraces(trace, section, holes, sContour, stations, beddingRule, SrcPHL);
        trace.Add(new("Wall-contour terminus omitted at invert corner", cornerOmissions, "-",
            $"Corner clearance = max({PatternLayoutUtil.WallFootClearanceFactor:0.##} x S_contour {PatternLayoutUtil.WallFootClearanceFactor * sContour:F2} m, minimum production collar clearance {PatternLayoutUtil.MinimumCollarClearance(input):F2} m) " +
            $"= {cornerClearance:F2} m. A wall-contour station closer than that to a corner lifter would put two charged collars at one invert " +
            "corner; the corner is a single station in the lifter row, so the contour terminus is dropped and the corner lifter covers it. " +
            "A value of 0 means no station was close enough for the rule to fire on this section.",
            "S9_IMPLEMENTATION_PLAN_2026-08-23.md item (d), threshold approved by the owner 2026-08-25, revised to 0.75 x S_contour by ENG-46 (2026-12-12) - project layout rule, not a published " +
            "constant; corner-is-one-station basis: " + PatternLayoutUtil.LifterFullSpanCitation));
    }

}
