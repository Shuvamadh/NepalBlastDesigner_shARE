using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.Engine;

/// <summary>
/// ENG-26: read-only validity guards for the NTNU parallel cut. Measures the finished hole list
/// (charged cut holes against the uncharged relief holes) and adds trace entries plus warnings
/// W119/W120. It never moves a hole and never changes a charge or a count.
/// </summary>
internal static class CutValidityModule
{
    internal const string OuterSideTraceItem = "Cut: outer quadrangle side built";
    private const string NtnuSource = "NTNU 2A-05 (1995) Table 3.1; Zare & Bruland 2006 Table 1";

    internal static void Apply(BlastDesign design)
    {
        List<BlastHole> cut = [.. design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut && !h.IsEmpty)];
        List<BlastHole> relief = [.. design.Pattern.Holes.Where(h => h.IsEmpty)];
        if (cut.Count == 0 || relief.Count == 0) return;
        CultureInfo ic = CultureInfo.InvariantCulture;
        DesignInput input = design.Input;

        double a = double.MaxValue;
        BlastHole? nearCut = null, nearRelief = null;
        foreach (BlastHole c in cut)
        {
            foreach (BlastHole r in relief)
            {
                double dist = Math.Sqrt((c.X - r.X) * (c.X - r.X) + (c.Y - r.Y) * (c.Y - r.Y));
                if (dist < a) { a = dist; nearCut = c; nearRelief = r; }
            }
        }
        if (nearCut is null || nearRelief is null) return;

        double dg = nearRelief.Diameter / 1000.0;
        double d = nearCut.Diameter / 1000.0;
        if (dg <= 0) return;
        double bridge = a - dg / 2.0 - d / 2.0;
        double aDg = a / dg;
        double aMinDg = nearCut.Diameter <= 52.0 ? 1.5 : 2.0;
        double drilledLength = cut.Max(h => h.Length);
        double ep = Math.Max(0, input.AngularDeviationMPerM) * drilledLength + Math.Max(0, input.CollaringErrorM);

        design.MethodTrace.Add(new("Cut: nearest charged-to-relief distance", Math.Round(a, 3), "m",
            $"a_min = min centre distance charged cut hole to relief hole = {aDg.ToString("0.00", ic)} dg; NTNU minimum {aMinDg.ToString("0.0", ic)} dg", NtnuSource));
        design.MethodTrace.Add(new("Cut: nearest charged-to-relief distance (in relief diameters)", Math.Round(aDg, 2), "dg",
            $"a_min / dg, dg = {dg.ToString("0.000", ic)} m; NTNU minimum {aMinDg.ToString("0.0", ic)} dg", NtnuSource));
        design.MethodTrace.Add(new("Cut: minimum rock bridge", Math.Round(bridge, 3), "m",
            "bridge = a - dg/2 - d/2 (edge to edge at the collar)",
            "geometry; Sandvik Rock Excavation Handbook p. 222 (first square: risk that the holes meet)"));
        design.MethodTrace.Add(new("Cut: drilling deviation at hole bottom E_p", Math.Round(ep, 3), "m",
            "E_p = AngularDeviationMPerM x L + CollaringErrorM",
            "Jimeno et al. 1995 ch. 22 (drilling deviation in the cut); input values"));

        string pair = $"{nearCut.HoleId} and relief hole {nearRelief.HoleId}";
        string values = $"centre distance a = {a.ToString("0.000", ic)} m = {aDg.ToString("0.00", ic)} dg (dg = {dg.ToString("0.000", ic)} m), " +
            $"rock bridge {(bridge * 1000).ToString("0", ic)} mm, drilling deviation E_p {(ep * 1000).ToString("0", ic)} mm, NTNU Table 3.1 minimum {aMinDg.ToString("0.0", ic)} dg";
        const string w119Recommendation = "Improve drilling accuracy (angular deviation, collaring), shorten the round, or use more or larger relief holes.";
        if (bridge <= 0)
        {
            design.Warnings.Add(new("W119", WarningSeverity.Error,
                $"Cut hole {pair} intersect at the collar: {values}.", w119Recommendation));
        }
        else if (bridge < ep || aDg < aMinDg)
        {
            design.Warnings.Add(new("W119", WarningSeverity.Warning,
                $"Cut hole {pair} are too close: {values}.", w119Recommendation));
        }

        // W120 fires on the hole count alone. The ticket's second condition ("expansion stopped on the
        // degenerate rule before the side reached min(sqrt(L), compact cap)") was measured on 2026-11-14 to
        // fire on sound 12-hole cuts whose fourth quadrangle is omitted (side 1.05-1.07 m against 1.27 m),
        // i.e. on the default round. It is therefore traced for ENG-19, not raised as an error.
        bool tooFew = cut.Count < 8 && design.FaceArea > 10.0;
        DesignTraceEntry? sideTrace = design.MethodTrace.FirstOrDefault(t => t.Item == OuterSideTraceItem);
        double lastSide = sideTrace?.Value ?? 0;
        double maxCutSide = (TunnelSectionCatalog.Build(input).Width <= 7.0 ? 0.90 : 1.10) * Math.Sqrt(2.0);
        double sideLimit = Math.Min(Math.Sqrt(Math.Max(0.1, drilledLength)), maxCutSide);
        design.MethodTrace.Add(new("Cut: opening side limit", Math.Round(sideLimit, 3), "m",
            "limit = min(sqrt(L), compact cap radius x sqrt(2)); compared with \"Cut: outer quadrangle side built\" (information only)",
            "Jimeno et al. 1995 ch. 22 (expansion to sqrt(L)); compact cap as in BuildParallelCut"));
        if (tooFew)
        {
            design.Warnings.Add(new("W120", WarningSeverity.Error,
                $"The cut has only {cut.Count} charged holes on a {design.FaceArea.ToString("0.0", ic)} m2 face (outer quadrangle side {lastSide.ToString("0.00", ic)} m, expansion limit {sideLimit.ToString("0.00", ic)} m) and cannot open the round.",
                "Increase relief-hole count or diameter, or reduce the round length; a cut this small cannot open the round."));
        }
    }
}
