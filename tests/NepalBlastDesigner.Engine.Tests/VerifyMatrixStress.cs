using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

/// <summary>
/// VAL-6: "stress" scenario family, generated in code (not from verification/expected_oracle.csv).
/// Covers hard rock / few relief holes (RMR x relief count), the drilled-length law (B7) and the
/// VAL-2 ANFO case. Only RUN/CALC, A11, A12, C6 (per scenario) and B7 (per face) are evaluated;
/// no oracle, G1 or C1 checks. These checks are EXPECTED TO FAIL on engines with the known
/// defects - thresholds are never tuned to make them pass.
/// </summary>
internal static class VerifyMatrixStress
{
    private sealed record Face(string Id, double W, double H);

    private static readonly Face[] Faces =
    [
        new("4.3x4.0", 4.3, 4.0), new("6.4x6.15", 6.4, 6.15), new("8.6x7.76", 8.6, 7.76)
    ];

    private static readonly double[] LengthSet = [1.65, 2.0, 3.3, 5.0];

    public static List<VerifyMatrix.CheckResult> Run()
    {
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        List<VerifyMatrix.CheckResult> all = [];

        // 1. Rock / relief set, advance 3.0 m.
        foreach (Face f in Faces)
        {
            foreach (int rmr in new[] { 45, 65, 80 })
            {
                foreach (int relief in new[] { 1, 2, 0 })
                {
                    string id = $"Stress_{f.Id}_RMR{rmr}_relief{(relief == 0 ? "auto" : relief.ToString(CultureInfo.InvariantCulture))}";
                    RunScenario(id, Make(f.W, f.H, 3.0, 45, 102, relief, rmr, 1150, 32, 80, SprBlastability.Medium, ExplosiveType.CartridgeEmulsion),
                        all, out _, out _);
                }
            }
        }

        // 2. Length set, RMR 55, relief auto.
        foreach (Face f in Faces)
        {
            Dictionary<double, int?> charged = [];
            foreach (double len in LengthSet)
            {
                string id = $"Stress_{f.Id}_RMR55_L{len.ToString("0.0#", CultureInfo.InvariantCulture)}";
                RunScenario(id, Make(f.W, f.H, 0.90 * len, 45, 102, 0, 55, 1150, 32, 80, SprBlastability.Medium, ExplosiveType.CartridgeEmulsion),
                    all, out BlastDesign? d, out string lenNote, requestedL: len);
                charged[len] = d?.Pattern.Holes.Count(h => !h.IsEmpty);
                _ = lenNote;
            }
            all.Add(LengthLaw($"Stress_{f.Id}_RMR55_lengthlaw", charged));
        }

        // 3. ANFO set (VAL-2 input from Probe.cs).
        RunScenario("Stress_8.6x7.76_ANFO64_val2",
            Make(8.6, 7.76, 0.96 * 5.0, 64, 102, 4, 0, 950, 64, 100, SprBlastability.Medium, ExplosiveType.ANFO),
            all, out _, out _);

        return all;
    }

    private static void RunScenario(string id, DesignInput input, List<VerifyMatrix.CheckResult> all, out BlastDesign? design,
        out string lengthNote, double? requestedL = null)
    {
        string note = "";
        lengthNote = "";
        design = null;
        BlastDesign d;
        try
        {
            d = DesignEngine.Calculate(input);
        }
        catch (Exception ex)
        {
            all.Add(new VerifyMatrix.CheckResult(id, "RUN", "CALC", "FAIL", $"DesignEngine.Calculate threw: {ex.Message}"));
            return;
        }
        design = d;

        if (requestedL is double req)
        {
            List<BlastHole> cut = [.. d.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut)];
            double actual = cut.Count > 0 ? cut.Max(h => h.Length) : 0;
            note = Math.Abs(actual - req) > 0.05
                ? $"drilled length {actual:F2} m differs from requested {req:F2} m by more than 0.05 m"
                : $"drilled length {actual:F2} m (requested {req:F2} m)";
        }

        lengthNote = note;
        List<VerifyMatrix.CheckResult> a = VerifyMatrix.CutValidityChecks(id, d, input);
        if (note.Length > 0)
        {
            a = [.. a.Select(c => c.CheckId == "A11" ? c with { Detail = c.Detail + "; " + note } : c)];
        }
        all.AddRange(a);
        all.Add(ZoneShares(id, d));
        // VAL-8 shadow checks (not gating): requested vs delivered advance, and collar overlap over every pair.
        all.Add(ShadowChecks.ToResult(id, "B", "B6R", ShadowChecks.B6R(input.Advance, d.Input.Advance, d.Warnings.Any(w => w.Code is "W111" or "W112"))));
        all.Add(ShadowChecks.ToResult(id, "A", "A13", ShadowChecks.A13(ShadowChecks.CollarsOf(d, input))));
    }

    private static VerifyMatrix.CheckResult ZoneShares(string id, BlastDesign d)
    {
        List<BlastHole> holes = [.. d.Pattern.Holes.Where(h => !h.IsEmpty)];
        List<BlastHole> contour = [.. holes.Where(h => h.Group == HoleGroupType.Contour)];
        List<BlastHole> row = [.. holes.Where(h => h.Group == HoleGroupType.Auxiliary &&
            h.Remarks.Contains("second contour", StringComparison.OrdinalIgnoreCase))];
        List<BlastHole> easer = [.. holes.Where(h => h.Group == HoleGroupType.Stoping)];
        if (easer.Count == 0) return new(id, "C", "C6", "N/A", "no easer (stoping) holes in this design");
        if (row.Count == 0) return new(id, "C", "C6", "N/A", "no row-nearest (second contour) holes in this design");
        if (contour.Count == 0) return new(id, "C", "C6", "N/A", "no contour holes in this design");

        double kc = contour.Average(h => h.ChargeKg), kr = row.Average(h => h.ChargeKg), ke = easer.Average(h => h.ChargeKg);
        const double tol = 0.005;
        // Limits as shares of the easer charge per hole.
        // Cartridged products: contour <= 0.5, row nearest <= 1.0 (NTNU 2A-05 Table 6.1: 1.45 and 3.6 against
        // 3.85 kg, i.e. 0.38 and 0.94).
        // Bulk ANFO / emulsion: 2A-05 sec. 4.31 Contour Charging (mechanised charging) - contour 20-25 % and row nearest the contour
        // 40-60 % of normal charging density. The upper ends, with 10 % allowance for the primer and the
        // different uncharged lengths, give 0.275 and 0.66; Table 6.2 itself has 1.56 and 6.26 against
        // 10.26 kg, i.e. 0.15 and 0.61.
        bool bulk = d.Input.ExplosiveSnapshot?.ExplosiveType is ExplosiveType.ANFO or ExplosiveType.BulkEmulsion;
        double contourLimit = bulk ? 0.275 : 0.5, rowLimit = bulk ? 0.66 : 1.0;
        List<string> failed = [];
        if (kc > contourLimit * ke + tol) failed.Add($"contour {kc:F2} > {contourLimit:0.###} x easer {ke:F2}");
        if (kr > rowLimit * ke + tol) failed.Add($"row-nearest {kr:F2} > {rowLimit:0.###} x easer {ke:F2}");
        string vals = $"kg/hole contour {kc:F2}, row-nearest {kr:F2}, easer {ke:F2} ({(bulk ? "bulk" : "cartridged")} limits {contourLimit:0.###} / {rowLimit:0.###})";
        return new(id, "C", "C6", failed.Count == 0 ? "PASS" : "FAIL",
            failed.Count == 0 ? vals : vals + "; failed: " + string.Join("; ", failed));
    }

    private static VerifyMatrix.CheckResult LengthLaw(string id, Dictionary<double, int?> n)
    {
        if (n.Values.Any(v => v is null)) return new(id, "B", "B7", "N/A", "a length-set scenario failed to calculate");
        int n165 = n[1.65]!.Value, n20 = n[2.0]!.Value, n33 = n[3.3]!.Value, n50 = n[5.0]!.Value;
        string counts = $"charged holes L=1.65: {n165}, L=2.0: {n20}, L=3.3: {n33}, L=5.0: {n50}";
        List<string> failed = [];
        if (n20 > 1.05 * n33) failed.Add($"N(2.0)={n20} > 1.05 x N(3.3)={1.05 * n33:F1}");
        if (n33 > 1.10 * n50) failed.Add($"N(3.3)={n33} > 1.10 x N(5.0)={1.10 * n50:F1}");
        return new(id, "B", "B7", failed.Count == 0 ? "PASS" : "FAIL",
            failed.Count == 0 ? counts : counts + "; failed: " + string.Join("; ", failed));
    }

    private static DesignInput Make(double w, double h, double adv, double hole, double relief, int nRelief, double rmr,
        double rho, double cart, double rws, SprBlastability spr, ExplosiveType type) => new()
    {
        ProjectName = "stress", TunnelName = "stress", Chainage = "0", GeometryType = GeometryType.HorseshoeTunnel,
        Width = w, Height = h, ArchRadius = w / 2, SidewallHeight = Math.Max(0.5, h - w / 2),
        Advance = adv, HoleDiameter = hole, EmptyHoleDiameter = relief, EmptyHoleCount = nRelief,
        ExplosiveSnapshot = new ExplosiveProduct { Density = rho, CartridgeDiameter = cart, RWS = rws, VOD = 4500, ExplosiveType = type },
        SprClass = spr, CutMethod = CutMethod.BurnParallel, BlastDesignMethod = BlastDesignMethod.NTNU,
        DrillingEquipment = DrillingEquipment.BoomJumbo, LookoutAngle = 3, MaxPracticalDepth = 6.0, MaxChargePerDelay = 500,
        RockType = RockType.Gneiss, RMR = rmr, QValue = 0
    };
}
