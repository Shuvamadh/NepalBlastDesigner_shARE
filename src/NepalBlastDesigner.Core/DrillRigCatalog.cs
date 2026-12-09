namespace NepalBlastDesigner.Core;

/// <summary>
/// One face-drilling rig with the published figures that matter for blast design. A null value means
/// the manufacturer document does not state it; nothing is filled in by assumption.
/// </summary>
public sealed record DrillRigEntry(
    string Id,
    string Manufacturer,
    string Model,
    DrillingEquipment Equipment,
    int Booms,
    double? MinHoleDiameterMm,
    double? MaxHoleDiameterMm,
    double? MaxCoverageM2,
    double? MaxHoleDepthM,
    string RockDrill,
    string Source,
    string Notes)
{
    public string DisplayName => $"{Manufacturer} {Model}";

    public string Summary()
    {
        string dia = (MinHoleDiameterMm, MaxHoleDiameterMm) switch
        {
            (double min, double max) => $"{min:0}-{max:0} mm",
            (double min, null) => $"from {min:0} mm",
            (null, double max) => $"up to {max:0} mm",
            _ => "diameter not stated"
        };
        string coverage = MaxCoverageM2 is double c ? $"face up to {c:0} m2" : "coverage not stated";
        string depth = MaxHoleDepthM is double d ? $"hole depth up to {d:0.00} m" : "hole depth not stated";
        string booms = Booms == 0 ? "hand-held" : Booms == 1 ? "1 boom" : $"{Booms} booms";
        return $"{booms}; holes {dia}; {coverage}; {depth}; rock drill {RockDrill}.";
    }

    public override string ToString() => DisplayName;
}

/// <summary>
/// Drilling rigs used for drill-and-blast headings of the size built in Nepali hydropower tunnels
/// (about 10-180 m2). Every figure is transcribed from the manufacturer's own technical specification
/// or product page named in <see cref="DrillRigEntry.Source"/> (read 2026-12-07); the rows are data in <c>Library/drill_rigs.csv</c>. Rigs that are not
/// listed are entered by hand in the drilling dialog, as before.
/// </summary>
public static class DrillRigCatalog
{
    /// <summary>DAT-5: rows in <c>Library/drill_rigs.csv</c>.</summary>
    public static IReadOnlyList<DrillRigEntry> All { get; } = LibraryData.DrillRigs();

    public static DrillRigEntry? Find(string? id) =>
        string.IsNullOrWhiteSpace(id) ? null : All.FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Copies the rig's published figures onto the input: rig id, equipment type, a blast-hole diameter
    /// inside the rig's range (only when the current one is outside it) and, where published, the
    /// maximum hole depth. Advance is never changed here.
    /// </summary>
    public static void ApplyTo(DrillRigEntry rig, DesignInput input)
    {
        input.DrillRigId = rig.Id;
        input.DrillingEquipment = rig.Equipment;
        if (rig.MinHoleDiameterMm is double min && input.HoleDiameter < min) input.HoleDiameter = min;
        if (rig.MaxHoleDiameterMm is double max && input.HoleDiameter > max) input.HoleDiameter = max;
        if (rig.MaxHoleDepthM is double depth) input.MaxPracticalDepth = depth;
    }

    /// <summary>Plain-language mismatches between the selected rig and the design. Empty when none or no rig.</summary>
    public static List<string> Mismatches(DesignInput input, double faceAreaM2)
    {
        List<string> problems = [];
        if (Find(input.DrillRigId) is not DrillRigEntry rig) return problems;
        if (rig.MaxCoverageM2 is double coverage && faceAreaM2 > coverage)
            problems.Add($"The face is {faceAreaM2:0.#} m2 but {rig.DisplayName} covers up to {coverage:0} m2 from one set-up.");
        if (rig.MinHoleDiameterMm is double min && input.HoleDiameter < min - 1e-9)
            problems.Add($"Blast holes of {input.HoleDiameter:0} mm are smaller than the {min:0} mm minimum of {rig.DisplayName}.");
        if (rig.MaxHoleDiameterMm is double max && input.HoleDiameter > max + 1e-9)
            problems.Add($"Blast holes of {input.HoleDiameter:0} mm are larger than the {max:0} mm maximum of {rig.DisplayName}.");
        if (rig.MaxHoleDepthM is double depth && input.Advance > depth + 1e-9)
            problems.Add($"The {input.Advance:0.0#} m round is longer than the {depth:0.00} m holes {rig.DisplayName} drills.");
        return problems;
    }
}
