namespace NepalBlastDesigner.Core;

/// <summary>One colour set for the app, the calculation note and the drawings (redesign mockups, 2026-12-10).
/// Hex strings ("#RRGGBB") so Core stays free of System.Drawing; the UI converts with ColorTranslator.</summary>
public static class RoundCadPalette
{
    public const string Ink = "#1F2328";          // body text, relief-hole outline, profile line
    public const string InkSoft = "#3D4752";      // secondary text, axis labels
    public const string Muted = "#5E6A77";        // captions, units, sources
    public const string Rule = "#C9D0D8";         // table rules, chart frames
    public const string Grid = "#E3E7EC";         // chart gridlines, light dividers
    public const string Panel = "#F5F7F9";        // panel / zebra rows
    public const string Accent = "#2F5D8C";       // headings, primary series (= stoping)
    public const string AccentTint = "#E2ECF7";   // table header fill, highlighted rows
    public const string AccentSoft = "#7A9CC6";   // secondary series
    public const string AccentDeep = "#23496F";   // title bar
    public const string Ok = "#2E7D32";
    public const string OkTint = "#EEF6EE";
    public const string Warning = "#C77C0E";
    public const string WarningTint = "#FFF6E3";
    public const string Error = "#B03A2E";

    /// <summary>Hole-group colours, the same in the face view, the drawing legend and the report charts.</summary>
    public static string ForGroup(HoleGroupType group) => group switch
    {
        HoleGroupType.Cut => "#B03A2E",
        HoleGroupType.Stoping => "#2F5D8C",
        HoleGroupType.Contour => "#2E7D32",
        HoleGroupType.Lifter => "#C77C0E",
        HoleGroupType.Auxiliary => "#7A9CC6",
        HoleGroupType.Empty => Ink,
        _ => Muted
    };

    public static (byte R, byte G, byte B) Rgb(string hex)
    {
        string h = hex.TrimStart('#');
        return (Convert.ToByte(h[..2], 16), Convert.ToByte(h.Substring(2, 2), 16), Convert.ToByte(h.Substring(4, 2), 16));
    }
}
