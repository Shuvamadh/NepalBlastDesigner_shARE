using System.Globalization;
using System.Text;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Simulation;

/// <summary>Radioss-format Starter and Engine decks for the 2D plane-strain blast model.</summary>
public sealed record OpenCourantDeck(
    string StarterText,
    string EngineText,
    int NodeCount,
    int ElementCount,
    double EndTimeMs,
    double EstimatedTimeStepUs,
    IReadOnlyList<SimulationTraceItem> Trace,
    IReadOnlyList<string> Warnings,
    string LoadScheduleCsv)
{
    public double TimeOffsetMs { get; init; }
    public SolverTimeline? Timeline { get; init; }
    public double SolverEndMs { get; init; }
    /// <summary>Solver time before the first pulse (in-situ relaxation), ms; included in <see cref="SolverEndMs"/>.</summary>
    public double PreRelaxMs { get; init; }
    public IReadOnlyList<SimulationChargedHole> ChargedHoles { get; init; } = [];
    public double DesignDamageRadiusM { get; init; }
}

/// <summary>
/// Writes the Starter (_0000.rad) and Engine (_0001.rad) decks. Radioss 2D elements live in the
/// global Y-Z plane, so face-plane X maps to deck Y and face-plane Y maps to deck Z (X = 0).
/// Units are kg, m, s (stress in Pa).
/// </summary>
public static class OpenCourantDeckWriter
{
    public const string RootName = "blast";
    /// <summary>Radioss input format version written to /BEGIN (selects the keyword formats in hm_cfg_files).</summary>
    public const int DeckVersion = 2026;

    // Elastic liner: yield set far above any borehole pressure so the one-cell ring transmits the wall load like a piston.
    private const double LinerYieldPa = 1e13;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static readonly string B10 = new(' ', 10);
    private static string I(int v) => v.ToString(Inv).PadLeft(10);
    private static string R(double v) => v.ToString("E12", Inv).PadLeft(20);

    // Sources
    private const string SrcPersson = "Persson, Holmberg & Lee 1994, Rock Blasting and Explosives Engineering";
    private const string SrcJimeno = "Jimeno, Jimeno & Carcedo 1995, Drilling and Blasting of Rocks";
    private const string SrcDuvall = "Duvall 1953, Strain-wave shapes in rock near explosions, Geophysics 18(2)";
    private const string SrcBrownHoek = "Brown & Hoek 1978, Trends in relationships between measured in-situ stresses and depth, Int J Rock Mech Min Sci 15(4):211-215";
    private const string SrcDif = "Zhang & Zhao 2014, A review of dynamic experimental techniques and mechanical behaviour of rock materials, Rock Mech Rock Eng 47(4):1411-1478";
    /// <summary>Number of solver cycles over which a failing element's stress is ramped to zero before deletion (/FAIL/GENE1 Nstep, solver default 10): effectively instantaneous deletion, no material softening.</summary>
    private const int GeneFailSteps = 10;
    private const double Gravity = 9.81;
    /// <summary>K_Ic = 0.145 sqrt(m) x sigma_t (empirical correlation as given for Zhang 2002, Int J Rock Mech Min Sci 39:793-806).</summary>
    public const double KicOverTensileSqrtM = 0.145;
    private const int CrackBandFunctId = 80;
    private const string SrcZhang = "Zhang 2002, Int J Rock Mech Min Sci 39:793-806 (K_Ic = 0.145 sqrt(m) x sigma_t)";
    private const string SrcBazant = "Bazant & Oh 1983, Crack band theory for fracture of concrete, Mater Struct 16:155-177";
    private const int InSituFunctId = 90, InSituGrnodBase = 20000, InSituFirstCloadId = 500000, InSituHoleFunctId = 91, InSituHoleGrnodBase = 40000, InSituHoleFirstCloadId = 700000;
    private const string SrcRad = "OpenCourant/Radioss Reference Guide (hm_cfg_files keyword definitions)";

    public static OpenCourantDeck Build(BlastDesign design, SimulationGeometry geometry, MeshModel mesh, SimulationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(design);
        DesignInput inp = design.Input;
        List<SimulationTraceItem> trace = [];
        List<string> warnings = [.. geometry.Warnings];

        // ---- rock properties (DesignInput units: g/cm3, GPa, MPa) -------------------------------
        double rho = inp.RockDensityGcm3 * 1000.0;
        double e = inp.YoungsModulusGpa * 1e9;
        double nu = inp.PoissonsRatio;
        double ucs = inp.UCS * 1e6;
        double ft = inp.TensileStrengthMpa * 1e6;
        if (rho <= 0 || e <= 0 || nu <= 0 || nu >= 0.5 || ucs <= 0 || ft <= 0)
            throw new InvalidOperationException("Rock density, Young's modulus, Poisson's ratio (0-0.5), UCS and tensile strength must all be positive to set up the simulation.");
        double cp = Math.Sqrt(e * (1 - nu) / (rho * (1 + nu) * (1 - 2 * nu)));
        double dif = double.IsFinite(settings.TensileDif) && settings.TensileDif >= 1.0 ? settings.TensileDif : 1.0;
        double sigT = ft * dif;

        trace.Add(new("Rock density", rho, "kg/m3", "Design input (RockDensityGcm3 x 1000)", "DesignInput"));
        trace.Add(new("Young's modulus", e, "Pa", "Design input (YoungsModulusGpa x 1e9); intact-rock value, not rock-mass modulus", "DesignInput"));
        trace.Add(new("Poisson's ratio", nu, "-", "Design input", "DesignInput"));
        trace.Add(new("Uniaxial compressive strength", ucs, "Pa", "Design input; used as the elastic-perfectly-plastic yield stress (pressure-independent von Mises). Engineering approximation: rock yield is pressure dependent.", "DesignInput; model choice " + SrcRad));
        trace.Add(new("Tensile strength", ft, "Pa", "Design input; the static value of the maximum tensile principal stress (Rankine cut-off) at which an element fails", "DesignInput"));
        trace.Add(new("Tensile strength dynamic increase factor", dif, "-", dif == 1.0 ? "DIF = 1: static tensile strength (conservative default; the strain-rate effect is not applied)" : $"DIF = {dif:0.##}: the tensile stress threshold below is the static value x DIF (strain-rate effect on tensile strength); user setting, not site calibrated", dif == 1.0 ? "SimulationSettings.TensileDif" : SrcDif));
        trace.Add(new("Tensile failure stress sigma_p1,max", sigT, "Pa", $"sigma_p1,max = DIF x sigma_t (Rankine maximum principal stress criterion, /FAIL/GENE1 SigP1_max), DIF = {dif:0.##}. Evaluated on the 3D principal stresses of the plane-strain state, so compression alone never fails an element (unlike a principal-strain criterion, whose Poisson lateral strain deleted elements under in-situ compression). Failure is instantaneous: the stress is ramped to zero over {GeneFailSteps} solver cycles and the element is deleted; there is no softening and no mesh regularisation (crack-band / fracture-energy scaling is not applied), so crack width follows the element size. Engineering approximation of tensile fracture", "Rankine 1857 maximum principal stress theory; " + SrcRad));
        trace.Add(new("Wall liner", 1, "cell ring", "Cells touching a charged-hole wall are elastic (same E, nu, rho) and never deleted, so the wall pressure always passes into the rock. Engineering approximation: the crushed zone at the wall is not modelled, so near-wall damage is understated and transmitted stress slightly overstated", "Engineering approximation"));
        trace.Add(new("P-wave speed (plane strain)", cp, "m/s", "c_p = sqrt(E(1-nu)/(rho(1+nu)(1-2nu)))", "Elastic wave theory (constrained modulus)"));

        // ---- time ------------------------------------------------------------------------------
        double lastDelayMs = geometry.Holes.Where(h => h.IsCharged).Select(h => h.DelayMs).DefaultIfEmpty(0).Max();
        double endMs = settings.EndTimeMs ?? (lastDelayMs + settings.TailMs);
        if (endMs <= 0) endMs = Math.Max(1.0, settings.TailMs);
        if (endMs > 1000 && !settings.CompressQuietTime)
            warnings.Add($"End time {endMs:0} ms is very long for an explicit 2D run; set SimulationSettings.EndTimeMs to simulate only the first delays.");
        List<double> chargedDelays = geometry.Holes.Where(h => h.IsCharged).Select(h => h.DelayMs).ToList();
        double firstMs = chargedDelays.DefaultIfEmpty(0).Min();
        if (settings.SkipIdleTimeBeforeFirstInitiation && firstMs >= endMs)
            warnings.Add("The end time is before the first initiation; nothing fires in the simulated window.");
        SolverTimeline timeline = SolverTimeline.Build(chargedDelays, endMs, settings.WindowAfterDelayMs, settings.CompressQuietTime,
            settings.SkipIdleTimeBeforeFirstInitiation && firstMs < endMs);
        double offsetMs = timeline.OffsetMs;
        double solverEndMs = timeline.SolverEndMs;
        // In-situ stress: the drilled holes are unloaded voids, so the pre-stressed field is out of balance at the hole walls at time zero.
        // The blast is shifted by a relaxation period in which that start-up wave leaves through the non-reflecting boundary.
        double relaxMs = 0;
        double frameMs = Math.Max(1e-3, settings.FrameIntervalMs);
        double minEdge = mesh.MinEdgeLength();
        double dtUs = minEdge > 0 ? minEdge / cp * 1e6 : 0;
        if (settings.InSituStress)
        {
            double spanM = Math.Max(mesh.Nodes.Max(n => n.X) - mesh.Nodes.Min(n => n.X), mesh.Nodes.Max(n => n.Y) - mesh.Nodes.Min(n => n.Y));
            relaxMs = settings.PreRelaxMs ?? Math.Max(5.0, 3 * 2 * spanM / cp * 1e3);
            solverEndMs += relaxMs;
            trace.Add(new("In-situ pre-relaxation", relaxMs, "ms", "Time before the first pulse in which the unbalanced stress at the hole walls relaxes and the start-up wave leaves through the non-reflecting boundary: 3 x P-wave double crossing of the model (min 5 ms). Engineering approximation; no frames are written before it", "Engineering approximation"));
        }
        trace.Add(new("Minimum element edge", minEdge, "m", "Shortest cell edge of the generated mesh", "Mesh"));
        trace.Add(new("Estimated critical time step", dtUs, "us", "CFL: min edge / c_p. The solver applies its own scale factor (default 0.9)", "Courant-Friedrichs-Lewy condition"));
        trace.Add(new("End time", endMs, "ms", settings.EndTimeMs is null ? "Last charged delay + tail (design time scale)" : "User setting (design time scale)", "SimulationSettings"));
        trace.Add(new("Solver clock offset", offsetMs, "ms", "First charged initiation; the idle time before it is not simulated. Frame times add this offset back", "SimulationSettings"));
        if (timeline.Compressed)
        {
            const string Approx = "Engineering approximation: stress waves leave through the non-reflecting boundary within the window; rock movement and gas flow between delays are not modelled.";
            trace.Add(new("Quiet-time window after each delay", timeline.WindowMs, "ms", $"Each distinct charged delay is simulated for this long (or the gap to the next delay if shorter). {Approx}", "SimulationSettings.WindowAfterDelayMs; Engineering approximation"));
            trace.Add(new("Quiet time skipped", timeline.SkippedMs, "ms", $"Design end time {endMs:0.##} ms minus simulated solver time {timeline.SolverEndMs:0.##} ms ({timeline.Segments.Count} windows). {Approx}", "SimulationSettings.CompressQuietTime; Engineering approximation"));
            double crossS = 0;
            double span = Math.Max(mesh.Nodes.Max(n => n.X) - mesh.Nodes.Min(n => n.X), mesh.Nodes.Max(n => n.Y) - mesh.Nodes.Min(n => n.Y));
            crossS = 2 * span / cp * 1e3;
            trace.Add(new("P-wave double crossing of the model", crossS, "ms", $"2 x model size {span:0.##} m / c_p; the window should be at least this long for reflected energy to leave. Engineering approximation", "Elastic wave theory; Engineering approximation"));
            if (timeline.WindowMs < crossS)
                warnings.Add($"The quiet-time window ({timeline.WindowMs:0.##} ms) is shorter than a P-wave crossing the model twice ({crossS:0.##} ms); stress waves may still be inside the model when the next delay starts.");
        }
        trace.Add(new("Animation frame interval", frameMs, "ms", $"Simulation detail {settings.Detail}: numerical-resolution choice, not an engineering value", "SimulationSettings"));
        trace.Add(new("Simulation scope", (int)settings.Scope, "-", settings.Scope switch
        {
            SimulationScope.CutOnly => "Cut only: only charged holes of the cut zone are loaded; every other hole is modelled as an unloaded void. Quicker check; the stoping, contour and lifter effects are not simulated",
            SimulationScope.CutAndStoping => "Cut and stoping: charged cut and stoping holes are loaded; the row nearest the contour, contour and lifter holes are unloaded voids. Quicker check",
            _ => "Whole round: every charged hole is loaded"
        }, "SimulationSettings.Scope; engineering choice (no published default)"));
        trace.Add(new("Model", 2, "-", "2D plane strain in the face plane (/ANALY N2D3D = 2); standard simplification in published cut-blasting studies; out-of-plane effects, charge length, stemming and free-face breakout are not modelled", "Engineering approximation"));

        // ---- explosive and load -----------------------------------------------------------------
        ExplosiveProduct ex = inp.ExplosiveSnapshot;
        if (inp.ZoneChargingPlan.Count > 0)
            warnings.Add("Per-zone explosive products are ignored; the main explosive product is used for every hole.");
        if (ex.Density <= 0 || ex.VOD <= 0)
            throw new InvalidOperationException("Explosive density and VOD must be positive to derive the borehole pressure.");
        double pdet = BlastLoadModel.DetonationPressurePa(ex.Density, ex.VOD);
        double pcoupled = BlastLoadModel.CoupledBoreholePressurePa(ex.Density, ex.VOD);
        double riseS = Math.Max(1e-7, settings.PulseRiseTimeUs * 1e-6);
        double decayS = Math.Max(riseS * 2, settings.PulseDecayTimeUs * 1e-6);
        trace.Add(new("Explosive density", ex.Density, "kg/m3", "Design input (explosive snapshot)", "DesignInput"));
        trace.Add(new("Explosive VOD", ex.VOD, "m/s", "Design input (explosive snapshot)", "DesignInput"));
        trace.Add(new("Detonation pressure", pdet, "Pa", "P_det = rho D^2 / 4", SrcPersson + "; " + SrcJimeno));
        trace.Add(new("Coupled borehole pressure", pcoupled, "Pa", "P_b = P_det / 2 for a fully coupled charge", SrcPersson + "; " + SrcJimeno));
        double gamma = double.IsFinite(settings.DecouplingGamma) && settings.DecouplingGamma >= 1.0 ? settings.DecouplingGamma : BlastLoadModel.ExpansionGamma;
        trace.Add(new("Decoupling exponent gamma", gamma, "-", "Pressure reduction (d_c/d_h)^(2 gamma) for decoupled charges; single-stage isentropic expansion; default 1.2, published use 1.2-1.4. Engineering approximation", SrcJimeno + "; " + SrcPersson));
        trace.Add(new("Pulse rise time constant", riseS * 1e6, "us", "Duvall-type double exponential p = P_b (exp(-t/tau_d) - exp(-t/tau_r)) / peak. Engineering approximation, user adjustable, not site-calibrated", SrcDuvall));
        trace.Add(new("Pulse decay time constant", decayS * 1e6, "us", "As above (gas pressure decay). Engineering approximation, user adjustable, not site-calibrated", SrcDuvall));
        trace.Add(new("Pulse peak time", BlastLoadModel.PeakTimeS(riseS, decayS) * 1e6, "us", "t* = ln(beta/alpha)/(beta-alpha)", SrcDuvall));
        trace.Add(new("Load application", 1, "-", "Pressure applied on every charged hole wall (full hole length averaged, plane strain). No explosive ALE, no gas flow into cracks. Engineering approximation", "Engineering approximation"));

        // ---- nodes: only those referenced by cells ---------------------------------------------
        // The mesher occasionally leaves a few cells inside a hole void (centroid inside the circle, or a corner node more than 3 % of the radius inside it).
        // They would be solid rock inside an empty hole, so they are dropped; the wall is then the free edge of the remaining cells.
        Dictionary<int, MeshNode> allNodes = mesh.Nodes.ToDictionary(n => n.Id);
        bool InsideHole(double x, double y, double factor) => geometry.Holes.Any(h => Math.Sqrt((x - h.X) * (x - h.X) + (y - h.Y) * (y - h.Y)) < h.RadiusM * factor);
        List<MeshCell> meshCells = mesh.Cells.Where(c => !(InsideHole(c.NodeIds.Average(n => allNodes[n].X), c.NodeIds.Average(n => allNodes[n].Y), 0.999)
            || c.NodeIds.Any(n => InsideHole(allNodes[n].X, allNodes[n].Y, 0.97)))).ToList();
        if (meshCells.Count < mesh.Cells.Count)
            warnings.Add($"{mesh.Cells.Count - meshCells.Count} mesh cells lying inside a hole void (mesher artefact) were dropped.");
        HashSet<int> used = [.. meshCells.SelectMany(c => c.NodeIds)];
        List<MeshNode> nodes = mesh.Nodes.Where(n => used.Contains(n.Id)).OrderBy(n => n.Id).ToList();
        Dictionary<int, MeshNode> byId = nodes.ToDictionary(n => n.Id);
        (List<MeshCell> allQuads, List<MeshCell> allTris, int split) = RepairCells(meshCells, byId);
        // Liner: every cell touching the wall of a charged hole, so the wall load always has attached elements.
        HashSet<int> wallNodes = [.. geometry.Holes.Where(h => h.IsCharged).SelectMany(h => mesh.LinesOf(MeshTags.Hole(h.Index))).SelectMany(l => new[] { l.NodeA, l.NodeB })];
        bool Liner(MeshCell c) => c.NodeIds.Any(wallNodes.Contains);
        List<MeshCell> quads = allQuads.Where(c => !Liner(c)).ToList(), linerQuads = allQuads.Where(Liner).ToList();
        List<MeshCell> tris = allTris.Where(c => !Liner(c)).ToList(), linerTris = allTris.Where(Liner).ToList();
        if (split > 0)
            warnings.Add($"{split} distorted (non-convex) quads from the mesher were split into two triangles each so the solver accepts them.");
        if (allTris.Count > 2 * split)
            warnings.Add($"{allTris.Count - 2 * split} triangular cells present; they are written as /TRIA elements (less accurate than quads).");

        // ---- fracture-energy (crack-band) regularisation of the tensile cut-off ----------------------------
        double kic = KicOverTensileSqrtM * ft;                       // Pa sqrt(m)
        double ePlane = e / (1 - nu * nu);
        double gf = kic * kic / ePlane;                               // J/m2, plane-strain LEFM: G = K^2 (1-nu^2)/E
        double hSnap = 2 * ePlane * gf / (sigT * sigT);              // widest element with a stable linear softening branch (Bazant & Oh 1983)
        trace.Add(new("Fracture toughness K_Ic", kic, "Pa sqrt(m)", $"K_Ic = {KicOverTensileSqrtM} sqrt(m) x sigma_t (static tensile strength); empirical correlation for intact rock", SrcZhang));
        trace.Add(new("Fracture energy G_f", gf, "J/m2", "G_f = K_Ic^2 (1 - nu^2) / E (plane-strain linear elastic fracture mechanics); static value, no rate effect", "Irwin LEFM; " + SrcZhang));
        trace.Add(new("Crack-band snap-back width", hSnap, "m", $"h* = 2 E' G_f / sigma_t,eff^2 with E' = E/(1-nu^2). An element wider than h* cannot soften linearly: its softening strain 2 G_f/(sigma_t h) would be below the elastic limit strain sigma_t/E' (snap-back)", SrcBazant));
        List<(double X, double Y)> sizeFn = [];
        if (settings.FractureEnergyRegularisation)
        {
            // Radioss measures the element size as DELTAX = area / longest side-or-diagonal (qdlen2), i.e. h / sqrt(2) for a square cell of width h.
            // Crack band width h = sqrt(area) = sqrt(2) DELTAX (exact for squares; engineering approximation for distorted cells and triangles).
            List<double> hs = [];
            foreach (MeshCell c in allQuads.Concat(allTris).Where(c => !Liner(c)))
            {
                double a = 0;
                for (int i = 0; i < c.NodeIds.Length; i++)
                {
                    MeshNode p0 = byId[c.NodeIds[i]], p1 = byId[c.NodeIds[(i + 1) % c.NodeIds.Length]];
                    a += p0.X * p1.Y - p1.X * p0.Y;
                }
                hs.Add(Math.Sqrt(Math.Abs(a) / 2));
            }
            if (hs.Count > 0)
            {
                double hLo = hs.Min() * 0.7, hHi = hs.Max() * 1.4;
                const int n = 40;
                for (int i = 0; i < n; i++)
                {
                    double h = hLo * Math.Pow(hHi / hLo, i / (double)(n - 1));
                    double sigF = settings.FractureEnergyEquivalentStrength ? Math.Sqrt(2 * ePlane * gf / h) : Math.Min(sigT, Math.Sqrt(2 * ePlane * gf / h));   // brittle drop dissipating G_f over the band width h
                    sizeFn.Add((h / Math.Sqrt(2), sigF / sigT));
                }
                trace.Add(new("Crack-band element size range", hs.Min(), "m", $"Smallest rock cell width sqrt(area) = {hs.Min():0.###} m, largest {hs.Max():0.###} m, median {hs.OrderBy(x => x).ElementAt(hs.Count / 2):0.###} m", "Mesh"));
                trace.Add(new("Crack-band tensile failure stress (largest cell)", Math.Min(sigT, Math.Sqrt(2 * ePlane * gf / hs.Max())), "Pa", "sigma_f(h) = min(sigma_t,eff, sqrt(2 E' G_f / h)): the element drops instantly, and the elastic energy h sigma_f^2/(2E') released per unit crack length equals G_f for every cell wider than h*. Applied through /FAIL/GENE1 fct_IDel (SigP1_max x f(element size)); OpenCourant has no built-in softening law with fracture energy, so this snap-back-limited brittle crack band is the energy-consistent form at these cell sizes. Cells narrower than h* keep sigma_t and release less than G_f. Engineering approximation", SrcBazant + "; Rots et al. 1985 (crack band element size limit)"));
            }
        }

        // ---- Starter deck -----------------------------------------------------------------------
        StringBuilder st = new();
        st.AppendLine("#RADIOSS STARTER");
        st.AppendLine("# Generated by RoundCAD (NepalBlastDesigner) simulation pipeline. Units: kg, m, s.");
        st.AppendLine("# 2D plane strain; face-plane X -> deck Y, face-plane Y -> deck Z.");
        st.AppendLine("/BEGIN");
        st.AppendLine(RootName);
        st.AppendLine($"{I(DeckVersion)}{I(0)}");
        st.AppendLine("                  kg                   m                   s");
        st.AppendLine("                  kg                   m                   s");
        st.AppendLine("/ANALY");
        st.AppendLine("#    N2D3D             IPARITH");
        st.AppendLine($"{I(2)}          {I(0)}");
        // Material 1: intact rock with the Rankine maximum-principal-stress tension cut-off. Material 2: the one-element liner against
        // charged-hole walls, same elastic law (very high yield) with no failure card at all (see the trace).
        void WriteRock(int id, string title, double yield, double? tensileStress, int sizeFnId = 0)
        {
            st.AppendLine($"/MAT/PLAS_JOHNS/{id}");
            st.AppendLine(title);
            st.AppendLine("#              RHO_I");
            st.AppendLine(R(rho));
            st.AppendLine("#                  E                  Nu     Iflag    flagVP");
            st.AppendLine($"{R(e)}{R(nu)}{I(0)}{I(0)}");
            st.AppendLine("#                  a                   b                   n           EPS_p_max            SIG_max0");
            st.AppendLine($"{R(yield)}{R(0)}{R(1)}{R(0)}{R(0)}");
            st.AppendLine("#                  c           EPS_DOT_0       ICC   Fsmooth               F_cut               Chard");
            st.AppendLine($"{R(0)}{R(0)}{I(0)}{I(0)}{R(0)}{R(0)}");
            st.AppendLine("#                  m              T_melt              rhoC_p                 T_r");
            st.AppendLine($"{R(0)}{R(0)}{R(0)}{R(0)}");
            if (tensileStress is double sp1)
            {
                // /FAIL/GENE1, radioss2025 layout (fail_gene1.cfg): only SigP1_max is active; every other criterion is left at 0 (= off).
                string z20 = R(0);
                st.AppendLine($"/FAIL/GENE1/{id}");
                st.AppendLine("#               Pmin                Pmax           SigP1_max            Time_max               dtmin");
                st.AppendLine($"{z20}{z20}{R(sp1)}{z20}{z20}");
                st.AppendLine("# fct_IDsm                    Eps_dot_sm             Sig_max                Sigr                   K");
                st.AppendLine($"{I(0)}{B10}{z20}{z20}{z20}{z20}");
                st.AppendLine("# fct_IDps                    Eps_dot_ps             Eps_max             Eps_eff             Eps_vol");
                st.AppendLine($"{I(0)}{B10}{z20}{z20}{z20}{z20}");
                st.AppendLine("#            Eps_min               Eps_s fct_IDg12 fct_IDg13 fct_IDe1c");
                st.AppendLine($"{z20}{z20}{I(0)}{I(0)}{I(0)}");
                st.AppendLine("#tab_IDfld      Itab         Eps_dot_fld     Nstep   Ismooth   Istrain                      Thinning");
                st.AppendLine($"{I(0)}{I(0)}{z20}{I(GeneFailSteps)}{I(0)}{I(0)}{B10}{z20}");
                st.AppendLine("#            Volfrac          Pthickfail       NCS                      Temp_max                      FAILIP");
                st.AppendLine($"{z20}{z20}{I(1)}{B10}{z20}{I(1)}");
                st.AppendLine("# fct_IDel                     Fscale_el              El_ref");
                st.AppendLine($"{I(sizeFnId)}{B10}{R(1)}{R(1)}");
            }
        }
        WriteRock(1, "Rock (elastic-perfectly-plastic, yield = UCS; Rankine tensile-stress failure)", ucs, sigT, sizeFn.Count > 0 ? CrackBandFunctId : 0);
        WriteRock(2, "Wall liner (elastic; never deleted)", LinerYieldPa, null);
        if (sizeFn.Count > 0)
        {
            st.AppendLine($"/FUNCT/{CrackBandFunctId}");
            st.AppendLine("Crack-band element size factor (x = DELTAX in m, y = sigma_f / sigma_t)");
            st.AppendLine("#                  X                   Y");
            foreach ((double x, double y) in sizeFn) st.AppendLine($"{R(x)}{R(y)}");
        }
        st.AppendLine("/PROP/SOLID/1");
        st.AppendLine("Rock plane-strain solid");
        st.AppendLine("#   Isolid    Ismstr      Iale     Icpre  Itetra10     Inpts   Itetra4    Iframe                  Dn");
        st.AppendLine($"{I(0)}{I(0)}{I(0)}{I(0)}{I(0)}{I(0)}{I(0)}{I(0)}{R(0)}");
        st.AppendLine("#                 qa                  qb                   h              Lambda                  Mu");
        st.AppendLine($"{R(0)}{R(0)}{R(0)}{R(0)}{R(0)}");
        st.AppendLine("#         deltaT_min            vdef_min            vdef_max             ASP_max             COL_min");
        st.AppendLine($"{R(0)}{R(0)}{R(0)}{R(0)}{R(0)}");
        st.AppendLine("#     Ndir sphpartID  Icontrol");
        st.AppendLine($"{I(0)}{I(0)}{I(0)}");
        st.AppendLine("/PART/1");
        st.AppendLine("Rock");
        st.AppendLine($"{I(1)}{I(1)}{I(0)}");
        st.AppendLine("/PART/2");
        st.AppendLine("Wall liner");
        st.AppendLine($"{I(1)}{I(2)}{I(0)}");

        st.AppendLine("/NODE");
        for (int i = 0; i < nodes.Count; i++)
            st.AppendLine($"{I(nodes[i].Id)}{R(0)}{R(nodes[i].X)}{R(nodes[i].Y)}");
        foreach ((int part, List<MeshCell> qs, List<MeshCell> ts) in new[] { (1, quads, tris), (2, linerQuads, linerTris) })
        {
            if (qs.Count > 0)
            {
                st.AppendLine($"/QUAD/{part}");
                foreach (MeshCell c in qs)
                    st.AppendLine($"{I(c.Id)}{I(c.NodeIds[0])}{I(c.NodeIds[1])}{I(c.NodeIds[2])}{I(c.NodeIds[3])}");
            }
            if (ts.Count > 0)
            {
                st.AppendLine($"/TRIA/{part}");
                foreach (MeshCell c in ts)
                    st.AppendLine($"{I(c.Id)}{I(c.NodeIds[0])}{I(c.NodeIds[1])}{I(c.NodeIds[2])}");
            }
        }

        // Outer boundary: non-reflecting boundary condition on its node group.
        const int outerGrp = 10;
        List<int> outerNodes = mesh.LinesOf(MeshTags.OuterBoundary).SelectMany(l => new[] { l.NodeA, l.NodeB }).Distinct().OrderBy(x => x).ToList();
        if (outerNodes.Count > 0)
        {
            st.AppendLine($"/GRNOD/NODE/{outerGrp}");
            st.AppendLine("Outer boundary nodes");
            AppendIds(st, outerNodes);
            if (settings.OuterBoundary == SimulationOuterBoundary.Fixed)
            {
                st.AppendLine("/BCS/1");
                st.AppendLine("Fixed outer boundary");
                st.AppendLine("#  Tra rot   skew_ID  grnod_ID");
                st.AppendLine($"   111 000{I(0)}{I(outerGrp)}");
                trace.Add(new("Outer boundary", outerNodes.Count, "nodes", "Fixed boundary (/BCS, all translations held): stress waves reflect back into the model. Conservative for crack-growth studies; reflected tensile waves can add spurious damage. Engineering choice", SrcRad));
                warnings.Add("Fixed outer boundary: stress waves reflect from the model edge and can add damage that a real rock mass would not show.");
            }
            else
            {
                st.AppendLine("/BCS/NRF/1");
                st.AppendLine("Non-reflecting outer boundary");
                st.AppendLine(I(outerGrp));
                trace.Add(new("Outer boundary", outerNodes.Count, "nodes", "Non-reflecting boundary (/BCS/NRF) so the stress wave leaves the model instead of reflecting back. Radioss implements it as a viscous (impedance) boundary; engineering approximation for oblique and surface waves", SrcRad));
            }
        }
        else
        {
            warnings.Add("No outer-boundary nodes found in the mesh; the model boundary is free (stress waves will reflect).");
        }

        // In-situ stress: initial stress in every cell plus constant outer-boundary tractions that keep the field in equilibrium.
        if (settings.InSituStress)
        {
            double depth = Math.Max(0, settings.OverburdenDepthM), kRatio = settings.StressRatioK;
            double sv = rho * Gravity * depth, sh = kRatio * sv, sOut = nu * (sv + sh);
            trace.Add(new("In-situ vertical stress", sv, "Pa", $"sigma_v = rho g H = {rho:0} kg/m3 x {Gravity} m/s2 x {depth:0.#} m (Brown & Hoek 1978 average 0.027 MPa/m); compression", SrcBrownHoek));
            trace.Add(new("In-situ stress ratio k", kRatio, "-", "Face-plane horizontal stress = k x sigma_v; default 1.0 (hydrostatic). The tunnel axis is taken horizontal and the horizontal stress azimuth relative to it is ignored", SrcBrownHoek));
            trace.Add(new("In-situ horizontal stress", sh, "Pa", "sigma_h = k sigma_v in the face plane; compression", SrcBrownHoek));
            trace.Add(new("In-situ out-of-plane stress", sOut, "Pa", "sigma_axial = nu (sigma_h + sigma_v), the plane-strain value (zero axial strain); engineering approximation", "Plane-strain elasticity; Engineering approximation"));
            if (depth > 0)
            {
                double kLow = 100.0 / depth + 0.3, kHigh = 1500.0 / depth + 0.5;
                if (kRatio < kLow || kRatio > kHigh)
                    warnings.Add($"The stress ratio k = {kRatio:0.##} lies outside the Brown & Hoek (1978) envelope {kLow:0.##} to {kHigh:0.##} for {depth:0.#} m depth.");
            }
            trace.Add(new("In-situ stress application", 1, "-", "/INIQUA/STRESS gives every cell the virgin stress. Constant outer-boundary forces (" + (settings.OuterBoundary == SimulationOuterBoundary.Fixed ? "not needed: the fixed boundary carries the load" : "/CLOAD on the non-reflecting boundary nodes, the usual applied-stress plus Lysmer-Kuhlemeyer dashpot far field") + ") keep the far field in equilibrium. Every drilled hole wall carries the virgin traction at time zero (so the initial state is in exact equilibrium and nothing is deleted or moving) and that traction is released smoothly over the first half of the pre-relaxation period (quasi-static drilling), after which the stress field is the elastic Kirsch-type state round the holes; the blast starts only after the pre-relaxation. Engineering approximation: linear elastic initial state, holes drilled at once, no excavation sequence", "OpenCourant/Radioss /INIQUA/STRESS, /CLOAD; Engineering approximation"));
            st.AppendLine("/INIQUA/STRESS");
            st.AppendLine("#  quad_ID                         SIGMA_y             SIGMA_z             SIGMA_x            SIGMA_xy");
            // Column order of the 2D quad card: in-plane y (= face X, horizontal), in-plane z (= face Y, vertical), then out-of-plane x. Verified on a test deck
            // with failure switched off and the boundary and hole-wall forces held: this order leaves the model at rest (max velocity 0.03 m/s after 1.5 ms
            // against 0.5 m/s for the order x, y, z the card definition suggests). Compression is negative.
            foreach (MeshCell c in allQuads.Concat(allTris).OrderBy(c => c.Id))
                st.AppendLine($"{I(c.Id)}{B10}{R(-sh)}{R(-sv)}{R(-sOut)}{R(0)}");
            // /MAT/PLAS_JOHNS (Radioss law 2, engine m2law) keeps only the deviatoric part of the initial stress: it recomputes the pressure every
            // cycle as K x mu, mu = rho/rho0 - 1 (volumetric strain), and discards the pressure of /INIQUA/STRESS. The mean stress is therefore
            // imposed through the initial density: mu0 = p0 / K, rho_init = rho0 (1 + mu0). Without it the hydrostatic part of the virgin
            // stress was silently dropped and the boundary forces were out of balance with the cells (see docs).
            double bulk = e / (3 * (1 - 2 * nu)), meanP = (sh + sv + sOut) / 3, rhoIni = rho * (1 + meanP / bulk);
            trace.Add(new("In-situ initial density", rhoIni, "kg/m3", $"rho_init = rho0 (1 + p0/K) with mean stress p0 = (sigma_h + sigma_v + sigma_axial)/3 = {meanP / 1e6:0.00} MPa and K = E/(3(1-2 nu)) = {bulk / 1e9:0.0} GPa: the law takes pressure = K (rho/rho0 - 1), so the density carries the hydrostatic part of the virgin stress, /INIQUA/STRESS only its deviator", "OpenCourant engine m2law (pressure from volumetric strain); linear elasticity"));
            st.AppendLine("/INIQUA/DENS");
            st.AppendLine("#  quad_ID                           value");
            foreach (MeshCell c in allQuads.Concat(allTris).OrderBy(c => c.Id))
                st.AppendLine($"{I(c.Id)}{B10}{R(rhoIni)}");
            // Hole walls: virgin traction t = sigma_c . n_in on the rock (n_in points from the void into the rock), released by a half-cosine ramp.
            {
                double rampS = relaxMs * 0.5e-3;
                st.AppendLine($"/FUNCT/{InSituHoleFunctId}");
                st.AppendLine("In-situ hole-wall traction release (half cosine)");
                st.AppendLine("#                  X                   Y");
                const int rp = 24;
                for (int i = 0; i <= rp; i++)
                    st.AppendLine($"{R(rampS * i / rp)}{R(0.5 * (1 + Math.Cos(Math.PI * i / rp)))}");
                st.AppendLine($"{R(1e3)}{R(0)}");
                // Free edges of the final cell set that are not on the outer boundary = every hole wall as it is actually meshed (this includes the few
                // cells the mesher leaves on the void side of a wall, which a hole-circle formula would load in the wrong direction).
                HashSet<(int, int)> outerPairs = [.. mesh.LinesOf(MeshTags.OuterBoundary).Select(l => l.NodeA < l.NodeB ? (l.NodeA, l.NodeB) : (l.NodeB, l.NodeA))];
                Dictionary<(int, int), int> edgeCount = [];
                foreach (MeshCell c in allQuads.Concat(allTris))
                    for (int i = 0; i < c.NodeIds.Length; i++)
                    {
                        int u = c.NodeIds[i], v = c.NodeIds[(i + 1) % c.NodeIds.Length];
                        (int, int) key = u < v ? (u, v) : (v, u);
                        edgeCount[key] = edgeCount.GetValueOrDefault(key) + 1;
                    }
                List<MeshLine> freeHoleEdges = edgeCount.Where(kv => kv.Value == 1 && !outerPairs.Contains(kv.Key)).OrderBy(kv => kv.Key)
                    .Select((kv, i) => new MeshLine(i + 1, 0, kv.Key.Item1, kv.Key.Item2)).ToList();
                int hg = InSituHoleGrnodBase, hc = InSituHoleFirstCloadId;
                foreach (KeyValuePair<int, (double Fx, double Fy)> nf in OuterBoundaryForces(freeHoleEdges, allQuads.Concat(allTris).ToList(), byId, sh, sv).OrderBy(k => k.Key))
                {
                    st.AppendLine($"/GRNOD/NODE/{hg}");
                    st.AppendLine($"In-situ hole wall node {nf.Key}");
                    st.AppendLine(I(nf.Key));
                    foreach ((string dir, double comp) in new[] { ("Y", nf.Value.Fx), ("Z", nf.Value.Fy) })
                    {
                        if (Math.Abs(comp) < 1e-9) continue;
                        st.AppendLine($"/CLOAD/{hc++}");
                        st.AppendLine("In-situ hole-wall traction");
                        st.AppendLine("#funct_IDT       Dir   skew_ID sensor_ID  grnod_ID   Itypfun             Ascalex             Fscaley");
                        st.AppendLine($"{I(InSituHoleFunctId)}{dir.PadLeft(10)}{I(0)}{I(0)}{I(hg)}{I(0)}{R(1.0)}{R(comp)}");
                    }
                    hg++;
                }
            }
            if (settings.OuterBoundary != SimulationOuterBoundary.Fixed && outerNodes.Count > 0)
            {
                Dictionary<int, (double Fx, double Fy)> bf = OuterBoundaryForces(mesh.LinesOf(MeshTags.OuterBoundary).ToList(), meshCells, byId, sh, sv);
                st.AppendLine($"/FUNCT/{InSituFunctId}");
                st.AppendLine("In-situ boundary force (constant)");
                st.AppendLine("#                  X                   Y");
                st.AppendLine($"{R(0)}{R(1)}");
                st.AppendLine($"{R(1e3)}{R(1)}");
                int g = InSituGrnodBase, cl = InSituFirstCloadId;
                foreach (KeyValuePair<int, (double Fx, double Fy)> nf in bf.OrderBy(k => k.Key))
                {
                    st.AppendLine($"/GRNOD/NODE/{g}");
                    st.AppendLine($"In-situ boundary node {nf.Key}");
                    st.AppendLine(I(nf.Key));
                    foreach ((string dir, double comp) in new[] { ("Y", nf.Value.Fx), ("Z", nf.Value.Fy) })
                    {
                        if (Math.Abs(comp) < 1e-9) continue;
                        st.AppendLine($"/CLOAD/{cl++}");
                        st.AppendLine("In-situ boundary force");
                        st.AppendLine("#funct_IDT       Dir   skew_ID sensor_ID  grnod_ID   Itypfun             Ascalex             Fscaley");
                        st.AppendLine($"{I(InSituFunctId)}{dir.PadLeft(10)}{I(0)}{I(0)}{I(g)}{I(0)}{R(1.0)}{R(comp)}");
                    }
                    g++;
                }
            }
        }

        // Hole walls. Radioss /PLOAD works on 3-4 node faces only (no 2-node 2D segments), so the wall pressure is
        // applied as equivalent nodal forces (/CLOAD): F_node = P x sum over the two adjacent wall segments of
        // (half the segment length x its normal into the rock) x 1 m plane-strain thickness. The force direction is
        // fixed in space (not follower), an engineering approximation for the small wall movement before failure.
        int funcId = 100, grnodId = 10000, cloadId = 1;
        StringBuilder funcs = new();
        List<string> sched = ["hole;x_m;y_m;delay_ms;charge_kg;hole_dia_mm;charge_dia_mm;coupling_factor;peak_pressure_MPa"];
        int loaded = 0, cloads = 0;
        double maxEndS = solverEndMs * 1e-3;
        foreach (SimulationHole h in geometry.Holes.Where(h => h.IsCharged))
        {
            List<MeshLine> walls = mesh.LinesOf(MeshTags.Hole(h.Index)).Where(l => byId.ContainsKey(l.NodeA) && byId.ContainsKey(l.NodeB)).ToList();
            if (walls.Count == 0)
            {
                warnings.Add($"Hole {h.HoleId} has no wall segments in the mesh and receives no load.");
                continue;
            }
            double pb = BlastLoadModel.BoreholePressurePa(ex.Density, ex.VOD, h.ChargeDiameterMm, h.DiameterMm, gamma);
            double dec = BlastLoadModel.DecouplingFactor(h.ChargeDiameterMm, h.DiameterMm, gamma);
            double delayS = (timeline.ToSolverMs(h.DelayMs) + relaxMs) * 1e-3;
            int fId = funcId++;

            foreach (KeyValuePair<int, (double Fx, double Fy)> nf in NodalWallForces(walls, byId, h).OrderBy(k => k.Key))
            {
                // face-plane X is deck Y, face-plane Y is deck Z
                (string dir, double comp)[] parts = [("Y", nf.Value.Fx * pb), ("Z", nf.Value.Fy * pb)];
                int grp = grnodId++;
                st.AppendLine($"/GRNOD/NODE/{grp}");
                st.AppendLine($"Wall node {nf.Key} {h.HoleId}");
                st.AppendLine(I(nf.Key));
                foreach ((string dir, double comp) in parts)
                {
                    if (Math.Abs(comp) < 1e-9) continue;
                    st.AppendLine($"/CLOAD/{cloadId++}");
                    st.AppendLine($"Borehole pressure {h.HoleId}");
                    st.AppendLine("#funct_IDT       Dir   skew_ID sensor_ID  grnod_ID   Itypfun             Ascalex             Fscaley");
                    st.AppendLine($"{I(fId)}{dir.PadLeft(10)}{I(0)}{I(0)}{I(grp)}{I(0)}{R(1.0)}{R(comp)}");
                    cloads++;
                }
            }

            funcs.AppendLine($"/FUNCT/{fId}");
            funcs.AppendLine($"Pulse {h.HoleId}");
            funcs.AppendLine("#                  X                   Y");
            funcs.AppendLine($"{R(0)}{R(0)}");
            double tail = Math.Max(0, maxEndS - delayS);
            if (delayS < maxEndS)
            {
                if (delayS > 0) funcs.AppendLine($"{R(delayS)}{R(0)}");
                foreach ((double t, double v) in BlastLoadModel.PulseTable(riseS, decayS, Math.Max(tail, 10 * riseS)).Skip(1))
                    funcs.AppendLine($"{R(delayS + t)}{R(v)}");
            }
            else
            {
                funcs.AppendLine($"{R(delayS + 1.0)}{R(0)}");
            }
            sched.Add(string.Join(";", h.HoleId, F(h.X), F(h.Y), F(h.DelayMs), F(h.ChargeKg), F(h.DiameterMm), F(h.ChargeDiameterMm), F(dec), F(pb / 1e6)));
            trace.Add(new($"Borehole peak pressure {h.HoleId}", pb, "Pa",
                $"P_b = P_det/2 x (d_c/d_h)^(2 gamma) = {pcoupled / 1e6:0.0} MPa x {dec:0.000}; d_c {h.ChargeDiameterMm:0.#} mm, d_h {h.DiameterMm:0.#} mm; starts at {h.DelayMs:0.#} ms (design time); peak pressure well above rock strength, so the near-hole zone is nominal",
                SrcPersson + "; " + SrcJimeno + "; " + SrcDuvall));
            loaded++;
        }
        st.Append(funcs);
        trace.Add(new("Wall pressure as nodal forces", cloads, "/CLOAD cards", "Radioss /PLOAD does not accept 2-node 2D segments; equivalent fixed-direction nodal forces (pressure x tributary wall length x 1 m) are applied instead. Engineering approximation: not a follower load", SrcRad));
        if (loaded == 0) warnings.Add("No hole received a load.");
        int emptyCount = geometry.Holes.Count(h => !h.IsCharged);
        trace.Add(new("Charged holes loaded", loaded, "-", "Holes with ChargeKg > 0", "BlastDesign.Pattern"));
        trace.Add(new("Empty (relief) holes modelled as voids", emptyCount, "-", "Free surfaces of zero pressure", "BlastDesign.Pattern"));
        trace.Add(new("Rock area", geometry.RockAreaM2(), "m2", "Domain polygon minus hole voids", "SimulationGeometry"));
        trace.Add(new("Outer margin", settings.OuterMarginM, "m", "Rock modelled outside the excavation profile", "SimulationSettings"));
        trace.Add(new("Mesh size near holes", settings.MeshSizeNearHoleM, "m", $"Simulation detail {settings.Detail}: numerical-resolution choice, not an engineering value (at least 8 elements round each hole)", "SimulationSettings"));
        trace.Add(new("Mesh size far field", settings.MeshSizeFarM, "m", "User setting", "SimulationSettings"));
        st.AppendLine("/END");

        // ---- Engine deck ------------------------------------------------------------------------
        StringBuilder en = new();
        en.AppendLine("/TITLE");
        en.AppendLine("RoundCAD blast simulation");
        en.AppendLine($"/VERS/{DeckVersion}");
        en.AppendLine($"/RUN/{RootName}/1");
        en.AppendLine(R(solverEndMs * 1e-3).Trim());
        en.AppendLine("/ANIM/DT");
        en.AppendLine($"{R(relaxMs * 1e-3)}{R(frameMs * 1e-3)}");
        en.AppendLine("/ANIM/ELEM/EPSP");
        en.AppendLine("/ANIM/ELEM/ENER");
        en.AppendLine("/ANIM/ELEM/VONM");
        en.AppendLine("/ANIM/ELEM/SIGY");
        en.AppendLine("/ANIM/ELEM/SIGZ");
        en.AppendLine("/ANIM/ELEM/SIGYZ");
        en.AppendLine("/ANIM/VECT/VEL");
        en.AppendLine("/PRINT/-100");
        en.AppendLine("/TFILE");
        en.AppendLine(R(frameMs * 1e-3).Trim());
        en.AppendLine("/ANIM/MASS");

        if (dtUs > 0 && solverEndMs * 1000.0 / dtUs > 5e6)
            warnings.Add($"Estimated {solverEndMs * 1000.0 / dtUs:0} cycles; this run may take a very long time. Use a coarser mesh or a shorter end time.");

        // Cross-check inputs: charged holes with design groups and the H-P damage radius of those groups.
        Dictionary<string, HoleGroupType> groupOf = design.Pattern.Holes.GroupBy(x => x.HoleId).ToDictionary(g => g.Key, g => g.First().Group);
        List<SimulationChargedHole> chargedList = geometry.Holes.Where(h => h.IsCharged)
            .Select(h => new SimulationChargedHole(h.HoleId, h.X, h.Y, h.DelayMs, groupOf.TryGetValue(h.HoleId, out HoleGroupType gt) ? gt.ToString() : "")).ToList();
        double designRadius = DesignRadiusFor(design, chargedList.Where(h => h.DelayMs <= endMs));

        return new OpenCourantDeck(st.ToString(), en.ToString(), nodes.Count, allQuads.Count + allTris.Count, endMs, dtUs, trace, warnings,
            string.Join("\n", sched))
        {
            TimeOffsetMs = offsetMs, Timeline = timeline, SolverEndMs = solverEndMs, PreRelaxMs = relaxMs,
            ChargedHoles = chargedList, DesignDamageRadiusM = designRadius
        };
    }

    /// <summary>Write both decks and the trace to <paramref name="runFolder"/> and return the setup result.</summary>
    public static SimulationCase WriteCase(BlastDesign design, SimulationGeometry geometry, MeshModel mesh, SimulationSettings settings, string runFolder)
    {
        OpenCourantDeck deck = Build(design, geometry, mesh, settings);
        Directory.CreateDirectory(runFolder);
        string starter = Path.Combine(runFolder, RootName + "_0000.rad");
        string engine = Path.Combine(runFolder, RootName + "_0001.rad");
        UTF8Encoding utf8 = new(false);
        File.WriteAllText(starter, deck.StarterText, utf8);
        File.WriteAllText(engine, deck.EngineText, utf8);
        File.WriteAllText(Path.Combine(runFolder, "load_schedule.csv"), deck.LoadScheduleCsv, utf8);
        File.WriteAllText(Path.Combine(runFolder, "trace.csv"),
            "name;value;unit;basis;source\n" + string.Join("\n", deck.Trace.Select(t =>
                string.Join(";", Csv(t.Name), t.Value.ToString("G10", Inv), Csv(t.Unit), Csv(t.Basis), Csv(t.Source)))), utf8);
        return new SimulationCase(runFolder, starter, engine, deck.NodeCount, deck.ElementCount, deck.EndTimeMs, deck.EstimatedTimeStepUs, deck.Trace, deck.Warnings)
        {
            TimeOffsetMs = deck.TimeOffsetMs, Timeline = deck.Timeline, SolverEndMs = deck.SolverEndMs, PreRelaxMs = deck.PreRelaxMs,
            ChargedHoles = deck.ChargedHoles, DesignDamageRadiusM = deck.DesignDamageRadiusM
        };
    }

    /// <summary>
    /// Largest Holmberg-Persson damage radius (PredictedOutcomes.Damage.GroupRadii, m) among the groups of the given fired holes;
    /// 0 when the design has no prediction for them.
    /// </summary>
    public static double DesignRadiusFor(BlastDesign design, IEnumerable<SimulationChargedHole> fired)
    {
        HashSet<string> groups = [.. fired.Select(h => h.Group)];
        return design.PredictedOutcomes.Damage.GroupRadii.Where(g => groups.Contains(g.Group.ToString())).Select(g => g.DamageRadiusM).DefaultIfEmpty(0).Max();
    }

    private static string Csv(string s) => "\"" + s.Replace("\"", "\"\"") + "\"";
    private static string F(double v) => v.ToString("0.###", Inv);

    private static void AppendIds(StringBuilder sb, List<int> ids)
    {
        for (int i = 0; i < ids.Count; i += 10)
            sb.AppendLine(string.Concat(ids.Skip(i).Take(10).Select(I)));
    }

    /// <summary>
    /// Separate quads and triangles; a quad that is not strictly convex (negative or zero Jacobian
    /// corner) cannot be used by the solver and is split into two triangles along the diagonal
    /// through its worst corner. Cells are counter-clockwise in the face plane.
    /// </summary>
    internal static (List<MeshCell> Quads, List<MeshCell> Tris, int Split) RepairCells(IReadOnlyList<MeshCell> cells, Dictionary<int, MeshNode> byId)
    {
        List<MeshCell> quads = [], tris = [];
        int split = 0;
        int nextId = cells.Count == 0 ? 1 : cells.Max(c => c.Id) + 1;
        static double Cross(MeshNode a, MeshNode b, MeshNode c) => (b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X);
        foreach (MeshCell orig in cells)
        {
            MeshCell c = orig;
            MeshCell cell = c;
            double signed = 0;
            for (int i = 0; i < c.NodeIds.Length; i++)
            {
                MeshNode a = byId[c.NodeIds[i]], b = byId[c.NodeIds[(i + 1) % c.NodeIds.Length]];
                signed += a.X * b.Y - b.X * a.Y;
            }
            if (signed < 0) cell = c with { NodeIds = c.NodeIds.Reverse().ToArray() };   // some Gmsh quads come out clockwise
            c = cell;
            if (c.NodeIds.Length == 3) { tris.Add(c); continue; }
            MeshNode[] n = c.NodeIds.Select(id => byId[id]).ToArray();
            double[] corner = Enumerable.Range(0, 4).Select(i => Cross(n[i], n[(i + 1) % 4], n[(i + 2) % 4])).ToArray();
            if (corner.All(v => v > 1e-12)) { quads.Add(c); continue; }
            // corner[i] belongs to node (i + 1) % 4; split along the diagonal that leaves two positive triangles.
            int[][] options = [[0, 1, 2, 0, 2, 3], [1, 2, 3, 1, 3, 0]];
            int worst = Array.IndexOf(corner, corner.Min());
            int first = ((worst + 1) % 4) % 2;   // diagonal through the reflex node
            bool done = false;
            foreach (int o in new[] { first, 1 - first })
            {
                int[] t = options[o];
                if (Cross(n[t[0]], n[t[1]], n[t[2]]) > 1e-12 && Cross(n[t[3]], n[t[4]], n[t[5]]) > 1e-12)
                {
                    tris.Add(new MeshCell(c.Id, c.PhysicalTag, [c.NodeIds[t[0]], c.NodeIds[t[1]], c.NodeIds[t[2]]]));
                    tris.Add(new MeshCell(nextId++, c.PhysicalTag, [c.NodeIds[t[3]], c.NodeIds[t[4]], c.NodeIds[t[5]]]));
                    split++;
                    done = true;
                    break;
                }
            }
            if (!done) quads.Add(c);   // let the solver report it
        }
        return (quads, tris, split);
    }

    /// <summary>
    /// Equivalent nodal force per unit wall pressure (N per Pa, i.e. m) on each wall node of a hole, pushing the rock away
    /// from the hole: half of each adjacent segment's length times its normal into the rock, 1 m plane-strain thickness.
    /// </summary>
    public static Dictionary<int, (double Fx, double Fy)> NodalWallForces(IEnumerable<MeshLine> walls, Dictionary<int, MeshNode> byId, SimulationHole h)
    {
        Dictionary<int, (double, double)> f = [];
        foreach (MeshLine l in walls)
        {
            (int a, int b) = OrientCcw(l, byId, h);
            MeshNode na = byId[a], nb = byId[b];
            // Travelling counter-clockwise round the hole, the rock is on the right: normal x length = (dy, -dx).
            double fx = 0.5 * (nb.Y - na.Y), fy = -0.5 * (nb.X - na.X);
            foreach (int n in new[] { a, b })
            {
                f.TryGetValue(n, out (double X, double Y) cur);
                f[n] = (cur.X + fx, cur.Y + fy);
            }
        }
        return f;
    }

    /// <summary>
    /// Equivalent nodal forces (N, face-plane X/Y; 1 m plane-strain thickness) of the in-situ stress on the outer boundary:
    /// traction t = sigma . n with compression negative, so t = (-sigma_h nx, -sigma_v ny) for the outward normal n, applied as half of
    /// each adjacent segment's length times t. The outward side is the side away from the centroid of a cell that contains the segment.
    /// </summary>
    public static Dictionary<int, (double Fx, double Fy)> OuterBoundaryForces(IReadOnlyList<MeshLine> lines, IReadOnlyList<MeshCell> cells, Dictionary<int, MeshNode> byId, double sigmaH, double sigmaV)
    {
        Dictionary<int, List<MeshCell>> cellsOfNode = [];
        foreach (MeshCell c in cells)
            foreach (int n in c.NodeIds)
            {
                if (!cellsOfNode.TryGetValue(n, out List<MeshCell>? l)) cellsOfNode[n] = l = [];
                l.Add(c);
            }
        Dictionary<int, (double, double)> f = [];
        foreach (MeshLine l in lines)
        {
            if (!byId.TryGetValue(l.NodeA, out MeshNode? na) || !byId.TryGetValue(l.NodeB, out MeshNode? nb)) continue;
            double dx = nb.X - na.X, dy = nb.Y - na.Y;
            double lx = dy, ly = -dx;   // length x normal, one of the two sides
            MeshCell? owner = cellsOfNode.TryGetValue(l.NodeA, out List<MeshCell>? ca) ? ca.FirstOrDefault(c => c.NodeIds.Contains(l.NodeB)) : null;
            if (owner is not null)
            {
                double cx = owner.NodeIds.Average(n => byId[n].X), cy = owner.NodeIds.Average(n => byId[n].Y);
                double mx = 0.5 * (na.X + nb.X), my = 0.5 * (na.Y + nb.Y);
                if ((cx - mx) * lx + (cy - my) * ly > 0) { lx = -lx; ly = -ly; }   // make it point away from the cell: outward
            }
            double fx = 0.5 * (-sigmaH * lx), fy = 0.5 * (-sigmaV * ly);
            foreach (int n in new[] { l.NodeA, l.NodeB })
            {
                f.TryGetValue(n, out (double X, double Y) cur);
                f[n] = (cur.X + fx, cur.Y + fy);
            }
        }
        return f;
    }

    /// <summary>Orient a wall segment counter-clockwise about the hole centre so the rock lies on its right.</summary>
    internal static (int A, int B) OrientCcw(MeshLine l, Dictionary<int, MeshNode> byId, SimulationHole h)
    {
        MeshNode a = byId[l.NodeA], b = byId[l.NodeB];
        double cross = (a.X - h.X) * (b.Y - h.Y) - (a.Y - h.Y) * (b.X - h.X);
        return cross >= 0 ? (l.NodeA, l.NodeB) : (l.NodeB, l.NodeA);
    }
}
