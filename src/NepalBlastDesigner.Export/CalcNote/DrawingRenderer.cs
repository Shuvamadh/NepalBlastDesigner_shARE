using System.Globalization;
using System.Text;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Export.CalcNote;

/// <summary>CAD-style dimensioned drawing: equal scale fitted to the block, black on white, thin line weights,
/// closed filled arrowheads, extension lines, text kept readable. Everything is laid out in points relative to the model
/// origin for a trial scale, measured, and the scale is bisected until the drawing (text included) fills the box.</summary>
internal static class DrawingRenderer
{
    private const double Mm = 72.0 / 25.4;
    private const PdfFont Sans = PdfFont.Helvetica;
    private const double TextSize = 6.8, ArrowLen = 4.2, ArrowHalf = 1.15, ExtGap = 2.0, ExtOver = 1.5 * Mm;
    private const double Strip = 17, Inset = 7;
    private const string Ink = "#000000";
    private static readonly double[] Weights = [0.25, 0.5, 0.8];

    // ------------------------------------------------------------------ public API
    public static double Height(CalcDrawing d, double width, int fig, string? source = null)
        => d.HeightMm * Mm + ChartRenderer.CaptionBlock(d.Caption, source ?? d.Source, width, fig);

    public static void Draw(PdfContent pc, CalcDrawing d, double x, double y, double width, int fig, string? source = null)
    {
        source ??= d.Source;
        double H = d.HeightMm * Mm;
        try { DrawCore(pc, d, x, y, width, H); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IndexOutOfRangeException or FormatException or NullReferenceException)
        {
            pc.Rect(x, y, width, H, null, Ink, 0.25);
            pc.Text(x + 8, y + 16, Sans, 8, Ink, "Drawing could not be drawn.");
        }
        ChartRenderer.DrawCaption(pc, d.Caption, source, x, y + H, width, fig);
    }

    // ------------------------------------------------------------------ primitives
    private sealed class Prim
    {
        public int Layer;
        public double X0 = double.MaxValue, Y0 = double.MaxValue, X1 = double.MinValue, Y1 = double.MinValue;
        public Action<PdfContent, double, double> Draw = static (_, _, _) => { };
        public void Grow(double x, double y) { X0 = Math.Min(X0, x); Y0 = Math.Min(Y0, y); X1 = Math.Max(X1, x); Y1 = Math.Max(Y1, y); }
    }

    private readonly record struct V(double X, double Y)
    {
        public static V operator +(V a, V b) => new(a.X + b.X, a.Y + b.Y);
        public static V operator -(V a, V b) => new(a.X - b.X, a.Y - b.Y);
        public static V operator *(V a, double k) => new(a.X * k, a.Y * k);
        public double Len => Math.Sqrt(X * X + Y * Y);
        public V Unit() { double l = Len; return l < 1e-12 ? new V(1, 0) : new V(X / l, Y / l); }
        public double Dot(V o) => X * o.X + Y * o.Y;
    }

    private static string Fmt(double v) => PdfContent.N(v);
    private static string Yp(double y) => PdfContent.N(PdfContent.PageH - y);

    private static string? Hex(string? c) => c is { Length: 7 } && c[0] == '#' && c.Skip(1).All(Uri.IsHexDigit) ? c : null;

    private static string? DashOf(LineStyle st, double w) => st switch
    {
        LineStyle.Dashed => $"[{Fmt(5)} {Fmt(2.6)}] 0 d",
        LineStyle.Center => $"[{Fmt(11)} {Fmt(2)} {Fmt(2.4)} {Fmt(2)}] 0 d",
        LineStyle.Dotted => $"[{Fmt(0.9)} {Fmt(2.1)}] 0 d",
        _ => null
    };

    /// <summary>Raw path painter (colour, width, dash, fill) at an origin offset.</summary>
    private static void Path(PdfContent pc, IReadOnlyList<V> pts, double ox, double oy, bool close, string? fill, string? stroke, double w, string? dash = null)
    {
        if (pts.Count < 2) return;
        StringBuilder sb = new("q ");
        if (fill is not null) sb.Append(PdfContent.Rgb(fill)).Append(" rg ");
        if (stroke is not null) sb.Append(PdfContent.Rgb(stroke)).Append(" RG ").Append(Fmt(w)).Append(" w 0 J 0 j ");
        if (dash is not null) sb.Append(dash).Append(' ');
        for (int i = 0; i < pts.Count; i++)
            sb.Append(Fmt(ox + pts[i].X)).Append(' ').Append(Yp(oy + pts[i].Y)).Append(i == 0 ? " m " : " l ");
        if (close) sb.Append("h ");
        sb.Append(fill is not null && stroke is not null ? "B" : fill is not null ? "f" : "S").Append(" Q");
        pc.Raw(sb.ToString());
    }

    private readonly record struct Box(double X0, double Y0, double X1, double Y1)
    {
        public bool Overlaps(Box o, double m = 0.4) => X0 < o.X1 + m && X1 > o.X0 - m && Y0 < o.Y1 + m && Y1 > o.Y0 - m;
    }

    /// <summary>Everything a free label must keep clear of: text boxes already placed, hole discs, and line segments.</summary>
    private sealed class Obstacles
    {
        public readonly List<Box> Boxes = [];
        public readonly List<(double X, double Y, double R)> Discs = [];
        public readonly List<(V A, V B)> Segs = [];

        public void AddBox(IEnumerable<V> corners)
        {
            double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
            foreach (V c in corners) { x0 = Math.Min(x0, c.X); y0 = Math.Min(y0, c.Y); x1 = Math.Max(x1, c.X); y1 = Math.Max(y1, c.Y); }
            Boxes.Add(new Box(x0, y0, x1, y1));
        }

        private static bool SegHitsBox(V a, V b, Box r)
        {
            double t0 = 0, t1 = 1, dx = b.X - a.X, dy = b.Y - a.Y;
            double[] p = [-dx, dx, -dy, dy], q = [a.X - r.X0, r.X1 - a.X, a.Y - r.Y0, r.Y1 - a.Y];
            for (int i = 0; i < 4; i++)
            {
                if (Math.Abs(p[i]) < 1e-12) { if (q[i] < 0) return false; continue; }
                double t = q[i] / p[i];
                if (p[i] < 0) { if (t > t1) return false; if (t > t0) t0 = t; }
                else { if (t < t0) return false; if (t < t1) t1 = t; }
            }
            return true;
        }

        public bool Hits(Box r)
        {
            foreach (Box b in Boxes) if (r.Overlaps(b)) return true;
            foreach (var (x, y, rad) in Discs)
            {
                double nx = Math.Clamp(x, r.X0, r.X1), ny = Math.Clamp(y, r.Y0, r.Y1);
                if ((nx - x) * (nx - x) + (ny - y) * (ny - y) < (rad + 0.4) * (rad + 0.4)) return true;
            }
            Box e = new(r.X0 - 0.3, r.Y0 - 0.3, r.X1 + 0.3, r.Y1 + 0.3);
            foreach (var (a, b) in Segs) if (SegHitsBox(a, b, e)) return true;
            return false;
        }
    }

    // page-space directions (y down), in the preference order NE, E, SE, S, SW, W, NW, N
    private static readonly (double X, double Y)[] Dirs8 =
        [(0.7071, -0.7071), (1, 0), (0.7071, 0.7071), (0, 1), (-0.7071, 0.7071), (-1, 0), (-0.7071, -0.7071), (0, -1)];
    private static readonly (double X, double Y)[] DirsAbove =
        [(0, -1), (0.7071, -0.7071), (-0.7071, -0.7071), (1, 0), (-1, 0), (0.7071, 0.7071), (-0.7071, 0.7071), (0, 1)];

    /// <summary>Finds a box of the given size next to a disc (centre c, radius r): 8 positions at growing distance, first free wins;
    /// otherwise a free spot farther out joined by a leader. Returns the box centre and whether a leader is needed.</summary>
    private static (V Centre, bool Leader) PlaceLabel(Obstacles ob, V c, double r, double w, double h, (double X, double Y)[] dirs)
    {
        double[] gaps = [1.4, 3.6, 6.4, 9.6];
        foreach (double g in gaps)
            foreach (var (dx, dy) in dirs)
            {
                V ctr = new(c.X + dx * (r + g) + dx * w / 2, c.Y + dy * (r + g) + dy * h / 2);
                if (!ob.Hits(new Box(ctr.X - w / 2, ctr.Y - h / 2, ctr.X + w / 2, ctr.Y + h / 2))) return (ctr, false);
            }
        for (double dist = r + 14; dist <= r + 60; dist += 8)
            for (int k = 0; k < 16; k++)
            {
                double a = (k * 22.5 - 45) * Math.PI / 180;
                V ctr = new(c.X + Math.Cos(a) * (dist + w / 2), c.Y - Math.Sin(a) * (dist + h / 2));
                if (!ob.Hits(new Box(ctr.X - w / 2, ctr.Y - h / 2, ctr.X + w / 2, ctr.Y + h / 2))) return (ctr, true);
            }
        var (fx, fy) = dirs[0];
        return (new V(c.X + fx * (r + gaps[0]) + fx * w / 2, c.Y + fy * (r + gaps[0]) + fy * h / 2), false);
    }

    private sealed record Pending(V C, double R, string Text, double Size, string Color, bool Above, bool Knock);

    private static void Arrow(Prim p, V tip, V dir, List<Action<PdfContent, double, double>> sink)
    {
        V d = dir.Unit(), n = new(-d.Y, d.X), b = tip - d * ArrowLen;
        V[] tri = [tip, b + n * ArrowHalf, b - n * ArrowHalf];
        foreach (V t in tri) p.Grow(t.X, t.Y);
        sink.Add((pc, ox, oy) => Path(pc, tri, ox, oy, true, Ink, Ink, 0.2));
    }

    // ------------------------------------------------------------------ build
    private static List<Prim> Build(CalcDrawing d, double s)
    {
        List<Prim> list = [];
        Obstacles ob = new();
        List<Pending> pending = [];
        V P(ChartPoint c) => new(c.X * s, -c.Y * s);

        Prim New(int layer) { Prim p = new() { Layer = layer }; list.Add(p); return p; }

        // text box: baseline start b, reading direction u (unit, page coords), size; returns the box polygon (for knock-out + bounds)
        void AddText(Prim p, List<Action<PdfContent, double, double>> sink, V b, V u, string text, double size, bool knock, string color = Ink)
        {
            double tw = PdfFontMetrics.Width(Sans, text, size), asc = size * 0.74, dsc = size * 0.22;
            V up = new(u.Y, -u.X);  // visual 90 deg CCW of u in page coords
            double theta = Math.Atan2(-u.Y, u.X) * 180 / Math.PI;
            V[] box = [b - up * dsc + u * -1, b - up * dsc + u * (tw + 1), b + up * asc + u * (tw + 1), b + up * asc + u * -1];
            foreach (V c in box) p.Grow(c.X, c.Y);
            ob.AddBox(box);
            sink.Add((pc, ox, oy) =>
            {
                if (knock) Path(pc, box, ox, oy, true, "#FFFFFF", null, 0);
                pc.Text(ox + b.X, oy + b.Y, Sans, size, color, text, 0, Math.Abs(theta) < 0.01 ? 0 : theta);
            });
        }

        foreach (DrawItem item in d.Items)
        {
            switch (item)
            {
                case DrawPolyline pl when pl.Points.Count >= 2:
                {
                    Prim p = New(0);
                    List<V> pts = pl.Points.Where(c => double.IsFinite(c.X) && double.IsFinite(c.Y)).Select(P).ToList();
                    foreach (V v in pts) p.Grow(v.X, v.Y);
                    for (int k = 1; k < pts.Count; k++) ob.Segs.Add((pts[k - 1], pts[k]));
                    if (pl.Closed && pts.Count > 2) ob.Segs.Add((pts[^1], pts[0]));
                    double w = Weights[Math.Clamp(pl.Weight, 0, 2)];
                    string col = Hex(pl.ColorHex) ?? Ink;
                    string? dash = DashOf(pl.Style, w);
                    bool close = pl.Closed;
                    p.Draw = (pc, ox, oy) => Path(pc, pts, ox, oy, close, null, col, w, dash);
                    break;
                }
                case DrawCircle ci when double.IsFinite(ci.X) && double.IsFinite(ci.Y):
                {
                    Prim p = New(1);
                    V c = P(new ChartPoint(ci.X, ci.Y));
                    double r = Math.Max(ci.DiameterM * s / 2, ci.MinDisplayMm * Mm / 2);
                    p.Grow(c.X - r, c.Y - r); p.Grow(c.X + r, c.Y + r);
                    string col = Hex(ci.ColorHex) ?? Ink;
                    bool filled = ci.Filled;
                    p.Draw = (pc, ox, oy) => pc.Circle(ox + c.X, oy + c.Y, r, filled ? col : "#FFFFFF", col, filled ? 0.3 : 0.5);
                    ob.Discs.Add((c.X, c.Y, r));
                    if (!string.IsNullOrWhiteSpace(ci.Label)) pending.Add(new Pending(c, r, ci.Label, 5.6, col, false, false));
                    break;
                }
                case DrawDimension dm:
                    BuildDimension(dm, s, New(2), P, ob);
                    break;
                case DrawAngle an:
                    BuildAngle(an, s, New(2), P, ob);
                    break;
                case DrawRadius rd:
                    BuildRadius(rd, s, New(2), P, ob);
                    break;
                case DrawText tx when !string.IsNullOrEmpty(tx.Text) && tx.Avoid:
                    pending.Add(new Pending(P(new ChartPoint(tx.X, tx.Y)), 1.2, tx.Text, tx.SizePt > 0 ? tx.SizePt : TextSize, Ink, true, true));
                    break;
                case DrawText tx when !string.IsNullOrEmpty(tx.Text):
                {
                    Prim p = New(3);
                    List<Action<PdfContent, double, double>> sink = [];
                    V at = P(new ChartPoint(tx.X, tx.Y));
                    string[] lines = tx.Text.Replace("\r", "").Split('\n');
                    double size = tx.SizePt > 0 ? tx.SizePt : TextSize, lead = size * 1.25;
                    double maxW = lines.Max(l => PdfFontMetrics.Width(Sans, l, size));
                    double left = tx.Anchor == 1 ? at.X - maxW / 2 : tx.Anchor == 2 ? at.X - maxW : at.X;
                    for (int i = 0; i < lines.Length; i++)
                    {
                        double lw = PdfFontMetrics.Width(Sans, lines[i], size);
                        double lx = tx.Anchor == 1 ? at.X - lw / 2 : tx.Anchor == 2 ? at.X - lw : at.X;
                        AddText(p, sink, new V(lx, at.Y + i * lead), new V(1, 0), lines[i], size, true);
                    }
                    if (tx.Leader is { } ld && double.IsFinite(ld.X) && double.IsFinite(ld.Y))
                    {
                        V target = P(ld);
                        double top = at.Y - size * 0.74 - 1, bot = at.Y + (lines.Length - 1) * lead + size * 0.22 + 1, right = left + maxW + 1;
                        V from = new(Math.Clamp(target.X, left - 1, right), Math.Clamp(target.Y, top, bot));
                        // leave from the box edge nearest the target
                        if (target.X < left - 1) from = new V(left - 1, Math.Clamp(target.Y, top, bot));
                        else if (target.X > right) from = new V(right, Math.Clamp(target.Y, top, bot));
                        else from = new V(Math.Clamp(target.X, left, right), target.Y < top ? top : bot);
                        p.Grow(target.X, target.Y); p.Grow(from.X, from.Y);
                        sink.Insert(0, (pc, ox, oy) =>
                        {
                            Path(pc, [from, target], ox, oy, false, null, Ink, 0.25);
                            pc.Circle(ox + target.X, oy + target.Y, 0.9, Ink, null);
                        });
                    }
                    p.Draw = (pc, ox, oy) => { foreach (var a in sink) a(pc, ox, oy); };
                    break;
                }
            }
        }

        // free labels last, so they see every dimension text, hole disc and line already in place
        foreach (Pending pd in pending)
        {
            double tw = PdfFontMetrics.Width(Sans, pd.Text, pd.Size) + 1.2, th = pd.Size * 0.96 + 0.8;
            var (ctr, leader) = PlaceLabel(ob, pd.C, pd.R, tw, th, pd.Above ? DirsAbove : Dirs8);
            Prim tp = New(3);
            List<Action<PdfContent, double, double>> sink = [];
            V b = new(ctr.X - (tw - 1.2) / 2, ctr.Y + pd.Size * 0.26);
            AddText(tp, sink, b, new V(1, 0), pd.Text, pd.Size, pd.Knock, pd.Color);
            if (leader)
            {
                V from = pd.C + (ctr - pd.C).Unit() * pd.R, to;
                // end the leader on the box edge facing the hole
                if (Math.Abs(ctr.X - pd.C.X) / (tw / 2) > Math.Abs(ctr.Y - pd.C.Y) / (th / 2))
                    to = new V(ctr.X + (pd.C.X < ctr.X ? -tw / 2 : tw / 2), Math.Clamp(pd.C.Y, ctr.Y - th / 2, ctr.Y + th / 2));
                else
                    to = new V(Math.Clamp(pd.C.X, ctr.X - tw / 2, ctr.X + tw / 2), ctr.Y + (pd.C.Y < ctr.Y ? -th / 2 : th / 2));
                tp.Grow(from.X, from.Y); tp.Grow(to.X, to.Y);
                ob.Segs.Add((from, to));
                string lc = pd.Color;
                sink.Insert(0, (pc, ox, oy) => Path(pc, [from, to], ox, oy, false, null, lc, 0.25));
            }
            tp.Draw = (pc, ox, oy) => { foreach (var a in sink) a(pc, ox, oy); };
        }
        return list;
    }

    private static (double Theta, V U, V Up) ReadDir(V along)
    {
        V a = along.Unit();
        double th = Math.Atan2(-a.Y, a.X) * 180 / Math.PI;           // visual angle, CCW positive
        if (th > 90.0001) th -= 180; else if (th <= -89.9999) th += 180;
        double r = th * Math.PI / 180;
        V u = new(Math.Cos(r), -Math.Sin(r));
        return (th, u, new V(u.Y, -u.X));
    }

    private static void BuildDimension(DrawDimension dm, double s, Prim p, Func<ChartPoint, V> P, Obstacles ob)
    {
        double L = Math.Sqrt(Math.Pow(dm.To.X - dm.From.X, 2) + Math.Pow(dm.To.Y - dm.From.Y, 2));
        if (L < 1e-9) return;
        double nx = -(dm.To.Y - dm.From.Y) / L, ny = (dm.To.X - dm.From.X) / L;
        ChartPoint f2 = new(dm.From.X + nx * dm.OffsetM, dm.From.Y + ny * dm.OffsetM), t2 = new(dm.To.X + nx * dm.OffsetM, dm.To.Y + ny * dm.OffsetM);
        V F = P(dm.From), T = P(dm.To), F2 = P(f2), T2 = P(t2);
        List<Action<PdfContent, double, double>> sink = [];

        void Ext(V obj, V dimPt)
        {
            V v = dimPt - obj; double lv = v.Len;
            if (lv <= ExtGap + 1) return;
            V u = v * (1 / lv), a = obj + u * ExtGap, b = dimPt + u * ExtOver;
            p.Grow(a.X, a.Y); p.Grow(b.X, b.Y); ob.Segs.Add((a, b));
            sink.Add((pc, ox, oy) => Path(pc, [a, b], ox, oy, false, null, Ink, 0.25));
        }
        Ext(F, F2); Ext(T, T2);

        double len = (T2 - F2).Len;
        V u0 = (T2 - F2).Unit();
        var (_, u, up) = ReadDir(u0);
        string text = RichText.Normalize(dm.Text ?? "");
        double tw = PdfFontMetrics.Width(Sans, text, TextSize);
        bool arrowsInside = len >= 2 * ArrowLen + 2;
        bool textInside = len >= tw + 2 * ArrowLen + 4;
        V mid = (F2 + T2) * 0.5;

        V lineA = F2, lineB = T2;
        if (textInside)
        {
            Arrow(p, F2, u0 * -1, sink); Arrow(p, T2, u0, sink);
        }
        else
        {
            const double tail = ArrowLen + 3;
            Arrow(p, F2, u0, sink); Arrow(p, T2, u0 * -1, sink);
            lineA = F2 - u0 * tail; lineB = T2 + u0 * tail;
        }
        _ = arrowsInside;
        V la = lineA, lb = lineB;
        p.Grow(la.X, la.Y); p.Grow(lb.X, lb.Y); ob.Segs.Add((la, lb));
        sink.Insert(0, (pc, ox, oy) => Path(pc, [la, lb], ox, oy, false, null, Ink, 0.25));

        if (text.Length > 0)
        {
            double asc = TextSize * 0.74, dsc = TextSize * 0.22;
            if (len >= tw + 4)   // text above the dimension line, centred
            {
                V b = mid - u * (tw / 2) + up * 1.5;
                AddTextBox(p, sink, b, u, text, ob);
            }
            else                  // beside the dimension: past the end that lies further along the reading direction
            {
                V end = (T2 - F2).Dot(u) >= 0 ? T2 : F2;
                V away = (T2 - F2).Dot(u) >= 0 ? u0 : u0 * -1;
                V b = end + away * (ArrowLen + 3 + 2.5) - up * ((asc - dsc) / 2);
                AddTextBox(p, sink, b, u, text, ob);
            }
        }
        p.Draw = (pc, ox, oy) => { foreach (var a in sink) a(pc, ox, oy); };
    }

    private static void AddTextBox(Prim p, List<Action<PdfContent, double, double>> sink, V b, V u, string text, Obstacles ob)
    {
        double tw = PdfFontMetrics.Width(Sans, text, TextSize), asc = TextSize * 0.74, dsc = TextSize * 0.22;
        V up = new(u.Y, -u.X);
        double theta = Math.Atan2(-u.Y, u.X) * 180 / Math.PI;
        V[] box = [b - up * (dsc + 0.4) - u, b - up * (dsc + 0.4) + u * (tw + 1), b + up * (asc + 0.4) + u * (tw + 1), b + up * (asc + 0.4) - u];
        foreach (V c in box) p.Grow(c.X, c.Y);
        ob.AddBox(box);
        sink.Add((pc, ox, oy) =>
        {
            Path(pc, box, ox, oy, true, "#FFFFFF", null, 0);
            pc.Text(ox + b.X, oy + b.Y, Sans, TextSize, Ink, text, 0, Math.Abs(theta) < 0.01 ? 0 : theta);
        });
    }

    private static void BuildAngle(DrawAngle an, double s, Prim p, Func<ChartPoint, V> P, Obstacles ob)
    {
        V C = P(an.Vertex), A = P(an.P1), B = P(an.P2);
        double r = Math.Max(an.RadiusM * s, 8);
        double a1 = Math.Atan2(-(A.Y - C.Y), A.X - C.X), a2 = Math.Atan2(-(B.Y - C.Y), B.X - C.X);
        double diff = a2 - a1;
        while (diff > Math.PI) diff -= 2 * Math.PI;
        while (diff <= -Math.PI) diff += 2 * Math.PI;
        double sign = diff >= 0 ? 1 : -1;
        List<Action<PdfContent, double, double>> sink = [];
        V At(double a, double rad) => new(C.X + rad * Math.Cos(a), C.Y - rad * Math.Sin(a));

        // extension of the rays out to the arc where the ray ends before it
        foreach ((V end, double a) in new[] { (A, a1), (B, a2) })
        {
            double rl = (end - C).Len;
            if (rl < r + 2.5)
            {
                V from = At(a, Math.Max(rl, 0) + ExtGap), to = At(a, r + 3);
                if ((to - from).Len > 0.5) { p.Grow(from.X, from.Y); p.Grow(to.X, to.Y); sink.Add((pc, ox, oy) => Path(pc, [from, to], ox, oy, false, null, Ink, 0.25)); }
            }
        }
        // arc
        int n = Math.Max(4, (int)Math.Ceiling(Math.Abs(diff) * 180 / Math.PI / 3));
        // shorten the arc by the arrow length so the arrow tips land exactly on the rays
        List<V> arc = [];
        for (int i = 0; i <= n; i++) arc.Add(At(a1 + diff * i / n, r));
        foreach (V q in arc) p.Grow(q.X, q.Y);
        for (int i = 1; i < arc.Count; i++) ob.Segs.Add((arc[i - 1], arc[i]));
        sink.Add((pc, ox, oy) => Path(pc, arc, ox, oy, false, null, Ink, 0.25));
        V t1 = new V(Math.Sin(a1), Math.Cos(a1)) * sign;      // tangent (page) in the sweep direction at a1: model (-sin, cos) -> page (-sin, -cos)
        t1 = new V(-Math.Sin(a1) * sign, -Math.Cos(a1) * sign);
        V t2 = new(-Math.Sin(a2) * sign, -Math.Cos(a2) * sign);
        Arrow(p, arc[0], t1 * -1, sink);
        Arrow(p, arc[^1], t2, sink);

        string text = RichText.Normalize(an.Text ?? "");
        if (text.Length > 0)
        {
            double am = a1 + diff / 2, tw = PdfFontMetrics.Width(Sans, text, TextSize), th = TextSize;
            V dir = new(Math.Cos(am), -Math.Sin(am));
            double reach = Math.Abs(dir.X) * tw / 2 + Math.Abs(dir.Y) * th / 2;
            V ctr = C + dir * (r + 3.5 + reach);
            AddTextBox(p, sink, new V(ctr.X - tw / 2, ctr.Y + th * 0.26), new V(1, 0), text, ob);
        }
        p.Draw = (pc, ox, oy) => { foreach (var a in sink) a(pc, ox, oy); };
    }

    private static void BuildRadius(DrawRadius rd, double s, Prim p, Func<ChartPoint, V> P, Obstacles ob)
    {
        V C = P(rd.Centre);
        double a = rd.AngleDeg * Math.PI / 180, r = rd.RadiusM * s;
        if (r < 3) return;
        V end = new(C.X + r * Math.Cos(a), C.Y - r * Math.Sin(a));
        List<Action<PdfContent, double, double>> sink = [];
        p.Grow(C.X, C.Y); p.Grow(end.X, end.Y); ob.Segs.Add((C, end));
        V dir = (end - C).Unit();
        sink.Add((pc, ox, oy) =>
        {
            Path(pc, [C - dir * 0, end - dir * (ArrowLen * 0.6)], ox, oy, false, null, Ink, 0.25);
            Path(pc, [new V(C.X - 2, C.Y), new V(C.X + 2, C.Y)], ox, oy, false, null, Ink, 0.25);
            Path(pc, [new V(C.X, C.Y - 2), new V(C.X, C.Y + 2)], ox, oy, false, null, Ink, 0.25);
        });
        Arrow(p, end, dir, sink);
        string text = RichText.Normalize(rd.Text ?? "");
        if (text.Length > 0)
        {
            var (_, u, up) = ReadDir(end - C);
            double tw = PdfFontMetrics.Width(Sans, text, TextSize);
            double frac = Math.Min(0.62, Math.Max(0.38, 1 - (tw / 2 + ArrowLen + 6) / r));
            V m = C + (end - C) * frac;
            AddTextBox(p, sink, m - u * (tw / 2) + up * 1.5, u, text, ob);
        }
        p.Draw = (pc, ox, oy) => { foreach (var a2 in sink) a2(pc, ox, oy); };
    }

    // ------------------------------------------------------------------ draw
    private static void DrawCore(PdfContent pc, CalcDrawing d, double x, double y, double W, double H)
    {
        double availW = W - 2 * Inset, availH = H - Strip - Inset - 3;

        (double w, double h) Extent(double s)
        {
            List<Prim> ps = Build(d, s);
            double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
            foreach (Prim p in ps) { if (p.X0 > p.X1) continue; x0 = Math.Min(x0, p.X0); y0 = Math.Min(y0, p.Y0); x1 = Math.Max(x1, p.X1); y1 = Math.Max(y1, p.Y1); }
            return x0 > x1 ? (0, 0) : (x1 - x0, y1 - y0);
        }
        double lo = 0.01, hi = 20000;
        for (int i = 0; i < 44; i++)
        {
            double mid = Math.Sqrt(lo * hi);
            var (w, h) = Extent(mid);
            if (w <= availW && h <= availH) lo = mid; else hi = mid;
        }
        double sc = lo;
        List<Prim> prims = Build(d, sc);
        double bx0 = double.MaxValue, by0 = double.MaxValue, bx1 = double.MinValue, by1 = double.MinValue;
        foreach (Prim p in prims) { if (p.X0 > p.X1) continue; bx0 = Math.Min(bx0, p.X0); by0 = Math.Min(by0, p.Y0); bx1 = Math.Max(bx1, p.X1); by1 = Math.Max(by1, p.Y1); }
        if (bx0 > bx1) { bx0 = by0 = 0; bx1 = by1 = 1; }
        double ox = x + Inset + (availW - (bx1 - bx0)) / 2 - bx0;
        double oy = y + 3 + (availH - (by1 - by0)) / 2 - by0;

        pc.Rect(x, y, W, H, null, "#7F7F7F", 0.25);   // hairline frame
        foreach (int layer in prims.Select(p => p.Layer).Distinct().Order())
            foreach (Prim p in prims.Where(q => q.Layer == layer)) p.Draw(pc, ox, oy);

        // scale bar, bottom-left
        double[] nice = [0.05, 0.1, 0.2, 0.5, 1, 2, 5, 10, 20, 50, 100];
        double target = Math.Min(70, W * 0.18);
        double bar = nice.OrderBy(n => Math.Abs(n * sc - target)).First();
        double bw = bar * sc, sx = x + 8, sy = y + H - 12.5;
        pc.Rect(sx, sy, bw / 2, 2.4, Ink, Ink, 0.35);
        pc.Rect(sx + bw / 2, sy, bw / 2, 2.4, "#FFFFFF", Ink, 0.35);
        string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        pc.Text(sx - 1.5, sy + 9.6, Sans, 6.2, Ink, "0");
        string midL = F(bar / 2), endL = F(bar) + " m";
        pc.Text(sx + bw / 2 - PdfFontMetrics.Width(Sans, midL, 6.2) / 2, sy + 9.6, Sans, 6.2, Ink, midL);
        pc.Text(sx + bw - PdfFontMetrics.Width(Sans, endL, 6.2) / 2, sy + 9.6, Sans, 6.2, Ink, endL);

        if (!string.IsNullOrWhiteSpace(d.ScaleNote))
        {
            string sn = RichText.Normalize(d.ScaleNote);
            pc.TextRich(x + W - 8 - PdfFontMetrics.Width(PdfFont.TimesItalic, sn, 7.5), y + H - 4, PdfFont.TimesItalic, 7.5, "#4D4D4D", sn);
        }
    }
}
