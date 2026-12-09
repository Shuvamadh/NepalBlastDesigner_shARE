using System.Text.RegularExpressions;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Engine;

/// <summary>
/// ENG-21: puts the firing groups of the optimal plan onto real detonator numbers - a named series, a
/// custom series typed from the supplier datasheet, or only the numbers the site has in stock.
///
/// The firing ORDER and the grouping into intervals are those of <see cref="DetonatorPlanEngine"/>;
/// only times and labels change, unless the stock runs out. Then neighbouring groups of the same zone
/// are combined onto one number first (W126, lightest pair first); if that is still not enough, a
/// group shares the previous number and fires with it (W124, an error).
///
/// Gap rules, all from the DoED firing-sequence guidance already used by the plan (sec. 3, p. 104):
///  - cut intervals: aim for at least 75 ms (75-100 ms normally used); 60 ms is the lower bound;
///  - intervals after the cut: aim for at least 100 ms (stoping 100-500 ms);
///  - never closer than the 8 ms cooperating-charge window (USBM RI 8507).
/// The smallest stocked number meeting the aim is taken, so the plan keeps the most numbers for later
/// groups; when no number meets the aim the latest remaining number is taken and a gap below the
/// minimum is reported (W125). Cut stages move to LP numbers when the MS stock is used up.
/// </summary>
public static class SiteDelayRetimer
{
    public const string ShortageTraceItem = "Site delay stock shortage";
    public const string ShortCutGapTraceItem = "Cut intervals closer than 60 ms";
    public const string CombinedTraceItem = "Firing groups combined to fit the stock";
    public const string ShortProductionGapTraceItem = "Intervals after the cut closer than 100 ms";

    public const double CutGapAimMs = 75;
    public const double CutGapMinimumMs = 60;
    public const double ProductionGapAimMs = 100;
    public const double CooperationWindowMs = 8;

    private const string GapSource = "DoED Nepal guideline sec. 3 firing sequence (cut 60-100 ms, stoping 100-500 ms); USBM RI 8507 8 ms window";

    private static readonly Regex DetonatorLabelPattern = new(@"\b(MS|LP)-\d+\b", RegexOptions.CultureInvariant);

    public static void Apply(List<BlastHole> holes, List<DesignTraceEntry> trace, DesignInput input)
    {
        List<IGrouping<int, BlastHole>> groups = holes
            .Where(h => !h.IsEmpty && h.DelayNumber > 0)
            .GroupBy(h => h.DelayNumber)
            .OrderBy(g => g.Key)
            .ToList();
        if (groups.Count == 0) return;

        double optimalLastMs = groups.Max(g => g.Max(h => h.DelayTimeMs));
        DetonatorSeriesDefinition ms = DetonatorSeriesCatalog.ResolveShortDelay(input);
        DetonatorSeriesDefinition lp = DetonatorSeriesCatalog.ResolveLongPeriod(input);
        List<DetonatorDelayStep> msCandidates = Candidates(ms, input.UseSiteDelayStock ? input.SiteStockMsNumbers : "", out List<int> msNotInSeries);
        List<DetonatorDelayStep> lpCandidates = Candidates(lp, input.UseSiteDelayStock ? input.SiteStockLpNumbers : "", out List<int> lpNotInSeries);

        trace.Add(new DesignTraceEntry("Firing plan delay series", groups.Count, "intervals",
            $"{(input.UseSiteDelayStock ? "Site delay stock" : "Optimal plan on the selected series")}: MS = {ms.DisplayName}; LP = {lp.DisplayName}. Firing order and groups unchanged from the optimal plan; times and labels taken from the series",
            $"{ms.Source} | {lp.Source}"));
        if (input.UseSiteDelayStock)
        {
            trace.Add(new DesignTraceEntry("Site delay stock (MS numbers usable)", msCandidates.Count, "numbers",
                msCandidates.Count > 0 ? DetonatorSeriesCatalog.FormatNumberSet(msCandidates.Select(s => s.Number)) : "none",
                "Engineer input (site magazine stock)"));
            trace.Add(new DesignTraceEntry("Site delay stock (LP numbers usable)", lpCandidates.Count, "numbers",
                lpCandidates.Count > 0 ? DetonatorSeriesCatalog.FormatNumberSet(lpCandidates.Select(s => s.Number)) : "none",
                "Engineer input (site magazine stock)"));
            if (msNotInSeries.Count + lpNotInSeries.Count > 0)
            {
                trace.Add(new DesignTraceEntry("Stock numbers not in the selected series (ignored)", msNotInSeries.Count + lpNotInSeries.Count, "numbers",
                    $"MS: {DetonatorSeriesCatalog.FormatNumberSet(msNotInSeries)}; LP: {DetonatorSeriesCatalog.FormatNumberSet(lpNotInSeries)}",
                    "Engineer input checked against the selected series"));
            }
        }

        // Firing units start as the optimal plan's groups. When the stock is too short, neighbouring
        // groups of the same zone (two contour splits, two easer rings ...) are combined first - lightest
        // pair first - so lifters never have to share the contour's number while a same-zone pair could.
        List<List<BlastHole>> units = [.. groups.Select(g => g.ToList())];
        int combined = 0;
        while (Run(units, msCandidates, lpCandidates, ms, lp, trace: null).Shortage > 0)
        {
            int best = -1;
            double bestCharge = double.MaxValue;
            for (int k = 0; k + 1 < units.Count; k++)
            {
                if (IsCut(units[k]) || IsCut(units[k + 1]) || Zone(units[k]) != Zone(units[k + 1])) continue;
                double charge = units[k].Sum(h => h.ChargeKg) + units[k + 1].Sum(h => h.ChargeKg);
                bool withinLimit = input.MaxChargePerDelay <= 0 || charge <= input.MaxChargePerDelay + 1e-9;
                double score = withinLimit ? charge : 1e6 + charge;
                if (score < bestCharge) { bestCharge = score; best = k; }
            }
            if (best < 0) break;
            units[best].AddRange(units[best + 1]);
            units.RemoveAt(best + 1);
            combined++;
        }

        RunResult result = Run(units, msCandidates, lpCandidates, ms, lp, trace);

        double lastMs = holes.Where(h => !h.IsEmpty && h.DelayNumber > 0).Select(h => h.DelayTimeMs).DefaultIfEmpty(0).Max();
        trace.Add(new DesignTraceEntry("Round firing duration (this plan)", lastMs, "ms",
            $"Optimal plan on the generic series lasts {optimalLastMs:0} ms; this plan uses {result.Intervals} interval(s) for {groups.Count} firing group(s)",
            GapSource));
        trace.Add(new DesignTraceEntry(CombinedTraceItem, combined, "groups",
            combined == 0 ? "No firing groups had to be combined" : $"{combined} pair(s) of neighbouring same-zone groups combined onto one number to fit the stock",
            GapSource));
        trace.Add(new DesignTraceEntry(ShortageTraceItem, result.Shortage, "intervals",
            result.Shortage == 0 ? "Every firing unit has its own detonator number" : $"{result.Shortage} firing group(s) had no free later number and share the previous one",
            GapSource));
        trace.Add(new DesignTraceEntry(ShortCutGapTraceItem, result.ShortCutGaps, "intervals",
            result.CutOnLp > 0 ? $"{result.CutOnLp} cut interval(s) moved to LP numbers because no later MS number was available" : "Cut gap aim 75 ms, minimum 60 ms",
            GapSource));
        trace.Add(new DesignTraceEntry(ShortProductionGapTraceItem, result.ShortProductionGaps, "intervals",
            "Aim 100 ms between intervals after the cut", GapSource));
    }

    private readonly record struct RunResult(int Shortage, int ShortCutGaps, int ShortProductionGaps, int CutOnLp, int Intervals);

    /// <summary>
    /// Walks the firing units in order and gives each the next usable number. With <paramref name="trace"/>
    /// null it only counts (dry run); otherwise it writes the holes and the per-interval trace.
    /// </summary>
    private static RunResult Run(List<List<BlastHole>> units, List<DetonatorDelayStep> msCandidates, List<DetonatorDelayStep> lpCandidates,
        DetonatorSeriesDefinition ms, DetonatorSeriesDefinition lp, List<DesignTraceEntry>? trace)
    {
        bool write = trace is not null;
        int msIndex = 0, lpIndex = 0;
        double previousMs = 0;
        bool anyAssigned = false;
        (DetonatorDelayStep Step, DetonatorSeries Series)? previous = null;
        int shortage = 0, shortCutGaps = 0, shortProductionGaps = 0, cutOnLp = 0;
        int order = 0;
        foreach (List<BlastHole> unit in units)
        {
            bool isCut = IsCut(unit);
            (DetonatorDelayStep Step, DetonatorSeries Series)? pick = null;
            if (isCut)
            {
                // Cut: an MS number that keeps the 75 ms aim, else an LP number that does, else the
                // widest gap left in MS, else in LP.
                if (Pick(msCandidates, ref msIndex, previousMs, CutGapAimMs, fallback: false) is DetonatorDelayStep m1)
                    pick = (m1, DetonatorSeries.ShortDelayMs25);
                else if (Pick(lpCandidates, ref lpIndex, previousMs, CutGapAimMs, fallback: false) is DetonatorDelayStep l1)
                    pick = (l1, DetonatorSeries.LongPeriod);
                else if (Pick(msCandidates, ref msIndex, previousMs, CutGapAimMs, fallback: true) is DetonatorDelayStep m2)
                    pick = (m2, DetonatorSeries.ShortDelayMs25);
                else if (Pick(lpCandidates, ref lpIndex, previousMs, CutGapAimMs, fallback: true) is DetonatorDelayStep l2)
                    pick = (l2, DetonatorSeries.LongPeriod);
                if (pick?.Series == DetonatorSeries.LongPeriod) cutOnLp++;
            }
            else if (Pick(lpCandidates, ref lpIndex, previousMs, ProductionGapAimMs, fallback: true) is DetonatorDelayStep l)
            {
                pick = (l, DetonatorSeries.LongPeriod);
            }

            string note;
            if (pick is null)
            {
                shortage++;
                if (previous is null)
                {
                    // Nothing usable at all: keep the optimal generic times so the drawing is still readable.
                    order++;
                    if (write)
                    {
                        trace!.Add(new DesignTraceEntry($"  Interval {order}: {DescribeGroup(unit)}", unit[0].DelayTimeMs, "ms",
                            $"No usable detonator number in the stock - generic time kept, {unit.Count} hole(s)", GapSource));
                        foreach (BlastHole h in unit) h.DelayNumber = order;
                    }
                    continue;
                }
                pick = previous;
                note = "stock exhausted - shares the previous number and fires with it";
            }
            else
            {
                double gap = pick.Value.Step.NominalMs - previousMs;
                if (!anyAssigned) note = "first interval";
                else if (isCut && gap < CutGapMinimumMs - 1e-9) { shortCutGaps++; note = $"{gap:0} ms after the previous interval (below the 60 ms cut minimum)"; }
                else if (!isCut && gap < ProductionGapAimMs - 1e-9) { shortProductionGaps++; note = $"{gap:0} ms after the previous interval (below the 100 ms aim)"; }
                else note = $"{gap:0} ms after the previous interval";
                order++;
                previousMs = pick.Value.Step.NominalMs;
                anyAssigned = true;
            }
            previous = pick;
            if (!write) continue;

            (DetonatorDelayStep step, DetonatorSeries series) = pick.Value;
            string label = series == DetonatorSeries.ShortDelayMs25 ? $"MS-{step.Number}" : $"LP-{step.Number}";
            foreach (BlastHole h in unit)
            {
                h.DelayNumber = order;
                h.DelayTimeMs = step.NominalMs;
                h.DetonatorIntervalNumber = step.Number;
                h.DetonatorSeries = series;
                h.DetonatorLabel = series == DetonatorSeries.ShortDelayMs25
                    ? step.Number.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : DetonatorPlanEngine.ToRoman(step.Number);
                h.Remarks = DetonatorLabelPattern.IsMatch(h.Remarks)
                    ? DetonatorLabelPattern.Replace(h.Remarks, label)
                    : string.IsNullOrWhiteSpace(h.Remarks) ? label : $"{h.Remarks}; det {label}";
            }
            trace!.Add(new DesignTraceEntry($"  Interval {order}: {DescribeGroup(unit)}", step.NominalMs, "ms",
                $"{label} x {unit.Count} hole(s); {note}", series == DetonatorSeries.ShortDelayMs25 ? ms.Source : lp.Source));
        }
        return new RunResult(shortage, shortCutGaps, shortProductionGaps, cutOnLp, order);
    }

    // The plan engine tags cut holes with the MS series and everything after the cut with LP.
    private static bool IsCut(List<BlastHole> unit) => unit[0].DetonatorSeries == DetonatorSeries.ShortDelayMs25;

    private static HoleGroupType Zone(List<BlastHole> unit) =>
        unit.GroupBy(h => h.Group).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().Key;

    /// <summary>Series steps usable for the plan: in stock (when a stock text is given) and later than time 0.</summary>
    private static List<DetonatorDelayStep> Candidates(DetonatorSeriesDefinition series, string stockText, out List<int> notInSeries)
    {
        notInSeries = [];
        IEnumerable<DetonatorDelayStep> steps = series.Steps.Where(s => s.NominalMs > 0);
        if (!string.IsNullOrWhiteSpace(stockText))
        {
            SortedSet<int> stock = DetonatorSeriesCatalog.ParseNumberSet(stockText, out _);
            notInSeries = stock.Where(n => series.Steps.All(s => s.Number != n)).ToList();
            steps = steps.Where(s => stock.Contains(s.Number));
        }
        return steps.OrderBy(s => s.NominalMs).ThenBy(s => s.Number).ToList();
    }

    /// <summary>
    /// The earliest unused step at least <paramref name="aimMs"/> after <paramref name="previousMs"/>. When no
    /// step reaches the aim, the latest remaining step is taken (the widest gap still possible) as long as
    /// it clears the 8 ms window; the earlier ones could never be used later anyway, because times only
    /// increase. Steps are consumed in time order, so a number is never used twice.
    /// </summary>
    private static DetonatorDelayStep? Pick(List<DetonatorDelayStep> candidates, ref int index, double previousMs, double aimMs, bool fallback)
    {
        for (int i = index; i < candidates.Count; i++)
        {
            if (candidates[i].NominalMs >= previousMs + aimMs - 1e-9)
            {
                index = i + 1;
                return candidates[i];
            }
        }
        int last = candidates.Count - 1;
        if (fallback && last >= index && candidates[last].NominalMs > previousMs + CooperationWindowMs)
        {
            index = candidates.Count;
            return candidates[last];
        }
        return null;
    }

    private static string DescribeGroup(IEnumerable<BlastHole> group)
    {
        List<string> parts = group.GroupBy(h => h.Group).OrderBy(g => g.Key)
            .Select(g => $"{g.Key} x{g.Count()}").ToList();
        return string.Join(", ", parts);
    }
}
