namespace NepalBlastDesigner.UI;

/// <summary>UI-25: screen theme of the interactive Design View. Print, sheet and bitmap exports always use Light.</summary>
public enum CanvasTheme
{
    Light,
    Dark
}

/// <summary>Colours used by the interactive canvas for one theme. Light matches the long-standing look.</summary>
internal sealed class CanvasPalette
{
    public bool IsDark { get; init; }
    public Color Back { get; init; }
    public Color Text { get; init; }
    public Color Muted { get; init; }
    public Color GridMinor { get; init; }
    public Color GridMajor { get; init; }
    public Color GridZero { get; init; }
    public Color RulerBack { get; init; }
    public Color RulerBorder { get; init; }
    public Color RulerMajor { get; init; }
    public Color RulerMinor { get; init; }
    public Color Profile { get; init; }
    public Color CentreLine { get; init; }
    public Color Datum { get; init; }
    public Color DetonatorText { get; init; }
    public Color PanelFill { get; init; }
    public Color PanelBorder { get; init; }
    public Color Accent { get; init; }

    public static readonly CanvasPalette Light = new()
    {
        IsDark = false,
        Back = Color.White,
        Text = Color.Black,
        Muted = Color.FromArgb(85, 96, 108),
        GridMinor = Color.FromArgb(226, 226, 226),
        GridMajor = Color.FromArgb(188, 188, 188),
        GridZero = Color.FromArgb(140, 155, 172),
        RulerBack = Color.FromArgb(248, 248, 248),
        RulerBorder = Color.FromArgb(160, 160, 160),
        RulerMajor = Color.FromArgb(85, 85, 85),
        RulerMinor = Color.FromArgb(120, 120, 120),
        Profile = Color.FromArgb(20, 24, 30),
        CentreLine = Color.FromArgb(25, 105, 190),
        Datum = Color.FromArgb(120, 135, 150),
        DetonatorText = Color.FromArgb(0, 75, 155),
        PanelFill = Color.FromArgb(232, 255, 255, 255),
        PanelBorder = Color.FromArgb(205, 210, 216),
        Accent = Color.FromArgb(47, 93, 140)
    };

    public static readonly CanvasPalette Dark = new()
    {
        IsDark = true,
        Back = Color.FromArgb(30, 36, 44),
        Text = Color.FromArgb(226, 232, 238),
        Muted = Color.FromArgb(150, 162, 175),
        GridMinor = Color.FromArgb(40, 48, 58),
        GridMajor = Color.FromArgb(58, 68, 80),
        GridZero = Color.FromArgb(90, 104, 120),
        RulerBack = Color.FromArgb(24, 29, 36),
        RulerBorder = Color.FromArgb(70, 82, 96),
        RulerMajor = Color.FromArgb(170, 182, 195),
        RulerMinor = Color.FromArgb(110, 124, 138),
        Profile = Color.FromArgb(236, 241, 246),
        CentreLine = Color.FromArgb(110, 170, 235),
        Datum = Color.FromArgb(130, 146, 162),
        DetonatorText = Color.FromArgb(135, 190, 255),
        PanelFill = Color.FromArgb(232, 38, 46, 56),
        PanelBorder = Color.FromArgb(76, 90, 106),
        Accent = Color.FromArgb(110, 170, 235)
    };

    public static CanvasPalette For(CanvasTheme theme) => theme == CanvasTheme.Dark ? Dark : Light;

    /// <summary>Hole colour adjusted for the theme: lifted towards white on a dark background.</summary>
    public Color Adjust(Color c) => IsDark ? Blend(c, Color.White, 0.30) : c;

    public static Color Blend(Color a, Color b, double k) => Color.FromArgb(
        a.A,
        (int)Math.Round(a.R + (b.R - a.R) * k),
        (int)Math.Round(a.G + (b.G - a.G) * k),
        (int)Math.Round(a.B + (b.B - a.B) * k));
}
