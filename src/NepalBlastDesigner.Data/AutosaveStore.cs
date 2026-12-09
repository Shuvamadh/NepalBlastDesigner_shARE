using System.Text.Json;

namespace NepalBlastDesigner.Data;

/// <summary>One autosaved round that its session never saved or discarded.</summary>
public sealed record RecoverableRound(string ProjectFile, string ProjectName, string? OriginalPath, DateTime SavedAt, string? Folder);

/// <summary>
/// UI-34: autosaves live in one folder per program session. The session keeps a lock file open, so a running
/// session is never offered for recovery, and a session that crashed is. A clean save, a discard or a clean exit
/// removes the folder.
/// </summary>
public sealed class AutosaveStore : IDisposable
{
    private const string ProjectFileName = "round.nbdproj";
    private const string InfoFileName = "info.json";
    private const string LockFileName = "session.lock";

    private sealed record Info(string ProjectName, string? OriginalPath, DateTime SavedAt);

    private readonly string _root;
    private readonly string _folder;
    private FileStream? _lock;

    public AutosaveStore(string root)
    {
        _root = root;
        _folder = Path.Combine(root, $"{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}");
    }

    public async Task SaveAsync(ProjectDocument document, string? originalPath, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(_folder);
        _lock ??= new FileStream(Path.Combine(_folder, LockFileName), FileMode.OpenOrCreate, FileAccess.ReadWrite,
            FileShare.None, 1, FileOptions.DeleteOnClose);
        await new LocalProjectStore().SaveProjectAsync(Path.Combine(_folder, ProjectFileName), document, cancellationToken).ConfigureAwait(false);
        Info info = new(document.Project.ProjectName, originalPath, DateTime.Now);
        await File.WriteAllTextAsync(Path.Combine(_folder, InfoFileName), JsonSerializer.Serialize(info), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The work is saved or given up: remove this session's autosave.</summary>
    public void Discard()
    {
        _lock?.Dispose();
        _lock = null;
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    /// <summary>Autosaves of sessions that ended without a save, newest first. Superseded ones are left out.</summary>
    public IReadOnlyList<RecoverableRound> FindRecoverable()
    {
        List<RecoverableRound> found = [];
        if (!Directory.Exists(_root)) return found;
        foreach (string folder in Directory.GetDirectories(_root))
        {
            string project = Path.Combine(folder, ProjectFileName);
            if (folder == _folder || !File.Exists(project) || IsLive(folder)) continue;
            Info info = ReadInfo(folder) ?? new Info("Unknown project", null, File.GetLastWriteTime(project));
            // The project was saved after this autosave, so the autosave holds nothing new.
            if (info.OriginalPath is { } original && File.Exists(original) && File.GetLastWriteTime(original) > info.SavedAt) continue;
            found.Add(new RecoverableRound(project, info.ProjectName, info.OriginalPath, info.SavedAt, folder));
        }
        return found.OrderByDescending(r => r.SavedAt).ToList();
    }

    /// <summary>Autosaves written by builds up to v187. They have no session, so they are offered only on request.</summary>
    public static IReadOnlyList<RecoverableRound> FindLegacy(string legacyFolder) =>
        !Directory.Exists(legacyFolder)
            ? []
            : Directory.GetFiles(legacyFolder, "*.autosave.nbdproj")
                .Select(f => new RecoverableRound(f, Path.GetFileName(f).Replace(".autosave.nbdproj", "", StringComparison.OrdinalIgnoreCase),
                    null, File.GetLastWriteTime(f), null))
                .OrderByDescending(r => r.SavedAt)
                .ToList();

    public static void Delete(RecoverableRound round)
    {
        if (round.Folder is not null)
        {
            if (Directory.Exists(round.Folder)) Directory.Delete(round.Folder, recursive: true);
            return;
        }
        File.Delete(round.ProjectFile);
        File.Delete(Path.ChangeExtension(round.ProjectFile, ".nbddb"));
    }

    private static bool IsLive(string folder)
    {
        string path = Path.Combine(folder, LockFileName);
        if (!File.Exists(path)) return false;
        try
        {
            using FileStream s = new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false; // left behind by a power cut
        }
        catch (IOException)
        {
            return true;
        }
    }

    private static Info? ReadInfo(string folder)
    {
        try
        {
            return JsonSerializer.Deserialize<Info>(File.ReadAllText(Path.Combine(folder, InfoFileName)));
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return null; // the round itself is still offered, without its name
        }
    }

    /// <summary>Ends the session without touching the autosave (the file stays recoverable).</summary>
    public void Dispose()
    {
        _lock?.Dispose();
        _lock = null;
    }
}
