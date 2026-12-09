namespace NepalBlastDesigner.Core;

/// <summary>
/// RMR89 (Bieniawski 1989, "Engineering Rock Mass Classifications") component rating bands,
/// digitized from the reproduction in Sandvik "Rock Excavation Handbook", Table 2.5.-1
/// "Classification of jointed rock masses through the RMR system", p.52 (reference library:
/// Blast Design Refrences\Rock Excavation Handbook.pdf). RMR = sum of parameters 1-5 plus the
/// parameter-6 orientation adjustment (the "Tunnels and mines" column).
/// </summary>
public static class Rmr89Catalog
{
    public const string Citation = "Bieniawski 1989 RMR89, as reproduced in Sandvik Rock Excavation Handbook Table 2.5.-1, p.52";

    public sealed record Band(string Label, int Rating);

    public sealed record Parameter(string Name, IReadOnlyList<Band> Bands);

    public static readonly Parameter IntactStrength = new("1 Intact rock strength (UCS)",
    [
        new(">250 MPa", 15), new("100-250 MPa", 12), new("50-100 MPa", 7), new("25-50 MPa", 4),
        new("5-25 MPa", 2), new("1-5 MPa", 1), new("<1 MPa", 0)
    ]);

    public static readonly Parameter Rqd = new("2 Drill core quality RQD",
    [
        new("90-100 %", 20), new("75-90 %", 17), new("50-75 %", 13), new("25-50 %", 8), new("<25 %", 3)
    ]);

    public static readonly Parameter Spacing = new("3 Spacing of discontinuities",
    [
        new(">2 m", 20), new("0.6-2 m", 15), new("200-600 mm", 10), new("60-200 mm", 8), new("<60 mm", 5)
    ]);

    public static readonly Parameter Condition = new("4 Condition of discontinuities",
    [
        new("Very rough, not continuous, no separation, unweathered", 30),
        new("Slightly rough, separation <1 mm, slightly weathered", 25),
        new("Slightly rough, separation <1 mm, highly weathered", 20),
        new("Slickensided, or gouge <5 mm, or separation 1-5 mm, continuous", 10),
        new("Soft gouge >5 mm, or separation >5 mm, continuous", 0)
    ]);

    public static readonly Parameter Groundwater = new("5 Groundwater",
    [
        new("Completely dry", 15), new("Damp", 10), new("Wet", 7), new("Dripping", 4), new("Flowing", 0)
    ]);

    public static readonly Parameter OrientationTunnels = new("6 Joint orientation adjustment (tunnels)",
    [
        new("Very favourable", 0), new("Favourable", -2), new("Fair", -5), new("Unfavourable", -10), new("Very unfavourable", -12)
    ]);

    public static IReadOnlyList<Parameter> All { get; } = [IntactStrength, Rqd, Spacing, Condition, Groundwater, OrientationTunnels];

    /// <summary>RMR89 from one selected band index per parameter (in <see cref="All"/> order), clamped 0-100.</summary>
    public static int Total(IReadOnlyList<int> bandIndexes)
    {
        if (bandIndexes.Count != All.Count) throw new ArgumentException($"Expected {All.Count} band indexes.", nameof(bandIndexes));
        int sum = 0;
        for (int i = 0; i < All.Count; i++) sum += All[i].Bands[bandIndexes[i]].Rating;
        return Math.Clamp(sum, 0, 100);
    }

    /// <summary>Band index for a measured UCS (MPa) in the intact-strength parameter.</summary>
    public static int StrengthBandFor(double ucsMpa) => ucsMpa switch
    {
        > 250 => 0, >= 100 => 1, >= 50 => 2, >= 25 => 3, >= 5 => 4, >= 1 => 5, _ => 6
    };

    /// <summary>Band index for a measured RQD (%).</summary>
    public static int RqdBandFor(double rqd) => rqd switch
    {
        >= 90 => 0, >= 75 => 1, >= 50 => 2, >= 25 => 3, _ => 4
    };
}
