using NepalBlastDesigner.Core;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.Engine;

/// <summary>
/// Deterministic contour-parallel production-hole layout. The excavation polygon is offset
/// inward by edge-normal mitering; collars are then stationed at equal arc length on one half
/// of the non-invert profile and mirrored about the tunnel centreline.
/// </summary>
internal static class ContourParallelRingGenerator
{
    internal const string Source =
        "DoED Nepal Fig. 6-12 principle of rectangularity; Holmberg 1982 B/C regions; Zare & Bruland 2006 Tables 2-3";

    internal readonly record struct CutEnvelope(
        double CentreX,
        double CentreY,
        double HalfWidth,
        double HalfHeight,
        bool IsElliptical = false)
    {
        internal bool Contains(double x, double y)
        {
            double dx = Math.Abs(x - CentreX);
            double dy = Math.Abs(y - CentreY);
            if (!IsElliptical) return dx <= HalfWidth + 1e-9 && dy <= HalfHeight + 1e-9;
            return dx * dx / Math.Max(1e-12, HalfWidth * HalfWidth) +
                   dy * dy / Math.Max(1e-12, HalfHeight * HalfHeight) <= 1.0 + 1e-9;
        }
    }

    internal sealed record Request(
        DesignInput Input,
        TunnelSectionProfile Section,
        List<BlastHole> Holes,
        CutEnvelope CutGuard,
        double ContourCollarOffset,
        double ContourBurden,
        double StopingBurden,
        double RowNearestSpacing,
        double StopingSpacing,
        double HoleLength,
        double LinearChargeKgPerM,
        string MethodLabel,
        List<DesignTraceEntry> Trace,
        bool FillFloorBand = false);

    internal static CutEnvelope EnvelopeFromHoles(
        IEnumerable<BlastHole> source,
        ProfilePoint fallbackCentre,
        double margin)
    {
        List<BlastHole> holes = source.ToList();
        if (holes.Count == 0)
        {
            return new CutEnvelope(fallbackCentre.X, fallbackCentre.Y, 0.4 + margin, 0.4 + margin);
        }

        double minX = holes.Min(h => h.X);
        double maxX = holes.Max(h => h.X);
        double minY = holes.Min(h => h.Y);
        double maxY = holes.Max(h => h.Y);
        return new CutEnvelope(
            (minX + maxX) / 2.0,
            (minY + maxY) / 2.0,
            (maxX - minX) / 2.0 + margin,
            (maxY - minY) / 2.0 + margin);
    }

    internal static CutEnvelope VCutEnvelopeFromHoles(
        IEnumerable<BlastHole> source,
        ProfilePoint centre,
        double burden)
    {
        List<BlastHole> holes = source.ToList();
        if (holes.Count == 0) return new CutEnvelope(centre.X, centre.Y, 0.5, 0.5, true);

        const double clearanceFactor = 0.10;
        const double minimumVerticalAspect = 0.64;
        double clearance = clearanceFactor * burden;
        double halfWidth = holes.Max(h => Math.Abs(h.X - centre.X)) + clearance;
        double observedHalfHeight = holes.Max(h => Math.Abs(h.Y - centre.Y)) + clearance;
        double halfHeight = Math.Max(observedHalfHeight, minimumVerticalAspect * halfWidth);
        return new CutEnvelope(centre.X, centre.Y, halfWidth, halfHeight, true);
    }

    internal static void Generate(Request request)
    {
        double d1 = request.ContourCollarOffset + request.ContourBurden;
        double lifterY = request.Holes
            .Where(h => h.Group == HoleGroupType.Lifter)
            .Select(h => h.Y)
            .DefaultIfEmpty(PatternLayoutUtil.Bounds(request.Section).MinY + 0.12)
            .Average();
        double invertCutY = lifterY + request.StopingBurden;
        double clearance = Math.Max(
            0.5 * Math.Min(request.StopingBurden, request.StopingSpacing),
            PatternLayoutUtil.MinimumCollarClearance(request.Input));

        request.Trace.Add(new DesignTraceEntry(
            "Contour-parallel production-ring basis",
            Math.Round(request.StopingBurden, 2),
            "m",
            $"ring_R offset = 0.10 + B_contour; ring_k offset = ring_R + k*B_stoping; " +
            $"stations at 0.8S..S with half-station stagger; invert exclusion = lifter Y + 1.0B; " +
            $"cross-zone clearance = max(0.5*min(B,S), max(0.30 m, 8d)) = {clearance:F2} m",
            Source));

        AddRing(request, ringIndex: 0, offset: d1, spacing: request.RowNearestSpacing,
            group: HoleGroupType.Auxiliary, invertCutY, stagger: false, partialAtCut: false, clearance);

        const int maximumProductionRings = 24;
        for (int ringIndex = 1; ringIndex <= maximumProductionRings; ringIndex++)
        {
            double offset = d1 + ringIndex * request.StopingBurden;
            List<ProfilePoint> polygon = OffsetPolygon(request.Section, offset);
            if (polygon.Count < 4)
            {
                break;
            }

            bool touchesCut = PolygonTouchesEnvelope(polygon, request.CutGuard);
            int before = request.Holes.Count;
            AddRing(request, ringIndex, offset, request.StopingSpacing, HoleGroupType.Stoping,
                invertCutY, stagger: ringIndex % 2 == 1, partialAtCut: touchesCut, clearance,
                polygon);
            int added = request.Holes.Count - before;

            if (added == 0)
            {
                break;
            }

            // The innermost ring can collapse to a sliver around the section centre, where the
            // sampled offset polygon no longer follows the true offset contour. Holes that do not
            // sit at the ring's own offset (same 0.10 m tolerance as the pattern-quality check)
            // are closer than one burden to the previous ring: that ring is not built.
            double worstOffsetError = request.Holes.Skip(before)
                .Max(h => Math.Abs(TunnelSectionCatalog.SignedDistanceToBoundary(request.Section, h.X, h.Y) - offset));
            if (worstOffsetError > 0.10)
            {
                request.Holes.RemoveRange(before, added);
                request.Trace.Add(new DesignTraceEntry(
                    $"Production ring {ringIndex} not built",
                    Math.Round(worstOffsetError, 3),
                    "m",
                    $"collapsed innermost ring: its stations lie {worstOffsetError:F2} m off the {offset:F2} m offset contour (limit 0.10 m), i.e. closer than one burden to ring {ringIndex - 1}",
                    Source));
                break;
            }
        }

        if (request.FillFloorBand) FillFloorBand(request, clearance);
    }

    /// <summary>
    /// Easer fill of the floor band. The contour-parallel rings stop at the lifter exclusion line, and the
    /// lowest stoping chord sits one offset above the floor, so a band of lifter-to-chord height (about
    /// 1.7 B on a 59 m2 face) can be left without any hole. NTNU 2A-05 sec. 3.4/6.2 fills the whole open area
    /// with easers at the area per hole Fs = B*S, so evenly spaced easer rows (pitch = B_stoping) are added
    /// between the lifter row and the lowest existing production hole, on stations 0, +/-S, +/-2S, ...
    /// Every station still has to pass the same cross-zone collar clearance and wall-offset test as the rings.
    /// </summary>
    private static void FillFloorBand(Request request, double clearance)
    {
        List<BlastHole> lifters = request.Holes.Where(h => h.Group == HoleGroupType.Lifter).ToList();
        List<BlastHole> production = request.Holes
            .Where(h => h.Group == HoleGroupType.Stoping && h.ProductionRingIndex > 0).ToList();
        if (lifters.Count == 0 || production.Count == 0) return;

        double lifterY = lifters.Average(h => h.Y);
        double lowestY = production.Min(h => h.Y);
        double gap = lowestY - lifterY;
        int rows = (int)Math.Round(gap / request.StopingBurden) - 1;
        if (rows < 1) return;
        double pitch = gap / (rows + 1);
        double minWallOffset = request.ContourCollarOffset + request.ContourBurden;
        int added = 0;
        for (int r = 1; r <= rows; r++)
        {
            double y = lifterY + r * pitch;
            double sizeStagger = r % 2 == 1 ? 0 : 0.5 * request.StopingSpacing;
            for (int k = 0; k * request.StopingSpacing + sizeStagger <= 20; k++)
            {
                double x = k * request.StopingSpacing + sizeStagger;
                if (x < 1e-9 && k > 0) continue;
                if (!TunnelSectionCatalog.Contains(request.Section, x, y) ||
                    TunnelSectionCatalog.SignedDistanceToBoundary(request.Section, x, y) < minWallOffset - 0.10) break;
                foreach (double sx in x < 0.001 ? new[] { 0.0 } : new[] { -x, x })
                {
                    ProfilePoint p = new(sx, y);
                    if (!CanPlace(request, HoleGroupType.Stoping, p, clearance)) continue;
                    PatternLayoutUtil.AddHole(request.Holes, request.Input, HoleGroupType.Stoping, sx, y,
                        request.Input.HoleDiameter, request.HoleLength, request.LinearChargeKgPerM,
                        BottomShare(request.HoleLength, 0.5 * request.StopingBurden, 1.0 / 3.0), 0, 0.5 * request.StopingBurden,
                        $"{request.MethodLabel} floor-band easer row {r}; pitch = {pitch:F2} m, S = {request.StopingSpacing:F2} m; {Source}");
                    added++;
                }
            }
        }

        request.Trace.Add(new DesignTraceEntry(
            "Floor-band easer rows",
            added,
            "holes",
            $"lifter row Y={lifterY:F2} m to lowest production hole Y={lowestY:F2} m = {gap:F2} m open height; {rows} row(s) at pitch {pitch:F2} m (B_stoping {request.StopingBurden:F2} m), stations at multiples of S = {request.StopingSpacing:F2} m (alternate rows half-station shifted)",
            Source));
    }

    /// <summary>
    /// Offsets every polygon edge inward and intersects adjacent offset lines. This is a
    /// true normal/miter offset for the sampled section polygon, unlike centroid scaling.
    /// </summary>
    internal static List<ProfilePoint> OffsetPolygon(TunnelSectionProfile section, double distance)
    {
        List<ProfilePoint> source = NormalizePolygon(section.SampledBoundary);
        if (source.Count < 3 || distance <= 1e-9) return source;

        bool counterClockwise = SignedArea(source) > 0;
        List<ProfilePoint> result = [];
        for (int i = 0; i < source.Count; i++)
        {
            ProfilePoint previous = source[(i - 1 + source.Count) % source.Count];
            ProfilePoint current = source[i];
            ProfilePoint next = source[(i + 1) % source.Count];

            (double d1x, double d1y) = Unit(current.X - previous.X, current.Y - previous.Y);
            (double d2x, double d2y) = Unit(next.X - current.X, next.Y - current.Y);
            (double n1x, double n1y) = InwardNormal(d1x, d1y, counterClockwise);
            (double n2x, double n2y) = InwardNormal(d2x, d2y, counterClockwise);
            ProfilePoint p1 = new(current.X + n1x * distance, current.Y + n1y * distance);
            ProfilePoint p2 = new(current.X + n2x * distance, current.Y + n2y * distance);

            ProfilePoint candidate;
            if (!TryLineIntersection(p1, d1x, d1y, p2, d2x, d2y, out candidate))
            {
                (double ax, double ay) = Unit(n1x + n2x, n1y + n2y);
                candidate = new ProfilePoint(current.X + ax * distance, current.Y + ay * distance);
            }

            double miter = Distance(current, candidate);
            if (miter > 6.0 * distance || !TunnelSectionCatalog.Contains(section, candidate.X, candidate.Y))
            {
                (double ax, double ay) = Unit(n1x + n2x, n1y + n2y);
                candidate = new ProfilePoint(current.X + ax * distance, current.Y + ay * distance);
            }

            // Polygon shoulders need the Euclidean offset contour, not merely the intersection
            // of two offset support lines. Snap each miter candidate onto the requested signed-
            // distance contour; this prevents a shallow inverted-D shoulder from drifting toward
            // the excavation boundary while preserving deterministic mirror symmetry.
            candidate = CorrectToSignedDistance(source, candidate, distance);

            if (TunnelSectionCatalog.Contains(section, candidate.X, candidate.Y) &&
                (result.Count == 0 || Distance(result[^1], candidate) > 0.005))
            {
                result.Add(candidate);
            }
        }

        if (result.Count > 2 && Distance(result[0], result[^1]) < 0.005) result.RemoveAt(result.Count - 1);
        return Math.Abs(SignedArea(result)) > 0.01 ? result : [];
    }

    private static ProfilePoint CorrectToSignedDistance(
        IReadOnlyList<ProfilePoint> boundary,
        ProfilePoint candidate,
        double targetDistance)
    {
        const int correctionPasses = 4;
        ProfilePoint corrected = candidate;
        for (int pass = 0; pass < correctionPasses; pass++)
        {
            ProfilePoint nearest = ClosestBoundaryPoint(boundary, corrected);
            (double nx, double ny) = Unit(corrected.X - nearest.X, corrected.Y - nearest.Y);
            if (Math.Abs(nx) + Math.Abs(ny) <= 1e-12) break;
            corrected = new ProfilePoint(nearest.X + nx * targetDistance, nearest.Y + ny * targetDistance);
        }
        return corrected;
    }

    private static ProfilePoint ClosestBoundaryPoint(IReadOnlyList<ProfilePoint> boundary, ProfilePoint point)
    {
        ProfilePoint nearest = boundary[0];
        double bestDistanceSquared = double.MaxValue;
        for (int i = 0; i < boundary.Count; i++)
        {
            ProfilePoint a = boundary[i];
            ProfilePoint b = boundary[(i + 1) % boundary.Count];
            double vx = b.X - a.X;
            double vy = b.Y - a.Y;
            double lengthSquared = vx * vx + vy * vy;
            double t = lengthSquared <= 1e-18
                ? 0
                : Math.Clamp(((point.X - a.X) * vx + (point.Y - a.Y) * vy) / lengthSquared, 0, 1);
            ProfilePoint projected = new(a.X + t * vx, a.Y + t * vy);
            double dx = point.X - projected.X;
            double dy = point.Y - projected.Y;
            double distanceSquared = dx * dx + dy * dy;
            if (distanceSquared < bestDistanceSquared)
            {
                bestDistanceSquared = distanceSquared;
                nearest = projected;
            }
        }
        return nearest;
    }

    private static void AddRing(
        Request request,
        int ringIndex,
        double offset,
        double spacing,
        HoleGroupType group,
        double invertCutY,
        bool stagger,
        bool partialAtCut,
        double clearance,
        List<ProfilePoint>? suppliedPolygon = null)
    {
        List<ProfilePoint> polygon = suppliedPolygon ?? OffsetPolygon(request.Section, offset);
        if (polygon.Count < 4) return;

        // The non-invert ring cannot descend closer to the floor than its own normal offset.
        // This matters at the wall/invert corner where a side-wall offset continues below the
        // true two-edge inward-offset envelope.
        const double intersectionInsetM = 0.002;
        double ringInvertCutY = Math.Max(invertCutY, polygon.Min(p => p.Y) + intersectionInsetM);
        List<ProfilePoint> stations = SymmetricNonInvertStations(polygon, spacing, ringInvertCutY, stagger,
            includeLowerChord: ringIndex > 0,
            out double achievedSpacing, out double coveredArc, out double availableArc);
        if (stations.Count == 0) return;

        string role = ringIndex == 0 ? "RowNearestContour" : "Stoping";
        string ringLabel = ringIndex == 0 ? "R" : ringIndex.ToString();
        double stem = 0.5 * (ringIndex == 0 ? request.ContourBurden : request.StopingBurden);
        double bottomFactor = ringIndex == 0 ? 1.0 / 6.0 : 1.0 / 3.0;
        int stationNumber = 0;
        int before = request.Holes.Count;
        int coveredStations = 0;
        int slidStations = 0;

        // ENG-14: on ring R (ringIndex==0) only, a station blocked by a foreign collar's
        // clearance (e.g. a cut/spreader hole) is slid along the same ring path, rather than
        // simply dropped, before we give up on it.
        List<ProfilePoint>? slidePath = null;
        double slideHalfLength = 0;
        if (ringIndex == 0)
        {
            slidePath = LeftHalfPath(polygon, ringInvertCutY, includeLowerChord: false);
            slideHalfLength = PolylineLength(slidePath);
        }

        foreach (ProfilePoint station in stations.OrderBy(p => p.Y).ThenBy(p => p.X))
        {
            if (ringIndex > 0 && request.CutGuard.Contains(station.X, station.Y)) continue;
            // A partial innermost ring may terminate at the cut shoulders. A centreline station
            // close to the opening would become a lone collar and is omitted; mirrored shoulder
            // pairs remain valid because the cut envelope already includes the specified 0.5B
            // (parallel) or 0.45B (V-cut) guard.
            if (partialAtCut && Math.Abs(station.X) <= 0.001 &&
                DistanceToEnvelope(station, request.CutGuard) < 0.65 * request.StopingBurden)
            {
                continue;
            }

            ProfilePoint mirror = new(-station.X, station.Y);
            if (station.X > 0.001) continue;
            if (Math.Abs(station.X) > 0.001 && 2.0 * Math.Abs(station.X) < clearance)
            {
                if (CoveredByExistingCollar(request, station, clearance)) coveredStations++;
                if (CoveredByExistingCollar(request, mirror, clearance)) coveredStations++;
                continue;
            }
            if (Math.Abs(station.X) <= 0.001)
            {
                if (!CanPlace(request, group, station, clearance))
                {
                    if (ringIndex == 0 && slidePath is not null &&
                        TrySlideStation(slidePath, slideHalfLength, station, achievedSpacing, request, group,
                            clearance, isCentre: true, out ProfilePoint slidCentre, out _))
                    {
                        AddProductionHole(request, group, slidCentre, ringIndex, role, offset, stationNumber++,
                            stem, bottomFactor, ringLabel, spacing, achievedSpacing, partialAtCut);
                        coveredStations++;
                        slidStations++;
                        continue;
                    }
                    if (CoveredByExistingCollar(request, station, clearance)) coveredStations++;
                    continue;
                }
                AddProductionHole(request, group, station, ringIndex, role, offset, stationNumber++, stem,
                    bottomFactor, ringLabel, spacing, achievedSpacing, partialAtCut);
                coveredStations++;
                continue;
            }

            if (!CanPlace(request, group, station, clearance) || !CanPlace(request, group, mirror, clearance))
            {
                if (ringIndex == 0 && slidePath is not null &&
                    TrySlideStation(slidePath, slideHalfLength, station, achievedSpacing, request, group,
                        clearance, isCentre: false, out ProfilePoint slidStation, out ProfilePoint slidMirror))
                {
                    AddProductionHole(request, group, slidStation, ringIndex, role, offset, stationNumber++, stem,
                        bottomFactor, ringLabel, spacing, achievedSpacing, partialAtCut);
                    AddProductionHole(request, group, slidMirror, ringIndex, role, offset, stationNumber++, stem,
                        bottomFactor, ringLabel, spacing, achievedSpacing, partialAtCut);
                    coveredStations += 2;
                    slidStations++;
                    continue;
                }
                if (CoveredByExistingCollar(request, station, clearance)) coveredStations++;
                if (CoveredByExistingCollar(request, mirror, clearance)) coveredStations++;
                continue;
            }

            AddProductionHole(request, group, station, ringIndex, role, offset, stationNumber++, stem,
                bottomFactor, ringLabel, spacing, achievedSpacing, partialAtCut);
            AddProductionHole(request, group, mirror, ringIndex, role, offset, stationNumber++, stem,
                bottomFactor, ringLabel, spacing, achievedSpacing, partialAtCut);
            coveredStations += 2;
        }

        int added = request.Holes.Count - before;
        double coverage = stations.Count == 0 ? 0 : Math.Clamp(coveredStations / (double)stations.Count, 0, 1);
        foreach (BlastHole hole in request.Holes.Skip(before)) hole.ProductionRingCoverageRatio = coverage;
        request.Trace.Add(new DesignTraceEntry(
            ringIndex == 0 ? "Row-nearest contour ring R" : $"Stoping production ring {ringIndex}",
            added,
            "holes",
            $"offset={offset:F2} m; target S={spacing:F2} m; achieved equal-arc S={achievedSpacing:F2} m; " +
            $"non-invert arc coverage={coverage:P0}; {(stagger ? "half-station stagger" : "crown station")}" +
            (partialAtCut ? "; innermost partial ring truncated at cut envelope" : "") +
            (slidStations > 0
                ? $"; {slidStations} station(s) slid to clear foreign collars"
                : ""),
            Source));

        // A9: on a small face the cut grows until every ring R station lies inside the collar clearance
        // of a cut hole. Ring R then places no hole of its own and its path is covered by the cut holes
        // (the documented "covered by existing collar" case). Record the ring offset and target spacing so
        // the independent coverage measurement can still measure that path (PatternQualityAnalyzer).
        // ENG-22: a single own hole cannot define the ring either (the analyzer needs two to find the deliberate opening), so that case is traced the same way.
        if (ringIndex == 0 && added < 2 && coveredStations > 0)
        {
            request.Trace.Add(new DesignTraceEntry(
                AbsorbedRingTraceItem,
                Math.Round(offset, 3),
                "m",
                $"all {stations.Count} ring R stations at offset {offset:F2} m lie within the {clearance:F2} m collar clearance of cut holes " +
                $"and no slide position clears them, so ring R adds fewer than two holes of its own ({added} placed); its path is covered by the cut holes " +
                $"(target spacing S={spacing:F2} m, invert exclusion Y>={ringInvertCutY:F2} m). Not a separate ring: face too small for one at this burden.",
                Source));
        }
    }

    internal const string AbsorbedRingTraceItem = "Row-nearest contour ring R covered by cut holes";

    /// <summary>
    /// ENG-14: search along the ring path, nearest first in small steps, within
    /// +/-0.5*achievedSpacing of a station that failed CanPlace, for a position where both the
    /// station and its mirror clear all existing collars (foreign or own-group) by the same
    /// clearance floor. Never relaxes clearance. Preserves the station's centre/mirrored-pair
    /// type: a centre station only slides to another point that snaps back to the centreline.
    /// </summary>
    private static bool TrySlideStation(
        List<ProfilePoint> path,
        double halfLength,
        ProfilePoint originalStation,
        double achievedSpacing,
        Request request,
        HoleGroupType group,
        double clearance,
        bool isCentre,
        out ProfilePoint slidStation,
        out ProfilePoint slidMirror)
    {
        slidStation = originalStation;
        slidMirror = new ProfilePoint(-originalStation.X, originalStation.Y);
        if (path.Count < 2 || halfLength <= 0) return false;

        double baseDistance = ArcDistanceOfPoint(path, originalStation);
        double maxOffset = 0.5 * achievedSpacing;
        const double step = 0.05;

        for (double delta = step; delta <= maxOffset + 1e-9; delta += step)
        {
            foreach (double signedDelta in new[] { delta, -delta })
            {
                double distance = baseDistance + signedDelta;
                if (distance < 0 || distance > halfLength) continue;

                ProfilePoint candidate = PointAtDistance(path, distance);
                if (Math.Abs(candidate.X) < 0.002) candidate = candidate with { X = 0 };
                bool candidateIsCentre = Math.Abs(candidate.X) <= 0.001;
                if (candidateIsCentre != isCentre) continue;

                ProfilePoint candidateMirror = new(-candidate.X, candidate.Y);
                if (!CanPlace(request, group, candidate, clearance)) continue;
                if (!candidateIsCentre && !CanPlace(request, group, candidateMirror, clearance)) continue;

                slidStation = candidate;
                slidMirror = candidateMirror;
                return true;
            }
        }

        return false;
    }

    private static double ArcDistanceOfPoint(List<ProfilePoint> path, ProfilePoint point)
    {
        double bestDistanceSquared = double.MaxValue;
        double bestArc = 0;
        double cumulative = 0;
        for (int i = 0; i < path.Count - 1; i++)
        {
            ProfilePoint a = path[i];
            ProfilePoint b = path[i + 1];
            double vx = b.X - a.X;
            double vy = b.Y - a.Y;
            double lengthSquared = vx * vx + vy * vy;
            double segmentLength = Math.Sqrt(lengthSquared);
            double t = lengthSquared <= 1e-18
                ? 0
                : Math.Clamp(((point.X - a.X) * vx + (point.Y - a.Y) * vy) / lengthSquared, 0, 1);
            double px = a.X + t * vx;
            double py = a.Y + t * vy;
            double dx = point.X - px;
            double dy = point.Y - py;
            double distanceSquared = dx * dx + dy * dy;
            if (distanceSquared < bestDistanceSquared)
            {
                bestDistanceSquared = distanceSquared;
                bestArc = cumulative + t * segmentLength;
            }
            cumulative += segmentLength;
        }
        return bestArc;
    }

    private static void AddProductionHole(
        Request request,
        HoleGroupType group,
        ProfilePoint point,
        int ringIndex,
        string role,
        double offset,
        int station,
        double stem,
        double bottomFactor,
        string ringLabel,
        double targetSpacing,
        double achievedSpacing,
        bool partial)
    {
        string zoneText = ringIndex == 0
            ? $"{request.MethodLabel} second contour / row-nearest ring R"
            : $"{request.MethodLabel} contour-parallel stoping ring {ringLabel}";
        BlastHole hole = PatternLayoutUtil.AddHole(
            request.Holes,
            request.Input,
            group,
            point.X,
            point.Y,
            request.Input.HoleDiameter,
            request.HoleLength,
            request.LinearChargeKgPerM,
            BottomShare(request.HoleLength, stem, bottomFactor),
            0,
            stem,
            $"{zoneText}; offset = {offset:F2} m, equal-arc S = {achievedSpacing:F2} m; {Source}");
        hole.ProductionRingIndex = ringIndex;
        hole.ProductionRingRole = role;
        hole.ProductionRingOffsetM = Math.Round(offset, 3);
        hole.ProductionRingStation = station;
        hole.ProductionRingIsPartial = ringIndex > 0 && partial;
        hole.ProductionRingTargetSpacingM = Math.Round(targetSpacing, 3);
        hole.ProductionRingAchievedSpacingM = Math.Round(achievedSpacing, 3);
    }

    private static bool CanPlace(Request request, HoleGroupType group, ProfilePoint point, double clearance)
    {
        if (!TunnelSectionCatalog.Contains(request.Section, point.X, point.Y)) return false;
        if (request.Holes.Any(h => Distance(new ProfilePoint(h.X, h.Y), point) < clearance - 0.002)) return false;
        return true;
    }

    private static bool CoveredByExistingCollar(Request request, ProfilePoint point, double clearance) =>
        request.Holes.Any(h => !h.IsEmpty &&
            Distance(new ProfilePoint(h.X, h.Y), point) < clearance + 0.002);

    private static List<ProfilePoint> SymmetricNonInvertStations(
        List<ProfilePoint> polygon,
        double targetSpacing,
        double invertCutY,
        bool stagger,
        bool includeLowerChord,
        out double achievedSpacing,
        out double coveredArc,
        out double availableArc)
    {
        List<ProfilePoint> leftPath = LeftHalfPath(polygon, invertCutY, includeLowerChord);
        availableArc = PolylineLength(leftPath) * 2.0;
        coveredArc = availableArc;
        achievedSpacing = 0;
        if (leftPath.Count < 2 || availableArc < 0.2) return [];

        double halfLength = availableArc / 2.0;
        (int countPerHalf, double spacing) = SelectStationing(halfLength, Math.Max(0.2, targetSpacing), stagger);
        achievedSpacing = spacing;
        List<ProfilePoint> result = [];
        for (int i = 0; i < countPerHalf; i++)
        {
            double distance = stagger ? (i + 0.5) * spacing : i * spacing;
            distance = Math.Min(distance, halfLength);
            ProfilePoint left = PointAtDistance(leftPath, distance);
            if (Math.Abs(left.X) < 0.002) left = left with { X = 0 };
            result.Add(left);
            if (Math.Abs(left.X) > 0.001) result.Add(new ProfilePoint(-left.X, left.Y));
        }

        return result
            .GroupBy(p => (Math.Round(p.X, 3), Math.Round(p.Y, 3)))
            .Select(g => g.First())
            .ToList();
    }

    private static (int Count, double Spacing) SelectStationing(double halfLength, double target, bool stagger)
    {
        int bestCount = 1;
        double bestSpacing = halfLength;
        double bestError = double.MaxValue;
        for (int count = 1; count <= 100; count++)
        {
            double denominator = stagger ? count - 0.5 : Math.Max(1, count - 1);
            if (denominator <= 0) continue;
            double spacing = halfLength / denominator;
            if (spacing < 0.8 * target - 1e-9 || spacing > target + 1e-9) continue;
            double error = Math.Abs(spacing - target);
            if (error < bestError)
            {
                bestError = error;
                bestCount = count;
                bestSpacing = spacing;
            }
        }

        if (bestError == double.MaxValue)
        {
            int denominator = Math.Max(1, (int)Math.Ceiling(halfLength / target));
            bestSpacing = halfLength / denominator;
            bestCount = stagger ? denominator : denominator + 1;
        }
        return (bestCount, bestSpacing);
    }

    private static List<ProfilePoint> LeftHalfPath(List<ProfilePoint> polygon, double invertCutY, bool includeLowerChord)
    {
        double crownY = VerticalIntersections(polygon, 0).DefaultIfEmpty(polygon.Max(p => p.Y)).Max();
        List<double> lowerXs = HorizontalIntersections(polygon, invertCutY).Where(x => x <= 0).ToList();
        if (lowerXs.Count == 0) return [];
        double lowerX = lowerXs.Min();

        List<ProfilePoint> points = [new(0, crownY)];
        points.AddRange(polygon.Where(p => p.X < -0.001 && p.Y > invertCutY + 0.001)
            .OrderByDescending(p => p.Y)
            .ThenByDescending(p => p.X));
        points.Add(new ProfilePoint(lowerX, invertCutY));
        if (includeLowerChord)
        {
            // Close each stoping half-ring along the bottom edge of its true inward-offset
            // polygon. Ring R stays open because its lifter-clearance clip is above that offset
            // edge; placing collars on that artificial chord would violate the 0.10 m offset
            // tolerance. The stoping chords complete the production band beneath the cut while
            // the excavation invert itself remains exclusively assigned to lifters.
            points.Add(new ProfilePoint(0, invertCutY));
        }
        return points
            .Where((point, index) => index == 0 || Distance(points[index - 1], point) > 0.002)
            .ToList();
    }

    private static IEnumerable<double> VerticalIntersections(List<ProfilePoint> polygon, double x)
    {
        for (int i = 0; i < polygon.Count; i++)
        {
            ProfilePoint a = polygon[i];
            ProfilePoint b = polygon[(i + 1) % polygon.Count];
            if ((a.X <= x && b.X >= x) || (b.X <= x && a.X >= x))
            {
                if (Math.Abs(b.X - a.X) < 1e-9) continue;
                double t = (x - a.X) / (b.X - a.X);
                if (t is >= 0 and <= 1) yield return a.Y + t * (b.Y - a.Y);
            }
        }
    }

    private static IEnumerable<double> HorizontalIntersections(List<ProfilePoint> polygon, double y)
    {
        for (int i = 0; i < polygon.Count; i++)
        {
            ProfilePoint a = polygon[i];
            ProfilePoint b = polygon[(i + 1) % polygon.Count];
            if ((a.Y <= y && b.Y >= y) || (b.Y <= y && a.Y >= y))
            {
                if (Math.Abs(b.Y - a.Y) < 1e-9) continue;
                double t = (y - a.Y) / (b.Y - a.Y);
                if (t is >= 0 and <= 1) yield return a.X + t * (b.X - a.X);
            }
        }
    }

    private static bool PolygonTouchesEnvelope(List<ProfilePoint> polygon, CutEnvelope box)
    {
        ProfilePoint[] corners =
        [
            new(box.CentreX - box.HalfWidth, box.CentreY - box.HalfHeight),
            new(box.CentreX + box.HalfWidth, box.CentreY - box.HalfHeight),
            new(box.CentreX + box.HalfWidth, box.CentreY + box.HalfHeight),
            new(box.CentreX - box.HalfWidth, box.CentreY + box.HalfHeight)
        ];
        if (polygon.Any(p => box.Contains(p.X, p.Y))) return true;
        for (int i = 0; i < polygon.Count; i++)
        {
            ProfilePoint a = polygon[i];
            ProfilePoint b = polygon[(i + 1) % polygon.Count];
            for (int j = 0; j < corners.Length; j++)
            {
                if (SegmentsIntersect(a, b, corners[j], corners[(j + 1) % corners.Length])) return true;
            }
        }
        return false;
    }

    private static double DistanceToEnvelope(ProfilePoint p, CutEnvelope box)
    {
        if (box.IsElliptical)
        {
            double nx = (p.X - box.CentreX) / Math.Max(1e-9, box.HalfWidth);
            double ny = (p.Y - box.CentreY) / Math.Max(1e-9, box.HalfHeight);
            double normalizedRadius = Math.Sqrt(nx * nx + ny * ny);
            return Math.Max(0, normalizedRadius - 1.0) * Math.Min(box.HalfWidth, box.HalfHeight);
        }
        double dx = Math.Max(0, Math.Abs(p.X - box.CentreX) - box.HalfWidth);
        double dy = Math.Max(0, Math.Abs(p.Y - box.CentreY) - box.HalfHeight);
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static bool SegmentsIntersect(ProfilePoint a, ProfilePoint b, ProfilePoint c, ProfilePoint d)
    {
        double o1 = Cross(a, b, c);
        double o2 = Cross(a, b, d);
        double o3 = Cross(c, d, a);
        double o4 = Cross(c, d, b);
        return o1 * o2 <= 1e-9 && o3 * o4 <= 1e-9;
    }

    private static double Cross(ProfilePoint a, ProfilePoint b, ProfilePoint c) =>
        (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);

    private static bool PointInPolygon(List<ProfilePoint> polygon, double x, double y)
    {
        bool inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            ProfilePoint pi = polygon[i];
            ProfilePoint pj = polygon[j];
            bool crosses = (pi.Y > y) != (pj.Y > y) &&
                           x < (pj.X - pi.X) * (y - pi.Y) / (pj.Y - pi.Y + 1e-30) + pi.X;
            if (crosses) inside = !inside;
        }
        return inside;
    }

    private static List<ProfilePoint> NormalizePolygon(IReadOnlyList<ProfilePoint> points)
    {
        List<ProfilePoint> result = [];
        foreach (ProfilePoint point in points)
        {
            if (result.Count == 0 || Distance(result[^1], point) > 0.001) result.Add(point);
        }
        if (result.Count > 2 && Distance(result[0], result[^1]) < 0.001) result.RemoveAt(result.Count - 1);
        return result;
    }

    private static double SignedArea(List<ProfilePoint> polygon)
    {
        double sum = 0;
        for (int i = 0; i < polygon.Count; i++)
        {
            ProfilePoint a = polygon[i];
            ProfilePoint b = polygon[(i + 1) % polygon.Count];
            sum += a.X * b.Y - b.X * a.Y;
        }
        return 0.5 * sum;
    }

    private static bool TryLineIntersection(ProfilePoint p, double rx, double ry, ProfilePoint q,
        double sx, double sy, out ProfilePoint intersection)
    {
        double cross = rx * sy - ry * sx;
        if (Math.Abs(cross) < 1e-9)
        {
            intersection = default!;
            return false;
        }
        double qpx = q.X - p.X;
        double qpy = q.Y - p.Y;
        double t = (qpx * sy - qpy * sx) / cross;
        intersection = new ProfilePoint(p.X + t * rx, p.Y + t * ry);
        return true;
    }

    private static (double X, double Y) InwardNormal(double dx, double dy, bool counterClockwise) =>
        counterClockwise ? (-dy, dx) : (dy, -dx);

    private static (double X, double Y) Unit(double x, double y)
    {
        double length = Math.Sqrt(x * x + y * y);
        return length <= 1e-12 ? (0, 0) : (x / length, y / length);
    }

    private static double PolylineLength(List<ProfilePoint> points)
    {
        double length = 0;
        for (int i = 1; i < points.Count; i++) length += Distance(points[i - 1], points[i]);
        return length;
    }

    private static ProfilePoint PointAtDistance(List<ProfilePoint> path, double distance)
    {
        if (distance <= 0) return path[0];
        double remaining = distance;
        for (int i = 1; i < path.Count; i++)
        {
            double segment = Distance(path[i - 1], path[i]);
            if (remaining <= segment + 1e-9)
            {
                double t = segment <= 1e-9 ? 0 : remaining / segment;
                return new ProfilePoint(
                    path[i - 1].X + t * (path[i].X - path[i - 1].X),
                    path[i - 1].Y + t * (path[i].Y - path[i - 1].Y));
            }
            remaining -= segment;
        }
        return path[^1];
    }

    private static double Distance(ProfilePoint a, ProfilePoint b) =>
        Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));

    private static double BottomShare(double length, double stem, double factor)
    {
        double chargeable = Math.Max(0.01, length - stem);
        return Math.Clamp(length * factor / chargeable, 0, 1);
    }
}
