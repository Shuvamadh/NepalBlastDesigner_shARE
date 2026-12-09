using System.Text.Json;

namespace NepalBlastDesigner.Data;

/// <summary>Who has a project open.</summary>
public sealed record ProjectLockOwner(string User, string Machine, int ProcessId, DateTime OpenedAt)
{
    public override string ToString() =>
        $"{User} on {Machine}, since {OpenedAt:yyyy-MM-dd HH:mm}";
}

/// <summary>
/// INF-27: one editor per project file. The lock is a file beside the project that this process keeps open;
/// Windows removes it when the process ends, also after a crash. A lock file left behind by a power cut can be
/// opened again, so it never blocks anybody.
/// </summary>
public sealed class ProjectFileLock : IDisposable
{
    private FileStream? _stream;

    private ProjectFileLock(string projectPath, FileStream? stream)
    {
        ProjectPath = projectPath;
        _stream = stream;
    }

    public string ProjectPath { get; }

    /// <summary>False when the folder does not allow a lock file (read-only media): the project then opens unlocked.</summary>
    public bool IsHeld => _stream is not null;

    public static string LockPathFor(string projectPath) => projectPath + ".lock";

    /// <summary>Returns null, with the owner when it can be read, if another process holds the lock.</summary>
    public static ProjectFileLock? TryAcquire(string projectPath, out ProjectLockOwner? owner)
    {
        owner = null;
        string full = Path.GetFullPath(projectPath);
        string lockPath = LockPathFor(full);
        FileStream stream;
        try
        {
            stream = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read, 1024, FileOptions.DeleteOnClose);
        }
        catch (IOException) when (File.Exists(lockPath))
        {
            owner = ReadOwner(lockPath);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new ProjectFileLock(full, null);
        }

        ProjectLockOwner me = new(Environment.UserName, Environment.MachineName, Environment.ProcessId, DateTime.Now);
        stream.SetLength(0);
        stream.Write(JsonSerializer.SerializeToUtf8Bytes(me));
        stream.Flush(flushToDisk: true);
        return new ProjectFileLock(full, stream);
    }

    public bool IsFor(string projectPath) =>
        string.Equals(ProjectPath, Path.GetFullPath(projectPath), StringComparison.OrdinalIgnoreCase);

    private static ProjectLockOwner? ReadOwner(string lockPath)
    {
        try
        {
            using FileStream s = new(lockPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return JsonSerializer.Deserialize<ProjectLockOwner>(s);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null; // the owner is a courtesy; the lock itself is the open file
        }
    }

    public void Dispose()
    {
        _stream?.Dispose();
        _stream = null;
    }
}
