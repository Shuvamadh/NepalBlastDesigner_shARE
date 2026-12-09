using NepalBlastDesigner.Core;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Engine.Geometry;
using System.Drawing.Drawing2D;

namespace NepalBlastDesigner.UI;

internal static class ProfileThumbnailRenderer
{
    public static Bitmap RenderProfile(DesignInput input, Size size)
    {
        Bitmap bitmap = CreateCanvas(size);
        using Graphics graphics = Graphics.FromImage(bitmap);
        Prepare(graphics);

        TunnelSectionProfile profile = TunnelSectionCatalog.Build(input);
        RectangleF plot = new(16, 12, Math.Max(20, size.Width - 32), Math.Max(20, size.Height - 38));
        Bounds bounds = Bounds.From(profile.SampledBoundary);
        Func<ProfilePoint, PointF> map = p => Map(p.X, p.Y, bounds, plot);

        DrawGrid(graphics, plot);
        DrawCenterLines(graphics, plot, bounds);
        DrawBoundary(graphics, profile.SampledBoundary, map, 2.0f);
        DrawProfileDimensions(graphics, plot, profile);
        DrawCaption(graphics, TunnelSectionCatalog.DisplayName(input.GeometryType), 8, size.Height - 18);
        return bitmap;
    }

    public static Bitmap RenderCutTemplate(BlastDesign design, Size size)
    {
        Bitmap bitmap = CreateCanvas(size);
        using Graphics graphics = Graphics.FromImage(bitmap);
        Prepare(graphics);

        RectangleF front = new(10, 12, Math.Max(30, size.Width * 0.52f - 16), Math.Max(30, size.Height - 28));
        RectangleF side = new(front.Right + 10, 12, Math.Max(30, size.Width - front.Right - 20), Math.Max(30, size.Height - 28));
        TunnelSectionProfile profile = TunnelSectionCatalog.Build(design.Input);
        Bounds faceBounds = Bounds.From(profile.SampledBoundary);
        Func<ProfilePoint, PointF> faceMap = p => Map(p.X, p.Y, faceBounds, front);

        DrawGrid(graphics, front);
        DrawBoundary(graphics, profile.SampledBoundary, faceMap, 1.5f);
        DrawCenterLines(graphics, front, faceBounds);

        IReadOnlyList<BlastHole> templateHoles = CutTemplateHoles(design);
        foreach (BlastHole hole in templateHoles.OrderBy(h => h.Group).ThenBy(h => h.HoleId, StringComparer.OrdinalIgnoreCase))
        {
            PointF p = Map(hole.X, hole.Y, faceBounds, front);
            DrawHoleSymbol(graphics, p, hole);
        }
        DrawCaption(graphics, "Front", front.Left, front.Bottom - 14);

        DrawSidePreview(graphics, side, templateHoles, design.Input.Advance);
        DrawCaption(graphics, "Side", side.Left, side.Bottom - 14);
        return bitmap;
    }

    public static int CountCutTemplateHoles(BlastDesign design) => CutTemplateHoles(design).Count;

    public static bool HasInk(Bitmap bitmap)
    {
        Color background = UiPalette.Panel;
        for (int y = 0; y < bitmap.Height; y += Math.Max(1, bitmap.Height / 24))
        {
            for (int x = 0; x < bitmap.Width; x += Math.Max(1, bitmap.Width / 24))
            {
                Color c = bitmap.GetPixel(x, y);
                if (Math.Abs(c.R - background.R) + Math.Abs(c.G - background.G) + Math.Abs(c.B - background.B) > 24)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static IReadOnlyList<BlastHole> CutTemplateHoles(BlastDesign design) =>
        [.. design.Pattern.Holes.Where(h => h.Group is HoleGroupType.Cut or HoleGroupType.Empty or HoleGroupType.Auxiliary)];

    private static Bitmap CreateCanvas(Size size)
    {
        Size safe = new(Math.Max(80, size.Width), Math.Max(60, size.Height));
        Bitmap bitmap = new(safe.Width, safe.Height);
        using Graphics graphics = Graphics.FromImage(bitmap);
        graphics.Clear(UiPalette.Panel);
        return bitmap;
    }

    private static void Prepare(Graphics graphics)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
    }

    private static void DrawBoundary(Graphics graphics, IReadOnlyList<ProfilePoint> points, Func<ProfilePoint, PointF> map, float width)
    {
        if (points.Count < 2) return;
        using Pen pen = new(UiPalette.Text, width);
        PointF[] mapped = [.. points.Select(map)];
        graphics.DrawLines(pen, mapped);
    }

    private static void DrawGrid(Graphics graphics, RectangleF plot)
    {
        using Pen grid = new(UiPalette.GridLine, 1);
        for (int i = 1; i < 4; i++)
        {
            float x = plot.Left + plot.Width * i / 4f;
            float y = plot.Top + plot.Height * i / 4f;
            graphics.DrawLine(grid, x, plot.Top, x, plot.Bottom);
            graphics.DrawLine(grid, plot.Left, y, plot.Right, y);
        }
        using Pen border = new(UiPalette.Border, 1);
        graphics.DrawRectangle(border, Rectangle.Round(plot));
    }

    private static void DrawCenterLines(Graphics graphics, RectangleF plot, Bounds bounds)
    {
        using Pen pen = new(UiPalette.MutedText, 1) { DashStyle = DashStyle.Dash };
        if (bounds.MinX <= 0 && bounds.MaxX >= 0)
        {
            float x = Map(0, bounds.MinY, bounds, plot).X;
            graphics.DrawLine(pen, x, plot.Top, x, plot.Bottom);
        }
        if (bounds.MinY <= 0 && bounds.MaxY >= 0)
        {
            float y = Map(bounds.MinX, 0, bounds, plot).Y;
            graphics.DrawLine(pen, plot.Left, y, plot.Right, y);
        }
    }

    private static void DrawProfileDimensions(Graphics graphics, RectangleF plot, TunnelSectionProfile profile)
    {
        using Font font = new("Segoe UI", 7.0f);
        using Brush brush = new SolidBrush(UiPalette.MutedText);
        string text = $"{profile.Width:0.##} m x {profile.Height:0.##} m";
        SizeF size = graphics.MeasureString(text, font);
        graphics.DrawString(text, font, brush, plot.Right - size.Width, plot.Top + 2);
    }

    private static void DrawHoleSymbol(Graphics graphics, PointF p, BlastHole hole)
    {
        float r = hole.Group == HoleGroupType.Empty ? 4.5f : 3.5f;
        using Pen pen = new(UiPalette.Text, hole.Group == HoleGroupType.Empty ? 1.4f : 1.0f);
        using Brush brush = new SolidBrush(hole.Group == HoleGroupType.Empty ? UiPalette.Panel : UiPalette.Text);
        graphics.FillEllipse(brush, p.X - r, p.Y - r, r * 2, r * 2);
        graphics.DrawEllipse(pen, p.X - r, p.Y - r, r * 2, r * 2);
    }

    private static void DrawSidePreview(Graphics graphics, RectangleF plot, IReadOnlyList<BlastHole> holes, double advance)
    {
        DrawGrid(graphics, plot);
        using Pen facePen = new(UiPalette.Text, 1.5f);
        using Pen holePen = new(UiPalette.MutedText, 1.0f);
        graphics.DrawLine(facePen, plot.Left + 8, plot.Top + 8, plot.Left + 8, plot.Bottom - 20);
        double yMin = holes.Select(h => Math.Min(h.Y, h.BottomY)).DefaultIfEmpty(-1).Min();
        double yMax = holes.Select(h => Math.Max(h.Y, h.BottomY)).DefaultIfEmpty(1).Max();
        if (Math.Abs(yMax - yMin) < 0.1) { yMax += 0.5; yMin -= 0.5; }
        double maxDepth = Math.Max(0.5, Math.Max(advance, holes.Select(h => h.BottomAdvance).DefaultIfEmpty(advance).Max()));

        PointF sideMap(double depth, double y)
        {
            float x = (float)(plot.Left + 8 + depth / maxDepth * Math.Max(1, plot.Width - 20));
            float py = (float)(plot.Bottom - 20 - (y - yMin) / (yMax - yMin) * Math.Max(1, plot.Height - 32));
            return new PointF(x, py);
        }

        foreach (BlastHole h in holes.OrderBy(h => h.HoleId, StringComparer.OrdinalIgnoreCase))
        {
            PointF collar = sideMap(0, h.Y);
            PointF bottom = sideMap(h.BottomAdvance, h.BottomY);
            graphics.DrawLine(holePen, collar, bottom);
            DrawHoleSymbol(graphics, collar, h);
        }
    }

    private static void DrawCaption(Graphics graphics, string text, float x, float y)
    {
        using Font font = new("Segoe UI", 7.5f, FontStyle.Bold);
        using Brush brush = new SolidBrush(UiPalette.Text);
        graphics.DrawString(text, font, brush, x, y);
    }

    private static PointF Map(double x, double y, Bounds bounds, RectangleF plot)
    {
        double spanX = Math.Max(0.1, bounds.MaxX - bounds.MinX);
        double spanY = Math.Max(0.1, bounds.MaxY - bounds.MinY);
        double scale = Math.Min(plot.Width / spanX, plot.Height / spanY) * 0.86;
        double cx = (bounds.MinX + bounds.MaxX) / 2.0;
        double cy = (bounds.MinY + bounds.MaxY) / 2.0;
        float px = (float)(plot.Left + plot.Width / 2.0 + (x - cx) * scale);
        float py = (float)(plot.Top + plot.Height / 2.0 - (y - cy) * scale);
        return new PointF(px, py);
    }

    private readonly record struct Bounds(double MinX, double MaxX, double MinY, double MaxY)
    {
        public static Bounds From(IReadOnlyList<ProfilePoint> points) => points.Count == 0
            ? new Bounds(-1, 1, -1, 1)
            : new Bounds(points.Min(p => p.X), points.Max(p => p.X), points.Min(p => p.Y), points.Max(p => p.Y));
    }
}
