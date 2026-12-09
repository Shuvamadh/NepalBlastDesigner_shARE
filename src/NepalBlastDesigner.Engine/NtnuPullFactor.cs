namespace NepalBlastDesigner.Engine;

/// <summary>
/// ENG-24: NTNU pull (advance) as a fraction of the drilled length, by charged-hole diameter.
/// NTNU Project Report 2A-05, section 3.33 "Specific Drilling": "The pull is presupposed to be 90 % of
/// drillhole length for 48 mm drill hole diameter and 96 % for 64 mm drill hole diameter."
/// The book gives only these two points. Linear interpolation between them and the clamp at 0.90 below
/// 48 mm and 0.96 above 64 mm are an engineering approximation (not a published curve).
/// </summary>
internal static class NtnuPullFactor
{
    internal const double At48Mm = 0.90;
    internal const double At64Mm = 0.96;
    internal const string Source = "NTNU 2A-05 sec. 3.33 (90 % at 48 mm, 96 % at 64 mm); linear between and clamped outside = engineering approximation";

    internal static double ForDiameterMm(double holeDiameterMm)
    {
        if (holeDiameterMm <= 48) return At48Mm;
        if (holeDiameterMm >= 64) return At64Mm;
        return At48Mm + (At64Mm - At48Mm) * (holeDiameterMm - 48.0) / 16.0;
    }
}
