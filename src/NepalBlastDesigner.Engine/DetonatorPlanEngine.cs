using System.Globalization;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Engine;

/// <summary>
/// Assigns detonator series, interval numbers, and nominal firing times to a computed design,
/// following Nepali/Indian tunnelling practice (see DetonatorCatalog for sources):
///
///  - Cut squares: short-delay MS detonators with 75-100 ms effective separation between
///    squares (V-cut: every 3rd MS number = 75 ms; NTNU parallel cut: every 2nd = 50 ms, owner OD-2
///    2026-12-07), per the DoED firing-sequence guidance that the
///    cut needs 60-100 ms for breakage and throw through the narrow opening.
///  - Easers / second contour and stoping: long-period (LP) numbers, ring by ring outward
///    from the cut (stoping needs 100-500 ms separation - LP step 250 ms).
///  - Row nearest contour, then contour: contour holes all on ONE interval per zone
///    (crown and walls), because smooth blasting wants minimum scatter between contour holes.
///  - Lifters: last interval; lifter corner holes one more interval (fired very last).
///
/// Sets BlastHole.DelayNumber (global firing order index), DelayTimeMs (nominal time), and a
/// detonator label in Remarks. Appends a delay-plan summary to BlastDesign.MethodTrace.
/// </summary>
public static class DetonatorPlanEngine
{
    public static void Apply(BlastDesign design)
    {
        using InvariantCultureScope culture = InvariantCultureScope.Enter(); // INF-40
        Apply(design.Pattern.Holes, design.MethodTrace, design.Input.MaxChargePerDelay, design.Input.CutIntervalMs);
    }

    /// <summary>
    /// ENG-21: builds the optimal firing order, then - only when the engineer chose a named delay series
    /// or the site's own delay stock - re-times the same firing groups onto those detonator numbers
    /// (<see cref="SiteDelayRetimer"/>). With the generic series and no stock this is exactly
    /// <see cref="Apply(List{BlastHole}, List{DesignTraceEntry}, double, int)"/>.
    /// </summary>
    internal static void Apply(List<BlastHole> holes, List<DesignTraceEntry> trace, DesignInput input)
    {
        Apply(holes, trace, input.MaxChargePerDelay, input.CutIntervalMs);
        if (!DetonatorSeriesCatalog.IsDefaultPlan(input))
        {
            SiteDelayRetimer.Apply(holes, trace, input);
        }
    }

    internal static void Apply(List<BlastHole> holes, List<DesignTraceEntry> trace, double maxChargePerDelay, int cutIntervalMs = 0)
    {
        if (holes.Count == 0) return;

        int order = 0;
        List<(string Zone, DetonatorAssignment Det, int HoleCount)> plan = [];

        // Relief holes: uncharged, no detonator.
        foreach (BlastHole h in holes.Where(h => h.Group == HoleGroupType.Empty))
        {
            h.DelayNumber = 0;
            h.DelayTimeMs = 0;
        }

        // ---- Cut: MS numbers, 50 ms apart on the parallel cut, 75 ms on the V-cut ----------
        List<BlastHole> cutHoles = holes.Where(h => h.Group == HoleGroupType.Cut).ToList();
        bool parallelCut = cutHoles.Count > 0 && cutHoles.All(IsParallelCutHole);
        int msNumber = 0;
        int lpNumber = 0;
        bool cutOnLp = false;
        double lpStartMs = DetonatorCatalog.LpStartMs;
        double LpStartAfterMs() => Math.Max(DetonatorCatalog.LpStartMs, msNumber * DetonatorCatalog.MsStepMs + DetonatorCatalog.LpStepMs);
        List<(BlastHole Hole, string Label, double TimeMs)> cutOrder = [];
        int cutIntervalCount = 0;
        // ENG-17b: engineer-chosen cut interval (50, 75 or 100 ms) or the method default (OD-2 / DoED).
        bool engineerInterval = IsExplicitCutInterval(cutIntervalMs);
        int parallelStep = engineerInterval ? cutIntervalMs / (int)DetonatorCatalog.MsStepMs : CutIntervalMsNumbers;
        int vCutStep = engineerInterval ? cutIntervalMs / (int)DetonatorCatalog.MsStepMs : VCutIntervalMsNumbers;
        int cutStep = parallelCut ? parallelStep : vCutStep;
        double actualCutIntervalMs = cutStep * DetonatorCatalog.MsStepMs;

        void AssignCutBatch(List<BlastHole> batch, string zoneName)
        {
            DetonatorAssignment det;
            int step = cutStep;
            if (!cutOnLp && msNumber + step > MaxMsNumber)
            {
                // ENG-17 / OD-2: the MS series ends at number 20, so the rest of the cut continues on LP.
                cutOnLp = true;
                lpStartMs = LpStartAfterMs();
            }
            if (cutOnLp)
            {
                det = LongPeriod(++lpNumber, lpStartMs);
            }
            else
            {
                msNumber += step; // default: parallel cut 2 x 25 = 50 ms (OD-2); V-cut 3 x 25 = 75 ms (DoED guidance)
                det = DetonatorCatalog.ShortDelay(msNumber);
            }
            order++;
            AssignZone(batch, det, order);
            cutIntervalCount++;
            plan.Add((zoneName, det, batch.Count));
            foreach (BlastHole h in batch) cutOrder.Add((h, det.Label, det.NominalTimeMs));
        }

        if (parallelCut)
        {
            foreach (IGrouping<int, BlastHole> stage in cutHoles.GroupBy(CutStageRank).OrderBy(g => g.Key))
            {
                // Quadrangles 1-2: one hole per interval; later quadrangles: opposite pairs share one interval.
                int perInterval = stage.Key <= 2 ? 1 : 2;
                int split = 0;
                foreach (List<BlastHole> group in ParallelCutIntervalGroups(stage.ToList(), cutHoles, perInterval))
                {
                    foreach (List<BlastHole> batch in SplitByCharge(group, maxChargePerDelay))
                    {
                        split++;
                        AssignCutBatch(batch, $"Cut stage {stage.Key}{SplitSuffix(split)}");
                    }
                }
            }
        }
        else
        {
            foreach (IGrouping<int, BlastHole> stage in cutHoles.GroupBy(CutStageRank).OrderBy(g => g.Key))
            {
                int split = 0;
                foreach (List<BlastHole> batch in SplitByCharge(stage.OrderBy(h => h.Y).ThenBy(h => h.X), maxChargePerDelay))
                {
                    split++;
                    AssignCutBatch(batch, $"Cut stage {stage.Key}{SplitSuffix(split)}");
                }
            }
        }
        if (!cutOnLp) lpStartMs = LpStartAfterMs();

        if (cutOnLp)
        {
            trace.Add(new DesignTraceEntry("Cut continues on LP series", lpNumber, "intervals",
                $"MS series ends at number {MaxMsNumber}; the last {lpNumber} cut interval(s) use LP-1..LP-{lpNumber} (250 ms apart, time offset {lpStartMs:0} ms) and every later zone fires after them (OD-2)",
                CutFiringSource));
        }

        if (parallelCut)
        {
            CultureInfo ic = CultureInfo.InvariantCulture;
            trace.Add(new DesignTraceEntry("Cut firing order", cutIntervalCount, "intervals",
                "NTNU parallel cut: quadrangles 1-2 one hole per interval (lowest hole, its opposite, then the remaining pair); quadrangles 3+ symmetric opposite pairs per interval; relief holes at interval 0. Order: " +
                string.Join("; ", cutOrder.Select(c => $"{c.Hole.HoleId} {c.Label} {c.TimeMs.ToString("0", ic)} ms")),
                CutFiringSource));
            string basis = engineerInterval ? "engineer input" : "method default (OD-2 / DoED)";
            trace.Add(new DesignTraceEntry("Cut interval spacing", actualCutIntervalMs, "ms",
                $"Every {cutStep} MS number(s) = {actualCutIntervalMs:0} ms, basis: {basis}. Default is every 2nd MS number = 50 ms, owner decision OD-2 (2026-12-07), so quadrangles 1-2 stay on the MS series (numbers 0-20). NTNU 2A-05 sec. 5.11 gives 50-100 ms; Sandvik gives 75-100 ms as normal and Holmberg advises against < 100 ms without trials, so field trials are advised",
                CutFiringSource));
        }
        else if (cutHoles.Count > 0)
        {
            trace.Add(new DesignTraceEntry("Cut firing order (V-cut)", cutIntervalCount, "intervals",
                "V-cut path unchanged: each V pair / stage still fires pairwise on one interval so the pair forms the wedge",
                CutFiringSource));
        }

        // ---- Easers, explicit production rings, then row-nearest-contour -------------------
        // Auxiliary is a storage group, not one firing zone. Wedge easers/cut spreaders must
        // open before general stoping; only the explicitly tagged second-contour row fires
        // after stoping and before the smooth contour.
        BlastHole? anyCut = holes.FirstOrDefault(h => h.Group == HoleGroupType.Cut);
        double cx = anyCut?.X ?? 0, cy = anyCut?.Y ?? 0;
        void AssignRings(IEnumerable<BlastHole> zoneHoles, string zoneName)
        {
            foreach (IGrouping<int, BlastHole> ring in zoneHoles
                .GroupBy(h => (int)(Distance(h, cx, cy) / 1.0))
                .OrderBy(g => g.Key))
            {
                int split = 0;
                foreach (List<BlastHole> batch in SplitByCharge(ring.OrderBy(h => h.Y).ThenBy(h => h.X), maxChargePerDelay))
                {
                    lpNumber++;
                    DetonatorAssignment det = LongPeriod(lpNumber, lpStartMs);
                    order++;
                    AssignZone(batch, det, order);
                    split++;
                    plan.Add(($"{zoneName} ring {ring.Key + 1}{SplitSuffix(split)}", det, batch.Count));
                }
            }
        }

        double previousProductionIntervalCharge = 0;
        void AssignProductionRing(IEnumerable<BlastHole> ringHoles, string zoneName)
        {
            List<BlastHole> ring = ringHoles.ToList();
            if (ring.Count == 0) return;
            double ringCharge = ring.Sum(h => h.ChargeKg);
            int continuityBatchCount = previousProductionIntervalCharge > 1e-9
                ? Math.Max(1, (int)Math.Ceiling(ringCharge / (4.0 * previousProductionIntervalCharge)))
                : 1;
            int split = 0;
            foreach (List<BlastHole> batch in SplitRingSymmetrically(ring, maxChargePerDelay, continuityBatchCount))
            {
                lpNumber++;
                DetonatorAssignment det = LongPeriod(lpNumber, lpStartMs);
                order++;
                AssignZone(batch, det, order);
                split++;
                plan.Add(($"{zoneName}{SplitSuffix(split)}", det, batch.Count));
                previousProductionIntervalCharge = batch.Sum(h => h.ChargeKg);
            }
        }

        List<BlastHole> earlyAuxiliary = holes.Where(h =>
            h.Group == HoleGroupType.Auxiliary &&
            !h.Remarks.Contains("second contour", StringComparison.OrdinalIgnoreCase)).ToList();
        List<BlastHole> explicitStoping = holes.Where(h =>
            h.Group == HoleGroupType.Stoping && h.ProductionRingIndex > 0).ToList();
        List<BlastHole> legacyStoping = holes.Where(h =>
            h.Group == HoleGroupType.Stoping && h.ProductionRingIndex < 0).ToList();
        List<BlastHole> rowNearestContour = holes.Where(h =>
            h.Group == HoleGroupType.Auxiliary &&
            h.Remarks.Contains("second contour", StringComparison.OrdinalIgnoreCase)).ToList();

        AssignRings(earlyAuxiliary, "Cut development/easer");
        foreach (IGrouping<int, BlastHole> ring in explicitStoping
            .GroupBy(h => h.ProductionRingIndex)
            .OrderByDescending(g => g.Key))
        {
            AssignProductionRing(ring, $"Stoping ring {ring.Key}");
        }
        AssignRings(legacyStoping, "Stoping");

        List<BlastHole> explicitRowNearest = rowNearestContour
            .Where(h => h.ProductionRingIndex == 0).ToList();
        List<BlastHole> legacyRowNearest = rowNearestContour
            .Where(h => h.ProductionRingIndex < 0).ToList();
        AssignProductionRing(explicitRowNearest, "Row nearest contour ring R");
        AssignRings(legacyRowNearest, "Row nearest contour");

        // ---- Contour: walls one interval, crown the next (minimum scatter inside each) ----
        List<BlastHole> contour = holes.Where(h => h.Group == HoleGroupType.Contour).ToList();
        List<BlastHole> wallContour = contour.Where(h => !IsCrown(h)).ToList();
        List<BlastHole> crownContour = contour.Where(IsCrown).ToList();
        if (wallContour.Count > 0)
        {
            int split = 0;
            foreach (List<BlastHole> batch in SplitByCharge(wallContour.OrderBy(h => h.Y).ThenBy(h => h.X), maxChargePerDelay))
            {
                DetonatorAssignment det = LongPeriod(++lpNumber, lpStartMs);
                order++;
                AssignZone(batch, det, order);
                split++;
                plan.Add(($"Wall contour (minimum scatter){SplitSuffix(split)}", det, batch.Count));
            }
        }
        if (crownContour.Count > 0)
        {
            int split = 0;
            foreach (List<BlastHole> batch in SplitByCharge(crownContour.OrderBy(h => h.X), maxChargePerDelay))
            {
                DetonatorAssignment det = LongPeriod(++lpNumber, lpStartMs);
                order++;
                AssignZone(batch, det, order);
                split++;
                plan.Add(($"Crown contour (minimum scatter){SplitSuffix(split)}", det, batch.Count));
            }
        }
        int contourIntervals = contour.Select(h => h.DelayNumber).Distinct().Count();
        trace.Add(new DesignTraceEntry("Contour delay interval count", contourIntervals, "-",
            contourIntervals <= 2
                ? "Walls and crown each use one delay interval"
                : $"{contourIntervals} intervals required because max charge/delay = {maxChargePerDelay:F2} kg split one or both contour zones",
            DetonatorCatalog.Source));

        // ---- Lifters: last; corner lifters very last ---------------------------------------
        List<BlastHole> lifters = holes.Where(h => h.Group == HoleGroupType.Lifter).OrderBy(h => h.X).ToList();
        if (lifters.Count > 0)
        {
            List<BlastHole> corners = lifters.Count >= 4 ? [lifters[0], lifters[^1]] : [];
            List<BlastHole> mainLifters = lifters.Except(corners).ToList();
            int split = 0;
            foreach (List<BlastHole> batch in SplitByCharge(mainLifters, maxChargePerDelay))
            {
                DetonatorAssignment det = LongPeriod(++lpNumber, lpStartMs);
                order++;
                AssignZone(batch, det, order);
                split++;
                plan.Add(($"Lifters{SplitSuffix(split)}", det, batch.Count));
            }
            if (corners.Count > 0)
            {
                int cornerSplit = 0;
                foreach (List<BlastHole> batch in SplitByCharge(corners, maxChargePerDelay))
                {
                    DetonatorAssignment cornerDet = LongPeriod(++lpNumber, lpStartMs);
                    order++;
                    AssignZone(batch, cornerDet, order);
                    cornerSplit++;
                    plan.Add(($"Lifter corner holes (fired last){SplitSuffix(cornerSplit)}", cornerDet, batch.Count));
                }
            }
        }

        // ---- Trace ---------------------------------------------------------------------------
        trace.Add(new DesignTraceEntry("Detonator plan intervals", plan.Count, "-",
            $"Cut on MS series ({(parallelCut ? "parallel cut" : "V-cut")} {actualCutIntervalMs:0} ms separation), production rings/contour/lifters on LP series (250 ms)",
            DetonatorCatalog.Source));
        trace.Add(new DesignTraceEntry("Cooperating-charge window", 8, "ms",
            $"Generated MS gaps are {actualCutIntervalMs:0} ms and LP gaps are 250 ms, both greater than the 8 ms cooperation window; max-charge splitting is applied within each explicit production ring before interval assignment",
            "USBM RI 8507 cooperating-charge basis; DoED Nepal initiation guidance"));
        foreach ((string zone, DetonatorAssignment det, int count) in plan)
        {
            trace.Add(new DesignTraceEntry($"  {zone}", det.NominalTimeMs, "ms",
                $"{det.Label} x {count} hole(s)", DetonatorCatalog.Source));
        }
    }

    /// <summary>
    /// ENG-34: makes <paramref name="hole"/> a member of an existing firing group. Looks for another
    /// non-relief hole with the same DelayNumber; if found, copies DelayNumber, detonator series, interval
    /// number, time and label to the hole and returns true. Delay number 0 is valid only for an Empty
    /// (relief) hole: time 0, interval 0, no label. Otherwise returns false and leaves the hole untouched.
    /// </summary>
    public static bool TryJoinFiringGroup(IEnumerable<BlastHole> pattern, BlastHole hole, int delayNumber)
    {
        if (delayNumber == 0)
        {
            if (!hole.IsEmpty) return false;
            hole.DelayNumber = 0;
            hole.DelayTimeMs = 0;
            hole.DetonatorIntervalNumber = 0;
            hole.DetonatorLabel = "";
            return true;
        }
        BlastHole? donor = pattern.FirstOrDefault(h =>
            !ReferenceEquals(h, hole) && !h.IsEmpty && h.DelayNumber == delayNumber);
        if (donor is null) return false;
        hole.DelayNumber = donor.DelayNumber;
        hole.DetonatorSeries = donor.DetonatorSeries;
        hole.DetonatorIntervalNumber = donor.DetonatorIntervalNumber;
        hole.DelayTimeMs = donor.DelayTimeMs;
        hole.DetonatorLabel = donor.DetonatorLabel;
        return true;
    }

    /// <summary>ENG-34: the hole's DelayTimeMs when above 0, else the DetonatorCatalog time of its own series
    /// and interval number. Writes nothing.</summary>
    public static double NominalDelayTimeMs(BlastHole hole)
    {
        if (hole.DelayTimeMs > 0) return hole.DelayTimeMs;
        int interval = Math.Max(0, hole.DetonatorIntervalNumber);
        return (hole.DetonatorSeries == DetonatorSeries.LongPeriod
            ? DetonatorCatalog.LongPeriod(interval)
            : DetonatorCatalog.ShortDelay(interval)).NominalTimeMs;
    }

    private static void AssignZone(IEnumerable<BlastHole> zone, DetonatorAssignment det, int order)
    {
        foreach (BlastHole h in zone)
        {
            h.DelayNumber = order;
            h.DelayTimeMs = det.NominalTimeMs;
            h.DetonatorIntervalNumber = det.IntervalNumber;
            h.DetonatorSeries = det.Series;
            // Drawing convention (Nepal/India practice): MS cut delays as plain numbers,
            // LP intervals as Roman numerals (matches owner-supplied reference drawings).
            h.DetonatorLabel = det.Series == DetonatorSeries.ShortDelayMs25
                ? det.IntervalNumber.ToString()
                : ToRoman(det.IntervalNumber);
            if (!h.Remarks.Contains(det.Label, StringComparison.OrdinalIgnoreCase))
            {
                h.Remarks = string.IsNullOrWhiteSpace(h.Remarks) ? det.Label : $"{h.Remarks}; det {det.Label}";
            }
        }
    }

    internal static string ToRoman(int value)
    {
        if (value <= 0) return value.ToString();
        (int Value, string Symbol)[] map = [(50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I")];
        System.Text.StringBuilder sb = new();
        foreach ((int v, string s) in map)
        {
            while (value >= v) { sb.Append(s); value -= v; }
        }
        return sb.ToString();
    }

    /// <summary>NTNU parallel cut: 2 MS numbers = 50 ms (owner decision OD-2, 2026-12-07).</summary>
    private const int CutIntervalMsNumbers = 2;
    /// <summary>V-cut: 3 MS numbers = 75 ms, unchanged. DoED firing-sequence guidance, independently
    /// matched by Sandvik Rock Excavation Handbook p.225 (75-100 ms normal for the cut).</summary>
    private const int VCutIntervalMsNumbers = 3;
    /// <summary>MS series is numbered 0..20 (DetonatorCatalog).</summary>
    private const int MaxMsNumber = 20;
    /// <summary>Nominal cut interval spacing: 3 MS numbers x 25 ms.</summary>
    internal const double CutIntervalMs = CutIntervalMsNumbers * DetonatorCatalog.MsStepMs;

    /// <summary>True for the explicit cut intervals the engineer may choose (multiples of the MS step
    /// inside NTNU 2A-05 sec. 5.11's 50-100 ms band); 0 or anything else uses the method default.</summary>
    internal static bool IsExplicitCutInterval(int ms) => ms is 50 or 75 or 100;
    internal const string CutFiringSource = "NTNU 2A-05 sec. 5.11 and Fig. 5.1; Sandvik Rock Excavation Handbook p.225; DoED firing-sequence guidance";

    private static bool IsParallelCutHole(BlastHole h) =>
        h.Remarks.StartsWith("Four-section parallel cut", StringComparison.OrdinalIgnoreCase) || IncrementalCutStage(h) > 0;

    /// <summary>ENG-22: stage number (1-based firing rank) of an NTNU incremental cut hole, 0 for any other hole.</summary>
    internal static int IncrementalCutStage(BlastHole h)
    {
        const string marker = "NTNU incremental cut stage ";
        if (!h.Remarks.StartsWith(marker, StringComparison.OrdinalIgnoreCase)) return 0;
        int i = marker.Length, start = i;
        while (i < h.Remarks.Length && char.IsDigit(h.Remarks[i])) i++;
        return i > start && int.TryParse(h.Remarks[start..i], out int n) ? n : 0;
    }

    /// <summary>
    /// ENG-17: firing groups of one parallel-cut stage. Holes are paired through the cut centre
    /// (centroid of quadrangle 1); each pair is ordered lower hole first. perInterval 1 gives one hole per
    /// group (lower, opposite, next pair...), 2 gives one group per opposite pair.
    /// </summary>
    private static List<List<BlastHole>> ParallelCutIntervalGroups(List<BlastHole> stage, List<BlastHole> allCut, int perInterval)
    {
        List<BlastHole> first = allCut.Where(h => CutStageRank(h) == 1).ToList();
        List<BlastHole> centreSet = first.Count > 0 ? first : allCut;
        double cx = centreSet.Average(h => h.X), cy = centreSet.Average(h => h.Y);
        List<BlastHole> pool = stage.OrderBy(h => Math.Round(Distance(h, cx, cy), 2)).ThenBy(h => h.Y).ThenBy(h => h.X).ToList();
        List<List<BlastHole>> pairs = [];
        while (pool.Count > 0)
        {
            BlastHole lower = pool[0];
            pool.RemoveAt(0);
            List<BlastHole> pair = [lower];
            if (pool.Count > 0)
            {
                BlastHole opposite = pool.OrderBy(o => Math.Pow(o.X - (2 * cx - lower.X), 2) + Math.Pow(o.Y - (2 * cy - lower.Y), 2)).First();
                pool.Remove(opposite);
                pair.Add(opposite);
                pair = pair.OrderBy(h => h.Y).ThenBy(h => h.X).ToList();
            }
            pairs.Add(pair);
        }
        // Pool was sorted by radius then Y; a pair's first hole is the lowest remaining one of its radius.
        return perInterval == 1 ? pairs.SelectMany(p => p).Select(h => new List<BlastHole> { h }).ToList() : pairs;
    }

    private static int CutStageRank(BlastHole hole)
    {
        // Two-stage field V (ENG-1): outer full-depth V fires on the cut delay after the inner V.
        if (hole.Remarks.StartsWith("Field V stage 2", StringComparison.OrdinalIgnoreCase)) return 5;

        int incremental = IncrementalCutStage(hole);
        if (incremental > 0) return incremental;

        if (hole.Remarks.Contains("wedge", StringComparison.OrdinalIgnoreCase))
        {
            if (hole.Remarks.Contains("helper V", StringComparison.OrdinalIgnoreCase) ||
                hole.Remarks.Contains("baby V", StringComparison.OrdinalIgnoreCase))
            {
                return 1;
            }

            int pair = ParseVPairNumber(hole.Remarks);
            if (pair > 0)
            {
                return pair + 1;
            }
        }

        return hole.Remarks.Contains("first", StringComparison.OrdinalIgnoreCase) ? 1
            : hole.Remarks.Contains("second", StringComparison.OrdinalIgnoreCase) ? 2
            : hole.Remarks.Contains("third", StringComparison.OrdinalIgnoreCase) ? 3
            : 4;
    }

    private static int ParseVPairNumber(string remarks)
    {
        const string marker = "V pair ";
        int index = remarks.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (index < 0) return 0;
        index += marker.Length;
        int start = index;
        while (index < remarks.Length && char.IsDigit(remarks[index]))
        {
            index++;
        }

        return index > start && int.TryParse(remarks[start..index], out int pair) ? pair : 0;
    }

    private static bool IsCrown(BlastHole hole) => hole.Remarks.Contains("crown", StringComparison.OrdinalIgnoreCase);

    private static double Distance(BlastHole h, double cx, double cy) =>
        Math.Sqrt(Math.Pow(h.X - cx, 2) + Math.Pow(h.Y - cy, 2));

    private static DetonatorAssignment LongPeriod(int intervalNumber, double lpStartMs) =>
        new($"LP-{intervalNumber}", DetonatorSeries.LongPeriod, intervalNumber, lpStartMs + intervalNumber * DetonatorCatalog.LpStepMs);

    private static IEnumerable<List<BlastHole>> SplitByCharge(IEnumerable<BlastHole> holes, double maxChargePerDelay)
    {
        List<BlastHole> ordered = holes.ToList();
        if (maxChargePerDelay <= 0 || ordered.Sum(h => h.ChargeKg) <= maxChargePerDelay + 1e-9)
        {
            if (ordered.Count > 0) yield return ordered;
            yield break;
        }

        List<BlastHole> batch = [];
        double batchCharge = 0;
        foreach (BlastHole hole in ordered)
        {
            if (batch.Count > 0 && batchCharge + hole.ChargeKg > maxChargePerDelay + 1e-9)
            {
                yield return batch;
                batch = [];
                batchCharge = 0;
            }

            batch.Add(hole);
            hole.Remarks = AppendRemark(hole.Remarks, $"Delay split for max charge/delay {maxChargePerDelay:F2} kg");
            batchCharge += hole.ChargeKg;
        }

        if (batch.Count > 0) yield return batch;
    }

    /// <summary>
    /// Splits one explicit production ring into balanced, mirror-aware delay batches. Normal
    /// tunnel rounds keep 4-12 holes per LP interval where charge capacity permits; an unusually
    /// tight charge limit falls back to the safety-first sequential splitter.
    /// </summary>
    private static IEnumerable<List<BlastHole>> SplitRingSymmetrically(
        IEnumerable<BlastHole> holes,
        double maxChargePerDelay,
        int minimumBatchCount = 1)
    {
        List<BlastHole> ring = holes.OrderBy(h => h.ProductionRingStation).ToList();
        if (ring.Count == 0) yield break;

        double totalCharge = ring.Sum(h => h.ChargeKg);
        int byCharge = maxChargePerDelay > 0
            ? Math.Max(1, (int)Math.Ceiling(totalCharge / maxChargePerDelay))
            : 1;
        int byCount = Math.Max(1, (int)Math.Ceiling(ring.Count / 12.0));
        int batchCount = Math.Max(Math.Max(byCharge, byCount), Math.Max(1, minimumBatchCount));

        List<List<BlastHole>> mirrorUnits = MirrorUnits(ring);
        if (maxChargePerDelay > 0 && mirrorUnits.Any(unit => unit.Sum(h => h.ChargeKg) > maxChargePerDelay + 1e-9))
        {
            foreach (List<BlastHole> fallback in SplitByCharge(ring, maxChargePerDelay)) yield return fallback;
            yield break;
        }

        int maxBalancedBatches = Math.Max(1, mirrorUnits.Count);
        List<List<BlastHole>> batches = [];
        bool balanced = false;
        for (int candidateCount = Math.Min(batchCount, maxBalancedBatches);
             candidateCount <= maxBalancedBatches;
             candidateCount++)
        {
            List<List<BlastHole>> candidate = Enumerable.Range(0, candidateCount)
                .Select(_ => new List<BlastHole>()).ToList();
            foreach (List<BlastHole> unit in mirrorUnits.OrderByDescending(u => u.Sum(h => h.ChargeKg)))
            {
                List<BlastHole> target = candidate
                    .OrderBy(batch => batch.Sum(h => h.ChargeKg))
                    .ThenBy(batch => batch.Count)
                    .First();
                target.AddRange(unit);
            }

            bool chargeOk = maxChargePerDelay <= 0 ||
                candidate.All(batch => batch.Sum(h => h.ChargeKg) <= maxChargePerDelay + 1e-9);
            bool countOk = ring.Count <= 1 || candidate.All(batch => batch.Count >= 2);
            if (!chargeOk || !countOk) continue;
            batches = candidate;
            balanced = true;
            break;
        }

        if (!balanced)
        {
            // Only reached when a single mirror unit itself exceeds the configured safety limit.
            foreach (List<BlastHole> fallback in SplitByCharge(ring, maxChargePerDelay)) yield return fallback;
            yield break;
        }

        foreach (List<BlastHole> batch in batches.Where(b => b.Count > 0)
            .OrderBy(b => b.Min(h => h.ProductionRingStation)))
        {
            yield return batch.OrderBy(h => h.ProductionRingStation).ToList();
        }
    }

    private static List<List<BlastHole>> MirrorUnits(List<BlastHole> ring)
    {
        List<List<BlastHole>> units = [];
        List<BlastHole> remaining = [.. ring];
        while (remaining.Count > 0)
        {
            BlastHole first = remaining[0];
            remaining.RemoveAt(0);
            if (Math.Abs(first.X) <= 0.002)
            {
                units.Add([first]);
                continue;
            }

            BlastHole? mirror = remaining
                .Where(h => Math.Sign(h.X) != Math.Sign(first.X))
                .OrderBy(h => Math.Abs(h.X + first.X) + Math.Abs(h.Y - first.Y))
                .FirstOrDefault();
            if (mirror is not null && Math.Abs(mirror.X + first.X) <= 0.01 && Math.Abs(mirror.Y - first.Y) <= 0.01)
            {
                remaining.Remove(mirror);
                units.Add([first, mirror]);
            }
            else
            {
                units.Add([first]);
            }
        }
        return units;
    }

    private static string SplitSuffix(int splitIndex) => splitIndex <= 1 ? "" : $" split {splitIndex}";

    private static string AppendRemark(string remarks, string addition) =>
        string.IsNullOrWhiteSpace(remarks)
            ? addition
            : remarks.Contains(addition, StringComparison.OrdinalIgnoreCase) ? remarks : $"{remarks}; {addition}";
}
