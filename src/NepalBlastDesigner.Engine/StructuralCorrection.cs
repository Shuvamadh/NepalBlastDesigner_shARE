using System.Globalization;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Engine;

/// <summary>
/// ENG-35 (owner decision 2026-12-07): the structural correction factors that
/// <see cref="GeologyNormalizer"/> derives from the dominant joint/foliation orientation against
/// the drive are applied to the design, not only reported. Cut, stoping and contour charge factors
/// scale the charging multipliers, the round-length factor shortens the planned round, and the
/// contour spacing factor tightens the contour spacing (in each method engine).
///
/// The orientation class follows the Bieniawski (1989) RMR89 joint-orientation
/// classes (<see cref="StructuralOrientationAnalyzer"/>); the direction of each factor is from
/// the cited blasting literature but its magnitude is an engineering approximation pending site
/// calibration. Every applied factor is written to the Method Trace with that label.
/// Lifter holes have no structural factor. No orientation mapped = no correction.
/// </summary>
public static class StructuralCorrection
{
    public const string Source =
        "Orientation class: Bieniawski (1989) RMR89 (DoED Nepal Table 3-8 reproduces it); factor direction from NTNU 2A-05, Langefors & Kihlstrom, Konya, Chakraborty et al. 1994; magnitude is an engineering approximation - confirm with field results";

    public static StructuralBlastAdjustment Resolve(DesignInput input) => GeologyNormalizer.Normalize(input).StructuralAdjustment;

    /// <summary>Contour spacing factor for the method engines (1.0 when no correction applies).</summary>
    public static double ContourSpacingFactor(DesignInput input) => Sanitize(Resolve(input).ContourSpacingFactor);

    /// <summary>Applies the charge and round-length factors to the engine's working copy of the
    /// input (never the caller's) and returns the trace entries that record them.</summary>
    public static List<DesignTraceEntry> ApplyToWorkingInput(DesignInput working)
    {
        List<DesignTraceEntry> trace = [];
        GeologyDesignBasis basis = GeologyNormalizer.Normalize(working);
        DiscontinuitySet? set = basis.DiscontinuitySets.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s.OrientationResult.StrikeRelationToTunnel));
        if (set is null) return trace;

        StructuralOrientationResult o = set.OrientationResult;
        StructuralBlastAdjustment a = basis.StructuralAdjustment;
        string relation = string.Format(CultureInfo.InvariantCulture,
            "dominant {0} DD {1:0}/DA {2:0}: strike {3} to the drive ({4:0} deg), {5} dip; RMR89 orientation {6} ({7})",
            set.SetType, set.DipDirectionDeg, set.DipAngleDeg, o.StrikeRelationToTunnel, o.StrikeTunnelAngleDeg, o.DipClass, o.OrientationClass, o.RmrOrientationAdjustment);

        void Factor(string what, double factor, Action<double> apply, string target)
        {
            factor = Sanitize(factor);
            if (Math.Abs(factor - 1.0) < 1e-9) return;
            apply(factor);
            trace.Add(new($"Structural {what} factor (applied)", Math.Round(factor, 3), "x", $"{target} x {factor:0.00}; {relation}", Source));
        }

        trace.Add(new("Structural orientation class (RMR89, Bieniawski 1989)", o.RmrOrientationAdjustment, "RMR points", $"{o.OrientationClass}; {relation}", Source));
        Factor("cut charge", a.CutChargeFactor, f => working.CutChargeMultiplier *= f, "cut charge multiplier");
        Factor("stoping charge", a.StopingChargeFactor, f => working.StopingChargeMultiplier *= f, "stoping and easer charge multiplier");
        Factor("contour charge", a.ContourChargeFactor, f => working.ContourChargeMultiplier *= f, "contour and wall charge multiplier");
        double requested = working.Advance;
        Factor("round length", a.RoundLengthFactor, f => working.Advance = Math.Round(working.Advance * f, 3),
            string.Format(CultureInfo.InvariantCulture, "planned advance {0:0.00} m -> {1:0.00} m", requested, requested * Sanitize(a.RoundLengthFactor)));

        if (trace.Count == 1 && Math.Abs(ContourSpacingFactorOf(a) - 1.0) < 1e-9)
            trace.Add(new("Structural correction (none applies)", 1.0, "x", $"{relation}; no charge, spacing or round-length change for this orientation", Source));
        return trace;
    }

    private static double ContourSpacingFactorOf(StructuralBlastAdjustment a) => Sanitize(a.ContourSpacingFactor);

    // Guard against a corrupt factor; the analyser only produces values between 0.9 and 1.05.
    private static double Sanitize(double factor) => double.IsFinite(factor) && factor > 0.5 && factor < 1.5 ? factor : 1.0;
}
