namespace NepalBlastDesigner.Core;

/// <summary>
/// ENG-16 part 2: the NTNU 2A-05 closure check. The pattern is complete when the number of charged
/// holes (large holes excluded) matches N_necessary = N_chart(area, blastability, d) x kbl(L, skill) x
/// contour-quality factor (2A-05 sec. 3.32 and 6.13; quality factors sec. 3.31: a water tunnel may
/// have up to 5 % fewer holes, contour blasting up to 8 % more).
/// </summary>
public static class NtnuClosureCheck
{
    public const string Citation =
        "NTNU 2A-05 sec. 3.31 (contour quality factors), sec. 3.32 and 6.13 (necessary number of holes N = N_chart x kbl), Figs. 3.10/3.11";

    /// <summary>The 2A-05 sec. 3.31 limits (up to -5 % / +8 %) are used at their limit; the curves assume ProductQuality = 1.00.</summary>
    public static double ContourQualityFactor(ContourQualityClass quality) => quality switch
    {
        ContourQualityClass.WaterTunnel => 0.95,
        ContourQualityClass.ContourBlasting => 1.08,
        _ => 1.00
    };

    /// <summary>Deviation (percent of N_necessary) above which warning W140 is raised.</summary>
    public const double WarnDeviationPercent = 10.0;
}
