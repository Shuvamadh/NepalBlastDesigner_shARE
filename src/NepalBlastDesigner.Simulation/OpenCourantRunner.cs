using System.Globalization;
using System.Text.RegularExpressions;

namespace NepalBlastDesigner.Simulation;

/// <summary>Resolved executables of an OpenCourant installation.</summary>
public sealed record OpenCourantExecutables(string Starter, string Engine, string? AnimToVtk, string Root);

/// <summary>Locates the OpenCourant executables, builds the environment and runs Starter then Engine as external processes.</summary>
public static class OpenCourantRunner
{
    public static string PlatformSuffix(bool? windows = null) => (windows ?? OperatingSystem.IsWindows()) ? "win64" : "linux64_gf";

    /// <summary>Find starter/engine/anim_to_vtk under <c>root/exec</c> using the release package names.</summary>
    public static OpenCourantExecutables Locate(string openCourantRoot, bool? windows = null)
    {
        bool win = windows ?? OperatingSystem.IsWindows();
        string exec = Path.Combine(openCourantRoot ?? "", "exec");
        if (!Directory.Exists(exec))
            throw new FileNotFoundException($"OpenCourant 'exec' folder not found under '{openCourantRoot}'.");
        string ext = win ? ".exe" : "";
        string sfx = win ? "win64" : "linux64_gf";
        string? Pick(string stem)
        {
            string p = Path.Combine(exec, $"{stem}_{sfx}{ext}");
            return File.Exists(p) ? p : null;
        }
        string? starter = Pick("starter");
        string? engine = Pick("engine");
        if (starter is null || engine is null)
            throw new FileNotFoundException($"starter_{sfx}{ext} / engine_{sfx}{ext} not found in '{exec}'. Use a double-precision OpenCourant release package.");
        return new OpenCourantExecutables(starter, engine, Pick("anim_to_vtk"), openCourantRoot!);
    }

    /// <summary>Environment variables the Starter, Engine and anim_to_vtk need (RAD_CFG_PATH, RAD_H3D_PATH, threads, library path).</summary>
    public static Dictionary<string, string> BuildEnvironment(string root, int threads, bool? windows = null)
    {
        bool win = windows ?? OperatingSystem.IsWindows();
        Dictionary<string, string> env = new()
        {
            ["RAD_CFG_PATH"] = Path.Combine(root, "hm_cfg_files"),
            ["OMP_NUM_THREADS"] = Math.Max(1, threads).ToString(CultureInfo.InvariantCulture),
        };
        if (win)
        {
            env["RAD_H3D_PATH"] = Path.Combine(root, "extlib", "h3d", "lib", "win64");
            env["KMP_STACKSIZE"] = "400m";
            string add = string.Join(";",
                Path.Combine(root, "extlib", "hm_reader", "win64"),
                Path.Combine(root, "extlib", "h3d", "lib", "win64"),
                Path.Combine(root, "extlib", "intelOneAPI_runtime", "win64"));
            env["PATH"] = add + ";" + (Environment.GetEnvironmentVariable("PATH") ?? "");
        }
        else
        {
            env["RAD_H3D_PATH"] = Path.Combine(root, "extlib", "h3d", "lib", "linux64");
            env["OMP_STACKSIZE"] = "400m";
            string add = string.Join(":",
                Path.Combine(root, "exec"),
                Path.Combine(root, "extlib", "hm_reader", "linux64"),
                Path.Combine(root, "extlib", "h3d", "lib", "linux64"));
            string cur = Environment.GetEnvironmentVariable("LD_LIBRARY_PATH") ?? "";
            env["LD_LIBRARY_PATH"] = string.IsNullOrEmpty(cur) ? add : add + ":" + cur;
        }
        return env;
    }

    private static readonly Regex CycleLine = new(@"\bNC\s*=\s*(\d+)\b.*?\bT\s*=\s*([-+0-9.EeDd]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>Parse an engine output line for the current simulation time in seconds. Pure function.</summary>
    public static bool TryParseEngineTime(string line, out double timeS, out int cycle)
    {
        timeS = 0; cycle = 0;
        if (string.IsNullOrWhiteSpace(line)) return false;
        Match m = CycleLine.Match(line);   // " NC=     100 T= 3.0531E-05 DT= ..." (Engine console, time in the model's time unit, s)
        if (m.Success && TryD(m.Groups[2].Value, out timeS))
        {
            int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out cycle);
            return true;
        }
        return false;
    }

    private static bool TryD(string s, out double v) =>
        double.TryParse(s.Replace('D', 'E').Replace('d', 'e'), NumberStyles.Float, CultureInfo.InvariantCulture, out v);

    /// <summary>Error lines from a Starter/Engine .out listing (those flagged ERROR). Pure function.</summary>
    public static List<string> ExtractErrors(string text)
    {
        List<string> r = [];
        string[] lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string l = lines[i];
            if (l.Contains("** ERROR", StringComparison.OrdinalIgnoreCase) || l.Contains("ERROR ID", StringComparison.OrdinalIgnoreCase) ||
                l.TrimStart().StartsWith("ERROR", StringComparison.Ordinal))
            {
                r.Add(string.Join(" ", lines.Skip(i).Take(4).Select(x => x.Trim()).Where(x => x.Length > 0)));
            }
        }
        return r.Distinct().Take(10).ToList();
    }

    public static async Task RunAsync(
        SimulationCase setup,
        SimulationToolPaths tools,
        SimulationSettings settings,
        IProgress<SimulationProgress>? progress,
        CancellationToken cancellationToken)
    {
        OpenCourantExecutables exe = Locate(tools.OpenCourantRoot);
        Dictionary<string, string> env = BuildEnvironment(exe.Root, settings.Threads);
        string folder = setup.RunFolder;
        string starterDeck = Path.GetFileName(setup.StarterDeckPath);
        string engineDeck = Path.GetFileName(setup.EngineDeckPath);

        progress?.Report(new(SimulationStage.Starter, 0, "Running OpenCourant Starter..."));
        ProcessResult s = await ProcessRunner.RunAsync(exe.Starter,
            ["-i", starterDeck, "-np", "1", "-nthread", settings.Threads.ToString(CultureInfo.InvariantCulture)],
            folder, env, null, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        string rootName = Path.GetFileNameWithoutExtension(starterDeck).Replace("_0000", "");
        string rst = Path.Combine(folder, rootName + "_0000_0001.rst");
        if (s.ExitCode != 0 || !File.Exists(rst))
            throw new InvalidOperationException("OpenCourant Starter failed. " + Diagnose(folder, rootName + "_0000", s.Output));
        progress?.Report(new(SimulationStage.Starter, 1, "Starter finished."));

        progress?.Report(new(SimulationStage.Engine, 0, "Running OpenCourant Engine..."));
        double endS = setup.EffectiveSolverEndMs * 1e-3;
        double lastFrac = 0;
        ProcessResult e = await ProcessRunner.RunAsync(exe.Engine,
            ["-i", engineDeck, "-nthread", settings.Threads.ToString(CultureInfo.InvariantCulture)],
            folder, env, line =>
            {
                if (TryParseEngineTime(line, out double t, out int cycle) && endS > 0)
                {
                    double f = Math.Clamp(t / endS, 0, 1);
                    if (f >= lastFrac)
                    {
                        lastFrac = f;
                        progress?.Report(new(SimulationStage.Engine, f, $"t = {setup.ToDesignMs(t * 1e3):0.00} ms of {setup.EndTimeMs:0.##} ms" + (cycle > 0 ? $", cycle {cycle}" : "")));
                    }
                }
            }, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        bool hasAnim = Directory.EnumerateFiles(folder, rootName + "A*").Any();
        if (e.ExitCode != 0 || !hasAnim)
            throw new InvalidOperationException("OpenCourant Engine failed. " + Diagnose(folder, rootName + "_0001", e.Output));
        progress?.Report(new(SimulationStage.Engine, 1, "Engine finished."));
    }

    private static string Diagnose(string folder, string outStem, string console)
    {
        List<string> errs = [];
        foreach (string f in Directory.EnumerateFiles(folder, outStem + ".out").Concat(Directory.EnumerateFiles(folder, outStem + "*.out")).Distinct())
        {
            try { errs.AddRange(ExtractErrors(File.ReadAllText(f))); } catch (IOException) { }
        }
        errs.AddRange(ExtractErrors(console));
        errs = errs.Distinct().Take(8).ToList();
        return errs.Count > 0 ? "Solver messages: " + string.Join(" | ", errs) : "Last output: " + GmshMesher.Tail(console, 12);
    }
}
