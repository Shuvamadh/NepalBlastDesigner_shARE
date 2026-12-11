using System.Globalization;

namespace NepalBlastDesigner.Simulation;

/// <summary>One parsed legacy-VTK file from anim_to_vtk (a single animation frame).</summary>
public sealed record VtkFrame(
    double TimeS,
    double[] X, double[] Y, double[] Z,
    int[][] Cells,
    IReadOnlyDictionary<string, float[]> CellScalars,
    IReadOnlyDictionary<string, float[]> PointScalars,
    IReadOnlyDictionary<string, float[][]> PointVectors);

/// <summary>Parser for the legacy ASCII VTK files written by anim_to_vtk. Pure function.</summary>
public static class VtkLegacyParser
{
    public static VtkFrame Parse(string text)
    {
        // Token stream: the legacy ASCII format is whitespace separated.
        string[] t = text.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        int p = 0;
        double time = 0;
        double[] x = [], y = [], z = [];
        List<int[]> cells = [];
        List<int> cellTypes = [];
        Dictionary<string, float[]> cellScalars = [], pointScalars = [];
        Dictionary<string, float[][]> pointVectors = [];
        int nPoints = 0, nCells = 0;
        string section = "";

        double D(string s) => double.Parse(s.Replace('D', 'E'), NumberStyles.Float, CultureInfo.InvariantCulture);
        int N(string s) => int.Parse(s, NumberStyles.Integer, CultureInfo.InvariantCulture);

        while (p < t.Length)
        {
            string k = t[p];
            switch (k)
            {
                case "TIME":
                    // TIME 1 1 double <value>
                    time = D(t[p + 4]);
                    p += 5;
                    break;
                case "POINTS":
                    nPoints = N(t[p + 1]);
                    p += 3;
                    x = new double[nPoints]; y = new double[nPoints]; z = new double[nPoints];
                    for (int i = 0; i < nPoints; i++) { x[i] = D(t[p++]); y[i] = D(t[p++]); z[i] = D(t[p++]); }
                    break;
                case "CELLS":
                    nCells = N(t[p + 1]);
                    p += 3;
                    for (int i = 0; i < nCells; i++)
                    {
                        int n = N(t[p++]);
                        int[] c = new int[n];
                        for (int j = 0; j < n; j++) c[j] = N(t[p++]);
                        cells.Add(c);
                    }
                    break;
                case "CELL_TYPES":
                    p += 2;
                    for (int i = 0; i < nCells; i++) cellTypes.Add(N(t[p++]));
                    break;
                case "POINT_DATA": section = "point"; p += 2; break;
                case "CELL_DATA": section = "cell"; p += 2; break;
                case "SCALARS":
                {
                    string name = t[p + 1];
                    int comps = 1;
                    // SCALARS name type [numComp]; then LOOKUP_TABLE name
                    int q = p + 3;
                    if (q < t.Length && t[q] != "LOOKUP_TABLE") { comps = N(t[q]); q++; }
                    q += 2;   // LOOKUP_TABLE default
                    int count = section == "point" ? nPoints : nCells;
                    float[] v = new float[count];
                    for (int i = 0; i < count; i++)
                    {
                        float val = (float)D(t[q]);
                        q += comps;
                        v[i] = val;
                    }
                    (section == "point" ? pointScalars : cellScalars)[name] = v;
                    p = q;
                    break;
                }
                case "VECTORS":
                {
                    string name = t[p + 1];
                    int q = p + 3;
                    int count = section == "point" ? nPoints : nCells;
                    float[][] v = new float[count][];
                    for (int i = 0; i < count; i++) v[i] = [(float)D(t[q++]), (float)D(t[q++]), (float)D(t[q++])];
                    if (section == "point") pointVectors[name] = v;
                    p = q;
                    break;
                }
                default:
                    p++;
                    break;
            }
        }
        if (nPoints == 0 || cells.Count == 0) throw new FormatException("VTK file holds no points or no cells.");
        // Keep only 2D facets (VTK triangle 5 / quad 9); anim_to_vtk also lists 1D/3D/SPH cells.
        List<int> keep = [];
        for (int i = 0; i < cells.Count; i++)
            if (i < cellTypes.Count && (cellTypes[i] == 5 || cellTypes[i] == 9)) keep.Add(i);
        if (keep.Count != cells.Count)
        {
            int[][] kc = keep.Select(i => cells[i]).ToArray();
            Dictionary<string, float[]> filtered = cellScalars.ToDictionary(kv => kv.Key, kv => keep.Select(i => kv.Value[i]).ToArray());
            return new VtkFrame(time, x, y, z, kc, filtered, pointScalars, pointVectors);
        }
        return new VtkFrame(time, x, y, z, cells.ToArray(), cellScalars, pointScalars, pointVectors);
    }
}

/// <summary>Converts Engine animation files to VTK with anim_to_vtk and builds the <see cref="SimulationResult"/>.</summary>
public static class OpenCourantResultReader
{
    public static async Task<SimulationResult> ReadAsync(
        SimulationCase setup,
        SimulationToolPaths tools,
        SimulationSettings settings,
        IProgress<SimulationProgress>? progress,
        CancellationToken cancellationToken)
    {
        OpenCourantExecutables exe = OpenCourantRunner.Locate(tools.OpenCourantRoot);
        List<string> warnings = [];
        string root = OpenCourantDeckWriter.RootName;
        string[] anims = Directory.EnumerateFiles(setup.RunFolder, root + "A???").OrderBy(f => f, StringComparer.Ordinal).ToArray();
        if (anims.Length == 0) throw new InvalidOperationException("The Engine wrote no animation files.");
        if (exe.AnimToVtk is null)
            throw new FileNotFoundException("anim_to_vtk was not found in the OpenCourant exec folder. Install a release package that ships it, or build it from github.com/OpenCourant/Tools (output_converters/anim_to_vtk).");

        Dictionary<string, string> env = OpenCourantRunner.BuildEnvironment(exe.Root, 1);
        List<VtkFrame> vtk = [];
        for (int i = 0; i < anims.Length; i++)
        {
            string vtkPath = Path.Combine(setup.RunFolder, $"{root}_{i + 1:000}.vtk");
            ProcessResult r = await ProcessRunner.RunAsync(exe.AnimToVtk, [Path.GetFileName(anims[i])], setup.RunFolder, env, null, cancellationToken, vtkPath).ConfigureAwait(false);
            if (r.ExitCode != 0) throw new InvalidOperationException($"anim_to_vtk failed on {Path.GetFileName(anims[i])}: {GmshMesher.Tail(r.Output, 5)}");
            vtk.Add(VtkLegacyParser.Parse(await File.ReadAllTextAsync(vtkPath, cancellationToken).ConfigureAwait(false)));
            progress?.Report(new(SimulationStage.Results, (i + 1.0) / anims.Length, $"Converted frame {i + 1} of {anims.Length}"));
        }
        return Build(setup, vtk, warnings);
    }

    /// <summary>Tensile strength (Pa) as written in the deck trace.</summary>
    private static double TensileStrengthPa(SimulationCase c) =>
        c.Trace.FirstOrDefault(t => t.Name == "Tensile strength")?.Value ?? 0;

    /// <summary>Build frames from parsed VTK frames. Pure apart from reading the case trace.</summary>
    public static SimulationResult Build(SimulationCase setup, IReadOnlyList<VtkFrame> vtk, List<string> warnings)
    {
        if (vtk.Count == 0) throw new InvalidOperationException("No frames to read.");
        double ft = TensileStrengthPa(setup);
        int[][] cells = vtk[0].Cells;
        List<SimulationFrame> frames = [];
        float[]? everEroded = null;
        foreach (VtkFrame f in vtk)
        {
            int n = f.X.Length;
            // Face plane: deck Y -> face X, deck Z -> face Y.
            float[] nx = new float[n], ny = new float[n];
            for (int i = 0; i < n; i++) { nx[i] = (float)f.Y[i]; ny[i] = (float)f.Z[i]; }

            float[] vel = new float[f.Cells.Length];
            if (f.PointVectors.TryGetValue(VelocityKey(f), out float[][]? vv))
            {
                for (int c = 0; c < f.Cells.Length; c++)
                {
                    double sum = 0;
                    foreach (int node in f.Cells[c]) sum += Math.Sqrt(vv[node][0] * vv[node][0] + vv[node][1] * vv[node][1] + vv[node][2] * vv[node][2]);
                    vel[c] = (float)(sum / f.Cells[c].Length);
                }
            }

            bool[] eroded = new bool[f.Cells.Length];
            // anim_to_vtk "EROSION_STATUS (0:off, 1:on)": 1 = element active, 0 = deleted by the solver.
            if (f.CellScalars.TryGetValue("EROSION_STATUS", out float[]? er))
                for (int c = 0; c < eroded.Length; c++) eroded[c] = er[c] < 0.5f;
            everEroded ??= new float[eroded.Length];
            for (int c = 0; c < eroded.Length; c++) { if (eroded[c]) everEroded[c] = 1; else if (everEroded[c] > 0) eroded[c] = true; }

            float[] dmg = new float[f.Cells.Length];
            float[]? sig1 = MaxPrincipalStress(f);
            for (int c = 0; c < dmg.Length; c++)
            {
                if (eroded[c]) { dmg[c] = 1f; continue; }
                // Damage = tensile utilisation: in-plane maximum principal stress / tensile strength, 0..1 (1 when deleted).
                if (sig1 is not null && ft > 0)
                    dmg[c] = (float)Math.Clamp(sig1[c] / ft, 0, 1);
            }
            frames.Add(new SimulationFrame(setup.ToDesignMs(f.TimeS * 1e3), nx, ny, dmg, eroded, vel));
        }
        if (vtk.All(v => MaxPrincipalStress(v) is null))
            warnings.Add("No stress components in the animation; damage shows erosion only (0 or 1).");
        return new SimulationResult(setup, cells, frames, warnings) { CrackCheck = CrackReach(setup, cells, frames) };
    }

    /// <summary>
    /// 90th-percentile distance of eroded cells (centroid in the undeformed first frame) from the nearest fired charged-hole centre,
    /// next to the design's Holmberg-Persson damage radius. A cross-check only: nothing is tuned to make the two agree.
    /// </summary>
    public static SimulationCrackCheck? CrackReach(SimulationCase setup, int[][] cells, IReadOnlyList<SimulationFrame> frames)
    {
        if (frames.Count == 0) return null;
        List<SimulationChargedHole> fired = setup.ChargedHoles.Where(h => h.DelayMs < setup.EndTimeMs - 1e-9).ToList();
        if (fired.Count == 0) return null;
        SimulationFrame first = frames[0], last = frames[^1];
        List<double> dists = [];
        for (int c = 0; c < cells.Length && c < last.CellEroded.Length; c++)
        {
            if (!last.CellEroded[c]) continue;
            double cx = cells[c].Average(n => (double)first.NodeX[n]), cy = cells[c].Average(n => (double)first.NodeY[n]);
            dists.Add(fired.Min(h => Math.Sqrt((h.X - cx) * (h.X - cx) + (h.Y - cy) * (h.Y - cy))));
        }
        dists.Sort();
        double p90 = dists.Count == 0 ? 0 : dists[Math.Min(dists.Count - 1, (int)(dists.Count * 0.9))];

        double[] delays = fired.Select(h => h.DelayMs).Distinct().OrderBy(d => d).ToArray();
        double window = setup.Timeline is { Compressed: true } tl ? tl.WindowMs : double.PositiveInfinity;
        List<(double, int)> perDelay = [];
        for (int i = 0; i < delays.Length; i++)
        {
            double next = i + 1 < delays.Length ? delays[i + 1] : setup.EndTimeMs;
            double cutoff = Math.Min(delays[i] + window, next) + 1e-6;
            SimulationFrame? f = frames.LastOrDefault(x => x.TimeMs <= cutoff);
            perDelay.Add((delays[i], f is null ? 0 : f.CellEroded.Count(e => e)));
        }
        double design = setup.DesignDamageRadiusM;
        List<SimulationTraceItem> trace =
        [
            new(SimulationCrackCheck.CrackReachName, p90, "m",
                $"90th percentile of the distance from the nearest fired charged-hole centre to the centroid of each eroded cell ({dists.Count} eroded cells, {fired.Count} fired holes). Engineering approximation: 2D plane-strain erosion criterion, not site calibrated; cell size sets the resolution",
                "OpenCourant result; Engineering approximation"),
            new(SimulationCrackCheck.DesignRadiusName, design, "m",
                "Maximum radius where PPV(r) = critical PPV over the segmented charge column, largest of the groups of the fired holes (BlastDesign.PredictedOutcomes.Damage). Shown beside the simulation; nothing is tuned to make them agree",
                "Holmberg and Persson 1979 damage model (HolmbergPerssonDamageModel)")
        ];
        return new SimulationCrackCheck(p90, design, fired.Count, dists.Count, perDelay, trace);
    }

    private static string VelocityKey(VtkFrame f) =>
        f.PointVectors.Keys.FirstOrDefault(k => k.StartsWith("Vel", StringComparison.OrdinalIgnoreCase)) ?? "Velocity";

    /// <summary>
    /// Largest in-plane principal stress per cell (Pa, tension positive) from the stress components anim_to_vtk writes
    /// for the 2D plane (deck Y and Z), if present.
    /// </summary>
    internal static float[]? MaxPrincipalStress(VtkFrame f)
    {
        float[]? Find(string tag) => f.CellScalars.FirstOrDefault(kv => kv.Key.Contains("Stress_" + tag, StringComparison.OrdinalIgnoreCase)
            && (kv.Key.EndsWith("Stress_" + tag, StringComparison.OrdinalIgnoreCase) || kv.Key.EndsWith("Stress_" + tag + "_", StringComparison.OrdinalIgnoreCase))).Value;
        float[]? yy = Find("Y"), zz = Find("Z"), yz = Find("YZ");
        if (yy is null || zz is null) return null;
        float[] r = new float[yy.Length];
        for (int i = 0; i < r.Length; i++)
        {
            double a = yy[i], b = zz[i], s = yz is null ? 0 : yz[i];
            double m = 0.5 * (a + b), d = Math.Sqrt(0.25 * (a - b) * (a - b) + s * s);
            r[i] = (float)(m + d);
        }
        return r;
    }
}
