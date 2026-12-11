using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

// Firing-sequence model: order, empty holes, charge sums, 8 ms grouping, determinism, PPV law reuse.
internal static class FiringSequenceTests
{
    private static BlastDesign Template() => DesignEngine.Calculate(TestInputs.Compact(CutMethod.BurnParallel));

    private static BlastDesign Synthetic(params (double t, int d, double kg)[] rows)
    {
        DesignInput input = TestInputs.Compact(CutMethod.BurnParallel);
        BlastPattern pattern = new();
        foreach (var r in rows)
            pattern.Holes.Add(new BlastHole { HoleId = "H" + pattern.Holes.Count, Group = HoleGroupType.Stoping, DelayTimeMs = r.t, DelayNumber = r.d, ChargeKg = r.kg, DetonatorLabel = r.d.ToString() });
        return new BlastDesign { Input = input, Pattern = pattern };
    }

    public static void OrderAndEmptyHoles()
    {
        BlastDesign d = Template();
        FiringSequence s = FiringSequenceBuilder.Build(d);
        Check.That(s.Events.Count >= 2, "expected several firing events");
        for (int i = 1; i < s.Events.Count; i++)
        {
            FiringEvent a = s.Events[i - 1], b = s.Events[i];
            Check.That(a.TimeMs < b.TimeMs || (a.TimeMs == b.TimeMs && a.DelayNumber < b.DelayNumber), "events must be ordered by time then delay number");
            Check.That(b.CumulativeChargeKg >= a.CumulativeChargeKg, "cumulative charge must not fall");
        }
        List<BlastHole> holes = d.Pattern.Holes;
        int fired = s.Events.Sum(e => e.HoleIndices.Count);
        Check.That(fired + s.NonFiringHoleIndices.Count == holes.Count, "every hole is either fired or listed as non-firing");
        Check.That(s.NonFiringHoleIndices.Count > 0, "template has relief holes");
        Check.That(s.NonFiringHoleIndices.All(i => holes[i].IsEmpty || holes[i].ChargeKg <= 0), "non-firing list holds only empty/uncharged holes");
        Check.That(s.Events.SelectMany(e => e.HoleIndices).All(i => !holes[i].IsEmpty && holes[i].ChargeKg > 0), "no empty hole may fire");
        foreach (FiringEvent e in s.Events)
            Check.That(e.HoleIndices.Zip(e.HoleIndices.Skip(1), (x, y) => x < y).All(v => v), "hole indices ascend inside an event");
    }

    public static void ChargesSumToTotal()
    {
        BlastDesign d = Template();
        FiringSequence s = FiringSequenceBuilder.Build(d);
        double expected = d.Pattern.Holes.Where(h => !h.IsEmpty && h.ChargeKg > 0).Sum(h => h.ChargeKg);
        Check.That(Math.Abs(s.Events.Sum(e => e.ChargeKg) - expected) < 1e-9, "event charges must sum to the charged holes' total");
        Check.That(Math.Abs(s.Events[^1].CumulativeChargeKg - expected) < 1e-9 && Math.Abs(s.TotalChargeKg - expected) < 1e-9, "final cumulative charge must equal the total");
    }

    public static void EightMsGrouping()
    {
        // Sliding 8 ms windows: [0,8] = 12 kg, [8,16] = 11 kg, [9,17] = 4 kg, 100 ms alone = 3 kg.
        BlastDesign d = Synthetic((0, 1, 5), (8, 2, 7), (9, 3, 4), (100, 4, 3));
        FiringSequence s = FiringSequenceBuilder.Build(d);
        Check.That(s.Events.Count == 4, "four events");
        Check.That(s.Events[0].VibrationGroupChargeKg == 12 && s.Events[1].VibrationGroupChargeKg == 12, "0 ms and 8 ms form one 12 kg window");
        Check.That(s.Events[2].VibrationGroupChargeKg == 11, "9 ms shares the window opened at 8 ms (11 kg)");
        Check.That(s.Events[3].VibrationGroupChargeKg == 3, "100 ms is its own window");
        Check.That(s.MaxVibrationGroupChargeKg == 12, "max window charge");
        // Same time, two delay numbers: still one window.
        FiringSequence s2 = FiringSequenceBuilder.Build(Synthetic((50, 2, 2), (50, 1, 3)));
        Check.That(s2.Events[0].DelayNumber == 1 && s2.Events[1].DelayNumber == 2 && s2.Events[0].VibrationGroupChargeKg == 5, "ties order by delay number and share a window");
    }

    public static void DeterministicAndPpvMatchesLaw()
    {
        BlastDesign d = Template();
        FiringSequence a = FiringSequenceBuilder.Build(d), b = FiringSequenceBuilder.Build(d);
        string Dump(FiringSequence s) => string.Join("|", s.Events.Select(e => $"{e.TimeMs}/{e.DelayNumber}/{e.DetonatorLabel}/{string.Join(",", e.HoleIndices)}/{e.ChargeKg:R}/{e.CumulativeChargeKg:R}/{e.PpvMmPerS:R}"));
        Check.That(Dump(a) == Dump(b), "two builds must be identical");

        FiringEvent peak = a.Events.OrderByDescending(e => e.VibrationGroupChargeKg).First();
        Check.That(peak.PpvMmPerS == DesignEngine.EstimatePpv(d.Input, peak.VibrationGroupChargeKg), "PPV must come from the existing scaled-distance law");
        Check.That(peak.PpvMmPerS > 0, "template site constants give a PPV");
        Check.That(a.PpvDistanceM == d.Input.VibrationDistance, "PPV distance is the input vibration distance");
        // Exact-time grouping (existing MaxChargePerDelay) can never exceed the 8 ms window maximum.
        Check.That(a.MaxVibrationGroupChargeKg + 1e-9 >= DesignEngine.MaxChargePerDelay(d.Pattern.Holes.Where(h => !h.IsEmpty)), "8 ms window max is not below the same-time max");
    }
}
