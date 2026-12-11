using System.Text.Json;

namespace NepalBlastDesigner.UI;

/// <summary>
/// Lightweight per-user preference store. Persisted as JSON in
/// <see cref="NepalBlastDesigner.Data.AppPaths.PreferencesFile"/>. A corrupt file never blocks the UI: defaults are
/// used, the cause is logged, and <see cref="LastError"/> lets the window tell the user (INF-29).
/// </summary>
public static class UserPreferences
{
    private static string PrefsPath => NepalBlastDesigner.Data.AppPaths.PreferencesFile;

    /// <summary>Why the preferences could not be read or written last time. Null = no problem.</summary>
    public static string? LastError { get; private set; }

    private static PrefsData _data = Load();

    public static bool FirstRunChecklistDismissed
    {
        get => _data.FirstRunChecklistDismissed;
        set { _data.FirstRunChecklistDismissed = value; Save(); }
    }

    /// <summary>
    /// Fraction of the canvas/bottom-panel SplitContainer's height given to the canvas (top)
    /// pane. Remembered per-user so a deliberate resize sticks across sessions; the shell's
    /// built-in default (applied before any preference is saved) is 0.62 - see
    /// MainForm.BuildCenterPanel.
    /// </summary>
    public static double BottomSplitterRatio
    {
        get => _data.BottomSplitterRatio is > 0.1 and < 0.95 ? _data.BottomSplitterRatio : 0.62;
        set { _data.BottomSplitterRatio = Math.Clamp(value, 0.1, 0.95); Save(); }
    }

    /// <summary>UI-31: panels the user switched off. Null = never chosen, so the shell decides from the window height.</summary>
    public static bool? TablesVisible
    {
        get => _data.TablesVisible;
        set { _data.TablesVisible = value; Save(); }
    }

    /// <summary>UI-60: model tree on the left. Null = never chosen, so the shell decides from the window width.</summary>
    public static bool? ModelTreeVisible
    {
        get => _data.ModelTreeVisible;
        set { _data.ModelTreeVisible = value; Save(); }
    }

    public static bool DesignBasisVisible
    {
        get => _data.DesignBasisVisible;
        set { _data.DesignBasisVisible = value; Save(); }
    }

    /// <summary>UI-47: show the start page at launch and after File > New. Unattended runs never show it.</summary>
    public static bool ShowStartPage
    {
        get => _data.ShowStartPage;
        set { _data.ShowStartPage = value; Save(); }
    }

    /// <summary>Blast simulation: folder of the user-installed OpenCourant package. Empty = not configured.</summary>
    public static string OpenCourantFolder
    {
        get => _data.OpenCourantFolder;
        set { _data.OpenCourantFolder = value ?? ""; Save(); }
    }

    /// <summary>Blast simulation: path of the user-installed Gmsh executable. Empty = not configured.</summary>
    public static string GmshExecutable
    {
        get => _data.GmshExecutable;
        set { _data.GmshExecutable = value ?? ""; Save(); }
    }

    public static bool RibbonCollapsed
    {
        get => _data.RibbonCollapsed;
        set { _data.RibbonCollapsed = value; Save(); }
    }

    /// <summary>UI-36: the version whose disclaimer and licence the user accepted. Empty = none yet.</summary>
    public static string AcceptedLicenceVersion
    {
        get => _data.AcceptedLicenceVersion;
        set { _data.AcceptedLicenceVersion = value; Save(); }
    }

    /// <summary>UI-37: project files opened or saved last, newest first. Files that are gone are left out.</summary>
    public static IReadOnlyList<string> RecentProjects => [.. _data.RecentProjects.Where(File.Exists)];

    public static void AddRecentProject(string path)
    {
        string full = Path.GetFullPath(path);
        _data.RecentProjects.RemoveAll(p => p.Equals(full, StringComparison.OrdinalIgnoreCase));
        _data.RecentProjects.Insert(0, full);
        if (_data.RecentProjects.Count > MaxRecentProjects) _data.RecentProjects.RemoveRange(MaxRecentProjects, _data.RecentProjects.Count - MaxRecentProjects);
        Save();
    }

    /// <summary>EXP-14: the folder the Export dialog wrote to last, and the deliverables that were ticked (comma separated ids).</summary>
    public static string LastExportFolder
    {
        get => _data.LastExportFolder;
        set { _data.LastExportFolder = value; Save(); }
    }

    public static string LastExportTicks
    {
        get => _data.LastExportTicks;
        set { _data.LastExportTicks = value; Save(); }
    }

    private const int MaxRecentProjects = 8;

    /// <summary>Smokes and screenshots run on the built-in defaults and never touch the user's saved layout.</summary>
    public static void UseDefaultsForUnattendedRun()
    {
        _readOnly = true;
        _data = new();
    }

    // --- Private helpers ---

    private static bool _readOnly;

    private static PrefsData Load()
    {
        try
        {
            if (File.Exists(PrefsPath))
                return JsonSerializer.Deserialize<PrefsData>(File.ReadAllText(PrefsPath)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            LastError = ex.Message;
            CrashLog.Write(ex);
        }
        return new();
    }

    private static void Save()
    {
        if (_readOnly) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PrefsPath)!);
            File.WriteAllText(PrefsPath, JsonSerializer.Serialize(_data));
            LastError = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A layout that is not remembered is not worth a dialog, but it is logged - once per cause.
            if (LastError != ex.Message) CrashLog.Write(ex);
            LastError = ex.Message;
        }
    }

    private sealed class PrefsData
    {
        public bool FirstRunChecklistDismissed { get; set; }
        public double BottomSplitterRatio { get; set; } = 0.62;
        public bool? TablesVisible { get; set; }
        public bool? ModelTreeVisible { get; set; }
        public bool DesignBasisVisible { get; set; } = true;
        public bool RibbonCollapsed { get; set; }
        public string AcceptedLicenceVersion { get; set; } = "";
        public List<string> RecentProjects { get; set; } = [];
        public bool ShowStartPage { get; set; } = true;
        public string OpenCourantFolder { get; set; } = "";
        public string GmshExecutable { get; set; } = "";
        public string LastExportFolder { get; set; } = "";
        public string LastExportTicks { get; set; } = "";
    }
}
