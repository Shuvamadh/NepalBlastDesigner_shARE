using NepalBlastDesigner.Core.Geometry;

namespace NepalBlastDesigner.Engine.Geometry;

/// <summary>
/// ENG-36: true arc-length sampling of a closed section outline. <see cref="TunnelSectionCatalog.SampleBoundary"/>
/// keeps every vertex of the (fine) outline as a candidate, so downstream proximity filters leave
/// holes at 0.6S-0.85S. This sampler places points at equal arc steps instead:
/// step = length / ceil(length / S), so the actual spacing is never more than S and as close to S as possible.
/// An optional factor f(x, y, tangentAngle) scales the local target spacing (S*f); the same
/// construction is used on the integral of 1/(S*f), so the local step is never more than S*f.
/// </summary>
public static class BoundaryArcSampler
{
    public sealed record Result(List<ProfilePoint> Points, double MinFactor, double MaxFactor, bool Mirrored);

    /// <summary>Local spacing factor from (x, y, tangent angle in radians, direction-agnostic).</summary>
    public delegate double SpacingFactor(double x, double y, double tangentAngleRad);

    /// <summary>Whole outline (no mirroring), starting at the crown centreline when one exists.</summary>
    public static Result SampleClosed(TunnelSectionProfile profile, double spacing, SpacingFactor? factor = null)
    {
        Outline o = Outline.From(profile);
        if (o.N < 3 || spacing <= 0) return new(profile.SampledBoundary.ToList(), 1, 1, false);
        double start = o.TryCrossings(out double sTop, out _) ? sTop : 0;
        return Place(o.Extract(start, o.Perimeter), spacing, factor, closed: true, mirrored: false);
    }

    /// <summary>
    /// Left half of the outline from the crown centreline to the invert centreline, sampled with equal
    /// arc steps (both end points included). The caller mirrors it. Falls back to <see cref="SampleClosed"/>
    /// (Mirrored = false) when the outline has no crown/invert crossing of x = 0.
    /// </summary>
    public static Result SampleLeftHalf(TunnelSectionProfile profile, double spacing, SpacingFactor? factor = null)
    {
        Outline o = Outline.From(profile);
        if (o.N < 3 || spacing <= 0 || !o.TryCrossings(out double sTop, out double sBot)) return SampleClosed(profile, spacing, factor);
        List<ProfilePoint> forward = o.Extract(sTop, ((sBot - sTop) % o.Perimeter + o.Perimeter) % o.Perimeter);
        List<ProfilePoint> backward = o.Extract(sBot, ((sTop - sBot) % o.Perimeter + o.Perimeter) % o.Perimeter);
        backward.Reverse();
        List<ProfilePoint> left = MeanX(forward) <= MeanX(backward) ? forward : backward;
        return Place(left, spacing, factor, closed: false, mirrored: true);
    }

    /// <summary>
    /// ENG-36 slide-along-arc fallback: the point on the outline at signed arc distance <paramref name="arc"/> from the
    /// outline point nearest to <paramref name="from"/>. A positive arc moves toward the invert (lower Y; on a flat or
    /// level stretch, away from the crown centreline), so a mirrored pair slid by the same arc stays mirror-symmetric.
    /// </summary>
    public static ProfilePoint SlideAlong(TunnelSectionProfile profile, ProfilePoint from, double arc)
    {
        Outline o = Outline.From(profile);
        if (o.N < 3) return from;
        double best = double.MaxValue, bestS = 0;
        for (int i = 0; i < o.N; i++)
        {
            ProfilePoint a = o.V[i], b = o.V[(i + 1) % o.N];
            double dx = b.X - a.X, dy = b.Y - a.Y, l2 = dx * dx + dy * dy;
            double t = l2 > 1e-18 ? Math.Clamp(((from.X - a.X) * dx + (from.Y - a.Y) * dy) / l2, 0, 1) : 0;
            double px = a.X + dx * t, py = a.Y + dy * t;
            double d = (px - from.X) * (px - from.X) + (py - from.Y) * (py - from.Y);
            if (d < best) { best = d; bestS = o.Cum[i] + t * Math.Sqrt(l2); }
        }
        double step = Math.Abs(arc);
        ProfilePoint p1 = o.PointAt(bestS + step), p2 = o.PointAt(bestS - step);
        bool firstIsDown = Math.Abs(p1.Y - p2.Y) > 1e-6 ? p1.Y < p2.Y : Math.Abs(p1.X) > Math.Abs(p2.X);
        ProfilePoint down = firstIsDown ? p1 : p2, up = firstIsDown ? p2 : p1;
        return arc >= 0 ? down : up;
    }

    private static double MeanX(List<ProfilePoint> pts) => pts.Count == 0 ? 0 : pts.Average(p => p.X);

    private static Result Place(List<ProfilePoint> pts, double spacing, SpacingFactor? factor, bool closed, bool mirrored)
    {
        int m = pts.Count - 1;
        if (m < 1) return new(pts, 1, 1, mirrored);
        double[] len = new double[m];
        double[] rho = new double[m];
        double[] cum = new double[m + 1];
        double minF = double.MaxValue, maxF = double.MinValue;
        for (int j = 0; j < m; j++)
        {
            ProfilePoint a = pts[j], b = pts[j + 1];
            len[j] = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
            double f = 1.0;
            if (factor is not null && len[j] > 1e-9)
            {
                f = factor((a.X + b.X) / 2, (a.Y + b.Y) / 2, Math.Atan2(b.Y - a.Y, b.X - a.X));
                if (!double.IsFinite(f) || f <= 0.2) f = 1.0;
            }
            if (len[j] > 1e-9) { minF = Math.Min(minF, f); maxF = Math.Max(maxF, f); }
            rho[j] = 1.0 / (spacing * f);
            cum[j + 1] = cum[j] + len[j] * rho[j];
        }
        if (minF > maxF) { minF = maxF = 1.0; }
        double total = cum[m];
        int n = Math.Max(1, (int)Math.Ceiling(total - 1e-9));
        int count = closed ? n : n + 1;
        List<ProfilePoint> result = new(count);
        int seg = 0;
        for (int k = 0; k < count; k++)
        {
            double c = k * total / n;
            while (seg < m - 1 && (cum[seg + 1] < c - 1e-12 || len[seg] <= 1e-9)) seg++;
            double t = len[seg] * rho[seg] > 1e-12 ? Math.Clamp((c - cum[seg]) / (len[seg] * rho[seg]), 0, 1) : 0;
            ProfilePoint a = pts[seg], b = pts[seg + 1];
            result.Add(new ProfilePoint(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Tag));
        }
        return new(result, minF, maxF, mirrored);
    }

    private sealed class Outline
    {
        public List<ProfilePoint> V = [];
        public double[] Cum = [];
        public double Perimeter;
        public int N => V.Count;

        public static Outline From(TunnelSectionProfile profile)
        {
            List<ProfilePoint> v = profile.SampledBoundary.ToList();
            if (v.Count > 1 && Math.Abs(v[0].X - v[^1].X) < 1e-9 && Math.Abs(v[0].Y - v[^1].Y) < 1e-9) v.RemoveAt(v.Count - 1);
            Outline o = new() { V = v, Cum = new double[v.Count] };
            double s = 0;
            for (int i = 0; i < v.Count; i++)
            {
                o.Cum[i] = s;
                ProfilePoint a = v[i], b = v[(i + 1) % v.Count];
                s += Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
            }
            o.Perimeter = s;
            return o;
        }

        public ProfilePoint PointAt(double s)
        {
            s = (s % Perimeter + Perimeter) % Perimeter;
            int i = 0;
            while (i < N - 1 && Cum[i + 1] <= s) i++;
            ProfilePoint a = V[i], b = V[(i + 1) % N];
            double l = (i + 1 < N ? Cum[i + 1] : Perimeter) - Cum[i];
            double t = l > 1e-12 ? (s - Cum[i]) / l : 0;
            return new ProfilePoint(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Tag);
        }

        public List<ProfilePoint> Extract(double from, double length)
        {
            from = (from % Perimeter + Perimeter) % Perimeter;
            List<ProfilePoint> r = [PointAt(from)];
            for (int k = 0; k < 2 * N; k++)
            {
                double s = Cum[k % N] + (k / N) * Perimeter;
                if (s > from + 1e-9 && s < from + length - 1e-9) r.Add(V[k % N]);
            }
            r.Add(PointAt(from + length));
            return r;
        }

        /// <summary>Arc positions where the outline crosses x = 0 at the crown (highest) and the invert (lowest).</summary>
        public bool TryCrossings(out double sTop, out double sBot)
        {
            sTop = sBot = 0;
            double yTop = double.MinValue, yBot = double.MaxValue;
            bool any = false;
            for (int i = 0; i < N; i++)
            {
                ProfilePoint a = V[i], b = V[(i + 1) % N];
                if (!((a.X < 0 && b.X >= 0) || (a.X > 0 && b.X <= 0))) continue;
                double t = (0 - a.X) / (b.X - a.X);
                double y = a.Y + (b.Y - a.Y) * t;
                double l = (i + 1 < N ? Cum[i + 1] : Perimeter) - Cum[i];
                double s = Cum[i] + t * l;
                any = true;
                if (y > yTop) { yTop = y; sTop = s; }
                if (y < yBot) { yBot = y; sBot = s; }
            }
            return any && yTop - yBot > 1e-6;
        }
    }
}
