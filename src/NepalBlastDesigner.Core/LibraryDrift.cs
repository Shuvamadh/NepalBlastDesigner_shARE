using System.Globalization;

namespace NepalBlastDesigner.Core;

/// <summary>
/// DAT-6: a project keeps a snapshot of the library rows it uses, and the snapshot governs. When the library row
/// has changed since, the program shows a note. It never applies the new values to the design.
/// </summary>
public static class LibraryDrift
{
    /// <summary>One note per product or detonator series of the design whose library row now differs. Empty = nothing changed.</summary>
    public static IReadOnlyList<string> Notes(DesignInput input, IEnumerable<ExplosiveProduct> library)
    {
        List<ExplosiveProduct> rows = [.. library];
        List<string> notes = [];
        foreach (ExplosiveProduct used in input.ProductsInUse())
        {
            ExplosiveProduct? now = rows.FirstOrDefault(r => SameKey(r, used));
            if (now is null) continue; // a project-only product: nothing to compare with
            List<string> changes = Differences(used, now);
            if (changes.Count > 0)
                notes.Add($"Library row \"{used}\" has changed since this design was made ({string.Join("; ", changes)}). The design keeps its saved values.");
        }
        foreach (DetonatorSeriesDefinition saved in input.DetonatorSeriesSnapshot ?? [])
        {
            DetonatorSeriesDefinition? now = (saved.Kind == DetonatorSeriesKind.ShortDelay
                ? DetonatorSeriesCatalog.ShortDelaySeries() : DetonatorSeriesCatalog.LongPeriodSeries())
                .FirstOrDefault(s => s.Id.Equals(saved.Id, StringComparison.OrdinalIgnoreCase));
            if (now is null) notes.Add($"Detonator series \"{saved.DisplayName}\" is no longer in the library. The design keeps its saved times.");
            else if (!saved.Steps.SequenceEqual(now.Steps))
                notes.Add($"Detonator series \"{saved.DisplayName}\" has changed in the library since this design was made. The design keeps its saved times.");
        }
        return notes;
    }

    private static bool SameKey(ExplosiveProduct a, ExplosiveProduct b) =>
        string.Equals(a.Manufacturer, b.Manufacturer, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(a.ProductName, b.ProductName, StringComparison.OrdinalIgnoreCase);

    /// <summary>The values that matter to a design or to its status. Bookkeeping fields (id, notes, who entered it) do not count.</summary>
    public static List<string> Differences(ExplosiveProduct saved, ExplosiveProduct current)
    {
        List<string> changes = [];
        void Num(string name, double a, double b, string unit)
        {
            if (!a.Equals(b)) changes.Add($"{name} {a.ToString("0.###", CultureInfo.InvariantCulture)} -> {b.ToString("0.###", CultureInfo.InvariantCulture)}{unit}");
        }
        Num("density", saved.Density, current.Density, " kg/m3");
        Num("cartridge diameter", saved.CartridgeDiameter, current.CartridgeDiameter, " mm");
        Num("cartridge length", saved.CartridgeLength, current.CartridgeLength, " mm");
        Num("cartridge mass", saved.CartridgeMass, current.CartridgeMass, " kg");
        Num("VOD", saved.VOD, current.VOD, " m/s");
        Num("specific energy", saved.SpecificEnergy, current.SpecificEnergy, " MJ/kg");
        Num("gas volume", saved.GasVolume, current.GasVolume, " L/kg");
        Num("RWS", saved.RWS, current.RWS, " %");
        Num("RBS", saved.RBS, current.RBS, " %");
        if (saved.ExplosiveType != current.ExplosiveType) changes.Add($"type {saved.ExplosiveType} -> {current.ExplosiveType}");
        if (saved.WaterResistance != current.WaterResistance) changes.Add($"water resistance {saved.WaterResistance} -> {current.WaterResistance}");
        if (saved.VerificationStatus != current.VerificationStatus)
            changes.Add($"status {ProductStatus.Label(saved.VerificationStatus)} -> {ProductStatus.Label(current.VerificationStatus)}");
        return changes;
    }
}
