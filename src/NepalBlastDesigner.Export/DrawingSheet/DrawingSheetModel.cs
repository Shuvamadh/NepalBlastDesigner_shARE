using System.Globalization;

namespace NepalBlastDesigner.Export;

// EXP-4: backend-neutral drawing-sheet model. Everything is in millimetres on the sheet, origin top-left,
// Y pointing down (SVG convention). No System.Drawing: the SVG writer, the PDF writer and the GDI+ preview
// all render the same primitives.

public readonly record struct SheetColor(byte R, byte G, byte B)
{
    public static readonly SheetColor Black = new(0, 0, 0);
    public static readonly SheetColor White = new(255, 255, 255);
    public static readonly SheetColor DarkGrey = new(70, 70, 70);
    public static readonly SheetColor Grey = new(120, 120, 120);
    public static readonly SheetColor LightGrey = new(238, 238, 238);
    public static readonly SheetColor Blue = new(25, 70, 140);
    public bool IsGrey => R == G && G == B;
    public string Hex => string.Create(CultureInfo.InvariantCulture, $"#{R:x2}{G:x2}{B:x2}");
}

public sealed record SheetStroke(double WidthMm, SheetColor Color, double[]? DashMm = null)
{
    public const double Thin = SheetWeights.Dimension, Medium = SheetWeights.Symbol, Thick = SheetWeights.Profile;
}

/// <summary>EXP-7: the one place that names every line weight (mm) of the drawing sheet by role.</summary>
public static class SheetWeights
{
    /// <summary>Sheet border and the outer frame of the title block.</summary>
    public const double Border = 0.7;
    /// <summary>Excavation / theoretical profile outline.</summary>
    public const double Profile = 0.5;
    /// <summary>Hole symbols, table outer frames, view frames.</summary>
    public const double Symbol = 0.35, TableFrame = 0.35, ViewFrame = 0.35;
    /// <summary>Table inner rules.</summary>
    public const double TableRule = 0.25;
    /// <summary>Dimension lines, centre-lines, datum and leaders.</summary>
    public const double Dimension = 0.18, CentreLine = 0.18, Leader = 0.18;

    /// <summary>Chain (centre) dash pattern: long dash, gap, short dash, gap.</summary>
    public static readonly double[] ChainDash = [8, 1.5, 1.5, 1.5];
    public static readonly double[] HiddenDash = [2.2, 1.2];
}

public readonly record struct SheetPoint(double X, double Y);

public enum SheetTextAnchor { Start, Middle, End }

public abstract record SheetPrimitive(string Tag);

public sealed record SheetLine(double X1, double Y1, double X2, double Y2, SheetStroke Stroke, string Tag = "")
    : SheetPrimitive(Tag);

/// <summary>Open or closed polyline; a closed one with a fill is a polygon.</summary>
public sealed record SheetPolyline(IReadOnlyList<SheetPoint> Points, bool Closed, SheetStroke? Stroke, SheetColor? Fill, string Tag = "")
    : SheetPrimitive(Tag);

public sealed record SheetCircle(double Cx, double Cy, double R, SheetStroke? Stroke, SheetColor? Fill, string Tag = "")
    : SheetPrimitive(Tag);

/// <summary>Circular arc, angles in degrees measured counter-clockwise as seen on the sheet (0 = +X, 90 = up).</summary>
public sealed record SheetArc(double Cx, double Cy, double R, double StartDeg, double SweepDeg, SheetStroke Stroke, string Tag = "")
    : SheetPrimitive(Tag);

/// <summary>Text with its baseline anchor at (X, Y). HeightMm is the capital-letter height.</summary>
public sealed record SheetText(double X, double Y, string Text, double HeightMm, bool Bold, SheetTextAnchor Anchor,
    SheetColor Color, double RotationDeg = 0, string Tag = "")
    : SheetPrimitive(Tag);

public sealed record SheetRegion(string Name, double X, double Y, double W, double H)
{
    public double Right => X + W;
    public double Bottom => Y + H;
    public bool Overlaps(SheetRegion o) => X < o.Right - 1e-6 && o.X < Right - 1e-6 && Y < o.Bottom - 1e-6 && o.Y < Bottom - 1e-6;
}

/// <summary>Where the face view sits: tunnel (x, y) in metres maps to sheet millimetres.</summary>
public sealed record FaceViewInfo(int ScaleDenominator, double OriginX, double OriginY)
{
    public SheetPoint ToSheet(double xMetres, double yMetres) =>
        new(OriginX + xMetres * 1000.0 / ScaleDenominator, OriginY - yMetres * 1000.0 / ScaleDenominator);
}

public sealed class DrawingSheet
{
    public const double WidthMm = 420, HeightMm = 297;
    public List<SheetPrimitive> Items { get; } = [];
    public List<SheetRegion> Regions { get; } = [];
    public FaceViewInfo Face { get; set; } = new(50, 0, 0);
    public int SectionScaleDenominator { get; set; } = 50;
    public IEnumerable<SheetText> Texts => Items.OfType<SheetText>();
}

/// <summary>Helvetica / Helvetica-Bold advance widths (1/1000 em) for ASCII 32..126 plus a few WinAnsi extras,
/// used to centre and right-align text identically in every backend.</summary>
public static class HelveticaMetrics
{
    public const double CapHeightRatio = 0.718;

    private static readonly short[] Regular =
    [
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278,
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556,
        1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778,
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556,
        333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556,
        556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584
    ];

    private static readonly short[] Bold =
    [
        278, 333, 474, 556, 556, 889, 722, 238, 333, 333, 389, 584, 278, 333, 278, 278,
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 333, 333, 584, 584, 584, 611,
        975, 722, 722, 722, 722, 667, 611, 778, 722, 278, 556, 722, 611, 833, 722, 778,
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 333, 278, 333, 584, 556,
        333, 556, 611, 556, 611, 556, 333, 611, 611, 278, 278, 556, 278, 889, 611, 611,
        611, 611, 389, 556, 333, 611, 556, 778, 556, 556, 500, 389, 280, 389, 584
    ];

    /// <summary>Characters outside ASCII that the sheet may use, as WinAnsi code points.</summary>
    public static bool IsSupported(char c) => (c >= 32 && c <= 126) || c is '°' or '±' or '×' or '²' or '³' or '·' or 'µ' or 'Ø' or 'ø';

    public static int AdvanceUnits(char c, bool bold)
    {
        if (c >= 32 && c <= 126) return (bold ? Bold : Regular)[c - 32];
        return c switch
        {
            '°' => 400,
            '±' or '×' => 584,
            '²' or '³' => 333,
            '·' => 278,
            'µ' => 556,
            'Ø' or 'ø' => 778,
            _ => 556
        };
    }

    public static double EmFromCapHeight(double capHeightMm) => capHeightMm / CapHeightRatio;

    public static double WidthMm(string text, bool bold, double capHeightMm)
    {
        double units = 0;
        foreach (char c in text) units += AdvanceUnits(c, bold);
        return units / 1000.0 * EmFromCapHeight(capHeightMm);
    }
}
