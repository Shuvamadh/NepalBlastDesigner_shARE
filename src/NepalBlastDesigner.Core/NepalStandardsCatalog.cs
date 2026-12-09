namespace NepalBlastDesigner.Core;

/// <summary>
/// Standard inputs from the official DoED Nepal guideline:
/// "Guidelines for Estimation of Explosive Quantity for Hydro Tunnel Construction"
/// (Department of Electricity Development; JV of HCE, ERMC and FBC).
///
/// Explosive presets follow Table 3-28 recommended ranges (mid values used; every preset is
/// marked TemplateUnverified - users must confirm against the supplier datasheet).
/// Initiation guidance follows Table 3-28: non-electric millisecond delay (25 ms intervals)
/// or long-period (100-1000 ms); plain detonators with safety fuse are NOT recommended.
/// </summary>
public static class NepalStandardsCatalog
{
    public const string GuidelineName = "DoED Guidelines for Estimation of Explosive Quantity for Hydro Tunnel Construction";

    public const string InitiationGuidance =
        "DoED Table 3-28: use non-electric millisecond detonators (25 ms intervals) or long-period " +
        "delay (100-1000 ms). Plain detonators with safety fuse are not recommended for hydropower projects.";

    /// <summary>
    /// Typical products for the wizard preset picker (DAT-5: rows in <c>Library/explosive_presets.csv</c>).
    /// Values are DoED Table 3-28 mid-range; every preset is a template.
    /// </summary>
    public static IReadOnlyList<ExplosiveProduct> ExplosivePresets() => LibraryData.ExplosivePresets();
}
