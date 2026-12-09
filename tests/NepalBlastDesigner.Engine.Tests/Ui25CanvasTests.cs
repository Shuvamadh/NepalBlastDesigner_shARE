using NepalBlastDesigner.Engine.Display;

// UI-25: pure drawing helpers of the interactive face canvas (delay ramp, timing contours, scale bar, hole radius).
internal static class Ui25CanvasTests
{
    public static void RunAll()
    {
        RampRunsFromCoolToWarm();
        RampIsDeterministicAndClamped();
        DelayFractionIsRankBased();
        ContourOrderIsByAngleAboutCentroid();
        ContourGroupsSkipSingletonsAndAreOrdered();
        ScaleBarUsesNiceNumbersThatFit();
        HoleRadiusIsTrueDiameterWithPixelFloor();
    }

    private static void RampRunsFromCoolToWarm()
    {
        var cool = CanvasDisplayMath.DelayRamp(0);
        var warm = CanvasDisplayMath.DelayRamp(1);
        Check.That(cool.B > cool.R, "Earliest delay colour must be cool (blue above red).");
        Check.That(warm.R > warm.B, "Latest delay colour must be warm (red above blue).");
    }

    private static void RampIsDeterministicAndClamped()
    {
        Check.That(CanvasDisplayMath.DelayRamp(-5) == CanvasDisplayMath.DelayRamp(0), "Below 0 clamps to the first stop.");
        Check.That(CanvasDisplayMath.DelayRamp(9) == CanvasDisplayMath.DelayRamp(1), "Above 1 clamps to the last stop.");
        Check.That(CanvasDisplayMath.DelayRamp(double.NaN) == CanvasDisplayMath.DelayRamp(0), "NaN maps to the first stop.");
        Check.That(CanvasDisplayMath.DelayRamp(0.37) == CanvasDisplayMath.DelayRamp(0.37), "Ramp must be deterministic.");
    }

    private static void DelayFractionIsRankBased()
    {
        int[] delays = [0, 3, 3, 6, 9, 9, 40];
        Check.That(CanvasDisplayMath.DelayFraction(delays, 0) == 0, "Smallest delay is 0.");
        Check.That(CanvasDisplayMath.DelayFraction(delays, 40) == 1, "Largest delay is 1.");
        Check.That(Math.Abs(CanvasDisplayMath.DelayFraction(delays, 6) - 0.5) < 1e-9, "Delay 6 is the middle of 5 distinct values.");
        Check.That(CanvasDisplayMath.DelayFraction([7, 7], 7) == 0, "A single distinct value maps to 0.");
    }

    private static void ContourOrderIsByAngleAboutCentroid()
    {
        // Square corners given scrambled: counter-clockwise order from the -X side (atan2 starts at -pi).
        (double X, double Y)[] pts = [(1, 1), (-1, -1), (1, -1), (-1, 1)];
        int[] order = CanvasDisplayMath.OrderByAngleAboutCentroid(pts);
        double[] angles = order.Select(i => Math.Atan2(pts[i].Y, pts[i].X)).ToArray();
        Check.That(angles.Zip(angles.Skip(1), (a, b) => a <= b).All(x => x), "Indices must be sorted by increasing angle.");
        Check.That(order.Distinct().Count() == 4, "Every point appears once.");
        Check.That(CanvasDisplayMath.OrderByAngleAboutCentroid([]).Length == 0, "Empty input gives an empty order.");
    }

    private static void ContourGroupsSkipSingletonsAndAreOrdered()
    {
        (int, double, double)[] holes = [(2, 1, 1), (1, 0, 0), (2, -1, 1), (3, 5, 5), (2, 0, -1), (1, 1, 0)];
        var groups = CanvasDisplayMath.TimingContourGroups(holes);
        Check.That(groups.Count == 2, "Delay 3 has one hole and must be skipped.");
        Check.That(groups[0].DelayNumber == 1 && groups[1].DelayNumber == 2, "Groups ascend by delay number.");
        Check.That(groups[1].Order.Length == 3 && groups[1].Order.All(i => holes[i].Item1 == 2), "Group members share the delay number.");
    }

    private static void ScaleBarUsesNiceNumbersThatFit()
    {
        foreach (double ppm in new[] { 8.0, 25, 60, 111, 220, 0.5 })
        {
            double m = CanvasDisplayMath.NiceScaleBarMetres(ppm, 130);
            Check.That(m * ppm <= 130 * 1.000001, $"Bar must fit the target at {ppm} px/m (got {m} m).");
            Check.That(m * ppm > 130 / 2.6, $"Bar must use most of the target at {ppm} px/m (got {m} m).");
            double mant = m / Math.Pow(10, Math.Floor(Math.Log10(m)));
            Check.That(Math.Abs(mant - 1) < 1e-6 || Math.Abs(mant - 2) < 1e-6 || Math.Abs(mant - 5) < 1e-6, $"{m} is not 1, 2 or 5 x 10^n.");
        }
        Check.That(CanvasDisplayMath.NiceScaleBarMetres(0, 130) == 0, "Zero scale gives no bar.");
        Check.That(CanvasDisplayMath.ScaleBarLabel(0.5) == "0.5 m" && CanvasDisplayMath.ScaleBarLabel(2) == "2 m", "Labels read '0.5 m' and '2 m'.");
    }

    private static void HoleRadiusIsTrueDiameterWithPixelFloor()
    {
        Check.That(CanvasDisplayMath.HoleRadiusPixels(45, 50, 4) == 4, "A small hole keeps the pixel floor.");
        double big = CanvasDisplayMath.HoleRadiusPixels(102, 400, 4);
        Check.That(Math.Abs(big - 20.4) < 1e-9, "When zoomed in the radius is the true drilled radius (51 mm at 400 px/m = 20.4 px).");
    }
}
