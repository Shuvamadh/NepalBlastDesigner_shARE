using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

/// <summary>
/// ENG-1 field comparison: runs the V-cut engine on the face geometry of the owner's real Nepali
/// V-cut drawings and prints engine vs drawing side by side. Invoked with --field-vcut.
/// Drawing values were read from the project DWGs (converted to DXF, 2026-09-25):
///  - FR-03, project drawing
///  - FR-04, project drawing (Dec 2023)
///  - FR-05 past project drawing (right-hand V-cut design)
///  - FR-02, contractor blasting design drawing (30 Aug 2021)
/// </summary>
internal static class FieldVCutCompare
{
    internal sealed record FieldCase(string Name, double W, double H, double Advance, int Holes,
        double CollarGapM, double AngleToFaceDeg, int CutHoles, double CutDepthM);

    internal static readonly FieldCase[] Cases =
    [
        new("FR-03", 3.15, 3.02, 2.85, 48, 0.60, 85, 6, 3.0),
        new("FR-04", 3.20, 3.20, 2.85, 39, 0.80, 85, 8, 3.0),
        new("FR-05 Blast Design", 3.90, 4.50, 2.85, 47, 0.80, 85, 8, 3.0),
        // FR-02: height 5.85 m reproduces the drawing table's 23.171 m2 excavation area; table = 76 holes, 98.744 kg, 1.58 kg/m3.
        new("FR-02", 4.30, 5.85, 2.70, 76, 0.70, 78, 18, 3.06),
    ];

    internal static DesignInput Input(FieldCase c, int rockClass = 3) => new()
    {
        ProjectName = "FieldVCut", TunnelName = c.Name, Chainage = "CH 0+000",
        GeometryType = GeometryType.HorseshoeTunnel,
        Width = c.W, Height = c.H, ArchRadius = c.W / 2.0,
        SidewallHeight = Math.Max(0.3, c.H - c.W / 2.0),
        Advance = c.Advance, HoleDiameter = 45, EmptyHoleDiameter = 102,
        RockMassQualityClass = rockClass, RMR = 0, QValue = 0,
        SprClass = BlastabilityMapper.ChargeDemandFromRockClass(rockClass),
        ExplosiveSnapshot = new ExplosiveProduct { Density = 1150, CartridgeDiameter = 32, RWS = 80, VOD = 4500 },
        CutMethod = CutMethod.Wedge, BlastDesignMethod = BlastDesignMethod.LangeforsKihlstrom,
        DrillingEquipment = DrillingEquipment.Jackhammer, LookoutAngle = 3,
        MaxPracticalDepth = 6.0, MaxChargePerDelay = 20, RockType = RockType.Gneiss
    };

    public static int Run()
    {
        string? traceCase = Environment.GetEnvironmentVariable("NBD_FIELD_VCUT_TRACE");
        if (!string.IsNullOrEmpty(traceCase))
        {
            // Debug aid: "W,H,advance,rockClass" -> print the method trace and hole groups.
            double[] v = traceCase.Split(',').Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            DesignInput ti = Input(new FieldCase("trace", v[0], v[1], v[2], 0, 0, 0, 0, 0), (int)v[3]);
            if (v.Length > 4) ti.ContourChargingMode = (ContourChargingMode)(int)v[4];
            if (v.Length > 5 && v[5] > 0)
            {
                // 6th value 1 = NTNU parallel cut (same inputs as the verify-matrix parallel rows).
                ti.CutMethod = CutMethod.BurnParallel; ti.BlastDesignMethod = BlastDesignMethod.NTNU;
                ti.DrillingEquipment = DrillingEquipment.BoomJumbo;
            }
            BlastDesign t = DesignEngine.Calculate(ti);
            foreach (DesignTraceEntry e in t.MethodTrace) Console.WriteLine($"{e.Item} = {e.Value} {e.Unit} | {e.Formula}");
            foreach (var g in t.Pattern.Holes.GroupBy(h => h.Group)) Console.WriteLine($"{g.Key}: {g.Count()} holes, {g.Sum(h => h.ChargeKg):0.0} kg, {g.Average(h => h.ChargeKg):0.00} kg/hole, len {g.Average(h => h.Length):0.00}");
            Console.WriteLine($"area {t.FaceArea:0.00} m2, total {t.TotalExplosiveKg:0.0} kg, SC {t.SpecificCharge:0.00}, charged holes {t.Pattern.Holes.Count(h => !h.IsEmpty)}");
            foreach (BlastHole h in t.Pattern.Holes.Where(h => h.Group is HoleGroupType.Auxiliary or HoleGroupType.Stoping))
                Console.WriteLine($"  {h.HoleId} {h.Group} ring={h.ProductionRingIndex} x={h.X:0.00} y={h.Y:0.00} kg={h.ChargeKg:0.00} {h.Remarks}");
            PatternQualityReport q = PatternQualityAnalyzer.Analyze(t);
            Console.WriteLine($"row-nearest coverage={q.RowNearestContourCoverageRatio}; issues: {string.Join("; ", q.Issues)}");
            return 0;
        }
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Console.WriteLine("case | holes eng/field | advance eng/req | cut holes eng/field | cut collar gap eng/field | cut angle-to-face eng/field | cut depth eng/field | SC kg/m3");
        foreach (FieldCase c in Cases)
        {
            BlastDesign d = DesignEngine.Calculate(Input(c));
            string? dump = Environment.GetEnvironmentVariable("NBD_FIELD_VCUT_DUMP");
            if (!string.IsNullOrEmpty(dump))
            {
                Directory.CreateDirectory(dump);
                File.WriteAllLines(Path.Combine(dump, c.Name.Replace(' ', '_') + ".csv"),
                    new[] { "id,group,x,y,bx,by,len,angle,kg,ms" }.Concat(d.Pattern.Holes.Select(h =>
                        $"{h.HoleId},{h.Group},{h.X:0.###},{h.Y:0.###},{h.BottomX:0.###},{h.BottomY:0.###},{h.Length:0.##},{h.Angle:0.#},{h.ChargeKg:0.##},{h.DelayTimeMs:0}")));
            }
            List<BlastHole> cut = d.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut).ToList();
            double gap = cut.Count == 0 ? 0 : cut.Where(h => h.X > 0).Select(h => h.X).DefaultIfEmpty(0).Min() * 2;
            double maxDepth = cut.Count == 0 ? 0 : cut.Max(h => h.BottomAdvance);
            double angle = cut.Count == 0 ? 0 : cut.Select(h => 90 - Math.Abs(h.Angle)).Min();
            Console.WriteLine($"{c.Name} | {d.Pattern.Holes.Count(h => !h.IsEmpty)}/{c.Holes} | {d.ExcavationVolume / d.FaceArea:0.00}/{c.Advance:0.00} | " +
                $"{cut.Count}/{c.CutHoles} | {gap:0.00}/{c.CollarGapM:0.00} | {angle:0.0}/{c.AngleToFaceDeg:0} | {maxDepth:0.00}/{c.CutDepthM:0.00} | {d.SpecificCharge:0.00}");
        }
        return 0;
    }
}
