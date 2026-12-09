using System.Drawing.Drawing2D;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Engine.Display;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.UI;

// UI-25: modern interactive Design View. Everything in this file is drawn only when
// SheetFurnitureEnabled is false; the printable sheet path never calls it.
public sealed partial class BlastCanvasControl
{
    private CanvasTheme _theme = CanvasTheme.Light;
    private bool _printing;

    /// <summary>Screen theme of the interactive Design View. Sheet rendering, printing and DrawToBitmap always use Light.</summary>
    public CanvasTheme Theme
    {
        get => _theme;
        set
        {
            if (_theme == value) return;
            _theme = value;
            if (!SheetFurnitureEnabled) BackColor = CanvasPalette.For(value).Back;
            Invalidate();
        }
    }

    private CanvasPalette ActivePalette => SheetFurnitureEnabled || _printing ? CanvasPalette.Light : CanvasPalette.For(_theme);

    protected override void OnPrint(PaintEventArgs e)
    {
        _printing = true;
        try { base.OnPrint(e); }
        finally { _printing = false; }
    }

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
        if (SheetFurnitureEnabled)
        {
            base.OnPaintBackground(pevent);
            return;
        }
        using Brush back = new SolidBrush(ActivePalette.Back);
        pevent.Graphics.FillRectangle(back, ClientRectangle);
    }

    private static Color Darken(Color c, double k) => CanvasPalette.Blend(c, Color.Black, k);

    /// <summary>Hole symbols that stay distinguishable in black and white: shape carries the group, colour carries the view.</summary>
    private static void DrawHoleSymbol(Graphics g, HoleGroupType group, PointF p, float r, Color color, CanvasPalette pal)
    {
        using Pen edge = new(Darken(color, 0.4), 1f) { LineJoin = LineJoin.Round };
        using Brush fill = new SolidBrush(color);
        switch (group)
        {
            case HoleGroupType.Empty:
            {
                using Brush open = new SolidBrush(pal.Back);
                using Pen ring = new(color, 1.8f);
                g.FillEllipse(open, p.X - r, p.Y - r, 2 * r, 2 * r);
                g.DrawEllipse(ring, p.X - r, p.Y - r, 2 * r, 2 * r);
                using Pen cross = new(color, 1.2f);
                g.DrawLine(cross, p.X - r * 0.7f, p.Y, p.X + r * 0.7f, p.Y);
                g.DrawLine(cross, p.X, p.Y - r * 0.7f, p.X, p.Y + r * 0.7f);
                break;
            }
            case HoleGroupType.Lifter:
                g.FillRectangle(fill, p.X - r, p.Y - r, 2 * r, 2 * r);
                g.DrawRectangle(edge, p.X - r, p.Y - r, 2 * r, 2 * r);
                break;
            case HoleGroupType.Stoping:
            {
                PointF[] tri = [new(p.X, p.Y - r * 1.35f), new(p.X + r * 1.25f, p.Y + r * 0.9f), new(p.X - r * 1.25f, p.Y + r * 0.9f)];
                g.FillPolygon(fill, tri);
                g.DrawPolygon(edge, tri);
                break;
            }
            case HoleGroupType.Auxiliary:
            {
                float d = r * 1.3f;
                PointF[] diamond = [new(p.X, p.Y - d), new(p.X + d, p.Y), new(p.X, p.Y + d), new(p.X - d, p.Y)];
                g.FillPolygon(fill, diamond);
                g.DrawPolygon(edge, diamond);
                break;
            }
            default:
                g.FillEllipse(fill, p.X - r, p.Y - r, 2 * r, 2 * r);
                g.DrawEllipse(edge, p.X - r, p.Y - r, 2 * r, 2 * r);
                if (group == HoleGroupType.Contour && r >= 3.5f)
                {
                    float cr = r * 0.52f;
                    using Pen core = new(Color.FromArgb(color.A, Color.White), 1.1f);
                    g.DrawEllipse(core, p.X - cr, p.Y - cr, 2 * cr, 2 * cr);
                }
                break;
        }
    }

    private void DrawModernProfile(Graphics g, DesignInput input, Func<double, double, PointF> map, CanvasPalette pal)
    {
        TunnelSectionProfile profile = TunnelSectionCatalog.Build(input);
        if (profile.SampledBoundary.Count < 3) return;
        PointF[] mapped = profile.SampledBoundary.Select(p => map(p.X, p.Y)).ToArray();
        using Pen heavy = new(pal.Profile, 2.6f) { LineJoin = LineJoin.Round };
        g.DrawPolygon(heavy, mapped);
    }

    private List<RectangleF> DrawModernAxes(Graphics g, DesignInput input, GeometryResult geo, Func<double, double, PointF> map, CanvasPalette pal)
    {
        TunnelSectionProfile profile = TunnelSectionCatalog.Build(input);
        double minX = profile.Parameters.GetValueOrDefault("MinX", -geo.Width / 2.0);
        double maxX = profile.Parameters.GetValueOrDefault("MaxX", geo.Width / 2.0);
        double minY = profile.Parameters.GetValueOrDefault("MinY", -geo.Height / 2.0);
        double maxY = profile.Parameters.GetValueOrDefault("MaxY", geo.Height / 2.0);
        double pad = Math.Max(0.25, Math.Max(geo.Width, geo.Height) * 0.05);

        using Pen zero = new(Color.FromArgb(90, pal.Datum), 1f) { DashStyle = DashStyle.Dot };
        g.DrawLine(zero, map(minX - pad, 0), map(maxX + pad, 0));

        // Centre line: long-short chain line.
        using Pen cl = new(pal.CentreLine, 1f) { DashPattern = [14f, 3f, 2f, 3f] };
        g.DrawLine(cl, map(0, minY - pad), map(0, maxY + pad));

        // Floor datum: thin line at floor level with a crosshair where it meets the centre line.
        using Pen datum = new(pal.Datum, 1f) { DashPattern = [6f, 3f] };
        g.DrawLine(datum, map(minX - pad, minY), map(maxX + pad, minY));
        PointF c = map(0, minY);
        using Pen cross = new(pal.CentreLine, 1.3f);
        g.DrawLine(cross, c.X - 9, c.Y, c.X + 9, c.Y);
        g.DrawLine(cross, c.X, c.Y - 9, c.X, c.Y + 9);
        g.DrawEllipse(cross, c.X - 5, c.Y - 5, 10, 10);

        PointF top = map(0, maxY + pad);
        TextRenderer.DrawText(g, "CL", Font7Bold, new Point((int)top.X + 4, (int)top.Y - 2), pal.CentreLine, TextFormatFlags.NoPadding);
        PointF fl = map(maxX + pad, minY);
        TextRenderer.DrawText(g, "Floor", Font7, new Point((int)fl.X + 3, (int)fl.Y - 7), pal.Muted, TextFormatFlags.NoPadding);
        return [new RectangleF(top.X + 2, top.Y - 4, 22, 14), new RectangleF(fl.X + 1, fl.Y - 9, 32, 14), new RectangleF(top.X - 2, top.Y - 4, 4, 30)];
    }

    private void DrawTimingContours(Graphics g, BlastDesign design, Func<double, double, PointF> map)
    {
        List<BlastHole> holes = design.Pattern.Holes.Where(h => !h.IsEmpty).ToList();
        List<(int DelayNumber, double X, double Y)> data = holes.Select(h => (h.DelayNumber, h.X, h.Y)).ToList();
        int[] allDelays = holes.Select(h => h.DelayNumber).ToArray();
        foreach ((int delay, int[] order) in CanvasDisplayMath.TimingContourGroups(data))
        {
            (byte r, byte gr, byte b) = CanvasDisplayMath.DelayRamp(CanvasDisplayMath.DelayFraction(allDelays, delay));
            using Pen pen = new(Color.FromArgb(150, r, gr, b), 1.2f) { LineJoin = LineJoin.Round };
            PointF[] pts = order.Select(i => map(holes[i].X, holes[i].Y)).ToArray();
            if (pts.Length >= 3) g.DrawPolygon(pen, pts);
            else g.DrawLines(pen, pts);
        }
    }

    /// <summary>Thin dashed line through the stored toe positions of the contour and lifter holes (the as-designed look-out line).</summary>
    private void DrawLookoutToeLine(Graphics g, BlastDesign design, Func<double, double, PointF> map, CanvasPalette pal)
    {
        List<BlastHole> perimeter = design.Pattern.Holes
            .Where(h => h.Group is HoleGroupType.Contour or HoleGroupType.Lifter && !h.IsEmpty).ToList();
        if (perimeter.Count < 3) return;
        int[] order = CanvasDisplayMath.OrderByAngleAboutCentroid(perimeter.Select(h => (h.BottomX, h.BottomY)).ToList());
        PointF[] pts = order.Select(i => map(perimeter[i].BottomX, perimeter[i].BottomY)).ToArray();
        using Pen pen = new(Color.FromArgb(170, pal.Muted), 1f) { DashPattern = [5f, 3f], LineJoin = LineJoin.Round };
        g.DrawPolygon(pen, pts);
    }

    /// <summary>Paints the control exactly as it appears on screen (the selected theme, not the print palette) into a new bitmap. Used by smokes.</summary>
    internal Bitmap RenderScreenBitmap(int width, int height)
    {
        Size = new Size(width, height);
        Bitmap bmp = new(width, height);
        using Graphics g = Graphics.FromImage(bmp);
        PaintEventArgs args = new(g, new Rectangle(0, 0, width, height));
        OnPaintBackground(args);
        OnPaint(args);
        return bmp;
    }

    /// <summary>
    /// Interactive Delay view: one small numbered marker per firing step at the step centroid (nudged
    /// apart when they would touch) and a "FIRING STEPS" panel that lists step number, detonator
    /// label and time. Returns the rectangles other text must keep clear of.
    /// </summary>
    private List<RectangleF> DrawModernDelaySteps(Graphics g, BlastDesign design, Func<double, double, PointF> map, CanvasPalette pal, Rectangle area)
    {
        List<RectangleF> obstacles = [];
        var steps = design.Pattern.Holes
            .Where(h => !h.IsEmpty && h.ChargeKg > 0)
            .GroupBy(h => h.DelayTimeMs > 0 ? Math.Round(h.DelayTimeMs, 3) : h.DelayNumber)
            .OrderBy(s => s.Key)
            .Select(s => (Label: DelayGroupLabel(s), X: s.Average(h => h.X), Y: s.Average(h => h.Y), Ms: s.Average(h => h.DelayTimeMs), Count: s.Count()))
            .ToList();
        if (steps.Count == 0) return obstacles;

        using Font numFont = new("Segoe UI", 7f, FontStyle.Bold);
        using Font numFontSmall = new("Segoe UI", 6f, FontStyle.Bold);
        using Brush markerFill = new SolidBrush(pal.Accent);
        using Pen leader = new(Color.FromArgb(140, pal.Muted), 1f);
        using Pen ring = new(pal.Back, 1.2f);
        const float rad = 8f;
        List<PointF> placed = [];
        List<PointF> holePts = design.Pattern.Holes.Select(hh => map(hh.X, hh.Y)).ToList();
        float[] ring1 = [0, 1, -1, 2, -2];
        for (int i = 0; i < steps.Count; i++)
        {
            PointF c = map(steps[i].X, steps[i].Y);
            PointF at = c;
            bool found = false;
            for (int radiusStep = 0; radiusStep < 6 && !found; radiusStep++)
            {
                float d = radiusStep * 19f;
                int dirs = radiusStep == 0 ? 1 : 8;
                for (int k = 0; k < dirs && !found; k++)
                {
                    double ang = k * Math.PI / 4.0;
                    PointF cand = new(c.X + (float)(d * Math.Cos(ang)), c.Y + (float)(d * Math.Sin(ang)));
                    if (placed.All(q => Math.Abs(q.X - cand.X) >= 2 * rad + 1 || Math.Abs(q.Y - cand.Y) >= 2 * rad + 1)
                        && holePts.All(hp => Math.Pow(hp.X - cand.X, 2) + Math.Pow(hp.Y - cand.Y, 2) > 14 * 14))
                    {
                        at = cand;
                        found = true;
                    }
                }
            }
            placed.Add(at);
            if (Math.Abs(at.X - c.X) + Math.Abs(at.Y - c.Y) > 1) g.DrawLine(leader, c, at);
            float mw = i + 1 >= 10 ? 2 * rad + 7 : 2 * rad;
            using (GraphicsPath pill = ModernRoundedRect(new RectangleF(at.X - mw / 2, at.Y - rad, mw, 2 * rad), rad))
            {
                g.FillPath(markerFill, pill);
                g.DrawPath(ring, pill);
            }
            using StringFormat centre = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip };
            g.DrawString((i + 1).ToString(), numFont, Brushes.White, new RectangleF(at.X - mw / 2 - 6, at.Y - rad, mw + 12, 2 * rad), centre);
            obstacles.Add(new RectangleF(at.X - rad - 4, at.Y - rad - 1, 2 * rad + 8, 2 * rad + 2));
        }

        // Panel on the left, below the rulers.
        using Font font = new("Segoe UI", 8f);
        using Font head = new("Segoe UI", 7.5f, FontStyle.Bold);
        float rowH = Math.Max(17, font.GetHeight(g) + 1);
        float headH = Math.Max(26, head.GetHeight(g) + 11);
        float w = 6 + 168 * Math.Max(1f, font.GetHeight(g) / 14f);
        float h = headH + 2 + steps.Count * rowH;
        RectangleF panel = new(area.Left + 10, area.Top + 10, w, h);
        FillPanel(g, panel, pal);
        obstacles.Add(RectangleF.Inflate(panel, 4, 4));
        using Brush muted = new SolidBrush(pal.Muted);
        using Brush text = new SolidBrush(pal.Text);
        g.DrawString("FIRING STEPS", head, muted, panel.Left + 10, panel.Top + 7);
        float y = panel.Top + headH;
        using StringFormat centreFmt = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip };
        using StringFormat far = new() { Alignment = StringAlignment.Far };
        for (int i = 0; i < steps.Count; i++)
        {
            float pw = i + 1 >= 10 ? 20 : 14;
            float pillY = y + (font.GetHeight(g) - 14) / 2 + 1;
            using (GraphicsPath pill = ModernRoundedRect(new RectangleF(panel.Left + 10, pillY, pw, 14), 7)) g.FillPath(markerFill, pill);
            g.DrawString((i + 1).ToString(), numFont, Brushes.White, new RectangleF(panel.Left + 10 - 6, pillY, pw + 12, 14), centreFmt);
            g.DrawString(steps[i].Label, font, text, panel.Left + 36, y);
            string time = steps[i].Ms > 0 ? $"{steps[i].Ms:0} ms" : "-";
            g.DrawString(time, font, muted, panel.Right - 10, y, far);
            y += rowH;
        }
        return obstacles;
    }

    // ---- screen furniture -------------------------------------------------------------------

    private static GraphicsPath ModernRoundedRect(RectangleF r, float radius)
    {
        float d = radius * 2;
        GraphicsPath path = new();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static void FillPanel(Graphics g, RectangleF r, CanvasPalette pal)
    {
        using GraphicsPath path = ModernRoundedRect(r, 5);
        using Brush fill = new SolidBrush(pal.PanelFill);
        using Pen border = new(pal.PanelBorder, 1f);
        g.FillPath(fill, path);
        g.DrawPath(border, path);
    }

    private void DrawScreenFurniture(Graphics g, CanvasPalette pal)
    {
        Rectangle area = MainDrawingArea();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        DrawScaleBar(g, area, pal);
        DrawOrientationNote(g, area, pal);
        if (_design is not null && HasDisplayOption(CanvasDisplayOptions.ScreenLegend)) DrawScreenLegend(g, area, pal);
    }

    private void DrawScaleBar(Graphics g, Rectangle area, CanvasPalette pal)
    {
        double metres = CanvasDisplayMath.NiceScaleBarMetres(_scale, 130);
        if (metres <= 0) return;
        float barPx = (float)(metres * _scale);
        using Font font = new("Segoe UI", 7.5f);
        string endLabel = CanvasDisplayMath.ScaleBarLabel(metres);
        float panelW = barPx + 40;
        RectangleF panel = new(area.Left + 10, area.Bottom - 46, panelW, 36);
        FillPanel(g, panel, pal);
        float x0 = panel.Left + 14;
        float y = panel.Bottom - 9;
        const int segments = 4;
        float seg = barPx / segments;
        using Brush dark = new SolidBrush(pal.Text);
        using Brush light = new SolidBrush(pal.Back);
        using Pen outline = new(pal.Text, 1f);
        for (int i = 0; i < segments; i++)
            g.FillRectangle(i % 2 == 0 ? dark : light, x0 + i * seg, y, seg, 5);
        g.DrawRectangle(outline, x0, y, barPx, 5);
        using Brush text = new SolidBrush(pal.Text);
        using StringFormat centre = new() { Alignment = StringAlignment.Center };
        g.DrawString("0", font, text, x0, y - 17, centre);
        g.DrawString(endLabel, font, text, x0 + barPx, y - 17, centre);
        // The middle label is drawn only when it clears both neighbours (small canvas / short bar).
        string midLabel = CanvasDisplayMath.ScaleBarLabel(metres / 2).Replace(" m", "");
        float midHalf = g.MeasureString(midLabel, font).Width / 2, zeroHalf = g.MeasureString("0", font).Width / 2, endHalf = g.MeasureString(endLabel, font).Width / 2;
        float mid = barPx / 2;
        if (mid - midHalf > zeroHalf + 6 && mid + midHalf < barPx - endHalf - 6)
            g.DrawString(midLabel, font, text, x0 + mid, y - 17, centre);
    }

    private void DrawOrientationNote(Graphics g, Rectangle area, CanvasPalette pal)
    {
        const string note = "Looking in direction of advance";
        using Font font = new("Segoe UI", 8f, FontStyle.Italic);
        SizeF size = g.MeasureString(note, font);
        float w = size.Width + 38;
        float noteH = Math.Max(24, size.Height + 6);
        RectangleF panel = new(area.Right - w - 10, area.Bottom - noteH - 10, w, noteH);
        FillPanel(g, panel, pal);
        // Symbol for "into the page": a circle with a cross.
        float cx = panel.Left + 14, cy = panel.Top + panel.Height / 2;
        using Pen pen = new(pal.Text, 1.3f);
        g.DrawEllipse(pen, cx - 6, cy - 6, 12, 12);
        g.DrawLine(pen, cx - 3.5f, cy - 3.5f, cx + 3.5f, cy + 3.5f);
        g.DrawLine(pen, cx - 3.5f, cy + 3.5f, cx + 3.5f, cy - 3.5f);
        using Brush text = new SolidBrush(pal.Muted);
        g.DrawString(note, font, text, panel.Left + 26, cy - size.Height / 2);
    }

    private static string LegendName(HoleGroupType group) => group switch
    {
        HoleGroupType.Empty => "Relief (empty)",
        _ => group.ToString()
    };

    private void DrawScreenLegend(Graphics g, Rectangle area, CanvasPalette pal)
    {
        if (_design is null) return;
        HoleGroupType[] order = [HoleGroupType.Cut, HoleGroupType.Empty, HoleGroupType.Stoping, HoleGroupType.Contour, HoleGroupType.Lifter, HoleGroupType.Auxiliary];
        List<(HoleGroupType Group, int Count)> used = order
            .Select(gr => (gr, _design.Pattern.Holes.Count(h => h.Group == gr)))
            .Where(x => x.Item2 > 0).ToList();
        if (used.Count == 0) return;
        bool delay = _viewMode == CanvasViewMode.Delay && !HasDisplayOption(CanvasDisplayOptions.DelayMonochrome);
        using Font font = new("Segoe UI", 8f);
        using Font head = new("Segoe UI", 7.5f, FontStyle.Bold);
        float textW = used.Max(u => g.MeasureString(LegendName(u.Group), font).Width);
        float countW = used.Max(u => g.MeasureString(u.Count.ToString(), font).Width);
        // Row heights follow the font: fixed 17 px rows ran into each other at 150% display scaling.
        float rowH = Math.Max(17, font.GetHeight(g) + 1);
        float headH = Math.Max(26, head.GetHeight(g) + 11);
        float w = Math.Max(22 + textW + 14 + countW + 12, delay ? 116 : 0);
        float h = headH + 4 + used.Count * rowH + (delay ? 20 + head.GetHeight(g) : 0);
        RectangleF panel = new(area.Right - w - 10, area.Top + 10, w, h);
        // On a short drawing it would cover the orientation note; the counts strip below shows the same numbers.
        if (panel.Bottom > area.Bottom - 40) return;
        FillPanel(g, panel, pal);
        using Brush muted = new SolidBrush(pal.Muted);
        using Brush text = new SolidBrush(pal.Text);
        g.DrawString("HOLES", head, muted, panel.Left + 10, panel.Top + 7);
        float y = panel.Top + headH;
        double maxCharge = Math.Max(0.01, _design.Pattern.Holes.Max(x => x.ChargeKg));
        foreach ((HoleGroupType group, int count) in used)
        {
            Color c = delay ? pal.Muted : pal.Adjust(HoleColor(_design.Pattern.Holes.First(x => x.Group == group), maxCharge));
            if (_viewMode == CanvasViewMode.Pattern && !HasDisplayOption(CanvasDisplayOptions.ChargeColour)) c = pal.Adjust(GroupColor(group));
            DrawHoleSymbol(g, group, new PointF(panel.Left + 16, y + rowH / 2 - 1), 4.5f, c, pal);
            g.DrawString(LegendName(group), font, text, panel.Left + 28, y);
            using StringFormat right = new() { Alignment = StringAlignment.Far };
            g.DrawString(count.ToString(), font, muted, panel.Right - 10, y, right);
            y += rowH;
        }
        if (delay)
        {
            RectangleF bar = new(panel.Left + 10, y + 8, w - 20, 8);
            using LinearGradientBrush ramp = new(bar, Color.Black, Color.White, LinearGradientMode.Horizontal);
            ColorBlend blend = new(7) { Positions = [0, 1 / 6f, 2 / 6f, 3 / 6f, 4 / 6f, 5 / 6f, 1] };
            blend.Colors = Enumerable.Range(0, 7).Select(i =>
            {
                (byte r, byte gr, byte b) = CanvasDisplayMath.DelayRamp(i / 6.0);
                return Color.FromArgb(r, gr, b);
            }).ToArray();
            ramp.InterpolationColors = blend;
            g.FillRectangle(ramp, bar);
            using Font small = new("Segoe UI", 7f);
            g.DrawString("early", small, muted, bar.Left - 1, bar.Bottom + 1);
            using StringFormat far = new() { Alignment = StringAlignment.Far };
            g.DrawString("late", small, muted, bar.Right + 1, bar.Bottom + 1, far);
        }
    }
}
