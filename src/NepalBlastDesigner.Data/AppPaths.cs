namespace NepalBlastDesigner.Data;

/// <summary>The per-user folders of the program (UI-35). One place, so every file lands under one name.</summary>
public static class AppPaths
{
    public const string FolderName = "RoundCAD";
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
    /// Copies the old program folder to the new one, once: only when the new folder does not exist yet.
    /// The old folder is left in place, so an older build still finds its files.
    /// </summary>
    public static bool MigrateLegacyFolder() => _overrideRoot is null && MigrateLegacyFolder(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), LegacyFolderName), DataRoot);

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
