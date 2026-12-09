using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Engine;

/// <summary>
/// Segmented cylindrical-charge Holmberg-Persson near-field PPV model. The charge column is
/// integrated numerically so bottom and column charges may carry different concentrations.
/// This is independent of the far-field site vibration law used for receptors and W013.
/// </summary>
internal static class HolmbergPerssonDamageModel
{
    internal const string Source =
        "Holmberg & Persson 1978/1979 segmented cylindrical-charge PPV method; " +
        "Hustrulid, Iverson & Kuchta, NIOSH DRIFT Software 2.0 (2019), conceptual perimeter-damage design";

    internal static GroupDamagePrediction PredictGroup(DesignInput input, IEnumerable<BlastHole> source, double criticalPpvMms)
    {
        List<BlastHole> holes = [.. source.Where(h => !h.IsEmpty && h.ChargeKg > 0)];
        HoleGroupType group = holes.Count > 0 ? holes[0].Group : HoleGroupType.Stoping;
        // Generated holes in a zone normally share a charge profile. Evaluate each distinct
        // profile once so a design sweep does not solve the same segmented integral dozens of times.
        IEnumerable<BlastHole> representativeProfiles = holes
            .GroupBy(h => (
                Length: Math.Round(h.Length, 2),
                BottomLength: Math.Round(h.BottomChargeLength, 2),
                ColumnLength: Math.Round(h.ColumnChargeLength, 2),
                BottomKg: Math.Round(h.BottomChargeKg, 2),
                ColumnKg: Math.Round(h.ColumnChargeKg, 2),
                Diameter: Math.Round(h.Diameter, 1)))
            .Select(g => g.First());
        double radius = representativeProfiles.Select(h => DamageRadius(input, h, criticalPpvMms)).DefaultIfEmpty(0).Max();
        double chargedLength = holes.Sum(h => Math.Max(0, h.BottomChargeLength) + Math.Max(0, h.ColumnChargeLength));
        double charge = holes.Sum(h => Math.Max(0, h.BottomChargeKg) + Math.Max(0, h.ColumnChargeKg));

        return new GroupDamagePrediction
        {
            Group = group,
            DamageRadiusM = Math.Round(radius, 3),
            AverageLinearChargeKgPerM = Math.Round(chargedLength > 0 ? charge / chargedLength : 0, 3),
            EvaluatedHoleCount = holes.Count
        };
    }

    internal static double DamageRadius(DesignInput input, BlastHole hole, double criticalPpvMms)
    {
        if (criticalPpvMms <= 0 || hole.ChargeKg <= 0) return 0;

        List<ChargeSegment> segments = BuildSegments(input, hole);
        if (segments.Count == 0) return 0;

        double thresholdMps = criticalPpvMms / 1000.0;
        double holeRadius = Math.Max(0.001, hole.Diameter / 2000.0);
        if (MaximumPpvMps(input, segments, holeRadius) < thresholdMps) return 0;

        double low = holeRadius;
        double high = Math.Max(0.1, 2.0 * holeRadius);
        while (high < 25.0 && MaximumPpvMps(input, segments, high) > thresholdMps) high *= 2.0;
        high = Math.Min(25.0, high);

        for (int i = 0; i < 45; i++)
        {
            double mid = 0.5 * (low + high);
            if (MaximumPpvMps(input, segments, mid) > thresholdMps) low = mid;
            else high = mid;
        }
        return 0.5 * (low + high);
    }

    internal static double MaximumPpvMps(DesignInput input, BlastHole hole, double radialDistanceM)
    {
        List<ChargeSegment> segments = BuildSegments(input, hole);
        return segments.Count == 0 ? 0 : MaximumPpvMps(input, segments, radialDistanceM);
    }

    private static double MaximumPpvMps(DesignInput input, IReadOnlyList<ChargeSegment> segments, double radialDistanceM)
    {
        double k = input.DamagePpvConstantK > 0 ? input.DamagePpvConstantK : 0.7;
        double a = input.DamagePpvExponentA > 0 ? input.DamagePpvExponentA : 0.7;
        double b = input.DamagePpvExponentB > 0 ? input.DamagePpvExponentB : 1.5;
        double r2 = Math.Max(1e-8, radialDistanceM * radialDistanceM);
        double exponent = -b / (2.0 * a);
        double maximum = 0;

        // The design radius is the maximum PPV envelope along the loaded column, not the value
        // at one arbitrarily selected axial station.
        int observationStride = Math.Max(1, (int)Math.Ceiling(segments.Count / 12.0));
        for (int observationIndex = 0; observationIndex < segments.Count; observationIndex += observationStride)
        {
            ChargeSegment observation = segments[observationIndex];
            double sum = 0;
            foreach (ChargeSegment source in segments)
            {
                double dz = source.CenterDepthM - observation.CenterDepthM;
                sum += source.LinearChargeKgPerM * source.LengthM * Math.Pow(dz * dz + r2, exponent);
            }
            maximum = Math.Max(maximum, k * Math.Pow(Math.Max(0, sum), a));
        }
        if ((segments.Count - 1) % observationStride != 0)
        {
            ChargeSegment observation = segments[^1];
            double sum = 0;
            foreach (ChargeSegment source in segments)
            {
                double dz = source.CenterDepthM - observation.CenterDepthM;
                sum += source.LinearChargeKgPerM * source.LengthM * Math.Pow(dz * dz + r2, exponent);
            }
            maximum = Math.Max(maximum, k * Math.Pow(Math.Max(0, sum), a));
        }
        return maximum;
    }

    private static List<ChargeSegment> BuildSegments(DesignInput input, BlastHole hole)
    {
        List<ChargeSegment> segments = [];
        double numericalLength = Math.Clamp(input.DamageChargeSegmentLengthM > 0 ? input.DamageChargeSegmentLengthM : 0.05, 0.01, 0.25);
        double bottomLength = Math.Max(0, hole.BottomChargeLength);
        double columnLength = Math.Max(0, hole.ColumnChargeLength);
        double chargeStart = Math.Max(0, hole.Length - bottomLength - columnLength);

        AddChargeInterval(segments, chargeStart, columnLength, hole.ColumnChargeKg, numericalLength);
        AddChargeInterval(segments, Math.Max(chargeStart + columnLength, hole.Length - bottomLength), bottomLength,
            hole.BottomChargeKg, numericalLength);
        return segments;
    }

    private static void AddChargeInterval(List<ChargeSegment> segments, double startDepthM, double lengthM,
        double chargeKg, double targetSegmentLengthM)
    {
        if (lengthM <= 0 || chargeKg <= 0) return;
        int count = Math.Max(1, (int)Math.Ceiling(lengthM / targetSegmentLengthM));
        double segmentLength = lengthM / count;
        double linearCharge = chargeKg / lengthM;
        for (int i = 0; i < count; i++)
        {
            segments.Add(new(startDepthM + (i + 0.5) * segmentLength, segmentLength, linearCharge));
        }
    }

    private readonly record struct ChargeSegment(double CenterDepthM, double LengthM, double LinearChargeKgPerM);
}
