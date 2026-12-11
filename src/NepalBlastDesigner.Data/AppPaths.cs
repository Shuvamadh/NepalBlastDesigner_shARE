namespace NepalBlastDesigner.Data;

/// <summary>The per-user folders of the program (UI-35). One place, so every file lands under one name.</summary>
public static class AppPaths
{
    public const string FolderName = "TUNDRA";
    /// <summary>Folder name used by the builds named RoundCAD (v188 up to the TUNDRA rename).</summary>
    public const string PreviousFolderName = "RoundCAD";
    /// <summary>Folder name used by every build up to v187.</summary>
    public const string LegacyFolderName = "NepalBlastDesigner";

    private static string? _overrideRoot;

    /// <summary>Roaming folder: preferences, templates, the user library, autosaves.</summary>
    public static string DataRoot => _overrideRoot ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), FolderName);

    /// <summary>Local folder: logs.</summary>
    public static string LogRoot => _overrideRoot ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), FolderName);

    public static string PreferencesFile => Path.Combine(DataRoot, "prefs.json");
    public static string TemplatesFolder => Path.Combine(DataRoot, "templates");
    public static string AutosaveFolder => Path.Combine(DataRoot, "recovery");
    public static string LegacyAutosaveFolder => Path.Combine(DataRoot, "autosave");

    /// <summary>Tests and unattended runs work in their own folder and never touch the user's files.</summary>
    public static void UseRoot(string root) => _overrideRoot = root;

    /// <summary>
    /// Copies the old program folders to the new ones, once: only when the new folder does not exist yet.
    /// Roaming data (library, preferences, templates) comes from the RoundCAD folder, else from the older
    /// NepalBlastDesigner folder; the local log folder comes from the RoundCAD folder. The old folders are left in place,
    /// so an older build still finds its files. UseRoot overrides (tests, unattended runs) are never migrated.
    /// </summary>
    public static bool MigrateLegacyFolder()
    {
        if (_overrideRoot is not null) return false;
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        bool copied = MigrateLegacyFolder(Path.Combine(roaming, PreviousFolderName), DataRoot)
            || MigrateLegacyFolder(Path.Combine(roaming, LegacyFolderName), DataRoot);
        copied |= MigrateLegacyFolder(Path.Combine(local, PreviousFolderName), LogRoot);
        return copied;
    }

    public static bool MigrateLegacyFolder(string legacyRoot, string newRoot)
    {
        if (!Directory.Exists(legacyRoot) || Directory.Exists(newRoot)) return false;
        // Copy beside the target and rename, so an interrupted copy is not taken for a finished one.
        string staging = newRoot + ".migrating";
        if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        CopyFolder(legacyRoot, staging);
        Directory.Move(staging, newRoot);
        return true;
    }

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (string dir in Directory.GetDirectories(from)) CopyFolder(dir, Path.Combine(to, Path.GetFileName(dir)));
    }
}
