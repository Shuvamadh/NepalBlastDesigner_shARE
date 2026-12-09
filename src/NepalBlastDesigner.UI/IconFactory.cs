using System.Collections.Concurrent;
using System.Drawing.Drawing2D;

namespace NepalBlastDesigner.UI;

internal enum IconId
{
    NewProject,
    Open,
    Save,
    SaveAs,
    Import,
    Recent,
    ProjectInformation,
    Preferences,
    Exit,
    Print,
    Undo,
    Redo,
    DisplayOptions,
    ZoomFit,
    ZoomIn,
    ZoomOut,
    RoundSheet,
    ProjectSummary,
    ProjectSettings,
    StandardProfile,
    EditDimensions,
    Line,
    Arc,
    Circle,
    AreaCalculation,
    Advance,
    ContourQuality,
    RockClass,
    QLogging,
    Rmr,
    RockType,
    Groundwater,
    RockProperties,
    CutMethod,
    CutTemplate,
    HoleDiameter,
    Relief,
    MaxDepth,
    Lookout,
    Equipment,
    AddHole,
    HolesOnLine,
    EditHole,
    DeleteHole,
    ZoneTable,
    ExplosiveLibrary,
    SiteInventory,
    ZoneChargingTable,
    ContourMode,
    ChargeColours,
    ColumnSketches,
    DetonatorStock,
    DetonatorSystem,
    MaxChargeDelay,
    PpvPresets,
    FiringSimulation,
    Step,
    DelayLabels,
    SequenceLines,
    Mono,
    Compute,
    CalculationNote,
    Passport,
    ExportPdf,
    ExportDxf,
    CsvSet,
    Schedules,
    MethodTrace,
    Warnings,
    PredictedOutcomes,
    FieldResults,
    VibrationRegression,
    Learning,
    Documentation,
    MethodReferences,
    About,
    ReportProblem
}

internal static class IconFactory
{
    private static readonly ConcurrentDictionary<(IconId Id, int Size), Bitmap> Cache = new();

    public static Bitmap Get(IconId id, int size)
    {
        int safeSize = Math.Clamp(size, 12, 96);
        Bitmap cached = Cache.GetOrAdd((id, safeSize), key => Render(key.Id, key.Size));
        return (Bitmap)cached.Clone();
    }

    public static IReadOnlyList<IconId> RibbonIconIds { get; } = Enum.GetValues<IconId>();

    public static bool HasInk(Bitmap bitmap)
    {
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                if (bitmap.GetPixel(x, y).A > 12)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static Bitmap Render(IconId id, int size)
    {
        Bitmap bitmap = new(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(Color.Transparent);

        float s = size;
        float w = Math.Max(1.2f, s / 21.0f);
        using Pen ink = new(UiPalette.Text, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using Pen accent = new(UiPalette.Accent, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using Brush accentBrush = new SolidBrush(UiPalette.Accent);
        using Brush inkBrush = new SolidBrush(UiPalette.Text);

        RectangleF r = new(s * 0.18f, s * 0.16f, s * 0.64f, s * 0.68f);
        RectangleF inner = Inset(r, s * 0.14f);

        switch (id)
        {
            case IconId.NewProject:
                DrawSheet(g, ink, r); DrawPlus(g, accent, s * 0.70f, s * 0.30f, s * 0.12f); break;
            case IconId.Open:
                DrawFolder(g, ink, accent, r); break;
            case IconId.Save:
                DrawDisk(g, ink, accent, r); break;
            case IconId.SaveAs:
                DrawDisk(g, ink, accent, r); DrawPencil(g, accent, s); break;
            case IconId.Import:
                DrawSheet(g, ink, r); DrawArrow(g, accent, s * 0.50f, s * 0.72f, s * 0.50f, s * 0.38f); break;
            case IconId.Recent:
                DrawClock(g, ink, accent, r); break;
            case IconId.ProjectInformation:
                DrawCircle(g, ink, r); DrawTextGlyph(g, "i", inkBrush, s); break;
            case IconId.Preferences:
            case IconId.ProjectSettings:
                DrawGear(g, ink, accent, s); break;
            case IconId.Exit:
                DrawDoor(g, ink, r); DrawArrow(g, accent, s * 0.43f, s * 0.50f, s * 0.76f, s * 0.50f); break;
            case IconId.Print:
                DrawPrinter(g, ink, accent, r); break;
            case IconId.Undo:
                DrawArcArrow(g, ink, accent, r, false); break;
            case IconId.Redo:
                DrawArcArrow(g, ink, accent, r, true); break;
            case IconId.DisplayOptions:
                DrawSliders(g, ink, accent, s); break;
            case IconId.ZoomFit:
                DrawMagnifier(g, ink, r); DrawCorners(g, accent, inner); break;
            case IconId.ZoomIn:
                DrawMagnifier(g, ink, r); DrawPlus(g, accent, s * 0.46f, s * 0.43f, s * 0.10f); break;
            case IconId.ZoomOut:
                DrawMagnifier(g, ink, r); g.DrawLine(accent, s * 0.36f, s * 0.43f, s * 0.56f, s * 0.43f); break;
            case IconId.RoundSheet:
                DrawSheet(g, ink, r); DrawMiniGrid(g, accent, inner); break;
            case IconId.ProjectSummary:
                DrawBarChart(g, ink, accent, s); break;
            case IconId.StandardProfile:
                DrawTunnel(g, ink, accent, r); break;
            case IconId.EditDimensions:
                DrawDimension(g, ink, accent, s); break;
            case IconId.Line:
                g.DrawLine(ink, s * 0.22f, s * 0.72f, s * 0.78f, s * 0.28f); DrawNode(g, accentBrush, s * 0.22f, s * 0.72f, s); DrawNode(g, accentBrush, s * 0.78f, s * 0.28f, s); break;
            case IconId.Arc:
                g.DrawArc(ink, s * 0.18f, s * 0.22f, s * 0.64f, s * 0.64f, 200, 130); DrawNode(g, accentBrush, s * 0.28f, s * 0.70f, s); DrawNode(g, accentBrush, s * 0.74f, s * 0.38f, s); break;
            case IconId.Circle:
                DrawCircle(g, ink, r); DrawNode(g, accentBrush, s * 0.50f, s * 0.50f, s); break;
            case IconId.AreaCalculation:
                DrawPolygon(g, ink, accent, s); break;
            case IconId.Advance:
            case IconId.MaxDepth:
                DrawDrillDepth(g, ink, accent, s); break;
            case IconId.ContourQuality:
            case IconId.ContourMode:
                DrawContour(g, ink, accent, s); break;
            case IconId.RockClass:
            case IconId.RockType:
            case IconId.RockProperties:
                DrawRock(g, ink, accent, s); break;
            case IconId.QLogging:
                DrawRock(g, ink, accent, s); DrawTextGlyph(g, "Q", accentBrush, s); break;
            case IconId.Rmr:
                DrawRock(g, ink, accent, s); DrawSmallText(g, "R", accentBrush, s, 0.62f, 0.64f); break;
            case IconId.Groundwater:
                DrawDrop(g, ink, accentBrush, s); break;
            case IconId.CutMethod:
            case IconId.CutTemplate:
                DrawCutTemplate(g, ink, accent, s); break;
            case IconId.HoleDiameter:
                DrawDiameter(g, ink, accent, s); break;
            case IconId.Relief:
                DrawRelief(g, ink, accent, s); break;
            case IconId.Lookout:
                DrawLookout(g, ink, accent, s); break;
            case IconId.Equipment:
                DrawJumbo(g, ink, accent, s); break;
            case IconId.AddHole:
                DrawHole(g, ink, s); DrawPlus(g, accent, s * 0.72f, s * 0.30f, s * 0.10f); break;
            case IconId.HolesOnLine:
                DrawHolesOnLine(g, ink, accentBrush, s); break;
            case IconId.EditHole:
                DrawHole(g, ink, s); DrawPencil(g, accent, s); break;
            case IconId.DeleteHole:
                DrawHole(g, ink, s); DrawX(g, accent, s * 0.70f, s * 0.30f, s * 0.10f); break;
            case IconId.ZoneTable:
            case IconId.ZoneChargingTable:
            case IconId.Schedules:
                DrawTable(g, ink, accent, r); break;
            case IconId.ExplosiveLibrary:
            case IconId.SiteInventory:
                DrawCartridge(g, ink, accent, s); break;
            case IconId.ChargeColours:
                DrawPalette(g, ink, accentBrush, s); break;
            case IconId.ColumnSketches:
                DrawChargeColumn(g, ink, accentBrush, s); break;
            case IconId.DetonatorStock:
            case IconId.DetonatorSystem:
                DrawDetonator(g, ink, accent, s); break;
            case IconId.MaxChargeDelay:
                DrawDetonator(g, ink, accent, s); DrawSmallText(g, "kg", accentBrush, s, 0.52f, 0.70f); break;
            case IconId.PpvPresets:
            case IconId.VibrationRegression:
                DrawWave(g, ink, accent, s); break;
            case IconId.FiringSimulation:
                DrawPlay(g, ink, accentBrush, s); break;
            case IconId.Step:
                DrawStep(g, ink, accent, s); break;
            case IconId.DelayLabels:
                DrawSmallText(g, "12", inkBrush, s, 0.37f, 0.40f); DrawHole(g, accent, s); break;
            case IconId.SequenceLines:
                DrawSequence(g, ink, accentBrush, s); break;
            case IconId.Mono:
                DrawMono(g, ink, s); break;
            case IconId.Compute:
                DrawCalculator(g, ink, accent, s); break;
            case IconId.CalculationNote:
                DrawSheet(g, ink, r); DrawTextGlyph(g, "Σ", accentBrush, s); break;
            case IconId.Passport:
                DrawPassport(g, ink, accent, r); break;
            case IconId.ExportPdf:
                DrawTaggedSheet(g, ink, accentBrush, r, "PDF"); break;
            case IconId.ExportDxf:
                DrawTaggedSheet(g, ink, accentBrush, r, "DXF"); break;
            case IconId.CsvSet:
                DrawTaggedSheet(g, ink, accentBrush, r, "CSV"); break;
            case IconId.MethodTrace:
                DrawTrace(g, ink, accent, s); break;
            case IconId.Warnings:
                DrawWarning(g, ink, accent, s); break;
            case IconId.PredictedOutcomes:
                DrawTrend(g, ink, accent, s); break;
            case IconId.FieldResults:
                DrawClipboard(g, ink, accent, r); break;
            case IconId.Learning:
                DrawLearning(g, ink, accent, s); break;
            case IconId.Documentation:
            case IconId.MethodReferences:
                DrawBook(g, ink, accent, r); break;
            case IconId.ReportProblem:
                DrawCircle(g, ink, r); DrawTextGlyph(g, "!", accentBrush, s); break;
            case IconId.About:
                DrawCircle(g, ink, r); DrawTextGlyph(g, "?", accentBrush, s); break;
            default:
                DrawCircle(g, ink, r); break;
        }

        return bitmap;
    }

    private static RectangleF Inset(RectangleF r, float inset) => new(r.Left + inset, r.Top + inset, Math.Max(1, r.Width - 2 * inset), Math.Max(1, r.Height - 2 * inset));

    private static void DrawSheet(Graphics g, Pen ink, RectangleF r)
    {
        PointF[] pts =
        [
            new(r.Left, r.Top),
            new(r.Right - r.Width * 0.20f, r.Top),
            new(r.Right, r.Top + r.Height * 0.20f),
            new(r.Right, r.Bottom),
            new(r.Left, r.Bottom),
            new(r.Left, r.Top)
        ];
        g.DrawLines(ink, pts);
        g.DrawLine(ink, r.Right - r.Width * 0.20f, r.Top, r.Right - r.Width * 0.20f, r.Top + r.Height * 0.20f);
        g.DrawLine(ink, r.Right - r.Width * 0.20f, r.Top + r.Height * 0.20f, r.Right, r.Top + r.Height * 0.20f);
    }

    private static void DrawFolder(Graphics g, Pen ink, Pen accent, RectangleF r)
    {
        PointF[] points = [new(r.Left, r.Top + r.Height * 0.32f), new(r.Left + r.Width * 0.30f, r.Top + r.Height * 0.32f), new(r.Left + r.Width * 0.42f, r.Top + r.Height * 0.18f), new(r.Right, r.Top + r.Height * 0.18f), new(r.Right, r.Bottom), new(r.Left, r.Bottom), new(r.Left, r.Top + r.Height * 0.32f)];
        g.DrawLines(ink, points);
        g.DrawLine(accent, r.Left + r.Width * 0.10f, r.Top + r.Height * 0.50f, r.Right - r.Width * 0.12f, r.Top + r.Height * 0.50f);
    }

    private static void DrawDisk(Graphics g, Pen ink, Pen accent, RectangleF r)
    {
        g.DrawRectangle(ink, Rectangle.Round(r));
        g.DrawRectangle(accent, Rectangle.Round(new RectangleF(r.Left + r.Width * 0.18f, r.Top + r.Height * 0.14f, r.Width * 0.44f, r.Height * 0.22f)));
        g.DrawLine(ink, r.Left + r.Width * 0.20f, r.Bottom - r.Height * 0.22f, r.Right - r.Width * 0.20f, r.Bottom - r.Height * 0.22f);
    }

    private static void DrawPencil(Graphics g, Pen accent, float s) =>
        g.DrawLine(accent, s * 0.58f, s * 0.76f, s * 0.82f, s * 0.52f);

    private static void DrawPlus(Graphics g, Pen pen, float cx, float cy, float radius)
    {
        g.DrawLine(pen, cx - radius, cy, cx + radius, cy);
        g.DrawLine(pen, cx, cy - radius, cx, cy + radius);
    }

    private static void DrawX(Graphics g, Pen pen, float cx, float cy, float radius)
    {
        g.DrawLine(pen, cx - radius, cy - radius, cx + radius, cy + radius);
        g.DrawLine(pen, cx + radius, cy - radius, cx - radius, cy + radius);
    }

    private static void DrawArrow(Graphics g, Pen pen, float x1, float y1, float x2, float y2)
    {
        g.DrawLine(pen, x1, y1, x2, y2);
        float angle = MathF.Atan2(y2 - y1, x2 - x1);
        float len = pen.Width * 4.0f;
        g.DrawLine(pen, x2, y2, x2 - len * MathF.Cos(angle - 0.65f), y2 - len * MathF.Sin(angle - 0.65f));
        g.DrawLine(pen, x2, y2, x2 - len * MathF.Cos(angle + 0.65f), y2 - len * MathF.Sin(angle + 0.65f));
    }

    private static void DrawCircle(Graphics g, Pen ink, RectangleF r) => g.DrawEllipse(ink, r);

    private static void DrawClock(Graphics g, Pen ink, Pen accent, RectangleF r)
    {
        DrawCircle(g, ink, r);
        float cx = r.Left + r.Width / 2f;
        float cy = r.Top + r.Height / 2f;
        g.DrawLine(accent, cx, cy, cx, cy - r.Height * 0.22f);
        g.DrawLine(accent, cx, cy, cx + r.Width * 0.22f, cy + r.Height * 0.10f);
    }

    private static void DrawTextGlyph(Graphics g, string text, Brush brush, float s)
    {
        using Font font = new("Segoe UI", s * 0.42f, FontStyle.Bold, GraphicsUnit.Pixel);
        SizeF size = g.MeasureString(text, font);
        g.DrawString(text, font, brush, (s - size.Width) / 2f, (s - size.Height) / 2f);
    }

    private static void DrawSmallText(Graphics g, string text, Brush brush, float s, float x, float y)
    {
        using Font font = new("Segoe UI", s * 0.22f, FontStyle.Bold, GraphicsUnit.Pixel);
        SizeF size = g.MeasureString(text, font);
        g.DrawString(text, font, brush, s * x - size.Width / 2f, s * y - size.Height / 2f);
    }

    private static void DrawGear(Graphics g, Pen ink, Pen accent, float s)
    {
        DrawCircle(g, ink, new RectangleF(s * 0.30f, s * 0.30f, s * 0.40f, s * 0.40f));
        for (int i = 0; i < 8; i++)
        {
            double a = i * Math.PI / 4.0;
            float x1 = s * (0.50f + 0.26f * MathF.Cos((float)a));
            float y1 = s * (0.50f + 0.26f * MathF.Sin((float)a));
            float x2 = s * (0.50f + 0.36f * MathF.Cos((float)a));
            float y2 = s * (0.50f + 0.36f * MathF.Sin((float)a));
            g.DrawLine(i % 2 == 0 ? accent : ink, x1, y1, x2, y2);
        }
    }

    private static void DrawDoor(Graphics g, Pen ink, RectangleF r)
    {
        g.DrawRectangle(ink, Rectangle.Round(r));
        g.DrawEllipse(ink, r.Right - r.Width * 0.28f, r.Top + r.Height * 0.48f, r.Width * 0.06f, r.Width * 0.06f);
    }

    private static void DrawPrinter(Graphics g, Pen ink, Pen accent, RectangleF r)
    {
        g.DrawRectangle(ink, Rectangle.Round(new RectangleF(r.Left, r.Top + r.Height * 0.32f, r.Width, r.Height * 0.38f)));
        g.DrawRectangle(accent, Rectangle.Round(new RectangleF(r.Left + r.Width * 0.18f, r.Top, r.Width * 0.64f, r.Height * 0.30f)));
        g.DrawRectangle(ink, Rectangle.Round(new RectangleF(r.Left + r.Width * 0.20f, r.Top + r.Height * 0.60f, r.Width * 0.60f, r.Height * 0.32f)));
    }

    private static void DrawArcArrow(Graphics g, Pen ink, Pen accent, RectangleF r, bool right)
    {
        float start = right ? 210 : -30;
        float sweep = right ? 240 : -240;
        g.DrawArc(ink, r, start, sweep);
        DrawArrow(g, accent, right ? r.Left + r.Width * 0.28f : r.Right - r.Width * 0.28f, r.Top + r.Height * 0.30f, right ? r.Right - r.Width * 0.18f : r.Left + r.Width * 0.18f, r.Top + r.Height * 0.38f);
    }

    private static void DrawSliders(Graphics g, Pen ink, Pen accent, float s)
    {
        for (int i = 0; i < 3; i++)
        {
            float y = s * (0.30f + i * 0.20f);
            g.DrawLine(ink, s * 0.22f, y, s * 0.78f, y);
            g.DrawEllipse(accent, s * (i == 1 ? 0.58f : 0.34f) - s * 0.045f, y - s * 0.045f, s * 0.09f, s * 0.09f);
        }
    }

    private static void DrawMagnifier(Graphics g, Pen ink, RectangleF r)
    {
        RectangleF lens = new(r.Left, r.Top, r.Width * 0.60f, r.Height * 0.60f);
        g.DrawEllipse(ink, lens);
        g.DrawLine(ink, lens.Right - lens.Width * 0.05f, lens.Bottom - lens.Height * 0.05f, r.Right, r.Bottom);
    }

    private static void DrawCorners(Graphics g, Pen pen, RectangleF r)
    {
        float l = Math.Min(r.Width, r.Height) * 0.23f;
        g.DrawLine(pen, r.Left, r.Top + l, r.Left, r.Top); g.DrawLine(pen, r.Left, r.Top, r.Left + l, r.Top);
        g.DrawLine(pen, r.Right - l, r.Top, r.Right, r.Top); g.DrawLine(pen, r.Right, r.Top, r.Right, r.Top + l);
        g.DrawLine(pen, r.Right, r.Bottom - l, r.Right, r.Bottom); g.DrawLine(pen, r.Right, r.Bottom, r.Right - l, r.Bottom);
        g.DrawLine(pen, r.Left + l, r.Bottom, r.Left, r.Bottom); g.DrawLine(pen, r.Left, r.Bottom, r.Left, r.Bottom - l);
    }

    private static void DrawMiniGrid(Graphics g, Pen pen, RectangleF r)
    {
        for (int i = 1; i < 3; i++)
        {
            g.DrawLine(pen, r.Left + r.Width * i / 3f, r.Top, r.Left + r.Width * i / 3f, r.Bottom);
            g.DrawLine(pen, r.Left, r.Top + r.Height * i / 3f, r.Right, r.Top + r.Height * i / 3f);
        }
    }

    private static void DrawBarChart(Graphics g, Pen ink, Pen accent, float s)
    {
        g.DrawLine(ink, s * 0.22f, s * 0.78f, s * 0.80f, s * 0.78f);
        g.DrawLine(ink, s * 0.24f, s * 0.78f, s * 0.24f, s * 0.22f);
        for (int i = 0; i < 3; i++) g.DrawRectangle(i == 1 ? accent : ink, s * (0.34f + i * 0.14f), s * (0.62f - i * 0.10f), s * 0.08f, s * (0.16f + i * 0.10f));
    }

    private static void DrawTunnel(Graphics g, Pen ink, Pen accent, RectangleF r)
    {
        g.DrawLine(ink, r.Left + r.Width * 0.12f, r.Bottom, r.Left + r.Width * 0.12f, r.Top + r.Height * 0.52f);
        g.DrawLine(ink, r.Right - r.Width * 0.12f, r.Bottom, r.Right - r.Width * 0.12f, r.Top + r.Height * 0.52f);
        g.DrawArc(ink, r.Left + r.Width * 0.12f, r.Top, r.Width * 0.76f, r.Height * 0.86f, 180, 180);
        g.DrawLine(accent, r.Left + r.Width * 0.18f, r.Bottom, r.Right - r.Width * 0.18f, r.Bottom);
    }

    private static void DrawDimension(Graphics g, Pen ink, Pen accent, float s)
    {
        g.DrawLine(ink, s * 0.20f, s * 0.70f, s * 0.80f, s * 0.70f);
        DrawArrow(g, accent, s * 0.42f, s * 0.70f, s * 0.20f, s * 0.70f);
        DrawArrow(g, accent, s * 0.58f, s * 0.70f, s * 0.80f, s * 0.70f);
        g.DrawLine(ink, s * 0.20f, s * 0.58f, s * 0.20f, s * 0.78f);
        g.DrawLine(ink, s * 0.80f, s * 0.58f, s * 0.80f, s * 0.78f);
    }

    private static void DrawNode(Graphics g, Brush brush, float x, float y, float s) =>
        g.FillEllipse(brush, x - s * 0.035f, y - s * 0.035f, s * 0.07f, s * 0.07f);

    private static void DrawPolygon(Graphics g, Pen ink, Pen accent, float s)
    {
        PointF[] pts = [new(s * 0.28f, s * 0.70f), new(s * 0.38f, s * 0.28f), new(s * 0.72f, s * 0.38f), new(s * 0.66f, s * 0.76f), new(s * 0.28f, s * 0.70f)];
        g.DrawLines(ink, pts);
        g.DrawLine(accent, s * 0.38f, s * 0.28f, s * 0.66f, s * 0.76f);
    }

    private static void DrawDrillDepth(Graphics g, Pen ink, Pen accent, float s)
    {
        DrawTunnel(g, ink, accent, new RectangleF(s * 0.18f, s * 0.16f, s * 0.64f, s * 0.68f));
        DrawArrow(g, accent, s * 0.50f, s * 0.78f, s * 0.50f, s * 0.28f);
    }

    private static void DrawContour(Graphics g, Pen ink, Pen accent, float s)
    {
        g.DrawArc(ink, s * 0.22f, s * 0.18f, s * 0.56f, s * 0.66f, 190, 160);
        g.DrawArc(accent, s * 0.30f, s * 0.28f, s * 0.40f, s * 0.46f, 200, 140);
    }

    private static void DrawRock(Graphics g, Pen ink, Pen accent, float s)
    {
        PointF[] poly = [new(s * 0.18f, s * 0.68f), new(s * 0.34f, s * 0.28f), new(s * 0.66f, s * 0.22f), new(s * 0.82f, s * 0.60f), new(s * 0.58f, s * 0.82f), new(s * 0.18f, s * 0.68f)];
        g.DrawLines(ink, poly);
        g.DrawLine(accent, s * 0.30f, s * 0.60f, s * 0.72f, s * 0.48f);
        g.DrawLine(accent, s * 0.38f, s * 0.42f, s * 0.56f, s * 0.78f);
    }

    private static void DrawDrop(Graphics g, Pen ink, Brush accentBrush, float s)
    {
        using GraphicsPath p = new();
        p.AddBezier(s * 0.50f, s * 0.16f, s * 0.20f, s * 0.48f, s * 0.28f, s * 0.82f, s * 0.50f, s * 0.84f);
        p.AddBezier(s * 0.50f, s * 0.84f, s * 0.72f, s * 0.82f, s * 0.80f, s * 0.48f, s * 0.50f, s * 0.16f);
        g.DrawPath(ink, p);
        g.FillEllipse(accentBrush, s * 0.43f, s * 0.62f, s * 0.14f, s * 0.14f);
    }

    private static void DrawCutTemplate(Graphics g, Pen ink, Pen accent, float s)
    {
        for (int i = 0; i < 3; i++)
        {
            float a = s * (0.34f + i * 0.09f);
            float b = s * (0.32f + i * 0.09f);
            float w = s * (0.32f - i * 0.09f * 2);
            g.DrawRectangle(i == 1 ? accent : ink, a, b, w, w);
        }
        g.DrawEllipse(accent, s * 0.47f, s * 0.45f, s * 0.06f, s * 0.06f);
    }

    private static void DrawDiameter(Graphics g, Pen ink, Pen accent, float s)
    {
        g.DrawEllipse(ink, s * 0.25f, s * 0.25f, s * 0.50f, s * 0.50f);
        DrawArrow(g, accent, s * 0.30f, s * 0.70f, s * 0.70f, s * 0.30f);
    }

    private static void DrawRelief(Graphics g, Pen ink, Pen accent, float s)
    {
        g.DrawEllipse(ink, s * 0.38f, s * 0.36f, s * 0.24f, s * 0.24f);
        g.DrawEllipse(accent, s * 0.24f, s * 0.22f, s * 0.52f, s * 0.52f);
    }

    private static void DrawLookout(Graphics g, Pen ink, Pen accent, float s)
    {
        g.DrawLine(ink, s * 0.28f, s * 0.74f, s * 0.28f, s * 0.26f);
        g.DrawLine(accent, s * 0.28f, s * 0.74f, s * 0.72f, s * 0.32f);
        g.DrawArc(ink, s * 0.25f, s * 0.45f, s * 0.28f, s * 0.28f, -90, 45);
    }

    private static void DrawJumbo(Graphics g, Pen ink, Pen accent, float s)
    {
        g.DrawRectangle(ink, s * 0.18f, s * 0.56f, s * 0.36f, s * 0.18f);
        g.DrawLine(accent, s * 0.48f, s * 0.56f, s * 0.78f, s * 0.28f);
        g.DrawEllipse(ink, s * 0.22f, s * 0.72f, s * 0.12f, s * 0.12f);
        g.DrawEllipse(ink, s * 0.42f, s * 0.72f, s * 0.12f, s * 0.12f);
    }

    private static void DrawHole(Graphics g, Pen pen, float s) => g.DrawEllipse(pen, s * 0.35f, s * 0.35f, s * 0.30f, s * 0.30f);

    private static void DrawHolesOnLine(Graphics g, Pen ink, Brush accentBrush, float s)
    {
        g.DrawLine(ink, s * 0.22f, s * 0.68f, s * 0.78f, s * 0.32f);
        for (int i = 0; i < 4; i++)
        {
            float t = i / 3f;
            DrawNode(g, accentBrush, s * (0.22f + 0.56f * t), s * (0.68f - 0.36f * t), s);
        }
    }

    private static void DrawTable(Graphics g, Pen ink, Pen accent, RectangleF r)
    {
        g.DrawRectangle(ink, Rectangle.Round(r));
        for (int i = 1; i < 3; i++)
        {
            g.DrawLine(i == 1 ? accent : ink, r.Left, r.Top + r.Height * i / 3f, r.Right, r.Top + r.Height * i / 3f);
            g.DrawLine(ink, r.Left + r.Width * i / 3f, r.Top, r.Left + r.Width * i / 3f, r.Bottom);
        }
    }

    private static void DrawCartridge(Graphics g, Pen ink, Pen accent, float s)
    {
        g.DrawRectangle(ink, s * 0.28f, s * 0.30f, s * 0.44f, s * 0.40f);
        g.DrawLine(accent, s * 0.34f, s * 0.30f, s * 0.34f, s * 0.70f);
        g.DrawLine(accent, s * 0.66f, s * 0.30f, s * 0.66f, s * 0.70f);
    }

    private static void DrawPalette(Graphics g, Pen ink, Brush accentBrush, float s)
    {
        g.DrawEllipse(ink, s * 0.22f, s * 0.25f, s * 0.56f, s * 0.46f);
        g.FillEllipse(accentBrush, s * 0.35f, s * 0.38f, s * 0.10f, s * 0.10f);
        g.FillEllipse(accentBrush, s * 0.53f, s * 0.34f, s * 0.10f, s * 0.10f);
        g.DrawEllipse(ink, s * 0.58f, s * 0.54f, s * 0.08f, s * 0.08f);
    }

    private static void DrawChargeColumn(Graphics g, Pen ink, Brush accentBrush, float s)
    {
        g.DrawRectangle(ink, s * 0.42f, s * 0.18f, s * 0.16f, s * 0.64f);
        g.FillRectangle(accentBrush, s * 0.43f, s * 0.56f, s * 0.14f, s * 0.20f);
        g.FillRectangle(accentBrush, s * 0.43f, s * 0.24f, s * 0.14f, s * 0.14f);
    }

    private static void DrawDetonator(Graphics g, Pen ink, Pen accent, float s)
    {
        g.DrawEllipse(ink, s * 0.30f, s * 0.25f, s * 0.40f, s * 0.40f);
        g.DrawLine(accent, s * 0.50f, s * 0.65f, s * 0.50f, s * 0.84f);
        DrawSmallText(g, "1", ink.BrushOrFallback(), s, 0.50f, 0.45f);
    }

    private static Brush BrushOrFallback(this Pen pen) => Brushes.Black;

    private static void DrawWave(Graphics g, Pen ink, Pen accent, float s)
    {
        for (int i = 0; i < 3; i++)
        {
            g.DrawArc(i == 1 ? accent : ink, s * (0.20f + i * 0.10f), s * (0.32f - i * 0.05f), s * (0.34f + i * 0.20f), s * (0.34f + i * 0.20f), -35, 70);
        }
        DrawNode(g, new SolidBrush(UiPalette.Text), s * 0.25f, s * 0.50f, s);
    }

    private static void DrawPlay(Graphics g, Pen ink, Brush accentBrush, float s)
    {
        g.DrawEllipse(ink, s * 0.20f, s * 0.20f, s * 0.60f, s * 0.60f);
        PointF[] points = [new(s * 0.43f, s * 0.34f), new(s * 0.43f, s * 0.66f), new(s * 0.68f, s * 0.50f)];
        g.FillPolygon(accentBrush, points);
    }

    private static void DrawStep(Graphics g, Pen ink, Pen accent, float s)
    {
        g.DrawLine(ink, s * 0.24f, s * 0.30f, s * 0.24f, s * 0.70f);
        DrawArrow(g, accent, s * 0.34f, s * 0.50f, s * 0.72f, s * 0.50f);
    }

    private static void DrawSequence(Graphics g, Pen ink, Brush accentBrush, float s)
    {
        PointF[] pts = [new(s * 0.24f, s * 0.64f), new(s * 0.48f, s * 0.36f), new(s * 0.76f, s * 0.62f)];
        g.DrawLines(ink, pts);
        foreach (PointF p in pts) DrawNode(g, accentBrush, p.X, p.Y, s);
    }

    private static void DrawMono(Graphics g, Pen ink, float s)
    {
        g.DrawRectangle(ink, s * 0.24f, s * 0.24f, s * 0.52f, s * 0.52f);
        g.DrawLine(ink, s * 0.24f, s * 0.76f, s * 0.76f, s * 0.24f);
    }

    private static void DrawCalculator(Graphics g, Pen ink, Pen accent, float s)
    {
        g.DrawRectangle(ink, s * 0.28f, s * 0.18f, s * 0.44f, s * 0.64f);
        g.DrawRectangle(accent, s * 0.35f, s * 0.25f, s * 0.30f, s * 0.14f);
        for (int row = 0; row < 3; row++)
            for (int col = 0; col < 3; col++)
                g.DrawEllipse(ink, s * (0.36f + col * 0.11f), s * (0.48f + row * 0.10f), s * 0.035f, s * 0.035f);
    }

    private static void DrawPassport(Graphics g, Pen ink, Pen accent, RectangleF r)
    {
        g.DrawRectangle(ink, Rectangle.Round(r));
        g.DrawLine(accent, r.Left + r.Width * 0.20f, r.Top, r.Left + r.Width * 0.20f, r.Bottom);
        g.DrawLine(ink, r.Left + r.Width * 0.34f, r.Top + r.Height * 0.28f, r.Right - r.Width * 0.12f, r.Top + r.Height * 0.28f);
        g.DrawLine(ink, r.Left + r.Width * 0.34f, r.Top + r.Height * 0.48f, r.Right - r.Width * 0.12f, r.Top + r.Height * 0.48f);
    }

    private static void DrawTaggedSheet(Graphics g, Pen ink, Brush accentBrush, RectangleF r, string tag)
    {
        DrawSheet(g, ink, r);
        DrawSmallText(g, tag, accentBrush, r.Width + r.Left + r.Top, 0.50f, 0.60f);
    }

    private static void DrawTrace(Graphics g, Pen ink, Pen accent, float s)
    {
        for (int i = 0; i < 4; i++) g.DrawLine(i == 1 ? accent : ink, s * 0.25f, s * (0.28f + i * 0.14f), s * 0.75f, s * (0.28f + i * 0.14f));
    }

    private static void DrawWarning(Graphics g, Pen ink, Pen accent, float s)
    {
        PointF[] tri = [new(s * 0.50f, s * 0.18f), new(s * 0.82f, s * 0.78f), new(s * 0.18f, s * 0.78f), new(s * 0.50f, s * 0.18f)];
        g.DrawLines(ink, tri);
        g.DrawLine(accent, s * 0.50f, s * 0.38f, s * 0.50f, s * 0.58f);
        g.DrawEllipse(accent, s * 0.48f, s * 0.66f, s * 0.04f, s * 0.04f);
    }

    private static void DrawTrend(Graphics g, Pen ink, Pen accent, float s)
    {
        g.DrawLine(ink, s * 0.22f, s * 0.78f, s * 0.80f, s * 0.78f);
        g.DrawLine(ink, s * 0.24f, s * 0.78f, s * 0.24f, s * 0.22f);
        PointF[] points = [new(s * 0.28f, s * 0.66f), new(s * 0.44f, s * 0.58f), new(s * 0.58f, s * 0.40f), new(s * 0.76f, s * 0.32f)];
        g.DrawLines(accent, points);
    }

    private static void DrawClipboard(Graphics g, Pen ink, Pen accent, RectangleF r)
    {
        g.DrawRectangle(ink, Rectangle.Round(r));
        g.DrawRectangle(accent, Rectangle.Round(new RectangleF(r.Left + r.Width * 0.32f, r.Top - r.Height * 0.04f, r.Width * 0.36f, r.Height * 0.16f)));
        g.DrawLine(ink, r.Left + r.Width * 0.20f, r.Top + r.Height * 0.35f, r.Right - r.Width * 0.18f, r.Top + r.Height * 0.35f);
        g.DrawLine(ink, r.Left + r.Width * 0.20f, r.Top + r.Height * 0.55f, r.Right - r.Width * 0.18f, r.Top + r.Height * 0.55f);
    }

    private static void DrawLearning(Graphics g, Pen ink, Pen accent, float s)
    {
        DrawCircle(g, ink, new RectangleF(s * 0.30f, s * 0.18f, s * 0.40f, s * 0.30f));
        g.DrawLine(accent, s * 0.50f, s * 0.48f, s * 0.50f, s * 0.76f);
        g.DrawLine(ink, s * 0.50f, s * 0.62f, s * 0.32f, s * 0.78f);
        g.DrawLine(ink, s * 0.50f, s * 0.62f, s * 0.68f, s * 0.78f);
    }

    private static void DrawBook(Graphics g, Pen ink, Pen accent, RectangleF r)
    {
        g.DrawRectangle(ink, Rectangle.Round(r));
        g.DrawLine(accent, r.Left + r.Width * 0.50f, r.Top, r.Left + r.Width * 0.50f, r.Bottom);
        g.DrawLine(ink, r.Left + r.Width * 0.12f, r.Top + r.Height * 0.28f, r.Left + r.Width * 0.40f, r.Top + r.Height * 0.28f);
        g.DrawLine(ink, r.Right - r.Width * 0.12f, r.Top + r.Height * 0.42f, r.Left + r.Width * 0.60f, r.Top + r.Height * 0.42f);
    }
}
