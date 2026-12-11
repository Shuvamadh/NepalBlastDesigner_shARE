using System.Globalization;
using System.Text.Json;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Simulation;

// The advanced Simulation design inputs: mapping, persistence, "changes no engineering output", and their effect on the deck.
internal static class SimulationOptionsTests
{
    private static string E(double v) => v.ToString("E12", CultureInfo.InvariantCulture);

    private static DesignInput Customised() => new()
    {
        SimulationScope = SimulationScope.CutOnly, SimulationPulseRiseTimeUs = 80, SimulationPulseDecayTimeUs = 1500, SimulationDecouplingGamma = 1.4, SimulationTensileDif = 1.8,
        SimulationWindowAfterDelayMs = 15, SimulationOuterBoundary = SimulationOuterBoundary.Fixed
    };

    public static void MappingAndDefaults()
    {
        SimulationSettings d = SimulationSettings.FromDesign(new DesignInput());
        Check.That(d.Scope == SimulationScope.WholeRound && !d.InSituStress, "scope default whole round; in-situ stress is off and not a design input");
        Check.That(d.PulseRiseTimeUs == 50 && d.PulseDecayTimeUs == 1000 && d.DecouplingGamma == 1.2 && d.TensileDif == 1.0 && d.WindowAfterDelayMs == 10, "pulse, gamma, DIF, window defaults");
        Check.That(d.OuterBoundary == SimulationOuterBoundary.NonReflecting, "outer boundary default is non-reflecting");
        SimulationSettings s = SimulationSettings.FromDesign(Customised());
        Check.That(s.Scope == SimulationScope.CutOnly && !s.InSituStress, "scope maps");
        Check.That(s.PulseRiseTimeUs == 80 && s.PulseDecayTimeUs == 1500 && s.DecouplingGamma == 1.4 && s.TensileDif == 1.8 && s.WindowAfterDelayMs == 15, "numeric options map");
        Check.That(s.OuterBoundary == SimulationOuterBoundary.Fixed, "boundary maps");
        SimulationSettings bad = SimulationSettings.FromDesign(new DesignInput { SimulationTensileDif = double.NaN, SimulationDecouplingGamma = -3 });
        Check.That(bad.TensileDif == 1.0 && bad.DecouplingGamma == 1.2, "out-of-range values fall back to the defaults");
    }

    public static void JsonRoundTripAndOldFile()
    {
        DesignInput input = Customised();
        string json = JsonSerializer.Serialize(input, ProjectJson.Options);
        Check.That(json.Contains("\"SimulationScope\":\"CutOnly\"") && json.Contains("\"SimulationOuterBoundary\":\"Fixed\""), "enums written as names");
        DesignInput back = JsonSerializer.Deserialize<DesignInput>(json, ProjectJson.Options)!;
        Check.That(back.SimulationScope == SimulationScope.CutOnly
            && back.SimulationPulseRiseTimeUs == 80 && back.SimulationPulseDecayTimeUs == 1500 && back.SimulationDecouplingGamma == 1.4 && back.SimulationTensileDif == 1.8
            && back.SimulationWindowAfterDelayMs == 15 && back.SimulationOuterBoundary == SimulationOuterBoundary.Fixed, "round trip");
        Check.That(input.Clone().SimulationTensileDif == 1.8, "clone keeps them");
        string old = System.Text.RegularExpressions.Regex.Replace(json, "\"Simulation(Scope|PulseRiseTimeUs|PulseDecayTimeUs|DecouplingGamma|TensileDif|WindowAfterDelayMs|OuterBoundary)\":[^,}]*,?", "");
        Check.That(!old.Contains("SimulationScope") && !old.Contains("SimulationTensileDif"), "test setup: fields removed");
        DesignInput o = JsonSerializer.Deserialize<DesignInput>(old, ProjectJson.Options)!;
        Check.That(o.SimulationScope == SimulationScope.WholeRound && o.SimulationTensileDif == 1.0
            && o.SimulationDecouplingGamma == 1.2 && o.SimulationPulseRiseTimeUs == 50 && o.SimulationWindowAfterDelayMs == 10 && o.SimulationOuterBoundary == SimulationOuterBoundary.NonReflecting, "old file loads the defaults");
    }

    public static void ChangesNoEngineeringOutput()
    {
        DesignInput a = TestInputs.Compact(CutMethod.BurnParallel);
        DesignInput b = TestInputs.Compact(CutMethod.BurnParallel);
        DesignInput c = Customised();
        b.SimulationScope = c.SimulationScope;
        b.SimulationPulseRiseTimeUs = 80; b.SimulationPulseDecayTimeUs = 1500; b.SimulationDecouplingGamma = 1.4; b.SimulationTensileDif = 1.8;
        b.SimulationWindowAfterDelayMs = 15; b.SimulationOuterBoundary = SimulationOuterBoundary.Fixed;
        BlastDesign da = DesignEngine.Calculate(a), db = DesignEngine.Calculate(b);
        Check.That(da.TotalHoles == db.TotalHoles && da.TotalExplosiveKg == db.TotalExplosiveKg && da.Pattern.Holes.Count == db.Pattern.Holes.Count, "design unchanged");
        Check.That(da.Pattern.Holes.Zip(db.Pattern.Holes).All(p => p.First.ChargeKg == p.Second.ChargeKg && p.First.DelayTimeMs == p.Second.DelayTimeMs && p.First.X == p.Second.X), "every hole, charge and delay unchanged");
        Check.That(DesignEngine.Validate(b).Errors.Count == DesignEngine.Validate(a).Errors.Count, "the options add no validation message in range");
    }

    public static void GuideEntriesExist()
    {
        foreach (string key in new[] { "SimulationScope", "SimulationPulseRiseTimeUs", "SimulationPulseDecayTimeUs", "SimulationDecouplingGamma", "SimulationTensileDif", "SimulationWindowAfterDelayMs", "SimulationOuterBoundary" })
            Check.That(DesignInputGuide.Find(key) is not null, $"guide entry for {key}");
    }

    public static void ScopeFiltersLoadedHoles()
    {
        DesignInput big = TestInputs.Compact(CutMethod.BurnParallel);
        big.Width = 7.0; big.Height = 6.0;
        BlastDesign d = DesignEngine.Calculate(big);
        int Charged(SimulationScope s) => SimulationGeometryBuilder.Build(d, new SimulationSettings { OuterMarginM = 1.5, Scope = s }).Holes.Count(h => h.IsCharged);
        HashSet<string> cutIds = d.Pattern.Holes.Where(h => !h.IsEmpty && h.ChargeKg > 0 && ZoneChargingPlanExtensions.ZoneOf(h) == ChargeZone.Cut).Select(h => h.HoleId).ToHashSet();
        HashSet<string> csIds = d.Pattern.Holes.Where(h => !h.IsEmpty && h.ChargeKg > 0 && ZoneChargingPlanExtensions.ZoneOf(h) is ChargeZone.Cut or ChargeZone.Stoping).Select(h => h.HoleId).ToHashSet();
        int whole = Charged(SimulationScope.WholeRound), cs = Charged(SimulationScope.CutAndStoping), cut = Charged(SimulationScope.CutOnly);
        Check.That(cut == cutIds.Count && cut > 0, $"cut only loads the cut holes ({cut} vs {cutIds.Count})");
        Check.That(cs == csIds.Count && cs > cut && whole > cs, $"cut {cut} < cut+stoping {cs} < whole {whole}");
        SimulationGeometry g = SimulationGeometryBuilder.Build(d, new SimulationSettings { OuterMarginM = 1.5, Scope = SimulationScope.CutOnly });
        Check.That(g.Holes.Count == SimulationGeometryBuilder.Build(d, new SimulationSettings { OuterMarginM = 1.5 }).Holes.Count, "unloaded holes stay in the model as voids");
        Check.That(g.Holes.Where(h => h.IsCharged).All(h => cutIds.Contains(h.HoleId)), "only cut holes are charged");
    }

    public static void InSituStressCardsInDeck()
    {
        BlastDesign d = SimulationTests.Template();
        (SimulationGeometry g, MeshModel m) = SimulationTests.TinyModel();
        SimulationSettings off = new() { OuterMarginM = 1.5, EndTimeMs = 40 };
        string sOff = OpenCourantDeckWriter.Build(d, g, m, off).StarterText;
        Check.That(!sOff.Contains("/INIQUA") && !sOff.Contains("/FUNCT/90"), "no in-situ cards when off");

        SimulationSettings on = off with { InSituStress = true, OverburdenDepthM = 300, StressRatioK = 1.5 };
        OpenCourantDeck deck = OpenCourantDeckWriter.Build(d, g, m, on);
        string s = deck.StarterText;
        double sv = d.Input.RockDensityGcm3 * 1000 * 9.81 * 300, sh = 1.5 * sv, sax = d.Input.PoissonsRatio * (sv + sh);
        Check.That(s.Contains("/INIQUA/STRESS"), "/INIQUA/STRESS present");
        Check.That(s.Split('\n').Count(l => l.Contains(E(-sh)) && l.Contains(E(-sv)) && l.Contains(E(-sax))) == deck.ElementCount && deck.ElementCount > 0, "every cell carries (-k sv, -sv, -nu(sh+sv))");
        double bulk = d.Input.YoungsModulusGpa * 1e9 / (3 * (1 - 2 * d.Input.PoissonsRatio));
        double rhoIni = d.Input.RockDensityGcm3 * 1000 * (1 + (sh + sv + sax) / 3 / bulk);
        Check.That(s.Contains("/INIQUA/DENS") && s.Split('\n').Count(l => l.Contains(E(rhoIni))) == deck.ElementCount, "initial density carries the mean stress (the law keeps only the deviator)");
        Check.That(s.Contains("/FUNCT/91") && s.Contains("/CLOAD/700000"), "hole-wall traction release function and CLOAD");
        Check.That(deck.PreRelaxMs >= 5 && deck.SolverEndMs >= deck.PreRelaxMs, "pre-relaxation period precedes the first pulse");
        Check.That(Math.Abs(deck.Trace.Single(t => t.Name == "In-situ vertical stress").Value - sv) < 1e-6 && deck.Trace.Single(t => t.Name == "In-situ vertical stress").Source.Contains("Brown & Hoek 1978"), "sigma_v traced with its source");
        Check.That(s.Contains("/FUNCT/90") && s.Contains("/CLOAD/500000"), "constant boundary force function and CLOAD");
        // Bottom edge of the tiny model: outward normal is -Y, so the boundary force pushes up (+Z in the deck) with sigma_v x half a segment.
        Dictionary<int, MeshNode> byId = m.Nodes.ToDictionary(n => n.Id);
        Dictionary<int, (double Fx, double Fy)> f = OpenCourantDeckWriter.OuterBoundaryForces(m.LinesOf(MeshTags.OuterBoundary).ToList(), m.Cells, byId, sh, sv);
        Check.That(Math.Abs(f.Values.Sum(v => v.Fy) - 4 * sv) < 1e-3 && f.Values.All(v => Math.Abs(v.Fx) < 1e-9), "boundary forces sum to sigma_v x edge length, pointing into the rock");

        SimulationSettings fixedOn = on with { OuterBoundary = SimulationOuterBoundary.Fixed };
        string sf = OpenCourantDeckWriter.Build(d, g, m, fixedOn).StarterText;
        Check.That(sf.Contains("/BCS/1") && !sf.Contains("/BCS/NRF") && sf.Contains("/INIQUA/STRESS") && !sf.Contains("/CLOAD/500000"), "fixed boundary: /BCS, no NRF, no boundary forces");
        string sn = OpenCourantDeckWriter.Build(d, g, m, off).StarterText;
        Check.That(sn.Contains("/BCS/NRF/1") && !sn.Contains("/BCS/1\n"), "default boundary is NRF");
        SimulationSettings odd = on with { OverburdenDepthM = 1000, StressRatioK = 3.0 };
        Check.That(OpenCourantDeckWriter.Build(d, g, m, odd).Warnings.Any(w => w.Contains("Brown & Hoek")), "k outside the Brown and Hoek envelope warns");
    }

    public static void TensileDifScalesFailureStress()
    {
        BlastDesign d = SimulationTests.Template();
        d.Input.TensileStrengthMpa = 6.0; d.Input.YoungsModulusGpa = 31;
        (SimulationGeometry g, MeshModel m) = SimulationTests.TinyModel();
        SimulationSettings st = new() { OuterMarginM = 1.5, EndTimeMs = 40 };
        string a = OpenCourantDeckWriter.Build(d, g, m, st).StarterText;
        string b = OpenCourantDeckWriter.Build(d, g, m, st with { TensileDif = 2.0 }).StarterText;
        Check.That(a.Contains("/FAIL/GENE1/1") && !a.Contains("/FAIL/TENSSTRAIN"), "rock uses the Rankine /FAIL/GENE1 stress cut-off, not the strain criterion");
        Check.That(a.Contains(E(6e6)) && !a.Contains(E(12e6)), "DIF 1: SigP1_max = ft");
        Check.That(b.Contains(E(12e6)) && !b.Contains(E(6e6)), "DIF 2 doubles the stress threshold");
        Check.That(!a.Contains("/FAIL/GENE1/2"), "the wall liner has no failure card");
        OpenCourantDeck deck = OpenCourantDeckWriter.Build(d, g, m, st with { TensileDif = 2.0 });
        Check.That(deck.Trace.Single(t => t.Name == "Tensile strength dynamic increase factor").Source.Contains("Zhang & Zhao 2014"), "DIF source traced");
    }

    public static void CrackBandFractureEnergyTraced()
    {
        BlastDesign d = SimulationTests.Template();
        d.Input.TensileStrengthMpa = 6.0; d.Input.YoungsModulusGpa = 31; d.Input.PoissonsRatio = 0.22;
        (SimulationGeometry g, MeshModel m) = SimulationTests.TinyModel();
        SimulationSettings st = new() { OuterMarginM = 1.5, EndTimeMs = 40 };
        OpenCourantDeck on = OpenCourantDeckWriter.Build(d, g, m, st);
        double kic = 0.145 * 6e6, gf = kic * kic * (1 - 0.22 * 0.22) / 31e9;
        Check.That(Math.Abs(on.Trace.Single(t => t.Name == "Fracture toughness K_Ic").Value - kic) < 1e-6 && on.Trace.Single(t => t.Name == "Fracture toughness K_Ic").Source.Contains("Zhang 2002"), "K_Ic = 0.145 sigma_t, source traced");
        Check.That(Math.Abs(on.Trace.Single(t => t.Name == "Fracture energy G_f").Value - gf) < 1e-9, "G_f = K_Ic^2 (1-nu^2)/E");
        Check.That(on.Trace.Any(t => t.Source.Contains("Bazant & Oh 1983")), "crack-band source traced");
        Check.That(on.StarterText.Contains("/FUNCT/80"), "element-size factor function written");
        string off = OpenCourantDeckWriter.Build(d, g, m, st with { FractureEnergyRegularisation = false }).StarterText;
        Check.That(!off.Contains("/FUNCT/80"), "regularisation off: plain cut-off");
    }

    public static void PulseGammaAndWindowReachTheDeck()
    {
        BlastDesign d = SimulationTests.Template();
        (SimulationGeometry g, MeshModel m) = SimulationTests.TinyModel();
        SimulationSettings st = new() { OuterMarginM = 1.5, EndTimeMs = 100, PulseRiseTimeUs = 80, PulseDecayTimeUs = 1500, DecouplingGamma = 1.4, WindowAfterDelayMs = 15 };
        OpenCourantDeck deck = OpenCourantDeckWriter.Build(d, g, m, st);
        Check.That(deck.Trace.Single(t => t.Name == "Pulse rise time constant").Value == 80 && deck.Trace.Single(t => t.Name == "Pulse decay time constant").Value == 1500, "pulse times");
        Check.That(deck.Trace.Single(t => t.Name == "Decoupling exponent gamma").Value == 1.4, "gamma traced");
        double pb = deck.Trace.Single(t => t.Name == "Borehole peak pressure H1").Value;
        Check.That(Math.Abs(pb - BlastLoadModel.BoreholePressurePa(d.Input.ExplosiveSnapshot.Density, d.Input.ExplosiveSnapshot.VOD, 32, 45.0, 1.4)) < 1, "peak pressure uses gamma 1.4");
        Check.That(Math.Abs(deck.Trace.Single(t => t.Name == "Quiet-time window after each delay").Value - 15) < 1e-9 && deck.Timeline!.WindowMs == 15, "window 15 ms");
    }
}
