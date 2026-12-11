using NepalBlastDesigner.Core;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.Simulation;

/// <summary>A 2D point in the face plane, metres (X horizontal, Y vertical, as in <see cref="BlastHole"/>).</summary>
public readonly record struct SimPoint(double X, double Y);

/// <summary>One drilled hole as a circular void in the face-plane model.</summary>
public sealed record SimulationHole(
    int Index,
    string HoleId,
    double X,
    double Y,
    double RadiusM,
    bool IsCharged,
    double ChargeKg,
    double DelayMs,
    double ChargeDiameterMm)
{
    public double DiameterMm => RadiusM * 2000.0;
}

/// <summary>
/// Step 1 result: the rock domain (outer polygon), the excavation profile, and the holes that
/// become circular voids. All coordinates are metres in the face plane.
/// </summary>
public sealed record SimulationGeometry(
    IReadOnlyList<SimPoint> OuterBoundary,
    IReadOnlyList<SimPoint> ExcavationProfile,
    IReadOnlyList<SimulationHole> Holes,
    IReadOnlyList<string> Warnings)
{
    public (double MinX, double MinY, double MaxX, double MaxY) Bounds()
    {
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (SimPoint p in OuterBoundary)
        {
            minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X);
            minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y);
        }
        return (minX, minY, maxX, maxY);
    }

    /// <summary>Area of the rock domain minus all hole voids, m2.</summary>
    public double RockAreaM2() =>
        Math.Abs(SimulationGeometryBuilder.PolygonArea(OuterBoundary)) - Holes.Sum(h => Math.PI * h.RadiusM * h.RadiusM);
}

/// <summary>
/// Builds the 2D face-plane model: rock inside the excavation profile plus an outer margin of rock,
/// with every charged and empty (relief) hole as a circular void. The floor is part of the closed
/// profile, so the margin also puts rock below the floor (lifters shoot against it).
/// </summary>
public static class SimulationGeometryBuilder
{
    /// <summary>Spacing of the resampled boundary polyline, m (geometry fidelity only, not physics).</summary>
    private const double BoundarySpacingM = 0.25;

    /// <summary>
    /// True when the hole is loaded for the scope, using the same zones as zone charging (<see cref="ZoneChargingPlanExtensions.ZoneOf"/>):
    /// Cut only = Cut; Cut and stoping = Cut + Stoping (the Stoping zone includes the Auxiliary easers); Whole round = every zone
    /// (also the row nearest the contour, contour and lifters).
    /// </summary>
    public static bool InScope(BlastHole hole, SimulationScope scope) => scope switch
    {
        SimulationScope.CutOnly => ZoneChargingPlanExtensions.ZoneOf(hole) == ChargeZone.Cut,
        SimulationScope.CutAndStoping => ZoneChargingPlanExtensions.ZoneOf(hole) is ChargeZone.Cut or ChargeZone.Stoping,
        _ => true
    };

    public static SimulationGeometry Build(BlastDesign design, SimulationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(settings);
        List<string> warnings = [];

        List<ProfilePoint> sampled = TunnelSectionCatalog.Build(design.Input).SampledBoundary;
        List<SimPoint> profile = Normalize(sampled.Select(p => new SimPoint(p.X, p.Y)).ToList());
        if (profile.Count < 3)
            throw new InvalidOperationException("The excavation profile has fewer than 3 points; cannot build the rock domain.");

        List<SimPoint> outer = OffsetOutward(Resample(profile, BoundarySpacingM), Math.Max(0.1, settings.OuterMarginM));
        if (outer.Count == 0)
        {
            (double minX, double minY, double maxX, double maxY) = BoundsOf(profile);
            double m = Math.Max(0.1, settings.OuterMarginM);
            outer = [new(minX - m, minY - m), new(maxX + m, minY - m), new(maxX + m, maxY + m), new(minX - m, maxY + m)];
            warnings.Add("The offset outer boundary self-intersected; a rectangular rock block (profile bounding box plus margin) is used instead.");
        }

        double cartridgeMm = design.Input.ExplosiveSnapshot.CartridgeDiameter;
        List<SimulationHole> holes = [];
        int idx = 0;
        foreach (BlastHole h in design.Pattern.Holes)
        {
            double dMm = h.Diameter;
            if (dMm <= 0)
                dMm = h.IsEmpty ? design.Input.EmptyHoleDiameter : design.Input.HoleDiameter;
            if (dMm <= 0)
            {
                warnings.Add($"Hole {h.HoleId} has no diameter and was skipped.");
                continue;
            }
            double r = dMm / 2000.0;
            bool charged = !h.IsEmpty && h.ChargeKg > 0 && InScope(h, settings.Scope);
            if (!PointInsidePolygon(new SimPoint(h.X, h.Y), outer) || MinDistanceToPolygon(new SimPoint(h.X, h.Y), outer) < r * 1.2)
            {
                warnings.Add($"Hole {h.HoleId} lies outside the modelled rock domain and was skipped.");
                continue;
            }
            double chargeDia = charged ? Math.Min(cartridgeMm > 0 ? cartridgeMm : dMm, dMm) : 0;
            holes.Add(new SimulationHole(idx++, h.HoleId, h.X, h.Y, r, charged, charged ? h.ChargeKg : 0, h.DelayTimeMs, chargeDia));
        }

        // Overlapping voids cannot be meshed; drop the smaller one and say so.
        for (int i = 0; i < holes.Count; i++)
        {
            for (int j = i + 1; j < holes.Count; j++)
            {
                SimulationHole a = holes[i], b = holes[j];
                double d = Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
                double minLigament = 0.25 * Math.Min(a.RadiusM, b.RadiusM);
                if (d < a.RadiusM + b.RadiusM + minLigament)
                {
                    SimulationHole drop = a.RadiusM <= b.RadiusM ? a : b;
                    warnings.Add($"Holes {a.HoleId} and {b.HoleId} overlap or leave no ligament; {drop.HoleId} was removed from the model.");
                    holes.Remove(drop);
                    i = -1;
                    break;
                }
            }
        }
        holes = holes.Select((h, k) => h with { Index = k }).ToList();

        if (holes.Count == 0)
            warnings.Add("The design has no holes; the model is a plain rock block.");
        if (!holes.Any(h => h.IsCharged))
            warnings.Add(settings.Scope == SimulationScope.WholeRound
                ? "No charged holes in the model; nothing will load the rock."
                : $"No charged holes in the model for the scope '{settings.Scope}'; nothing will load the rock.");

        return new SimulationGeometry(outer, profile, holes, warnings);
    }

    // ---- polygon helpers (pure, unit-tested) -------------------------------------------------

    /// <summary>Remove a repeated closing point and consecutive duplicates; return CCW orientation.</summary>
    public static List<SimPoint> Normalize(List<SimPoint> pts)
    {
        List<SimPoint> r = [];
        foreach (SimPoint p in pts)
            if (r.Count == 0 || Dist(r[^1], p) > 1e-6) r.Add(p);
        while (r.Count > 1 && Dist(r[0], r[^1]) <= 1e-6) r.RemoveAt(r.Count - 1);
        if (r.Count >= 3 && PolygonArea(r) < 0) r.Reverse();
        return r;
    }

    public static double PolygonArea(IReadOnlyList<SimPoint> p)
    {
        double a = 0;
        for (int i = 0; i < p.Count; i++)
        {
            SimPoint c = p[i], n = p[(i + 1) % p.Count];
            a += c.X * n.Y - n.X * c.Y;
        }
        return a / 2.0;
    }

    public static List<SimPoint> Resample(IReadOnlyList<SimPoint> poly, double spacing)
    {
        List<SimPoint> r = [];
        for (int i = 0; i < poly.Count; i++)
        {
            SimPoint a = poly[i], b = poly[(i + 1) % poly.Count];
            double len = Dist(a, b);
            int n = Math.Max(1, (int)Math.Ceiling(len / spacing));
            for (int k = 0; k < n; k++)
                r.Add(new SimPoint(a.X + (b.X - a.X) * k / n, a.Y + (b.Y - a.Y) * k / n));
        }
        return r;
    }

    /// <summary>Miter offset of a CCW polygon outward by <paramref name="d"/>. Empty when the result self-intersects.</summary>
    public static List<SimPoint> OffsetOutward(IReadOnlyList<SimPoint> ccw, double d)
    {
        int n = ccw.Count;
        List<SimPoint> r = new(n);
        for (int i = 0; i < n; i++)
        {
            SimPoint p0 = ccw[(i + n - 1) % n], p1 = ccw[i], p2 = ccw[(i + 1) % n];
            (double nx1, double ny1) = OutNormal(p0, p1);
            (double nx2, double ny2) = OutNormal(p1, p2);
            double bx = nx1 + nx2, by = ny1 + ny2;
            double bl = Math.Sqrt(bx * bx + by * by);
            if (bl < 1e-9) { bx = nx1; by = ny1; bl = 1; }
            bx /= bl; by /= bl;
            double cos = Math.Max(0.35, bx * nx1 + by * ny1);   // miter limit
            r.Add(new SimPoint(p1.X + bx * d / cos, p1.Y + by * d / cos));
        }
        return SelfIntersects(r) ? [] : r;
    }

    private static (double, double) OutNormal(SimPoint a, SimPoint b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, l = Math.Sqrt(dx * dx + dy * dy);
        return l < 1e-12 ? (0, 0) : (dy / l, -dx / l);
    }

    public static bool SelfIntersects(IReadOnlyList<SimPoint> p)
    {
        int n = p.Count;
        for (int i = 0; i < n; i++)
            for (int j = i + 2; j < n; j++)
            {
                if (i == 0 && j == n - 1) continue;
                if (SegmentsCross(p[i], p[(i + 1) % n], p[j], p[(j + 1) % n])) return true;
            }
        return false;
    }

    private static bool SegmentsCross(SimPoint a, SimPoint b, SimPoint c, SimPoint d)
    {
        static double Cross(SimPoint o, SimPoint p, SimPoint q) => (p.X - o.X) * (q.Y - o.Y) - (p.Y - o.Y) * (q.X - o.X);
        double d1 = Cross(a, b, c), d2 = Cross(a, b, d), d3 = Cross(c, d, a), d4 = Cross(c, d, b);
        return d1 * d2 < 0 && d3 * d4 < 0;
    }

    public static bool PointInsidePolygon(SimPoint pt, IReadOnlyList<SimPoint> poly)
    {
        bool inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            if ((poly[i].Y > pt.Y) != (poly[j].Y > pt.Y) &&
                pt.X < (poly[j].X - poly[i].X) * (pt.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X)
                inside = !inside;
        }
        return inside;
    }

    public static double MinDistanceToPolygon(SimPoint pt, IReadOnlyList<SimPoint> poly)
    {
        double best = double.MaxValue;
        for (int i = 0; i < poly.Count; i++)
        {
            SimPoint a = poly[i], b = poly[(i + 1) % poly.Count];
            double dx = b.X - a.X, dy = b.Y - a.Y, l2 = dx * dx + dy * dy;
            double t = l2 < 1e-18 ? 0 : Math.Clamp(((pt.X - a.X) * dx + (pt.Y - a.Y) * dy) / l2, 0, 1);
            double px = a.X + t * dx - pt.X, py = a.Y + t * dy - pt.Y;
            best = Math.Min(best, Math.Sqrt(px * px + py * py));
        }
        return best;
    }

    private static (double, double, double, double) BoundsOf(IReadOnlyList<SimPoint> p) =>
        (p.Min(q => q.X), p.Min(q => q.Y), p.Max(q => q.X), p.Max(q => q.Y));

    private static double Dist(SimPoint a, SimPoint b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
