using System.Globalization;
using System.Text;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

// VAL-0: permanent port of the throw-away probe / sweep programs from
// verification/probe_2026-11-12. Output is deterministic (no timestamps) and is written both
// to stdout and to verification/results/current/probe_<case>.md.
internal static class Probe
{
    private static readonly (string Name, Func<DesignInput> Make)[] Cases =
    [
        ("val1", () => Make("VAL-1 NTNU 6.1 (30m2 poor 48mm L4.3 auto relief 127)", CutMethod.BurnParallel, 6.0, 5.64, 0.90 * 4.3, 48, 127, 0, 1257, 36, 100, SprBlastability.Poor)),
        ("val2", () => Make("VAL-2 NTNU 6.2 (59m2 medium 64mm L5.0 4x102 ANFO)", CutMethod.BurnParallel, 8.6, 7.76, 0.96 * 5.0, 64, 102, 4, 950, 64, 100, SprBlastability.Medium, ExplosiveType.ANFO)),
        ("val2-poor", () => Make("VAL-2b same, Poor", CutMethod.BurnParallel, 8.6, 7.76, 0.96 * 5.0, 64, 102, 4, 950, 64, 100, SprBlastability.Poor, ExplosiveType.ANFO)),
        ("default-15", () => Make("Default Nepal parallel 4.3x4.0 medium 45mm/32mm adv 3.0", CutMethod.BurnParallel, 4.3, 4.0, 3.0, 45, 102, 0, 1150, 32, 80, SprBlastability.Medium)),
        ("default-35", () => Make("Default Nepal parallel 6.4x6.15 medium 45/32 adv 3.0", CutMethod.BurnParallel, 6.4, 6.15, 3.0, 45, 102, 0, 1150, 32, 80, SprBlastability.Medium)),
        ("default-35-good", () => Make("Default Nepal parallel 6.4x6.15 GOOD", CutMethod.BurnParallel, 6.4, 6.15, 3.0, 45, 102, 0, 1150, 32, 80, SprBlastability.Good)),
        ("default-35-poor", () => Make("Default Nepal parallel 6.4x6.15 POOR", CutMethod.BurnParallel, 6.4, 6.15, 3.0, 45, 102, 0, 1150, 32, 80, SprBlastability.Poor)),
        ("vcut-15", () => Make("V-cut field 4.3x4.0 medium adv 3.0", CutMethod.Wedge, 4.3, 4.0, 3.0, 45, 102, 0, 1150, 32, 80, SprBlastability.Medium)),
        ("vcut-35", () => Make("V-cut wide 6.4x6.15 medium adv 3.0", CutMethod.Wedge, 6.4, 6.15, 3.0, 45, 102, 0, 1150, 32, 80, SprBlastability.Medium)),
    ];

    public static int Run(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        string? which = args.Length > 1 ? args[1] : null;
        var selected = new List<(string Name, Func<DesignInput> Make)>();
        if (which is not null && which.Equals("all", StringComparison.OrdinalIgnoreCase))
            selected.AddRange(Cases);
        else if (which is not null && Cases.Any(c => c.Name.Equals(which, StringComparison.OrdinalIgnoreCase)))
            selected.Add(Cases.First(c => c.Name.Equals(which, StringComparison.OrdinalIgnoreCase)));
        else
        {
            Console.Error.WriteLine("Usage: --probe <case|all>. Valid cases: " + string.Join(", ", Cases.Select(c => c.Name)) + ", all");
            return 2;
        }

        var sb = new StringBuilder();
        foreach (var c in selected) RunCase(sb, c.Make());
        string name = which.Equals("all", StringComparison.OrdinalIgnoreCase) ? "all" : selected[0].Name;
        Emit(sb.ToString(), "probe_" + name + ".md", name == "all" ? "all" : selected[0].Name, "--probe " + (name == "all" ? "all" : selected[0].Name), args);
        return 0;
    }

    public static int RunSweep(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        void W(string s) => sb.Append(s).Append('\n');

        W("== Cut-hole count: RMR x relief (auto count = 0), 6.4x6.15, adv 3.0, 45 mm ==");
        W("RMR   c     | 102auto 1x102 2x102 3x102 4x102 | 76auto 89auto 127auto  (cells: reliefN/cutHoles/minBridge_mm/minDist_dg)");
        foreach (double rmr in new[] { 25, 35, 45, 55, 65, 75, 85 })
        {
            var cells = new List<string>();
            foreach ((double dia, int n) in new[] { (102.0, 0), (102, 1), (102, 2), (102, 3), (102, 4), (76, 0), (89, 0), (127, 0) })
            {
                try
                {
                    var d = DesignEngine.Calculate(SweepMake(6.4, 6.15, 3.0, 45, dia, n, rmr));
                    var rel = d.Pattern.Holes.Where(h => h.IsEmpty).ToList();
                    var cut = d.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut).ToList();
                    double dmin = cut.Min(cc => rel.Min(r => Math.Sqrt(Math.Pow(r.X - cc.X, 2) + Math.Pow(r.Y - cc.Y, 2))));
                    double dg = rel[0].Diameter / 1000;
                    cells.Add($"{rel.Count}/{cut.Count}/{(dmin - dg / 2 - 0.0225) * 1000:F0}/{dmin / dg:F2}");
                }
                catch (Exception ex) { cells.Add("ERR:" + ex.Message[..Math.Min(20, ex.Message.Length)]); }
            }
            double c = Math.Clamp(0.00573 * rmr + 0.057, 0.2, 1.0);
            W($"{rmr,3}  {c:F3} | " + string.Join("  ", cells));
        }
        W("\n== Holes & SC vs advance (6.4x6.15, RMR 55, 45/32 mm, auto relief) ==");
        foreach (double adv in new[] { 1.5, 2.0, 2.5, 3.0, 3.5, 4.0, 4.5 })
        {
            var d = DesignEngine.Calculate(SweepMake(6.4, 6.15, adv, 45, 102, 0, 55));
            var g = d.Pattern.Holes.GroupBy(h => h.Group).ToDictionary(x => x.Key, x => x.Count());
            double t(string k) => d.MethodTrace.First(x => x.Item.Contains(k)).Value;
            W($"adv {d.Input.Advance:F2} L {d.Pattern.Holes.First(h => h.Group == HoleGroupType.Cut).Length:F2} charged {d.Pattern.Holes.Count(h => !h.IsEmpty),3} (cut {g.GetValueOrDefault(HoleGroupType.Cut)} stope {g.GetValueOrDefault(HoleGroupType.Stoping)} aux {g.GetValueOrDefault(HoleGroupType.Auxiliary)} contour {g.GetValueOrDefault(HoleGroupType.Contour)} lifter {g.GetValueOrDefault(HoleGroupType.Lifter)}) relief {g.GetValueOrDefault(HoleGroupType.Empty)} kg {d.TotalExplosiveKg:F0} SC {d.SpecificCharge:F2} target {t("target (primary, NTNU"):F2} Kbl {t("Kbl length"):F3} FsStope {t("Stoping area check"):F2}");
        }
        W("\n== Holes & SC vs area (RMR 55, adv 3.0) ==");
        foreach ((double w, double h) in new[] { (3.2, 3.0), (4.3, 4.0), (5.0, 5.0), (6.4, 6.15), (8.0, 7.2), (10.0, 8.5) })
        {
            var d = DesignEngine.Calculate(SweepMake(w, h, 3.0, 45, 102, 0, 55));
            double t(string k) => d.MethodTrace.First(x => x.Item.Contains(k)).Value;
            W($"{w}x{h} A {d.FaceArea:F1} charged {d.Pattern.Holes.Count(x => !x.IsEmpty),3} kg {d.TotalExplosiveKg:F0} SC {d.SpecificCharge:F2} NTNUtarget {t("target (primary, NTNU"):F2} DoED {t("DoED Table 6-9"):F2}  warnings {string.Join(",", d.Warnings.Select(x => x.Code).Distinct().OrderBy(x => x))}");
        }
        Emit(sb.ToString(), "probe_sweep.md", "sweep", "--probe-sweep", args);
        return 0;
    }

    private static void Emit(string text, string fileName, string label, string command, string[] args)
    {
        Console.Out.Write(text);
        Console.Out.Flush();
        string dir = VerifyMatrix.ResultsDir(args, VerifyMatrix.FindRepoRoot());
        Directory.CreateDirectory(dir);
        var md = new StringBuilder();
        md.Append("# Engine probe: ").Append(label).Append('\n');
        md.Append('\n');
        md.Append("Generated by `NepalBlastDesigner.Engine.Tests ").Append(command).Append("` (ticket VAL-0). Deterministic; no timestamp.\n");
        md.Append('\n');
        md.Append("```text\n");
        md.Append(text);
        if (!text.EndsWith('\n')) md.Append('\n');
        md.Append("```\n");
        File.WriteAllText(Path.Combine(dir, fileName), md.ToString(), new UTF8Encoding(false));
    }

    private static DesignInput SweepMake(double w, double h, double adv, double hole, double relief, int nRelief, double rmr, double cart = 32, double rho = 1150, double rws = 80) => new()
    {
        ProjectName = "s", TunnelName = "s", Chainage = "0", GeometryType = GeometryType.HorseshoeTunnel, Width = w, Height = h, ArchRadius = w / 2, SidewallHeight = Math.Max(0.5, h - w / 2),
        Advance = adv, HoleDiameter = hole, EmptyHoleDiameter = relief, EmptyHoleCount = nRelief,
        ExplosiveSnapshot = new ExplosiveProduct { Density = rho, CartridgeDiameter = cart, RWS = rws, VOD = 4500 },
        CutMethod = CutMethod.BurnParallel, BlastDesignMethod = BlastDesignMethod.NTNU, DrillingEquipment = DrillingEquipment.BoomJumbo, LookoutAngle = 3, MaxPracticalDepth = 6.0, MaxChargePerDelay = 500,
        RockType = RockType.Gneiss, RMR = rmr, QValue = 0
    };

    private static DesignInput Make(string name, CutMethod cut, double w, double h, double adv, double hole, double relief, int nRelief,
        double rho, double cart, double rws, SprBlastability spr, ExplosiveType type = ExplosiveType.CartridgeEmulsion) => new()
    {
        ProjectName = name, TunnelName = name, Chainage = "0",
        GeometryType = GeometryType.HorseshoeTunnel, Width = w, Height = h, ArchRadius = w / 2, SidewallHeight = Math.Max(0.5, h - w / 2),
        Advance = adv, HoleDiameter = hole, EmptyHoleDiameter = relief, EmptyHoleCount = nRelief,
        ExplosiveSnapshot = new ExplosiveProduct { Density = rho, CartridgeDiameter = cart, RWS = rws, VOD = 4500, ExplosiveType = type },
        SprClass = spr, CutMethod = cut, BlastDesignMethod = cut == CutMethod.Wedge ? BlastDesignMethod.LangeforsKihlstrom : BlastDesignMethod.NTNU,
        DrillingEquipment = DrillingEquipment.BoomJumbo, LookoutAngle = 3, MaxPracticalDepth = 6.0, MaxChargePerDelay = 500,
        RockType = RockType.Gneiss, RMR = 0, QValue = 0
    };

    private static void RunCase(StringBuilder sb, DesignInput input)
    {
        void W(string s) => sb.Append(s).Append('\n');
        W($"\n===== {input.ProjectName} =====");
        BlastDesign d;
        try { d = DesignEngine.Calculate(input); } catch (Exception ex) { W("ERROR " + ex.Message); return; }
        var holes = d.Pattern.Holes;
        double L = holes.Where(h => h.Group == HoleGroupType.Cut).Select(h => h.Length).DefaultIfEmpty(0).Max();
        W($"area {d.FaceArea:F2} m2  advance {d.Input.Advance:F2}  volume {d.ExcavationVolume:F1}  holes {d.TotalHoles}  kg {d.TotalExplosiveKg:F1}  SC {d.SpecificCharge:F2}  drill {d.TotalDrillingMetres:F0} m  maxKg/delay {d.MaxChargePerDelayActual:F1}");
        string Zone(BlastHole h) => h.Group == HoleGroupType.Auxiliary ? (h.Remarks.Contains("second contour", StringComparison.OrdinalIgnoreCase) ? "RowNearest" : "Aux/easer") : h.Group.ToString();
        foreach (var g in holes.GroupBy(Zone).OrderBy(g => g.Key))
            W($"  {g.Key,-11} n={g.Count(),3}  kg={g.Sum(h => h.ChargeKg),7:F1}  kg/hole={g.Average(h => h.ChargeKg):F2}  len={g.Average(h => h.Length):F2}  stem={g.Average(h => h.StemLength):F2}");
        string[] keys = ["Kbl", "burden", "spacing", "Relief", "relief", "D2", "drill depth", "Rock constant", "target", "quadrangle", "qf", "Cut charge concentration", "DoED Table 6-9", "apex", "V pair", "half-spread", "Stoping area"];
        foreach (var t in d.MethodTrace.Where(t => keys.Any(k => t.Item.Contains(k)) && !t.Item.Contains("cross-check")))
            W($"  T {t.Item} = {t.Value} {t.Unit}");
        var reliefs = holes.Where(h => h.IsEmpty).ToList();
        var cuts = holes.Where(h => h.Group == HoleGroupType.Cut).OrderBy(h => h.DelayNumber).ToList();
        if (reliefs.Count > 0)
        {
            double cx = reliefs.Average(r => r.X), cy = reliefs.Average(r => r.Y);
            W("  relief: " + string.Join(" ", reliefs.Select(r => $"({r.X - cx:F3},{r.Y - cy:F3}) d{r.Diameter:F0}")));
            foreach (var c in cuts)
            {
                double dmin = reliefs.Min(r => Math.Sqrt(Math.Pow(r.X - c.X, 2) + Math.Pow(r.Y - c.Y, 2)));
                double dg = reliefs[0].Diameter / 1000.0;
                W($"  cut ({c.X - cx,6:F3},{c.Y - cy,6:F3}) r={Math.Sqrt(Math.Pow(c.X - cx, 2) + Math.Pow(c.Y - cy, 2)):F3} nearestRelief={dmin:F3} m = {dmin / dg:F2} dg bridge={(dmin - dg / 2 - c.Diameter / 2000):F3}  delay#{c.DelayNumber} {c.DetonatorLabel} t={c.DelayTimeMs:F0} ms  kg={c.ChargeKg:F2}");
            }
        }
        W("  delays: " + string.Join(" | ", holes.Where(h => !h.IsEmpty).GroupBy(h => h.DelayNumber).OrderBy(g => g.Key).Select(g => $"#{g.Key}:{g.First().DetonatorSeries.ToString()[0]}{g.First().DetonatorIntervalNumber}@{g.First().DelayTimeMs:F0}ms n{g.Count()} {g.Sum(h => h.ChargeKg):F0}kg {Zone(g.First())}")));
        foreach (var w in d.Warnings.GroupBy(w => w.Code).OrderBy(g => g.Key)) W($"  W {w.Key} [{w.First().Severity}] x{w.Count()} {w.First().Message}");
        var po = d.PredictedOutcomes;
        if (po != null) W($"  outcomes: P50 {po.Fragmentation.P50M} P80 {po.Fragmentation.P80M} n {po.Fragmentation.UniformityIndexN} fines {po.Fragmentation.FinesPercent}% | Rd cut {po.Damage.CutDamageRadiusM} stope {po.Damage.StopingDamageRadiusM} contour {po.Damage.ContourDamageRadiusM} (B {po.Damage.ContourBurdenM}) | PPV {po.Vibration.PpvMms} mm/s @ {po.Vibration.ReceiverDistanceM} m");
    }
}
