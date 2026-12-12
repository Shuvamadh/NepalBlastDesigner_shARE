using NepalBlastDesigner.Core;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.Engine;

/// <summary>
/// Shared geometry/layout helpers for the strict design engines.
/// Layout principles that keep patterns orderly instead of haphazard:
///  - left/right mirror symmetry about the tunnel centreline,
///  - even spacing (row span divided into equal intervals, never leftover gaps),
///  - stoping rows on constant elevations between lifters and crown,
///  - contour holes distributed at equal arc length along the perimeter.
/// </summary>
internal static class PatternLayoutUtil
{
    internal static (double MinX, double MinY, double MaxX, double MaxY) Bounds(TunnelSectionProfile section)
    {
        if (section.SampledBoundary.Count == 0)
        {
            return (-section.Width / 2.0, -section.Height / 2.0, section.Width / 2.0, section.Height / 2.0);
        }
        return (section.SampledBoundary.Min(p => p.X), section.SampledBoundary.Min(p => p.Y),
                section.SampledBoundary.Max(p => p.X), section.SampledBoundary.Max(p => p.Y));
    }

    /// <summary>
    /// Lifter-row wall-to-wall span and invert following. On a flat invert this is the old
    /// horizontal row at minY + inset. On a dished/curved invert the old row only crossed the middle
    /// of the dish (its y is the lowest point), leaving both invert corners without a hole (owner
    /// report 2026-09-26, compact 3.8 m section). The span is now taken at the invert-corner level
    /// (the lowest y where the section reaches 95% of its bottom-third maximum width) and each station
    /// sits <paramref name="inset"/> above the invert directly below it.
    /// </summary>
    internal static (double Left, double Right) LifterSpan(TunnelSectionProfile section, double inset)
    {
        (double minX, double minY, double maxX, double maxY) = Bounds(section);
        double top = minY + (maxY - minY) / 3.0;
        double widest = 0;
        for (double y = minY + inset; y <= top; y += 0.01)
            if (TryHorizontalSpan(section, y, out double l, out double r)) widest = Math.Max(widest, r - l);
        for (double y = minY + inset; y <= top; y += 0.01)
            if (TryHorizontalSpan(section, y, out double l, out double r) && r - l >= 0.95 * widest)
                return (l, r);
        return TryHorizontalSpan(section, minY + inset, out double l0, out double r0) ? (l0, r0) : (minX + 0.2, maxX - 0.2);
    }

    /// <summary>Collar y for a lifter at <paramref name="x"/>: <paramref name="inset"/> above the invert
    /// boundary directly below (the lowest y inside the section at that x).</summary>
    internal static double LifterY(TunnelSectionProfile section, double x, double inset)
    {
        (double _, double minY, double _, double maxY) = Bounds(section);
        for (double y = minY; y <= maxY; y += 0.005)
            if (TunnelSectionCatalog.Contains(section, x, y)) return y + inset;
        return minY + inset;
    }

    internal static bool TryHorizontalSpan(TunnelSectionProfile section, double y, out double left, out double right)
    {
        left = right = 0;
        List<double> intersections = [];
        IReadOnlyList<ProfilePoint> points = section.SampledBoundary;
        for (int i = 0; i < points.Count - 1; i++)
        {
            ProfilePoint a = points[i];
            ProfilePoint b = points[i + 1];
            if (Math.Abs(a.Y - b.Y) <= 1e-9) continue;
            bool crosses = (a.Y <= y && b.Y > y) || (b.Y <= y && a.Y > y);
            if (!crosses) continue;
            double t = (y - a.Y) / (b.Y - a.Y);
            intersections.Add(a.X + t * (b.X - a.X));
        }
        if (intersections.Count < 2) return false;
        intersections.Sort();
        double best = double.NegativeInfinity;
        for (int i = 0; i < intersections.Count - 1; i += 2)
        {
            double w = intersections[i + 1] - intersections[i];
            if (w > best)
            {
                best = w;
                left = intersections[i];
                right = intersections[i + 1];
            }
        }
        return best > 0;
    }

    /// <summary>Evenly spaced positions across [left, right] with spacing not exceeding maxSpacing. Always symmetric about the interval centre.</summary>
    internal static List<double> EvenPositions(double left, double right, double maxSpacing, double overshoot = 0.0)
    {
        double span = right - left;
        if (span <= 0.05) return [(left + right) / 2.0];
        double s = Math.Max(0.2, maxSpacing);
        // overshoot > 0: a spacing up to s x (1 + overshoot) is accepted instead of adding a hole (rounding to a whole
        // number of holes, NTNU 2A-05 sec. 6.13: "adjust the recommended burden and spacing to get an integer number").
        int gaps = (int)Math.Ceiling(span / s);
        if (overshoot > 0 && gaps > 1 && span / (gaps - 1) <= s * (1 + overshoot)) gaps--;
        int count = Math.Max(2, gaps + 1);
        double actual = span / (count - 1);
        List<double> positions = [];
        for (int i = 0; i < count; i++) positions.Add(left + i * actual);
        return positions;
    }

    /// <summary>
    /// ENG-36: contour stations at equal arc steps (actual spacing <= S, as close to S as possible), mirrored
    /// about the centreline unless the bedding rule makes the spacing asymmetric. The left half is walked from
    /// the crown centreline to the invert centreline and mirrored, so paired collars and the single crown
    /// centreline collar stay consistent. Replaces the old per-vertex boundary samples, which left contour
    /// holes at 0.6S-0.85S after the 0.6*S proximity filter.
    /// </summary>
    internal static BoundaryArcSampler.Result ContourStations(TunnelSectionProfile section, double spacing, ContourBeddingRule? rule = null)
    {
        BoundaryArcSampler.SpacingFactor? factor = rule is null ? null : rule.Factor;
        bool mirror = rule is null || rule.MirrorSymmetric;
        if (!mirror) return BoundaryArcSampler.SampleClosed(section, spacing, factor);

        BoundaryArcSampler.Result half = BoundaryArcSampler.SampleLeftHalf(section, spacing, factor);
        if (!half.Mirrored) return half;
        List<ProfilePoint> result = [];
        double centerTolerance = 1e-6;
        foreach (ProfilePoint point in half.Points)
        {
            if (Math.Abs(point.X) <= centerTolerance)
            {
                result.Add(new ProfilePoint(0, point.Y, point.Tag));
                continue;
            }
            result.Add(point);
            result.Add(new ProfilePoint(-point.X, point.Y, point.Tag));
        }
        return half with { Points = result };
    }

    /// <summary>
    /// ENG-36 slide-along-arc fallback. A contour station rejected only by proximity to a non-contour hole is tried at
    /// +-0.1S, +-0.2S, +-0.3S along the perimeter (positive = toward the invert, the same for both halves, so a mirrored
    /// pair slides consistently); the first position that passes <paramref name="acceptable"/> (all the engine's own
    /// checks, run on the collar position 0.10 m inside the outline) is used. The centreline station is never slid.
    /// </summary>
    internal static bool TrySlideStation(TunnelSectionProfile section, ProfilePoint boundary, double spacing,
        double minY, double maxY, Func<ProfilePoint, double, double, bool> acceptable, out ProfilePoint slid, out double x, out double y)
    {
        slid = boundary; x = y = 0;
        if (Math.Abs(boundary.X) <= 1e-6) return false;
        foreach (double f in new[] { 0.1, -0.1, 0.2, -0.2, 0.3, -0.3 })
        {
            ProfilePoint candidate = BoundaryArcSampler.SlideAlong(section, boundary, f * spacing);
            if (BoundaryZone(candidate, minY, maxY) == "invert") continue;
            (double cx, double cy) = OffsetInside(section, candidate, 0.10);
            if (!TunnelSectionCatalog.Contains(section, cx, cy)) continue;
            if (!acceptable(candidate, cx, cy)) continue;
            slid = candidate; x = cx; y = cy;
            return true;
        }
        return false;
    }

    internal static bool TooCloseToNonContour(IEnumerable<BlastHole> holes, double x, double y, double clearance) =>
        holes.Any(h => h.Group != HoleGroupType.Contour && Math.Sqrt(Math.Pow(h.X - x, 2) + Math.Pow(h.Y - y, 2)) < clearance);

    internal static DesignTraceEntry SlidTrace(int slid) => new("Contour stations slid along the arc", slid, "-",
        "A contour station whose equal-arc position was rejected only because a non-contour hole was too close is moved along the perimeter by " +
        "+-0.1S, +-0.2S or +-0.3S (mirrored pairs by the same amount, toward the invert first) to the first position that passes every placement check; " +
        "otherwise it is dropped as before. This keeps the contour gap below 1.2*S (matrix check A5). A value of 0 means no station needed it.",
        "ENG-36 (owner decision 2026-12-07) - project layout rule, not a published constant");

    /// <summary>Mean centre-to-centre distance of adjacent contour holes, taken in angular order about the section
    /// centre (starting at the invert). Gaps wider than 2.2*S (the open invert, omitted corner stations) are not counted.</summary>
    internal static (double Mean, int Gaps) MeanContourSpacing(TunnelSectionProfile section, IEnumerable<BlastHole> holes, double spacing)
    {
        (double minX, double minY, double maxX, double maxY) = Bounds(section);
        double cx = (minX + maxX) / 2.0, cy = (minY + maxY) / 2.0;
        List<BlastHole> ring = holes.Where(h => h.Group == HoleGroupType.Contour)
            .OrderBy(h => (Math.Atan2(h.Y - cy, h.X - cx) + Math.PI / 2.0 + 4 * Math.PI) % (2 * Math.PI)).ToList();
        double sum = 0;
        int n = 0;
        for (int i = 1; i < ring.Count; i++)
        {
            double d = Math.Sqrt(Math.Pow(ring[i].X - ring[i - 1].X, 2) + Math.Pow(ring[i].Y - ring[i - 1].Y, 2));
            if (d > 2.2 * spacing) continue;
            sum += d;
            n++;
        }
        return (n > 0 ? sum / n : 0, n);
    }

    /// <summary>Adds the ENG-36 built-spacing trace and, when the bedding rule applied, its traces (both engines).</summary>
    internal static void AddContourSpacingTraces(List<DesignTraceEntry> trace, TunnelSectionProfile section, IEnumerable<BlastHole> holes,
        double sContour, BoundaryArcSampler.Result stations, ContourBeddingRule? rule, string sourceOfS)
    {
        (double mean, int pairs) = MeanContourSpacing(section, holes, sContour);
        trace.Add(new("Contour built spacing (mean along perimeter)", Math.Round(mean, 3), "m",
            $"Mean centre-to-centre distance of {pairs} adjacent contour-hole pairs measured on the built collars (angular order about the section centre, " +
            $"gaps > 2.2*S such as the open invert not counted) = {mean:F3} m vs traced Contour spacing S = {sContour:F2} m. Stations are placed at equal arc steps " +
            "(step = arc length / ceil(arc length / S)), so the built spacing is <= S; collars sit 0.10 m inside the outline, which shortens the ring slightly.",
            "ENG-36 equal-arc contour sampler (engine layout rule); S from " + sourceOfS));
        if (rule is null) return;
        trace.Add(new("Contour spacing bedding rule (applied)", Math.Round(rule.ApparentDipDeg, 1), "deg apparent dip",
            string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Spacing along the perimeter x f, f = 1 + k*cos(2*gamma), k = {0:0.00}, gamma = acute angle between the perimeter tangent and the bedding trace in the face plane " +
                "(apparent dip {1:0.0} deg from tan(a) = tan(dip)*|cos(DD - (azimuth + 90))|); factor used {2:0.000} (perpendicular) to {3:0.000} (parallel); {4}; {5}. {6}",
                ContourBeddingRule.K, rule.ApparentDipDeg, stations.MinFactor, stations.MaxFactor, rule.SetDescription,
                rule.MirrorSymmetric ? "mirror-symmetric sampling kept (apparent dip within 5 deg of 0 or 90)" : "full perimeter sampled without mirroring (factor is not mirror-symmetric)",
                "Zones, tags and the 0.6*S proximity filter are unchanged."),
            ContourBeddingRule.Source));
        trace.Add(new("Contour burden bedding rule (not applied)", 1.0, "x",
            "NTNU 2A-05 section 3.4 also asks for the contour burden to be reduced perpendicular to the bedding and increased parallel to it. " +
            "That is NOT applied to the burden in this version: contour burden geometry is unchanged, only the spacing along the perimeter follows the rule.",
            ContourBeddingRule.Source));
    }

    internal static string BoundaryZone(ProfilePoint point, double minY, double maxY)
    {
        string tag = point.Tag.ToLowerInvariant();
        if (tag.Contains("invert", StringComparison.Ordinal) || tag.Contains("bottom", StringComparison.Ordinal)) return "invert";
        if (point.Y <= minY + (maxY - minY) * 0.14) return "invert";
        if (point.Y >= minY + (maxY - minY) * 0.72) return "crown";
        return "wall";
    }

    internal static (double X, double Y) OffsetInside(TunnelSectionProfile section, ProfilePoint boundary, double offset)
    {
        (double minX, double minY, double maxX, double maxY) = Bounds(section);
        double cx = (minX + maxX) / 2.0;
        double cy = (minY + maxY) / 2.0;
        double dx = cx - boundary.X;
        double dy = cy - boundary.Y;
        double len = Math.Sqrt(dx * dx + dy * dy);
        if (len <= 1e-9) return (boundary.X, boundary.Y);
        return (boundary.X + dx / len * offset, boundary.Y + dy / len * offset);
    }

    internal static bool TooClose(IEnumerable<BlastHole> holes, double x, double y, double clearance) =>
        holes.Any(h => Math.Sqrt(Math.Pow(h.X - x, 2) + Math.Pow(h.Y - y, 2)) < clearance);

    internal static ProfilePoint CutCenter(TunnelSectionProfile section)
    {
        (double _, double minY, double _, double maxY) = Bounds(section);
        double height = Math.Max(0.1, maxY - minY);
        foreach (double ratio in new[] { 0.40, 0.45, 0.35, 0.50, 0.30 })
        {
            double y = minY + height * ratio;
            if (TunnelSectionCatalog.Contains(section, 0, y) &&
                TryHorizontalSpan(section, y, out double l, out double r) &&
                r - l >= section.Width * 0.5)
            {
                return new ProfilePoint(0, y);
            }
        }
        return new ProfilePoint(0, minY + height * 0.45);
    }

    internal static BlastHole AddHole(List<BlastHole> holes, DesignInput input, HoleGroupType group, double x, double y,
        double diameter, double length, double linearChargeKgPerM, double bottomShare, double angle, double stem, string remarks)
    {
        double chargeable = group == HoleGroupType.Empty ? 0 : Math.Max(0.0, length - stem);
        double bottomLen = chargeable * Math.Clamp(bottomShare, 0, 1);
        double columnLen = Math.Max(0, chargeable - bottomLen);
        double bottomKg = linearChargeKgPerM * bottomLen;
        // Column charge runs at the engine-decided fraction already folded into linearChargeKgPerM by callers
        BlastHole hole = new()
        {
            Group = group,
            X = Math.Round(x, 3),
            Y = Math.Round(y, 3),
            Diameter = diameter,
            Length = Math.Round(length, 2),
            Angle = Math.Round(angle, 1),
            StemLength = Math.Round(group == HoleGroupType.Empty ? 0 : stem, 2),
            Remarks = remarks
        };
        hole.BottomChargeLength = Math.Round(bottomLen, 2);
        hole.ColumnChargeLength = Math.Round(columnLen, 2);
        hole.BottomChargeKg = Math.Round(bottomKg, 2);
        holes.Add(hole);
        return hole;
    }

    /// <summary>Minimum production-zone collar clearance used by the verification and layout
    /// rules. The compact cut cluster is exempt because its close spacing creates the opening.</summary>
    internal static double MinimumCollarClearance(DesignInput input) =>
        Math.Max(0.30, 8.0 * input.HoleDiameter / 1000.0);

    /// <summary>
    /// S9 item (d), revised by ENG-46 (owner: "do what is the good blasting pattern", 2026-12-12): minimum collar
    /// distance between a corner lifter and the nearest wall-contour hole. The corner stays a single charged station
    /// (no doubled pair), but the next hole up the wall is an ordinary contour neighbour: 0.75 x S_contour, the low end
    /// of the spacing band matrix A5 accepts for every contour pair (0.75-1.25 S), floored at the production collar
    /// clearance. It was one full lifter spacing (0.9-1.2 m), which with the stations skipped in the invert band left
    /// the wall foot 1.4-2.1 m without a contour hole (docs/verification/VAL2_VAL3_CHARGE_AND_BURDEN_2026-12-12.md).
    /// </summary>
    internal static double CornerLifterClearance(DesignInput input, double contourSpacing) =>
        Math.Max(WallFootClearanceFactor * contourSpacing, MinimumCollarClearance(input));

    internal const double WallFootClearanceFactor = 0.75;

    /// <summary>Largest corner-lifter to first-wall-contour distance left unfilled, in contour spacings (the A5 upper band).</summary>
    internal const double WallFootMaxGapFactor = 1.25;

    /// <summary>
    /// ENG-46: closes the wall foot. Where the distance from a corner lifter to the lowest contour hole on its wall exceeds
    /// 1.25 x S_contour, contour holes are added on the wall between them at equal spacing (no closer than the corner
    /// clearance to the lifter, so a gap of up to 1.5 x S_contour can remain), and the smooth-blasting spacing runs down
    /// to the corner. Project layout rule, not a published constant. Returns the number of holes added. Holes are placed 0.10 m inside the profile like every contour station.
    /// </summary>
    internal static int FillWallFoot(List<BlastHole> holes, TunnelSectionProfile section, double sContour, double cornerClearance,
        Action<double, double> addContour)
    {
        int added = 0;
        foreach (BlastHole corner in CornerLifters(holes))
        {
            int side = Math.Sign(corner.X);
            if (side == 0) continue;
            BlastHole? lowest = holes
                .Where(h => h.Group == HoleGroupType.Contour && Math.Sign(h.X) == side && h.Y > corner.Y)
                .OrderBy(h => h.Y).FirstOrDefault();
            if (lowest is null) continue;
            double gap = Math.Sqrt(Math.Pow(lowest.X - corner.X, 2) + Math.Pow(lowest.Y - corner.Y, 2));
            if (gap <= WallFootMaxGapFactor * sContour) continue;
            int n = (int)Math.Ceiling(gap / sContour) - 1;
            while (n > 0 && gap / (n + 1) < cornerClearance) n--;
            for (int k = 1; k <= n; k++)
            {
                double targetY = corner.Y + k * (lowest.Y - corner.Y) / (n + 1);
                // The wall at this height from the profile's own horizontal span (works for polygon profiles whose
                // sampled boundary holds only the vertices, such as rectangular and D sections).
                if (!TryHorizontalSpan(section, targetY, out double left, out double right)) continue;
                ProfilePoint boundary = new(side < 0 ? left : right, targetY);
                (double x, double y) = OffsetInside(section, boundary, 0.10);
                if (!TunnelSectionCatalog.Contains(section, x, y)) continue;
                if (TooClose(holes, x, y, Math.Min(cornerClearance, 0.6 * sContour))) continue;
                addContour(x, y);
                added++;
            }
        }
        return added;
    }

    internal static DesignTraceEntry WallFootTrace(int added, double sContour, double cornerClearance) =>
        new("Wall-foot contour holes added", added, "-",
            $"Where a corner lifter is more than {WallFootMaxGapFactor:0.##} x S_contour = {WallFootMaxGapFactor * sContour:F2} m from the lowest " +
            $"contour hole on its wall, contour holes are added between them at equal spacing, none closer than the corner clearance " +
            $"{cornerClearance:F2} m ({WallFootClearanceFactor:0.##} x S_contour) to the corner lifter, so the smooth-blasting spacing runs down to the corner and the corner " +
            "stays one charged station. Because no added hole may sit closer than the corner clearance, a gap of up to 1.5 x S_contour can " +
            "remain where one more hole would not fit. A value of 0 means both wall feet were already within the band.",
            "ENG-46 (owner 2026-12-12: 'do what is the good blasting pattern'); project layout rule, not a published constant; contour spacing " +
            "S_contour from Zare & Bruland 2006 Table 2");

    /// <summary>
    /// The corner lifters: the outermost collar on each side of the single lifter row, i.e. the
    /// first and last station EvenPositions yields. Same definition DetonatorPlanEngine already
    /// uses to fire them last (lifters ordered by X, then [0] and [^1]), so layout and initiation
    /// cannot disagree about which holes the corners are.
    /// </summary>
    internal static List<BlastHole> CornerLifters(IEnumerable<BlastHole> holes)
    {
        List<BlastHole> lifters = [.. holes.Where(h => h.Group == HoleGroupType.Lifter).OrderBy(h => h.X)];
        return lifters.Count switch
        {
            0 => [],
            1 => [lifters[0]],
            _ => [lifters[0], lifters[^1]]
        };
    }

    /// <summary>Published basis for running the lifter row wall to wall and firing the two end
    /// (corner) collars last. Shared by both engines' lifter trace entries.</summary>
    internal const string LifterFullSpanCitation =
        "DoED Nepal Fig. 6-12 lifter row (row 26 locator per S9_IMPLEMENTATION_PLAN_2026-08-23.md item (d); " +
        "secondary citation, engineering approximation); " +
        "FR-01 field round sheet (FR-01 headrace field rounds, same full-span lifter row)";

    internal static bool IsClearOfOtherZones(IEnumerable<BlastHole> holes, HoleGroupType group,
        double x, double y, double clearance)
    {
        foreach (BlastHole existing in holes)
        {
            bool bothCutCluster = group is HoleGroupType.Cut or HoleGroupType.Empty &&
                                  existing.Group is HoleGroupType.Cut or HoleGroupType.Empty;
            if (bothCutCluster || existing.Group == group) continue;
            double distance = Math.Sqrt(Math.Pow(existing.X - x, 2) + Math.Pow(existing.Y - y, 2));
            if (distance < clearance - 1e-9) return false;
        }
        return true;
    }

    /// <summary>Finalize charge totals after bottom/column kg have been set by the engine.</summary>
    internal static void FinalizeCharges(IEnumerable<BlastHole> holes, ExplosiveProduct explosive)
    {
        double cartridgeMass = explosive.CartridgeMass > 0
            ? explosive.CartridgeMass
            : explosive.Density * Math.PI * Math.Pow(explosive.CartridgeDiameter / 1000.0, 2) / 4.0 * (explosive.CartridgeLength > 0 ? explosive.CartridgeLength : 250) / 1000.0;
        foreach (BlastHole hole in holes)
        {
            if (hole.IsEmpty)
            {
                hole.ChargeKg = 0;
                hole.BottomChargeKg = 0;
                hole.ColumnChargeKg = 0;
                hole.BottomChargeLength = 0;
                hole.ColumnChargeLength = 0;
                continue;
            }
            hole.ChargeKg = Math.Round(hole.BottomChargeKg + hole.ColumnChargeKg, 2);
            hole.BottomCartridgeCount = cartridgeMass > 0 ? Math.Round(hole.BottomChargeKg / cartridgeMass, 1) : 0;
            hole.ColumnCartridgeCount = cartridgeMass > 0 ? Math.Round(hole.ColumnChargeKg / cartridgeMass, 1) : 0;
        }
    }

    internal static void NumberHoles(List<BlastHole> holes)
    {
        Dictionary<HoleGroupType, int> counts = [];
        foreach (BlastHole hole in holes.OrderBy(h => h.Group).ThenBy(h => h.Y).ThenBy(h => h.X))
        {
            counts.TryAdd(hole.Group, 0);
            counts[hole.Group]++;
            string prefix = hole.Group switch
            {
                HoleGroupType.Cut => "C",
                HoleGroupType.Empty => "E",
                HoleGroupType.Stoping => "S",
                HoleGroupType.Contour => "P",
                HoleGroupType.Lifter => "L",
                HoleGroupType.Auxiliary => "A",
                _ => "H"
            };
            hole.HoleId = prefix + counts[hole.Group].ToString("00");
        }
    }

    internal static void ApplyPerimeterLookoutAngles(DesignInput input, List<BlastHole> holes)
    {
        double baseAngle = Math.Max(0.0, Math.Abs(input.LookoutAngle));
        if (baseAngle <= 0) return;

        foreach (BlastHole h in holes)
        {
            if (h.Group is not HoleGroupType.Contour and not HoleGroupType.Lifter) continue;

            if (Math.Abs(h.X) < 0.05)
            {
                h.Angle = Math.Round(baseAngle, 1);
                continue;
            }

            double angle = Math.Max(baseAngle, Math.Abs(h.Angle));
            h.Angle = Math.Round(Math.Sign(h.X) * angle, 1);
        }
    }

    internal static void AssignGlobalCoordinates(DesignInput input, List<BlastHole> holes)
    {
        TunnelSectionProfile? section = null;
        try
        {
            section = TunnelSectionCatalog.Build(input);
        }
        catch (ArgumentException)
        {
            // Validation normally catches this before calculation. Keep coordinate assignment
            // robust for temporary dump tools or manually edited legacy projects.
        }

        double a = input.AzimuthDegrees * Math.PI / 180.0;
        double axisX = Math.Sin(a);
        double axisY = Math.Cos(a);
        double rightX = Math.Cos(a);
        double rightY = -Math.Sin(a);
        double faceX = input.OriginX + input.ChainageMeters * axisX;
        double faceY = input.OriginY + input.ChainageMeters * axisY;
        double faceZ = input.OriginZ + input.ChainageMeters * input.GradientPercent / 100.0;
        foreach (BlastHole h in holes)
        {
            double holeAngle = h.Angle * Math.PI / 180.0;
            double toeOffset = h.Length * Math.Sin(Math.Abs(holeAngle));
            double bottomAdvance = h.Length * Math.Cos(Math.Abs(holeAngle));
            (double dx, double dy) = ToeDirection(section, h, holeAngle);
            h.BottomX = Math.Round(h.X + toeOffset * dx, 3);
            h.BottomY = Math.Round(h.Y + toeOffset * dy, 3);
            h.BottomAdvance = Math.Round(bottomAdvance, 3);
            h.RealX = Math.Round(faceX + h.X * rightX, 3);
            h.RealY = Math.Round(faceY + h.X * rightY, 3);
            h.RealZ = Math.Round(faceZ + h.Y, 3);
            h.BottomRealX = Math.Round(faceX + bottomAdvance * axisX + h.BottomX * rightX, 3);
            h.BottomRealY = Math.Round(faceY + bottomAdvance * axisY + h.BottomX * rightY, 3);
            h.BottomRealZ = Math.Round(faceZ + h.BottomY + bottomAdvance * input.GradientPercent / 100.0, 3);
        }
    }

    private static (double X, double Y) ToeDirection(TunnelSectionProfile? section, BlastHole hole, double signedAngleRad)
    {
        if (hole.Group is HoleGroupType.Contour or HoleGroupType.Lifter)
        {
            (double nx, double ny) = OutwardSectionNormal(section, hole.X, hole.Y);
            double nLen = Math.Sqrt(nx * nx + ny * ny);
            if (nLen > 1e-9) return (nx / nLen, ny / nLen);
        }

        double sign = Math.Sign(signedAngleRad);
        return sign == 0 ? (0, 0) : (sign, 0);
    }

    private static (double X, double Y) OutwardSectionNormal(TunnelSectionProfile? section, double x, double y)
    {
        if (section is not null)
        {
            ProfilePoint nearest = TunnelSectionCatalog.NearestBoundaryPoint(section, x, y);
            double dx = nearest.X - x;
            double dy = nearest.Y - y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len > 1e-9) return (dx / len, dy / len);
        }

        double fallbackLen = Math.Sqrt(x * x + y * y);
        return fallbackLen > 1e-9 ? (x / fallbackLen, y / fallbackLen) : (0, -1);
    }

    /// <summary>Fully coupled linear charge concentration of the explosive, kg/m.</summary>
    internal static double LinearCharge(ExplosiveProduct explosive)
    {
        double dc = explosive.CartridgeDiameter / 1000.0;
        return explosive.Density * Math.PI * dc * dc / 4.0;
    }
}
