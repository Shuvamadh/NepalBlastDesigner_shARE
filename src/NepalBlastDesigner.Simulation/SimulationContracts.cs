using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Simulation;

// Contracts between the OpenCourant pipeline (geometry -> mesh -> setup -> solve -> results)
// and the UI. The external solver (OpenCourant, AGPL-3.0) and mesher (Gmsh, GPL) are run as
// separate processes and are never linked or bundled into RoundCAD.

/// <summary>Where the external tools live on this machine. Paths are user-configured.</summary>
public sealed record SimulationToolPaths(
    string OpenCourantRoot,   // folder holding exec/starter_*, exec/engine_*, hm_cfg_files, extlib
    string GmshExecutable);   // gmsh(.exe)

/// <summary>User settings for one run (the "Setup" step).</summary>
public sealed record SimulationSettings
{
    /// <summary>Mesh resolution level this run was built from (see <see cref="FromDesign"/>).</summary>
    public SimulationDetail Detail { get; init; } = SimulationDetail.Normal;

    /// <summary>
    /// Settings for a design: the mesh sizes follow <see cref="DesignInput.SimulationDetail"/> (Coarse 0.03/0.25 m,
    /// Normal 0.02/0.15 m, Fine 0.01/0.10 m near-hole/far). These are numerical-resolution choices, not engineering
    /// values; everything else keeps its default.
    /// </summary>
    public static SimulationSettings FromDesign(DesignInput input)
    {
        SimulationDetail detail = Enum.IsDefined(input.SimulationDetail) ? input.SimulationDetail : SimulationDetail.Normal;
        (double near, double far) = detail switch
        {
            SimulationDetail.Coarse => (0.03, 0.25),
            SimulationDetail.Fine => (0.01, 0.10),
            _ => (0.02, 0.15)
        };
        static double Pick(double v, double lo, double hi, double fallback) => double.IsFinite(v) && v >= lo && v <= hi ? v : fallback;
        SimulationSettings d = new();
        return new SimulationSettings
        {
            Detail = detail, MeshSizeNearHoleM = near, MeshSizeFarM = far,
            Scope = Enum.IsDefined(input.SimulationScope) ? input.SimulationScope : SimulationScope.WholeRound,
            PulseRiseTimeUs = Pick(input.SimulationPulseRiseTimeUs, 1, 1000, d.PulseRiseTimeUs),
            PulseDecayTimeUs = Pick(input.SimulationPulseDecayTimeUs, 10, 20000, d.PulseDecayTimeUs),
            DecouplingGamma = Pick(input.SimulationDecouplingGamma, 1.0, 3.0, d.DecouplingGamma),
            TensileDif = Pick(input.SimulationTensileDif, 1, 10, d.TensileDif),
            WindowAfterDelayMs = Pick(input.SimulationWindowAfterDelayMs, 1, 200, d.WindowAfterDelayMs),
            OuterBoundary = Enum.IsDefined(input.SimulationOuterBoundary) ? input.SimulationOuterBoundary : SimulationOuterBoundary.NonReflecting
        };
    }

    /// <summary>
    /// Fracture-energy (crack-band) regularisation of the Rankine tensile cut-off (default on): the failure stress of a cell wider than
    /// the snap-back width is lowered so that its released energy per crack length equals G_f (Bazant and Oh 1983). Off = the plain
    /// element-size-independent cut-off, kept for comparison runs.
    /// </summary>
    public bool FractureEnergyRegularisation { get; init; } = true;
    /// <summary>Experiment only (default off): also raise the failure stress of cells narrower than the snap-back width to sqrt(2 E' G_f / h) so every cell releases exactly G_f. Changes the rock strength with mesh size; not a design option.</summary>
    public bool FractureEnergyEquivalentStrength { get; init; }

    /// <summary>Which charged holes are loaded (see <see cref="SimulationScope"/>).</summary>
    public SimulationScope Scope { get; init; } = SimulationScope.WholeRound;
    /// <summary>
    /// Start from the virgin rock stress (default off). Deck-writer capability only: NOT mapped from a design input and not shown in the
    /// UI. The Rankine (maximum principal stress) failure criterion no longer deletes cells in compression, but with the stress field on
    /// the simulated cracking is still larger and spreads away from the blast rather than shrinking (see docs/SIMULATION_OPENCOURANT.md).
    /// </summary>
    public bool InSituStress { get; init; }
    /// <summary>Relaxation time before the first pulse when in-situ stress is on, ms. Null = 3 x P-wave double crossing of the model, at least 5 ms.</summary>
    public double? PreRelaxMs { get; init; }
    /// <summary>Overburden depth H for sigma_v = rho g H, m.</summary>
    public double OverburdenDepthM { get; init; } = 100.0;
    /// <summary>Horizontal-to-vertical in-situ stress ratio k.</summary>
    public double StressRatioK { get; init; } = 1.0;
    /// <summary>Decoupling exponent gamma in (d_c/d_h)^(2 gamma) (Jimeno et al. 1995; Persson et al. 1994 use 1.2-1.4).</summary>
    public double DecouplingGamma { get; init; } = BlastLoadModel.ExpansionGamma;
    /// <summary>Dynamic increase factor on the tensile strength; 1.0 = static strength.</summary>
    public double TensileDif { get; init; } = 1.0;
    /// <summary>Outer model boundary.</summary>
    public SimulationOuterBoundary OuterBoundary { get; init; } = SimulationOuterBoundary.NonReflecting;

    /// <summary>Target element size near holes, m.</summary>
    public double MeshSizeNearHoleM { get; init; } = 0.02;
    /// <summary>Target element size far from holes, m.</summary>
    public double MeshSizeFarM { get; init; } = 0.15;
    /// <summary>Rock margin modelled outside the excavation profile, m.</summary>
    public double OuterMarginM { get; init; } = 2.0;
    /// <summary>Simulated time after initiation, ms. Null = last delay + tail.</summary>
    public double? EndTimeMs { get; init; }
    /// <summary>Animation frame interval, ms.</summary>
    public double FrameIntervalMs { get; init; } = 1.0;
    public int Threads { get; init; } = Math.Max(1, Environment.ProcessorCount / 2);
    /// <summary>Rise time constant of the borehole pressure pulse, microseconds (engineering approximation).</summary>
    public double PulseRiseTimeUs { get; init; } = 50;
    /// <summary>Decay time constant of the borehole pressure pulse, microseconds (engineering approximation).</summary>
    public double PulseDecayTimeUs { get; init; } = 1000;
    /// <summary>
    /// When true (default) the solver clock starts at the first charged initiation, so the idle time before it is not
    /// simulated. Frame times are still reported on the design time scale (delay times).
    /// </summary>
    public bool SkipIdleTimeBeforeFirstInitiation { get; init; } = true;
    /// <summary>
    /// Quiet-time compression (default on): each distinct charged delay is simulated for <see cref="WindowAfterDelayMs"/>
    /// (or the gap to the next delay if shorter) and the quiet time beyond it is skipped. Subsumes
    /// <see cref="SkipIdleTimeBeforeFirstInitiation"/>. Engineering approximation: stress waves leave through the
    /// non-reflecting boundary within the window; rock movement and gas flow between delays are not modelled.
    /// </summary>
    public bool CompressQuietTime { get; init; } = true;
    /// <summary>Simulated time after each distinct charged delay when compressing, ms.</summary>
    public double WindowAfterDelayMs { get; init; } = 10.0;
    /// <summary>Tail simulated after the last initiation when EndTimeMs is null, ms.</summary>
    public double TailMs { get; init; } = 5.0;
    /// <summary>Optional run-folder root. Null = a new folder under the user's temp directory.</summary>
    public string? RunFolderRoot { get; init; }
}

/// <summary>One traced input or modelling choice, mirroring BlastDesign.MethodTrace.</summary>
public sealed record SimulationTraceItem(string Name, double Value, string Unit, string Basis, string Source);

/// <summary>Result of the Setup step: everything written to the run folder plus provenance.</summary>
public sealed record SimulationCase(
    string RunFolder,
    string StarterDeckPath,
    string EngineDeckPath,
    int NodeCount,
    int ElementCount,
    double EndTimeMs,
    double EstimatedTimeStepUs,
    IReadOnlyList<SimulationTraceItem> Trace,
    IReadOnlyList<string> Warnings)
{
    /// <summary>Design time (ms) at which the solver clock starts; frame times are solver time + this offset.</summary>
    public double TimeOffsetMs { get; init; }
    /// <summary>Design-time to solver-time map used by the decks (null for cases built without one: solver time = design time - TimeOffsetMs).</summary>
    public SolverTimeline? Timeline { get; init; }
    /// <summary>Simulated (solver) end time, ms. 0 = derive from EndTimeMs - TimeOffsetMs.</summary>
    public double SolverEndMs { get; init; }
    /// <summary>Solver time before the first pulse (in-situ relaxation), ms; already included in <see cref="SolverEndMs"/>. Frames start after it.</summary>
    public double PreRelaxMs { get; init; }
    /// <summary>Charged holes of the model with their design delay, for the result cross-check.</summary>
    public IReadOnlyList<SimulationChargedHole> ChargedHoles { get; init; } = [];
    /// <summary>Holmberg-Persson damage radius of the design (m) for the groups of the charged holes; 0 = unknown.</summary>
    public double DesignDamageRadiusM { get; init; }

    /// <summary>Design time (ms) for a solver time (ms).</summary>
    public double ToDesignMs(double solverMs) => Timeline?.ToDesignMs(Math.Max(0, solverMs - PreRelaxMs)) ?? Math.Max(0, solverMs - PreRelaxMs) + TimeOffsetMs;
    public double EffectiveSolverEndMs => SolverEndMs > 0 ? SolverEndMs : Math.Max(0, EndTimeMs - TimeOffsetMs) + PreRelaxMs;
}

/// <summary>A charged hole as modelled: face-plane centre (m), design delay (ms) and design group name.</summary>
public sealed record SimulationChargedHole(string HoleId, double X, double Y, double DelayMs, string Group);

/// <summary>Simulated crack reach next to the app's own Holmberg-Persson damage radius, side by side.</summary>
public sealed record SimulationCrackCheck(
    double CrackReachP90M,
    double DesignDamageRadiusM,
    int FiredHoleCount,
    int ErodedCellCount,
    IReadOnlyList<(double DelayMs, int ErodedCells)> ErodedCellsByDelay,
    IReadOnlyList<SimulationTraceItem> Trace)
{
    public const string CrackReachName = "Simulated crack reach (p90)";
    public const string DesignRadiusName = "Holmberg-Persson damage radius (design)";
}

public enum SimulationStage { Geometry, Mesh, Setup, Starter, Engine, Results, Done, Failed, Cancelled }

public sealed record SimulationProgress(SimulationStage Stage, double Fraction, string Message);

/// <summary>One animation frame on the 2D face-plane mesh (plane strain).</summary>
public sealed record SimulationFrame(
    double TimeMs,
    float[] NodeX, float[] NodeY,          // deformed node coordinates, m (face plane)
    float[] CellDamage,                     // 0..1 per cell
    bool[] CellEroded,                      // true once the solver deleted the element
    float[] CellVelocity);                  // velocity magnitude per cell, m/s

/// <summary>Result of the Results step.</summary>
public sealed record SimulationResult(
    SimulationCase Case,
    int[][] Cells,                          // node indices per cell (3 or 4)
    IReadOnlyList<SimulationFrame> Frames,
    IReadOnlyList<string> Warnings)
{
    /// <summary>Cross-check of simulated crack reach against the design damage radius; null when no charged hole fired.</summary>
    public SimulationCrackCheck? CrackCheck { get; init; }

    /// <summary>Always shown with results until site calibration exists.</summary>
    public const string IndicativeLabel =
        "Indicative only - not calibrated. 2D plane-strain explicit model of the face; use for comparing designs, not for predicting site overbreak.";
}
