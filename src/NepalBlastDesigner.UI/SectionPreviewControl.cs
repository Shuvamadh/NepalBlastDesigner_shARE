using System.Drawing.Drawing2D;
using System.Globalization;

namespace NepalBlastDesigner.UI;

/// <summary>
/// Dimensioned drawing of a tunnel section for the section wizard: outline, vertical centreline and springline
/// centreline (dash-dot), overall width and overall height, wall height and crown radius as dimension lines in
/// millimetres, and the overbreak line (dashed) when an overbreak allowance is available. Everything is measured
/// from the section geometry the wizard already computed; nothing is re-derived here. Line widths, gaps and arrows
/// are 96-dpi numbers scaled by <see cref="Control.DeviceDpi"/> / 96, and the drawing is fitted inside margins that
/// leave room for the dimension chains, so nothing is clipped.
/// </summary>
internal sealed class SectionPreviewControl : Control
{
    private static readonly Color Outline = Color.FromArgb(47, 93, 140);
    private static readonly Color Ink = Color.FromArgb(48, 62, 76);
    private static readonly Color Overbreak = Color.FromArgb(214, 137, 16);

    private PointF[] _points = [];
    private double _crownRadius;
    private double? _springlineY;
    private double? _wallBottomY;
    private double _overbreak;

    public SectionPreviewControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        DoubleBuffered = true;
        BackColor = Color.White;
        Font = new Font("Segoe UI", 8.25f);
    }

    /// <summary>Show a section. Points are the sampled boundary in metres (Y up); other values are metres, 0 or null when unknown.</summary>
    public void LoadSection(IReadOnlyList<PointF>? boundary, double crownRadius, double? springlineY, double? wallBottomY, double overbreakAllowance)
    {
        _points = boundary is { Count: >= 3 } ? [.. boundary] : [];
        _crownRadius = crownRadius;
        _springlineY = springlineY;
        _wallBottomY = wallBottomY;
        _overbreak = overbreakAllowance;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        if (_points.Length < 3) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        float s = DeviceDpi / 96f;

        float minX = _points.Min(p => p.X), maxX = _points.Max(p => p.X);
        float minY = _points.Min(p => p.Y), maxY = _points.Max(p => p.Y);
        float bw = Math.Max(0.1f, maxX - minX), bh = Math.Max(0.1f, maxY - minY);

        // Margins leave room for the dimension chains and their text on every side.
        float textH = Font.GetHeight(g);
        float mLeft = 20 * s + textH + 8 * s, mRight = 20 * s + textH + 8 * s, mTop = 14 * s + textH, mBottom = 20 * s + textH + 12 * s;
        float availW = Width - mLeft - mRight, availH = Height - mTop - mBottom;
        if (availW < 40 * s || availH < 40 * s) return;
        float scale = Math.Min(availW / bw, availH / bh);
        float ox = mLeft + (availW - bw * scale) / 2f, oy = mTop + (availH - bh * scale) / 2f;
        PointF Map(float x, float y) => new(ox + (x - minX) * scale, oy + (maxY - y) * scale);
        float left = ox, right = ox + bw * scale, top = oy, bottom = oy + bh * scale;

        using Pen center = new(Color.FromArgb(150, 160, 170), Math.Max(1f, s)) { DashStyle = DashStyle.DashDot };
        float cxScreen = Map(0, 0).X;
        if (cxScreen > left && cxScreen < right) g.DrawLine(center, cxScreen, top - 8 * s, cxScreen, bottom + 8 * s);
        if (_springlineY is double sy && sy > minY && sy < maxY)
        {
            float y = Map(0, (float)sy).Y;
            g.DrawLine(center, left - 8 * s, y, right + 8 * s, y);
        }

        PointF[] mapped = [.. _points.Select(p => Map(p.X, p.Y))];
        if (_overbreak > 0)
        {
            using Pen dashed = new(Overbreak, Math.Max(1f, 1.2f * s)) { DashStyle = DashStyle.Dash };
            PointF[] outer = Offset(_points, (float)_overbreak).Select(p => Map(p.X, p.Y)).ToArray();
            g.DrawPolygon(dashed, outer);
        }
        using (Pen outline = new(Outline, Math.Max(1.5f, 2f * s)) { LineJoin = LineJoin.Round })
            g.DrawPolygon(outline, mapped);

        // Crown radius: leader from the crown centre to the upper-left crown arc, labelled in mm.
        if (_crownRadius > 0)
        {
            float cy = maxY - (float)_crownRadius;
            PointF c = Map(0, cy);
            // Leader to a point on the crown arc a quarter of the width left of the centreline (always on the arc).
            double xOff = Math.Min(_crownRadius * 0.7, bw / 4.0);
            double a = Math.PI / 2 + Math.Asin(xOff / _crownRadius);
            PointF onArc = new(c.X + (float)(Math.Cos(a) * _crownRadius * scale), c.Y - (float)(Math.Sin(a) * _crownRadius * scale));
            using Pen leader = new(Ink, Math.Max(1f, s));
            g.DrawLine(leader, c, onArc);
            g.FillEllipse(new SolidBrush(Ink), c.X - 2 * s, c.Y - 2 * s, 4 * s, 4 * s);
            DrawArrowHead(g, onArc, c, s);
            string text = "R " + Mm(_crownRadius);
            SizeF size = g.MeasureString(text, Font);
            using SolidBrush ink = new(Ink);
            g.DrawString(text, Font, ink, Math.Max(2 * s, (c.X + onArc.X) / 2f - size.Width - 2 * s), (c.Y + onArc.Y) / 2f - size.Height / 2f);
        }

        // Overall width (below) and overall height (left), wall height (right) when known.
        DrawDim(g, new PointF(left, bottom), new PointF(right, bottom), new PointF(0, 1), 16 * s, "W " + Mm(bw), s, false);
        DrawDim(g, new PointF(left, bottom), new PointF(left, top), new PointF(-1, 0), 16 * s, "H " + Mm(bh), s, true);
        if (_springlineY is double spring && spring > minY && spring < maxY)
        {
            double bottomY = _wallBottomY ?? minY;
            double wall = spring - bottomY;
            if (wall > 0.01)
                DrawDim(g, new PointF(right, Map(0, (float)bottomY).Y), new PointF(right, Map(0, (float)spring).Y), new PointF(1, 0), 16 * s, "Wall " + Mm(wall), s, true);
        }

        if (_overbreak > 0)
        {
            using SolidBrush ob = new(Overbreak);
            string note = "- - overbreak +" + Mm(_overbreak);
            SizeF size = g.MeasureString(note, Font);
            g.DrawString(note, Font, ob, 4 * s, Height - size.Height - 2 * s);
        }
    }

    private static string Mm(double metres) => (metres * 1000).ToString("0", CultureInfo.InvariantCulture) + " mm";

    /// <summary>Outward offset of a closed polygon (Y up) by a distance, along averaged vertex normals.</summary>
    private static PointF[] Offset(PointF[] points, float distance)
    {
        List<PointF> p = [.. points];
        if (p.Count > 1 && p[0] == p[^1]) p.RemoveAt(p.Count - 1);
        int n = p.Count;
        double area2 = 0;
        for (int i = 0; i < n; i++) { PointF a = p[i], b = p[(i + 1) % n]; area2 += a.X * b.Y - b.X * a.Y; }
        float sign = area2 >= 0 ? 1f : -1f; // CCW: outward normal is (dy, -dx)
        PointF[] result = new PointF[n];
        for (int i = 0; i < n; i++)
        {
            PointF prev = p[(i + n - 1) % n], next = p[(i + 1) % n];
            float dx = next.X - prev.X, dy = next.Y - prev.Y;
            float len = MathF.Sqrt(dx * dx + dy * dy);
            if (len < 1e-6f) { result[i] = p[i]; continue; }
            result[i] = new PointF(p[i].X + sign * dy / len * distance, p[i].Y - sign * dx / len * distance);
        }
        return result;
    }

    private void DrawDim(Graphics g, PointF a, PointF b, PointF outward, float offset, string text, float s, bool vertical)
    {
        PointF a2 = new(a.X + outward.X * offset, a.Y + outward.Y * offset);
        PointF b2 = new(b.X + outward.X * offset, b.Y + outward.Y * offset);
        using Pen pen = new(Ink, Math.Max(1f, s));
        float ext = 3 * s, gap = 2 * s;
        g.DrawLine(pen, a.X + outward.X * gap, a.Y + outward.Y * gap, a2.X + outward.X * ext, a2.Y + outward.Y * ext);
        g.DrawLine(pen, b.X + outward.X * gap, b.Y + outward.Y * gap, b2.X + outward.X * ext, b2.Y + outward.Y * ext);
        g.DrawLine(pen, a2, b2);
        DrawArrowHead(g, a2, b2, s);
        DrawArrowHead(g, b2, a2, s);
        using SolidBrush ink = new(Ink);
        SizeF size = g.MeasureString(text, Font);
        PointF mid = new((a2.X + b2.X) / 2f, (a2.Y + b2.Y) / 2f);
        if (vertical)
        {
            GraphicsState state = g.Save();
            g.TranslateTransform(mid.X, mid.Y);
            g.RotateTransform(-90);
            // text sits on the outer side of the line
            g.DrawString(text, Font, ink, -size.Width / 2f, outward.X < 0 ? -size.Height - 1 * s : 1 * s);
            g.Restore(state);
        }
        else
        {
            g.DrawString(text, Font, ink, mid.X - size.Width / 2f, mid.Y + 2 * s);
        }
    }

    /// <summary>Filled arrow head at <paramref name="tip"/> pointing away from <paramref name="from"/>'s direction of travel.</summary>
    private static void DrawArrowHead(Graphics g, PointF tip, PointF from, float s)
    {
        float dx = from.X - tip.X, dy = from.Y - tip.Y;
        float len = MathF.Sqrt(dx * dx + dy * dy);
        if (len < 1) return;
        dx /= len; dy /= len;
        float l = 7 * s, w = 2.5f * s;
        PointF baseCentre = new(tip.X + dx * l, tip.Y + dy * l);
        using SolidBrush brush = new(Ink);
        g.FillPolygon(brush, [tip, new PointF(baseCentre.X - dy * w, baseCentre.Y + dx * w), new PointF(baseCentre.X + dy * w, baseCentre.Y - dx * w)]);
    }
}
