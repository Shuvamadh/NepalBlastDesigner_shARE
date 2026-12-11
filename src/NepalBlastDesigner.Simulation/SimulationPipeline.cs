using System.Globalization;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Simulation;

/// <summary>
/// Facade for the Geometry -> Mesh -> Setup -> Solve -> Results pipeline. OpenCourant and Gmsh run
/// as separate processes; nothing of them is linked or bundled.
/// </summary>
public static class SimulationPipeline
{
    /// <summary>Run all five steps and return the result. Throws <see cref="OperationCanceledException"/> on cancel.</summary>
    public static async Task<SimulationResult> RunAsync(
        BlastDesign design,
        SimulationSettings settings,
        SimulationToolPaths tools,
        IProgress<SimulationProgress>? progress,
        CancellationToken cancellationToken)
    {
        try
        {
            SimulationCase setup = await SetupAsync(design, settings, tools, progress, cancellationToken).ConfigureAwait(false);
            await OpenCourantRunner.RunAsync(setup, tools, settings, progress, cancellationToken).ConfigureAwait(false);
            progress?.Report(new(SimulationStage.Results, 0, "Reading results..."));
            SimulationResult result = await OpenCourantResultReader.ReadAsync(setup, tools, settings, progress, cancellationToken).ConfigureAwait(false);
            progress?.Report(new(SimulationStage.Done, 1, "Simulation finished."));
            return result;
        }
        catch (OperationCanceledException)
        {
            progress?.Report(new(SimulationStage.Cancelled, 0, "Cancelled."));
            throw;
        }
        catch (Exception ex)
        {
            progress?.Report(new(SimulationStage.Failed, 0, ex.Message));
            throw;
        }
    }

    /// <summary>Steps 1-3 only (geometry, mesh, deck writing); used to preview the setup without solving.</summary>
    public static async Task<SimulationCase> SetupAsync(
        BlastDesign design,
        SimulationSettings settings,
        SimulationToolPaths tools,
        IProgress<SimulationProgress>? progress,
        CancellationToken cancellationToken)
    {
        string runFolder = NewRunFolder(settings);
        progress?.Report(new(SimulationStage.Geometry, 0, "Building geometry..."));
        SimulationGeometry geometry = SimulationGeometryBuilder.Build(design, settings);
        progress?.Report(new(SimulationStage.Geometry, 1, $"{geometry.Holes.Count} holes, rock area {geometry.RockAreaM2():0.0} m2"));
        cancellationToken.ThrowIfCancellationRequested();

        progress?.Report(new(SimulationStage.Mesh, 0, "Meshing with Gmsh..."));
        MeshModel mesh = await GmshMesher.MeshAsync(geometry, settings, tools.GmshExecutable, runFolder, null, cancellationToken).ConfigureAwait(false);
        progress?.Report(new(SimulationStage.Mesh, 1, $"{mesh.Cells.Count} cells"));

        progress?.Report(new(SimulationStage.Setup, 0, "Writing OpenCourant decks..."));
        SimulationCase setup = OpenCourantDeckWriter.WriteCase(design, geometry, mesh, settings, runFolder);
        progress?.Report(new(SimulationStage.Setup, 1, $"{setup.ElementCount} elements, dt about {setup.EstimatedTimeStepUs:0.00} us"));
        return setup;
    }

    private static string NewRunFolder(SimulationSettings settings)
    {
        string root = settings.RunFolderRoot ?? Path.Combine(Path.GetTempPath(), "RoundCAD_simulation");
        string folder = Path.Combine(root, DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + "_" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(folder);
        return folder;
    }

    // ---- tool auto-detection -----------------------------------------------------------------

    /// <summary>
    /// Look for OpenCourant and Gmsh: first the copies bundled with the application
    /// (<c>&lt;app folder&gt;/tools/opencourant</c> and <c>tools/gmsh/gmsh.exe</c>), then common install
    /// locations and PATH. Returns null when either is missing. <paramref name="extraSearchRoots"/>,
    /// <paramref name="pathVariable"/> and <paramref name="appBaseDirectory"/> exist so tests can use a fake folder.
    /// </summary>
    public static SimulationToolPaths? DetectTools(IEnumerable<string>? extraSearchRoots = null, string? pathVariable = null, string? appBaseDirectory = null)
    {
        string? oc = DetectOpenCourantRoot(extraSearchRoots, pathVariable, appBaseDirectory);
        string? gmsh = DetectGmsh(extraSearchRoots, pathVariable, appBaseDirectory);
        return oc is null || gmsh is null ? null : new SimulationToolPaths(oc, gmsh);
    }

    public static string? DetectOpenCourantRoot(IEnumerable<string>? extraSearchRoots = null, string? pathVariable = null, string? appBaseDirectory = null)
    {
        // The copy shipped with the application wins over anything installed elsewhere.
        List<string> candidates = [Path.Combine(appBaseDirectory ?? AppContext.BaseDirectory, "tools", "opencourant")];
        foreach (string v in new[] { "OPENCOURANT_PATH", "OPENCOURANT_ROOT" })
        {
            string? e = Environment.GetEnvironmentVariable(v);
            if (!string.IsNullOrWhiteSpace(e)) candidates.Add(e);
        }
        if (extraSearchRoots is not null) candidates.AddRange(extraSearchRoots);
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
        {
            foreach (string drive in new[] { "C:", "D:" })
                candidates.AddRange([$@"{drive}\OpenCourant", $@"{drive}\Tools\OpenCourant", $@"{drive}\Program Files\OpenCourant"]);
            candidates.Add(Path.Combine(home, "OpenCourant"));
            candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenCourant"));
        }
        else
        {
            candidates.AddRange(["/opt/OpenCourant", "/opt/opencourant", "/usr/local/OpenCourant", Path.Combine(home, "OpenCourant"), Path.Combine(home, "opencourant")]);
        }
        // Executables on PATH: the root is the parent of the exec folder.
        foreach (string dir in PathDirs(pathVariable))
            if (Path.GetFileName(dir.TrimEnd(Path.DirectorySeparatorChar, '/')).Equals("exec", StringComparison.OrdinalIgnoreCase))
                candidates.Add(Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar, '/')) ?? dir);

        foreach (string c in candidates.Distinct())
        {
            try { OpenCourantRunner.Locate(c); return c; }
            catch (FileNotFoundException) { }
            // Allow a parent folder holding one OpenCourant package (e.g. C:\Tools with OpenCourant_2026 inside).
            try
            {
                if (Directory.Exists(c))
                    foreach (string sub in Directory.EnumerateDirectories(c, "*penCourant*"))
                    {
                        try { OpenCourantRunner.Locate(sub); return sub; } catch (FileNotFoundException) { }
                    }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return null;
    }

    public static string? DetectGmsh(IEnumerable<string>? extraSearchRoots = null, string? pathVariable = null, string? appBaseDirectory = null)
    {
        string exeName = OperatingSystem.IsWindows() ? "gmsh.exe" : "gmsh";
        // The copy shipped with the application wins over anything installed elsewhere.
        List<string> dirs = [Path.Combine(appBaseDirectory ?? AppContext.BaseDirectory, "tools", "gmsh")];
        if (extraSearchRoots is not null) dirs.AddRange(extraSearchRoots);
        dirs.AddRange(PathDirs(pathVariable));
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
        {
            dirs.AddRange([@"C:\Program Files\gmsh", @"C:\gmsh", @"C:\Tools\gmsh", Path.Combine(home, "gmsh")]);
            try
            {
                foreach (string d in Directory.EnumerateDirectories(@"C:\", "gmsh*")) dirs.Add(d);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        else
        {
            dirs.AddRange(["/usr/bin", "/usr/local/bin", "/opt/gmsh/bin", Path.Combine(home, ".local", "bin")]);
        }
        foreach (string d in dirs.Distinct())
        {
            try
            {
                string p = Path.Combine(d, exeName);
                if (File.Exists(p)) return p;
                if (Directory.Exists(d))
                    foreach (string sub in Directory.EnumerateDirectories(d, "gmsh*"))
                    {
                        string q = Path.Combine(sub, exeName);
                        if (File.Exists(q)) return q;
                        q = Path.Combine(sub, "bin", exeName);
                        if (File.Exists(q)) return q;
                    }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
        }
        return null;
    }

    private static IEnumerable<string> PathDirs(string? pathVariable) =>
        (pathVariable ?? Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
