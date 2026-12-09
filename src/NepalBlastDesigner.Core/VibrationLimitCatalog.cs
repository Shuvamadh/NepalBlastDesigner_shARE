namespace NepalBlastDesigner.Core;

public sealed record VibrationLimitEntry(
    string StructureType,
    string DistanceRange,
    double RecommendedPpvLimitMmPerSec,
    string Source,
    string Citation,
    string Notes);

public sealed record VibrationLimitOmission(
    string RequestedStructureType,
    string Reason,
    string CheckedSource);

public static class VibrationLimitCatalog
{
    public const string DoedTable42Citation =
        "DoED/JV of HCE-ERMC-FBC, Guidelines for Estimation of Explosive Quantity for Hydro Tunnel Construction, Chapter 4, Section 4.2.6, Table 4-2, p.111; adopted from US CFR-30.";

    public const string Is4880Part2CheckedCitation =
        "IS 4880 (Part II):1976, Code of practice for design of tunnels conveying water, Part II: Geometric design; extracted local PDF has 15 pages and contains tunnel geometric-design criteria, not PPV/vibration limits.";

    public static IReadOnlyList<VibrationLimitEntry> Entries { get; } =
    [
        new(
            "Surface dwelling / nearby infrastructure or utilities",
            "0-90 m from blast area",
            32,
            "DoED Table 4-2",
            DoedTable42Citation,
            "DoED Table 4-2 is distance-based for infrastructure and utilities; it is not a structure-specific tunnel-lining criterion."),
        new(
            "Surface dwelling / nearby infrastructure or utilities",
            "90-1500 m from blast area",
            25,
            "DoED Table 4-2",
            DoedTable42Citation,
            "DoED Table 4-2 is distance-based for infrastructure and utilities; it is not a structure-specific tunnel-lining criterion."),
        new(
            "Surface dwelling / nearby infrastructure or utilities",
            ">1500 m from blast area",
            19,
            "DoED Table 4-2",
            DoedTable42Citation,
            "DoED Table 4-2 is distance-based for infrastructure and utilities; it is not a structure-specific tunnel-lining criterion.")
    ];

    public static IReadOnlyList<VibrationLimitOmission> OmittedEntries { get; } =
    [
        new("Lined tunnel", "No reliable structure-specific PPV limit was found in the supplied IS 4880 Part II geometric-design PDF or the DoED Table 4-2 distance-based table.", Is4880Part2CheckedCitation),
        new("Unlined rock", "No reliable structure-specific PPV limit was found in the supplied IS 4880 Part II geometric-design PDF or the DoED Table 4-2 distance-based table.", Is4880Part2CheckedCitation),
        new("Powerhouse", "No reliable powerhouse-specific PPV limit was found in the supplied IS 4880 Part II geometric-design PDF or the DoED Table 4-2 distance-based table.", Is4880Part2CheckedCitation),
        new("Portal slope", "No reliable portal-slope-specific PPV limit was found in the supplied IS 4880 Part II geometric-design PDF or the DoED Table 4-2 distance-based table.", Is4880Part2CheckedCitation)
    ];

    public static IEnumerable<VibrationLimitEntry> EntriesForStructure(string structureType)
    {
        if (string.IsNullOrWhiteSpace(structureType)) return Entries;
        return Entries.Where(e => e.StructureType.Contains(structureType, StringComparison.OrdinalIgnoreCase));
    }
}
