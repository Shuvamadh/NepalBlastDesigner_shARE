using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

// ENG-17b: the cut interval is an input (0 = method default, or 50 / 75 / 100 ms).
internal static class Eng17bCutIntervalTests
{
    private static BlastDesign Parallel(int interval)
    {
        DesignInput input = TestInputs.Shape(GeometryType.HorseshoeTunnel, 6.4, 4.8, 3.0, CutMethod.BurnParallel);
        input.CutIntervalMs = interval;
        return DesignEngine.Calculate(input);
    }

    private static BlastDesign VCut(int interval)
    {
        DesignInput input = TestInputs.Compact(CutMethod.Wedge);
        input.CutIntervalMs = interval;
        return DesignEngine.Calculate(input);
    }

    private static List<double> CutTimes(BlastDesign d) =>
        d.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut && !h.IsEmpty).Select(h => h.DelayTimeMs).Distinct().OrderBy(t => t).ToList();

    private static string Signature(BlastDesign d) =>
        string.Join(";", d.Pattern.Holes.Select(h => $"{h.HoleId}:{h.DelayNumber}:{h.DelayTimeMs:0.###}:{h.DetonatorLabel}"));

    public static void DefaultsAreUnchangedAndInputWorks()
    {
        // Default: parallel cut 50 ms apart on MS, V-cut 75 ms.
        List<double> t0 = CutTimes(Parallel(0));
        Check.That(t0.Count >= 4, "too few cut intervals");
        for (int i = 1; i < t0.Count && t0[i] < 500; i++) Check.That(Math.Abs(t0[i] - t0[i - 1] - 50) < 1e-9, $"default parallel gap {t0[i] - t0[i - 1]} != 50");
        Check.That(Signature(Parallel(50)) == Signature(Parallel(0)), "explicit 50 ms parallel must equal the default");
        Check.That(Parallel(0).MethodTrace.Any(t => t.Item == "Cut interval spacing" && t.Value == 50 && t.Formula.Contains("method default (OD-2 / DoED)")), "default trace must state 50 ms and the method default basis");

        List<double> t100 = CutTimes(Parallel(100));
        for (int i = 1; i < t100.Count && t100[i] < 500; i++) Check.That(Math.Abs(t100[i] - t100[i - 1] - 100) < 1e-9, $"100 ms parallel gap {t100[i] - t100[i - 1]} != 100");
        Check.That(Signature(Parallel(100)) != Signature(Parallel(0)), "100 ms must change the delays");
        DesignTraceEntry trace = Parallel(100).MethodTrace.First(t => t.Item == "Cut interval spacing");
        Check.That(trace.Value == 100 && trace.Formula.Contains("engineer input") && trace.Formula.Contains("100 ms"), "100 ms trace must state the interval and the engineer-input basis");
        Check.That(Parallel(100).MethodTrace.Any(t => t.Item == "Detonator plan intervals" && t.Formula.Contains("100 ms")), "plan trace must state 100 ms");
        // Everything outside the cut keeps firing after the cut.
        BlastDesign d100 = Parallel(100);
        double lastCut = d100.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut && !h.IsEmpty).Max(h => h.DelayTimeMs);
        Check.That(d100.Pattern.Holes.Where(h => !h.IsEmpty && h.Group != HoleGroupType.Cut).All(h => h.DelayTimeMs > lastCut), "non-cut holes must fire after the cut");
    }

    public static void VCutDefaultIs75AndExplicit75Matches()
    {
        BlastDesign d = VCut(0);
        List<double> t = CutTimes(d);
        Check.That(t.Count >= 2 && t.Zip(t.Skip(1), (a, b) => b - a).All(g => g % 75 == 0), "default V-cut gaps must be multiples of 75 ms");
        Check.That(Signature(VCut(75)) == Signature(d), "explicit 75 ms V-cut must equal the default");
        Check.That(Signature(VCut(100)) != Signature(d), "100 ms V-cut must change the delays");
    }

    public static void OnlyAllowedIntervalsValidate()
    {
        foreach (int ok in new[] { 0, 50, 75, 100 })
        {
            DesignInput input = Baseline();
            input.CutIntervalMs = ok;
            Check.That(DesignEngine.Validate(input).Errors.Count == 0, $"{ok} ms must validate");
        }
        foreach (int bad in new[] { -50, 1, 25, 49, 60, 101, 125, 200 })
        {
            DesignInput input = Baseline();
            input.CutIntervalMs = bad;
            Check.That(DesignEngine.Validate(input).Errors.Any(e => e.StartsWith("Cut delay interval must be one of 0, 50, 75, 100 (entered " + bad + " ms).")), $"{bad} ms must be rejected by name");
        }
        // An old project file without the field loads as 0 (method default).
        DesignInput loaded = ProjectJson.DeepClone(new DesignInput());
        Check.That(loaded.CutIntervalMs == 0, "default CutIntervalMs must be 0");
        DesignInput old = System.Text.Json.JsonSerializer.Deserialize<DesignInput>("{\"ProjectName\":\"Old\"}", ProjectJson.Options)!;
        Check.That(old.CutIntervalMs == 0, "a file without the field must load as 0");
    }

    private static DesignInput Baseline() => TestInputs.Compact(CutMethod.BurnParallel);
}
