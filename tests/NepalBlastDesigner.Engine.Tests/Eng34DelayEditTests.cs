using System.Text.Json;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Export;

// ENG-34: the delay number is the firing group; the detonator (series, interval number, time, label)
// follows the group. Covers DetonatorPlanEngine.TryJoinFiringGroup / NominalDelayTimeMs and proves the
// delay-review export reads without writing. One parallel-cut and one V-cut design.
internal static class Eng34DelayEditTests
{
    public static void Run()
    {
        CheckDesign("parallel cut", DesignEngine.Calculate(TestInputs.Compact(CutMethod.BurnParallel)));

        DesignInput vcut = TestInputs.Outcome(CutMethod.Wedge, BlastDesignMethod.LangeforsKihlstrom, GeometryType.HorseshoeTunnel, 3.8, 3.8, 2.0);
        vcut.HoleDiameter = 40;
        vcut.EmptyHoleDiameter = 40;
        vcut.DrillingEquipment = DrillingEquipment.Jackhammer;
        CheckDesign("V-cut", DesignEngine.Calculate(vcut));
    }

    private static void CheckDesign(string name, BlastDesign design)
    {
        List<BlastHole> holes = design.Pattern.Holes;
        List<BlastHole> charged = [.. holes.Where(h => !h.IsEmpty && h.DelayNumber > 0)];
        List<IGrouping<int, BlastHole>> groups = [.. charged.GroupBy(h => h.DelayNumber).OrderBy(g => g.Key)];
        Check.That(groups.Count >= 2, $"{name}: expected at least two firing groups, got {groups.Count}.");

        // Joining its own group changes nothing (the group has another member to copy from).
        IGrouping<int, BlastHole> shared = groups.FirstOrDefault(g => g.Count() >= 2)
            ?? throw new InvalidOperationException($"{name}: expected a firing group with two or more holes.");
        BlastHole own = shared.First();
        string ownBefore = Dump(own);
        Check.That(DetonatorPlanEngine.TryJoinFiringGroup(holes, own, own.DelayNumber), $"{name}: joining its own group must succeed.");
        Check.That(Dump(own) == ownBefore, $"{name}: joining its own group must change nothing.");

        // Joining another group copies all five fields from that group.
        IGrouping<int, BlastHole> other = groups.First(g => g.Key != own.DelayNumber && g.First().DelayTimeMs != own.DelayTimeMs);
        BlastHole donor = other.First();
        BlastHole mover = Clone(own);
        mover.HoleId = "ENG34-MOVER";
        Check.That(DetonatorPlanEngine.TryJoinFiringGroup(holes, mover, other.Key), $"{name}: joining existing group {other.Key} must succeed.");
        Check.That(mover.DelayNumber == donor.DelayNumber
                && mover.DetonatorSeries == donor.DetonatorSeries
                && mover.DetonatorIntervalNumber == donor.DetonatorIntervalNumber
                && mover.DelayTimeMs == donor.DelayTimeMs
                && mover.DetonatorLabel == donor.DetonatorLabel,
            $"{name}: all five detonator fields must be copied from group {other.Key}.");
        Check.That(mover.DelayTimeMs != own.DelayTimeMs, $"{name}: the test needs two groups with different times.");

        // A group that does not exist returns false and changes nothing.
        BlastHole stranger = Clone(own);
        string strangerBefore = Dump(stranger);
        int missing = groups.Max(g => g.Key) + 100;
        Check.That(!DetonatorPlanEngine.TryJoinFiringGroup(holes, stranger, missing), $"{name}: group {missing} does not exist and must be refused.");
        Check.That(Dump(stranger) == strangerBefore, $"{name}: a refused join must leave the hole untouched.");
        Check.That(!DetonatorPlanEngine.TryJoinFiringGroup(holes, stranger, 0), $"{name}: delay 0 is valid only for a relief hole.");
        Check.That(Dump(stranger) == strangerBefore, $"{name}: a refused delay 0 must leave the hole untouched.");

        // Delay 0 on an Empty hole: time 0, interval 0, no label.
        BlastHole relief = new() { HoleId = "ENG34-RELIEF", Group = HoleGroupType.Empty, DelayNumber = 7, DelayTimeMs = 99, DetonatorIntervalNumber = 3, DetonatorLabel = "x" };
        Check.That(DetonatorPlanEngine.TryJoinFiringGroup(holes, relief, 0), $"{name}: delay 0 must be accepted for a relief hole.");
        Check.That(relief.DelayNumber == 0 && relief.DelayTimeMs == 0 && relief.DetonatorIntervalNumber == 0 && relief.DetonatorLabel == "",
            $"{name}: a relief hole at delay 0 must have time 0, interval 0 and no label.");

        // NominalDelayTimeMs: the stored time when above 0, else the catalog time of its own series and interval; writes nothing.
        Check.That(DetonatorPlanEngine.NominalDelayTimeMs(own) == own.DelayTimeMs, $"{name}: NominalDelayTimeMs must return the stored time.");
        BlastHole noTime = Clone(own);
        noTime.DelayTimeMs = 0;
        string noTimeBefore = Dump(noTime);
        double expected = (noTime.DetonatorSeries == DetonatorSeries.LongPeriod
            ? DetonatorCatalog.LongPeriod(noTime.DetonatorIntervalNumber)
            : DetonatorCatalog.ShortDelay(noTime.DetonatorIntervalNumber)).NominalTimeMs;
        Check.That(Math.Abs(DetonatorPlanEngine.NominalDelayTimeMs(noTime) - expected) < 1e-9, $"{name}: NominalDelayTimeMs must fall back to the catalog time.");
        Check.That(Dump(noTime) == noTimeBefore, $"{name}: NominalDelayTimeMs must write nothing.");

        // The delay review export leaves every hole unchanged, also with a manual hole whose time is 0.
        string designBefore = DumpAll(holes);
        DelayReviewCsvExporter.BuildRows(design);
        Check.That(DumpAll(holes) == designBefore, $"{name}: BuildRows must not change any hole.");

        BlastHole manual = Clone(own);
        manual.HoleId = "ENG34-MANUAL";
        manual.IsManual = true;
        manual.DelayTimeMs = 0;
        manual.DelayNumber = 99;
        manual.DetonatorSeries = DetonatorSeries.LongPeriod;
        manual.DetonatorIntervalNumber = 4;
        holes.Add(manual);
        string withManual = DumpAll(holes);
        DelayReviewCsvExporter.BuildRows(design);
        Check.That(DumpAll(holes) == withManual, $"{name}: BuildRows must not change a manual hole whose delay time is 0.");
        holes.Remove(manual);
    }

    private static BlastHole Clone(BlastHole hole) => JsonSerializer.Deserialize<BlastHole>(JsonSerializer.Serialize(hole))!;
    private static string Dump(BlastHole hole) => JsonSerializer.Serialize(hole);
    private static string DumpAll(IEnumerable<BlastHole> holes) => JsonSerializer.Serialize(holes);
}
