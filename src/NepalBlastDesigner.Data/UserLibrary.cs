using System.Text.Json;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Data;

/// <summary>
/// DAT-6: the user library. One JSON file per Windows user in the RoundCAD data folder (<see cref="AppPaths.DataRoot"/>),
/// shared by every project. It holds only the rows the user added or edited; the shipped rows stay in the program
/// (DAT-5) and are merged in on load. A shipped row is never edited in place: editing it stores a user copy that wins
/// by name, and the shipped ids stay reserved so a user row never takes one.
/// A project keeps its own snapshot of the rows it uses (<see cref="DesignInput.ExplosiveSnapshot"/>, the zone plan and
/// <see cref="DesignInput.DetonatorSeriesSnapshot"/>), so changing this file never changes a saved design.
/// </summary>
public sealed class UserLibrary
{
    public const string FormatName = "nbd-userlibrary";
    public const string CurrentVersion = "1.0";
    public const string FileName = "user_library.json";

    public string Format { get; set; } = FormatName;
    public string Version { get; set; } = CurrentVersion;
    public List<ExplosiveProduct> ExplosiveProducts { get; set; } = [];
    public List<NepalRockUnit> NepalRockUnits { get; set; } = [];
    /// <summary>ENG-21: detonator series added by CSV import (one entry per series, every number with its nominal time and source).</summary>
    public List<DetonatorSeriesDefinition> DetonatorSeries { get; set; } = [];

    public static string DefaultPath => Path.Combine(AppPaths.DataRoot, FileName);

    /// <summary>Reads the file. A missing file is an empty library. A file that cannot be read throws, so the program never
    /// mistakes it for an empty one and saves over it.</summary>
    public static UserLibrary Load(string? path = null)
    {
        path ??= DefaultPath;
        if (!File.Exists(path)) return new UserLibrary();
        try
        {
            UserLibrary? library = JsonSerializer.Deserialize<UserLibrary>(File.ReadAllText(path), ProjectJson.Options);
            if (library is null || !string.Equals(library.Format, FormatName, StringComparison.Ordinal))
                throw new InvalidDataException("it is not a user library file");
            if (System.Version.TryParse(library.Version, out Version? v) && v > System.Version.Parse(CurrentVersion))
                throw new InvalidDataException($"it was saved as library version {library.Version}, newer than this build supports");
            library.ExplosiveProducts ??= [];
            library.NepalRockUnits ??= [];
            library.DetonatorSeries ??= [];
            return library;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            throw new InvalidDataException($"The user library '{path}' cannot be read ({ex.Message}). The file was not changed.", ex);
        }
    }

    /// <summary>Writes a temp file, flushes it, then swaps it in (keeps a .bak), as the project files do.</summary>
    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (FileStream stream = new(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                byte[] bytes = new System.Text.UTF8Encoding(false).GetBytes(JsonSerializer.Serialize(this, ProjectJson.IndentedOptions));
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            if (File.Exists(path)) File.Replace(temp, path, path + ".bak", ignoreMetadataErrors: true);
            else File.Move(temp, path);
        }
        catch
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { /* the original is untouched */ }
            throw;
        }
    }

    // ---- merge -------------------------------------------------------------------------------

    public static string Key(ExplosiveProduct p) => $"{p.Manufacturer}|{p.ProductName}".ToUpperInvariant();
    public static string Key(NepalRockUnit r) => r.GeologicalUnit.ToUpperInvariant();

    /// <summary>The shipped rows plus the user's: a user row with the same name replaces the shipped one and keeps its id;
    /// any other user row gets an id above every shipped id (shipped ids stay reserved).</summary>
    public static List<ExplosiveProduct> Merge(IEnumerable<ExplosiveProduct> shipped, IEnumerable<ExplosiveProduct> user) =>
        MergeRows(shipped, user, Key, p => p.Id, (p, id) => p.Id = id);

    public static List<NepalRockUnit> Merge(IEnumerable<NepalRockUnit> shipped, IEnumerable<NepalRockUnit> user) =>
        MergeRows(shipped, user, Key, r => r.Id, (r, id) => r.Id = id);

    private static List<T> MergeRows<T>(IEnumerable<T> shipped, IEnumerable<T> user, Func<T, string> key, Func<T, int> getId, Action<T, int> setId)
    {
        List<T> result = [.. shipped];
        int next = Math.Max(result.Count == 0 ? 0 : result.Max(getId), user.Select(getId).DefaultIfEmpty(0).Max()) + 1;
        HashSet<int> shippedIds = [.. result.Select(getId)];
        HashSet<int> used = [.. shippedIds];
        foreach (T row in user)
        {
            int index = result.FindIndex(r => key(r) == key(row));
            if (index >= 0 && shippedIds.Contains(getId(result[index])))
            {
                setId(row, getId(result[index])); // an edited shipped row: user copy wins, shipped id stays with the name
                result[index] = row;
                continue;
            }
            if (index >= 0) { result[index] = row; continue; } // the same user row listed twice: the later one wins
            if (!used.Add(getId(row))) { setId(row, next++); used.Add(getId(row)); }
            result.Add(row);
        }
        return [.. result.OrderBy(getId)];
    }

    /// <summary>Shipped plus user rows, as the pickers and the library grid show them.</summary>
    public List<ExplosiveProduct> MergedProducts() => Merge(LibraryData.ExplosiveProducts(), Copy(ExplosiveProducts));

    public List<NepalRockUnit> MergedRockUnits() => Merge(LibraryData.NepalRockUnits(), Copy(NepalRockUnits));

    /// <summary>The user's imported detonator series. The shipped series stay in <see cref="DetonatorSeriesCatalog"/>.</summary>
    public List<DetonatorSeriesDefinition> MergedDetonatorSeries() => [.. DetonatorSeries];

    /// <summary>Makes the imported series visible to the detonator pickers and the firing plan in this process.</summary>
    public void PublishDetonatorSeries() => DetonatorSeriesCatalog.UserSeries = MergedDetonatorSeries();

    /// <summary>Loads the file and publishes its series; a damaged file is left alone and publishes nothing.</summary>
    public static void PublishFromFile(string? path = null)
    {
        try { Load(path).PublishDetonatorSeries(); }
        catch (InvalidDataException) { DetonatorSeriesCatalog.UserSeries = []; }
    }

    /// <summary>
    /// Adds or replaces user series by id. All or nothing: a series with a reserved id (shipped, generic or custom), no steps, a
    /// repeated number, a negative time or no source stores nothing and the problems are returned.
    /// </summary>
    public bool TryAddDetonatorSeries(IEnumerable<DetonatorSeriesDefinition> series, out List<string> problems)
    {
        problems = [];
        List<DetonatorSeriesDefinition> rows = [.. series];
        HashSet<string> reserved = new(DetonatorSeriesCatalog.ReservedIds(), StringComparer.OrdinalIgnoreCase);
        foreach (DetonatorSeriesDefinition s in rows)
        {
            if (string.IsNullOrWhiteSpace(s.Id)) problems.Add("A series has no id.");
            else if (reserved.Contains(s.Id)) problems.Add($"Series '{s.Id}': that id belongs to a shipped, generic or custom series. Use another id.");
            if (s.Steps.Count == 0) problems.Add($"Series '{s.Id}': it has no numbers.");
            if (s.Steps.Select(x => x.Number).Distinct().Count() != s.Steps.Count) problems.Add($"Series '{s.Id}': a number is listed twice.");
            if (s.Steps.Any(x => x.Number < 0 || x.NominalMs < 0 || double.IsNaN(x.NominalMs) || double.IsInfinity(x.NominalMs)))
                problems.Add($"Series '{s.Id}': a number or time is negative or not finite.");
            if (string.IsNullOrWhiteSpace(s.Source)) problems.Add($"Series '{s.Id}': the source is empty.");
        }
        if (problems.Count > 0) return false;
        foreach (DetonatorSeriesDefinition s in rows)
        {
            DetonatorSeriesDefinition copy = s with { Steps = [.. s.Steps.OrderBy(x => x.Number)] };
            int at = DetonatorSeries.FindIndex(x => x.Id.Equals(s.Id, StringComparison.OrdinalIgnoreCase));
            if (at >= 0) DetonatorSeries[at] = copy; else DetonatorSeries.Add(copy);
        }
        return true;
    }

    private static List<T> Copy<T>(List<T> rows) where T : class => [.. rows.Select(ProjectJson.DeepClone)];

    // ---- edit --------------------------------------------------------------------------------

    /// <summary>
    /// Adds or replaces a user row, by manufacturer and product name. Returns the stored copy with its id.
    /// A row identical to the shipped one is not stored. Values that differ from a shipped row make a user copy
    /// that is marked "User defined" (plan 7.3, rule 5); a row without a datasheet verification cannot claim one.
    /// </summary>
    public ExplosiveProduct Upsert(ExplosiveProduct product, DateTime? now = null, string enteredBy = "")
    {
        ExplosiveProduct row = ProjectJson.DeepClone(product);
        List<ExplosiveProduct> shipped = LibraryData.ExplosiveProducts();
        ExplosiveProduct? shippedRow = shipped.FirstOrDefault(s => Key(s) == Key(row));
        if (shippedRow is not null && LibraryDrift.Differences(shippedRow, row).Count == 0 && row.VerificationStatus == shippedRow.VerificationStatus)
        {
            ExplosiveProducts.RemoveAll(p => Key(p) == Key(row));
            return shippedRow;
        }
        if (shippedRow is not null && row.VerificationStatus == shippedRow.VerificationStatus)
        {
            row.VerificationStatus = VerificationStatus.UserDefined; // an edited copy of a shipped row is the user's own claim
            row.CheckedBy = "";
        }
        row.IsUserDefined = true;
        if (string.IsNullOrEmpty(row.EnteredOn)) row.EnteredOn = (now ?? DateTime.Now).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        if (string.IsNullOrEmpty(row.EnteredBy)) row.EnteredBy = enteredBy;
        int at = ExplosiveProducts.FindIndex(p => Key(p) == Key(row));
        int reserved = Math.Max(shipped.Max(s => s.Id), ExplosiveProducts.Select(p => p.Id).DefaultIfEmpty(0).Max());
        row.Id = shippedRow?.Id ?? (at >= 0 ? ExplosiveProducts[at].Id : reserved + 1);
        if (at >= 0) ExplosiveProducts[at] = row; else ExplosiveProducts.Add(row);
        return row;
    }

    public NepalRockUnit Upsert(NepalRockUnit unit)
    {
        NepalRockUnit row = ProjectJson.DeepClone(unit);
        List<NepalRockUnit> shipped = LibraryData.NepalRockUnits();
        NepalRockUnit? shippedRow = shipped.FirstOrDefault(s => Key(s) == Key(row));
        int at = NepalRockUnits.FindIndex(r => Key(r) == Key(row));
        int reserved = Math.Max(shipped.Select(s => s.Id).DefaultIfEmpty(0).Max(), NepalRockUnits.Select(r => r.Id).DefaultIfEmpty(0).Max());
        row.Id = shippedRow?.Id ?? (at >= 0 ? NepalRockUnits[at].Id : reserved + 1);
        if (at >= 0) NepalRockUnits[at] = row; else NepalRockUnits.Add(row);
        return row;
    }

    /// <summary>Removes the user row of that name; a shipped row of the same name comes back unchanged.</summary>
    public bool Remove(ExplosiveProduct product) => ExplosiveProducts.RemoveAll(p => Key(p) == Key(product)) > 0;

    public bool Remove(NepalRockUnit unit) => NepalRockUnits.RemoveAll(r => Key(r) == Key(unit)) > 0;
}
