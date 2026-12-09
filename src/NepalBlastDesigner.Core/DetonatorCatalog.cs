namespace NepalBlastDesigner.Core;

/// <summary>
/// Detonator series used in Nepali and Indian tunnelling practice.
///
/// Basis (recorded with every assignment in the method trace):
///  - DoED Nepal "Guidelines for Estimation of Explosive Quantity for Hydro Tunnel Construction",
///    Table 3-28: non-electric millisecond systems = 25 ms between intervals; non-electric
///    long-period systems = 100-1000 ms between intervals; electronic 1-10000 ms; plain
///    detonator + safety fuse NOT recommended.
///  - Same guideline, firing-sequence text (sec. 3, p. 104): cut needs 60-100 ms between
///    intervals (75-100 ms normally used); first two cut squares one detonator per delay;
///    stoping 100-500 ms; contour with minimum scatter between holes.
///  - Indian practice (Solar/Economic Explosives "shock tube MS and LP series" product lines):
///    MS series in 25 ms steps; LP/TLD series in steps of several hundred ms - matching the
///    DoED ranges. Exact per-number times vary by manufacturer; verify the supplier datasheet.
/// </summary>
public enum DetonatorSeries { ShortDelayMs25, LongPeriod }

public sealed record DetonatorAssignment(string Label, DetonatorSeries Series, int IntervalNumber, double NominalTimeMs);

public static class DetonatorCatalog
{
    public const string Source = "DoED Nepal guideline Table 3-28 + sec. 3 firing-sequence practice; Indian shock-tube MS/LP series convention";

    /// <summary>MS (short delay) interval: 25 ms per number, numbers 0..20.</summary>
    public const double MsStepMs = 25.0;

    /// <summary>LP (long period) interval used here: 250 ms per number (within the DoED 100-1000 ms band).</summary>
    public const double LpStepMs = 250.0;

    /// <summary>Time offset where the LP series takes over from the cut MS numbers.</summary>
    public const double LpStartMs = 500.0;

    public static DetonatorAssignment ShortDelay(int intervalNumber) =>
        new($"MS-{intervalNumber}", DetonatorSeries.ShortDelayMs25, intervalNumber, intervalNumber * MsStepMs);

    public static DetonatorAssignment LongPeriod(int intervalNumber) =>
        new($"LP-{intervalNumber}", DetonatorSeries.LongPeriod, intervalNumber, LpStartMs + intervalNumber * LpStepMs);
}
