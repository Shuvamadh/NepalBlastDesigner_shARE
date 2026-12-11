using System.Drawing.Drawing2D;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.UI;

// Interactive section view for the modern Design View (SheetFurnitureEnabled = false). Off by default;
// the printable sheet path keeps its own always-on H-H / V-V panes and never calls anything in this file
// except the shared slice selection helpers.
public sealed partial class BlastCanvasControl
{
    private const int ModernSectionBottomH = 150;
    private const int ModernSectionRightW = 214;
    private const int ModernSectionGap = 6;
    private const double NudgeStep = 0.05;
    private const double NudgeStepLarge = 0.25;

    private bool _sectionViewEnabled;
    private SectionLineDrag _lastSectionLine = SectionLineDrag.None;
    private SectionLineDrag _hoverSectionLine = SectionLineDrag.None;

    /// <summary>Raised when <see cref="SectionViewEnabled"/> changes, so ribbon, menu and status stay in sync.</summary>
    public event EventHandler? SectionViewChanged;

    /// <summary>
    /// Draggable H-H / V-V section planes with their docked section panes on the interactive Design View.
    /// Off by default and per session (never stored in the design file). The sheet canvas always shows its own panes.
    /// </summary>
    public bool SectionViewEnabled
    {
        get => _sectionViewEnabled;
        set
        {
            if (_sectionViewEnabled == value) return;
            _sectionViewEnabled = value;
            _hoverSectionLine = SectionLineDrag.None;
            if (!value) _lastSectionLine = SectionLineDrag.None;
            if (!_userAdjustedView && !SheetFurnitureEnabled) ZoomToFit();
            Invalidate();
            SectionViewChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>True while the section lines and panes are on screen (smokes and the status bar use it).</summary>
    internal bool SectionPlanesShown => SectionPanesVisible;

    /// <summary>Current plane positions in metres: H-H is a Y value, V-V is an X value.</summary>
    internal (double HorizontalY, double VerticalX) SectionPlanePositions => (_horizontalSectionY, _verticalSectionX);

    private static Cursor SectionCursor(SectionLineDrag drag) => drag == SectionLineDrag.Horizontal ? Cursors.SizeNS : Cursors.SizeWE;

    private static readonly Color SectionHorizontalColor = Color.FromArgb(0, 126, 148);
    private static readonly Color SectionVerticalColor = Color.FromArgb(122, 70, 170);

    private Rectangle ModernBottomPaneRect()
    {
        Rectangle area = MainDrawingArea();
        return new Rectangle(area.Left, area.Bottom + ModernSectionGap, area.Width,
            Math.Max(0, ClientSize.Height - area.Bottom - ModernSectionGap - 4));
    }

    private Rectangle ModernRightPaneRect()
    {
        Rectangle area = MainDrawingArea();
        return new Rectangle(area.Right + ModernSectionGap, area.Top,
            Math.Max(0, ClientSize.Width - area.Right - ModernSectionGap - 4), area.Height);
    }

    /// <summary>Moves the last used section line. Up/Right increase the coordinate. Returns false when there is nothing to move.</summary>
    internal bool NudgeSectionLine(int direction, bool large)
    {
        if (!SectionPanesVisible || _design is null || _lastSectionLine == SectionLineDrag.None) return false;
        (double minX, double minY, double maxX, double maxY) = SectionBounds(TunnelSectionCatalog.Build(_design.Input));
        double step = (large ? NudgeStepLarge : NudgeStep) * Math.Sign(direction);
        if (_lastSectionLine == SectionLineDrag.Horizontal) _horizontalSectionY = Math.Round(Math.Clamp(_horizontalSectionY + step, minY, maxY), 3);
        else _verticalSectionX = Math.Round(Math.Clamp(_verticalSectionX + step, minX, maxX), 3);
        Invalidate();
        return true;
    }

    protected override bool IsInputKey(Keys keyData)
    {
        if (SectionPanesVisible && _lastSectionLine != SectionLineDrag.None)
        {
            Keys key = keyData & Keys.KeyCode;
            if (_lastSectionLine == SectionLineDrag.Horizontal && key is Keys.Up or Keys.Down) return true;
            if (_lastSectionLine == SectionLineDrag.Vertical && key is Keys.Left or Keys.Right) return true;
        }
        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Control || e.Alt) return;
        int direction = e.KeyCode switch { Keys.Up or Keys.Right => 1, Keys.Down or Keys.Left => -1, _ => 0 };
        if (direction == 0) return;
        bool horizontalKey = e.KeyCode is Keys.Up or Keys.Down;
        if (horizontalKey != (_lastSectionLine == SectionLineDrag.Horizontal)) return;
        if (NudgeSectionLine(direction, e.Shift))
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            if (_design is not null)
                CoordinateChanged?.Invoke(this, new CanvasCoordinateEventArgs(_verticalSectionX, _horizontalSectionY, null));
        }
    }

    // ---- lines on the face ----

    private void DrawModernSectionLines(Graphics g, DesignInput input, Func<double, double, PointF> map, CanvasPalette pal)
    {
        (double minX, double minY, double maxX, double maxY) = SectionBounds(TunnelSectionCatalog.Build(input));
        _horizontalSectionY = Math.Round(Math.Clamp(_horizontalSectionY, minY, maxY), 3);
        _verticalSectionX = Math.Round(Math.Clamp(_verticalSectionX, minX, maxX), 3);
        Rectangle area = MainDrawingArea();
        using Font font = new("Segoe UI", 7.5f, FontStyle.Bold);

        void Line(SectionLineDrag which, PointF a, PointF b, Color baseColor, string tag, PointF tagOrigin)
        {
            Color color = pal.Adjust(baseColor);
            bool active = _sectionLineDrag == which || _hoverSectionLine == which;
            float width = active ? 2.4f : 1.6f;
            using Pen halo = new(Color.FromArgb(pal.IsDark ? 150 : 200, pal.Back), width + 3.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            using Pen pen = new(color, width) { DashStyle = DashStyle.Dash, StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(halo, a, b);
            g.DrawLine(pen, a, b);
            DrawModernSectionHandle(g, a, color, pal, active);
            DrawModernSectionHandle(g, b, color, pal, active);
            DrawModernSectionTag(g, tag, font, color, tagOrigin, area, pal);
        }

        PointF h1 = map(minX, _horizontalSectionY), h2 = map(maxX, _horizontalSectionY);
        PointF v1 = map(_verticalSectionX, minY), v2 = map(_verticalSectionX, maxY);
        Line(SectionLineDrag.Horizontal, h1, h2, SectionHorizontalColor, $"H-H  Y={_horizontalSectionY:F2} m", new PointF(Math.Min(h1.X, h2.X) + 12, h1.Y - 24));
        Line(SectionLineDrag.Vertical, v1, v2, SectionVerticalColor, $"V-V  X={_verticalSectionX:F2} m", new PointF(v2.X + 10, Math.Min(v1.Y, v2.Y) + 10));
    }

    private static void DrawModernSectionHandle(Graphics g, PointF p, Color color, CanvasPalette pal, bool active)
    {
        float r = active ? 6f : 5f;
        using Brush fill = new SolidBrush(pal.Back);
        using Pen ring = new(color, 2f);
        g.FillEllipse(fill, p.X - r, p.Y - r, 2 * r, 2 * r);
        g.DrawEllipse(ring, p.X - r, p.Y - r, 2 * r, 2 * r);
        using Brush dot = new SolidBrush(color);
        g.FillEllipse(dot, p.X - 1.8f, p.Y - 1.8f, 3.6f, 3.6f);
    }

    private static void DrawModernSectionTag(Graphics g, string text, Font font, Color accent, PointF origin, Rectangle bounds, CanvasPalette pal)
    {
        Size size = TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPadding);
        float w = size.Width + 16, h = size.Height + 7;
        float x = Math.Clamp(origin.X, bounds.Left + 4, Math.Max(bounds.Left + 4, bounds.Right - w - 4));
        float y = Math.Clamp(origin.Y, bounds.Top + 4, Math.Max(bounds.Top + 4, bounds.Bottom - h - 4));
        RectangleF rect = new(x, y, w, h);
        using GraphicsPath path = ModernRoundedRect(rect, 4);
        using Brush fill = new SolidBrush(pal.PanelFill);
        using Pen border = new(accent, 1f);
        using Brush stripe = new SolidBrush(accent);
        g.FillPath(fill, path);
        g.DrawPath(border, path);
        g.FillRectangle(stripe, rect.X, rect.Y + 2, 3, rect.Height - 4);
        TextRenderer.DrawText(g, text, font, Rectangle.Round(new RectangleF(rect.X + 8, rect.Y + 3, rect.Width - 9, rect.Height - 5)),
            pal.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    /// <summary>Rings around the holes the planes cut, in the colour of the plane (both rings when a hole is in both slices).</summary>
    private void DrawSectionSliceHalo(Graphics g, PointF p, float r, bool inHorizontal, bool inVertical, CanvasPalette pal)
    {
        float ring = r + 3.5f;
        if (inHorizontal)
        {
            using Pen pen = new(pal.Adjust(SectionHorizontalColor), 2f);
            g.DrawEllipse(pen, p.X - ring, p.Y - ring, 2 * ring, 2 * ring);
            ring += 3f;
        }
        if (inVertical)
        {
            using Pen pen = new(pal.Adjust(SectionVerticalColor), 2f);
            g.DrawEllipse(pen, p.X - ring, p.Y - ring, 2 * ring, 2 * ring);
        }
    }

    // ---- docked panes ----

    private void DrawModernSectionPanes(Graphics g, BlastDesign design, CanvasPalette pal)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle bottom = ModernBottomPaneRect();
        Rectangle right = ModernRightPaneRect();
        if (bottom.Width >= 120 && bottom.Height >= 80) DrawModernSectionPane(g, bottom, design, horizontal: true, pal);
        if (right.Width >= 100 && right.Height >= 120) DrawModernSectionPane(g, right, design, horizontal: false, pal);
        if (right.Width >= 100 && bottom.Height >= 80)
            DrawModernSectionKey(g, new Rectangle(right.Left, bottom.Top, right.Width, bottom.Height), pal);
    }

    private void DrawModernSectionKey(Graphics g, Rectangle rect, CanvasPalette pal)
    {
        FillPanel(g, rect, pal);
        using Font font = new("Segoe UI", 7f);
        using Font head = new("Segoe UI", 7f, FontStyle.Bold);
        TextRenderer.DrawText(g, "KEY", head, new Rectangle(rect.Left + 10, rect.Top + 6, rect.Width - 20, 12), pal.Muted, TextFormatFlags.Left | TextFormatFlags.NoPadding);
        int y = rect.Top + 26;
        void Row(string label, Pen pen)
        {
            g.DrawLine(pen, rect.Left + 10, y + 5, rect.Left + 36, y + 5);
            TextRenderer.DrawText(g, label, font, new Rectangle(rect.Left + 44, y, rect.Width - 52, 12), pal.Text, TextFormatFlags.Left | TextFormatFlags.NoPadding);
            y += 15;
        }
        using Pen charged = new(pal.Adjust(Color.FromArgb(190, 90, 40)), 3f);
        using Pen stem = new(pal.Muted, 1f) { DashStyle = DashStyle.Dash };
        using Pen outline = new(pal.Profile, 2.4f);
        using Pen advance = new(pal.Accent, 1f) { DashStyle = DashStyle.DashDot };
        Row("Charged length", charged);
        Row("Stemming", stem);
        Row("Tunnel outline at plane", outline);
        if (rect.Height >= 100) Row("Advance", advance);
    }

    private void DrawModernSectionPane(Graphics g, Rectangle rect, BlastDesign design, bool horizontal, CanvasPalette pal)
    {
        FillPanel(g, rect, pal);
        Color accent = pal.Adjust(horizontal ? SectionHorizontalColor : SectionVerticalColor);
        TunnelSectionProfile profile = TunnelSectionCatalog.Build(design.Input);
        (double minX, double minY, double maxX, double maxY) = SectionBounds(profile);
        List<BlastHole> slice = SectionSliceHoles(design, horizontal);
        double tol = SectionSliceTolerance(design);
        double cut = horizontal ? _horizontalSectionY : _verticalSectionX;

        using Font titleFont = new("Segoe UI", 8f, FontStyle.Bold);
        using Font small = new("Segoe UI", 6.75f);
        using Pen chip = new(accent, 3f);
        g.DrawLine(chip, rect.Left + 10, rect.Top + 12, rect.Left + 10, rect.Top + 24);
        string title = horizontal
            ? $"SECTION H-H   (Y = {cut:F2} m, slice ±{tol:F2} m, {slice.Count} hole{(slice.Count == 1 ? "" : "s")})"
            : $"SECTION V-V   (X = {cut:F2} m, ±{tol:F2} m, {slice.Count} hole{(slice.Count == 1 ? "" : "s")})";
        TextRenderer.DrawText(g, title, titleFont, new Rectangle(rect.Left + 16, rect.Top + 8, rect.Width - 22, 18), pal.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

        double maxDepth = Math.Max(1.0, Math.Max(design.Input.Advance,
            design.Pattern.Holes.Count == 0 ? 0 : design.Pattern.Holes.Max(h => h.BottomAdvance > 0 ? h.BottomAdvance : h.Length)));

        // Plot rectangle: depth runs down (H-H) or to the right (V-V) from the face line.
        Rectangle plot = horizontal
            ? new Rectangle(rect.Left + 34, rect.Top + 34, rect.Width - 34 - 14, rect.Height - 34 - 26)
            : new Rectangle(rect.Left + 12, rect.Top + 34, rect.Width - 12 - 34, rect.Height - 34 - 22);
        if (plot.Width < 40 || plot.Height < 30) return;

        double alongMin = horizontal ? minX : minY, alongMax = horizontal ? maxX : maxY;
        double alongSpan = Math.Max(0.1, alongMax - alongMin);
        float MapDepth(double d) => horizontal
            ? plot.Top + (float)(d / maxDepth * plot.Height)
            : plot.Left + (float)(d / maxDepth * plot.Width);
        float MapAlong(double a) => horizontal
            ? plot.Left + (float)((a - alongMin) / alongSpan * plot.Width)
            : plot.Bottom - (float)((a - alongMin) / alongSpan * plot.Height);
        PointF At(double along, double depth) => horizontal ? new PointF(MapAlong(along), MapDepth(depth)) : new PointF(MapDepth(depth), MapAlong(along));

        // Tunnel outline cut by the plane: two crossings (walls for H-H, floor and crown for V-V), drawn heavy.
        (double lo, double hi)? crossings = ProfileCrossings(profile, horizontal, cut);
        using Pen heavy = new(pal.Profile, 2.4f) { LineJoin = LineJoin.Round };
        using Pen thin = new(pal.Muted, 1f);
        using Pen faceLine = new(pal.Profile, 2.4f);
        if (crossings is { } c)
        {
            g.DrawLine(heavy, At(c.lo, 0), At(c.lo, maxDepth));
            g.DrawLine(heavy, At(c.hi, 0), At(c.hi, maxDepth));
            g.DrawLine(faceLine, At(c.lo, 0), At(c.hi, 0));
        }
        else
        {
            g.DrawLine(faceLine, At(alongMin, 0), At(alongMax, 0));
        }

        // Advance line.
        double advance = design.Input.Advance;
        if (advance > 0.05 && advance < maxDepth + 0.001)
        {
            using Pen adv = new(pal.Accent, 1f) { DashStyle = DashStyle.DashDot };
            PointF a1 = At(alongMin, advance), a2 = At(alongMax, advance);
            g.DrawLine(adv, a1, a2);
            string label = $"Advance {advance:F1} m";
            Size ls = TextRenderer.MeasureText(label, small, Size.Empty, TextFormatFlags.NoPadding);
            Rectangle labelRect = horizontal
                ? new Rectangle(plot.Right - ls.Width - 4, (int)a1.Y - ls.Height - 1, ls.Width, ls.Height)
                : new Rectangle((int)a1.X - ls.Width - 3, plot.Top + 1, ls.Width, ls.Height);
            TextRenderer.DrawText(g, label, small, labelRect, pal.Accent, TextFormatFlags.Left | TextFormatFlags.NoPadding);
        }
        TextRenderer.DrawText(g, "FACE", small,
            horizontal ? new Rectangle(rect.Left + 4, (int)MapDepth(0) - 6, 28, 11) : new Rectangle(plot.Left - 2, plot.Bottom + 3, 30, 11),
            pal.Muted, TextFormatFlags.Left | TextFormatFlags.NoPadding);

        // Depth scale: 0, 1, 2, 3 m ticks only.
        double tickStep = maxDepth > 8 ? 2.0 : 1.0;
        for (double d = tickStep; d <= maxDepth + 0.001; d += tickStep)
        {
            if (horizontal)
            {
                float y = MapDepth(d);
                g.DrawLine(thin, plot.Left - 7, y, plot.Left - 2, y);
                TextRenderer.DrawText(g, $"{d:0}", small, new Rectangle(rect.Left + 4, (int)y - 6, plot.Left - 10 - rect.Left, 11), pal.Muted, TextFormatFlags.Right | TextFormatFlags.NoPadding);
            }
            else
            {
                float x = MapDepth(d);
                g.DrawLine(thin, x, plot.Bottom + 2, x, plot.Bottom + 7);
                TextRenderer.DrawText(g, $"{d:0} m", small, new Rectangle((int)x - 14, plot.Bottom + 8, 28, 11), pal.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            }
        }
        if (horizontal)
            TextRenderer.DrawText(g, "m", small, new Rectangle(rect.Left + 4, plot.Top - 14, plot.Left - 10 - rect.Left, 11), pal.Muted, TextFormatFlags.Right | TextFormatFlags.NoPadding);

        if (slice.Count == 0)
        {
            TextRenderer.DrawText(g, horizontal
                    ? "No holes cross this plane. Drag the H-H line on the face."
                    : "No holes cross this plane. Drag the V-V line on the face.",
                small, new Rectangle(plot.Left + 8, plot.Top + 10, plot.Width - 16, 30), pal.Muted, TextFormatFlags.Left | TextFormatFlags.WordBreak);
            return;
        }

        // Holes: collar to bottom; charged length heavy from the bottom, stemming thin and dashed above it.
        List<Rectangle> placed = [];
        bool showIds = slice.Count <= (horizontal ? Math.Max(8, plot.Width / 22) : Math.Max(8, plot.Height / 14));
        Rectangle plotClip = Rectangle.Inflate(plot, 12, 12);
        foreach (BlastHole hole in slice)
        {
            double depth = hole.BottomAdvance > 0 ? hole.BottomAdvance : hole.Length;
            if (depth <= 0) continue;
            double alongCollar = horizontal ? hole.X : hole.Y;
            double alongToe = hole.BottomAdvance > 0 ? (horizontal ? hole.BottomX : hole.BottomY) : alongCollar;
            PointF collar = At(alongCollar, 0), toe = At(alongToe, depth);
            Color color = pal.Adjust(GroupColor(hole.Group));

            if (hole.IsEmpty)
            {
                using Pen emptyPen = new(Color.FromArgb(200, color), 1.2f) { DashStyle = DashStyle.Dot };
                g.DrawLine(emptyPen, collar, toe);
            }
            else
            {
                double charged = Math.Clamp(hole.BottomChargeLength + hole.ColumnChargeLength, 0, hole.Length > 0 ? hole.Length : depth);
                double chargedFraction = hole.Length > 0 ? charged / hole.Length : 0;
                PointF stemEnd = new(toe.X + (collar.X - toe.X) * (float)chargedFraction, toe.Y + (collar.Y - toe.Y) * (float)chargedFraction);
                if (chargedFraction < 0.999)
                {
                    using Pen stemPen = new(Color.FromArgb(190, pal.IsDark ? pal.Muted : Darken(color, 0.1)), 1f) { DashStyle = DashStyle.Dash };
                    g.DrawLine(stemPen, collar, stemEnd);
                }
                if (chargedFraction > 0.001)
                {
                    using Pen chargePen = new(color, 3f) { StartCap = LineCap.Flat, EndCap = LineCap.Flat };
                    g.DrawLine(chargePen, stemEnd, toe);
                }
            }
            using Brush collarDot = new SolidBrush(color);
            g.FillEllipse(collarDot, collar.X - 2.5f, collar.Y - 2.5f, 5, 5);

            if (!showIds) continue;
            Size ts = TextRenderer.MeasureText(hole.HoleId, small, Size.Empty, TextFormatFlags.NoPadding);
            Rectangle idRect = horizontal
                ? new Rectangle((int)toe.X - ts.Width / 2, (int)toe.Y + 3, ts.Width, ts.Height)
                : new Rectangle((int)toe.X + 4, (int)toe.Y - ts.Height / 2, ts.Width, ts.Height);
            if (!plotClip.Contains(idRect) && !rect.Contains(idRect)) continue;
            if (placed.Any(p => p.IntersectsWith(Rectangle.Inflate(idRect, 2, 1)))) continue;
            placed.Add(idRect);
            TextRenderer.DrawText(g, hole.HoleId, small, idRect, pal.Text, TextFormatFlags.Left | TextFormatFlags.NoPadding);
        }
    }

    /// <summary>Extreme crossings of the tunnel outline with the plane: X values for H-H (a Y cut), Y values for V-V (an X cut).</summary>
    private static (double Low, double High)? ProfileCrossings(TunnelSectionProfile profile, bool horizontal, double cut)
    {
        IReadOnlyList<ProfilePoint> pts = profile.SampledBoundary;
        if (pts.Count < 3) return null;
        double lo = double.MaxValue, hi = double.MinValue;
        for (int i = 0; i < pts.Count; i++)
        {
            ProfilePoint a = pts[i], b = pts[(i + 1) % pts.Count];
            double a1 = horizontal ? a.Y : a.X, b1 = horizontal ? b.Y : b.X;
            double a2 = horizontal ? a.X : a.Y, b2 = horizontal ? b.X : b.Y;
            if ((a1 - cut) * (b1 - cut) > 0 || Math.Abs(b1 - a1) < 1e-9) continue;
            double v = a2 + (b2 - a2) * ((cut - a1) / (b1 - a1));
            lo = Math.Min(lo, v);
            hi = Math.Max(hi, v);
        }
        return lo <= hi ? (lo, hi) : null;
    }
}
