using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Engine;

/// <summary>
/// Adds non-blocking pattern-quality audit results to every computed design.
/// This is a transparency layer only; it never changes hole positions, charges or delays.
/// </summary>
internal static class PatternQualityModule
{
    private static readonly string Source = $"{Branding.ShortName} pattern layout invariants; AGENTS.md domain rules";

    internal static void Apply(BlastDesign design)
    {
        PatternQualityReport report = PatternQualityAnalyzer.Analyze(design);
        AddTrace(design, report);

        if (!report.IsAcceptable)
        {
            design.Warnings.Add(new("W109", WarningSeverity.Warning,
                $"Pattern quality audit found {report.Issues.Count} issue(s): {string.Join("; ", report.Issues)}",
                "Review the generated pattern before issuing drawings. This advisory does not block compute."));
        }
    }

    private static void AddTrace(BlastDesign design, PatternQualityReport report)
    {
        design.MethodTrace.Add(new("Pattern quality total holes", report.TotalHoles, "holes",
            "Count of all generated blast holes in the computed pattern", Source));
        design.MethodTrace.Add(new("Pattern quality charged holes", report.ChargedHoles, "holes",
            "Count of non-empty holes with positive charge", Source));
        design.MethodTrace.Add(new("Pattern quality delay group count", report.DelayGroupCount, "delay groups",
            "Count of charged-hole groups sharing the same delay time", Source));
        design.MethodTrace.Add(new("Pattern quality max delay-group charge", report.MaxDelayGroupChargeKg, "kg",
            "Maximum summed explosive charge among holes sharing the same delay time", Source));
        design.MethodTrace.Add(new("Pattern quality stoping cut-footprint intrusions", report.StopingCutFootprintIntrusionCount, "holes",
            "Count of stoping holes inside the cut/relief/easer development footprint plus burden-based clearance margin", Source));
        design.MethodTrace.Add(new("Pattern quality max mirror error", report.MaxMirrorErrorM, "m",
            "For every off-centre hole, nearest same-group counterpart distance to mirrored coordinate (-x,y)", Source));
        design.MethodTrace.Add(new("Pattern quality contour nearest-neighbour gap", report.MaxContourGapM, "m",
            "Maximum nearest-neighbour distance among contour holes; excludes the deliberate floor opening", Source));
        design.MethodTrace.Add(new("Pattern quality lifter span ratio", report.LifterFloorSpanRatio, "-",
            "Horizontal lifter-hole span divided by section floor width", Source));
        design.MethodTrace.Add(new("Pattern quality max interior coverage gap", report.MaxInteriorCoverageGapM, "m",
            "Maximum sampled distance from a production-zone interior point to the nearest charged hole, excluding contour buffer, lifter band and cut footprint", Source));
        design.MethodTrace.Add(new("Pattern quality interior coverage ratio", report.InteriorCoverageRatio, "-",
            "Max interior coverage gap divided by max(stoping burden B, stoping spacing S); target <= 1.30", Source));
        design.MethodTrace.Add(new("Pattern quality stoping row count", report.StopingRowCount, "rows",
            "Number of stoping-hole rows with at least two holes", Source));
        design.MethodTrace.Add(new("Pattern quality min stoping row pitch", report.MinStopingRowPitchM, "m",
            "Minimum vertical pitch between adjacent stoping rows", Source));
        design.MethodTrace.Add(new("Pattern quality max stoping row pitch", report.MaxStopingRowPitchM, "m",
            "Maximum vertical pitch between adjacent stoping rows", Source));
        design.MethodTrace.Add(new("Pattern quality min stoping in-row spacing ratio", report.MinStopingInRowSpacingRatio, "-",
            "Minimum adjacent spacing in stoping rows divided by target stoping spacing S; deliberate cut openings are ignored", Source));
        design.MethodTrace.Add(new("Pattern quality max stoping in-row spacing ratio", report.MaxStopingInRowSpacingRatio, "-",
            "Maximum adjacent spacing in stoping rows divided by target stoping spacing S; deliberate cut openings are ignored", Source));
        design.MethodTrace.Add(new("Pattern quality max stoping in-row spacing spread", report.MaxStopingInRowSpacingSpread, "-",
            "Largest max/min adjacent-gap spread within any continuous stoping row segment outside the cut opening", Source));
        design.MethodTrace.Add(new("Pattern quality issue count", report.Issues.Count, "issues",
            "Number of advisory layout quality issues found after compute", Source));
    }
}
