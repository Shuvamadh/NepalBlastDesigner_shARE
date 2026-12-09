using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Export;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.UI;

/// <summary>
/// Fixed-region V4 engineering sheet used by the Output Page. This control deliberately
/// does not share the interactive CAD canvas furniture: every region has a deterministic
/// paper-space rectangle so the printed composition cannot overlap as the face size changes.
/// </summary>
internal sealed class OutputSheetControl : Control
{
    private static readonly Color[] DelayPalette =
    [
        Color.FromArgb(0, 114, 178), Color.FromArgb(213, 94, 0), Color.FromArgb(0, 158, 115),
        Color.FromArgb(204, 121, 167), Color.FromArgb(230, 159, 0), Color.FromArgb(86, 180, 233),
        Color.FromArgb(120, 94, 190), Color.FromArgb(0, 128, 128), Color.FromArgb(180, 80, 80),
        Color.FromArgb(84, 130, 53), Color.FromArgb(65, 105, 170), Color.FromArgb(166, 118, 29),
        Color.FromArgb(110, 90, 140), Color.FromArgb(30, 140, 110), Color.FromArgb(190, 100, 20),
        Color.FromArgb(70, 120, 175), Color.FromArgb(155, 75, 125), Color.FromArgb(90, 130, 70),
        Color.FromArgb(160, 85, 45), Color.FromArgb(55, 135, 145), Color.FromArgb(135, 95, 165),
        Color.FromArgb(180, 120, 35), Color.FromArgb(40, 105, 155), Color.FromArgb(145, 75, 75),
        Color.FromArgb(70, 135, 90), Color.FromArgb(100, 100, 100)
    ];

    /// <summary>Fixed A3-landscape logical canvas (sqrt(2) aspect, matches 420x297 mm). Every
    /// region rectangle, font size, and dimension placement is computed against THIS constant
    /// rectangle only - never against the control's or bitmap's actual pixel size - so the
    /// composition cannot reflow with zoom, window resize, or export resolution (V6 S7 fix).</summary>
    private const int LayoutWidth = 2400;
    private const int LayoutHeight = 1697;
    private static readonly Rectangle LayoutBounds = new(0, 0, LayoutWidth, LayoutHeight);

    private BlastDesign? _design;
    private bool _monochrome;
    private readonly List<string> _dimensionLabels = [];
    private float _viewZoom = 1f;
    private PointF _viewPan = PointF.Empty;
    private bool _isPanning;
    private Point _lastPanPoint;
    private Bitmap? _cachedSheet;

    private void InvalidateSheet()
    {
        _cachedSheet?.Dispose();
        _cachedSheet = null;
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _cachedSheet?.Dispose();
        base.Dispose(disposing);
    }

    public OutputSheetControl()
    {
        DoubleBuffered = true;
        BackColor = Color.FromArgb(222, 226, 230);
        Dock = DockStyle.Fill;
        MinimumSize = new Size(640, 420);
    }

    public bool Monochrome
    {
        get => _monochrome;
        set { _monochrome = value; InvalidateSheet(); }
    }

    public IReadOnlyList<string> DimensionLabels => _dimensionLabels;

    public void LoadDesign(BlastDesign design)
    {
        _design = design;
        InvalidateSheet();
    }

    /// <summary>Renders the sheet in one graphics pass, independent of WinForms paint clipping.
    /// The composition is always laid out on the fixed <see cref="LayoutBounds"/> canvas, then
    /// resampled to the requested pixel size - so screen/bitmap/PDF output share one identical
    /// composition, differing only in final raster resolution (V6 S7 fix).</summary>
    public Bitmap RenderBitmap(Size size)
    {
        Bitmap bitmap = new(size.Width, size.Height, PixelFormat.Format24bppRgb);
        using Graphics graphics = Graphics.FromImage(bitmap);
        graphics.Clear(BackColor);
        if (size.Width == LayoutWidth && size.Height == LayoutHeight)
        {
            DrawSheet(graphics);
        }
        else
        {
            using Bitmap layout = new(LayoutWidth, LayoutHeight, PixelFormat.Format24bppRgb);
            using (Graphics layoutGraphics = Graphics.FromImage(layout))
            {
                layoutGraphics.Clear(BackColor);
                DrawSheet(layoutGraphics);
            }
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(layout, new Rectangle(Point.Empty, size));
        }
        return bitmap;
    }

    /// <summary>Deterministic hash of every region rectangle in the fixed layout - depends only
    /// on <see cref="LayoutBounds"/> (a compile-time constant), never on control size, zoom, or
    /// pan. Used by the geometry-hash smoke to assert the composition cannot reflow.</summary>
    internal static string ComputeLayoutGeometryHash()
    {
        SheetRegions regions = ComputeRegions();
        string signature = string.Join("|", regions.Paper, regions.Pattern, regions.Legend,
            regions.Cut, regions.Section, regions.Details, regions.Title);
        byte[] hash = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(signature));
        return Convert.ToHexString(hash);
    }

    /// <summary>Writes the exact A3 landscape sheet composition shown in Pattern &amp; Delays.</summary>
    public void SavePdf(string path)
    {
        const int pixelWidth = 2400;
        const int pixelHeight = 1697;
        using Bitmap bitmap = RenderBitmap(new Size(pixelWidth, pixelHeight));
        using MemoryStream jpeg = new();
        ImageCodecInfo encoder = ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Jpeg.Guid);
        using EncoderParameters options = new(1);
        options.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 94L);
        bitmap.Save(jpeg, encoder, options);
        WriteImagePdf(path, jpeg.ToArray(), pixelWidth, pixelHeight);
    }

    /// <summary>Uniform scale that fits the fixed <see cref="LayoutBounds"/> canvas inside the
    /// control's current viewport, before zoom is applied. The control size affects only this
    /// viewport-fit factor - never the layout composition itself (V6 S7 fix).</summary>
    private float ViewportFit()
    {
        if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return 1f;
        return Math.Min(ClientSize.Width / (float)LayoutWidth, ClientSize.Height / (float)LayoutHeight);
    }

    private PointF ViewportOffset(float fit) => new(
        (ClientSize.Width - LayoutWidth * fit) / 2f,
        (ClientSize.Height - LayoutHeight * fit) / 2f);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        // UI-29: TextRenderer (GDI) ignores Graphics.ScaleTransform, so drawing the sheet
        // straight into a scaled screen Graphics left every label at layout size and position
        // while the lines shrank - labels scattered over and beside the paper. The preview now
        // renders the sheet once at layout resolution (the same path as the PDF) and scales
        // that image.
        _cachedSheet ??= RenderBitmap(new Size(LayoutWidth, LayoutHeight));
        float fit = ViewportFit();
        PointF offset = ViewportOffset(fit);
        float zoom = fit * _viewZoom;
        e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        e.Graphics.DrawImage(_cachedSheet, new RectangleF(offset.X + _viewPan.X, offset.Y + _viewPan.Y,
            LayoutWidth * zoom, LayoutHeight * zoom));
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        float oldZoom = _viewZoom;
        _viewZoom = Math.Clamp(_viewZoom * (e.Delta > 0 ? 1.12f : 1f / 1.12f), 0.65f, 4f);
        if (Math.Abs(_viewZoom - oldZoom) < 0.001f) return;
        PointF offset = ViewportOffset(ViewportFit());
        float ex = e.X - offset.X, ey = e.Y - offset.Y;
        _viewPan = new PointF(ex - (ex - _viewPan.X) * (_viewZoom / oldZoom),
            ey - (ey - _viewPan.Y) * (_viewZoom / oldZoom));
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Middle) return;
        _isPanning = true;
        _lastPanPoint = e.Location;
        Cursor = Cursors.SizeAll;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_isPanning) return;
        _viewPan = new PointF(_viewPan.X + e.X - _lastPanPoint.X, _viewPan.Y + e.Y - _lastPanPoint.Y);
        _lastPanPoint = e.Location;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Middle) return;
        _isPanning = false;
        Cursor = Cursors.Default;
    }

    private readonly record struct SheetRegions(Rectangle Paper, Rectangle Pattern, Rectangle Legend,
        Rectangle Cut, Rectangle Section, Rectangle Details, Rectangle Title);

    /// <summary>Computes every region rectangle from <see cref="LayoutBounds"/> alone - a fixed
    /// constant, so this is deterministic regardless of control size, zoom, or export
    /// resolution. This is the ONE place region geometry is computed (V6 S7 fix).</summary>
    private static SheetRegions ComputeRegions()
    {
        Rectangle paper = FitPaper(LayoutBounds, 420.0 / 297.0);
        const float marginFraction = 0.012f;
        int margin = Math.Max(7, (int)(paper.Width * marginFraction));
        Rectangle content = Rectangle.Inflate(paper, -margin, -margin);
        int titleHeight = Math.Max(36, (int)(content.Height * 0.105));
        int bodyHeight = content.Height - titleHeight;
        int leftWidth = (int)(content.Width * 0.665);
        int patternHeight = (int)(bodyHeight * 0.70);
        int legendHeight = (int)(patternHeight * 0.56);

        Rectangle pattern = new(content.Left, content.Top, leftWidth, patternHeight);
        Rectangle legend = new(pattern.Right, content.Top, content.Width - leftWidth, legendHeight);
        Rectangle cut = new(pattern.Right, legend.Bottom, content.Width - leftWidth, patternHeight - legendHeight);
        Rectangle section = new(content.Left, pattern.Bottom, leftWidth, bodyHeight - patternHeight);
        Rectangle details = new(pattern.Right, pattern.Bottom, content.Width - leftWidth, bodyHeight - patternHeight);
        Rectangle title = new(content.Left, content.Top + bodyHeight, content.Width, titleHeight);
        return new SheetRegions(paper, pattern, legend, cut, section, details, title);
    }

    private void DrawSheet(Graphics graphics)
    {
        _dimensionLabels.Clear();
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        if (_design is null)
        {
            TextRenderer.DrawText(graphics, "Compute a design to compose the Output Page.", Font,
                LayoutBounds, Color.Gray, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        SheetRegions regions = ComputeRegions();
        Rectangle paper = regions.Paper;
        using Brush shadow = new SolidBrush(Color.FromArgb(45, 70, 75, 80));
        Rectangle shadowBox = paper;
        shadowBox.Offset(4, 5);
        graphics.FillRectangle(shadow, shadowBox);
        graphics.FillRectangle(Brushes.White, paper);
        using Pen border = new(Color.FromArgb(45, 55, 65), 1.2f);
        graphics.DrawRectangle(border, paper);

        DrawRegion(graphics, regions.Pattern, "TYPICAL BLASTING PATTERN", DrawPattern);
        DrawRegion(graphics, regions.Legend, "LEGEND / DELAY / EXPLOSIVE TABLE", DrawLegend);
        DrawRegion(graphics, regions.Cut, "CUT HOLE DETAIL", DrawCutDetail);
        DrawRegion(graphics, regions.Section, "BLASTING PROFILE AT SECTION A-A", DrawSection);
        DrawRegion(graphics, regions.Details, "DETAILS OF PATTERN / SECTION", DrawDetails);
        DrawTitle(graphics, regions.Title);
        OutputStampPainter.DrawWatermark(graphics, paper, OutputStamp.Watermark(_design));
    }

    private static Rectangle FitPaper(Rectangle client, double aspect)
    {
        Rectangle available = Rectangle.Inflate(client, -10, -10);
        int width = available.Width;
        int height = (int)Math.Round(width / aspect);
        if (height > available.Height)
        {
            height = available.Height;
            width = (int)Math.Round(height * aspect);
        }
        return new Rectangle(available.Left + (available.Width - width) / 2,
            available.Top + (available.Height - height) / 2, width, height);
    }

    private void DrawRegion(Graphics graphics, Rectangle box, string heading, Action<Graphics, Rectangle> body)
    {
        using Pen pen = new(Color.FromArgb(105, 120, 135), 0.9f);
        graphics.DrawRectangle(pen, box);
        int headerHeight = Math.Clamp(box.Height / 9, 14, 22);
        Rectangle header = new(box.Left, box.Top, box.Width, headerHeight);
        using Brush headerBrush = new SolidBrush(Color.FromArgb(239, 243, 247));
        graphics.FillRectangle(headerBrush, header);
        graphics.DrawLine(pen, box.Left, header.Bottom, box.Right, header.Bottom);
        using Font font = new("Segoe UI", Math.Clamp(box.Width / 135f, 6.5f, 9f), FontStyle.Bold);
        TextRenderer.DrawText(graphics, heading, font, Rectangle.Inflate(header, -5, 0), Color.FromArgb(26, 48, 70),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        body(graphics, Rectangle.FromLTRB(box.Left + 4, header.Bottom + 3, box.Right - 4, box.Bottom - 4));
    }

    private void DrawPattern(Graphics graphics, Rectangle area)
    {
        BlastDesign design = _design!;
        TunnelSectionProfile profile = TunnelSectionCatalog.Build(design.Input);
        IReadOnlyList<ProfilePoint> boundary = profile.SampledBoundary;
        if (boundary.Count < 3) return;
        (double minX, double minY, double maxX, double maxY) = ProfileBounds(boundary);
        double spanX = Math.Max(0.1, maxX - minX);
        double spanY = Math.Max(0.1, maxY - minY);
        double scale = Math.Min(area.Width / spanX, area.Height / spanY) * 0.82;
        double cx = (minX + maxX) / 2.0;
        double cy = (minY + maxY) / 2.0;
        PointF Map(double x, double y) => new(
            (float)(area.Left + area.Width / 2.0 + (x - cx) * scale),
            (float)(area.Top + area.Height / 2.0 - (y - cy) * scale));

        using Pen outline = new(Color.Black, 1.5f);
        PointF[] points = boundary.Select(p => Map(p.X, p.Y)).ToArray();
        graphics.DrawLines(outline, points);
        if (points[0] != points[^1]) graphics.DrawLine(outline, points[^1], points[0]);

        using Pen axis = new(Color.FromArgb(75, 120, 155), 0.7f) { DashStyle = DashStyle.Dash };
        PointF v1 = Map(0, minY), v2 = Map(0, maxY);
        graphics.DrawLine(axis, v1, v2);

        DrawZoneRuns(graphics, design, Map);
        int holeCount = design.Pattern.Holes.Count;
        float radius = Math.Clamp(area.Width / (holeCount > 120 ? 235f : 205f), 1.8f, 3.8f);
        float labelSize = holeCount > 120 ? 5.2f : holeCount > 80 ? 5.6f : Math.Clamp(area.Width / 155f, 5.8f, 7.5f);
        using Font labelFont = new("Segoe UI", labelSize, FontStyle.Bold);
        List<(BlastHole Hole, PointF Point)> mapped = design.Pattern.Holes.Select(h => (h, Map(h.X, h.Y))).ToList();
        List<Rectangle> occupied = mapped.Select(item => Rectangle.Round(new RectangleF(
            item.Point.X - radius - 1, item.Point.Y - radius - 1, radius * 2 + 2, radius * 2 + 2))).ToList();
        foreach ((BlastHole hole, PointF point) in mapped)
        {
            Color color = hole.IsEmpty ? Color.FromArgb(0, 130, 180) : DelayColor(hole);
            using Pen holePen = new(color, 1.2f);
            using Brush holeBrush = new SolidBrush(hole.IsEmpty ? Color.White : color);
            if (hole.Group == HoleGroupType.Lifter)
            {
                graphics.FillRectangle(holeBrush, point.X - radius, point.Y - radius, radius * 2, radius * 2);
                graphics.DrawRectangle(holePen, point.X - radius, point.Y - radius, radius * 2, radius * 2);
            }
            else
            {
                graphics.FillEllipse(holeBrush, point.X - radius, point.Y - radius, radius * 2, radius * 2);
                graphics.DrawEllipse(holePen, point.X - radius, point.Y - radius, radius * 2, radius * 2);
            }
            string label = hole.IsEmpty ? "E" : string.IsNullOrWhiteSpace(hole.DetonatorLabel) ? hole.DelayNumber.ToString() : hole.DetonatorLabel;
            Size labelExtent = TextRenderer.MeasureText(graphics, label, labelFont, Size.Empty, TextFormatFlags.NoPadding);
            Rectangle labelBox = PlaceLabel(area, point, radius, labelExtent, occupied);
            using Brush labelBackground = new SolidBrush(Color.FromArgb(225, Color.White));
            graphics.FillRectangle(labelBackground, Rectangle.Inflate(labelBox, 1, 0));
            TextRenderer.DrawText(graphics, label, labelFont, labelBox, color,
                TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            occupied.Add(Rectangle.Inflate(labelBox, 1, 1));
        }

        DrawDimensions(graphics, area, minX, minY, maxX, maxY, Map);
    }

    private void DrawZoneRuns(Graphics graphics, BlastDesign design, Func<double, double, PointF> map)
    {
        using Pen run = new(Color.FromArgb(105, 125, 140), 0.55f) { DashStyle = DashStyle.Dot };
        foreach (IGrouping<(HoleGroupType Group, int Delay), BlastHole> group in design.Pattern.Holes
                     .Where(h => !h.IsEmpty && h.Group is HoleGroupType.Cut or HoleGroupType.Auxiliary or HoleGroupType.Contour)
                     .GroupBy(h => (h.Group, h.DelayNumber)))
        {
            double cx = group.Average(h => h.X);
            double cy = group.Average(h => h.Y);
            List<BlastHole> holes = group.OrderBy(h => Math.Atan2(h.Y - cy, h.X - cx)).ToList();
            if (holes.Count < 2) continue;
            for (int index = 1; index < holes.Count; index++)
                graphics.DrawLine(run, map(holes[index - 1].X, holes[index - 1].Y), map(holes[index].X, holes[index].Y));
            if (group.Key.Group is HoleGroupType.Cut or HoleGroupType.Auxiliary && holes.Count > 2)
                graphics.DrawLine(run, map(holes[^1].X, holes[^1].Y), map(holes[0].X, holes[0].Y));
        }
    }

    private void DrawDimensions(Graphics graphics, Rectangle area, double minX, double minY, double maxX, double maxY,
        Func<double, double, PointF> map)
    {
        using Font font = new("Segoe UI", 6.5f, FontStyle.Bold);
        PointF lowerLeft = map(minX, minY), lowerRight = map(maxX, minY), upperRight = map(maxX, maxY);
        string width = $"{(maxX - minX) * 1000:F0}";
        string height = $"{(maxY - minY) * 1000:F0}";
        DimensionRenderer.DrawLinear(graphics, lowerLeft, lowerRight, 15f, width, font);
        DimensionRenderer.DrawLinear(graphics, lowerRight, upperRight, -15f, height, font);
        _dimensionLabels.AddRange([width, height]);

        DrawRingBurdenChain(graphics, map, font);
        DrawTypicalSpacingDimensions(graphics, map, font);
    }

    private void DrawRingBurdenChain(Graphics graphics, Func<double, double, PointF> map, Font font)
    {
        BlastDesign design = _design!;
        List<double> levels = design.Pattern.Holes
            .Where(h => h.Group == HoleGroupType.Contour || h.ProductionRingIndex >= 0)
            .GroupBy(h => h.Group == HoleGroupType.Contour ? -1 : h.ProductionRingIndex)
            .Select(g => g.Max(h => h.Y))
            .OrderByDescending(y => y)
            .ToList();
        BlastHole? topCut = design.Pattern.Holes
            .Where(h => h.Group is HoleGroupType.Cut or HoleGroupType.Empty)
            .OrderByDescending(h => h.Y)
            .FirstOrDefault();
        if (topCut is not null) levels.Add(topCut.Y);
        levels = levels.DistinctBy(y => Math.Round(y, 2)).OrderByDescending(y => y).ToList();
        if (levels.Count < 2) return;

        float xOffset = 20f;
        for (int index = 1; index < levels.Count; index++)
        {
            PointF upper = map(0, levels[index - 1]);
            PointF lower = map(0, levels[index]);
            string label = $"{Math.Abs(levels[index - 1] - levels[index]) * 1000:F0}";
            DimensionRenderer.DrawLinear(graphics, upper, lower, xOffset, label, font);
            _dimensionLabels.Add(label);
        }
    }

    private void DrawTypicalSpacingDimensions(Graphics graphics, Func<double, double, PointF> map, Font font)
    {
        BlastDesign design = _design!;
        List<BlastHole> contour = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Contour)
            .OrderByDescending(h => h.Y).ThenBy(h => h.X).Take(5).OrderBy(h => h.X).ToList();
        if (contour.Count >= 2)
        {
            (BlastHole A, BlastHole B) pair = contour.Zip(contour.Skip(1), (a, b) => (A: a, B: b))
                .OrderBy(p => Math.Abs((p.A.X + p.B.X) / 2.0)).First();
            string label = $"S = {Distance(pair.A, pair.B) * 1000:F0} TYP";
            DimensionRenderer.DrawLinear(graphics, map(pair.A.X, pair.A.Y), map(pair.B.X, pair.B.Y), -11f, label, font);
            _dimensionLabels.Add(label);
        }

        List<BlastHole> lifters = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Lifter).OrderBy(h => h.X).ToList();
        if (lifters.Count >= 2)
        {
            int middle = Math.Max(0, lifters.Count / 2 - 1);
            BlastHole a = lifters[middle];
            BlastHole b = lifters[Math.Min(lifters.Count - 1, middle + 1)];
            string label = $"LIFTER S = {Distance(a, b) * 1000:F0} TYP";
            DimensionRenderer.DrawLinear(graphics, map(a.X, a.Y), map(b.X, b.Y), 11f, label, font);
            _dimensionLabels.Add(label);
        }

        List<BlastHole> cut = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut && !h.IsEmpty)
            .OrderBy(h => h.Y).ThenBy(h => h.X).ToList();
        if (cut.Count >= 2)
        {
            (BlastHole A, BlastHole B) pair = cut.Zip(cut.Skip(1), (a, b) => (A: a, B: b))
                .OrderBy(p => Distance(p.A, p.B)).First();
            string label = $"S(CUT) = {Distance(pair.A, pair.B) * 1000:F0} TYP";
            DimensionRenderer.DrawLinear(graphics, map(pair.A.X, pair.A.Y), map(pair.B.X, pair.B.Y), 13f, label, font);
            _dimensionLabels.Add(label);
        }

        List<BlastHole> stoping = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Stoping).ToList();
        if (stoping.Count >= 2)
        {
            List<IGrouping<int, BlastHole>> rings = stoping.GroupBy(h => h.ProductionRingIndex).Where(g => g.Count() >= 2).ToList();
            List<BlastHole> ring = (rings.Count > 0 ? rings.OrderByDescending(g => g.Count()).First() : stoping.GroupBy(_ => 0).First())
                .ToList();
            // A ring closes on itself, so X-sorted neighbours can sit on opposite sides of it;
            // use the closest true pair of holes on the ring instead.
            (BlastHole A, BlastHole B) pair = ring.SelectMany((a, i) => ring.Skip(i + 1).Select(b => (A: a, B: b)))
                .OrderBy(p => Distance(p.A, p.B)).First();
            string label = $"S(STOPE) = {Distance(pair.A, pair.B) * 1000:F0} TYP";
            DimensionRenderer.DrawLinear(graphics, map(pair.A.X, pair.A.Y), map(pair.B.X, pair.B.Y), -13f, label, font);
            _dimensionLabels.Add(label);
        }

        DrawLifterBurden(graphics, design, map, font);
    }

    /// <summary>Burden from the lifter row to the nearest row immediately above it (stoping/
    /// auxiliary), since <see cref="BlastHole.ProductionRingIndex"/> only covers stoping holes
    /// and <see cref="DrawRingBurdenChain"/> therefore never reaches the lifters.</summary>
    private void DrawLifterBurden(Graphics graphics, BlastDesign design, Func<double, double, PointF> map, Font font)
    {
        List<BlastHole> lifters = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Lifter).ToList();
        if (lifters.Count == 0) return;
        double lifterY = lifters.Average(h => h.Y);
        BlastHole? nextRow = design.Pattern.Holes
            .Where(h => !h.IsEmpty && h.Group is HoleGroupType.Stoping or HoleGroupType.Auxiliary && h.Y > lifterY)
            .OrderBy(h => h.Y).FirstOrDefault();
        if (nextRow is null) return;
        double burden = nextRow.Y - lifterY;
        if (burden < 0.05) return;
        string label = $"B(LIFTER) = {burden * 1000:F0}";
        PointF lower = map(0, lifterY);
        PointF upper = map(0, nextRow.Y);
        DimensionRenderer.DrawLinear(graphics, upper, lower, -26f, label, font);
        _dimensionLabels.Add(label);
    }

    private void DrawLegend(Graphics graphics, Rectangle area)
    {
        BlastDesign design = _design!;
        using Font font = new("Segoe UI", Math.Clamp(area.Width / 57f, 5.6f, 7.2f));
        using Font bold = new(font, FontStyle.Bold);
        string[] headings = ["Delay", "ms", "Holes", "kg", "Detonator"];
        float[] widths = [0.16f, 0.17f, 0.15f, 0.17f, 0.35f];
        int rowHeight = Math.Max(12, Math.Min(18, area.Height / 12));
        DrawTableRow(graphics, area.Left, area.Top, area.Width, rowHeight, headings, widths, bold, true, null);
        int y = area.Top + rowHeight;
        foreach (IGrouping<double, BlastHole> delay in design.Pattern.Holes.Where(h => !h.IsEmpty)
                     .GroupBy(h => h.DelayTimeMs).OrderBy(g => g.Key))
        {
            if (y + rowHeight * 3 > area.Bottom) break;
            BlastHole sample = delay.First();
            string[] cells =
            [
                string.IsNullOrWhiteSpace(sample.DetonatorLabel) ? sample.DelayNumber.ToString() : sample.DetonatorLabel,
                delay.Key.ToString("0"), delay.Count().ToString(), delay.Sum(h => h.ChargeKg).ToString("0.00"),
                design.Input.DetonatorSystem.ToString()
            ];
            DrawTableRow(graphics, area.Left, y, area.Width, rowHeight, cells, widths, font, false, DelayColor(sample));
            y += rowHeight;
        }
        if (y + rowHeight <= area.Bottom)
        {
            string system = design.Input.DetonatorSystem == DetonatorSystem.NonElectric
                ? "Numbers = MS; Roman numerals = LP"
                : "Delay labels follow the selected detonator stock";
            string explosive = $"{design.Input.ExplosiveSnapshot.ProductName}; {design.Input.ExplosiveSnapshot.CartridgeDiameter:0.#} mm; " +
                               $"{design.Input.ExplosiveSnapshot.Density:0} kg/m3";
            TextRenderer.DrawText(graphics, system + Environment.NewLine + explosive, font,
                new Rectangle(area.Left, y + 2, area.Width, Math.Max(rowHeight * 2, area.Bottom - y - 2)),
                Color.FromArgb(55, 65, 75), TextFormatFlags.Left | TextFormatFlags.WordBreak);
        }
    }

    private static void DrawTableRow(Graphics graphics, int x, int y, int width, int height, string[] cells,
        float[] widths, Font font, bool heading, Color? swatch)
    {
        using Pen pen = new(Color.FromArgb(170, 180, 190), 0.6f);
        if (heading)
        {
            using Brush fill = new SolidBrush(Color.FromArgb(231, 237, 242));
            graphics.FillRectangle(fill, x, y, width, height);
        }
        int current = x;
        for (int index = 0; index < cells.Length; index++)
        {
            int cellWidth = index == cells.Length - 1 ? x + width - current : (int)Math.Round(width * widths[index]);
            Rectangle cell = new(current, y, cellWidth, height);
            graphics.DrawRectangle(pen, cell);
            int textLeft = cell.Left + 2;
            if (index == 0 && swatch.HasValue)
            {
                using Brush brush = new SolidBrush(swatch.Value);
                graphics.FillRectangle(brush, cell.Left + 2, cell.Top + height / 2 - 3, 6, 6);
                textLeft += 8;
            }
            TextRenderer.DrawText(graphics, cells[index], font,
                new Rectangle(textLeft, cell.Top, cell.Right - textLeft - 1, cell.Height), Color.FromArgb(35, 45, 55),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            current += cellWidth;
        }
    }

    private void DrawCutDetail(Graphics graphics, Rectangle area)
    {
        List<BlastHole> holes = [.. _design!.Pattern.Holes.Where(h => h.Group is HoleGroupType.Cut or HoleGroupType.Empty)];
        if (holes.Count == 0) return;
        double minX = holes.Min(h => h.X), maxX = holes.Max(h => h.X);
        double minY = holes.Min(h => h.Y), maxY = holes.Max(h => h.Y);
        double scale = Math.Min(area.Width / Math.Max(0.25, maxX - minX), area.Height / Math.Max(0.25, maxY - minY)) * 0.72;
        double cx = (minX + maxX) / 2.0, cy = (minY + maxY) / 2.0;
        PointF Map(BlastHole h) => new((float)(area.Left + area.Width / 2.0 + (h.X - cx) * scale),
            (float)(area.Top + area.Height / 2.0 - (h.Y - cy) * scale));
        using Font font = new("Segoe UI", 5.8f, FontStyle.Bold);
        List<(BlastHole Hole, PointF Point)> mapped = holes.Select(h => (h, Map(h))).ToList();
        foreach ((BlastHole hole, PointF point) in mapped)
        {
            Color color = hole.IsEmpty ? Color.FromArgb(0, 130, 180) : DelayColor(hole);
            using Pen pen = new(color, 1.2f);
            using Brush brush = new SolidBrush(hole.IsEmpty ? Color.White : color);
            graphics.FillEllipse(brush, point.X - 3, point.Y - 3, 6, 6);
            graphics.DrawEllipse(pen, point.X - 3, point.Y - 3, 6, 6);
            if (hole.IsEmpty)
                TextRenderer.DrawText(graphics, "E", font, new Rectangle((int)point.X - 5, (int)point.Y - 13, 10, 9), color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
        }
        BlastHole? cut = holes.FirstOrDefault(h => !h.IsEmpty);
        BlastHole? relief = holes.Where(h => h.IsEmpty).OrderBy(h => cut is null ? 0 : Distance(h, cut)).FirstOrDefault();
        if (cut is null) return;
        if (relief is null)
        {
            BlastHole left = holes.Where(h => !h.IsEmpty).OrderBy(h => h.X).First();
            BlastHole right = holes.Where(h => !h.IsEmpty).OrderByDescending(h => h.X).First();
            string spreadLabel = $"V COLLAR = {Math.Abs(right.X - left.X) * 1000:F0}";
            DimensionRenderer.DrawLinear(graphics, Map(left), Map(right), 11f, spreadLabel, font);
            _dimensionLabels.Add(spreadLabel);
            string angleLabel = $"α = {Math.Abs(left.Angle):0.#}°; L = {left.Length * 1000:F0}";
            PointF feature = Map(left);
            PointF elbow = new(area.Left + 8, area.Bottom - 18);
            DimensionRenderer.DrawLeader(graphics, feature, elbow, new PointF(elbow.X + 8, elbow.Y), angleLabel, font);
            _dimensionLabels.Add(angleLabel);
            return;
        }
        PointF p1 = Map(cut), p2 = Map(relief);
        double burden = Distance(cut, relief) * 1000.0;
        string burdenLabel = $"B1 = {burden:F0}";
        DimensionRenderer.DrawLinear(graphics, p1, p2, 10f, burdenLabel, font);
        _dimensionLabels.Add(burdenLabel);

        string reliefLabel = $"RELIEF Ø {_design.Input.EmptyHoleDiameter:0}";
        DimensionRenderer.DrawLeader(graphics, p2,
            new PointF(area.Left + 7, area.Top + 11),
            new PointF(area.Left + 17, area.Top + 11), reliefLabel, font);
        _dimensionLabels.Add(reliefLabel);

        List<BlastHole> firstSquare = holes.Where(h => !h.IsEmpty && h.DelayNumber == cut.DelayNumber).OrderBy(h => h.X).ToList();
        if (firstSquare.Count >= 2)
        {
            BlastHole left = firstSquare.First();
            BlastHole right = firstSquare.Last();
            string sideLabel = $"CUT SIDE = {Distance(left, right) * 1000:F0}";
            PointF feature = new((Map(left).X + Map(right).X) / 2f, (Map(left).Y + Map(right).Y) / 2f);
            PointF elbow = new(area.Left + 7, area.Bottom - 12);
            DimensionRenderer.DrawLeader(graphics, feature, elbow, new PointF(elbow.X + 8, elbow.Y), sideLabel, font);
            _dimensionLabels.Add(sideLabel);
        }
    }

    private void DrawSection(Graphics graphics, Rectangle area)
    {
        BlastDesign design = _design!;
        List<BlastHole> holes = design.Pattern.Holes.OrderBy(h => h.X).ToList();
        if (holes.Count == 0) return;
        double minX = holes.Min(h => h.X), maxX = holes.Max(h => h.X);
        double maxDepth = Math.Max(0.5, holes.Max(h => h.BottomAdvance > 0 ? h.BottomAdvance : h.Length));
        int plotLeft = area.Left + 28, plotRight = area.Right - 8, plotTop = area.Top + 4, plotBottom = area.Bottom - 17;
        double scaleX = (plotRight - plotLeft) / Math.Max(0.1, maxX - minX);
        using Pen datum = new(Color.FromArgb(95, 110, 125), 0.7f) { DashStyle = DashStyle.Dot };
        graphics.DrawLine(datum, plotLeft, plotTop, plotRight, plotTop);
        graphics.DrawLine(datum, plotLeft, plotBottom, plotRight, plotBottom);
        List<BlastHole> representative = RepresentativeSectionHoles(holes, 36);
        foreach (BlastHole hole in representative)
        {
            int x1 = plotLeft + (int)Math.Round((hole.X - minX) * scaleX);
            int x2 = plotLeft + (int)Math.Round((hole.BottomX - minX) * scaleX);
            int y2 = plotTop + (int)Math.Round((hole.BottomAdvance > 0 ? hole.BottomAdvance : hole.Length) / maxDepth * (plotBottom - plotTop));
            Color color = hole.IsEmpty ? Color.FromArgb(0, 130, 180) : DelayColor(hole);
            using Pen pen = new(color, hole.IsEmpty ? 0.7f : 1f) { DashStyle = hole.IsEmpty ? DashStyle.Dot : DashStyle.Solid };
            graphics.DrawLine(pen, x1, plotTop, Math.Clamp(x2, plotLeft, plotRight), Math.Clamp(y2, plotTop, plotBottom));
        }
        using Font font = new("Segoe UI", 6f);
        TextRenderer.DrawText(graphics, "0 m", font, new Point(area.Left + 2, plotTop - 4), Color.FromArgb(65, 75, 85));
        TextRenderer.DrawText(graphics, $"{maxDepth:0.0} m", font, new Point(area.Left + 2, plotBottom - 7), Color.FromArgb(65, 75, 85));
        TextRenderer.DrawText(graphics, $"Representative traces: {representative.Count} of {holes.Count}", font,
            new Rectangle(plotLeft + 4, plotTop + 2, Math.Max(80, plotRight - plotLeft - 8), 12),
            Color.FromArgb(65, 75, 85), TextFormatFlags.Right | TextFormatFlags.NoPadding);
        DrawScale(graphics, plotLeft, plotRight, area.Bottom - 13, minX, maxX, font);

        BlastHole? dimensionHole = representative
            .Where(h => h.Group == HoleGroupType.Contour && h.X >= 0)
            .OrderByDescending(h => h.X)
            .FirstOrDefault() ?? representative.FirstOrDefault(h => !h.IsEmpty);
        if (dimensionHole is not null)
        {
            PointF collar = new(plotLeft + (float)((dimensionHole.X - minX) * scaleX), plotTop);
            PointF bottom = new(plotLeft + (float)((dimensionHole.BottomX - minX) * scaleX),
                plotTop + (float)((dimensionHole.BottomAdvance > 0 ? dimensionHole.BottomAdvance : dimensionHole.Length) / maxDepth * (plotBottom - plotTop)));
            string lengthLabel = $"L = {dimensionHole.Length * 1000:F0}";
            DimensionRenderer.DrawLinear(graphics, collar, bottom, dimensionHole.X >= 0 ? -9f : 9f, lengthLabel, font);
            _dimensionLabels.Add(lengthLabel);
            string lookoutLabel = $"γ = {Math.Abs(dimensionHole.Angle):0.#}°";
            PointF elbow = new(collar.X + (dimensionHole.X >= 0 ? -20 : 20), collar.Y + 15);
            DimensionRenderer.DrawLeader(graphics, collar, elbow, new PointF(elbow.X + 8, elbow.Y), lookoutLabel, font);
            _dimensionLabels.Add(lookoutLabel);
        }

        string advanceLabel = $"ADVANCE = {design.Input.Advance * 1000:F0}";
        DimensionRenderer.DrawLinear(graphics, new PointF(plotRight - 24, plotTop), new PointF(plotRight - 24, plotBottom), 10f, advanceLabel, font);
        _dimensionLabels.Add(advanceLabel);
    }

    private static void DrawScale(Graphics graphics, int left, int right, int y, double minX, double maxX, Font font)
    {
        using Pen pen = new(Color.FromArgb(70, 85, 100), 0.7f);
        graphics.DrawLine(pen, left, y, right, y);
        for (int index = 0; index <= 4; index++)
        {
            int x = left + (right - left) * index / 4;
            double value = minX + (maxX - minX) * index / 4.0;
            graphics.DrawLine(pen, x, y - 3, x, y + 3);
            TextRenderer.DrawText(graphics, value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), font, new Rectangle(x - 18, y + 1, 36, 11),
                Color.FromArgb(65, 75, 85), TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
        }
        TextRenderer.DrawText(graphics, "X (m)", font, new Rectangle(right - 32, y - 12, 32, 11),
            Color.FromArgb(65, 75, 85), TextFormatFlags.Right | TextFormatFlags.NoPadding);
    }

    private void DrawDetails(Graphics graphics, Rectangle area)
    {
        BlastDesign d = _design!;
        int charged = d.Pattern.Holes.Count(h => !h.IsEmpty);
        (string Name, string Value)[] rows =
        [
            ("Total / empty / charged holes", $"{d.TotalHoles} / {d.Pattern.Holes.Count(h => h.IsEmpty)} / {charged}"),
            ("Detonators", charged.ToString()),
            ("Drilling", $"{d.TotalDrillingMetres:0.0} m"),
            ("Explosive", $"{d.TotalExplosiveKg:0.0} kg"),
            ("Section / pull", $"{d.FaceArea:0.0} m2 / {d.Input.Advance:0.00} m"),
            ("Volume / specific charge", $"{d.ExcavationVolume:0.0} m3 / {d.SpecificCharge:0.00} kg/m3")
        ];
        using Font font = new("Segoe UI", Math.Clamp(area.Width / 65f, 5.8f, 7.4f));
        using Font bold = new(font, FontStyle.Bold);
        int rowHeight = Math.Max(12, area.Height / rows.Length);
        int y = area.Top;
        foreach ((string name, string value) in rows)
        {
            Rectangle row = new(area.Left, y, area.Width, Math.Min(rowHeight, area.Bottom - y));
            TextRenderer.DrawText(graphics, name, font, new Rectangle(row.Left + 2, row.Top, row.Width * 3 / 5, row.Height),
                Color.FromArgb(55, 65, 75), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(graphics, value, bold, new Rectangle(row.Left + row.Width * 3 / 5, row.Top, row.Width * 2 / 5 - 2, row.Height),
                Color.FromArgb(25, 40, 55), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            y += rowHeight;
            if (y >= area.Bottom) break;
        }
    }

    private void DrawTitle(Graphics graphics, Rectangle box)
    {
        BlastDesign design = _design!;
        DesignInput input = design.Input;
        using Pen pen = new(Color.FromArgb(80, 95, 110), 0.9f);
        graphics.DrawRectangle(pen, box);
        int noteHeight = Math.Max(20, box.Height * 2 / 5);
        Rectangle main = new(box.Left, box.Top, box.Width, box.Height - noteHeight);
        Rectangle note = new(box.Left, main.Bottom, box.Width, noteHeight);
        graphics.DrawLine(pen, note.Left, note.Top, note.Right, note.Top);
        float[] fractions = [0.20f, 0.14f, 0.11f, 0.13f, 0.10f, 0.08f, 0.12f, 0.12f];
        (string Heading, string Value)[] cells =
        [
            ("PROJECT / TUNNEL", $"{input.ProjectName} / {input.TunnelName}"),
            ("CHAINAGE", input.Chainage),
            ("ROCK CLASS", $"Class {Roman(input.RockMassQualityClass)}"),
            ("METHOD", design.CutMethodUsed == CutMethod.Wedge ? "V-cut / Swedish-Langefors" : design.CutMethodUsed == CutMethod.SmallReliefParallel ? "Parallel cut, same-size relief holes" : "Parallel / NTNU"),
            ("DATE", design.ComputedAt.ToString("yyyy-MM-dd")),
            ("SCALE", $"1:{ComputeSheetScale(input)} (A3)"),
            ("DRAWN / CHECKED", $"{input.PreparedBy} / {input.CheckedBy}"),
            ("APPROVED", DesignApproval.ApproverText(design))
        ];
        int x = box.Left;
        using Font heading = new("Segoe UI", Math.Clamp(main.Height / 6f, 5.5f, 7f));
        using Font value = new("Segoe UI", Math.Clamp(main.Height / 4.6f, 6.5f, 8.5f), FontStyle.Bold);
        for (int index = 0; index < cells.Length; index++)
        {
            int width = index == cells.Length - 1 ? main.Right - x : (int)Math.Round(main.Width * fractions[index]);
            Rectangle cell = new(x, main.Top, width, main.Height);
            if (index > 0) graphics.DrawLine(pen, cell.Left, cell.Top, cell.Left, cell.Bottom);
            DrawFittedText(graphics, cells[index].Heading,
                new Rectangle(cell.Left + 3, cell.Top + 2, cell.Width - 6, cell.Height / 2),
                Color.FromArgb(85, 100, 115), heading.Size, 5f, FontStyle.Regular);
            DrawFittedText(graphics, cells[index].Value,
                new Rectangle(cell.Left + 3, cell.Top + cell.Height / 2 - 2, cell.Width - 6, cell.Height / 2),
                Color.FromArgb(20, 35, 50), value.Size, 5.5f, FontStyle.Bold);
            x += width;
        }
        string[] lines =
        [
            $"{OutputStamp.StatusLine(design)}  |  {OutputStamp.ProgramLine}  |  {OutputStamp.LibraryLine}  |  Dimensions in mm unless noted, face-local coordinates",
            OutputStamp.DisclaimerLine
        ];
        for (int index = 0; index < lines.Length; index++)
        {
            Rectangle row = new(note.Left + 4, note.Top + index * note.Height / 2, note.Width - 8, note.Height / 2);
            DrawFittedText(graphics, lines[index], row, Color.FromArgb(45, 58, 70), Math.Clamp(row.Height * 0.6f, 5.2f, 7f), 4f, FontStyle.Bold);
        }
    }

    private static int ComputeSheetScale(DesignInput input)
    {
        double required = Math.Max(input.Width / 0.250, input.Height / 0.170);
        int[] standards = [10, 20, 25, 50, 75, 100, 125, 150, 200, 250, 500];
        return standards.FirstOrDefault(scale => scale >= required, standards[^1]);
    }

    private static Rectangle PlaceLabel(Rectangle bounds, PointF point, float radius, Size extent, IReadOnlyList<Rectangle> occupied)
    {
        int width = Math.Max(8, extent.Width);
        int height = Math.Max(8, extent.Height);
        int gap = (int)Math.Ceiling(radius + 2);
        Rectangle[] candidates =
        [
            new((int)point.X + gap, (int)point.Y - height - 1, width, height),
            new((int)point.X + gap, (int)point.Y + 1, width, height),
            new((int)point.X - gap - width, (int)point.Y - height - 1, width, height),
            new((int)point.X - gap - width, (int)point.Y + 1, width, height),
            new((int)point.X - width / 2, (int)point.Y - gap - height, width, height),
            new((int)point.X - width / 2, (int)point.Y + gap, width, height)
        ];

        Rectangle best = ClampTo(candidates[0], bounds);
        int bestScore = int.MaxValue;
        foreach (Rectangle candidate in candidates)
        {
            Rectangle clamped = ClampTo(candidate, bounds);
            int score = occupied.Sum(existing => IntersectionArea(clamped, existing));
            if (score == 0) return clamped;
            if (score >= bestScore) continue;
            best = clamped;
            bestScore = score;
        }
        return best;
    }

    private static Rectangle ClampTo(Rectangle rectangle, Rectangle bounds)
    {
        int x = Math.Clamp(rectangle.X, bounds.Left, Math.Max(bounds.Left, bounds.Right - rectangle.Width));
        int y = Math.Clamp(rectangle.Y, bounds.Top, Math.Max(bounds.Top, bounds.Bottom - rectangle.Height));
        return new Rectangle(x, y, rectangle.Width, rectangle.Height);
    }

    private static int IntersectionArea(Rectangle first, Rectangle second)
    {
        Rectangle intersection = Rectangle.Intersect(first, second);
        return intersection.Width * intersection.Height;
    }

    private static List<BlastHole> RepresentativeSectionHoles(IReadOnlyList<BlastHole> holes, int maximum)
    {
        if (holes.Count <= maximum) return holes.OrderBy(h => h.X).ToList();
        List<BlastHole> result = [];
        foreach (IGrouping<HoleGroupType, BlastHole> group in holes.GroupBy(h => h.Group).OrderBy(g => g.Key))
        {
            List<BlastHole> ordered = group.OrderBy(h => h.X).ToList();
            int take = Math.Max(2, (int)Math.Round(maximum * ordered.Count / (double)holes.Count));
            take = Math.Min(take, ordered.Count);
            if (take == 1)
            {
                result.Add(ordered[0]);
                continue;
            }
            for (int index = 0; index < take; index++)
            {
                int source = (int)Math.Round(index * (ordered.Count - 1) / (double)(take - 1));
                if (!result.Contains(ordered[source])) result.Add(ordered[source]);
            }
        }
        return result.OrderBy(h => h.X).ToList();
    }

    private static void DrawFittedText(Graphics graphics, string text, Rectangle bounds, Color color,
        float preferredSize, float minimumSize, FontStyle style)
    {
        float size = preferredSize;
        while (size > minimumSize)
        {
            using Font probe = new("Segoe UI", size, style);
            if (TextRenderer.MeasureText(graphics, text, probe, bounds.Size,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width <= bounds.Width)
            {
                TextRenderer.DrawText(graphics, text, probe, bounds, color,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                return;
            }
            size -= 0.5f;
        }
        using Font fallback = new("Segoe UI", minimumSize, style);
        TextRenderer.DrawText(graphics, text, fallback, bounds, color,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
    }

    private Color DelayColor(BlastHole hole)
    {
        if (_monochrome) return Color.Black;
        int index = Math.Max(0, hole.DetonatorIntervalNumber > 0 ? hole.DetonatorIntervalNumber - 1 : hole.DelayNumber - 1);
        return DelayPalette[index % DelayPalette.Length];
    }

    private static void WriteImagePdf(string path, byte[] jpeg, int pixelWidth, int pixelHeight)
    {
        const double pageWidth = 1190.55; // A3 landscape points
        const double pageHeight = 841.89;
        byte[] content = Encoding.ASCII.GetBytes($"q\n{pageWidth:0.##} 0 0 {pageHeight:0.##} 0 0 cm\n/Im0 Do\nQ\n");
        List<byte[]> objects =
        [
            Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages 2 0 R >>"),
            Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            Encoding.ASCII.GetBytes($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {pageWidth:0.##} {pageHeight:0.##}] /Resources << /XObject << /Im0 4 0 R >> >> /Contents 5 0 R >>"),
            BuildStreamObject($"/Type /XObject /Subtype /Image /Width {pixelWidth} /Height {pixelHeight} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode", jpeg),
            BuildStreamObject("", content)
        ];

        using FileStream stream = File.Create(path);
        WriteAscii(stream, "%PDF-1.4\n");
        List<long> offsets = [0];
        for (int index = 0; index < objects.Count; index++)
        {
            offsets.Add(stream.Position);
            WriteAscii(stream, $"{index + 1} 0 obj\n");
            stream.Write(objects[index]);
            WriteAscii(stream, "\nendobj\n");
        }
        long xref = stream.Position;
        WriteAscii(stream, $"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (long offset in offsets.Skip(1)) WriteAscii(stream, $"{offset:0000000000} 00000 n \n");
        WriteAscii(stream, $"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
    }

    private static byte[] BuildStreamObject(string dictionary, byte[] data)
    {
        using MemoryStream stream = new();
        WriteAscii(stream, $"<< {dictionary} /Length {data.Length} >>\nstream\n");
        stream.Write(data);
        WriteAscii(stream, "\nendstream");
        return stream.ToArray();
    }

    private static void WriteAscii(Stream stream, string text)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(text);
        stream.Write(bytes);
    }

    private static (double MinX, double MinY, double MaxX, double MaxY) ProfileBounds(IReadOnlyList<ProfilePoint> points) =>
        (points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y));

    private static double Distance(BlastHole first, BlastHole second) =>
        Math.Sqrt(Math.Pow(first.X - second.X, 2) + Math.Pow(first.Y - second.Y, 2));

    private static string Roman(int value) => value switch
    {
        1 => "I", 2 => "II", 3 => "III", 4 => "IV", 5 => "V", 6 => "VI", _ => "-"
    };
}
