using System.Text.Json;
using System.Text.Json.Serialization;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Data;

/// <summary>Why a design snapshot was taken (FABLE5 W2 item 2).</summary>
public enum DesignSnapshotReason
{
    /// <summary>Taken right after DesignEngine.Calculate produced this BlastDesign.</summary>
    Computed,
    /// <summary>Taken after the engineer hand-edited the computed pattern (hole moved/added/removed,
    /// charge overridden, etc.), so the as-computed version is not silently lost before learning
    /// reads whichever design ends up saved.</summary>
    ManuallyEdited
}

/// <summary>One immutable, timestamped copy of a BlastDesign (input + pattern + trace + warnings -
/// BlastDesign.Input already carries the export metadata: DrawingNo, Revision, PreparedBy, etc.).</summary>
public sealed record DesignSnapshotRecord(BlastDesign Design, DesignSnapshotReason Reason, DateTime SnapshotAt)
{
    /// <summary>Stable id (DAT-2): a field result names the snapshot it was fired under by this id. Empty in
    /// snapshots written before 1.7; those can still be browsed but no result points at them.</summary>
    public string SnapshotId { get; init; } = "";
}

/// <summary>
/// Append-only history of design snapshots (FABLE5 W2 item 2). `ProjectDocument.Designs` is the
/// single "current" design the rest of the app reads; `ProjectDocument.DesignSnapshots` is a
/// separate, additive history a future UI can browse without disturbing anything that already
/// reads `Designs`. Nothing in this project calls `AppendSnapshot` yet - it is a service the
/// ribbon/ MainForm can wire in later (after Compute, and after a manual pattern edit) without any
/// further Data-layer change. Each entry is a deep (JSON round-trip) clone, so later in-place
/// mutation of the caller's `BlastDesign` object cannot retroactively change a stored snapshot.
/// </summary>
public static class DesignSnapshotService
{
    public static DesignSnapshotRecord AppendSnapshot(ProjectDocument document, BlastDesign design, DesignSnapshotReason reason)
    {
        BlastDesign immutableCopy = DeepClone(design);
        DesignSnapshotRecord record = new(immutableCopy, reason, DateTime.Now) { SnapshotId = NewSnapshotId() };
        document.DesignSnapshots.Add(record);
        return record;
    }

    private static string NewSnapshotId() => Guid.NewGuid().ToString("N");

    /// <summary>The id of a stored snapshot that holds exactly this design, appending one when there is
    /// none (DAT-2). "Exactly" means equal by JSON, so every field result fired under the same
    /// design shares one stored copy, and recording a second result does not store the design again.
    /// A stored copy without an id (written before 1.7) is given one. Candidates are first narrowed by
    /// ComputedAt, so the comparison serialises only a design that could be the same one.</summary>
    public static string FindOrAppendSnapshot(IList<DesignSnapshotRecord> snapshots, BlastDesign design, DesignSnapshotReason reason)
    {
        string current = JsonSerializer.Serialize(design, ProjectJson.Options);
        for (int i = snapshots.Count - 1; i >= 0; i--)
        {
            DesignSnapshotRecord candidate = snapshots[i];
            if (candidate.Design.ComputedAt != design.ComputedAt) continue;
            if (!string.Equals(JsonSerializer.Serialize(candidate.Design, ProjectJson.Options), current, StringComparison.Ordinal)) continue;
            if (candidate.SnapshotId.Length > 0) return candidate.SnapshotId;
            DesignSnapshotRecord identified = candidate with { SnapshotId = NewSnapshotId() };
            snapshots[i] = identified;
            return identified.SnapshotId;
        }
        DesignSnapshotRecord record = new(DeepClone(design), reason, DateTime.Now) { SnapshotId = NewSnapshotId() };
        snapshots.Add(record);
        return record.SnapshotId;
    }

    /// <summary>Binds a result to the design it was fired under. Returns the snapshot id.</summary>
    public static string BindResult(FieldResult result, IList<DesignSnapshotRecord> snapshots, BlastDesign design, DesignSnapshotReason reason)
    {
        result.DesignSnapshotId = FindOrAppendSnapshot(snapshots, design, reason);
        return result.DesignSnapshotId;
    }

    /// <summary>The learning features of the design this result was fired under, or null when the result is
    /// not bound (an old file) or its snapshot is gone. There is no fall-back to another snapshot.</summary>
    public static LearningFeatureSnapshot? FeaturesFor(FieldResult result, IEnumerable<DesignSnapshotRecord> snapshots)
    {
        if (string.IsNullOrEmpty(result.DesignSnapshotId)) return null;
        DesignSnapshotRecord? snapshot = snapshots.FirstOrDefault(s => s.SnapshotId == result.DesignSnapshotId);
        return snapshot is null ? null : LearningFeatures.FromDesign(snapshot.Design, result.BlastRoundId);
    }

    /// <summary>History for one project, oldest first, optionally filtered to one reason.</summary>
    public static IReadOnlyList<DesignSnapshotRecord> History(ProjectDocument document, DesignSnapshotReason? reason = null) =>
        reason is null
            ? document.DesignSnapshots
            : [.. document.DesignSnapshots.Where(r => r.Reason == reason.Value)];

    /// <summary>The most recent snapshot with reason Computed, i.e. the last as-engine-computed
    /// pattern before any manual edits since - useful for a future "what did I change?" diff view.</summary>
    public static DesignSnapshotRecord? LastComputed(ProjectDocument document) =>
        document.DesignSnapshots.LastOrDefault(r => r.Reason == DesignSnapshotReason.Computed);

    private static BlastDesign DeepClone(BlastDesign design)
    {
        string json = JsonSerializer.Serialize(design, ProjectJson.Options);
        return JsonSerializer.Deserialize<BlastDesign>(json, ProjectJson.Options)
            ?? throw new InvalidOperationException("Failed to deep-clone BlastDesign for an immutable snapshot.");
    }
}
