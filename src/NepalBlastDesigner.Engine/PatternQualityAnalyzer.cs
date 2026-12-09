using NepalBlastDesigner.Core;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.Engine;

/// <summary>
/// Compact post-compute quality checks for generated blast patterns.
/// This does not alter design values; it exposes layout health for audits, tests and future UI/report panels.
/// </summary>
public static class PatternQualityAnalyzer
{
    public static PatternQualityReport Analyze(BlastDesign design)
    {
        TunnelSectionProfile section = TunnelSectionCatalog.Build(design.Input);
        IReadOnlyList<BlastHole> holes = design.Pattern.Holes;
        Dictionary<HoleGroupType, int> groupCounts = holes
            .GroupBy(h => h.Group)
            .ToDictionary(g => g.Key, g => g.Count());

        double contourTarget = TraceValue(design, "Contour spacing S", 15.0 * design.Input.HoleDiameter / 1000.0);
        double maxMirrorError = MaxMirrorError(holes);
        double maxContourGap = MaxContourNearestNeighborGap(holes.Where(h => h.Group == HoleGroupType.Contour));
        double lifterSpanRatio = LifterFloorSpanRatio(holes.Where(h => h.Group == HoleGroupType.Lifter), section);
        (int stopingRowCount, double minPitch, double maxPitch, double medianPitch) = StopingRowPitch(design, holes);
        (double minInRowRatio, double maxInRowRatio, double maxInRowSpread, int inRowGapCount) = StopingInRowSpacing(design, holes);
        (double coverageDistance, double coverageLimit, double coverageRatio, int coverageSamples) = InteriorCoverage(design, section, holes);
        (double ringOffsetError, double ringMinGapRatio, double ringMaxGapRatio, double rowNearestCoverage,
            int singleHoleProductionIntervals, double adjacentProductionChargeRatio) = ProductionRingMetrics(design, section, holes);
        int cutFootprintIntrusions = StopingCutFootprintIntrusions(design, holes);
        double vCutOutermostApexDeg = design.CutMethodUsed == CutMethod.Wedge ? OutermostVCutApexDeg(holes) : 0;
        int collarsOutside = holes.Count(h => TunnelSectionCatalog.SignedDistanceToBoundary(section, h.X, h.Y) < -0.025);
        int emptyCharged = holes.Count(h => h.IsEmpty && Math.Abs(h.ChargeKg) > 1e-9);
        int missingDelay = holes.Count(h => !h.IsEmpty && h.ChargeKg > 0 && h.DelayTimeMs <= 0);
        int missingLabel = holes.Count(h => !h.IsEmpty && h.ChargeKg > 0 && string.IsNullOrWhiteSpace(h.DetonatorLabel));
        List<double> delayGroupCharges = holes
            .Where(h => !h.IsEmpty && h.ChargeKg > 0 && h.DelayTimeMs > 0)
            .GroupBy(h => h.DelayTimeMs)
            .Select(g => g.Sum(h => h.ChargeKg))
            .ToList();
        double maxDelayGroupCharge = delayGroupCharges.DefaultIfEmpty(0).Max();
        int delayGroupsOverLimit = design.Input.MaxChargePerDelay > 0
            ? delayGroupCharges.Count(charge => charge > design.Input.MaxChargePerDelay + 1e-6)
            : 0;

        List<string> issues = [];
        if (collarsOutside > 0) issues.Add($"{collarsOutside} collar(s) outside the tunnel boundary.");
        if (emptyCharged > 0) issues.Add($"{emptyCharged} empty/relief hole(s) carry charge.");
        if (missingDelay > 0) issues.Add($"{missingDelay} charged hole(s) have no delay time.");
        if (missingLabel > 0) issues.Add($"{missingLabel} charged hole(s) have no detonator label.");
        if (delayGroupsOverLimit > 0) issues.Add($"{delayGroupsOverLimit} delay group(s) exceed the configured maximum charge per delay.");
        if (cutFootprintIntrusions > 0) issues.Add($"{cutFootprintIntrusions} stoping hole(s) intrude into the cut development footprint.");
        if (maxMirrorError > 0.25) issues.Add($"Maximum mirror error {maxMirrorError:0.###} m exceeds 0.25 m.");
        if (contourTarget > 0 && maxContourGap > contourTarget * 1.40) issues.Add($"Maximum contour gap {maxContourGap:0.###} m exceeds 1.4 x target spacing.");
        if (groupCounts.GetValueOrDefault(HoleGroupType.Lifter) > 1 && lifterSpanRatio < 0.90) issues.Add($"Lifter span ratio {lifterSpanRatio:0.##} is below 90% of the available floor span.");
        if (coverageSamples > 0 && coverageRatio > 1.25) issues.Add($"Interior coverage gap ratio {coverageRatio:0.##} exceeds 1.25 x max(B,S).");
        if (ringOffsetError > 0.10) issues.Add($"Production-ring offset error {ringOffsetError:0.###} m exceeds 0.10 m.");
        if (ringMinGapRatio > 0 && ringMinGapRatio < 0.85) issues.Add($"Minimum production-ring burden ratio {ringMinGapRatio:0.##} is below 0.85B.");
        if (ringMaxGapRatio > 1.15) issues.Add($"Maximum production-ring burden ratio {ringMaxGapRatio:0.##} exceeds 1.15B.");
        if (rowNearestCoverage > 0 && rowNearestCoverage < 0.90) issues.Add($"Row-nearest contour ring coverage {rowNearestCoverage:P0} is below 90%.");
        if (singleHoleProductionIntervals > 0) issues.Add($"{singleHoleProductionIntervals} production-ring LP interval(s) fire only one hole.");
        if (adjacentProductionChargeRatio > 4.0) issues.Add($"Adjacent production-ring delay charge ratio {adjacentProductionChargeRatio:0.##} exceeds 4.0.");
        if (inRowGapCount > 0 && minInRowRatio < 0.45) issues.Add($"Minimum stoping in-row spacing ratio {minInRowRatio:0.##} is below 0.45 x S.");
        if (inRowGapCount > 0 && maxInRowRatio > 1.35) issues.Add($"Maximum stoping in-row spacing ratio {maxInRowRatio:0.##} exceeds 1.35 x S.");
        if (maxInRowSpread > 1.35) issues.Add($"Stoping in-row spacing spread {maxInRowSpread:0.##} exceeds the +/-15% row-equality tolerance.");
        if (stopingRowCount >= 3 && medianPitch > 0 && (minPitch < 0.60 * medianPitch || maxPitch > 2.10 * medianPitch))
        {
            issues.Add($"Stoping row pitch range {minPitch:0.###}-{maxPitch:0.###} m is uneven around median {medianPitch:0.###} m.");
        }
        (double apexMin, double apexMax) = VCutMethodEngine.ApexRangeDeg(design);
        if (design.CutMethodUsed == CutMethod.Wedge && vCutOutermostApexDeg > 0 &&
            (vCutOutermostApexDeg < apexMin - 1e-6 || vCutOutermostApexDeg > apexMax + 1e-6))
        {
            issues.Add($"V-cut outermost pair apex {vCutOutermostApexDeg:0.#} deg, computed from built collar/toe geometry, is outside the {apexMin:0}-{apexMax:0} deg range.");
        }

        return new PatternQualityReport
        {
            TotalHoles = holes.Count,
            ChargedHoles = holes.Count(h => !h.IsEmpty && h.ChargeKg > 0),
            GroupCounts = groupCounts,
            CollarsOutsideCount = collarsOutside,
            EmptyHolesWithChargeCount = emptyCharged,
            ChargedHolesMissingDelayCount = missingDelay,
            ChargedHolesMissingDetonatorLabelCount = missingLabel,
            DelayGroupCount = delayGroupCharges.Count,
            MaxDelayGroupChargeKg = Math.Round(maxDelayGroupCharge, 3),
            DelayGroupsOverLimitCount = delayGroupsOverLimit,
            StopingCutFootprintIntrusionCount = cutFootprintIntrusions,
            MaxMirrorErrorM = Math.Round(maxMirrorError, 3),
            MaxContourGapM = Math.Round(maxContourGap, 3),
            ContourSpacingTargetM = Math.Round(contourTarget, 3),
            LifterFloorSpanRatio = Math.Round(lifterSpanRatio, 3),
            MaxInteriorCoverageGapM = Math.Round(coverageDistance, 3),
            InteriorCoverageLimitM = Math.Round(coverageLimit, 3),
            InteriorCoverageRatio = Math.Round(coverageRatio, 3),
            InteriorCoverageSampleCount = coverageSamples,
            MaxProductionRingOffsetErrorM = Math.Round(ringOffsetError, 3),
            MinProductionRingGapRatio = Math.Round(ringMinGapRatio, 3),
            MaxProductionRingGapRatio = Math.Round(ringMaxGapRatio, 3),
            RowNearestContourCoverageRatio = Math.Round(rowNearestCoverage, 3),
            SingleHoleProductionIntervalCount = singleHoleProductionIntervals,
            MaxAdjacentProductionIntervalChargeRatio = Math.Round(adjacentProductionChargeRatio, 3),
            StopingRowCount = stopingRowCount,
            MinStopingRowPitchM = Math.Round(minPitch, 3),
            MaxStopingRowPitchM = Math.Round(maxPitch, 3),
            MedianStopingRowPitchM = Math.Round(medianPitch, 3),
            MinStopingInRowSpacingRatio = Math.Round(minInRowRatio, 3),
            MaxStopingInRowSpacingRatio = Math.Round(maxInRowRatio, 3),
            MaxStopingInRowSpacingSpread = Math.Round(maxInRowSpread, 3),
            StopingInRowGapCount = inRowGapCount,
            VCutOutermostApexDeg = Math.Round(vCutOutermostApexDeg, 1),
            Issues = issues
        };
    }

    /// <summary>Apex angle of the outermost (widest/full-depth) V-cut pair, computed independently
    /// from the built collar (X) and toe (BottomX, BottomAdvance) geometry - not from the stored
    /// design Angle - so this also cross-checks the coordinate-assignment pipeline.</summary>
    private static double OutermostVCutApexDeg(IReadOnlyList<BlastHole> holes)
    {
        List<BlastHole> mainCut = holes
            .Where(h => h.Group == HoleGroupType.Cut &&
                        !h.Remarks.Contains("baby V", StringComparison.OrdinalIgnoreCase) &&
                        !h.Remarks.Contains("helper V", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (mainCut.Count == 0) return 0;

        BlastHole outer = mainCut.OrderByDescending(h => Math.Abs(h.X)).First();
        double depth = Math.Abs(outer.BottomAdvance);
        if (depth <= 1e-6) return 0;
        double halfAngleDeg = Math.Atan(Math.Abs(outer.X - outer.BottomX) / depth) * 180.0 / Math.PI;
        return 2.0 * halfAngleDeg;
    }

    private static double MaxMirrorError(IReadOnlyList<BlastHole> holes)
    {
        double max = 0;
        foreach (BlastHole hole in holes.Where(h => Math.Abs(h.X) > (h.Group == HoleGroupType.Contour ? 0.25 : 0.08)))
        {
            double best = holes
                .Where(other => other.Group == hole.Group && !ReferenceEquals(other, hole))
                .Select(other => Math.Sqrt(Math.Pow(other.X + hole.X, 2) + Math.Pow(other.Y - hole.Y, 2)))
                .DefaultIfEmpty(0)
                .Min();
            max = Math.Max(max, best);
        }
        return max;
    }

    private static double MaxContourNearestNeighborGap(IEnumerable<BlastHole> contourHoles)
    {
        List<BlastHole> holes = contourHoles.ToList();
        if (holes.Count < 2) return 0;
        return holes
            .Select(h => holes
                .Where(other => !ReferenceEquals(other, h))
                .Select(other => Distance(h, other))
                .DefaultIfEmpty(0)
                .Min())
            .DefaultIfEmpty(0)
            .Max();
    }

    private static double LifterFloorSpanRatio(IEnumerable<BlastHole> lifterHoles, TunnelSectionProfile section)
    {
        List<BlastHole> lifters = lifterHoles.ToList();
        if (lifters.Count < 2) return lifters.Count;
        double lifterY = lifters.Average(h => h.Y);
        double floorWidth = PatternLayoutUtil.TryHorizontalSpan(section, lifterY, out double left, out double right)
            ? right - left
            : PatternLayoutUtil.Bounds(section).MaxX - PatternLayoutUtil.Bounds(section).MinX;
        if (floorWidth <= 0) return 0;
        double span = lifters.Max(h => h.X) - lifters.Min(h => h.X);
        return span / floorWidth;
    }

    private static (int RowCount, double MinPitch, double MaxPitch, double MedianPitch) StopingRowPitch(
        BlastDesign design,
        IReadOnlyList<BlastHole> holes)
    {
        List<double> explicitRingOffsets = holes
            .Where(h => h.ProductionRingIndex >= 0)
            .GroupBy(h => h.ProductionRingIndex)
            .Select(g => g.Average(h => h.ProductionRingOffsetM))
            .OrderBy(offset => offset)
            .ToList();
        if (explicitRingOffsets.Count > 0)
        {
            List<double> ringGaps = explicitRingOffsets.Zip(explicitRingOffsets.Skip(1), (outer, inner) => inner - outer)
                .Where(gap => gap > 0.01)
                .OrderBy(gap => gap)
                .ToList();
            if (ringGaps.Count == 0) return (explicitRingOffsets.Count, 0, 0, 0);
            double medianGap = ringGaps.Count % 2 == 1
                ? ringGaps[ringGaps.Count / 2]
                : (ringGaps[ringGaps.Count / 2 - 1] + ringGaps[ringGaps.Count / 2]) / 2.0;
            return (explicitRingOffsets.Count, ringGaps.Min(), ringGaps.Max(), medianGap);
        }

        List<double> rows = holes
            .Where(h => h.Group == HoleGroupType.Stoping)
            .GroupBy(h => Math.Round(h.Y / 0.08) * 0.08)
            .Where(g => g.Count() >= 2)
            .Select(g => g.Average(h => h.Y))
            .OrderBy(y => y)
            .ToList();
        if (rows.Count < 2) return (rows.Count, 0, 0, 0);

        double targetSpacing = Math.Max(0.2, TraceValue(design, "Stoping spacing S", 1.0));
        double burden = Math.Max(0.2, TraceValue(design, "Stoping burden B", targetSpacing / 1.25));
        (double _, double _, double cutMinY, double cutMaxY) = CutDevelopmentFootprint(holes, burden);
        double verticalTolerance = 0.60 * burden;
        List<double> pitches = [];
        for (int i = 1; i < rows.Count; i++)
        {
            double midY = (rows[i] + rows[i - 1]) / 2.0;
            if (midY >= cutMinY - verticalTolerance && midY <= cutMaxY + verticalTolerance) continue;
            double pitch = rows[i] - rows[i - 1];
            if (pitch > 0.05) pitches.Add(pitch);
        }
        if (pitches.Count == 0) return (rows.Count, 0, 0, 0);

        pitches.Sort();
        double median = pitches.Count % 2 == 1
            ? pitches[pitches.Count / 2]
            : (pitches[pitches.Count / 2 - 1] + pitches[pitches.Count / 2]) / 2.0;
        return (rows.Count, pitches.Min(), pitches.Max(), median);
    }

    private static (double MinRatio, double MaxRatio, double MaxSpread, int GapCount) StopingInRowSpacing(
        BlastDesign design,
        IReadOnlyList<BlastHole> holes)
    {
        double targetSpacing = Math.Max(0.2, TraceValue(design, "Stoping spacing S", 1.0));
        List<IGrouping<int, BlastHole>> explicitRings = holes
            .Where(h => h.Group == HoleGroupType.Stoping && h.ProductionRingIndex > 0)
            .GroupBy(h => h.ProductionRingIndex)
            .ToList();
        bool hasExplicitRings = holes.Any(h => h.Group == HoleGroupType.Stoping && h.ProductionRingIndex > 0);
        if (hasExplicitRings)
        {
            List<double> spacingRatios = [];
            double ringSpread = 0;
            foreach (IGrouping<int, BlastHole> ring in explicitRings)
            {
                List<double> achieved = ring
                    .Select(h => h.ProductionRingAchievedSpacingM)
                    .Where(value => value > 0)
                    .ToList();
                if (achieved.Count == 0) continue;
                spacingRatios.AddRange(achieved.Select(gap => gap / targetSpacing));
                if (achieved.Min() > 1e-9)
                {
                    ringSpread = Math.Max(ringSpread, achieved.Max() / achieved.Min());
                }
            }
            return spacingRatios.Count == 0
                ? (0, 0, ringSpread, 0)
                : (spacingRatios.Min(), spacingRatios.Max(), ringSpread, spacingRatios.Count);
        }

        double burden = Math.Max(0.2, TraceValue(design, "Stoping burden B", targetSpacing / 1.25));
        (double cutMinX, double cutMaxX, double cutMinY, double cutMaxY) = CutDevelopmentFootprint(holes, burden);
        List<double> allRatios = [];
        double maxSpread = 0;

        foreach (IGrouping<double, BlastHole> row in holes
                     .Where(h => h.Group == HoleGroupType.Stoping)
                     .GroupBy(h => Math.Round(h.Y / 0.08) * 0.08))
        {
            List<BlastHole> ordered = row.OrderBy(h => h.X).ToList();
            if (ordered.Count < 2) continue;

            List<double> segmentGaps = [];
            for (int i = 1; i < ordered.Count; i++)
            {
                BlastHole left = ordered[i - 1];
                BlastHole right = ordered[i];
                double midX = (left.X + right.X) / 2.0;
                double midY = (left.Y + right.Y) / 2.0;
                double gap = right.X - left.X;
                double verticalTolerance = 0.25 * burden;
                bool deliberateCutOpening = midX >= cutMinX && midX <= cutMaxX &&
                                             midY >= cutMinY - verticalTolerance && midY <= cutMaxY + verticalTolerance &&
                                             gap > 0.70 * targetSpacing;
                bool filledByBufferZone = holes.Any(h =>
                    h.Group is HoleGroupType.Auxiliary or HoleGroupType.Contour &&
                    h.ChargeKg > 0 &&
                    h.X > left.X && h.X < right.X &&
                    Math.Abs(h.Y - midY) <= 0.55 * burden);
                if (deliberateCutOpening || filledByBufferZone)
                {
                    if (segmentGaps.Count >= 2) maxSpread = Math.Max(maxSpread, segmentGaps.Max() / Math.Max(1e-6, segmentGaps.Min()));
                    segmentGaps.Clear();
                    continue;
                }

                double ratio = gap / targetSpacing;
                allRatios.Add(ratio);
                segmentGaps.Add(gap);
            }

            if (segmentGaps.Count >= 2) maxSpread = Math.Max(maxSpread, segmentGaps.Max() / Math.Max(1e-6, segmentGaps.Min()));
        }

        if (allRatios.Count == 0) return (0, 0, maxSpread, 0);
        return (allRatios.Min(), allRatios.Max(), maxSpread, allRatios.Count);
    }

    private static (double MaxDistance, double Limit, double Ratio, int Samples) InteriorCoverage(
        BlastDesign design,
        TunnelSectionProfile section,
        IReadOnlyList<BlastHole> holes)
    {
        double b = Math.Max(0.2, TraceValue(design, "Stoping burden B", 0.8));
        double s = Math.Max(0.2, TraceValue(design, "Stoping spacing S", 1.1 * b));
        double contourBurden = Math.Max(0.15, TraceValue(design, "Contour burden B", TraceValue(design, "Contour spacing S", 0.65) / 0.8));
        double designPitch = Math.Max(b, s);
        double limit = 1.25 * designPitch;

        List<BlastHole> charged = holes.Where(h => !h.IsEmpty && h.ChargeKg > 0).ToList();
        if (charged.Count == 0) return (0, limit, 0, 0);

        (double minX, double minY, double maxX, double maxY) = PatternLayoutUtil.Bounds(section);
        double lifterY = holes.Where(h => h.Group == HoleGroupType.Lifter).Select(h => h.Y).DefaultIfEmpty(minY + 0.12).Average();
        (double cutMinX, double cutMaxX, double cutMinY, double cutMaxY) = CutDevelopmentFootprint(holes, b);

        double step = Math.Clamp(designPitch / 5.0, 0.16, 0.28);
        double maxDistance = 0;
        int samples = 0;

        for (double y = lifterY + 0.45 * b; y <= maxY - contourBurden; y += step)
        {
            for (double x = minX + contourBurden; x <= maxX - contourBurden; x += step)
            {
                if (!TunnelSectionCatalog.Contains(section, x, y)) continue;
                if (TunnelSectionCatalog.SignedDistanceToBoundary(section, x, y) < 0.55 * contourBurden) continue;
                if (x >= cutMinX && x <= cutMaxX && y >= cutMinY && y <= cutMaxY) continue;

                double nearest = charged
                    .Select(h => Math.Sqrt(Math.Pow(h.X - x, 2) + Math.Pow(h.Y - y, 2)))
                    .DefaultIfEmpty(0)
                    .Min();
                maxDistance = Math.Max(maxDistance, nearest);
                samples++;
            }
        }

        double ratio = designPitch > 0 ? maxDistance / designPitch : 0;
        return (maxDistance, limit, ratio, samples);
    }

    private static (double OffsetError, double MinGapRatio, double MaxGapRatio, double RowNearestCoverage,
        int SingleHoleIntervals, double AdjacentChargeRatio) ProductionRingMetrics(
        BlastDesign design,
        TunnelSectionProfile section,
        IReadOnlyList<BlastHole> holes)
    {
        List<BlastHole> ringHoles = holes.Where(h => h.ProductionRingIndex >= 0).ToList();
        // A9: a face whose ring R is absorbed by the cut holes may have no ring hole of any kind.
        if (ringHoles.Count == 0) return (0, 0, 0, AbsorbedRingMeasuredCoverage(design, section, holes), 0, 0);

        double offsetError = ringHoles
            .Select(h => Math.Abs(TunnelSectionCatalog.SignedDistanceToBoundary(section, h.X, h.Y) - h.ProductionRingOffsetM))
            .DefaultIfEmpty(0)
            .Max();
        double burden = Math.Max(0.2, TraceValue(design, "Stoping burden B", 0.8));
        // DEF-4: this used to average the holes' own self-reported ProductionRingOffsetM, which is
        // assigned as exactly d1 + ringIndex * StopingBurden by the same generator that this check
        // is meant to audit - dividing that arithmetic sequence by the same burden always yields
        // ratio 1.000 regardless of where the holes actually landed. Using the independently
        // measured distance-to-boundary (the same geometric quantity offsetError above compares
        // against) makes this a real check: it can only read exactly 1.000 if the holes are also
        // actually where the generator meant to put them.
        List<double> offsets = ringHoles.GroupBy(h => h.ProductionRingIndex)
            .Select(g => g.Average(h => TunnelSectionCatalog.SignedDistanceToBoundary(section, h.X, h.Y)))
            .OrderBy(value => value)
            .ToList();
        List<double> gapRatios = offsets.Zip(offsets.Skip(1), (outer, inner) => (inner - outer) / burden)
            .Where(ratio => ratio > 0.01)
            .ToList();
        // DEF-4 (A9): this used to read h.ProductionRingCoverageRatio, a field the generator writes
        // onto every hole in a ring as coveredStations/stations.Count - its own tally of how many of
        // its own candidate boundary stations it managed to fill (AddRing in
        // ContourParallelRingGenerator.cs). That tally also credits a station as "covered" when a
        // nearby existing collar already occupies it (CoveredByExistingCollar), so it can read 1.0
        // even when the ring has a real gap the generator itself decided not to fill. Reading it back
        // here audits the generator's bookkeeping, not the pattern. Replaced with an independent
        // geometric measurement: order the actual placed row-nearest-contour ring (index 0) holes
        // circularly by angle around the section centre, measure every consecutive real chord
        // distance (including the wraparound - the opening left by the invert can land anywhere in
        // that circular order, not necessarily at the +-180 deg seam), drop the single largest gap
        // as the ring's one deliberate opening, and take the worst of what remains as the measured
        // gap. Compare that to the independently-set design target spacing (the "Row-nearest-contour
        // spacing S" trace value, the formula's target, not the placement bookkeeping). A ring with
        // an actual hole missing shows up as a second real gap here regardless of what the
        // generator's own coveredStations counter says.
        double rowNearestCoverage = RowNearestContourMeasuredCoverage(design, section, holes);

        List<IGrouping<double, BlastHole>> productionIntervals = ringHoles
            .Where(h => h.DelayTimeMs > 0)
            .GroupBy(h => h.DelayTimeMs)
            .OrderBy(g => g.Key)
            .ToList();
        int singleHoleIntervals = productionIntervals.Count(group => group.Count() == 1 &&
            group.Select(h => h.ProductionRingIndex).Distinct().Count() == 1 &&
            ringHoles.Count(h => h.ProductionRingIndex == group.First().ProductionRingIndex) > 1);
        List<double> charges = productionIntervals.Select(group => group.Sum(h => h.ChargeKg)).ToList();
        double adjacentRatio = 0;
        for (int i = 1; i < charges.Count; i++)
        {
            double low = Math.Min(charges[i - 1], charges[i]);
            double high = Math.Max(charges[i - 1], charges[i]);
            if (low > 1e-9) adjacentRatio = Math.Max(adjacentRatio, high / low);
        }

        return (offsetError,
            gapRatios.DefaultIfEmpty(0).Min(),
            gapRatios.DefaultIfEmpty(0).Max(),
            rowNearestCoverage,
            singleHoleIntervals,
            adjacentRatio);
    }

    /// <summary>DEF-4 (A9): independently measured row-nearest-contour ring coverage.
    ///
    /// ENG-14: every earlier version of this measurement tried to classify which PLACED HOLES
    /// belong to ring 0 (by ProductionRingIndex, then by a distance-to-boundary clearance band,
    /// then by nearest-ring-offset assignment) and looked for gaps between them. Each attempt was
    /// fooled by a different family of foreign collars that happen to sit near the ring-0 offset
    /// for reasons unrelated to covering the ring-0 path - NTNU cut holes, V-cut wedge V-pairs,
    /// V-cut "Cut spreader" transition-ring holes - because classifying holes by self-reported or
    /// inferred ring membership is exactly the generator's own bookkeeping problem, which this
    /// check exists to audit independently.
    ///
    /// This version does not classify holes at all. It builds the ring-0 PATH geometrically (the
    /// same inward offset contour ContourParallelRingGenerator.AddRing itself drills into, via the
    /// shared OffsetPolygon helper - the same offset/boundary machinery A8's ring-gap metric also
    /// relies on), keeps only the portion the ring actually covers, samples that path every
    /// 0.05 m, and for every sample measures the distance to the NEAREST non-empty charged collar
    /// of any group except Contour/Lifter (their own separate rings). This is an empty-circle test
    /// along the path, the same style as the A4 check: a sample point far from every real collar -
    /// regardless of which group placed that collar, or whether the generator itself thinks it
    /// covers ring 0 - is a real, physical gap in blast coverage. There is no gap ordering between
    /// PLACED HOLES and nothing to fool by clustering collars from an unrelated family near the
    /// ring-0 offset.
    ///
    /// Finding the deliberate opening: a first version tried "exclude Y below the lowest ring-0
    /// hole", assuming the opening is always literally the lowest part of the ring. That is wrong
    /// for a flat-floored horseshoe: the deliberate opening is a horizontal notch at the BOTTOM
    /// CENTRE of the ring (between the two lowest, symmetric side-wall ring-0 collars), not
    /// everything below their Y - the false floor-centre "gap" that heuristic left in is exactly
    /// the strip lifters cover. The correct, generator-independent way to find which ARC of the
    /// path is the deliberate opening is the same idea A9's very first version used for ordering
    /// hole gaps, just aimed at a different question: project the self-tagged ring-0 holes onto
    /// the path's arc-length parameterisation, find the single largest circular gap between
    /// consecutive projected positions, and treat that arc span as the opening. This only uses the
    /// self-tagged holes to answer "which side of the ring is open", not "is the ring covered" -
    /// the latter is still answered independently by the empty-circle sampling against ALL
    /// eligible collars, so a foreign collar cannot hide a real opening or fabricate a fake one.
    ///
    /// Coverage = min(1, (S/2) / worstNearestDistance), S = ProductionRingTargetSpacingM (the
    /// ring's own design target spacing, self-reported but purely descriptive here - it sets the
    /// pass/fail bar, not what gets measured). S/2 is the empty-circle radius a perfectly-spaced
    /// ring leaves at its worst-covered point (halfway between two collars exactly S apart); a
    /// sample whose nearest collar is farther than that reads a real, proportionally-scored
    /// shortfall.</summary>
    private static double RowNearestContourMeasuredCoverage(
        BlastDesign design,
        TunnelSectionProfile section,
        IReadOnlyList<BlastHole> allHoles)
    {
        List<BlastHole> ring0Self = allHoles.Where(h => h.ProductionRingIndex == 0).ToList();
        if (ring0Self.Count < 2) return AbsorbedRingMeasuredCoverage(design, section, allHoles);

        double ring0Offset = ring0Self.Average(h => h.ProductionRingOffsetM);

        List<BlastHole> collars = allHoles
            .Where(h => !h.IsEmpty && h.ChargeKg > 0 &&
                        h.Group != HoleGroupType.Contour && h.Group != HoleGroupType.Lifter)
            .ToList();
        if (collars.Count == 0) return 0;

        List<ProfilePoint> polygon = ContourParallelRingGenerator.OffsetPolygon(section, ring0Offset);
        int n = polygon.Count;
        if (n < 3) return 0;

        // Arc-length position of each vertex (vertex i's position along the closed polygon,
        // walking edge 0->1->...->n-1->0). Monotonic 0..totalLength across the vertex list; no
        // wraparound within this array itself, the loop only closes via the final (n-1 -> 0) edge.
        double[] vertexArc = new double[n];
        double totalLength = 0;
        for (int i = 0; i < n; i++)
        {
            vertexArc[i] = totalLength;
            totalLength += EdgeLength(polygon[i], polygon[(i + 1) % n]);
        }
        if (totalLength <= 1e-9) return 0;

        double ArcPositionOf(double x, double y)
        {
            double bestDistanceSquared = double.MaxValue;
            double bestArc = 0;
            for (int i = 0; i < n; i++)
            {
                ProfilePoint a = polygon[i];
                ProfilePoint b = polygon[(i + 1) % n];
                double vx = b.X - a.X, vy = b.Y - a.Y;
                double lengthSquared = vx * vx + vy * vy;
                double t = lengthSquared <= 1e-18 ? 0 : Math.Clamp(((x - a.X) * vx + (y - a.Y) * vy) / lengthSquared, 0, 1);
                double px = a.X + t * vx, py = a.Y + t * vy;
                double distanceSquared = (x - px) * (x - px) + (y - py) * (y - py);
                if (distanceSquared < bestDistanceSquared)
                {
                    bestDistanceSquared = distanceSquared;
                    bestArc = vertexArc[i] + t * Math.Sqrt(lengthSquared);
                }
            }
            return bestArc;
        }

        List<double> holeArcs = ring0Self.Select(h => ArcPositionOf(h.X, h.Y)).OrderBy(p => p).ToList();
        int m = holeArcs.Count;
        double bestGapLength = -1;
        int bestGapIndex = 0;
        for (int i = 0; i < m; i++)
        {
            double next = i + 1 < m ? holeArcs[i + 1] : holeArcs[0] + totalLength;
            double gap = next - holeArcs[i];
            if (gap > bestGapLength) { bestGapLength = gap; bestGapIndex = i; }
        }

        // Two shapes for the covered arc, depending on whether the largest gap is an "interior"
        // gap between two projected hole positions (covered = everything outside [gapStart,gapEnd],
        // wrapping through arc position 0) or the special wraparound gap from the last position
        // back to the first (covered = the single non-wrapping interval [first, last] - this is
        // the common case, since holeArcs[0] and holeArcs[m-1] are usually the two lowest,
        // symmetric side-wall collars flanking the bottom-centre opening).
        bool wrapGapIsLargest = bestGapIndex == m - 1;
        double coveredLo = wrapGapIsLargest ? holeArcs[0] : holeArcs[bestGapIndex + 1 <= m - 1 ? bestGapIndex + 1 : 0];
        double coveredHi = wrapGapIsLargest ? holeArcs[m - 1] : holeArcs[bestGapIndex];
        // (When wrapGapIsLargest is false, "covered" is actually the complement of [coveredHi,
        // coveredLo] going the short way - see the two-piece clip below.)

        List<(ProfilePoint A, ProfilePoint B)> segments = [];
        for (int i = 0; i < n; i++)
        {
            ProfilePoint a = polygon[i];
            ProfilePoint b = polygon[(i + 1) % n];
            double pA = vertexArc[i];
            double pB = pA + EdgeLength(a, b);

            void AddClipped(double loKeep, double hiKeep)
            {
                double lo = Math.Max(pA, loKeep);
                double hi = Math.Min(pB, hiKeep);
                if (hi <= lo) return;
                double edgeLength = pB - pA;
                double tLo = edgeLength <= 1e-12 ? 0 : (lo - pA) / edgeLength;
                double tHi = edgeLength <= 1e-12 ? 1 : (hi - pA) / edgeLength;
                ProfilePoint p0 = new(a.X + tLo * (b.X - a.X), a.Y + tLo * (b.Y - a.Y));
                ProfilePoint p1 = new(a.X + tHi * (b.X - a.X), a.Y + tHi * (b.Y - a.Y));
                segments.Add((p0, p1));
            }

            if (wrapGapIsLargest)
            {
                // Covered = single interval [coveredLo, coveredHi].
                AddClipped(coveredLo, coveredHi);
            }
            else
            {
                // Covered = everything outside (gapStart, gapEnd) = [0, coveredHi] U [coveredLo, totalLength].
                AddClipped(0, coveredHi);
                AddClipped(coveredLo, totalLength);
            }
        }
        if (segments.Count == 0) return 0;

        const double sampleStepM = 0.05;
        double worstNearestDistance = 0;
        foreach ((ProfilePoint a, ProfilePoint b) in segments)
        {
            double segmentLength = Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));
            if (segmentLength <= 1e-9) continue;
            int steps = Math.Max(1, (int)Math.Ceiling(segmentLength / sampleStepM));
            for (int s = 0; s <= steps; s++)
            {
                double t = (double)s / steps;
                double sx = a.X + t * (b.X - a.X);
                double sy = a.Y + t * (b.Y - a.Y);
                double nearest = collars.Min(h => Math.Sqrt(Math.Pow(h.X - sx, 2) + Math.Pow(h.Y - sy, 2)));
                worstNearestDistance = Math.Max(worstNearestDistance, nearest);
            }
        }
        if (worstNearestDistance <= 1e-9) return 1;

        double targetSpacing = Math.Max(0.15, ring0Self.Average(h => h.ProductionRingTargetSpacingM));
        return Math.Clamp((0.5 * targetSpacing) / worstNearestDistance, 0, 1);
    }

    /// <summary>A9: ring R places no hole of its own when every station lies within the collar clearance
    /// of a cut hole (small face; the generator traces it as "covered by cut holes"). There is then no
    /// self-tagged hole to anchor the ring, so the path is rebuilt from the traced offset, limited to the
    /// non-invert part (Y at or above mean lifter Y + stoping burden, the generator's own exclusion), and
    /// the same empty-circle test against all eligible collars is applied. Returns 0 (as before) when the
    /// generator did not trace an absorbed ring.</summary>
    private static double AbsorbedRingMeasuredCoverage(
        BlastDesign design,
        TunnelSectionProfile section,
        IReadOnlyList<BlastHole> allHoles)
    {
        DesignTraceEntry? entry = design.MethodTrace.FirstOrDefault(t =>
            t.Item == ContourParallelRingGenerator.AbsorbedRingTraceItem);
        if (entry is null || entry.Value <= 0) return 0;

        List<BlastHole> collars = allHoles
            .Where(h => !h.IsEmpty && h.ChargeKg > 0 &&
                        h.Group != HoleGroupType.Contour && h.Group != HoleGroupType.Lifter)
            .ToList();
        List<ProfilePoint> polygon = ContourParallelRingGenerator.OffsetPolygon(section, entry.Value);
        if (collars.Count == 0 || polygon.Count < 3) return 0;

        List<double> lifterY = allHoles.Where(h => h.Group == HoleGroupType.Lifter).Select(h => h.Y).ToList();
        double stopingB = Math.Max(0.2, TraceValue(design, "Stoping burden B", 0.8));
        double invertCutY = lifterY.Count == 0 ? polygon.Min(p => p.Y) : lifterY.Average() + stopingB;
        invertCutY = Math.Max(invertCutY, polygon.Min(p => p.Y) + 0.002);

        const double sampleStepM = 0.05;
        double worstNearestDistance = 0;
        int samples = 0;
        for (int i = 0; i < polygon.Count; i++)
        {
            ProfilePoint a = polygon[i];
            ProfilePoint b = polygon[(i + 1) % polygon.Count];
            double length = EdgeLength(a, b);
            if (length <= 1e-9) continue;
            int steps = Math.Max(1, (int)Math.Ceiling(length / sampleStepM));
            for (int k = 0; k <= steps; k++)
            {
                double t = (double)k / steps;
                double sx = a.X + t * (b.X - a.X);
                double sy = a.Y + t * (b.Y - a.Y);
                if (sy < invertCutY) continue;
                samples++;
                double nearest = collars.Min(h => Math.Sqrt(Math.Pow(h.X - sx, 2) + Math.Pow(h.Y - sy, 2)));
                worstNearestDistance = Math.Max(worstNearestDistance, nearest);
            }
        }
        if (samples == 0) return 0;
        if (worstNearestDistance <= 1e-9) return 1;

        double targetSpacing = Math.Max(0.15, TraceValue(design, "Row-nearest-contour spacing S", 1.0));
        return Math.Clamp((0.5 * targetSpacing) / worstNearestDistance, 0, 1);
    }

    private static int StopingCutFootprintIntrusions(BlastDesign design, IReadOnlyList<BlastHole> holes)
    {
        double b = Math.Max(0.2, TraceValue(design, "Stoping burden B", 0.8));
        if (design.CutMethodUsed == CutMethod.Wedge)
        {
            TunnelSectionProfile section = TunnelSectionCatalog.Build(design.Input);
            ProfilePoint centre = PatternLayoutUtil.CutCenter(section);
            List<BlastHole> development = holes.Where(h => h.Group is HoleGroupType.Cut or HoleGroupType.Empty ||
                (h.Group == HoleGroupType.Auxiliary && h.Remarks.Contains("wedge", StringComparison.OrdinalIgnoreCase))).ToList();
            ContourParallelRingGenerator.CutEnvelope envelope =
                ContourParallelRingGenerator.VCutEnvelopeFromHoles(development, centre, b);
            return holes.Count(h => h.Group == HoleGroupType.Stoping && envelope.Contains(h.X, h.Y));
        }
        (double minX, double maxX, double minY, double maxY) = CutDevelopmentFootprint(holes, b);

        return holes.Count(h =>
            h.Group == HoleGroupType.Stoping &&
            h.X >= minX && h.X <= maxX &&
            h.Y >= minY && h.Y <= maxY);
    }

    private static (double MinX, double MaxX, double MinY, double MaxY) CutDevelopmentFootprint(IReadOnlyList<BlastHole> holes, double burden)
    {
        List<BlastHole> cutDevelopment = holes
            .Where(h => h.Group is HoleGroupType.Cut or HoleGroupType.Empty ||
                        (h.Group == HoleGroupType.Auxiliary && h.Remarks.Contains("wedge", StringComparison.OrdinalIgnoreCase)))
            .ToList();
        if (cutDevelopment.Count == 0) return (-0.8, 0.8, -0.8, 0.8);

        double marginX = 0.45 * burden;
        double marginY = 0.45 * burden;
        double minX = cutDevelopment.Min(h => h.X) - marginX;
        double maxX = cutDevelopment.Max(h => h.X) + marginX;
        double minY = cutDevelopment.Min(h => h.Y) - marginY;
        double maxY = cutDevelopment.Max(h => h.Y) + marginY;
        return (minX, maxX, minY, maxY);
    }

    private static double Distance(BlastHole a, BlastHole b) =>
        Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));

    private static double EdgeLength(ProfilePoint a, ProfilePoint b) =>
        Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));

    private static double TraceValue(BlastDesign design, string item, double fallback)
    {
        DesignTraceEntry? entry = design.MethodTrace.FirstOrDefault(t => t.Item.Equals(item, StringComparison.OrdinalIgnoreCase));
        return entry is null ? fallback : entry.Value;
    }
}

public sealed class PatternQualityReport
{
    public int TotalHoles { get; init; }
    public int ChargedHoles { get; init; }
    public Dictionary<HoleGroupType, int> GroupCounts { get; init; } = [];
    public int CollarsOutsideCount { get; init; }
    public int EmptyHolesWithChargeCount { get; init; }
    public int ChargedHolesMissingDelayCount { get; init; }
    public int ChargedHolesMissingDetonatorLabelCount { get; init; }
    public int DelayGroupCount { get; init; }
    public double MaxDelayGroupChargeKg { get; init; }
    public int DelayGroupsOverLimitCount { get; init; }
    public int StopingCutFootprintIntrusionCount { get; init; }
    public double MaxMirrorErrorM { get; init; }
    public double MaxContourGapM { get; init; }
    public double ContourSpacingTargetM { get; init; }
    public double LifterFloorSpanRatio { get; init; }
    public double MaxInteriorCoverageGapM { get; init; }
    public double InteriorCoverageLimitM { get; init; }
    public double InteriorCoverageRatio { get; init; }
    public int InteriorCoverageSampleCount { get; init; }
    public double MaxProductionRingOffsetErrorM { get; init; }
    public double MinProductionRingGapRatio { get; init; }
    public double MaxProductionRingGapRatio { get; init; }
    public double RowNearestContourCoverageRatio { get; init; }
    public int SingleHoleProductionIntervalCount { get; init; }
    public double MaxAdjacentProductionIntervalChargeRatio { get; init; }
    public int StopingRowCount { get; init; }
    public double MinStopingRowPitchM { get; init; }
    public double MaxStopingRowPitchM { get; init; }
    public double MedianStopingRowPitchM { get; init; }
    public double MinStopingInRowSpacingRatio { get; init; }
    public double MaxStopingInRowSpacingRatio { get; init; }
    public double MaxStopingInRowSpacingSpread { get; init; }
    public int StopingInRowGapCount { get; init; }
    /// <summary>Apex angle (deg) of the outermost V-cut pair, from built collar/toe geometry. 0 when not a V-cut design.</summary>
    public double VCutOutermostApexDeg { get; init; }
    public List<string> Issues { get; init; } = [];
    public bool IsAcceptable => Issues.Count == 0;
}
