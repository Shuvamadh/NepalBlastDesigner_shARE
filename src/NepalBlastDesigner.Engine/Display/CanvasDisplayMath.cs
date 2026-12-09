namespace NepalBlastDesigner.Engine.Display;

/// <summary>
/// UI-25: pure drawing helpers for the interactive face canvas (no System.Drawing types, so the
/// test project can reach them). Nothing here changes an engineering value: it only decides how
/// stored hole data is coloured, ordered and annotated on screen.
/// </summary>
public static class CanvasDisplayMath
{
    // Early = cool (deep blue), late = warm (deep red). Stops are a lightness-ordered diverging
    // blue-to-red ramp, so the order stays readable in greyscale as well as in colour.
    private static readonly (double T, byte R, byte G, byte B)[] RampStops =
    [
        (0.00, 38, 70, 160),
        (0.25, 58, 150, 190),
        (0.50, 120, 190, 120),
        (0.70, 228, 190, 50),
        (0.85, 232, 120, 40),
        (1.00, 185, 30, 40)
    ];

    /// <summary>Colour for a position t in 0..1 on the delay ramp (0 = earliest, 1 = latest).</summary>
    public static (byte R, byte G, byte B) DelayRamp(double t)
    {
        if (double.IsNaN(t)) t = 0;
        t = Math.Clamp(t, 0, 1);
        for (int i = 1; i < RampStops.Length; i++)
        {
            if (t > RampStops[i].T) continue;
            var a = RampStops[i - 1];
            var b = RampStops[i];
            double k = (t - a.T) / (b.T - a.T);
            return (Lerp(a.R, b.R, k), Lerp(a.G, b.G, k), Lerp(a.B, b.B, k));
        }
        var last = RampStops[^1];
        return (last.R, last.G, last.B);
    }

    private static byte Lerp(byte a, byte b, double k) => (byte)Math.Round(a + (b - a) * k);

    /// <summary>
    /// Position of <paramref name="delayNumber"/> among the distinct delay numbers in
    /// <paramref name="allDelayNumbers"/>, as 0..1 (rank based, so unevenly spaced delays still
    /// get well separated colours). A single distinct value maps to 0.
    /// </summary>
    public static double DelayFraction(IEnumerable<int> allDelayNumbers, int delayNumber)
    {
        int[] distinct = allDelayNumbers.Distinct().OrderBy(v => v).ToArray();
        if (distinct.Length <= 1) return 0;
        int index = Array.BinarySearch(distinct, delayNumber);
        if (index < 0) index = Math.Clamp(~index, 0, distinct.Length - 1);
        return index / (double)(distinct.Length - 1);
    }

    /// <summary>
    /// Indices of <paramref name="points"/> ordered by angle about their centroid (counter-clockwise
    /// from the positive X axis). Ties on angle are broken by distance, then by index, so the order
    /// is deterministic.
    /// </summary>
    public static int[] OrderByAngleAboutCentroid(IReadOnlyList<(double X, double Y)> points)
    {
        if (points.Count == 0) return [];
        double cx = points.Average(p => p.X);
        double cy = points.Average(p => p.Y);
        return Enumerable.Range(0, points.Count)
            .OrderBy(i => Math.Atan2(points[i].Y - cy, points[i].X - cx))
            .ThenBy(i => Math.Sqrt(Math.Pow(points[i].X - cx, 2) + Math.Pow(points[i].Y - cy, 2)))
            .ThenBy(i => i)
            .ToArray();
    }

    /// <summary>
    /// Groups of holes that share a delay number, each as an angle-ordered list of indices into
    /// <paramref name="holes"/>. Only groups of two or more holes are returned, in ascending
    /// delay-number order (these are the timing-contour polylines).
    /// </summary>
    public static List<(int DelayNumber, int[] Order)> TimingContourGroups(IReadOnlyList<(int DelayNumber, double X, double Y)> holes)
    {
        List<(int, int[])> result = [];
        foreach (IGrouping<int, int> group in Enumerable.Range(0, holes.Count).GroupBy(i => holes[i].DelayNumber).OrderBy(g => g.Key))
        {
            int[] members = group.ToArray();
            if (members.Length < 2) continue;
            int[] local = OrderByAngleAboutCentroid(members.Select(i => (holes[i].X, holes[i].Y)).ToList());
            result.Add((group.Key, local.Select(k => members[k]).ToArray()));
        }
        return result;
    }

    /// <summary>
    /// Scale-bar length in metres: the largest 1, 2 or 5 times a power of ten whose on-screen
    /// width does not exceed <paramref name="targetPixels"/>. Returns 0 for a non-positive scale.
    /// </summary>
    public static double NiceScaleBarMetres(double pixelsPerMetre, double targetPixels)
    {
        if (!(pixelsPerMetre > 0) || !(targetPixels > 0) || double.IsInfinity(pixelsPerMetre)) return 0;
        double targetM = targetPixels / pixelsPerMetre;
        double exponent = Math.Pow(10, Math.Floor(Math.Log10(targetM)));
        foreach (double m in new[] { 5.0, 2.0, 1.0 })
            if (m * exponent <= targetM * 1.0000001) return m * exponent;
        return exponent;
    }

    /// <summary>Scale-bar label such as "0.5 m", "2 m" or "10 m".</summary>
    public static string ScaleBarLabel(double metres) =>
        metres.ToString(metres < 1 ? "0.##" : "0.#", System.Globalization.CultureInfo.InvariantCulture) + " m";

    /// <summary>Drawn radius in pixels of a hole: the true drilled radius, never below <paramref name="minRadiusPx"/>.</summary>
    public static double HoleRadiusPixels(double diameterMm, double pixelsPerMetre, double minRadiusPx)
    {
        double trueRadius = diameterMm > 0 && pixelsPerMetre > 0 ? diameterMm / 1000.0 / 2.0 * pixelsPerMetre : 0;
        return Math.Max(minRadiusPx, trueRadius);
    }
}
