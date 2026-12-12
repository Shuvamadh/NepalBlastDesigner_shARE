using System.Collections.Concurrent;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Text.Json;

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
    ReportProblem,
    SectionView
}

/// <summary>Colour tone an icon is rendered for: on a normal light surface, on an accent-filled surface, or on a dark theme.</summary>
internal enum IconTone { Normal, OnAccent, Dark }

internal static class IconFactory
{
    private const string ResourceName = "icons.json";
    private const float Grid = 24f;
    private const float StrokeUnits = 1.5f;
    private const float KnockoutUnits = 4.5f;

    private static readonly ConcurrentDictionary<(IconId Id, int Size, IconTone Tone), Bitmap> Cache = new();
    private static readonly Lazy<IReadOnlyDictionary<IconId, IconShape[]>> Shapes = new(LoadShapes);

    /// <summary>
    /// Single source of icon role colours (role name, tone). A theme manager may replace this;
    /// call <see cref="ResetCache"/> afterwards. Knockouts are not coloured and are unaffected.
    /// </summary>
    internal static Func<string, IconTone, Color> RoleColour { get; set; } = DefaultRoleColour;

    internal static Color DefaultRoleColour(string role, IconTone tone)
    {
        if (tone == IconTone.OnAccent)
        {
            return Color.White;
        }

        bool dark = tone == IconTone.Dark;
        return role switch
        {
            "ink" => dark ? Color.FromArgb(0xE6, 0xE6, 0xE6) : Color.FromArgb(0x1F, 0x23, 0x28),
            "accent" => dark ? Color.FromArgb(0x9C, 0xC3, 0xF0) : UiPalette.Accent,
            "stoping" => dark ? Color.FromArgb(0x9C, 0xC3, 0xF0) : Color.FromArgb(0x2F, 0x5D, 0x8C),
            "cut" or "error" => dark ? Color.FromArgb(0xFF, 0x8A, 0x80) : Color.FromArgb(0xB0, 0x3A, 0x2E),
            "contour" or "ok" => dark ? Color.FromArgb(0x81, 0xC7, 0x84) : Color.FromArgb(0x2E, 0x7D, 0x32),
            "lifter" or "warn" => dark ? Color.FromArgb(0xFF, 0xB7, 0x4D) : Color.FromArgb(0xC7, 0x7C, 0x0E),
            _ => throw new InvalidOperationException($"icons.json: unknown colour role '{role}'.")
        };
    }

    /// <summary>Drops rendered bitmaps so a changed <see cref="RoleColour"/> takes effect.</summary>
    internal static void ResetCache()
    {
        foreach (Bitmap bitmap in Cache.Values)
        {
            bitmap.Dispose();
        }

        Cache.Clear();
    }

    public static Bitmap Get(IconId id, int size, IconTone tone = IconTone.Normal)
    {
        int safeSize = Math.Clamp(size, 12, 96);
        Bitmap cached = Cache.GetOrAdd((id, safeSize, tone), key => Render(key.Id, key.Size, key.Tone));
        return (Bitmap)cached.Clone();
    }

    public static IReadOnlyList<IconId> RibbonIconIds { get; } = Enum.GetValues<IconId>();

    /// <summary>Icon ids that have no entry in the embedded icons.json (empty when the set is complete).</summary>
    public static IReadOnlyList<IconId> MissingFromIconSet() => [.. Enum.GetValues<IconId>().Where(id => !Shapes.Value.ContainsKey(id))];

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

    private static Bitmap Render(IconId id, int size, IconTone tone)
    {
        if (!Shapes.Value.TryGetValue(id, out IconShape[]? shapes))
        {
            throw new InvalidOperationException($"icons.json has no entry for IconId.{id}.");
        }

        Bitmap bitmap = new(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);
        g.ScaleTransform(size / Grid, size / Grid);

        // Pen widths are in grid units under the transform; the 1 px floor keeps small renders legible.
        float unit = size / Grid;
        float strokeWidth = Math.Max(1f, StrokeUnits * unit) / unit;

        foreach (IconShape shape in shapes)
        {
            if (shape.Knockout)
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                using Pen clear = new(Color.Transparent, KnockoutUnits) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                g.DrawPath(clear, shape.Path);
                if (shape.Closed)
                {
                    using Brush clearFill = new SolidBrush(Color.Transparent);
                    g.FillPath(clearFill, shape.Path);
                }

                g.CompositingMode = CompositingMode.SourceOver;
            }

            if (shape.Fill)
            {
                using Brush brush = new SolidBrush(RoleColour(shape.Role, tone));
                g.FillPath(brush, shape.Path);
            }
            else
            {
                using Pen pen = new(RoleColour(shape.Role, tone), strokeWidth) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                g.DrawPath(pen, shape.Path);
            }
        }

        return bitmap;
    }

    private sealed record IconShape(GraphicsPath Path, string Role, bool Fill, bool Knockout, bool Closed);

    private static readonly JsonSerializerOptions ShapeJsonOptions = new() { PropertyNameCaseInsensitive = true };

    private static IReadOnlyDictionary<IconId, IconShape[]> LoadShapes()
    {
        Assembly assembly = typeof(IconFactory).Assembly;
        using Stream stream = assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{ResourceName}' is missing from the UI assembly.");
        Dictionary<string, List<RawPath>> raw = JsonSerializer.Deserialize<Dictionary<string, List<RawPath>>>(stream, ShapeJsonOptions)
            ?? throw new InvalidOperationException("icons.json is empty.");

        Dictionary<IconId, IconShape[]> result = [];
        foreach (IconId id in Enum.GetValues<IconId>())
        {
            if (!raw.TryGetValue(id.ToString(), out List<RawPath>? paths) || paths.Count == 0)
            {
                throw new InvalidOperationException($"icons.json has no entry for IconId.{id}. Add it to src/NepalBlastDesigner.UI/Resources/icons.json.");
            }

            result[id] = [.. paths.Select(p => ToShape(id, p))];
        }

        return result;
    }

    private static IconShape ToShape(IconId id, RawPath raw)
    {
        IReadOnlyList<SvgSegment> segments;
        try
        {
            segments = SvgPathParser.Parse(raw.D ?? "");
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException($"icons.json: IconId.{id} has an invalid path. {ex.Message}", ex);
        }

        GraphicsPath path = new(FillMode.Winding);
        PointF current = default;
        PointF start = default;
        foreach (SvgSegment s in segments)
        {
            switch (s.Kind)
            {
                case SvgSegmentKind.Move:
                    current = start = new PointF((float)s.X1, (float)s.Y1);
                    path.StartFigure();
                    break;
                case SvgSegmentKind.Line:
                    PointF to = new((float)s.X1, (float)s.Y1);
                    path.AddLine(current, to);
                    current = to;
                    break;
                case SvgSegmentKind.Cubic:
                    PointF end = new((float)s.X3, (float)s.Y3);
                    path.AddBezier(current, new PointF((float)s.X1, (float)s.Y1), new PointF((float)s.X2, (float)s.Y2), end);
                    current = end;
                    break;
                case SvgSegmentKind.Close:
                    path.CloseFigure();
                    current = start;
                    break;
            }
        }

        string role = raw.Role ?? "ink";
        try
        {
            _ = DefaultRoleColour(role, IconTone.Normal);
        }
        catch (InvalidOperationException)
        {
            throw new InvalidOperationException($"icons.json: IconId.{id} uses unknown colour role '{role}'.");
        }

        return new IconShape(path, role, raw.Fill, raw.Knockout, segments.Count > 0 && segments[^1].Kind == SvgSegmentKind.Close);
    }

    private sealed class RawPath
    {
        public string? D { get; set; }
        public string? Role { get; set; }
        public bool Fill { get; set; }
        public bool Knockout { get; set; }
    }
}
