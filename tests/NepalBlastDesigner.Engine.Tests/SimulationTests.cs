using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Simulation;

// Simulation pipeline (OpenCourant + Gmsh as external processes): pure-function tests only.
// No solver or mesher is run here; the end-to-end run is documented in docs/SIMULATION_OPENCOURANT.md.
internal static class SimulationTests
{
    internal static BlastDesign Template() => DesignEngine.Calculate(TestInputs.Compact(CutMethod.BurnParallel));

    private static SimulationSettings Settings(double? endMs = 4, bool skipIdle = false) => new() { OuterMarginM = 1.5, EndTimeMs = endMs, SkipIdleTimeBeforeFirstInitiation = skipIdle, CompressQuietTime = false };

    // ---- geometry ---------------------------------------------------------------------------------

    public static void GeometryHolesAndVoids()
    {
        BlastDesign d = Template();
        SimulationGeometry g = SimulationGeometryBuilder.Build(d, Settings());
        Check.That(g.Holes.Count == d.Pattern.Holes.Count, $"every design hole is a void: {g.Holes.Count} vs {d.Pattern.Holes.Count}");
        Check.That(g.Holes.Count(h => !h.IsCharged) == d.Pattern.Holes.Count(h => h.IsEmpty || h.ChargeKg <= 0), "empty relief holes are voids without a load");
        Check.That(g.Holes.Any(h => !h.IsCharged), "the template has relief holes");
        foreach (SimulationHole h in g.Holes)
        {
            Check.That(SimulationGeometryBuilder.PointInsidePolygon(new SimPoint(h.X, h.Y), g.OuterBoundary), $"hole {h.HoleId} centre inside the domain");
            Check.That(SimulationGeometryBuilder.MinDistanceToPolygon(new SimPoint(h.X, h.Y), g.OuterBoundary) > h.RadiusM, $"hole {h.HoleId} wall inside the domain");
        }
        for (int i = 0; i < g.Holes.Count; i++)
            for (int j = i + 1; j < g.Holes.Count; j++)
            {
                double dist = Math.Sqrt(Math.Pow(g.Holes[i].X - g.Holes[j].X, 2) + Math.Pow(g.Holes[i].Y - g.Holes[j].Y, 2));
                Check.That(dist > g.Holes[i].RadiusM + g.Holes[j].RadiusM, $"holes {i} and {j} do not overlap");
            }
        // Domain is the profile plus the margin: strictly larger, rock area positive and below the polygon area.
        double profile = Math.Abs(SimulationGeometryBuilder.PolygonArea(g.ExcavationProfile));
        double outer = Math.Abs(SimulationGeometryBuilder.PolygonArea(g.OuterBoundary));
        Check.That(outer > profile + 2.0, $"outer domain {outer:0.0} m2 larger than the profile {profile:0.0} m2");
        Check.That(g.RockAreaM2() > 0 && g.RockAreaM2() < outer, "rock area is polygon minus voids");
        foreach (SimPoint p in g.ExcavationProfile)
            Check.That(SimulationGeometryBuilder.PointInsidePolygon(p, g.OuterBoundary), "the whole excavation profile lies inside the domain (floor included)");
    }

    public static void GeometryPolygonHelpers()
    {
        List<SimPoint> square = [new(0, 0), new(2, 0), new(2, 2), new(0, 2)];
        Check.That(Math.Abs(SimulationGeometryBuilder.PolygonArea(square) - 4) < 1e-12, "square area");
        List<SimPoint> cw = [.. square];
        cw.Reverse();
        List<SimPoint> n = SimulationGeometryBuilder.Normalize([.. cw, cw[0]]);
        Check.That(n.Count == 4 && SimulationGeometryBuilder.PolygonArea(n) > 0, "normalize drops the closing duplicate and makes the polygon counter-clockwise");
        List<SimPoint> off = SimulationGeometryBuilder.OffsetOutward(square, 0.5);
        Check.That(Math.Abs(SimulationGeometryBuilder.PolygonArea(off) - 9) < 1e-9, "outward offset of a square by 0.5 m is a 3 x 3 square");
        Check.That(SimulationGeometryBuilder.MinDistanceToPolygon(new SimPoint(1, 1), square) == 1.0, "distance to polygon");
    }

    // ---- Gmsh script and msh parser ------------------------------------------------------------------

    public static void GeoScriptHasHolesAndPhysicalGroups()
    {
        BlastDesign d = Template();
        SimulationGeometry g = SimulationGeometryBuilder.Build(d, Settings());
        string geo = GmshGeoWriter.Write(g, new SimulationSettings { MeshSizeNearHoleM = 0.03, MeshSizeFarM = 0.2 });
        Check.That(geo.Split('\n').Count(l => l.StartsWith("Circle(", StringComparison.Ordinal)) == 4 * g.Holes.Count, "four arcs per hole");
        Check.That(geo.Contains("Physical Curve(\"outer_boundary\", 1)", StringComparison.Ordinal), "outer boundary group");
        Check.That(geo.Contains($"Physical Curve(\"hole_{g.Holes.Count - 1}\", {MeshTags.Hole(g.Holes.Count - 1)})", StringComparison.Ordinal), "one group per hole wall");
        Check.That(geo.Contains("Plane Surface(", StringComparison.Ordinal) && geo.Contains("Field[2].SizeMin", StringComparison.Ordinal), "surface with holes and a size field");
        Check.That(!geo.Contains("E+", StringComparison.Ordinal) && !geo.Contains(",5", StringComparison.Ordinal), "plain invariant-culture numbers in the script");
    }

    private const string TinyMsh = """
        $MeshFormat
        2.2 0 8
        $EndMeshFormat
        $PhysicalNames
        3
        1 1 "outer_boundary"
        1 100 "hole_0"
        2 2 "rock"
        $EndPhysicalNames
        $Nodes
        6
        1 0 0 0
        2 1 0 0
        3 2 0 0
        4 0 1 0
        5 1 1 0
        6 2 1 0.0
        $EndNodes
        $Elements
        5
        1 1 2 1 1 1 2
        2 1 2 100 7 2 3
        3 2 2 2 1 1 2 5
        4 3 2 2 1 1 2 5 4
        5 3 2 2 1 2 3 6 5
        $EndElements
        """;

    public static void MshParserReadsNodesCellsAndLines()
    {
        MeshModel m = GmshMshParser.Parse(TinyMsh.Replace("\r\n", "\n"));
        Check.That(m.Nodes.Count == 6 && m.Nodes[5].X == 2 && m.Nodes[5].Y == 1, "six nodes with coordinates");
        Check.That(m.Cells.Count == 3, "one triangle and two quads");
        Check.That(m.Cells.Count(c => c.NodeIds.Length == 4) == 2 && m.Cells.Count(c => c.NodeIds.Length == 3) == 1, "cell node counts");
        Check.That(m.Cells[1].NodeIds.SequenceEqual([1, 2, 5, 4]) && m.Cells.All(c => c.PhysicalTag == 2), "quad connectivity and physical tag");
        Check.That(m.Lines.Count == 2 && m.LinesOf(100).Single().NodeA == 2 && m.LinesOf(100).Single().NodeB == 3, "hole wall line grouped by physical tag");
        Check.That(m.PhysicalNames[100] == "hole_0" && m.PhysicalNames[1] == "outer_boundary", "physical names");
        Check.That(Math.Abs(m.MinEdgeLength() - 1.0) < 1e-12, "minimum edge length");
        bool threw = false;
        try { GmshMshParser.Parse(TinyMsh.Replace("2.2 0 8", "4.1 0 8")); } catch (FormatException) { threw = true; }
        Check.That(threw, "msh v4 is refused with a clear error");
    }

    // ---- load model ----------------------------------------------------------------------------------

    public static void LoadModelFormulas()
    {
        Check.That(Math.Abs(BlastLoadModel.DetonationPressurePa(1150, 4500) - 1150.0 * 4500 * 4500 / 4) < 1, "P_det = rho D^2 / 4");
        Check.That(Math.Abs(BlastLoadModel.CoupledBoreholePressurePa(1150, 4500) - 0.5 * 1150.0 * 4500 * 4500 / 4) < 1, "P_b = P_det / 2");
        double dec = BlastLoadModel.DecouplingFactor(32, 45);
        Check.That(Math.Abs(dec - Math.Pow(32.0 / 45.0, 2.4)) < 1e-12 && dec < 1, "decoupling (d_c/d_h)^(2.4)");
        Check.That(BlastLoadModel.DecouplingFactor(45, 45) == 1.0 && BlastLoadModel.DecouplingFactor(60, 45) == 1.0, "coupled or oversize charge is not reduced");
        double rise = 50e-6, decay = 1e-3, tp = BlastLoadModel.PeakTimeS(rise, decay);
        Check.That(Math.Abs(BlastLoadModel.NormalisedPulse(tp, rise, decay) - 1.0) < 1e-12, "pulse peak is 1");
        Check.That(BlastLoadModel.NormalisedPulse(0, rise, decay) == 0 && BlastLoadModel.NormalisedPulse(-1, rise, decay) == 0, "no load before initiation");
        Check.That(BlastLoadModel.NormalisedPulse(tp * 0.5, rise, decay) < 1 && BlastLoadModel.NormalisedPulse(10 * decay, rise, decay) < 0.001, "rise then decay");
    }

    // ---- deck writer ---------------------------------------------------------------------------------

    /// <summary>Hand-made 4 x 4 grid of 1 m cells with two holes (one charged at 25 ms, one empty); no mesher needed.</summary>
    internal static (SimulationGeometry G, MeshModel M) TinyModel()
    {
        List<MeshNode> nodes = [];
        for (int j = 0; j <= 4; j++)
            for (int i = 0; i <= 4; i++)
                nodes.Add(new MeshNode(j * 5 + i + 1, i, j));
        List<MeshCell> cells = [];
        int id = 1;
        for (int j = 0; j < 4; j++)
            for (int i = 0; i < 4; i++)
            {
                int a = j * 5 + i + 1;
                cells.Add(new MeshCell(id++, MeshTags.RockSurface, [a, a + 1, a + 6, a + 5]));
            }
        List<MeshLine> lines = [];
        int lid = 100;
        for (int i = 0; i < 4; i++) lines.Add(new MeshLine(lid++, MeshTags.OuterBoundary, i + 1, i + 2));
        // Fake wall of hole 0 around its centre (2,2): node 13 is (2,2); use the square of nodes around it.
        lines.Add(new MeshLine(lid++, MeshTags.Hole(0), 8, 9));
        lines.Add(new MeshLine(lid++, MeshTags.Hole(0), 9, 14));
        lines.Add(new MeshLine(lid++, MeshTags.Hole(0), 14, 19));
        lines.Add(new MeshLine(lid++, MeshTags.Hole(0), 19, 18));
        List<SimulationHole> holes =
        [
            new(0, "H1", 2, 2, 0.0225, true, 1.0, 25, 32),
            new(1, "R1", 1, 1, 0.051, false, 0, 0, 0),
        ];
        SimulationGeometry g = new([new(0, 0), new(4, 0), new(4, 4), new(0, 4)], [new(1, 1), new(3, 1), new(3, 3), new(1, 3)], holes, []);
        return (g, new MeshModel(nodes, cells, lines, new Dictionary<int, string>()));
    }

    public static void DeckWriterKeywordsAndInputs()
    {
        BlastDesign d = Template();
        d.Input.RockDensityGcm3 = 2.65;
        d.Input.YoungsModulusGpa = 31;
        d.Input.PoissonsRatio = 0.22;
        d.Input.UCS = 95;
        d.Input.TensileStrengthMpa = 6.0;
        d.Input.ExplosiveSnapshot.Density = 1200;
        d.Input.ExplosiveSnapshot.VOD = 4800;
        (SimulationGeometry g, MeshModel m) = TinyModel();
        OpenCourantDeck deck = OpenCourantDeckWriter.Build(d, g, m, Settings(40));
        string s = deck.StarterText, e = deck.EngineText;

        foreach (string kw in new[] { "/BEGIN", "/ANALY", "/MAT/PLAS_JOHNS/1", "/FAIL/GENE1/1", "/PROP/SOLID/1", "/PART/1", "/NODE", "/QUAD/1", "/BCS/NRF/1", "/GRNOD/NODE/10000", "/CLOAD/1", "/FUNCT/100", "/END" })
            Check.That(s.Contains(kw, StringComparison.Ordinal), $"starter deck contains {kw}");
        Check.That(s.Contains("/ANALY") && s.Split('\n').SkipWhile(l => !l.StartsWith("/ANALY", StringComparison.Ordinal)).Skip(2).First().Trim().StartsWith("2", StringComparison.Ordinal), "/ANALY N2D3D = 2 (plane strain)");
        Check.That(s.Contains((2650.0).ToString("E12", CultureInfo.InvariantCulture)), "rock density from the input (kg/m3)");
        Check.That(s.Contains((31e9).ToString("E12", CultureInfo.InvariantCulture)), "Young's modulus from the input (Pa)");
        Check.That(s.Contains((0.22).ToString("E12", CultureInfo.InvariantCulture)), "Poisson's ratio from the input");
        Check.That(s.Contains((95e6).ToString("E12", CultureInfo.InvariantCulture)), "UCS from the input (Pa)");
        Check.That(s.Contains((6.0e6).ToString("E12", CultureInfo.InvariantCulture)), "tensile failure stress SigP1_max = ft");
        Check.That(s.Split('\n').Count(l => l.StartsWith("/FUNCT/", StringComparison.Ordinal) && !l.StartsWith("/FUNCT/80", StringComparison.Ordinal)) == 1, "one pressure function: only the charged hole is loaded, the empty relief hole is not");
        Check.That(!s.Contains("Borehole pressure R1", StringComparison.Ordinal), "the empty relief hole has no load");

        // Pressure table starts at the hole delay (25 ms): zero until then, positive afterwards.
        string[] lines = s.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
        int f = Array.FindIndex(lines, l => l.StartsWith("/FUNCT/100", StringComparison.Ordinal));
        List<(double T, double V)> table = [];
        for (int i = f + 3; i < lines.Length && !lines[i].StartsWith('/'); i++)
        {
            string[] p = lines[i].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            table.Add((double.Parse(p[0], CultureInfo.InvariantCulture), double.Parse(p[1], CultureInfo.InvariantCulture)));
        }
        Check.That(table.Where(r => r.T <= 0.025 + 1e-12).All(r => r.V == 0), "no pressure before the 25 ms delay");
        Check.That(table.Any(r => r.T > 0.025 && r.V > 0.5), "pressure rises after the delay");
        Check.That(table.Max(r => r.V) <= 1.0 + 1e-9 && table.Max(r => r.V) > 0.99, "normalised pulse peaks at 1");
        SimulationTraceItem pt = deck.Trace.Single(t => t.Name == "Borehole peak pressure H1");
        Check.That(Math.Abs(pt.Value - BlastLoadModel.BoreholePressurePa(1200, 4800, 32, 45.0)) < 1, "traced peak pressure = P_det/2 x (32/45)^2.4 for explosive 1200 kg/m3, 4800 m/s");

        Check.That(e.Contains("/RUN/blast/1", StringComparison.Ordinal) && e.Contains("/ANIM/DT", StringComparison.Ordinal) && e.Contains("/ANIM/VECT/VEL", StringComparison.Ordinal), "engine deck: run, animation interval, velocity");
        Check.That(e.Contains((40e-3).ToString("E12", CultureInfo.InvariantCulture).Trim()), "end time 40 ms written in seconds");
        Check.That(deck.ElementCount == 9 && deck.EndTimeMs == 40 && deck.Warnings.Any(w => w.Contains("inside a hole void")), "counts (the 7 cells of the artificial model that have a corner at a hole centre are dropped as mesher artefacts) and end time");
    }

    public static void IdleTimeBeforeFirstInitiationIsSkipped()
    {
        BlastDesign d = Template();
        (SimulationGeometry g, MeshModel m) = TinyModel();   // the only charged hole fires at 25 ms
        OpenCourantDeck deck = OpenCourantDeckWriter.Build(d, g, m, Settings(40, skipIdle: true));
        Check.That(deck.TimeOffsetMs == 25 && deck.EndTimeMs == 40, "offset = first initiation, end time stays on the design scale");
        Check.That(deck.EngineText.Contains((15e-3).ToString("E12", CultureInfo.InvariantCulture).Trim()), "solver end time = 40 - 25 ms");
        string[] lines = deck.StarterText.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
        int f = Array.FindIndex(lines, l => l.StartsWith("/FUNCT/100", StringComparison.Ordinal));
        string[] first = lines[f + 3].Split(' ', StringSplitOptions.RemoveEmptyEntries), second = lines[f + 4].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Check.That(double.Parse(first[0], CultureInfo.InvariantCulture) == 0 && double.Parse(second[0], CultureInfo.InvariantCulture) > 0 && double.Parse(second[1], CultureInfo.InvariantCulture) > 0, "the pressure starts rising immediately on the solver clock");
        Check.That(deck.Trace.Any(t => t.Name == "Solver clock offset" && t.Value == 25), "offset traced");
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-9;

    public static void SolverTimelineMapsDesignAndSolverTime()
    {
        // delays 50, 55, 100, 800; window 10 ms; end 900 ms
        SolverTimeline t = SolverTimeline.Build([100, 50, 55, 800, 50], 900, 10, compress: true, skipIdleBeforeFirst: true);
        Check.That(t.Segments.Count == 3, $"three segments, got {t.Segments.Count}");
        // 50..55 (gap 5), 55..65, 100..110, 800..810
        Check.That(Near(t.Segments[0].DesignStartMs, 50) && Near(t.Segments[0].DesignEndMs, 65), "50 ms and 55 ms windows merge into 50..65");
        Check.That(Near(t.OffsetMs, 50), "solver clock starts at the first delay (subsumes skip-idle)");
        Check.That(Near(t.SolverEndMs, 35) && Near(t.SkippedMs, 865), "solver time 35 ms, skipped 865 ms");
        Check.That(Near(t.ToSolverMs(50), 0) && Near(t.ToSolverMs(57), 7) && Near(t.ToSolverMs(100), 15) && Near(t.ToSolverMs(800), 25), "design -> solver at window starts");
        Check.That(Near(t.ToSolverMs(30), 0) && Near(t.ToSolverMs(70), 15) && Near(t.ToSolverMs(1000), 35), "design times in skipped time map to the end of the previous window");
        foreach (double d in new[] { 50, 52.5, 65, 100.5, 105, 110, 800.5, 809 })
            Check.That(Near(t.ToDesignMs(t.ToSolverMs(d)), d), $"round trip inside a window at {d} ms");
        Check.That(Near(t.ToDesignMs(15), 65) && Near(t.ToDesignMs(15.5), 100.5), "boundary belongs to the window that ends there; the next frame is in the next window");
        Check.That(Near(t.ToDesignMs(15.0 + 2e-6), 65), "single-precision noise at a window end still maps to that window");
        Check.That(!t.IsSimulated(80) && t.IsSimulated(105), "no frames in skipped intervals");
        // window longer than the gap is clipped to the gap; the last window is clipped to the end time
        SolverTimeline c = SolverTimeline.Build([10, 14], 20, 10, true, true);
        Check.That(c.Segments.Count == 1 && Near(c.SolverEndMs, 10) && Near(c.SkippedMs, 10), "contiguous windows give one segment ending at the end time; idle before the first delay is skipped");
        SolverTimeline n = SolverTimeline.Build([10, 14], 20, 10, true, false);
        Check.That(Near(n.OffsetMs, 0) && Near(n.SolverEndMs, 20) && Near(n.SkippedMs, 0), "without skip-idle the time before the first delay is simulated");
        SolverTimeline off = SolverTimeline.Build([25], 40, 10, false, true);
        Check.That(off.Segments.Count == 1 && Near(off.OffsetMs, 25) && Near(off.SolverEndMs, 15), "compression off = the legacy single offset");
        Check.That(Near(SolverTimeline.Build([25], 40, 10, false, false).OffsetMs, 0), "compression off, skip-idle off = no offset");
        Check.That(Near(SolverTimeline.Build([], 40, 10, true, true).SolverEndMs, 40), "no charged delay: whole span");
    }

    public static void QuietTimeCompressionInDeckAndResult()
    {
        BlastDesign d = Template();
        (SimulationGeometry g, MeshModel m) = TinyModel();   // charged hole fires at 25 ms
        SimulationSettings st = new() { OuterMarginM = 1.5, EndTimeMs = 400, WindowAfterDelayMs = 10 };
        Check.That(st.CompressQuietTime, "compression is on by default");
        OpenCourantDeck deck = OpenCourantDeckWriter.Build(d, g, m, st);
        Check.That(Near(deck.SolverEndMs, 10) && deck.Timeline is not null && Near(deck.Timeline.SkippedMs, 390), "one 10 ms window");
        Check.That(deck.EngineText.Contains((10e-3).ToString("E12", CultureInfo.InvariantCulture).Trim()), "solver end time = window length");
        SimulationTraceItem w = deck.Trace.Single(t => t.Name == "Quiet-time window after each delay");
        Check.That(Near(w.Value, 10) && w.Basis.Contains("Engineering approximation: stress waves leave through the non-reflecting boundary within the window; rock movement and gas flow between delays are not modelled.", StringComparison.Ordinal), "window trace with the approximation label");
        Check.That(Near(deck.Trace.Single(t => t.Name == "Quiet time skipped").Value, 390), "skipped time traced");
        // The tiny model is 4 m wide: 2 x 4 m / c_p (about 3.4 km/s) is about 2.4 ms, so a 10 ms window needs no warning, a 1 ms window does.
        Check.That(!deck.Warnings.Any(x => x.Contains("shorter than a P-wave", StringComparison.Ordinal)), "10 ms is long enough");
        OpenCourantDeck shortDeck = OpenCourantDeckWriter.Build(d, g, m, new SimulationSettings { OuterMarginM = 1.5, EndTimeMs = 400, WindowAfterDelayMs = 1 });
        Check.That(shortDeck.Warnings.Any(x => x.Contains("shorter than a P-wave", StringComparison.Ordinal)), "a window shorter than two P-wave crossings warns");

        // Results: solver 3 ms is design 28 ms.
        SimulationCase c = new("x", "a", "b", 6, 2, 400, 1, [new("Tensile strength", 4e6, "Pa", "b", "s")], [])
        { Timeline = deck.Timeline, SolverEndMs = deck.SolverEndMs, TimeOffsetMs = deck.TimeOffsetMs };
        SimulationResult r = OpenCourantResultReader.Build(c, [VtkLegacyParser.Parse(TinyVtk.Replace("\r\n", "\n"))], []);
        Check.That(Near(r.Frames[0].TimeMs, 25 + 2.0), "frame at solver 2 ms is design 27 ms");
    }

    public static void CrackReachNextToDesignRadius()
    {
        VtkFrame f = VtkLegacyParser.Parse(TinyVtk.Replace("\r\n", "\n"));   // cell 1 eroded
        SimulationCase c = new("x", "a", "b", 6, 2, 4, 1, [new("Tensile strength", 4e6, "Pa", "b", "s")], [])
        {
            ChargedHoles = [new SimulationChargedHole("H1", 0, 0, 0, "Cut"), new SimulationChargedHole("H2", 99, 99, 50, "Cut")],
            DesignDamageRadiusM = 0.45
        };
        SimulationResult r = OpenCourantResultReader.Build(c, [f], []);
        Check.That(r.CrackCheck is not null && r.CrackCheck.FiredHoleCount == 1, "only holes fired by the end time count (H2 fires at 50 ms, end 4 ms)");
        Check.That(r.CrackCheck!.ErodedCellCount == 1 && r.CrackCheck.CrackReachP90M > 0, "one eroded cell at a positive distance");
        Check.That(Near(r.CrackCheck.DesignDamageRadiusM, 0.45), "design radius carried through");
        Check.That(r.CrackCheck.Trace.Any(t => t.Name == SimulationCrackCheck.CrackReachName) && r.CrackCheck.Trace.Any(t => t.Name == SimulationCrackCheck.DesignRadiusName), "both items named for the UI");
        BlastDesign d = Template();
        double hp = OpenCourantDeckWriter.DesignRadiusFor(d, d.Pattern.Holes.Where(h => !h.IsEmpty && h.ChargeKg > 0).Select(h => new SimulationChargedHole(h.HoleId, h.X, h.Y, h.DelayTimeMs, h.Group.ToString())));
        Check.That(hp > 0, $"design radius positive, got {hp} (groups {string.Join(",", d.PredictedOutcomes.Damage.GroupRadii.Select(g => g.Group + "=" + g.DamageRadiusM))})");
        Check.That( Near(hp, d.PredictedOutcomes.Damage.GroupRadii.Max(g => g.DamageRadiusM)), "design radius comes from the app's Holmberg-Persson group radii");
    }

    public static void WallPressureBecomesOutwardNodalForces()
    {
        // A 16-gon "hole" of radius 0.05 m centred on (1,1): forces must push away from the centre and sum to P x circumference / n each.
        int n = 16;
        double r = 0.05;
        List<MeshNode> nodes = [];
        for (int i = 0; i < n; i++)
            nodes.Add(new MeshNode(i + 1, 1 + r * Math.Cos(2 * Math.PI * i / n), 1 + r * Math.Sin(2 * Math.PI * i / n)));
        Dictionary<int, MeshNode> byId = nodes.ToDictionary(x => x.Id);
        List<MeshLine> walls = [];
        for (int i = 0; i < n; i++)
            // alternate the stored orientation: the writer must not depend on it
            walls.Add(i % 2 == 0 ? new MeshLine(i, 100, i + 1, (i + 1) % n + 1) : new MeshLine(i, 100, (i + 1) % n + 1, i + 1));
        SimulationHole h = new(0, "H", 1, 1, r, true, 1, 0, 32);
        Dictionary<int, (double Fx, double Fy)> f = OpenCourantDeckWriter.NodalWallForces(walls, byId, h);
        Check.That(f.Count == n, "one force per wall node");
        double expected = r * Math.Sin(2 * Math.PI / n);   // per Pa, per 1 m thickness: chord x cos(half angle) for a regular n-gon
        foreach (MeshNode nd in nodes)
        {
            (double fx, double fy) = f[nd.Id];
            double radial = (fx * (nd.X - 1) + fy * (nd.Y - 1)) / r;
            Check.That(radial > 0 && Math.Abs(radial - expected) / expected < 0.02, $"node {nd.Id} radial force {radial:0.0000} vs {expected:0.0000}");
            Check.That(Math.Abs(fx * (nd.Y - 1) - fy * (nd.X - 1)) / r < 1e-9, "force is purely radial");
        }
        Check.That(Math.Abs(f.Values.Sum(v => v.Fx)) < 1e-12 && Math.Abs(f.Values.Sum(v => v.Fy)) < 1e-12, "a closed pressurised hole has no net force");
    }

    public static void DeckWriterTraceAndTimeStep()
    {
        BlastDesign d = Template();
        (SimulationGeometry g, MeshModel m) = TinyModel();
        OpenCourantDeck deck = OpenCourantDeckWriter.Build(d, g, m, Settings(null));
        double rho = d.Input.RockDensityGcm3 * 1000, e = d.Input.YoungsModulusGpa * 1e9, nu = d.Input.PoissonsRatio;
        double cp = Math.Sqrt(e * (1 - nu) / (rho * (1 + nu) * (1 - 2 * nu)));
        Check.That(Math.Abs(deck.EstimatedTimeStepUs - 1.0 / cp * 1e6) < 1e-6, "CFL estimate = min edge / c_p");
        Check.That(Math.Abs(deck.EndTimeMs - (25 + 5.0)) < 1e-9, "default end time = last delay + tail");
        Check.That(deck.Trace.All(t => !string.IsNullOrWhiteSpace(t.Source) && !string.IsNullOrWhiteSpace(t.Basis) && !string.IsNullOrWhiteSpace(t.Unit)), "every trace item has a basis, unit and source");
        Check.That(deck.Trace.Any(t => t.Source.Contains("Persson", StringComparison.Ordinal)) && deck.Trace.Any(t => t.Source.Contains("Duvall", StringComparison.Ordinal)) && deck.Trace.Any(t => t.Source.Contains("Jimeno", StringComparison.Ordinal)), "pressure sources cited");
        Check.That(deck.Trace.Count(t => t.Basis.Contains("Engineering approximation", StringComparison.OrdinalIgnoreCase)) >= 3, "approximations are labelled as engineering approximations");
        Check.That(deck.Trace.Any(t => t.Name == "P-wave speed (plane strain)" && Math.Abs(t.Value - cp) < 1e-6), "P-wave speed traced");

        string dir = Path.Combine(Path.GetTempPath(), "rc_sim_test_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            SimulationCase c = OpenCourantDeckWriter.WriteCase(d, g, m, Settings(4), dir);
            Check.That(File.Exists(c.StarterDeckPath) && File.Exists(c.EngineDeckPath) && c.StarterDeckPath.EndsWith("_0000.rad", StringComparison.Ordinal) && c.EngineDeckPath.EndsWith("_0001.rad", StringComparison.Ordinal), "decks written as *_0000.rad / *_0001.rad");
            Check.That(File.Exists(Path.Combine(dir, "trace.csv")) && File.Exists(Path.Combine(dir, "load_schedule.csv")), "trace and load schedule written");
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    // ---- VTK parser and results ----------------------------------------------------------------------

    private const string TinyVtk = """
        # vtk DataFile Version 3.0
        vtk output
        ASCII
        DATASET UNSTRUCTURED_GRID
        FIELD FieldData 2
        TIME 1 1 double
        0.002
        CYCLE 1 1 int
        0
        POINTS 6 float
        0 0 0
        0 1 0
        0 2 0
        0 0 1
        0 1 1
        0 2 1
        CELLS 3 13
        4 0 1 4 3
        4 1 2 5 4
        2 0 1
        CELL_TYPES 3
        9
        9
        3

        POINT_DATA 6
        SCALARS NODE_ID int 1
        LOOKUP_TABLE default
        1
        2
        3
        4
        5
        6

        VECTORS Velocity float
        0 3 4
        0 0 0
        0 0 0
        0 0 0
        0 0 0
        0 0 0

        CELL_DATA 3
        SCALARS ELEMENT_ID int 1
        LOOKUP_TABLE default
        1
        2
        0

        SCALARS EROSION_STATUS int 1
        LOOKUP_TABLE default
        1
        0
        1

        SCALARS 2DELEM_Stress_Y_ float 1
        LOOKUP_TABLE default
        2000000
        0
        0

        SCALARS 2DELEM_Stress_Z_ float 1
        LOOKUP_TABLE default
        0
        0
        0

        SCALARS 2DELEM_Stress_YZ float 1
        LOOKUP_TABLE default
        0
        0
        0
        """;

    public static void VtkParserReadsGridAndFields()
    {
        VtkFrame f = VtkLegacyParser.Parse(TinyVtk.Replace("\r\n", "\n"));
        Check.That(Math.Abs(f.TimeS - 0.002) < 1e-12, "time");
        Check.That(f.X.Length == 6 && f.Y[2] == 2 && f.Z[3] == 1, "points");
        Check.That(f.Cells.Length == 2 && f.Cells[0].SequenceEqual([0, 1, 4, 3]), "the 1D line cell is dropped, quads kept");
        Check.That(f.CellScalars["EROSION_STATUS"].SequenceEqual([1f, 0f]), "cell scalars follow the kept cells");
        Check.That(f.PointVectors["Velocity"][0][1] == 3 && f.PointVectors["Velocity"][0][2] == 4, "point vector");
        Check.That(f.PointScalars["NODE_ID"][5] == 6, "point scalar");
    }

    public static void ResultBuilderMapsPlaneAndFlags()
    {
        VtkFrame f = VtkLegacyParser.Parse(TinyVtk.Replace("\r\n", "\n"));
        SimulationCase c = new("x", "a", "b", 6, 2, 4, 1, [new("Tensile strength", 4e6, "Pa", "b", "s")], []);
        SimulationResult r = OpenCourantResultReader.Build(c, [f], []);
        Check.That(r.Frames.Count == 1 && r.Cells.Length == 2, "one frame, two cells");
        SimulationFrame fr = r.Frames[0];
        Check.That(Math.Abs(fr.TimeMs - 2.0) < 1e-9, "time in ms");
        Check.That(fr.NodeX[2] == 2f && fr.NodeY[3] == 1f, "deck Y -> face X, deck Z -> face Y");
        Check.That(!fr.CellEroded[0] && fr.CellEroded[1] && fr.CellDamage[1] == 1f, "a deleted element (status 0) is eroded and has damage 1");
        Check.That(Math.Abs(fr.CellDamage[0] - 0.5f) < 1e-6, "damage = max principal stress / tensile strength (2 MPa / 4 MPa)");
        Check.That(Math.Abs(fr.CellVelocity[0] - 5.0 / 4.0) < 1e-6, "cell velocity is the mean nodal speed (node 0 moves at 5 m/s)");
    }

    // ---- engine output and tools ---------------------------------------------------------------------

    public static void EngineOutputParsing()
    {
        Check.That(OpenCourantRunner.TryParseEngineTime(" NC=    1200 T= 1.2000E-03 DT= 9.9E-07 ERR= 0.0%", out double t, out int cyc) && Math.Abs(t - 1.2e-3) < 1e-12 && cyc == 1200, "NC/T line");
        Check.That(!OpenCourantRunner.TryParseEngineTime("some unrelated text", out _, out _), "unrelated text");
        List<string> errs = OpenCourantRunner.ExtractErrors(" ** ERROR\nERROR ID : 12\n ELEMENT 5 NEGATIVE VOLUME\n\n fine");
        Check.That(errs.Count >= 1 && errs[0].Contains("NEGATIVE VOLUME", StringComparison.Ordinal), "errors extracted from .out text");
    }

    public static void ToolDetectionWithFakeFolder()
    {
        string root = Path.Combine(Path.GetTempPath(), "rc_sim_tools_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            bool win = OperatingSystem.IsWindows();
            string sfx = OpenCourantRunner.PlatformSuffix(), ext = win ? ".exe" : "";
            string oc = Path.Combine(root, "OpenCourant_2026");
            Directory.CreateDirectory(Path.Combine(oc, "exec"));
            foreach (string n in new[] { "starter", "engine", "anim_to_vtk" })
                File.WriteAllText(Path.Combine(oc, "exec", $"{n}_{sfx}{ext}"), "");
            string gm = Path.Combine(root, "gmsh-4.13", "bin");
            Directory.CreateDirectory(gm);
            File.WriteAllText(Path.Combine(gm, "gmsh" + ext), "");

            OpenCourantExecutables exe = OpenCourantRunner.Locate(oc);
            Check.That(exe.Starter.EndsWith($"starter_{sfx}{ext}", StringComparison.Ordinal) && exe.AnimToVtk is not null, "executables located by release package name");
            SimulationToolPaths? t = SimulationPipeline.DetectTools([root], "");
            Check.That(t is not null && t.OpenCourantRoot == oc && t.GmshExecutable.EndsWith("gmsh" + ext, StringComparison.Ordinal), "tools found in a search root (parent folder holding versioned installs)");
            // PATH detection: .../exec on PATH reveals the root.
            Check.That(SimulationPipeline.DetectOpenCourantRoot(null, Path.Combine(oc, "exec")) == oc, "OpenCourant root found from an exec folder on PATH");
            Check.That(SimulationPipeline.DetectGmsh(null, gm) is not null, "gmsh found on PATH");

            Dictionary<string, string> env = OpenCourantRunner.BuildEnvironment(oc, 3);
            Check.That(env["RAD_CFG_PATH"] == Path.Combine(oc, "hm_cfg_files") && env["OMP_NUM_THREADS"] == "3" && env.ContainsKey("RAD_H3D_PATH"), "environment for the solver");

            // Bundled layout next to the app: <app>/tools/opencourant and <app>/tools/gmsh/gmsh(.exe) win over other locations.
            string app = Path.Combine(root, "app");
            string boc = Path.Combine(app, "tools", "opencourant");
            Directory.CreateDirectory(Path.Combine(boc, "exec"));
            foreach (string n in new[] { "starter", "engine", "anim_to_vtk" })
                File.WriteAllText(Path.Combine(boc, "exec", $"{n}_{sfx}{ext}"), "");
            Directory.CreateDirectory(Path.Combine(app, "tools", "gmsh"));
            File.WriteAllText(Path.Combine(app, "tools", "gmsh", "gmsh" + ext), "");
            SimulationToolPaths? bt = SimulationPipeline.DetectTools([root], "", app);
            Check.That(bt is not null && bt.OpenCourantRoot == boc && bt.GmshExecutable == Path.Combine(app, "tools", "gmsh", "gmsh" + ext), "bundled tools next to the app are preferred");
            Check.That(SimulationPipeline.DetectOpenCourantRoot([root], "", Path.Combine(root, "no_such_app")) == oc, "no bundled folder: falls back to the other search roots");

            string empty = Path.Combine(root, "empty");
            Directory.CreateDirectory(Path.Combine(empty, "exec"));
            bool threw = false;
            try { OpenCourantRunner.Locate(empty); } catch (FileNotFoundException) { threw = true; }
            Check.That(threw, "a folder without starter/engine is rejected");
        }
        finally { try { Directory.Delete(root, true); } catch (IOException) { } }
    }
}
