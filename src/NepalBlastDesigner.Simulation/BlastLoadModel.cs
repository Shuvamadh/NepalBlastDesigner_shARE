namespace NepalBlastDesigner.Simulation;

/// <summary>
/// Borehole-wall pressure model used instead of an explosive ALE model. Every relation is a
/// published textbook formula or is labelled an engineering approximation in the deck trace.
/// </summary>
public static class BlastLoadModel
{
    /// <summary>Adiabatic expansion exponent of the detonation gases for decoupled charges (Persson et al. 1994; Jimeno et al. 1995 use 1.2-1.4). Engineering approximation: single stage. Default of the user setting.</summary>
    public const double ExpansionGamma = 1.2;

    /// <summary>Detonation pressure, Pa: P_det = rho * D^2 / 4 (ideal detonation, gamma about 3; Persson, Holmberg and Lee 1994; Jimeno et al. 1995).</summary>
    public static double DetonationPressurePa(double densityKgM3, double vodMs) => densityKgM3 * vodMs * vodMs / 4.0;

    /// <summary>Borehole-wall pressure of a fully coupled charge, Pa: P_b = P_det / 2 (Persson et al. 1994; Jimeno et al. 1995, acoustic-impedance-matched approximation).</summary>
    public static double CoupledBoreholePressurePa(double densityKgM3, double vodMs) => 0.5 * DetonationPressurePa(densityKgM3, vodMs);

    /// <summary>Decoupling reduction (d_c/d_h)^(2*gamma): gas expands isentropically into the larger area (engineering approximation).</summary>
    public static double DecouplingFactor(double chargeDiameterMm, double holeDiameterMm, double gamma = ExpansionGamma)
    {
        if (holeDiameterMm <= 0 || chargeDiameterMm <= 0) return 1.0;
        double ratio = Math.Min(1.0, chargeDiameterMm / holeDiameterMm);
        return Math.Pow(ratio, 2.0 * gamma);
    }

    public static double BoreholePressurePa(double densityKgM3, double vodMs, double chargeDiameterMm, double holeDiameterMm, double gamma = ExpansionGamma) =>
        CoupledBoreholePressurePa(densityKgM3, vodMs) * DecouplingFactor(chargeDiameterMm, holeDiameterMm, gamma);

    /// <summary>Time of the pulse peak for rise/decay time constants (s): t* = ln(beta/alpha) / (beta - alpha).</summary>
    public static double PeakTimeS(double riseS, double decayS)
    {
        double alpha = 1.0 / decayS, beta = 1.0 / riseS;
        return Math.Log(beta / alpha) / (beta - alpha);
    }

    /// <summary>
    /// Duvall-type double-exponential pulse (Duvall 1953), normalised to 1.0 at its peak:
    /// p(t)/P_b = (exp(-alpha t) - exp(-beta t)) / (exp(-alpha t*) - exp(-beta t*)), alpha = 1/decay, beta = 1/rise.
    /// Returns 0 for t &lt;= 0.
    /// </summary>
    public static double NormalisedPulse(double tSinceInitiationS, double riseS, double decayS)
    {
        if (tSinceInitiationS <= 0) return 0;
        double alpha = 1.0 / decayS, beta = 1.0 / riseS;
        double ts = PeakTimeS(riseS, decayS);
        double peak = Math.Exp(-alpha * ts) - Math.Exp(-beta * ts);
        return (Math.Exp(-alpha * tSinceInitiationS) - Math.Exp(-beta * tSinceInitiationS)) / peak;
    }

    /// <summary>
    /// Piecewise-linear table of the pulse for the solver: (time since initiation s, normalised value).
    /// Dense around the rise, geometrically spaced afterwards, ends at <paramref name="maxS"/>.
    /// </summary>
    public static List<(double T, double V)> PulseTable(double riseS, double decayS, double maxS)
    {
        List<double> ts = [0];
        double t = riseS / 6.0;
        double step = t;
        while (t < maxS)
        {
            ts.Add(t);
            if (t < 8 * riseS) step = riseS / 6.0;
            else step *= 1.25;
            t += step;
        }
        ts.Add(maxS);
        return ts.Select(x => (x, NormalisedPulse(x, riseS, decayS))).ToList();
    }
}
