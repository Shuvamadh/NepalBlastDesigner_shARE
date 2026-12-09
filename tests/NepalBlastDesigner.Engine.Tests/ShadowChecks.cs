using NepalBlastDesigner.Core;
using System.Globalization;

/// <summary>
/// VAL-8: "shadow" matrix checks, measure first. Each has a NEW check id and can only be PASS, WARN or N/A,
/// never FAIL, so the existing FAIL counts and the exit code do not move. A result that would be a FAIL under
/// the threshold the lead set is written as WARN whose detail starts with "WOULD-FAIL: ". The owner decides
/// later which shadow checks gate. Pure decision functions, so the unit tests can feed them hand-made inputs.
/// </summary>
internal static class ShadowChecks
{
    public const string Tag = "shadow - not gating (VAL-8)";
    public const string WouldFailPrefix = "WOULD-FAIL: ";

    public const string SourceB6R = "lead rule: a shortened pull must be announced (W111/W112); 0.05 m = rounding allowance";
    public const string SourceF1F = "ENGINE_VALIDATION_MATRIX F1 spec, +/-40 % FAIL band";
    public const string SourceF1FActual = "the +/-40 % band is written in BLAST_PATTERN_VERIFICATION_SYSTEM.md sec. F (line 220), not in ENGINE_VALIDATION_MATRIX.md";
    public const string SourceB4P = "lead's choice, same bands as F1; Lee et al. 2002 Eq. 3 / Fauske";
    public const string SourceB1M = "B1 tolerance applied to measured spacing (lead)";
    public const string SourceA13 = "geometry: holes may not intersect at the collar";

    public const double B6RAllowanceM = 0.05;
    public const double F1FWarn = 0.25, F1FWouldFail = 0.40;
    public const double B4PWarn = 0.25, B4PWouldFail = 0.40;
    public const double B1MWarn = 0.05, B1MWouldFail = 1.6 * 0.05; // B1's own tolerance is 5 %
    public const double A13Epsilon = 1e-6; // m

    /// <summary>Ids that are shadow checks. The scorecard legend and the report group by these.</summary>
    public static readonly string[] Ids = ["B6R", "F1F", "B4P", "B1M-Contour", "B1M-Lifter", "B1M-RowNear", "B1M-Stoping", "A13"];
    public static bool IsShadow(string checkId) => Ids.Contains(checkId, StringComparer.Ordinal);

    /// <summary>No FAIL member exists on purpose: a shadow check cannot be built that fails.</summary>
    public enum Band { Pass, Warn, WouldFail, NotApplicable }

    public sealed record Decision(Band Band, string Text, string Source)
    {
        /// <summary>PASS, WARN or N/A. WouldFail maps to WARN.</summary>
        public string Status => Band switch
        {
            Band.Pass => "PASS",
            Band.Warn or Band.WouldFail => "WARN",
            _ => "N/A"
        };

        /// <summary>Starts with "WOULD-FAIL: " for a would-fail; always ends with the tag and the source.</summary>
        public string Detail => (Band == Band.WouldFail ? WouldFailPrefix : "") + Text + $" [{Tag}; source: {Source}]";
    }

    public static VerifyMatrix.CheckResult ToResult(string scenarioId, string category, string checkId, Decision d) =>
        new(scenarioId, category, checkId, d.Status, d.Detail);

    private static string F(double v, string fmt = "F2") => v.ToString(fmt, CultureInfo.InvariantCulture);

    // ---- B6R: delivered advance against the REQUESTED advance (finding 9) ----
    public static Decision B6R(double requested, double delivered, bool announced)
    {
        double shortfall = requested - delivered;
        string text = $"delivered advance={F(delivered)} m, requested={F(requested)} m, shortfall={F(Math.Max(0, shortfall), "F3")} m, W111/W112 {(announced ? "present" : "absent")}";
        if (!(delivered < requested - B6RAllowanceM)) return new(Band.Pass, text, SourceB6R);
        return new(announced ? Band.Warn : Band.WouldFail, text + (announced ? " (shortened and announced)" : " (shortened and NOT announced)"), SourceB6R);
    }

    // ---- F1F: same quantity as F1, FAIL band at 40 % (finding 10) ----
    public static Decision F1F(double worstDeviation, string referenceText)
    {
        string text = $"{referenceText}; worst deviation {F(worstDeviation * 100, "F0")} % (WARN above {F(F1FWarn * 100, "F0")} %, would-fail above {F(F1FWouldFail * 100, "F0")} %); {SourceF1FActual}";
        Band b = worstDeviation > F1FWouldFail ? Band.WouldFail : worstDeviation > F1FWarn ? Band.Warn : Band.Pass;
        return new(b, text, SourceF1F);
    }

    // ---- B4P: engine cut charge concentration vs the published Lee Eq.3 / Fauske value (finding 11) ----
    /// <summary>Published reference = max(Lee Eq. 3, Fauske), the rule the engine used before ENG-4. N/A when the oracle has neither value.</summary>
    public static Decision B4P(double? qCut, double? leeEq3, double? fauske)
    {
        if (qCut is not double q) return new(Band.NotApplicable, "cut charge concentration trace item not found", SourceB4P);
        if (leeEq3 is null && fauske is null) return new(Band.NotApplicable, "the oracle has no published Lee Eq. 3 / Fauske value for this scenario", SourceB4P);
        double reference = Math.Max(leeEq3 ?? 0, fauske ?? 0);
        if (reference <= 0) return new(Band.NotApplicable, "published value is not positive", SourceB4P);
        double dev = Math.Abs(q - reference) / reference;
        string text = $"engine cut q={F(q)} kg/m; published max(Lee Eq.3 {(leeEq3 is double l ? F(l) : "n/a")}, Fauske {(fauske is double f ? F(f) : "n/a")})={F(reference)} kg/m; deviation {F(dev * 100, "F0")} % (WARN above {F(B4PWarn * 100, "F0")} %, would-fail above {F(B4PWouldFail * 100, "F0")} %)";
        Band b = dev > B4PWouldFail ? Band.WouldFail : dev > B4PWarn ? Band.Warn : Band.Pass;
        return new(b, text, SourceB4P);
    }

    // ---- B1M: spacing measured from the collars (finding 8) ----
    /// <summary>Median over the holes of the distance to the nearest other hole of the same set. Needs at least 2 points.</summary>
    public static double MedianNearestNeighbour(IReadOnlyList<(double X, double Y)> pts)
    {
        if (pts.Count < 2) return double.NaN;
        List<double> nn = new(pts.Count);
        for (int i = 0; i < pts.Count; i++)
        {
            double best = double.MaxValue;
            for (int j = 0; j < pts.Count; j++)
            {
                if (i == j) continue;
                double dx = pts[i].X - pts[j].X, dy = pts[i].Y - pts[j].Y;
                best = Math.Min(best, Math.Sqrt(dx * dx + dy * dy));
            }
            nn.Add(best);
        }
        nn.Sort();
        int n = nn.Count;
        return n % 2 == 1 ? nn[n / 2] : 0.5 * (nn[n / 2 - 1] + nn[n / 2]);
    }

    public static Decision B1M(string zone, IReadOnlyList<(double X, double Y)> zoneHoles, double expected, string expectedWhat)
    {
        if (zoneHoles.Count < 3) return new(Band.NotApplicable, $"{zone}: {zoneHoles.Count} hole(s), fewer than 3", SourceB1M);
        if (!(expected > 0)) return new(Band.NotApplicable, $"{zone}: no oracle value ({expectedWhat})", SourceB1M);
        double measured = MedianNearestNeighbour(zoneHoles);
        double dev = Math.Abs(measured - expected) / expected;
        string text = $"{zone}: {zoneHoles.Count} holes, measured median nearest-neighbour distance={F(measured)} m, oracle {expectedWhat}={F(expected)} m, deviation {F(dev * 100, "F1")} % (WARN above {F(B1MWarn * 100, "F0")} %, would-fail above {F(B1MWouldFail * 100, "F0")} %)";
        Band b = dev > B1MWouldFail ? Band.WouldFail : dev > B1MWarn ? Band.Warn : Band.Pass;
        return new(b, text, SourceB1M);
    }

    // ---- A13: no two collars overlap, every pair (finding 18) ----
    public static Decision A13(IReadOnlyList<(string Id, double X, double Y, double DiameterMm)> holes)
    {
        if (holes.Count < 2) return new(Band.NotApplicable, "fewer than 2 holes", SourceA13);
        double worstOverlap = double.MinValue;
        (string Id, double X, double Y, double DiameterMm) wa = default, wb = default;
        double worstSumR = 0, worstDist = 0;
        int overlaps = 0;
        for (int i = 0; i < holes.Count; i++)
        for (int j = i + 1; j < holes.Count; j++)
        {
            double dx = holes[i].X - holes[j].X, dy = holes[i].Y - holes[j].Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            double sumR = (holes[i].DiameterMm + holes[j].DiameterMm) / 2000.0;
            double overlap = sumR - dist;
            if (overlap > A13Epsilon) overlaps++;
            if (overlap > worstOverlap) { worstOverlap = overlap; wa = holes[i]; wb = holes[j]; worstSumR = sumR; worstDist = dist; }
        }
        string pair = $"{wa.Id} <-> {wb.Id}";
        if (worstOverlap > A13Epsilon)
            return new(Band.WouldFail, $"{overlaps} overlapping pair(s); worst {pair} overlaps by {F(worstOverlap * 1000, "F1")} mm (centre distance {F(worstDist, "F3")} m < sum of radii {F(worstSumR, "F3")} m)", SourceA13);
        return new(Band.Pass, $"{holes.Count} holes, no overlap; tightest pair {pair} has {F(-worstOverlap * 1000, "F1")} mm between the hole walls", SourceA13);
    }

    /// <summary>All holes of the design (charged and empty) as collar centre and diameter in mm. A hole without its own diameter takes the input's.</summary>
    public static List<(string Id, double X, double Y, double DiameterMm)> CollarsOf(NepalBlastDesigner.Core.BlastDesign d, NepalBlastDesigner.Core.DesignInput input) =>
        [.. d.Pattern.Holes.Select(h => (h.HoleId, h.X, h.Y, h.Diameter > 0 ? h.Diameter : h.IsEmpty ? input.EmptyHoleDiameter : input.HoleDiameter))];
}
