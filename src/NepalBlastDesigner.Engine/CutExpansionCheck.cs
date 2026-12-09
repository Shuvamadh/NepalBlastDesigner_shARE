using System.Globalization;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Engine;

/// <summary>
/// ENG-18: expansion-space control for the NTNU parallel cut. O0 is the convex hull of the relief-hole
/// discs; for each cut interval k in firing order Ok = hull(O(k-1) + discs fired in k),
/// A_blasted(k) = area(Ok) - area(O(k-1)).
/// Ratio definition: Rk = area(Ok) / A_blasted(k) = (area(O(k-1)) + A_blasted(k)) / A_blasted(k), i.e. "available"
/// is the opening INCLUDING the newly blasted area. This is the definition that reproduces the NTNU 2A-05 sec. 6.12
/// worked example: available - blasted = 50.5e3 mm2 for both V1 trials (139.3 - 88.8 and 110.8 - 60.3), and
/// R = 139.3/88.8 = 1.57 (fail), 110.8/60.3 = 1.84 (pass); necessary = 1.8 x blasted (sec. 3.2: >= 80 % expansion).
/// Read-only: never moves a hole or changes a charge.
/// </summary>
public static class CutExpansionCheck
{
    public const double MinimumRatio = 1.8;
    internal const int ControlledIntervals = 2;
    private const int CircleSegments = 32;
    internal const string Source = "NTNU 2A-05 (1995) sec. 3.2 (p. 27) and sec. 6.12 worked example (necessary = 1.8 x blasted)";

    public readonly record struct Disc(double X, double Y, double DiameterM);

    public sealed record IntervalResult(int Index, string Label, IReadOnlyList<string> HoleIds,
        double PreviousAreaM2, double BlastedAreaM2, double OpeningAreaM2, double Ratio);

    /// <summary>R = (A_prev + A_blasted) / A_blasted; +infinity when the new holes add no area.</summary>
    public static double Ratio(double previousArea, double blastedArea) =>
        blastedArea <= 1e-12 ? double.PositiveInfinity : (previousArea + blastedArea) / blastedArea;

    internal static List<(double X, double Y)> Hull(IEnumerable<Disc> discs)
    {
        List<(double X, double Y)> pts = [];
        foreach (Disc d in discs)
        {
            for (int i = 0; i < CircleSegments; i++)
            {
                double a = 2.0 * Math.PI * i / CircleSegments;
                pts.Add((d.X + d.DiameterM / 2.0 * Math.Cos(a), d.Y + d.DiameterM / 2.0 * Math.Sin(a)));
            }
        }
        return Hull(pts);
    }

    internal static List<(double X, double Y)> Hull(List<(double X, double Y)> pts)
    {
        List<(double X, double Y)> p = [.. pts.OrderBy(q => q.X).ThenBy(q => q.Y)];
        if (p.Count < 3) return p;
        static double Cross((double X, double Y) o, (double X, double Y) a, (double X, double Y) b) =>
            (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        List<(double X, double Y)> h = [];
        foreach (var q in p)
        {
            while (h.Count >= 2 && Cross(h[^2], h[^1], q) <= 0) h.RemoveAt(h.Count - 1);
            h.Add(q);
        }
        int lower = h.Count + 1;
        for (int i = p.Count - 2; i >= 0; i--)
        {
            while (h.Count >= lower && Cross(h[^2], h[^1], p[i]) <= 0) h.RemoveAt(h.Count - 1);
            h.Add(p[i]);
        }
        h.RemoveAt(h.Count - 1);
        return h;
    }

    internal static double Area(IReadOnlyList<(double X, double Y)> poly)
    {
        double s = 0;
        for (int i = 0; i < poly.Count; i++)
        {
            var a = poly[i];
            var b = poly[(i + 1) % poly.Count];
            s += a.X * b.Y - b.X * a.Y;
        }
        return Math.Abs(s) / 2.0;
    }

    /// <summary>Runs the interval chain. <paramref name="intervals"/> are in firing order.</summary>
    public static List<IntervalResult> Evaluate(IReadOnlyList<Disc> relief,
        IReadOnlyList<(string Label, IReadOnlyList<(string Id, Disc Disc)> Holes)> intervals)
    {
        List<(double X, double Y)> opening = Hull(relief);
        double prev = Area(opening);
        List<IntervalResult> results = [];
        int k = 0;
        foreach ((string label, IReadOnlyList<(string Id, Disc Disc)> holes) in intervals)
        {
            k++;
            List<(double X, double Y)> pts = [.. opening];
            foreach (var h in holes)
            {
                foreach (var v in Hull([h.Disc])) pts.Add(v);
            }
            opening = Hull(pts);
            double area = Area(opening);
            double blasted = area - prev;
            results.Add(new(k, label, [.. holes.Select(h => h.Id)], prev, blasted, area, Ratio(prev, blasted)));
            prev = area;
        }
        return results;
    }

    public static void Apply(BlastDesign design)
    {
        List<BlastHole> cut = [.. design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut && !h.IsEmpty)];
        if (cut.Count == 0 || !cut.All(h => h.Remarks.StartsWith("Four-section parallel cut", StringComparison.OrdinalIgnoreCase) || h.Remarks.StartsWith("NTNU incremental cut", StringComparison.OrdinalIgnoreCase))) return;
        CultureInfo ic = CultureInfo.InvariantCulture;
        List<Disc> relief = [.. design.Pattern.Holes.Where(h => h.IsEmpty).Select(h => new Disc(h.X, h.Y, h.Diameter / 1000.0))];
        if (relief.Count == 0)
        {
            design.MethodTrace.Add(new("Cut expansion: not evaluated", 0, "-", "no relief holes, so no opening O0 exists", Source));
            return;
        }

        List<(string, IReadOnlyList<(string, Disc)>)> intervals = [];
        foreach (var g in cut.GroupBy(h => h.DelayNumber).OrderBy(g => g.Min(h => h.DelayTimeMs)).ThenBy(g => g.Key))
        {
            string label = g.First().DetonatorSeries == DetonatorSeries.LongPeriod ? $"LP-{g.First().DetonatorIntervalNumber}" : $"MS-{g.First().DetonatorIntervalNumber}";
            intervals.Add((label, [.. g.Select(h => (h.HoleId, new Disc(h.X, h.Y, h.Diameter / 1000.0)))]));
        }
        List<IntervalResult> results = Evaluate(relief, intervals);

        foreach (IntervalResult r in results)
        {
            string ratio = double.IsInfinity(r.Ratio) ? "no new area (hole lies inside the opening)" : r.Ratio.ToString("0.00", ic);
            design.MethodTrace.Add(new($"Cut expansion R{r.Index}", double.IsInfinity(r.Ratio) ? 99 : Math.Round(r.Ratio, 2), "-",
                $"interval {r.Index} ({r.Label}; {string.Join(", ", r.HoleIds)}): A_prev = {r.PreviousAreaM2 * 1e6:0} mm2, A_blasted = {r.BlastedAreaM2 * 1e6:0} mm2, " +
                $"available = A_prev + A_blasted = {r.OpeningAreaM2 * 1e6:0} mm2; R = available / A_blasted = {ratio}; required >= {MinimumRatio.ToString("0.0", ic)} for intervals 1-{ControlledIntervals}",
                Source));
        }
        double min = results.Min(r => r.Ratio);
        design.MethodTrace.Add(new("Cut expansion minimum R", double.IsInfinity(min) ? 99 : Math.Round(min, 2), "-",
            "minimum Rk over all cut intervals (R = area(Ok) / (area(Ok) - area(O(k-1))), O0 = hull of relief discs, 32-gon per circle)", Source));

        IntervalResult? bad = results.Where(r => r.Index <= ControlledIntervals && r.Ratio < MinimumRatio).OrderBy(r => r.Ratio).FirstOrDefault();
        if (bad is not null)
        {
            design.Warnings.Add(new("W130", WarningSeverity.Warning,
                $"Cut interval {bad.Index} ({bad.Label}, holes {string.Join(", ", bad.HoleIds)}) has expansion ratio R = {bad.Ratio.ToString("0.00", ic)} (< {MinimumRatio.ToString("0.0", ic)}): " +
                $"the opening ahead of the blasted area is too small for the rock to swell into.",
                "Reduce the cut burdens, use larger or more relief holes, or fire the holes in separate intervals."));
        }
    }
}
