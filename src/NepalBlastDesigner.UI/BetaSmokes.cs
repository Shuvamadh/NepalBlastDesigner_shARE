using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Data;

namespace NepalBlastDesigner.UI;

/// <summary>Smokes of the beta plan (docs/BETA_PLAN_2026-12-04.md). Each throws on the first failed expectation.</summary>
internal static partial class BetaSmokes
{
    private static readonly Dictionary<string, Action<string[]>> Smokes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["--smoke-discard-questions"] = _ => DiscardQuestions(),
        ["--smoke-autosave-recovery"] = _ => AutosaveRecovery(),
        ["--smoke-project-pair"] = _ => ProjectPair(),
        ["--smoke-project-lock"] = _ => ProjectLock(),
        ["--smoke-swallowed-errors"] = _ => SwallowedErrors(),
        ["--smoke-identity"] = _ => Identity(),
        ["--smoke-approval"] = args => Approval(args),
        ["--smoke-workflow-buttons"] = _ => WorkflowButtons(),
        ["--smoke-field-results"] = _ => FieldResults(),
        ["--smoke-export-buttons"] = _ => ExportButtons(),
        ["--smoke-report-problem"] = _ => ReportProblem(),
        ["--smoke-firing-sequence"] = _ => FiringSequenceFrame(),
        ["--smoke-blast-simulation"] = _ => BlastSimulationFrame(),
    };

    /// <summary>Child process of the recovery and lock smokes.</summary>
    private const string ChildSwitch = "--smoke-child";

    public static bool TryRun(string[] args)
    {
        if (args.Length == 0) return false;
        if (args[0].Equals(ChildSwitch, StringComparison.OrdinalIgnoreCase))
        {
            Child(args);
            return true;
        }
        if (!Smokes.TryGetValue(args[0], out Action<string[]>? smoke)) return false;
        ApplicationConfiguration.Initialize();
        smoke(args);
        Console.WriteLine($"{args[0]} passed.");
        return true;
    }

    // ---- UI-57 -------------------------------------------------------------------------------------------------

    private static void DiscardQuestions()
    {
        string dir = TempDir("questions");
        using MainForm form = Open();
        form.LoadDemoDefaultsAndCompute();
        string path = Path.Combine(dir, "mine.nbdproj");
        Pump(form, "SaveToAsync", path);
        Require(File.Exists(path), "the project was not saved.");

        (string Name, Action Run)[] actions =
        [
            ("NewProject", () => Call(form, "NewProject")),
            ("LoadDemoDefaults", () => Call(form, "LoadDemoDefaults")),
            ("OpenStartFromTemplate", () => Call(form, "OpenStartFromTemplate")),
            ("OpenProjectAsync", () => Pump(form, "OpenProjectAsync")),
        ];
        foreach ((string name, Action run) in actions)
        {
            Set(form, "_isDirty", true);
            object before = Get(form, "_design")!;
            form.PromptLog.Clear();
            form.PromptAnswer = _ => DialogResult.Cancel;
            UiContext();
            run();
            Application.DoEvents();
            Require(form.PromptLog.SequenceEqual(["unsaved-changes"]), $"{name} did not ask exactly once about unsaved changes ({string.Join(",", form.PromptLog)}).");
            Require(ReferenceEquals(before, Get(form, "_design")) && (string?)Get(form, "_projectPath") == path, $"{name} changed the project although the user cancelled.");
        }

        form.PromptLog.Clear();
        form.PromptAnswer = _ => DialogResult.No;
        Call(form, "ClearDesignCanvas");
        Require(form.PromptLog.SequenceEqual(["clear-canvas"]) && Get(form, "_design") is not null, "Clear Canvas did not ask, or cleared after No.");
        Set(form, "_isDirty", false);
        form.PromptAnswer = _ => DialogResult.Yes;
        Call(form, "ClearDesignCanvas");
        Require(Get(form, "_design") is null, "Clear Canvas did not clear after Yes.");
        Require(((DataGridView)Get(form, "_schedule")!).Columns.Count == 0, "the hole table still shows the cleared pattern.");
        Require((bool)Get(form, "_isDirty")!, "a cleared pattern is an unsaved change.");

        // Demo defaults and a template are new rounds: the next Save must not write over the open project.
        Set(form, "_isDirty", false);
        UiContext();
        Call(form, "LoadDemoDefaults");
        Application.DoEvents();
        Require(Get(form, "_projectPath") is null, "Demo Defaults kept the path of the open project.");
        Pump(form, "LoadProjectFileAsync", path);
        Require((string?)Get(form, "_projectPath") == path, "the project did not open.");
        Call(form, "StartNewProjectFrom", MainForm.CreateDemoReadyInput());
        Require(Get(form, "_projectPath") is null, "Start from Template kept the path of the open project.");
        CloseForm(form);
        Cleanup(dir);
    }

    // ---- UI-34 -------------------------------------------------------------------------------------------------

    private static void AutosaveRecovery()
    {
        string root = TempDir("recovery");
        string original = Path.Combine(root, "original.nbdproj");
        using Process child = StartChild("crash", root, original);
        Wait(() => File.Exists(Path.Combine(root, "ready.txt")), child, "the child did not autosave.");

        AppPaths.UseRoot(root);
        using (AutosaveStore probe = new(AppPaths.AutosaveFolder))
            Require(probe.FindRecoverable().Count == 0, "the autosave of a running session is offered for recovery.");
        child.Kill();
        child.WaitForExit();

        using MainForm form = Open();
        form.PromptAnswer = key => key == "recover" ? DialogResult.Yes : null;
        Pump(form, "OpenRecoveryAsync", true);
        Require(form.PromptLog.Contains("recover"), "no recovery was offered after the crash.");
        BlastDesign design = (BlastDesign?)Get(form, "_design") ?? throw new InvalidOperationException("Smoke failed: the recovered round has no design.");
        Require(design.Pattern.Holes.Any(h => h.Remarks == "typed before the crash"), "the recovered round lost the last edit.");
        Require((bool)Get(form, "_isDirty")! && Get(form, "_projectPath") is null, "a recovered round must be unsaved and must not own a file.");
        Require((string?)Get(form, "_suggestedFileName") == "original.nbdproj", "Save does not suggest the original file name.");
        Require(Directory.GetDirectories(AppPaths.AutosaveFolder).Length == 1, "the recovered round is not held by exactly one autosave.");

        string saved = Path.Combine(root, "saved.nbdproj");
        Pump(form, "SaveToAsync", saved);
        Require(Directory.GetDirectories(AppPaths.AutosaveFolder).Length == 0, "a clean save left an autosave behind.");
        CloseForm(form);
        Cleanup(root);
    }

    // ---- Firing sequence -----------------------------------------------------------------------------------------

    private static void FiringSequenceFrame()
    {
        NepalBlastDesigner.Core.BlastDesign design = NepalBlastDesigner.Engine.DesignEngine.Calculate(MainForm.CreateDemoReadyInput());
        using SimulationViewControl form = new();
        form.LoadDesign(design);
        Require(form.Sequence is not null, "the firing sequence was not built.");
        Require(form.Sequence!.Events.Count >= 2, "the firing sequence has fewer than two events.");
        Require(Math.Abs(form.Sequence.TotalChargeKg - design.Pattern.Holes.Where(h => !h.IsEmpty && h.ChargeKg > 0).Sum(h => h.ChargeKg)) < 1e-9, "sequence charge differs from the holes' charge.");
        form.SetFiringTime(form.EndMs / 2);
        using Bitmap bmp = form.Render(new Size(640, 480));
        Require(bmp.Width == 640 && bmp.Height == 480, "the frame has the wrong size.");
        bool anyDrawn = false;
        for (int x = 0; x < bmp.Width && !anyDrawn; x += 4)
            for (int y = 0; y < bmp.Height && !anyDrawn; y += 4)
                anyDrawn = bmp.GetPixel(x, y).ToArgb() != Color.White.ToArgb();
        Require(anyDrawn, "the frame is blank.");
        string dir = TempDir("firing");
        bmp.Save(Path.Combine(dir, "firing_mid.png"), System.Drawing.Imaging.ImageFormat.Png);
        Console.WriteLine($"Firing sequence frame: {form.Sequence.Events.Count} events, last {form.Sequence.LastEventTimeMs:0} ms, frame rendered at mid time.");
        Cleanup(dir);
    }

    // ---- Blast simulation ----------------------------------------------------------------------------------------

    private static void BlastSimulationFrame()
    {
        NepalBlastDesigner.Core.BlastDesign design = NepalBlastDesigner.Engine.DesignEngine.Calculate(MainForm.CreateDemoReadyInput());
        using SimulationViewControl form = new();
        form.LoadDesign(design);
        form.LoadResultForSmoke(SimulationViewControl.CreateSyntheticResult());
        form.ShowMode = "Damage";
        Require(form.FrameCount == 3, "the synthetic result did not load 3 frames.");
        using Bitmap bmp = form.Render(new Size(640, 480));
        Require(bmp.Width == 640 && bmp.Height == 480, "the results frame has the wrong size.");
        bool anyDrawn = false;
        for (int x = 0; x < bmp.Width && !anyDrawn; x += 4)
            for (int y = 0; y < bmp.Height && !anyDrawn; y += 4)
                anyDrawn = bmp.GetPixel(x, y).ToArgb() != Color.White.ToArgb();
        Require(anyDrawn, "the results frame is blank.");
        string dir = TempDir("blastsim");
        bmp.Save(Path.Combine(dir, "blast_sim_frame.png"), System.Drawing.Imaging.ImageFormat.Png);
        Console.WriteLine("Blast simulation results frame rendered from a synthetic 10x10 mesh (3 frames).");
        Cleanup(dir);
    }

    // ---- INF-30 ------------------------------------------------------------------------------------------------

    private static void ReportProblem()
    {
        string root = TempDir("report");
        AppPaths.UseRoot(Path.Combine(root, "data"));
        Directory.CreateDirectory(AppPaths.LogRoot);
        File.WriteAllText(Path.Combine(AppPaths.LogRoot, "TUNDRA.crash.log"), "a logged error");
        string outDir = Path.Combine(root, "out");
        using MainForm form = Open();
        form.LoadDemoDefaultsAndCompute();
        string zip = form.ReportProblemTo(outDir);
        Require(File.Exists(zip) && Path.GetDirectoryName(zip) == outDir, "no report zip was written to the chosen folder.");
        using (ZipArchive archive = ZipFile.OpenRead(zip))
        {
            string[] names = archive.Entries.Select(e => e.FullName).ToArray();
            Require(names.Any(n => n.StartsWith(ProblemReport.ProjectFolder, StringComparison.Ordinal) && n.EndsWith(".nbdproj", StringComparison.Ordinal)), "the zip has no project file.");
            Require(names.Any(n => n.StartsWith(ProblemReport.LogFolder, StringComparison.Ordinal) && n.EndsWith("TUNDRA.crash.log", StringComparison.Ordinal)), "the zip has no log.");
            Require(names.Contains(ProblemReport.VersionEntry), "the zip has no version.txt.");
            using StreamReader reader = new(archive.GetEntry(ProblemReport.VersionEntry)!.Open());
            Require(reader.ReadToEnd().Contains(BuildInfo.Version, StringComparison.Ordinal), "version.txt does not name the version.");
            ZipArchiveEntry shot = archive.GetEntry(ProblemReport.ScreenshotEntry) ?? throw new InvalidOperationException("Smoke failed: the zip has no screenshot.");
            byte[] head = new byte[4];
            using (Stream s = shot.Open()) s.ReadExactly(head);
            Require(head[1] == (byte)'P' && head[2] == (byte)'N' && head[3] == (byte)'G', "the screenshot is not a PNG.");
        }
        CloseForm(form);
        Cleanup(root);
    }

    // ---- DAT-4 -------------------------------------------------------------------------------------------------

    private static void ProjectPair()
    {
        string dir = TempDir("pair");
        string project = Path.Combine(dir, "pair.nbdproj");
        string database = Path.Combine(dir, "pair.nbddb");
        using MainForm form = Open();
        form.LoadDemoDefaultsAndCompute();
        Pump(form, "SaveToAsync", project);
        Require(File.Exists(project) && File.Exists(database), "the pair was not written.");

        byte[] before = File.ReadAllBytes(project);
        Pump(form, "LoadProjectFileAsync", database);
        Require(Get(form, "_design") is not null, "the database copy did not open.");
        Require(Get(form, "_projectPath") is null, "opening a .nbddb took over the .nbdproj beside it.");
        Require(File.ReadAllBytes(project).SequenceEqual(before), "opening a .nbddb changed the project file.");

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Delete(database);
        // The mouse may rest on the drawing while the smoke runs and its position then replaces the status text.
        List<string> said = [];
        ToolStripStatusLabel status = (ToolStripStatusLabel)Get(form, "_statusText")!;
        status.TextChanged += (_, _) => said.Add(status.Text ?? "");
        Pump(form, "LoadProjectFileAsync", project);
        Require(File.Exists(database), "a missing .nbddb was not rebuilt.");
        Require(said.Any(t => t.Contains("rebuilt", StringComparison.Ordinal)), $"the user was not told that the .nbddb was rebuilt (status: {Status(form)}).");
        Require(new SqliteProjectDatabase(database).LoadDocumentAsync().GetAwaiter().GetResult().Designs.Count == 1, "the rebuilt .nbddb holds no design.");

        string missing = Path.Combine(dir, "missing.nbddb");
        ExpectFailure(() => new SqliteProjectDatabase(missing).LoadDocumentAsync().GetAwaiter().GetResult(), "a missing .nbddb opened.");
        Require(!File.Exists(missing), "opening a missing .nbddb created an empty one.");

        // A damaged project file offers the previous version and never takes the damaged file over.
        Pump(form, "SaveToAsync", project);
        File.WriteAllText(project, "{ \"Format\": \"nbdproj\", \"Ver");
        form.PromptAnswer = key => key == "open-backup" ? DialogResult.Yes : null;
        Pump(form, "LoadProjectFileAsync", project);
        Require(form.PromptLog.Contains("open-backup") && Get(form, "_design") is not null, "the previous version of a damaged project was not offered.");
        Require(Get(form, "_projectPath") is null, "the restored version took over the damaged file.");

        // Someone else wrote the file after it was opened.
        string shared = Path.Combine(dir, "shared.nbdproj");
        Pump(form, "SaveToAsync", shared);
        File.SetLastWriteTimeUtc(shared, DateTime.UtcNow.AddMinutes(5));
        form.PromptLog.Clear();
        form.PromptAnswer = _ => DialogResult.No;
        DateTime stamp = File.GetLastWriteTimeUtc(shared);
        Pump(form, "SaveToAsync", shared);
        Require(form.PromptLog.Contains("file-changed-on-disk") && File.GetLastWriteTimeUtc(shared) == stamp, "a file changed by another program was overwritten without asking.");
        CloseForm(form);
        Cleanup(dir);
    }

    // ---- INF-27 ------------------------------------------------------------------------------------------------

    private static void ProjectLock()
    {
        string root = TempDir("lock");
        string project = Path.Combine(root, "shared.nbdproj");
        using (MainForm writer = Open())
        {
            writer.LoadDemoDefaultsAndCompute();
            Pump(writer, "SaveToAsync", project);
            CloseForm(writer);
        }
        Require(!File.Exists(ProjectFileLock.LockPathFor(project)), "closing the program left the lock file behind.");

        using Process child = StartChild("hold", root, project);
        Wait(() => File.Exists(Path.Combine(root, "ready.txt")), child, "the child did not open the project.");

        using MainForm form = Open();
        form.PromptAnswer = _ => DialogResult.No;
        Pump(form, "LoadProjectFileAsync", project);
        Require(form.PromptLog.Contains("project-locked") && Get(form, "_design") is null, "a project that is open elsewhere opened without a question.");
        ProjectFileLock? second = ProjectFileLock.TryAcquire(project, out ProjectLockOwner? owner);
        Require(second is null && owner?.User == Environment.UserName && owner.ProcessId == child.Id, "the lock does not name its owner.");

        form.PromptAnswer = _ => DialogResult.Yes;
        Pump(form, "LoadProjectFileAsync", project);
        Require(Get(form, "_design") is not null && Get(form, "_projectPath") is null, "the copy did not open, or it took over the locked file.");
        byte[] before = File.ReadAllBytes(project);
        ExpectFailure(() => Pump(form, "SaveToAsync", project), "a locked project was overwritten by another session.");
        Require(File.ReadAllBytes(project).SequenceEqual(before), "the locked project file changed.");

        child.Kill();
        child.WaitForExit();
        form.PromptLog.Clear();
        Set(form, "_isDirty", false);
        Pump(form, "LoadProjectFileAsync", project);
        Require(form.PromptLog.Count == 0 && (string?)Get(form, "_projectPath") == project, "the lock of a killed session still blocks the project.");
        CloseForm(form);
        Cleanup(root);
    }

    // ---- INF-29 ------------------------------------------------------------------------------------------------

    private static void SwallowedErrors()
    {
        string root = AppPaths.DataRoot;
        string templates = DesignTemplates.GetUserTemplatesFolder();
        DesignTemplates.SaveUserTemplate("Adit", "first", MainForm.CreateDemoReadyInput());
        File.WriteAllText(Path.Combine(templates, "broken.nbtpl"), "{ not json");
        List<DesignTemplate> loaded = DesignTemplates.LoadUserTemplates(out List<string> problems);
        Require(loaded.Count == 1 && loaded[0].FilePath is not null, "the good template did not load with its file.");
        Require(problems.Count == 1 && problems[0].StartsWith("broken.nbtpl", StringComparison.Ordinal), "a broken template file was not reported.");

        // A template folder that cannot be created: the failure reaches the caller.
        AppPaths.UseRoot(Path.Combine(templates, "broken.nbtpl"));
        ExpectFailure(() => DesignTemplates.SaveUserTemplate("X", "", MainForm.CreateDemoReadyInput()), "a template that was not written looked saved.");
        AppPaths.UseRoot(root);

        File.WriteAllText(AppPaths.PreferencesFile, "{ broken");
        MethodInfo load = typeof(UserPreferences).GetMethod("Load", BindingFlags.Static | BindingFlags.NonPublic)!;
        Require(load.Invoke(null, null) is not null && UserPreferences.LastError is not null, "a broken preferences file was not reported.");

        // UI-35: the old program folder is copied once, and only when the new one does not exist.
        string legacy = Path.Combine(root, "old");
        string target = Path.Combine(root, "new");
        Directory.CreateDirectory(Path.Combine(legacy, "templates"));
        File.WriteAllText(Path.Combine(legacy, "templates", "a.nbtpl"), "x");
        Require(AppPaths.MigrateLegacyFolder(legacy, target) && File.Exists(Path.Combine(target, "templates", "a.nbtpl")), "the old program folder was not copied.");
        Require(Directory.Exists(legacy) && !AppPaths.MigrateLegacyFolder(legacy, target), "the migration removed the old folder or ran twice.");
        Cleanup(root);
    }

    // ---- child processes ---------------------------------------------------------------------------------------

    private static Process StartChild(string role, string root, string project)
    {
        ProcessStartInfo info = new(Environment.ProcessPath!) { UseShellExecute = false };
        // "dotnet NepalBlastDesigner.UI.dll" in the build output, the .exe itself when published.
        if (Path.GetFileNameWithoutExtension(Environment.ProcessPath!).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "NepalBlastDesigner.UI.dll"));
        foreach (string a in new[] { ChildSwitch, role, root, project }) info.ArgumentList.Add(a);
        return Process.Start(info)!;
    }

    private static void Child(string[] args)
    {
        ApplicationConfiguration.Initialize();
        (string role, string root, string project) = (args[1], args[2], args[3]);
        AppPaths.UseRoot(root);
        using MainForm form = Open();
        if (role == "crash")
        {
            form.LoadDemoDefaultsAndCompute();
            ((BlastDesign)Get(form, "_design")!).Pattern.Holes[0].Remarks = "typed before the crash";
            Set(form, "_projectPath", project);
            Set(form, "_isDirty", true);
            Pump(form, "AutosaveAsync");
        }
        else
        {
            Pump(form, "LoadProjectFileAsync", project);
        }
        File.WriteAllText(Path.Combine(root, "ready.txt"), "ready");
        Thread.Sleep(TimeSpan.FromSeconds(90)); // the parent kills this process; the limit stops an orphan
    }

    // ---- helpers -----------------------------------------------------------------------------------------------

    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

    private static MainForm Open()
    {
        UiContext();
        MainForm form = new();
        form.Show();
        Application.DoEvents();
        UiContext();
        return form;
    }

    private static void CloseForm(MainForm form)
    {
        Set(form, "_isDirty", false);
        form.Close();
        Application.DoEvents();
    }

    private static void UiContext() => SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

    private static object? Get(object target, string field) =>
        (target.GetType().GetField(field, Private) ?? throw new MissingFieldException(target.GetType().Name, field)).GetValue(target);

    private static void Set(object target, string field, object? value) =>
        (target.GetType().GetField(field, Private) ?? throw new MissingFieldException(target.GetType().Name, field)).SetValue(target, value);

    private static object? Call(object target, string method, params object?[] args)
    {
        MethodInfo info = target.GetType().GetMethod(method, Private) ?? throw new MissingMethodException(target.GetType().Name, method);
        try
        {
            return info.Invoke(target, args);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    private static void Pump(object target, string method, params object?[] args)
    {
        UiContext();
        Task task = (Task)Call(target, method, args)!;
        Stopwatch watch = Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(30)) throw new InvalidOperationException($"Smoke failed: {method} did not finish within 30 s.");
            Application.DoEvents();
            Thread.Sleep(10);
        }
        task.GetAwaiter().GetResult();
    }

    private static string Status(MainForm form) => ((ToolStripStatusLabel)Get(form, "_statusText")!).Text ?? "";

    private static void Wait(Func<bool> condition, Process child, string failure)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (child.HasExited || watch.Elapsed > TimeSpan.FromSeconds(60))
            {
                if (!child.HasExited) child.Kill();
                throw new InvalidOperationException("Smoke failed: " + failure);
            }
            Thread.Sleep(50);
        }
    }

    private static void Require(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException("Smoke failed: " + what);
    }

    private static Exception ExpectFailure(Action action, string what)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
        {
            return ex;
        }
        throw new InvalidOperationException("Smoke failed: " + what);
    }

    private static string TempDir(string name)
    {
        string dir = Path.Combine(Path.GetTempPath(), $"tundra_{name}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void Cleanup(string dir)
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
    }
}
