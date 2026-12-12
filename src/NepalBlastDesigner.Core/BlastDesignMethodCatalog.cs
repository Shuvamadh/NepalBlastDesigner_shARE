using System.Globalization;

namespace NepalBlastDesigner.Core;

public sealed record BlastDesignMethodInfo(
    BlastDesignMethod Method,
    string DisplayName,
    string Basis,
    string ApplicationNotes,
    IReadOnlyList<CutMethod> SupportedCuts)
{
    public string SupportedCutsText => string.Join(", ", SupportedCuts.Select(BlastDesignMethodCatalog.DisplayCut));
}

public static class BlastDesignMethodCatalog
{
    public static IReadOnlyList<CutMethod> ProductionCutMethods { get; } =
    [
        CutMethod.Auto,
        CutMethod.BurnParallel,
        CutMethod.SmallReliefParallel,
        CutMethod.Wedge
    ];

    // The application supports exactly two production design methods, both strict published
    // implementations. Older enum values in saved projects fall back to NTNU via Get().
    private static readonly BlastDesignMethodInfo[] Items =
    [
        new(
            BlastDesignMethod.NTNU,
            "NTNU parallel-cut method",
            "NTNU prediction model (Zare 2007, 2A-05) with SPR blastability classes, parallel-hole cut with large relief holes (or, without a reamer, several relief holes of the charged-hole size), and zone-based pattern density.",
            "Recommended for jumbo drilling and medium-to-large tunnels. Single geology input: SPR blastability (good/medium/poor).",
            [CutMethod.BurnParallel, CutMethod.SmallReliefParallel]),
        new(
            BlastDesignMethod.LangeforsKihlstrom,
            "V-cut method (Langefors / Holmberg)",
            "Conventional wedge/V-cut per Holmberg (1982) and Olofsson (1990): apex angle >= 60 deg, advance limited to half the tunnel width, Langefors burden formulas for production holes.",
            "Suited to small tunnels, short rounds, jackhammer drilling, or when large relief holes cannot be drilled.",
            [CutMethod.Wedge])
    ];

    public static IReadOnlyList<BlastDesignMethodInfo> All => Items;

    public static BlastDesignMethodInfo Get(BlastDesignMethod method) =>
        Items.FirstOrDefault(i => i.Method == method) ?? Items[0];

    public static bool SupportsCut(BlastDesignMethod method, CutMethod cut) =>
        cut == CutMethod.Auto || Get(method).SupportedCuts.Contains(cut);

    public static CutMethod FirstSupportedCut(BlastDesignMethod method, IEnumerable<CutMethod> preferredCuts)
    {
        BlastDesignMethodInfo info = Get(method);
        foreach (CutMethod cut in preferredCuts)
        {
            if (info.SupportedCuts.Contains(cut)) return cut;
        }

        return info.SupportedCuts.Count > 0 ? info.SupportedCuts[0] : default;
    }

    public static string SupportedCutsText(BlastDesignMethod method) => Get(method).SupportedCutsText;

    public static bool IsProductionCut(CutMethod cut) => ProductionCutMethods.Contains(cut);

    public static CutMethod NormalizeProductionCut(CutMethod cut) => cut switch
    {
        CutMethod.Auto => CutMethod.Auto,
        CutMethod.Wedge => CutMethod.Wedge,
        CutMethod.SmallReliefParallel => CutMethod.SmallReliefParallel,
        _ => CutMethod.BurnParallel
    };

    public static string DisplayCut(CutMethod cut) => cut switch
    {
        CutMethod.Auto => "Auto recommend",
        CutMethod.BurnParallel => "Parallel hole cut",
        CutMethod.Wedge => "Wedge / V-cut",
        CutMethod.SmallReliefParallel => "Parallel cut, relief holes same size (no reamer)",
        CutMethod.Pyramid => "Legacy pyramid / diamond cut",
        CutMethod.Fan => "Legacy fan cut",
        CutMethod.ShaftSpecific => "Legacy shaft-specific cut",
        _ => Convert.ToString(cut, CultureInfo.InvariantCulture) ?? cut.ToString()
    };

    /// <summary>
    /// Returns a one-line "Design model + primary source" string for the right-panel results
    /// and the report header.
    /// Prefers the calculated "MethodModel" trace entry; falls back to the cut-method name
    /// plus known primary citation so the line is always populated for older saved designs.
    /// </summary>
    public static string DesignModelLine(BlastDesign design)
    {
        string? traced = design.MethodTrace
            .FirstOrDefault(t => string.Equals(t.Item, "MethodModel", StringComparison.OrdinalIgnoreCase))
            ?.Source;
        if (!string.IsNullOrWhiteSpace(traced)) return traced;

        return design.CutMethodUsed switch
        {
            CutMethod.BurnParallel => "NTNU parallel cut model - Zare & Bruland (2006); Jakobsen et al. (2024)",
            CutMethod.SmallReliefParallel => "Parallel cut with same-size relief holes - Langefors & Kihlstrom (1978) ch. 8; Holmberg (1982); NTNU 2A-05 round",
            CutMethod.Wedge        => "Swedish / Langefors-Kihlstrom V-cut - Langefors & Kihlstrom (1963); Holmberg (1982)",
            _                      => DisplayCut(design.CutMethodUsed)
        };
    }
}
