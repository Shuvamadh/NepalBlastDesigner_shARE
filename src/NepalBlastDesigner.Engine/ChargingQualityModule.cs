using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Engine;

/// <summary>
/// Non-blocking QA checks for the applied charging schedule.
/// The module does not change charges; it exposes deviations from DoED Nepal table guidance.
/// </summary>
internal static class ChargingQualityModule
{
    private const string Source = DoedLinearChargeCatalog.Citation;

    internal static void Apply(BlastDesign design)
    {
        double burden = TraceValue(design, "Stoping burden B", 0);
        double spacing = TraceValue(design, "Stoping spacing S", 0);
        if (burden <= 0 || spacing <= 0) return;

        List<BlastHole> stoping = design.Pattern.Holes
            .Where(h => h.Group == HoleGroupType.Stoping && !h.IsEmpty && h.ChargeKg > 0)
            .ToList();
        if (stoping.Count == 0) return;

        double appliedQ = AppliedBottomLinearCharge(stoping);
        if (appliedQ <= 0) appliedQ = PatternLayoutUtil.LinearCharge(design.Input.ExplosiveSnapshot);

        // ENG-29 (2026-12-07): W105 is retired. DoED Table 3-27 (guideline p. 77) tabulates charge
        // concentration against "Max. burden (V)" and "Extension (B)" for burdens of 0.25-0.8 m. Its
        // layout and values follow Sandvik Rock Excavation Handbook Fig. 6.2.-5 ("minimum charge
        // concentration and maximum burden for different widths of the opening" - the cut squares,
        // p. 223), not stoping holes, so comparing stoping charge with it was wrong. The trace item
        // names are kept (MethodTrace is an API); no comparison and no warning are made.
        design.MethodTrace.Add(new("DoED Table 3-27 stoping charge check", Math.Round(appliedQ, 3), "kg/m",
            "Applied stoping bottom-charge concentration recorded only. DoED Table 3-27 is the cut-square chart " +
            "(max burden vs opening width, as Sandvik REH Fig. 6.2.-5), not a stoping table, so it is not compared (W105 retired, ENG-29)",
            Source + "; Sandvik Rock Excavation Handbook p. 223 Fig. 6.2.-5"));
        design.MethodTrace.Add(new("DoED Table 3-27 stoping charge deviation", 0, "-",
            "Not computed: Table 3-27 does not apply to stoping holes (ENG-29)", Source));
    }

    private static double AppliedBottomLinearCharge(IEnumerable<BlastHole> holes)
    {
        List<double> concentrations = holes
            .Where(h => h.BottomChargeLength > 0 && h.BottomChargeKg > 0)
            .Select(h => h.BottomChargeKg / h.BottomChargeLength)
            .Where(q => double.IsFinite(q) && q > 0)
            .ToList();
        return concentrations.Count == 0 ? 0 : concentrations.Average();
    }

    private static double TraceValue(BlastDesign design, string item, double fallback)
    {
        DesignTraceEntry? entry = design.MethodTrace.FirstOrDefault(t => t.Item.Equals(item, StringComparison.OrdinalIgnoreCase));
        return entry is null ? fallback : entry.Value;
    }
}
