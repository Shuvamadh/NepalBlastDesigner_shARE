using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Engine;

internal sealed record ZoneChargeBurdens(double Lifter, double Stoping, double Wall, double Contour);

/// <summary>
/// The single charging authority: every non-empty hole's stem/bottom/column charge is set here,
/// after which the trace records the ACTUAL applied average kg/m per zone (not a pre-charge
/// target), so trace and pattern never disagree (FABLE5 F4).
/// </summary>
internal static class ChargingModule
{
    private const string Source = DoedLinearChargeCatalog.Citation;
    private const string SrcPHL = "Persson/Holmberg/Lee 1994 ch.19";
    private const string SrcNepal25 =
        "Field-verified FR-01/shaft contour practice: FR-01 field round sheet (roof/walls ~0.38 kg/m, 25x125 mm cartridges), " +
        "Vertical shaft.pdf (~0.35 kg/m smooth ring); (secondary citation, engineering approximation: " +
        "linear charge concentrations taken from the project field data).";
    private const string SrcNtnu42 =
        "NTNU 2A-05 DRILL AND BLAST TUNNELLING Blast Design, sec. 4.2 (Uncharged length UL as a function of drilled length lh: " +
        "invert and cut UL = 0.1*lh; contour and easers UL = 0.3*lh), cross-checked against the PDF p.64 Table 6.1 worked example " +
        "(30 m2, poor, lh 4.3 m, 62 holes, 205.7 kg)";

    /// <param name="ntnuZoneCharging">True only on the NTNU (parallel-cut) method path (set by the
    /// NtnuMethodEngine call site). When true, every non-cut, non-empty hole is charged per NTNU
    /// 2A-05 sec. 4.2 (UL = 0.1*lh invert, 0.3*lh contour/easers, full cartridge-column charge) instead
    /// of the DoED Table 3-26 bottom/column rule. The V-cut/Swedish-Holmberg path (VCutMethodEngine)
    /// always passes false and must stay byte-identical - it legitimately uses DoED Table 3-26.</param>
    internal static void ApplyDoedCharging(
        DesignInput input,
        IList<BlastHole> holes,
        ZoneChargeBurdens burdens,
        double cutLinearChargeKgPerM,
        List<DesignTraceEntry> trace,
        bool ntnuZoneCharging = false)
    {
        ContourChargingMode mode = ResolveContourMode(input.ContourChargingMode);
        double d = input.HoleDiameter / 1000.0;

        foreach (BlastHole hole in holes)
        {
            if (hole.IsEmpty)
            {
                ClearCharge(hole);
                continue;
            }

            // ENG-23: each hole is charged with the product of its zone (the main explosive when no
            // plan entry exists, so an empty plan reproduces the previous behaviour exactly).
            ChargeZone zone = ZoneChargingPlanExtensions.ZoneOf(hole);
            ExplosiveProduct product = input.ProductFor(zone);
            double qFull = PatternLayoutUtil.LinearCharge(product);
            double cartridgeMass = CartridgeMass(product);

            if (hole.Group == HoleGroupType.Cut)
            {
                ApplyCutCharge(input, hole, cutLinearChargeKgPerM, cartridgeMass);
                continue;
            }

            if (ntnuZoneCharging)
            {
                ApplyNtnuZoneCharge(input, mode, hole, d, qFull, cartridgeMass, IsBulk(product));
                continue;
            }

            if (hole.Group == HoleGroupType.Contour && mode != ContourChargingMode.DoedPractice)
            {
                ApplyAlternativeContourCharge(input, mode, hole, d, qFull, cartridgeMass);
                continue;
            }

            ChargeRule rule = RuleFor(hole, burdens);
            ExplosiveProduct? bottomProduct = input.BottomProductFor(zone);
            ApplyRule(input, hole, rule, qFull, cartridgeMass,
                bottomProduct == null ? qFull : PatternLayoutUtil.LinearCharge(bottomProduct),
                bottomProduct == null ? cartridgeMass : CartridgeMass(bottomProduct));
        }

        TraceZoneProducts(input, mode, ntnuZoneCharging, trace);

        TraceApplied(trace, "Cut charging", holes.Where(h => h.Group == HoleGroupType.Cut),
            "Applied average = sum(ChargeKg)/sum(charged length) for cut holes after charging; method-specific string/concentrated cut charge, DoED bottom/column rules apply to non-cut zones only",
            Source);
        if (ntnuZoneCharging)
        {
            TraceApplied(trace, "Lifter charging", holes.Where(h => h.Group == HoleGroupType.Lifter),
                "Applied average = sum(ChargeKg)/sum(charged length) for invert/lifter holes; NTNU UL = 0.1*lh, full cartridge-column charge at qFull*LifterChargeMultiplier",
                SrcNtnu42);
            TraceApplied(trace, "Stoping charging", holes.Where(h => IsStopingZone(h)),
                "Applied average = sum(ChargeKg)/sum(charged length) for stoping/auxiliary-easer holes; NTNU UL = 0.3*lh, full cartridge-column charge at qFull*StopingChargeMultiplier",
                SrcNtnu42);
            TraceApplied(trace, "Wall row charging", holes.Where(h => h.Group == HoleGroupType.Auxiliary && h.Remarks.Contains("second contour", StringComparison.OrdinalIgnoreCase)),
                IsBulk(input.ProductFor(ChargeZone.RowNearestContour))
                    ? $"Applied average = sum(ChargeKg)/sum(charged length) for row-nearest-contour holes; NTNU UL = 0.3*lh, bulk product loaded to {BulkRowNearestChargeFraction:0.0} x qFull x ContourChargeMultiplier (NTNU 2A-05 sec. 6.24, Table 6.2)"
                    : "Applied average = sum(ChargeKg)/sum(charged length) for row-nearest-contour holes; NTNU UL = 0.3*lh, full cartridge-column charge at qFull*ContourChargeMultiplier",
                SrcNtnu42);

            string ntnuContourFormula = IsBulk(input.ProductFor(ChargeZone.Contour)) && mode != ContourChargingMode.Nepal25mmPractice
                ? "Applied average = sum(ChargeKg)/sum(charged length) for contour holes; NTNU UL = 0.3*lh, bulk product: smooth-blasting concentration q = 90*d^2 x ContourChargeMultiplier (the 0.35*qFull term is for decoupled cartridge strings only; primer not included)"
                : mode switch
            {
                ContourChargingMode.SmoothBlasting =>
                    "Applied average = sum(ChargeKg)/sum(charged length) for contour holes; NTNU UL = 0.3*lh, smooth-blasting decoupled charge q = max(90*d^2, 0.35*qFull)*ContourChargeMultiplier",
                ContourChargingMode.Nepal25mmPractice =>
                    "Applied average = sum(ChargeKg)/sum(charged length) for contour holes; NTNU UL = 0.3*lh, Nepal 25 mm cartridge practice q = 0.38*ContourChargeMultiplier",
                _ => "Applied average = sum(ChargeKg)/sum(charged length) for contour holes; NTNU UL = 0.3*lh, tube (smooth-blasting decoupled) charge q = max(90*d^2, 0.35*qFull)*ContourChargeMultiplier per NTNU 2A-05 Table 6.1 contour tube charges - not a full cartridge column"
            };
            string ntnuContourSource = mode == ContourChargingMode.DoedPractice
                ? $"{SrcNtnu42}; contour tube-charge concentration formula from {SrcPHL}"
                : SrcNtnu42;
            TraceApplied(trace, "Contour charging", holes.Where(h => h.Group == HoleGroupType.Contour), ntnuContourFormula, ntnuContourSource);
            trace.Add(new("Contour charging mode", (double)mode, "-",
                $"{ModeLabel(input.ContourChargingMode, mode)} (DesignInput.ContourChargingMode); NTNU path reuses this mode's q concentration under a 0.3*lh uncharged length, per sec. 4.2",
                "Owner/engineer selection - see FABLE5 F4"));
            TraceNtnuStemmingAuthority(holes, trace);
            return;
        }

        TraceApplied(trace, "Lifter charging", holes.Where(h => h.Group == HoleGroupType.Lifter),
            "Applied average = sum(ChargeKg)/sum(charged length) for lifter holes after DoED bottom qf/L3, column qf, stemming 0.2B",
            Source);
        TraceApplied(trace, "Stoping charging", holes.Where(h => IsStopingZone(h)),
            "Applied average = sum(ChargeKg)/sum(charged length) for stoping/auxiliary holes after DoED bottom qf/L3, column 0.5*qf, stemming 0.5B",
            Source);
        TraceApplied(trace, "Wall row charging", holes.Where(h => h.Group == HoleGroupType.Auxiliary && h.Remarks.Contains("second contour", StringComparison.OrdinalIgnoreCase)),
            "Applied average = sum(ChargeKg)/sum(charged length) for row-nearest-contour holes after DoED bottom qf/L6, column 0.4*qf, stemming 0.5B",
            Source);

        string contourFormula = mode switch
        {
            ContourChargingMode.SmoothBlasting =>
                "Applied average = sum(ChargeKg)/sum(charged length) for contour holes; smooth-blasting full-column decoupled charge q = max(90*d^2, 0.35*qFull), stemming 10*d, bottom primer only",
            ContourChargingMode.Nepal25mmPractice =>
                "Applied average = sum(ChargeKg)/sum(charged length) for contour holes; Nepal 25 mm cartridge practice, full-column charge, stemming 10*d",
            _ => "Applied average = sum(ChargeKg)/sum(charged length) for contour holes after DoED bottom qf/L6, column 0.36*qf, stemming 0.5B"
        };
        string contourSource = mode switch
        {
            ContourChargingMode.SmoothBlasting => SrcPHL,
            ContourChargingMode.Nepal25mmPractice => SrcNepal25,
            _ => Source
        };
        TraceApplied(trace, "Contour charging", holes.Where(h => h.Group == HoleGroupType.Contour), contourFormula, contourSource);
        trace.Add(new("Contour charging mode", (double)mode, "-",
            $"{ModeLabel(input.ContourChargingMode, mode)} (DesignInput.ContourChargingMode)",
            "Owner/engineer selection - see FABLE5 F4"));
        TraceStemmingAuthority(input, mode, holes, burdens, trace);
    }

    /// <summary>Auto -> SmoothBlasting on every design path (owner decision 2026-12: the DoED contour
    /// column 0.36*qf + bottom qf/L6 is 2-3x heavier than smooth-blasting practice; Persson, Holmberg
    /// and Lee 1994 ch. 19, q = max(90*d^2, 0.35*qFull)). Explicit selections are honoured.</summary>
    internal static ContourChargingMode ResolveContourMode(ContourChargingMode selected) =>
        selected != ContourChargingMode.Auto ? selected : ContourChargingMode.SmoothBlasting;

    private static string ModeLabel(ContourChargingMode selected, ContourChargingMode used) =>
        selected == ContourChargingMode.Auto
            ? $"Auto -> {used} (smooth blasting: Persson, Holmberg & Lee 1994 ch. 19, q = max(90*d^2, 0.35*qFull) decoupled string)"
            : $"{used} selected";

    private static bool IsStopingZone(BlastHole hole) =>
        hole.Group == HoleGroupType.Stoping ||
        (hole.Group == HoleGroupType.Auxiliary && !hole.Remarks.Contains("second contour", StringComparison.OrdinalIgnoreCase));

    private static void ApplyCutCharge(DesignInput input, BlastHole hole, double qCut, double cartridgeMass)
    {
        double q = qCut * Math.Max(0, input.CutChargeMultiplier);
        double chargeable = Math.Max(0, hole.Length - hole.StemLength);
        hole.BottomChargeLength = Math.Round(chargeable, 2);
        hole.ColumnChargeLength = 0;
        hole.BottomChargeKg = Math.Round(q * chargeable, 2);
        hole.ColumnChargeKg = 0;
        FinalizeHole(hole, cartridgeMass);
    }

    /// <summary>Smooth-blasting / Nepal 25 mm contour charging: a single decoupled full-column
    /// string charge (bottom primer only, no separate bottom concentration bump), per PHL ch.19.</summary>
    private static void ApplyAlternativeContourCharge(DesignInput input, ContourChargingMode mode, BlastHole hole, double d, double qFull, double cartridgeMass)
    {
        double q = mode switch
        {
            ContourChargingMode.SmoothBlasting => Math.Max(90.0 * d * d, 0.35 * qFull),
            ContourChargingMode.Nepal25mmPractice => 0.38,
            _ => qFull
        };
        q *= Math.Max(0, input.ContourChargeMultiplier);
        double stem = Math.Max(0.1, 10.0 * d);
        double chargeable = Math.Max(0, hole.Length - stem);

        hole.StemLength = Math.Round(stem, 2);
        hole.BottomChargeLength = 0;
        hole.ColumnChargeLength = Math.Round(chargeable, 2);
        hole.BottomChargeKg = 0;
        hole.ColumnChargeKg = Math.Round(q * chargeable, 2);
        FinalizeHole(hole, cartridgeMass);
    }

    /// <summary>NTNU 2A-05 sec. 4.2 per-zone charging (NTNU path only): uncharged length UL as a
    /// fraction of drilled length lh (0.1 for invert/lifter, 0.3 for stoping/easers/wall/contour),
    /// then the remaining charged length is loaded as a single full cartridge-column charge (no
    /// separate DoED bottom-concentration bump) - matching the PDF p.64 Table 6.1 worked example,
    /// where every zone is fully loaded with cartridges (tube charges for contour). The charge is
    /// recorded in ColumnChargeLength/ColumnChargeKg (BottomCharge fields are left at 0) so the
    /// single charged length per hole stays unambiguous; ChargeKg/cartridge counts are unaffected.</summary>
    private static void ApplyNtnuZoneCharge(DesignInput input, ContourChargingMode mode, BlastHole hole, double d, double qFull, double cartridgeMass, bool bulk)
    {
        bool isContour = hole.Group == HoleGroupType.Contour;
        bool isLifter = hole.Group == HoleGroupType.Lifter;
        bool isWall = hole.Group == HoleGroupType.Auxiliary &&
            hole.Remarks.Contains("second contour", StringComparison.OrdinalIgnoreCase);

        // ENG-27 steps 1-2: with a bulk product (ANFO, bulk emulsion) the hole is fully coupled, so
        // the contour takes the smooth-blasting concentration 90*d^2 alone (the 0.35*qFull term
        // describes a decoupled cartridge string) and the row nearest the contour is loaded to
        // 60 % of the normal concentration (NTNU 2A-05 sec. 6.24, Table 6.2).
        double ulFraction = isLifter ? 0.1 : 0.3;
        double q = isContour ? (bulk && mode != ContourChargingMode.Nepal25mmPractice ? 90.0 * d * d : NtnuContourQ(mode, d, qFull))
            : isWall && bulk ? qFull * BulkRowNearestChargeFraction
            : qFull;
        double multiplier = (isContour || isWall) ? Math.Max(0, input.ContourChargeMultiplier)
            : isLifter ? Math.Max(0, input.LifterChargeMultiplier)
            : Math.Max(0, input.StopingChargeMultiplier);

        double stem = Math.Max(0, ulFraction * hole.Length);
        double chargeable = Math.Max(0, hole.Length - stem);
        double charge = q * multiplier;

        hole.StemLength = Math.Round(stem, 2);
        hole.BottomChargeLength = 0;
        hole.ColumnChargeLength = Math.Round(chargeable, 2);
        hole.BottomChargeKg = 0;
        hole.ColumnChargeKg = Math.Round(charge * chargeable, 2);
        FinalizeHole(hole, cartridgeMass);
    }

    /// <summary>ENG-27: share of the normal charge concentration loaded in the row nearest the
    /// contour when the product is bulk (NTNU 2A-05 sec. 6.24: 40-60 %; Table 6.2: 6.26 against
    /// 10.26 kg per hole = 0.61).</summary>
    internal const double BulkRowNearestChargeFraction = 0.6;

    internal static bool IsBulk(ExplosiveProduct explosive) =>
        explosive.ExplosiveType is ExplosiveType.ANFO or ExplosiveType.BulkEmulsion;

    /// <summary>Reuses the existing contour-charging-mode concentration rather than the DoED Roof
    /// bottom/column rule, per the NTNU task brief. NTNU 2A-05 Table 6.1 charges contour with 22 mm
    /// tube (smooth-blasting decoupled) charges, not full-column cartridges - so the DoedPractice
    /// default on the NTNU path also resolves to the smooth-blasting formula (~0.41 kg/m at 48 mm,
    /// matching the 1.45 kg/hole / 0.7*3.65 m tube charge in the worked example), not qFull. An
    /// explicit user choice of SmoothBlasting or Nepal25mmPractice is left as-is.</summary>
    private static double NtnuContourQ(ContourChargingMode mode, double d, double qFull) => mode switch
    {
        ContourChargingMode.SmoothBlasting => Math.Max(90.0 * d * d, 0.35 * qFull),
        ContourChargingMode.Nepal25mmPractice => 0.38,
        _ => Math.Max(90.0 * d * d, 0.35 * qFull)
    };

    private static void TraceNtnuStemmingAuthority(IEnumerable<BlastHole> holes, List<DesignTraceEntry> trace)
    {
        trace.RemoveAll(t => t.Item.Contains("stemming authority", StringComparison.OrdinalIgnoreCase));
        trace.Add(new("Non-cut stemming authority", 1, "-",
            "NTNU UL mode applied by hole type: invert/lifter UL = 0.1*lh, stoping/easers/wall = 0.3*lh",
            SrcNtnu42));
        trace.Add(new("Contour stemming authority", holes.Any(h => h.Group == HoleGroupType.Contour) ? 1 : 0, "-",
            "NTNU contour UL = 0.3*lh",
            SrcNtnu42));
    }

    private static void ApplyRule(DesignInput input, BlastHole hole, ChargeRule rule, double qFull, double cartridgeMass,
        double qBottomFull, double bottomCartridgeMass)
    {
        double multiplier = hole.Group switch
        {
            HoleGroupType.Lifter => Math.Max(0, input.LifterChargeMultiplier),
            HoleGroupType.Contour => Math.Max(0, input.ContourChargeMultiplier),
            HoleGroupType.Auxiliary when rule.HoleType == "Wall" => Math.Max(0, input.ContourChargeMultiplier),
            _ => Math.Max(0, input.StopingChargeMultiplier)
        };

        double stem = Math.Max(0, rule.StemmingFactor * Math.Max(0.05, rule.BurdenM));
        double chargeable = Math.Max(0, hole.Length - stem);
        double bottomLen = Math.Min(chargeable, hole.Length * rule.BottomLengthFactor);
        double columnLen = Math.Max(0, chargeable - bottomLen);
        double q = qFull * multiplier;

        hole.StemLength = Math.Round(stem, 2);
        hole.BottomChargeLength = Math.Round(bottomLen, 2);
        hole.ColumnChargeLength = Math.Round(columnLen, 2);
        // ENG-23: a zone bottom product supplies the bottom charge's linear charge and cartridge mass.
        double qBottom = qBottomFull * multiplier;
        hole.BottomChargeKg = Math.Round(qBottom * rule.BottomConcentrationFactor * bottomLen, 2);
        hole.ColumnChargeKg = Math.Round(q * rule.ColumnConcentrationFactor * columnLen, 2);
        FinalizeHole(hole, cartridgeMass, bottomCartridgeMass);
    }

    private static ChargeRule RuleFor(BlastHole hole, ZoneChargeBurdens burdens)
    {
        if (hole.Group == HoleGroupType.Lifter)
        {
            DoedHoleTypeChargeRule rule = FindRule("Lifter");
            return From(rule, burdens.Lifter);
        }

        if (hole.Group == HoleGroupType.Contour)
        {
            DoedHoleTypeChargeRule rule = FindRule("Roof");
            return From(rule, burdens.Contour);
        }

        if (hole.Group == HoleGroupType.Auxiliary &&
            hole.Remarks.Contains("second contour", StringComparison.OrdinalIgnoreCase))
        {
            DoedHoleTypeChargeRule rule = FindRule("Wall");
            return From(rule, burdens.Wall);
        }

        DoedHoleTypeChargeRule horizontal = FindRule("Horizontal");
        return From(horizontal, burdens.Stoping);
    }

    private static DoedHoleTypeChargeRule FindRule(string holeType) =>
        DoedLinearChargeCatalog.HoleTypeRules.First(r => r.HoleType.Equals(holeType, StringComparison.OrdinalIgnoreCase));

    private static ChargeRule From(DoedHoleTypeChargeRule rule, double burden) =>
        new(rule.HoleType, Math.Max(0.05, burden), rule.BottomChargeLengthFactor,
            rule.BottomChargeConcentrationFactor, rule.ColumnChargeConcentrationFactor, rule.StemmingFactor);

    private static void ClearCharge(BlastHole hole)
    {
        hole.StemLength = 0;
        hole.BottomChargeLength = 0;
        hole.ColumnChargeLength = 0;
        hole.BottomChargeKg = 0;
        hole.ColumnChargeKg = 0;
        hole.ChargeKg = 0;
        hole.BottomCartridgeCount = 0;
        hole.ColumnCartridgeCount = 0;
    }

    private static void FinalizeHole(BlastHole hole, double cartridgeMass, double? bottomCartridgeMass = null)
    {
        double bottomMass = bottomCartridgeMass ?? cartridgeMass;
        hole.ChargeKg = Math.Round(hole.BottomChargeKg + hole.ColumnChargeKg, 2);
        hole.BottomCartridgeCount = bottomMass > 0 ? Math.Round(hole.BottomChargeKg / bottomMass, 1) : 0;
        hole.ColumnCartridgeCount = cartridgeMass > 0 ? Math.Round(hole.ColumnChargeKg / cartridgeMass, 1) : 0;
    }

    private const string SrcZonePlan = "Engineer selection (ZoneChargingPlan)";

    /// <summary>ENG-23: one trace item per zone whose product or bottom product differs from the main
    /// explosive. Nothing is traced for an empty plan, so existing traces are unchanged.</summary>
    private static void TraceZoneProducts(DesignInput input, ContourChargingMode mode, bool ntnuZoneCharging, List<DesignTraceEntry> trace)
    {
        if (!input.HasZonePlan()) return;
        foreach (ChargeZone zone in Enum.GetValues<ChargeZone>())
        {
            ZoneCharging? entry = input.ZoneChargingPlan.FirstOrDefault(z => z.Zone == zone);
            if (entry == null || (entry.Product == null && entry.BottomProduct == null)) continue;
            ExplosiveProduct p = input.ProductFor(zone);
            string bottom = entry.BottomProduct == null ? "" :
                FormattableString.Invariant($"; bottom product {entry.BottomProduct.Manufacturer} {entry.BottomProduct.ProductName} ({entry.BottomProduct.CartridgeDiameter:0.#} mm cartridge)");
            trace.Add(new($"Zone product: {zone}", Math.Round(PatternLayoutUtil.LinearCharge(p), 3), "kg/m",
                FormattableString.Invariant($"{zone} zone loaded with {p.Manufacturer} {p.ProductName} ({p.CartridgeDiameter:0.#} mm cartridge), linear charge = density*pi*dc^2/4{bottom}"),
                string.IsNullOrWhiteSpace(p.DatasheetReference) ? SrcZonePlan : p.DatasheetReference));

            bool bottomUsed = !ntnuZoneCharging && zone != ChargeZone.Cut &&
                (zone != ChargeZone.Contour || mode == ContourChargingMode.DoedPractice);
            if (entry.BottomProduct != null && !bottomUsed)
            {
                trace.Add(new($"Zone bottom product not applied: {zone}", Math.Round(PatternLayoutUtil.LinearCharge(entry.BottomProduct), 3), "kg/m",
                    zone == ChargeZone.Cut ? "The cut is charged as a single column charge; the bottom product is not used"
                    : ntnuZoneCharging ? "The NTNU path charges each zone as a single column charge (2A-05 sec. 4.2); the bottom product is not used"
                    : "The smooth-blasting / Nepal 25 mm contour charge is a single string charge; the bottom product is not used",
                    SrcZonePlan));
            }
        }
    }

    private static double CartridgeMass(ExplosiveProduct explosive)
    {
        if (explosive.CartridgeMass > 0) return explosive.CartridgeMass;
        double length = explosive.CartridgeLength > 0 ? explosive.CartridgeLength : 250;
        return explosive.Density * Math.PI * Math.Pow(explosive.CartridgeDiameter / 1000.0, 2) / 4.0 * length / 1000.0;
    }

    /// <summary>Traces the ACTUAL applied average linear charge for a zone, computed from the
    /// already-charged holes - never a pre-charge target - so trace and pattern cannot disagree.</summary>
    private static void TraceApplied(List<DesignTraceEntry> trace, string item, IEnumerable<BlastHole> zoneHoles, string formula, string source)
    {
        List<BlastHole> list = [.. zoneHoles.Where(h => !h.IsEmpty)];
        if (list.Count == 0) return;
        double totalKg = list.Sum(h => h.ChargeKg);
        double totalLen = list.Sum(h => h.BottomChargeLength + h.ColumnChargeLength);
        double avg = totalLen > 1e-9 ? totalKg / totalLen : 0;
        trace.RemoveAll(t => t.Item.Equals(item, StringComparison.OrdinalIgnoreCase));
        trace.Add(new(item, Math.Round(avg, 3), "kg/m", formula, source));
    }

    private static void TraceStemmingAuthority(DesignInput input, ContourChargingMode mode, IEnumerable<BlastHole> holes,
        ZoneChargeBurdens burdens, List<DesignTraceEntry> trace)
    {
        trace.RemoveAll(t => t.Item.Contains("stemming authority", StringComparison.OrdinalIgnoreCase));
        trace.Add(new("Non-cut stemming authority", 1, "-",
            $"DoED burden-based mode applied by hole type: lifter=0.2*B ({0.2 * burdens.Lifter:F2} m), stoping=0.5*B ({0.5 * burdens.Stoping:F2} m), wall=0.5*B ({0.5 * burdens.Wall:F2} m)",
            Source));
        string contourRule = mode == ContourChargingMode.DoedPractice
            ? $"DoED roof stem = 0.5*B = {0.5 * burdens.Contour:F2} m"
            : $"{mode} contour stem = 10*d = {10.0 * input.HoleDiameter / 1000.0:F2} m";
        trace.Add(new("Contour stemming authority", holes.Any(h => h.Group == HoleGroupType.Contour) ? 1 : 0, "-",
            contourRule, mode == ContourChargingMode.DoedPractice ? Source : SrcPHL));
    }

    private sealed record ChargeRule(
        string HoleType,
        double BurdenM,
        double BottomLengthFactor,
        double BottomConcentrationFactor,
        double ColumnConcentrationFactor,
        double StemmingFactor);
}
