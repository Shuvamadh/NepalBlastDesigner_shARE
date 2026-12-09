namespace NepalBlastDesigner.Core;

/// <summary>
/// One rock entry: intact-rock laboratory values where a published source gives them, and the
/// Hoek-Brown constant mi. A null value means the source does not give it; the dialog then keeps the
/// value already entered.
/// </summary>
public sealed record RockCatalogEntry(
    string Id,
    string Name,
    RockType RockType,
    string Formation,
    double? DensityGcm3,
    double? UcsMpa,
    double? TensileMpa,
    double? YoungsModulusGpa,
    double? PoissonsRatio,
    double? Mi,
    string MiRange,
    string Source)
{
    public string Summary()
    {
        static string V(double? v, string unit, string format = "0.##") =>
            v is double d ? d.ToString(format, System.Globalization.CultureInfo.InvariantCulture) + unit : "n/a";
        return $"UCS {V(UcsMpa, " MPa", "0.#")}, tensile {V(TensileMpa, " MPa", "0.#")}, E {V(YoungsModulusGpa, " GPa", "0.#")}, " +
               $"density {V(DensityGcm3, " g/cm3")}, Poisson {V(PoissonsRatio, "")}, mi {V(Mi, "")}{(MiRange.Length > 0 ? $" ({MiRange})" : "")}";
    }

    public override string ToString() => Formation.Length > 0 ? $"{Name} - {Formation}" : Name;
}

/// <summary>
/// Rock types met in Nepali hydropower tunnels with sourced intact-rock values. The values feed the
/// strength-based predictions and documentation only; pattern density still comes from the rock mass
/// class (Q/RMR) and blastability, as before. Site laboratory results always take precedence.
///
/// Sources:
///  - [K3] Panthee, S., Khanal, M. and Singh, T.N. (2016). Geotechnical and geomechanical characteristics
///    of the rocks along tunnel of Kulekhani III Hydro-electric Project. Journal of Nepal Geological
///    Society 50, 39-50, Table 2 (mean values; unit weight converted to density with g = 9.81 m/s2).
///  - [JNHA] Shrestha, I., Jha, B., Koju, A., Mishra, A.K. and Kafle, N. (2025). Deformation and support
///    analysis of headrace tunnels in three tectonic zones of Nepal. Journal of Nepal Hydrogeological
///    Association 2(1), 45-65, Table 2 (intact UCS only). doi:10.3126/jnha.v2i1.85379
///  - [MH] Marinos, P. and Hoek, E. (2000). GSI: a geologically friendly tool for rock mass strength
///    estimation. Proc. GeoEng2000, Melbourne - table of Hoek-Brown mi values (also Hoek 2007,
///    Practical Rock Engineering).
/// </summary>
public static class RockCatalog
{
    /// <summary>DAT-5: rows in <c>Library/rock_catalog.csv</c> (each row names its source and, for mi, the Marinos-Hoek table).</summary>
    public static IReadOnlyList<RockCatalogEntry> All { get; } = LibraryData.RockCatalogEntries();

    public static RockCatalogEntry? Find(string? id) =>
        string.IsNullOrWhiteSpace(id) ? null : All.FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Copies the entry's published values onto the input. Values the source does not give are left as they are.</summary>
    public static void ApplyTo(RockCatalogEntry rock, DesignInput input)
    {
        input.RockCatalogId = rock.Id;
        input.RockType = rock.RockType;
        input.LithologyDescription = rock.ToString();
        if (rock.DensityGcm3 is double density) input.RockDensityGcm3 = density;
        if (rock.UcsMpa is double ucs) input.UCS = ucs;
        if (rock.TensileMpa is double tensile) input.TensileStrengthMpa = tensile;
        if (rock.YoungsModulusGpa is double e) input.YoungsModulusGpa = e;
        if (rock.PoissonsRatio is double nu) input.PoissonsRatio = nu;
        if (rock.Mi is double mi) input.Mi = mi;
    }
}
