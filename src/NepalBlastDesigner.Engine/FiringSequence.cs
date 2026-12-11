using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Engine;

/// <summary>One firing time of a round: every charged hole sharing the same delay time and number.</summary>
/// <param name="TimeMs">Detonator time of the event, ms after initiation.</param>
/// <param name="DelayNumber">Delay (firing group) number.</param>
/// <param name="DetonatorLabel">Drawing label of the detonator, e.g. "3" or "IV".</param>
/// <param name="HoleIndices">Indices into <c>design.Pattern.Holes</c>, ascending.</param>
/// <param name="ChargeKg">Charge fired in this event.</param>
/// <param name="CumulativeChargeKg">Charge fired up to and including this event.</param>
/// <param name="VibrationGroupChargeKg">Largest charge of any 8 ms cooperation window containing this event (charge per delay for vibration).</param>
/// <param name="PpvMmPerS">Scaled-distance PPV of <paramref name="VibrationGroupChargeKg"/>; 0 when the site constants are missing.</param>
public sealed record FiringEvent(
    double TimeMs, int DelayNumber, string DetonatorLabel, IReadOnlyList<int> HoleIndices,
    double ChargeKg, double CumulativeChargeKg, double VibrationGroupChargeKg, double PpvMmPerS);

/// <summary>Ordered firing events of a round plus the holes that never fire (uncharged / empty relief holes).</summary>
public sealed class FiringSequence
{
    public IReadOnlyList<FiringEvent> Events { get; init; } = [];
    /// <summary>Indices of empty/uncharged holes; drawn but never fired.</summary>
    public IReadOnlyList<int> NonFiringHoleIndices { get; init; } = [];
    public double TotalChargeKg { get; init; }
    public double LastEventTimeMs => Events.Count == 0 ? 0 : Events[^1].TimeMs;
    /// <summary>Largest charge of any cooperation window (kg).</summary>
    public double MaxVibrationGroupChargeKg { get; init; }
    public double PpvDistanceM { get; init; }
}

/// <summary>
/// Builds the firing order of a design from its hole delays. Charge per delay uses the 8 ms cooperating-charge
/// window (<see cref="SiteDelayRetimer.CooperationWindowMs"/>, USBM RI 8507); PPV uses the existing
/// scaled-distance law <see cref="DesignEngine.EstimatePpv"/>. Order is time, delay number, hole index.
/// </summary>
public static class FiringSequenceBuilder
{
    public static FiringSequence Build(BlastDesign design)
    {
        List<BlastHole> holes = design.Pattern.Holes;
        List<int> firing = [];
        List<int> idle = [];
        for (int i = 0; i < holes.Count; i++)
            (holes[i].IsEmpty || holes[i].ChargeKg <= 0 ? idle : firing).Add(i);

        var groups = firing
            .GroupBy(i => (Time: Math.Round(holes[i].DelayTimeMs, 3), holes[i].DelayNumber))
            .OrderBy(g => g.Key.Time).ThenBy(g => g.Key.DelayNumber)
            .ToList();

        // Cooperation windows (conservative sliding form of the 8 ms rule): a window may open at any event and
        // takes every event up to 8 ms after it. Each event carries the largest window charge that contains it,
        // so no 8 ms period of the round is under-counted.
        double[] groupCharge = groups.Select(gr => gr.Sum(i => holes[i].ChargeKg)).ToArray();
        double[] windowCharge = new double[groups.Count];
        for (int start = 0; start < groups.Count; start++)
        {
            int end = start;
            double sum = 0;
            while (end < groups.Count && groups[end].Key.Time - groups[start].Key.Time <= SiteDelayRetimer.CooperationWindowMs)
                sum += groupCharge[end++];
            for (int k = start; k < end; k++) windowCharge[k] = Math.Max(windowCharge[k], sum);
        }

        List<FiringEvent> events = [];
        double cumulative = 0;
        for (int g = 0; g < groups.Count; g++)
        {
            List<int> idx = [.. groups[g].OrderBy(i => i)];
            double charge = idx.Sum(i => holes[i].ChargeKg);
            cumulative += charge;
            string label = idx.Select(i => holes[i].DetonatorLabel).FirstOrDefault(l => !string.IsNullOrEmpty(l)) ?? "";
            events.Add(new FiringEvent(groups[g].Key.Time, groups[g].Key.DelayNumber, label, idx, charge, cumulative,
                windowCharge[g], DesignEngine.EstimatePpv(design.Input, windowCharge[g])));
        }

        return new FiringSequence
        {
            Events = events,
            NonFiringHoleIndices = idle,
            TotalChargeKg = cumulative,
            MaxVibrationGroupChargeKg = windowCharge.DefaultIfEmpty(0).Max(),
            PpvDistanceM = design.Input.VibrationDistance
        };
    }
}
