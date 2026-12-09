using System.Text.Json;
using System.Text.Json.Serialization;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Data;

public sealed class ProjectDocument
{
    /// <summary>
    /// Schema version history (FABLE5 P9 item 1):
    /// 1.0 - pre-FABLE5 baseline (v146-checkpoint and earlier).
    /// 1.1 - P3 ContourChargingMode, P4 SpecificChargeTargetCalculator trace items, P8
    ///       BlastDesign.SpecificHole/.ChargeConcentration and FieldResult reconciliation fields
    ///       (Issued/Used/ReturnedExplosiveKg, detonator counts, cord length) added. All additive;
    ///       System.Text.Json's default unknown-property tolerance plus
    ///       PropertyNameCaseInsensitive means older files load with sensible defaults (0 /
    ///       enum-default) for the new fields, and newer files with fields since retired (e.g.
    ///       DesignInput.RockConstantC, removed in P5) load fine in older code paths that ignore
    ///       the unknown property. See "Round-trip migration" test for a from-1.0-shape check.
    /// 1.2 - W2 item 2: added DesignSnapshots (append-only immutable design-snapshot history via
    ///       DesignSnapshotService; see that file). Additive - older files simply load with
    ///       DesignSnapshots as an empty list, and Designs (the single "current" design list)
    ///       keeps working exactly as before for every existing reader.
    /// 1.3 - S9 (b): GSI retired as an input. DesignInput.GSI, NepalRockUnit.GSI and
    ///       LearningFeatureSnapshot.GSI were removed, and the "GSI" column was dropped from the
    ///       rock-units and learning-feature CSV exports. Subtractive but safe for round-trip:
    ///       System.Text.Json ignores the now-unknown "GSI" property in a 1.0-1.2 file on load,
    ///       and the CSV parsers read columns by name so an older CSV with a GSI column still
    ///       imports (the column is simply not consumed). Newer files no longer write it.
    /// 1.4 - field-data-capture refinement 2026-09-04: added MeasuredP50Mm/MeasuredP80Mm/
    ///       PPVMeasuredDistanceM/MaxChargePerDelayActualKg to FieldResult (additive). Older
    ///       files load with 0 for the new fields; ProjectDocument.Version is intentionally left
    ///       at "1.3" because the change is purely additive and needs no load-time migration.
    ///       CORRECTION (DAT-1): 1.4 was never written; files saved by builds up to DAT-1 carry
    ///       "1.3" and already contain the FieldResult fields above.
    /// 1.5 - DAT-1: added Input (the engineer's DesignInput at save time, which may differ from
    ///       Designs[^1].Input and exists before any Compute) and DesignIsStale. Additive - a 1.0-1.3
    ///       file loads with Input == null (the UI then falls back to the saved design's input) and
    ///       DesignIsStale == false. A file whose Version is above <see cref="CurrentVersion"/> is
    ///       refused at load, so an older build never rewrites a newer file and drops its fields.
    /// 1.6 - DAT-3: enums are written as names (they were integers), and a save writes a unique temp
    ///       file, flushes it to disk and then swaps it in. Older files with numeric enums load
    ///       unchanged (JsonStringEnumConverter reads both); the version guard stops a 1.5 build from
    ///       rewriting a 1.6 file, whose enum names it cannot read.
    /// 1.7 - DAT-2: FieldResult.DesignSnapshotId (the DesignSnapshotRecord the result was fired under),
    ///       FieldResult.RecordType (Production, Trial, Excluded) and DesignSnapshotRecord.SnapshotId.
    ///       Additive: an older file loads with RecordType Production and no snapshot binding (the
    ///       result is then left out of calibration), and its FieldResultId / BlastRoundId values are
    ///       made unique at load. A 1.6 build refuses a 1.7 file instead of dropping the binding.
    /// 1.8 - EXP-5: BlastDesign.ApprovalBy, ApprovalDate, ApprovalNote and RequiresApproval. Additive. An "Approved"
    ///       design of an older file has no name and date, so it counts as a draft until an engineer approves it again.
    /// </summary>
    public const string CurrentVersion = "1.8";
    public string Format { get; set; } = "nbdproj";
    public string Version { get; set; } = CurrentVersion;
    public DateTime ExportedAt { get; set; } = DateTime.UtcNow;
    public AppProject Project { get; set; } = new();
    /// <summary>The engineer's input at save time (DAT-1). Null in files written before 1.5.</summary>
    public DesignInput? Input { get; set; }
    /// <summary>True when Input has changed since Designs[^1] was computed (DAT-1).</summary>
    public bool DesignIsStale { get; set; }
    public List<BlastDesign> Designs { get; set; } = [];
    public List<DesignSnapshotRecord> DesignSnapshots { get; set; } = [];
    public List<LearningFeatureSnapshot> LearningFeatureSnapshots { get; set; } = [];
    public List<FieldResult> FieldResults { get; set; } = [];
    public List<ExplosiveProduct> ExplosiveProducts { get; set; } = [];
    public List<NepalRockUnit> NepalRockUnits { get; set; } = [];
    public List<CalibrationSuggestion> CalibrationSuggestions { get; set; } = [];
    public List<ConstructionEntity> ConstructionEntities { get; set; } = [];
}

public sealed class LocalProjectStore
{
    private static readonly JsonSerializerOptions Options = ProjectJson.IndentedOptions;

    public async Task SaveProjectAsync(string path, ProjectDocument document, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        string json = JsonSerializer.Serialize(document, Options);
        // Write to a unique sibling temp file, flush it to disk, then swap, so a crash or a failed
        // write never truncates the project and two saves never share a temp name (DAT-3).
        string tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            byte[] bytes = new System.Text.UTF8Encoding(false).GetBytes(json);
            await using (FileStream stream = new(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                4096, FileOptions.Asynchronous))
            {
                await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }
            if (File.Exists(path))
                File.Replace(tempPath, path, path + ".bak", ignoreMetadataErrors: true);
            else
                File.Move(tempPath, path);
        }
        catch
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { /* best effort; the original is untouched */ }
            throw;
        }
    }

    public async Task<ProjectDocument> LoadProjectAsync(string path, CancellationToken cancellationToken = default)
    {
        string json = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        string name = Path.GetFileName(path);
        // Never mask a bad file as an empty project: saving that back would destroy the original.
        // Format has a default value, so a JSON object without the property must be refused here,
        // before deserialisation hides the difference.
        using (JsonDocument raw = JsonDocument.Parse(json))
        {
            if (raw.RootElement.ValueKind != JsonValueKind.Object ||
                !raw.RootElement.EnumerateObject().Any(p => p.Name.Equals("Format", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException($"'{name}' is not a {Branding.ProductName} project file (it has no Format property).");
        }
        ProjectDocument? document = JsonSerializer.Deserialize<ProjectDocument>(json, Options);
        if (document is null || !string.Equals(document.Format, "nbdproj", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"'{name}' is not a {Branding.ProductName} project file.");
        string versionText = document.Version?.Trim() ?? "";
        if (!versionText.Contains('.')) versionText += ".0"; // tolerate a bare major version such as "1"
        if (!System.Version.TryParse(versionText, out Version? fileVersion))
            throw new InvalidDataException($"'{name}' has an unreadable project version '{document.Version}'. The file was not changed.");
        if (fileVersion > System.Version.Parse(ProjectDocument.CurrentVersion))
            throw new InvalidDataException(
                $"'{name}' was saved as project version {document.Version}, which is newer than the version {ProjectDocument.CurrentVersion} this build supports. " +
                $"The file was not changed. Open it with a newer build of {Branding.ProductName}.");
        LegacyProjectMigrations.PinDocument(json, document);
        FieldResultIds.Normalize(document.FieldResults);
        return document;
    }
}

/// <summary>Load-time migrations shared by the .nbdproj and .nbddb loaders (DAT-1).</summary>
internal static class LegacyProjectMigrations
{
    /// <summary>ContourChargingMode's default became Auto (2026-09-25, ENG-1; Auto now means smooth blasting
    /// on every path). Designs saved before the property existed were computed with the old
    /// DoedPractice default, so any design whose saved Input has no ContourChargingMode is pinned to
    /// DoedPractice - reopening and recalculating an old file must not silently change its charges.</summary>
    internal static void PinDocument(string json, ProjectDocument document)
    {
        using JsonDocument raw = JsonDocument.Parse(json);
        if (TryGet(raw.RootElement, "Designs", out JsonElement designs) && designs.ValueKind == JsonValueKind.Array)
        {
            int i = 0;
            foreach (JsonElement d in designs.EnumerateArray())
            {
                if (i < document.Designs.Count) PinDesign(d, document.Designs[i]);
                i++;
            }
        }
        if (TryGet(raw.RootElement, "DesignSnapshots", out JsonElement snaps) && snaps.ValueKind == JsonValueKind.Array)
        {
            int i = 0;
            foreach (JsonElement s in snaps.EnumerateArray())
            {
                if (i < document.DesignSnapshots.Count) PinSnapshot(s, document.DesignSnapshots[i]);
                i++;
            }
        }
    }

    /// <summary>Pins one design from its raw JSON (a BlastDesign object).</summary>
    internal static void PinDesign(JsonElement rawDesign, BlastDesign design)
    {
        if (!InputHasMode(rawDesign))
            design.Input.ContourChargingMode = ContourChargingMode.DoedPractice;
    }

    /// <summary>Pins one snapshot from its raw JSON (a DesignSnapshotRecord object).</summary>
    internal static void PinSnapshot(JsonElement rawSnapshot, DesignSnapshotRecord snapshot)
    {
        if (TryGet(rawSnapshot, "Design", out JsonElement d) && !InputHasMode(d))
            snapshot.Design.Input.ContourChargingMode = ContourChargingMode.DoedPractice;
    }

    private static bool TryGet(JsonElement e, string name, out JsonElement value)
    {
        if (e.ValueKind == JsonValueKind.Object)
            foreach (JsonProperty p in e.EnumerateObject())
                if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) { value = p.Value; return true; }
        value = default;
        return false;
    }

    private static bool InputHasMode(JsonElement design) =>
        TryGet(design, "Input", out JsonElement input) && TryGet(input, "ContourChargingMode", out _);
}

/// <summary>
/// The shipped explosive and Nepal rock-unit rows. DAT-5: the rows are CSV files embedded in the program
/// (<c>Core/Library/</c>), checked against the library manifest; nothing is defined here.
/// </summary>
public static class SeedData
{
    public static List<ExplosiveProduct> Explosives() => LibraryData.ExplosiveProducts();

    public static List<NepalRockUnit> NepalRockUnits() => LibraryData.NepalRockUnits();
}
