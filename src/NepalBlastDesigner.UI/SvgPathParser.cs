using System.Globalization;

namespace NepalBlastDesigner.UI;

/// <summary>One segment of a parsed SVG path, in absolute coordinates. Arcs and quadratics are already converted to cubics.</summary>
internal readonly record struct SvgSegment(SvgSegmentKind Kind, double X1, double Y1, double X2, double Y2, double X3, double Y3)
{
    public static SvgSegment Move(double x, double y) => new(SvgSegmentKind.Move, x, y, 0, 0, 0, 0);
    public static SvgSegment Line(double x, double y) => new(SvgSegmentKind.Line, x, y, 0, 0, 0, 0);
    public static SvgSegment Cubic(double x1, double y1, double x2, double y2, double x3, double y3) => new(SvgSegmentKind.Cubic, x1, y1, x2, y2, x3, y3);
    public static SvgSegment Close() => new(SvgSegmentKind.Close, 0, 0, 0, 0, 0, 0);
}

internal enum SvgSegmentKind { Move, Line, Cubic, Close }

/// <summary>
/// Pure-geometry parser for the SVG path subset used by icons.json: M m L l H h V v C c S s Q q T t A a Z z (absolute and relative,
/// implicit repeated coordinates, numbers such as ".5", "-.9", "1e-3" and the compact "1.2.5"). Arcs are converted from
/// endpoint to centre form (SVG 1.1 appendix F.6.5) and approximated with cubic Beziers. No System.Drawing dependency.
/// </summary>
internal static class SvgPathParser
{
    public static IReadOnlyList<SvgSegment> Parse(string d)
    {
        ArgumentNullException.ThrowIfNull(d);
        Reader r = new(d);
        List<SvgSegment> output = [];
        double cx = 0, cy = 0, sx = 0, sy = 0;
        char cmd = '\0';
        bool first = true;
        // Previous segment's second control point (cubic) or control point (quadratic), for the smooth S and T commands.
        double lcx = 0, lcy = 0;
        char lastKind = '\0';

        while (true)
        {
            r.SkipSeparators();
            if (r.AtEnd) break;

            if (char.IsLetter(r.Peek()))
            {
                cmd = r.Next();
                if ("MmLlHhVvCcSsQqTtAaZz".IndexOf(cmd) < 0) throw new FormatException($"Unsupported SVG path command '{cmd}' in \"{d}\".");
                if (first && cmd is not ('M' or 'm')) throw new FormatException($"SVG path must start with a moveto: \"{d}\".");
                first = false;
                if (cmd is 'Z' or 'z')
                {
                    output.Add(SvgSegment.Close());
                    cx = sx; cy = sy;
                    lastKind = '\0';
                    cmd = '\0';
                    continue;
                }
            }
            else if (cmd == '\0')
            {
                throw new FormatException($"Unexpected number without a command in SVG path \"{d}\".");
            }

            bool rel = char.IsLower(cmd);
            char upper = char.ToUpperInvariant(cmd);
            switch (upper)
            {
                case 'M':
                {
                    double x = r.Number(), y = r.Number();
                    if (rel) { x += cx; y += cy; }
                    output.Add(SvgSegment.Move(x, y));
                    cx = sx = x; cy = sy = y;
                    cmd = rel ? 'l' : 'L'; // further pairs are implicit linetos
                    break;
                }
                case 'L':
                {
                    double x = r.Number(), y = r.Number();
                    if (rel) { x += cx; y += cy; }
                    output.Add(SvgSegment.Line(x, y));
                    cx = x; cy = y;
                    break;
                }
                case 'H':
                {
                    double x = r.Number();
                    if (rel) x += cx;
                    output.Add(SvgSegment.Line(x, cy));
                    cx = x;
                    break;
                }
                case 'V':
                {
                    double y = r.Number();
                    if (rel) y += cy;
                    output.Add(SvgSegment.Line(cx, y));
                    cy = y;
                    break;
                }
                case 'C':
                {
                    double x1 = r.Number(), y1 = r.Number(), x2 = r.Number(), y2 = r.Number(), x = r.Number(), y = r.Number();
                    if (rel) { x1 += cx; y1 += cy; x2 += cx; y2 += cy; x += cx; y += cy; }
                    output.Add(SvgSegment.Cubic(x1, y1, x2, y2, x, y));
                    lcx = x2; lcy = y2;
                    cx = x; cy = y;
                    break;
                }
                case 'S':
                {
                    double x2 = r.Number(), y2 = r.Number(), x = r.Number(), y = r.Number();
                    if (rel) { x2 += cx; y2 += cy; x += cx; y += cy; }
                    double x1 = lastKind == 'C' ? 2 * cx - lcx : cx, y1 = lastKind == 'C' ? 2 * cy - lcy : cy;
                    output.Add(SvgSegment.Cubic(x1, y1, x2, y2, x, y));
                    lcx = x2; lcy = y2;
                    cx = x; cy = y;
                    break;
                }
                case 'T':
                {
                    double x = r.Number(), y = r.Number();
                    if (rel) { x += cx; y += cy; }
                    double qx = lastKind == 'Q' ? 2 * cx - lcx : cx, qy = lastKind == 'Q' ? 2 * cy - lcy : cy;
                    output.Add(SvgSegment.Cubic(
                        cx + 2.0 / 3.0 * (qx - cx), cy + 2.0 / 3.0 * (qy - cy),
                        x + 2.0 / 3.0 * (qx - x), y + 2.0 / 3.0 * (qy - y),
                        x, y));
                    lcx = qx; lcy = qy;
                    cx = x; cy = y;
                    break;
                }
                case 'Q':
                {
                    double qx = r.Number(), qy = r.Number(), x = r.Number(), y = r.Number();
                    if (rel) { qx += cx; qy += cy; x += cx; y += cy; }
                    output.Add(SvgSegment.Cubic(
                        cx + 2.0 / 3.0 * (qx - cx), cy + 2.0 / 3.0 * (qy - cy),
                        x + 2.0 / 3.0 * (qx - x), y + 2.0 / 3.0 * (qy - y),
                        x, y));
                    lcx = qx; lcy = qy;
                    cx = x; cy = y;
                    break;
                }
                case 'A':
                {
                    double rx = r.Number(), ry = r.Number(), rot = r.Number();
                    bool large = r.Flag(), sweep = r.Flag();
                    double x = r.Number(), y = r.Number();
                    if (rel) { x += cx; y += cy; }
                    AppendArc(output, cx, cy, rx, ry, rot, large, sweep, x, y);
                    cx = x; cy = y;
                    break;
                }
            }

            lastKind = upper is 'C' or 'S' ? 'C' : upper is 'Q' or 'T' ? 'Q' : '\0';
        }

        return output;
    }

    /// <summary>Axis-aligned bounds of a parsed path (cubics sampled), used by the icon grid checks.</summary>
    public static (double MinX, double MinY, double MaxX, double MaxY) Bounds(IReadOnlyList<SvgSegment> segments)
    {
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        double cx = 0, cy = 0;
        void Add(double x, double y)
        {
            minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
            minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
        }

        foreach (SvgSegment s in segments)
        {
            switch (s.Kind)
            {
                case SvgSegmentKind.Move:
                case SvgSegmentKind.Line:
                    cx = s.X1; cy = s.Y1; Add(cx, cy); break;
                case SvgSegmentKind.Cubic:
                    for (int i = 1; i <= 16; i++)
                    {
                        double t = i / 16.0, u = 1 - t;
                        Add(u * u * u * cx + 3 * u * u * t * s.X1 + 3 * u * t * t * s.X2 + t * t * t * s.X3,
                            u * u * u * cy + 3 * u * u * t * s.Y1 + 3 * u * t * t * s.Y2 + t * t * t * s.Y3);
                    }
                    cx = s.X3; cy = s.Y3; break;
            }
        }

        return (minX, minY, maxX, maxY);
    }

    // SVG 1.1 appendix F.6.5 (endpoint to centre parameterisation) and F.6.6 (radius correction).
    private static void AppendArc(List<SvgSegment> output, double x1, double y1, double rx, double ry, double phiDeg, bool large, bool sweep, double x2, double y2)
    {
        if (x1 == x2 && y1 == y2) return;
        rx = Math.Abs(rx); ry = Math.Abs(ry);
        if (rx == 0 || ry == 0)
        {
            output.Add(SvgSegment.Line(x2, y2));
            return;
        }

        double phi = phiDeg * Math.PI / 180.0;
        double cosPhi = Math.Cos(phi), sinPhi = Math.Sin(phi);
        double dx2 = (x1 - x2) / 2.0, dy2 = (y1 - y2) / 2.0;
        double x1p = cosPhi * dx2 + sinPhi * dy2;
        double y1p = -sinPhi * dx2 + cosPhi * dy2;

        double lambda = x1p * x1p / (rx * rx) + y1p * y1p / (ry * ry);
        if (lambda > 1)
        {
            double scale = Math.Sqrt(lambda);
            rx *= scale; ry *= scale;
        }

        double rx2 = rx * rx, ry2 = ry * ry;
        double numerator = rx2 * ry2 - rx2 * y1p * y1p - ry2 * x1p * x1p;
        double denominator = rx2 * y1p * y1p + ry2 * x1p * x1p;
        double coef = denominator == 0 ? 0 : Math.Sqrt(Math.Max(0, numerator / denominator));
        if (large == sweep) coef = -coef;
        double cxp = coef * (rx * y1p / ry);
        double cyp = coef * -(ry * x1p / rx);

        double cx = cosPhi * cxp - sinPhi * cyp + (x1 + x2) / 2.0;
        double cy = sinPhi * cxp + cosPhi * cyp + (y1 + y2) / 2.0;

        double theta1 = Angle(1, 0, (x1p - cxp) / rx, (y1p - cyp) / ry);
        double delta = Angle((x1p - cxp) / rx, (y1p - cyp) / ry, (-x1p - cxp) / rx, (-y1p - cyp) / ry);
        if (!sweep && delta > 0) delta -= 2 * Math.PI;
        else if (sweep && delta < 0) delta += 2 * Math.PI;

        int pieces = Math.Max(1, (int)Math.Ceiling(Math.Abs(delta) / (Math.PI / 2) - 1e-9));
        double step = delta / pieces;
        double k = 4.0 / 3.0 * Math.Tan(step / 4.0);
        double a = theta1;
        for (int i = 0; i < pieces; i++)
        {
            double a2 = a + step;
            double cosA = Math.Cos(a), sinA = Math.Sin(a), cosB = Math.Cos(a2), sinB = Math.Sin(a2);

            // Control points on the unit circle, then scaled, rotated and translated.
            (double X, double Y) P(double ux, double uy) =>
                (cosPhi * rx * ux - sinPhi * ry * uy + cx, sinPhi * rx * ux + cosPhi * ry * uy + cy);

            (double c1x, double c1y) = P(cosA - k * sinA, sinA + k * cosA);
            (double c2x, double c2y) = P(cosB + k * sinB, sinB - k * cosB);
            (double ex, double ey) = i == pieces - 1 ? (x2, y2) : P(cosB, sinB);
            output.Add(SvgSegment.Cubic(c1x, c1y, c2x, c2y, ex, ey));
            a = a2;
        }
    }

    private static double Angle(double ux, double uy, double vx, double vy)
    {
        double dot = ux * vx + uy * vy;
        double len = Math.Sqrt((ux * ux + uy * uy) * (vx * vx + vy * vy));
        double ang = Math.Acos(Math.Clamp(len == 0 ? 1 : dot / len, -1, 1));
        return ux * vy - uy * vx < 0 ? -ang : ang;
    }

    private sealed class Reader(string text)
    {
        private int _pos;

        public bool AtEnd => _pos >= text.Length;
        public char Peek() => text[_pos];
        public char Next() => text[_pos++];

        public void SkipSeparators()
        {
            while (_pos < text.Length && (char.IsWhiteSpace(text[_pos]) || text[_pos] == ',')) _pos++;
        }

        // Arc flags are a single '0' or '1' and may be packed without separators ("a8 8 0 0116 0").
        public bool Flag()
        {
            SkipSeparators();
            if (AtEnd || (text[_pos] != '0' && text[_pos] != '1')) throw new FormatException($"Expected an arc flag at {_pos} in \"{text}\".");
            return text[_pos++] == '1';
        }

        public double Number()
        {
            SkipSeparators();
            int start = _pos;
            if (_pos < text.Length && (text[_pos] == '+' || text[_pos] == '-')) _pos++;
            int digits = 0;
            while (_pos < text.Length && char.IsAsciiDigit(text[_pos])) { _pos++; digits++; }
            if (_pos < text.Length && text[_pos] == '.')
            {
                _pos++;
                while (_pos < text.Length && char.IsAsciiDigit(text[_pos])) { _pos++; digits++; }
            }

            if (digits == 0) throw new FormatException($"Expected a number at {start} in \"{text}\".");
            if (_pos < text.Length && (text[_pos] == 'e' || text[_pos] == 'E'))
            {
                int save = _pos++;
                if (_pos < text.Length && (text[_pos] == '+' || text[_pos] == '-')) _pos++;
                int expDigits = 0;
                while (_pos < text.Length && char.IsAsciiDigit(text[_pos])) { _pos++; expDigits++; }
                if (expDigits == 0) _pos = save;
            }

            return double.Parse(text.AsSpan(start, _pos - start), NumberStyles.Float, CultureInfo.InvariantCulture);
        }
    }
}
