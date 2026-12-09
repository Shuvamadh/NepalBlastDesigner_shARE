using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Engine;

public static class RockMassCalculator
{
    public static double ComputeQValue(double rqd, double jn, double jr, double ja, double jw, double srf)
    {
        if (jn <= 0 || ja <= 0 || srf <= 0) return 0;
        return (rqd / jn) * (jr / ja) * (jw / srf);
    }

    public static string ClassifyQ(double q) => q switch
    {
        < 0.01 => "Exceptionally Poor",
        < 0.1 => "Extremely Poor",
        < 1 => "Very Poor",
        < 4 => "Poor",
        < 10 => "Fair",
        < 40 => "Good",
        < 100 => "Very Good",
        < 400 => "Extremely Good",
        _ => "Exceptionally Good"
    };

    // ComputeGsiFromRmr76 / ComputeHoekBrownMb removed with S9 (b) (2026-08-24): both were
    // uncalled, and GSI is retired as an input. Re-add a cited Hoek-Brown helper here if a
    // future feature needs mb/s/a - it was dead code, not a load-bearing calculation.

    public static double ComputeBlastabilityIndex(DesignInput input)
    {
        double rockMassDescription = input.RMR >= 60 ? 10 : input.RMR >= 40 ? 20 : 30;
        double jointPlaneSpacing = input.JointSpacing >= 1.0 ? 10 : input.JointSpacing >= 0.3 ? 20 : 30;
        double jointPlaneOrientation = input.IsFoliated ? 30 : 15;
        double specificGravityInfluence = 25;
        double hardness = Math.Clamp(input.ProtodyakonovF * 3, 5, 40);
        return 0.5 * (rockMassDescription + jointPlaneSpacing + jointPlaneOrientation + specificGravityInfluence + hardness);
    }
}
