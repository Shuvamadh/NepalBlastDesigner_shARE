using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

// ENG-17: NTNU parallel cut fires one hole per interval in quadrangles 1-2, pairs later, spills to LP past MS 20.
internal static class Eng17CutFiringTests
{
    private static readonly (double W, double H)[] Faces = [(4.0, 3.3), (6.4, 4.8), (8.6, 7.76)];

    public static void Run()
    {
        foreach ((double w, double h) in Faces)
        {
            BlastDesign d = DesignEngine.Calculate(TestInputs.Shape(GeometryType.HorseshoeTunnel, w, h, 3.0, CutMethod.BurnParallel));
            List<BlastHole> cut = d.Pattern.Holes.Where(x => x.Group == HoleGroupType.Cut && !x.IsEmpty).ToList();
            string what = $"{w} x {h}";
            Check.That(cut.Count >= 8, $"{what}: only {cut.Count} cut holes");
            // ENG-22: the NTNU incremental cut fires stage 1 (hole 0, or the first pair when there is one large hole), then stage 2, one hole per interval.
            foreach (BlastHole x in cut.Where(x => x.Remarks.Contains("incremental cut stage 1 ") || x.Remarks.Contains("incremental cut stage 2 ")))
                Check.That(cut.Count(y => y.DelayNumber == x.DelayNumber) == 1, $"{what}: {x.HoleId} shares its interval with another cut hole");
            List<BlastHole> s1 = cut.Where(x => x.Remarks.Contains("incremental cut stage 1 ")).OrderBy(x => x.DelayNumber).ToList();
            Check.That(s1.Count is 1 or 2, $"{what}: stage 1 has {s1.Count} holes");
            Check.That(s1[0].DelayNumber == cut.Min(x => x.DelayNumber), $"{what}: stage 1 does not fire first");
            if (s1.Count == 2)
            {
                // First pair (one large hole): lowest hole first, its opposite second, about the cluster centre.
                Check.That(s1[0].Y <= s1.Min(x => x.Y) + 1e-9, $"{what}: first-fired hole is not the lowest");
                List<BlastHole> relief = d.Pattern.Holes.Where(x => x.IsEmpty).ToList();
                Check.That(Math.Abs(s1[0].X + s1[1].X - 2 * relief.Average(x => x.X)) < 0.01 && Math.Abs(s1[0].Y + s1[1].Y - 2 * relief.Average(x => x.Y)) < 0.01,
                    $"{what}: first two fired holes are not an opposite pair about the centre");
            }
            // Strictly increasing firing time with DelayNumber for every charged hole.
            List<BlastHole> charged = d.Pattern.Holes.Where(x => !x.IsEmpty).ToList();
            foreach (var g in charged.GroupBy(x => x.DelayNumber)) Check.That(g.Select(x => x.DelayTimeMs).Distinct().Count() == 1, $"{what}: interval {g.Key} has several times");
            List<double> times = charged.GroupBy(x => x.DelayNumber).OrderBy(g => g.Key).Select(g => g.First().DelayTimeMs).ToList();
            for (int i = 1; i < times.Count; i++) Check.That(times[i] > times[i - 1], $"{what}: firing time not strictly increasing at interval {i + 1}");
            Check.That(d.MethodTrace.Any(t => t.Item == "Cut firing order" && t.Source.Contains("Sandvik")), $"{what}: no Cut firing order trace");
            // Last cut interval precedes every non-cut interval.
            double lastCut = cut.Max(x => x.DelayTimeMs);
            Check.That(charged.Where(x => x.Group != HoleGroupType.Cut).All(x => x.DelayTimeMs > lastCut), $"{what}: a non-cut hole fires before the cut ends");
            if (Environment.GetEnvironmentVariable("CUTDUMP") == "1")
            {
                Console.WriteLine($"-- {what} area {d.Input.Width * d.Input.Height:F1}");
                Console.WriteLine(d.MethodTrace.First(t => t.Item == "Cut firing order").Formula);
                foreach (DesignTraceEntry t in d.MethodTrace.Where(t => t.Item.StartsWith("Cut continues") || t.Item.StartsWith("Cut expansion"))) Console.WriteLine($"   {t.Item}: {t.Value} {t.Formula}");
            }
        }
    }

    public static void VCutUnchanged()
    {
        BlastDesign d = DesignEngine.Calculate(TestInputs.Compact(CutMethod.Wedge));
        Check.That(d.MethodTrace.Any(t => t.Item == "Cut firing order (V-cut)"), "V-cut firing trace missing");
        Check.That(!d.MethodTrace.Any(t => t.Item == "Cut firing order"), "V-cut must not use the parallel-cut firing rules");
        // V pairs keep firing pairwise: some interval holds more than one cut hole.
        Check.That(d.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut && !h.IsEmpty).GroupBy(h => h.DelayNumber).Any(g => g.Count() >= 2),
            "V-cut pairs no longer fire together");
    }
}
