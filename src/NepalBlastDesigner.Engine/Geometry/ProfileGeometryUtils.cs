using NepalBlastDesigner.Core.Geometry;

namespace NepalBlastDesigner.Engine.Geometry;

public static class ProfileGeometryUtils
{
    public static List<ProfilePoint> SampleArc(double cx, double cy, double radius, double startDeg, double endDeg, int count)
    {
        count = Math.Max(2, count);
        double start = Math.PI / 180.0 * startDeg;
        double end = Math.PI / 180.0 * endDeg;
        List<ProfilePoint> points = [];
        for (int i = 0; i <= count; i++)
        {
            double t = i / (double)count;
            double angle = start + (end - start) * t;
            points.Add(new ProfilePoint(cx + radius * Math.Cos(angle), cy + radius * Math.Sin(angle)));
        }
        return points;
    }

    public static double PolygonArea(IReadOnlyList<ProfilePoint> points)
    {
        if (points.Count < 3) return 0;
        double sum = 0;
        for (int i = 0; i < points.Count; i++)
        {
            ProfilePoint a = points[i];
            ProfilePoint b = points[(i + 1) % points.Count];
            sum += a.X * b.Y - b.X * a.Y;
        }
        return Math.Abs(sum) / 2.0;
    }

    public static double PolylinePerimeter(IReadOnlyList<ProfilePoint> points)
    {
        if (points.Count < 2) return 0;
        double sum = 0;
        for (int i = 0; i < points.Count; i++)
        {
            ProfilePoint a = points[i];
            ProfilePoint b = points[(i + 1) % points.Count];
            sum += Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));
        }
        return sum;
    }

    public static bool Contains(IReadOnlyList<ProfilePoint> polygon, double x, double y)
    {
        if (polygon.Count < 3) return false;
        bool inside = false;
        int j = polygon.Count - 1;
        for (int i = 0; i < polygon.Count; i++)
        {
            ProfilePoint pi = polygon[i];
            ProfilePoint pj = polygon[j];
            if ((pi.Y > y) != (pj.Y > y))
            {
                double denominator = pj.Y - pi.Y;
                if (Math.Abs(denominator) > 1e-9)
                {
                    double intersectionX = (pj.X - pi.X) * (y - pi.Y) / denominator + pi.X;
                    if (x < intersectionX) inside = !inside;
                }
            }
            j = i;
        }
        return inside;
    }

    public static ProfilePoint NearestBoundaryPoint(IReadOnlyList<ProfilePoint> polygon, double x, double y)
    {
        if (polygon.Count == 0) return new ProfilePoint(0, 0);
        ProfilePoint best = polygon[0];
        double bestDistance = double.MaxValue;
        for (int i = 0; i < polygon.Count; i++)
        {
            ProfilePoint a = polygon[i];
            ProfilePoint b = polygon[(i + 1) % polygon.Count];
            ProfilePoint p = NearestPointOnSegment(a, b, x, y);
            double d = Math.Pow(p.X - x, 2) + Math.Pow(p.Y - y, 2);
            if (d < bestDistance)
            {
                best = p;
                bestDistance = d;
            }
        }
        return best;
    }

    public static double SignedDistanceToBoundary(IReadOnlyList<ProfilePoint> polygon, double x, double y)
    {
        ProfilePoint p = NearestBoundaryPoint(polygon, x, y);
        double distance = Math.Sqrt(Math.Pow(p.X - x, 2) + Math.Pow(p.Y - y, 2));
        return Contains(polygon, x, y) ? distance : -distance;
    }

    private static ProfilePoint NearestPointOnSegment(ProfilePoint a, ProfilePoint b, double x, double y)
    {
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        double lengthSq = dx * dx + dy * dy;
        if (lengthSq <= 1e-12) return a;
        double t = ((x - a.X) * dx + (y - a.Y) * dy) / lengthSq;
        t = Math.Clamp(t, 0, 1);
        return new ProfilePoint(a.X + t * dx, a.Y + t * dy);
    }
}
