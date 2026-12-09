using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace NepalBlastDesigner.Core;

/// <summary>Raised at startup when the embedded library does not match its manifest or a row cannot be read.</summary>
public sealed class LibraryIntegrityException(string message) : Exception(message);

/// <summary>One data file listed in the manifest.</summary>
public sealed record LibraryFileEntry(string Name, int Rows, string Sha256);

/// <summary>
/// DAT-5: the embedded <c>Library/manifest.json</c>: library version, date, and per file the row count and the
/// SHA-256 of the file text (line endings normalised to LF, so a Windows checkout hashes the same).
/// </summary>
public sealed class LibraryManifest
{
    public const string ResourcePrefix = "NepalBlastDesigner.Library.";
    public const string ManifestResource = ResourcePrefix + "manifest.json";

    private static readonly Lazy<LibraryManifest> Lazy = new(Load);

    public string Version { get; }
    public string Date { get; }
    public IReadOnlyList<LibraryFileEntry> Files { get; }

    private LibraryManifest(string version, string date, IReadOnlyList<LibraryFileEntry> files)
    {
        Version = version;
        Date = date;
        Files = files;
    }

    /// <summary>The manifest of this build. Reading it also verifies every file; a mismatch throws <see cref="LibraryIntegrityException"/>.</summary>
    public static LibraryManifest Current => Lazy.Value;

    /// <summary>Hash used by the manifest: SHA-256 (lower-case hex) of the UTF-8 text with CRLF and CR turned into LF and no BOM.</summary>
    public static string HashText(string text)
    {
        string normalised = text.Replace("\r\n", "\n").Replace('\r', '\n');
        return Convert.ToHexString(SHA256.HashData(new UTF8Encoding(false).GetBytes(normalised))).ToLowerInvariant();
    }

    /// <summary>Names of the embedded library data files (without the resource prefix), manifest excluded.</summary>
    public static IReadOnlyList<string> EmbeddedFileNames() =>
        typeof(LibraryManifest).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal) && n != ManifestResource)
            .Select(n => n[ResourcePrefix.Length..]).OrderBy(n => n, StringComparer.Ordinal).ToList();

    /// <summary>Text of an embedded library file, or null when it is not embedded. No verification.</summary>
    public static string? ReadEmbeddedText(string name)
    {
        using Stream? stream = typeof(LibraryManifest).Assembly.GetManifestResourceStream(ResourcePrefix + name);
        if (stream is null) return null;
        using StreamReader reader = new(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    internal static LibraryManifest Parse(string json)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            string version = root.GetProperty("libraryVersion").GetString() ?? "";
            string date = root.GetProperty("date").GetString() ?? "";
            List<LibraryFileEntry> files = [];
            foreach (JsonElement f in root.GetProperty("files").EnumerateArray())
                files.Add(new LibraryFileEntry(f.GetProperty("name").GetString() ?? "", f.GetProperty("rows").GetInt32(), (f.GetProperty("sha256").GetString() ?? "").ToLowerInvariant()));
            if (version.Length == 0 || date.Length == 0 || files.Count == 0) throw new LibraryIntegrityException("manifest.json has an empty version, date or file list.");
            return new LibraryManifest(version, date, files);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new LibraryIntegrityException($"The library manifest cannot be read ({ex.Message}). Reinstall the program.");
        }
    }

    private static LibraryManifest Load()
    {
        string json = ReadEmbeddedText("manifest.json") ?? throw new LibraryIntegrityException("The library manifest is missing from the program. Reinstall the program.");
        LibraryManifest manifest = Parse(json);
        List<string> problems = [];
        foreach (LibraryFileEntry entry in manifest.Files)
        {
            string? text = ReadEmbeddedText(entry.Name);
            if (text is null) { problems.Add($"{entry.Name}: file is missing."); continue; }
            string hash = HashText(text);
            if (hash != entry.Sha256) problems.Add($"{entry.Name}: SHA-256 is {hash} but the manifest says {entry.Sha256}.");
            int rows = LibraryCsv.Parse(entry.Name, text).Rows.Count;
            if (rows != entry.Rows) problems.Add($"{entry.Name}: {rows} data rows but the manifest says {entry.Rows}.");
        }
        foreach (string name in EmbeddedFileNames().Where(n => manifest.Files.All(f => f.Name != n)))
            problems.Add($"{name}: embedded but not listed in the manifest.");
        if (problems.Count > 0)
            throw new LibraryIntegrityException(
                $"The built-in product and rock library does not match its manifest (library {manifest.Version}). " +
                "The program files are damaged or were edited; reinstall the program. " + string.Join(" ", problems));
        return manifest;
    }
}

/// <summary>A parsed library CSV: header names and data rows, with the 1-based file line of every row for error messages.</summary>
internal sealed class LibraryCsv
{
    public string File { get; }
    public Dictionary<string, int> Header { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<Row> Rows { get; } = [];

    private LibraryCsv(string file) => File = file;

    public sealed class Row(LibraryCsv table, string[] cells, int line)
    {
        public int Line { get; } = line;

        private string Cell(string column)
        {
            if (!table.Header.TryGetValue(column, out int i)) throw table.Fail(Line, $"column '{column}' is missing");
            return i < cells.Length ? cells[i] : "";
        }

        public string Text(string column) => Cell(column);

        public int Int(string column) =>
            int.TryParse(Cell(column), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : throw table.Fail(Line, $"'{column}' is not a whole number ('{Cell(column)}')");

        public double Double(string column) =>
            double.TryParse(Cell(column), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : throw table.Fail(Line, $"'{column}' is not a number ('{Cell(column)}')");

        public double? OptionalDouble(string column) => Cell(column).Length == 0 ? null : Double(column);

        public bool Bool(string column) => Cell(column).ToUpperInvariant() switch
        {
            "TRUE" => true,
            "FALSE" => false,
            _ => throw table.Fail(Line, $"'{column}' must be TRUE or FALSE ('{Cell(column)}')")
        };

        public T Enum<T>(string column) where T : struct, Enum =>
            System.Enum.TryParse(Cell(column), ignoreCase: false, out T v) && System.Enum.IsDefined(v)
                ? v : throw table.Fail(Line, $"'{column}' is not a valid {typeof(T).Name} ('{Cell(column)}')");
    }

    public LibraryIntegrityException Fail(int line, string message) =>
        new($"Library file {File}, line {line}: {message}. Reinstall the program.");

    /// <summary>RFC 4180 reader: quoted cells may hold commas, doubled quotes and line breaks. Blank lines are skipped.</summary>
    public static LibraryCsv Parse(string file, string text)
    {
        LibraryCsv table = new(file);
        List<(string[] Cells, int Line)> records = [];
        List<string> cells = [];
        StringBuilder cell = new();
        bool quoted = false, any = false;
        int line = 1, recordLine = 1;
        void EndCell() { cells.Add(cell.ToString()); cell.Clear(); }
        void EndRecord()
        {
            EndCell();
            if (any) records.Add(([.. cells], recordLine));
            cells = [];
            any = false;
        }
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '﻿' && i == 0) continue;
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else { cell.Append(c); if (c == '\n') line++; }
                continue;
            }
            switch (c)
            {
                case '"': quoted = true; any = true; break;
                case ',': EndCell(); any = true; break;
                case '\r': break;
                case '\n': EndRecord(); line++; recordLine = line; break;
                default: cell.Append(c); any = true; break;
            }
        }
        if (quoted) throw table.Fail(recordLine, "a quoted cell is not closed");
        if (any || cell.Length > 0) EndRecord();
        if (records.Count == 0) throw table.Fail(1, "the file is empty");
        string[] header = records[0].Cells;
        for (int i = 0; i < header.Length; i++)
            if (!table.Header.TryAdd(header[i].Trim(), i)) throw table.Fail(1, $"duplicate column '{header[i]}'");
        foreach ((string[] rowCells, int rowLine) in records.Skip(1))
        {
            if (rowCells.Length != header.Length) throw table.Fail(rowLine, $"{rowCells.Length} cells but the header has {header.Length}");
            table.Rows.Add(new Row(table, rowCells, rowLine));
        }
        return table;
    }
}

/// <summary>
/// DAT-5: the shipped product, rock, rig and detonator-series rows. They live in CSV files under
/// <c>Library/</c>, are embedded in the program and are checked against <c>manifest.json</c> before first use.
/// No product or rock value is written in a .cs file.
/// </summary>
public static class LibraryData
{
    public const string ExplosiveProductsFile = "explosive_products.csv";
    public const string ExplosivePresetsFile = "explosive_presets.csv";
    public const string NepalRockUnitsFile = "nepal_rock_units.csv";
    public const string RockCatalogFile = "rock_catalog.csv";
    public const string DrillRigsFile = "drill_rigs.csv";
    public const string DetonatorSeriesFile = "detonator_series.csv";

    /// <summary>Verifies the whole library against the manifest. Call once at startup; throws <see cref="LibraryIntegrityException"/> with a plain message.</summary>
    public static LibraryManifest Verify() => LibraryManifest.Current;

    private static LibraryCsv Table(string file)
    {
        _ = LibraryManifest.Current;
        return LibraryCsv.Parse(file, LibraryManifest.ReadEmbeddedText(file) ?? throw new LibraryIntegrityException($"Library file {file} is missing from the program."));
    }

    /// <summary>Fresh, mutable rows on every call (callers edit and renumber them).</summary>
    public static List<ExplosiveProduct> ExplosiveProducts() => ReadExplosives(ExplosiveProductsFile);

    public static List<ExplosiveProduct> ExplosivePresets() => ReadExplosives(ExplosivePresetsFile);

    private static List<ExplosiveProduct> ReadExplosives(string file) =>
        [.. Table(file).Rows.Select(r => new ExplosiveProduct
        {
            Id = r.Int("Id"),
            Manufacturer = r.Text("Manufacturer"),
            ProductName = r.Text("ProductName"),
            ExplosiveType = r.Enum<ExplosiveType>("ExplosiveType"),
            Density = r.Double("Density_kg_m3"),
            CartridgeDiameter = r.Double("CartridgeDiameter_mm"),
            CartridgeLength = r.Double("CartridgeLength_mm"),
            CartridgeMass = r.Double("CartridgeMass_kg"),
            VOD = r.Double("VOD_m_s"),
            SpecificEnergy = r.Double("SpecificEnergy_MJ_kg"),
            GasVolume = r.Double("GasVolume_L_kg"),
            RWS = r.Double("RWS_pct"),
            RBS = r.Double("RBS_pct"),
            WaterResistance = r.Enum<WaterResistance>("WaterResistance"),
            FumesClass = r.Text("FumesClass"),
            WetHoleSuitable = r.Bool("WetHoleSuitable"),
            UndergroundSuitable = r.Bool("UndergroundSuitable"),
            DatasheetReference = r.Text("DatasheetReference"),
            DatasheetDate = r.Text("DatasheetDate"),
            VerificationStatus = r.Enum<VerificationStatus>("VerificationStatus"),
            IsUserDefined = r.Bool("IsUserDefined"),
            Notes = r.Text("Notes")
        })];

    public static List<NepalRockUnit> NepalRockUnits() =>
        [.. Table(NepalRockUnitsFile).Rows.Select(r => new NepalRockUnit
        {
            Id = r.Int("Id"),
            GeologicalUnit = r.Text("GeologicalUnit"),
            RockType = r.Enum<RockType>("RockType"),
            WeatheringGrade = r.Enum<WeatheringGrade>("WeatheringGrade"),
            UCS = r.Double("UCS_MPa"),
            RMR = r.Double("RMR"),
            QValue = r.Double("QValue"),
            RQD = r.Double("RQD_pct"),
            JointSpacing = r.Double("JointSpacing_m"),
            Groundwater = r.Enum<GroundwaterCondition>("Groundwater"),
            IsFoliated = r.Bool("IsFoliated"),
            SqueezingRisk = r.Bool("SqueezingRisk"),
            SourceReference = r.Text("SourceReference"),
            Notes = r.Text("Notes")
        })];

    public static List<RockCatalogEntry> RockCatalogEntries() =>
        [.. Table(RockCatalogFile).Rows.Select(r => new RockCatalogEntry(
            r.Text("Id"), r.Text("Name"), r.Enum<RockType>("RockType"), r.Text("Formation"),
            r.OptionalDouble("Density_g_cm3"), r.OptionalDouble("UCS_MPa"), r.OptionalDouble("Tensile_MPa"),
            r.OptionalDouble("YoungsModulus_GPa"), r.OptionalDouble("PoissonsRatio"), r.OptionalDouble("Mi"),
            r.Text("MiRange"), r.Text("Source")))];

    public static List<DrillRigEntry> DrillRigs() =>
        [.. Table(DrillRigsFile).Rows.Select(r => new DrillRigEntry(
            r.Text("Id"), r.Text("Manufacturer"), r.Text("Model"), r.Enum<DrillingEquipment>("Equipment"), r.Int("Booms"),
            r.OptionalDouble("MinHoleDiameter_mm"), r.OptionalDouble("MaxHoleDiameter_mm"),
            r.OptionalDouble("MaxCoverage_m2"), r.OptionalDouble("MaxHoleDepth_m"),
            r.Text("RockDrill"), r.Text("Source"), r.Text("Notes")))];

    /// <summary>Supplier-neutral detonator series (one CSV row per delay number), in file order.</summary>
    public static List<DetonatorSeriesDefinition> DetonatorSeries()
    {
        List<DetonatorSeriesDefinition> result = [];
        foreach (IGrouping<string, LibraryCsv.Row> group in Table(DetonatorSeriesFile).Rows.GroupBy(r => r.Text("SeriesId")))
        {
            LibraryCsv.Row first = group.First();
            result.Add(new DetonatorSeriesDefinition(
                group.Key, first.Text("DisplayName"), first.Enum<DetonatorSeriesKind>("Kind"),
                [.. group.Select(r => new DetonatorDelayStep(r.Int("Number"), r.Double("NominalMs")))],
                first.Text("Source")));
        }
        return result;
    }
}
