using System.Text.RegularExpressions;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

namespace NepalBlastDesigner.Export.CalcNote;

// Rock-mass flow (section 3), hole-group chain and charging (sections 6-7), firing (section 9), traceability map and the
// annotation pass that gives every block an Id and every step its Uses list.
public static partial class CalcNoteBuilder
{
    // ---------------------------------------------------------------------------------------------------------------
    // Hole zones
    // ---------------------------------------------------------------------------------------------------------------

    private enum Zone { Cut, Easer, Stoping, Row, Contour, Lifter }

    private static readonly Zone[] ZoneOrder = [Zone.Cut, Zone.Easer, Zone.Stoping, Zone.Row, Zone.Contour, Zone.Lifter];

    private static Zone? ZoneOf(BlastHole h) => h.Group switch
    {
        HoleGroupType.Cut => Zone.Cut,
        HoleGroupType.Lifter => Zone.Lifter,
        HoleGroupType.Contour => Zone.Contour,
        HoleGroupType.Stoping => Zone.Stoping,
        HoleGroupType.Auxiliary => (h.Remarks ?? "").Contains("second contour", StringComparison.OrdinalIgnoreCase) ? Zone.Row : Zone.Easer,
        _ => null
    };

    private static HoleGroupType GroupOfZone(Zone z) => z switch
    {
        Zone.Cut => HoleGroupType.Cut,
        Zone.Lifter => HoleGroupType.Lifter,
        Zone.Contour => HoleGroupType.Contour,
        Zone.Stoping => HoleGroupType.Stoping,
        _ => HoleGroupType.Auxiliary
    };

    private static string ZoneName(Ctx c, Zone z) => z switch
    {
        Zone.Cut => "Cut",
        Zone.Easer => c.VCut ? "Easers, spreaders" : "Easers",
        Zone.Stoping => "Stoping",
        Zone.Row => "Row nearest contour",
        Zone.Contour => "Contour",
        _ => "Lifters"
    };

    private static ChargeZone ChargeZoneOf(Zone z) => z switch
    {
        Zone.Cut => ChargeZone.Cut,
        Zone.Lifter => ChargeZone.Lifter,
        Zone.Contour => ChargeZone.Contour,
        Zone.Row => ChargeZone.RowNearestContour,
        _ => ChargeZone.Stoping
    };

    private sealed class ZoneStat
    {
        public Zone Zone;
        public List<BlastHole> H = [];
        public int N => H.Count;
        public double Lh => H.Average(h => h.Length);
        public double UL => H.Average(h => h.StemLength);
        public double Lb => H.Average(h => h.BottomChargeLength);
        public double Lc => H.Average(h => h.ColumnChargeLength);
        /// <summary>The cut is one uniform string charge (the engine records it in the bottom fields); shown as a column.</summary>
        public bool Uniform => Zone == Zone.Cut;
        public double ShownLb => Uniform ? 0 : Lb;
        public double ShownLc => Uniform ? Lb + Lc : Lc;
        public double Qh => H.Average(h => h.ChargeKg);
        public double Total => H.Sum(h => h.ChargeKg);
        public double Cart => H.Average(h => h.BottomCartridgeCount + h.ColumnCartridgeCount);
        public double CartIssued => H.Sum(h => Math.Ceiling(h.BottomCartridgeCount - 1e-6) + Math.Ceiling(h.ColumnCartridgeCount - 1e-6));
        public double QbKg => H.Average(h => h.BottomChargeKg);
        public double QcKg => H.Average(h => h.ColumnChargeKg);
        public double QbConc { get { double l = H.Sum(h => h.BottomChargeLength); return l > 1e-9 ? H.Sum(h => h.BottomChargeKg) / l : 0; } }
        public double QcConc
        {
            get
            {
                if (Uniform) { double lu = H.Sum(h => h.BottomChargeLength + h.ColumnChargeLength); return lu > 1e-9 ? H.Sum(h => h.BottomChargeKg + h.ColumnChargeKg) / lu : 0; }
                double l = H.Sum(h => h.ColumnChargeLength);
                return l > 1e-9 ? H.Sum(h => h.ColumnChargeKg) / l : 0;
            }
        }
    }

    private static List<ZoneStat> Zones(Ctx c) =>
        c.Holes.Where(h => !h.IsEmpty && h.ChargeKg > 0)
            .Select(h => (h, z: ZoneOf(h)))
            .Where(t => t.z is not null)
            .GroupBy(t => t.z!.Value)
            .OrderBy(g => Array.IndexOf(ZoneOrder, g.Key))
            .Select(g => new ZoneStat { Zone = g.Key, H = g.Select(t => t.h).ToList() })
            .ToList();

    private static double Qf(ExplosiveProduct p) => p.Density * Math.PI * Math.Pow(p.CartridgeDiameter / 1000.0, 2) / 4.0;

    private static double GuardFactor(double f) => double.IsFinite(f) && f > 0.5 && f < 1.5 ? f : 1.0;

    private static StructuralBlastAdjustment Structural(Ctx c) => GeologyNormalizer.Normalize(c.In).StructuralAdjustment;

    /// <summary>Effective charge multiplier of a zone: the entered multiplier times the structural factor (as the engine applies them).</summary>
    private static double Mult(Ctx c, Zone z)
    {
        StructuralBlastAdjustment a = Structural(c);
        DesignInput i = c.In;
        return z switch
        {
            Zone.Cut => i.CutChargeMultiplier * GuardFactor(a.CutChargeFactor),
            Zone.Lifter => i.LifterChargeMultiplier,
            Zone.Stoping or Zone.Easer => i.StopingChargeMultiplier * GuardFactor(a.StopingChargeFactor),
            _ => i.ContourChargeMultiplier * GuardFactor(a.ContourChargeFactor)
        };
    }

    private static double EnteredMult(Ctx c, Zone z) => z switch
    {
        Zone.Cut => c.In.CutChargeMultiplier,
        Zone.Lifter => c.In.LifterChargeMultiplier,
        Zone.Stoping or Zone.Easer => c.In.StopingChargeMultiplier,
        _ => c.In.ContourChargeMultiplier
    };

    private static double? Burden(Ctx c, Zone z) => z switch
    {
        Zone.Lifter => c.T.Val("Lifter burden B"),
        Zone.Stoping or Zone.Easer => c.T.Val("Stoping burden B"),
        Zone.Row => c.T.Val("Row-nearest-contour burden B"),
        Zone.Contour => c.T.Val("Contour burden B"),
        _ => c.VCut ? c.T.Val("V-plane cut burden") : null
    };

    private static double? Spacing(Ctx c, Zone z) => z switch
    {
        Zone.Lifter => c.T.Val("Lifter spacing S"),
        Zone.Stoping or Zone.Easer => c.T.Val("Stoping spacing S"),
        Zone.Row => c.T.Val("Row-nearest-contour spacing S"),
        Zone.Contour => c.T.Val("Contour spacing S"),
        _ => null
    };

    private static string BurdenSymbol(Ctx c, Zone z) => (c.VCut, z) switch
    {
        (true, Zone.Stoping or Zone.Easer) => "B",
        (true, Zone.Lifter) => "B_{lifter}",
        (true, Zone.Row) => "B_{row}",
        (true, Zone.Contour) => "B_{cont}",
        (true, _) => "B_{cut}",
        (false, Zone.Stoping or Zone.Easer) => "V_{stop}",
        (false, Zone.Lifter) => "V_{lifter}",
        (false, Zone.Row) => "V_{row}",
        _ => "V_{cont}"
    };

    private static bool Near(double a, double b) => Math.Abs(a - b) <= Math.Max(0.015, 0.04 * Math.Abs(b));

    private static string UlRule(Ctx c, ZoneStat z)
    {
        double ul = z.UL, lh = z.Lh, d = c.Dm;
        if (Near(ul, 0.1 * lh)) return "0.1 l_h";
        if (Near(ul, 0.3 * lh)) return "0.3 l_h";
        if (Near(ul, 10 * d)) return "10 d";
        if (Burden(c, z.Zone) is { } b)
            foreach (double k in new[] { 0.2, 0.5 })
                if (Near(ul, k * b)) return $"{Sig(k, 2)} B";
        return $"{F(ul, 2)} m";
    }

    private static string Times(double k) => Math.Abs(k - 1) < 0.03 ? "" : Sig(k, 2) + " ";

    private static string ConcRule(Ctx c, ZoneStat z, double conc, bool bottom)
    {
        if (conc <= 0) return "-";
        if (!bottom && z.Zone == Zone.Cut) return "q_cut";
        if (!bottom && z.Zone == Zone.Contour && c.T.Get("Contour charging") is not null && !Near(conc, Qf(c.In.ProductFor(ChargeZone.Contour)) * Mult(c, Zone.Contour))) return "q_cont";
        double qf = Qf(c.In.ProductFor(ChargeZoneOf(z.Zone)));
        double m = Mult(c, z.Zone);
        if (qf <= 0 || m <= 0) return $"{F(conc, 3)} kg/m";
        double k = conc / (qf * m);
        return Times(k) + "q_f" + (Math.Abs(m - 1) < 1e-9 ? "" : " m");
    }

    // ---------------------------------------------------------------------------------------------------------------
    // 3 Rock mass and its effect on the design
    // ---------------------------------------------------------------------------------------------------------------

    private static readonly string[] RomanClass = ["-", "I", "II", "III", "IV", "V", "VI"];

    private static List<CalcBlock> RockBlocks(Ctx c)
    {
        DesignInput i = c.In;
        List<CalcBlock> b = [];
        BlastabilityMapper.ChargeDemandResolution dem = BlastabilityMapper.ResolveChargeDemand(i);
        string basis = i.RockMassQualityBasis ?? "";

        // governing input of the charge demand (same order as the engine)
        string gov = basis == RockBasis.Blastability ? "SPR"
            : basis == RockBasis.Direct && i.RockMassQualityClass is >= 1 and <= 6 ? "class"
            : basis == RockBasis.Q && i.QValue > 0 ? "Q"
            : basis == RockBasis.Rmr && i.RMR > 0 ? "RMR"
            : i.RockMassQualityClass is >= 1 and <= 6 ? "class" : i.QValue > 0 ? "Q" : i.RMR > 0 ? "RMR" : "SPR";

        b.Add(new CalcSubheading("", "Rock class and charge demand"));
        if (dem.RockClass is >= 1 and <= 6 && gov != "SPR")
        {
            string cls = RomanClass[dem.RockClass];
            (string subst, string[] uses) = gov switch
            {
                "Q" => ($"Q_{{rm}} = {Sig(i.QValue, 3)} \\to \\text{{class {cls}}}", new[] { "Q_{rm}" }),
                "RMR" => ($"RMR = {Sig(i.RMR, 3)} \\to \\text{{class {cls}}}", new[] { "RMR" }),
                _ => ($"\\text{{class {cls} entered}}", Array.Empty<string>())
            };
            b.Add(St("Rock class", "C_{rock}", "", subst, cls, "", "Barton et al. (1974); TUNDRA six-class limits after DoED Table 6-7",
                gov == "Q" ? "Q limits 40, 10, 1, 0.1, 0.01." : gov == "RMR" ? "RMR limits 80, 60, 40, 20, 10." : "", null, uses));
            b.Add(St("Charge demand", "D_{ch}", "", "C_{rock} \\to \\text{SPR}", dem.Spr.ToString(), "", RcApprox,
                "Classes I-II Poor, III-IV Medium, V-VI Good. Demand, not stability.", null, ["C_{rock}"]));
        }
        else
        {
            b.Add(St("Charge demand", "D_{ch}", "", "\\text{SPR class entered}", i.SprClass.ToString(), "", NtnuRef + ", sec. 3.1", "", null, ["\\text{SPR}"]));
        }

        // rock constant c
        if (c.T.Get("Rock constant c") is { } ce)
        {
            double calcC = Math.Clamp(0.00573 * i.RMR + 0.057, 0.2, 1.0);
            bool fromRmr = i.RMR > 0 && ce.Formula.Contains("0.00573", StringComparison.Ordinal);
            b.Add(St("Rock constant", "c", fromRmr ? "0.00573 \\cdot RMR + 0.057" : "", fromRmr && Close(calcC, ce.Value, 0.03) ? $"0.00573 \\cdot {Sig(i.RMR)} + 0.057" : "",
                Sig(ce.Value, 3), "kg/m^{3}", fromRmr ? Lee02 + ", Eq. 1" : RcApprox,
                c.VCut ? "Clamped to 0.2 to 1.0." : "Cross-check only; not applied to this pattern."));
        }

        // structural correction
        GeologyDesignBasis geo = GeologyNormalizer.Normalize(i);
        DiscontinuitySet? set = geo.DiscontinuitySets.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s.OrientationResult.StrikeRelationToTunnel));
        List<CalcBlock> structural = [];
        if (set is not null)
        {
            StructuralOrientationResult o = set.OrientationResult;
            StructuralBlastAdjustment adj = geo.StructuralAdjustment;
            double dd = set.DipDirectionDeg ?? 0, da = set.DipAngleDeg ?? 0;
            string kind = set.SetType;
            structural.Add(new CalcSubheading("", $"Structural correction ({kind} against the drive)"));
            structural.Add(St("Strike of the structure", "\\psi", "DD - 90", $"{Sig(dd, 4)} - 90", Sig(o.StrikeDeg ?? 0, 4), "\\deg", "Geometry (strike = dip direction - 90)", "", null, ["DD"]));
            structural.Add(St("Strike to drive angle", "\\gamma", "\\text{acute}(\\psi - \\theta_{az})", $"\\text{{acute}}({Sig(o.StrikeDeg ?? 0, 4)} - {Sig(i.AzimuthDegrees, 4)})",
                Sig(o.StrikeTunnelAngleDeg ?? 0, 3), "\\deg", "Geometry", $"Strike {o.StrikeRelationToTunnel} to the drive (limits 30°, 60°)."));
            structural.Add(St("Orientation class", "C_{or}", "", $"\\text{{strike {Txt(o.StrikeRelationToTunnel)}, {Txt(o.DipClass)} dip {Sig(da, 3)}°, {(o.DrivesWithDip ? "with" : "against")} dip}}",
                o.OrientationClass, "", "Bieniawski (1989), RMR89 joint orientation, tunnels",
                $"RMR89 adjustment {o.RmrOrientationAdjustment}." + (o.VulnerableSide is "" or "none" ? "" : $" Vulnerable: {o.VulnerableSide}."), null, ["\\gamma", "DA"]));
            (string title, string sym, double f, string what)[] fs =
            [
                ("Cut charge factor", "f_{cut}", GuardFactor(adj.CutChargeFactor), "cut charge multiplier"),
                ("Stoping charge factor", "f_{stop}", GuardFactor(adj.StopingChargeFactor), "stoping and easer charge multiplier"),
                ("Contour charge factor", "f_{cont}", GuardFactor(adj.ContourChargeFactor), "contour and row-nearest charge multiplier"),
                ("Contour spacing factor", "f_{S,cont}", GuardFactor(adj.ContourSpacingFactor), "contour spacing"),
                ("Round length factor", "f_{I}", GuardFactor(adj.RoundLengthFactor), "requested advance")
            ];
            foreach ((string title, string sym, double f, string what) in fs.Where(x => Math.Abs(x.f - 1) > 1e-9))
                structural.Add(St(title, sym, "", $"\\text{{class {Txt(o.OrientationClass)}}}", Sig(f, 3), "-",
                    RcApprox + " (direction after NTNU 2A-05 sec. 2.1; Langefors & Kihlström 1963; Konya)", "", null, ["C_{or}"]));
            List<IReadOnlyList<string>> rows = fs.Select(x => (IReadOnlyList<string>)[x.sym.Replace("{", "").Replace("}", ""), F(x.f, 2), x.what, Math.Abs(x.f - 1) > 1e-9 ? "applied" : "none"]).ToList();
            rows.Add(["-", "-", "lifter holes", "no structural factor"]);
            structural.Add(new CalcTable("Structural correction factors (orientation class: Bieniawski 1989; magnitudes: TUNDRA engineering approximation, confirm on site)",
                ["Factor", "Value", "Multiplies", "Status"], rows, [1], [1.2, 0.8, 3.5, 1.5]));
            if (Math.Abs(GuardFactor(adj.RoundLengthFactor) - 1) > 1e-9)
                structural.Add(St("Requested advance after the structural factor", "I_{eff}", "f_{I} \\cdot I_{req}", $"{Sig(GuardFactor(adj.RoundLengthFactor), 3)} \\cdot {Sig(i.Advance)}",
                    Sig(c.T.Val("Requested advance") ?? i.Advance * GuardFactor(adj.RoundLengthFactor), 4), "m", RcApprox));
        }

        b.Add(new CalcSubheading("", "Rock input to design effect"));
        b.Add(RockEffectTable(c, dem, gov, set));
        b.AddRange(structural);
        return b;
    }

    private static CalcTable RockEffectTable(Ctx c, BlastabilityMapper.ChargeDemandResolution dem, string gov, DiscontinuitySet? set)
    {
        DesignInput i = c.In;
        List<IReadOnlyList<string>> rows = [];
        void Row(string input, string value, string derived, string feeds, string status) => rows.Add([input, value, derived, feeds, status]);
        string role(string key) => gov == key ? "Governs charge demand" : "Checked against the governing input";
        string cls = dem.RockClass is >= 1 and <= 6 ? $"class {RomanClass[dem.RockClass]}, demand {dem.Spr}" : $"demand {dem.Spr}";
        string ntnuFeeds = "SPR picks the Poor/Good curves of Figs 3.7, 3.8, 3.10, 4.1 and the columns of Tables 3.2/3.3";
        string vcutFeeds = "Review target q_ref only; the pattern does not depend on SPR";

        if (i.QValue > 0) Row("Q-value, Q_rm", Sig(i.QValue, 3), cls, c.VCut ? vcutFeeds : ntnuFeeds, gov == "Q" ? (c.VCut ? "Governs (review target only)" : "Applied") : role("Q"));
        else Row("Q-value, Q_rm", "not entered", "-", "-", "Not entered");
        if (i.RMR > 0)
            Row("RMR", Sig(i.RMR, 3), c.T.Val("Rock constant c") is { } cv ? $"c = {Sig(cv, 3)} kg/m³" : "c",
                c.VCut ? "c sets B_cut, q_cut and B (Langefors), via c-bar" : "c enters the cut-geometry cross-check only",
                c.VCut ? "Applied" : "Cross-check only");
        else Row("RMR", "not entered", "-", "-", "Not entered");
        double? h = c.T.Val("BI hardness H");
        string hardness = i.ProtodyakonovF > 0 ? $"H = 12 f = {Sig(h ?? 12 * i.ProtodyakonovF, 3)}" : i.UCS > 0 ? $"H = 0.9 UCS = {Sig(h ?? 0.9 * i.UCS, 3)}" : "-";
        Row("UCS", i.UCS > 0 ? Sig(i.UCS, 3) + " MPa" : "not entered", i.ProtodyakonovF > 0 ? "not used while f is entered" : hardness,
            "BI hardness, then rock factor A_r and X_m; Auto cut recommendation", i.UCS > 0 ? "Prediction only" : "Not entered");
        if (i.ProtodyakonovF > 0) Row("Protodyakonov f", Sig(i.ProtodyakonovF, 3), hardness, "BI hardness, then A_r and X_m", "Prediction only");
        Row("Rock density", i.RockDensityGcm3 > 0 ? Sig(i.RockDensityGcm3, 3) + " g/cm³" : "not entered", c.T.Val("BI specific gravity influence SGI") is { } sg ? $"SGI = {Sig(sg, 3)}" : "-",
            "BI, then A_r and X_m", i.RockDensityGcm3 > 0 ? "Prediction only" : "Not entered");
        Row("RQD", i.RQD > 0 ? Sig(i.RQD, 3) + " %" : "not entered", c.T.Val("BI rock-mass description RMD") is { } rmd ? $"RMD = {Sig(rmd, 3)}" : "-", "BI, then A_r and X_m", i.RQD > 0 ? "Prediction only" : "Not entered");
        Row("Joint spacing, s_j", i.JointSpacing > 0 ? Sig(i.JointSpacing, 3) + " m" : "not entered", c.T.Val("BI joint plane spacing JPS") is { } jps ? $"JPS = {Sig(jps, 3)}" : "-",
            "BI, then A_r and X_m", i.JointSpacing > 0 ? "Prediction only" : "Not entered");
        if (set is not null)
        {
            StructuralBlastAdjustment adj = Structural(c);
            List<string> eff = [];
            if (Math.Abs(GuardFactor(adj.CutChargeFactor) - 1) > 1e-9) eff.Add("cut charge");
            if (Math.Abs(GuardFactor(adj.StopingChargeFactor) - 1) > 1e-9) eff.Add("stoping charge");
            if (Math.Abs(GuardFactor(adj.ContourChargeFactor) - 1) > 1e-9) eff.Add("contour charge");
            if (Math.Abs(GuardFactor(adj.ContourSpacingFactor) - 1) > 1e-9) eff.Add("contour spacing");
            if (Math.Abs(GuardFactor(adj.RoundLengthFactor) - 1) > 1e-9) eff.Add("round length");
            Row(set.SetType == "foliation" ? "Foliation DD / DA" : "Joint set DD / DA", $"{Sig(set.DipDirectionDeg ?? 0, 4)} / {Sig(set.DipAngleDeg ?? 0, 3)}°",
                $"class {set.OrientationResult.OrientationClass}; JPO = {(c.T.Val("BI joint plane orientation JPO") is { } jpo ? Sig(jpo, 3) : "-")}",
                eff.Count == 0 ? "no factor changes for this class; JPO in BI" : string.Join(", ", eff) + "; JPO in BI", eff.Count == 0 ? "No change" : "Applied");
        }
        else Row("Foliation / joint DD / DA", "not entered", "-", "no structural correction; JPO neutral in BI", "Not entered");
        Row("Rock type", Words(i.RockType.ToString()), $"suggested demand {BlastabilityMapper.SuggestFromRockType(i.RockType)}",
            "RMD term of BI; Auto cut recommendation; not the charge-demand basis", "Prediction only");
        Row("Tensile strength, σ_t", i.TensileStrengthMpa > 0 ? Sig(i.TensileStrengthMpa, 3) + " MPa" : "not entered", "-",
            i.DamageCriticalPpvMms > 0 ? "V_crit entered, so not used" : "critical damage PPV", i.DamageCriticalPpvMms > 0 ? "Not used by this method" : "Prediction only");
        return new CalcTable("Rock input to parameter to design effect (BI = blastability index; A_r = rock factor of the Kuz-Ram model)",
            ["Rock input", "Value", "Parameter", "Feeds", "Status"], rows, [], [1.6, 1.1, 2.1, 4, 1.7], false, null, 7.5);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // 6 Layout by hole group (table; the burden and spacing steps are in the method blocks)
    // ---------------------------------------------------------------------------------------------------------------

    private static CalcTable LayoutTable(Ctx c)
    {
        List<IReadOnlyList<string>> rows = [];
        List<string?> colors = [];
        foreach (Zone z in ZoneOrder)
        {
            List<BlastHole> hs = c.Holes.Where(h => !h.IsEmpty && ZoneOf(h) == z).ToList();
            if (hs.Count == 0) continue;
            string b = "-", s = "-", rule;
            double? bb = Burden(c, z), ss = Spacing(c, z);
            if (z == Zone.Cut && !c.VCut)
            {
                double a = c.T.Val("Cut: required charged-to-relief distance") ?? 0;
                List<double> vs = c.T.Items.Where(t => Regex.IsMatch(t.Item.Trim(), @"^Cut stage \d+ burden V") && IsFinite(t.Value)).Select(t => t.Value).ToList();
                b = a > 0 ? (vs.Count > 0 ? $"{F(a, 2)} to {F(vs.Max(), 2)}" : F(a, 2)) : "-";
                rule = "a = 1.75 d_g (Table 3.1); V_k from Fig. 3.8 at W_b";
            }
            else
            {
                if (bb is > 0) b = F(bb.Value, 2);
                if (ss is > 0) s = F(ss.Value, 2);
                rule = c.VCut
                    ? z switch
                    {
                        Zone.Cut => "B = 21.5 d (0.35 / c)",
                        Zone.Stoping or Zone.Easer => z == Zone.Stoping ? "B Langefors; S = 1.25 B" : "as stoping",
                        Zone.Row => "B = B_stop; S = 1.1 B",
                        Zone.Contour => "S = 15 d; B = S / 0.8",
                        _ => "B = B_stop; S = B"
                    }
                    : z switch
                    {
                        Zone.Stoping => "√(F_s / 1.2) f_L f_q; S = 1.2 B",
                        Zone.Contour => "table × f_L (no f_q)",
                        _ => "table × f_L f_q"
                    };
            }
            BlastHole first = hs.OrderBy(h => h.DelayTimeMs).First(), last = hs.OrderBy(h => h.DelayTimeMs).Last();
            string delay = HoleDelay(first) == HoleDelay(last) ? HoleDelay(first) : $"{HoleDelay(first)} to {HoleDelay(last)}";
            rows.Add([ZoneName(c, z), N(hs.Count), b, s, rule, F(hs.Average(h => h.Length), 2), delay]);
            colors.Add(RoundCadPalette.ForGroup(GroupOfZone(z)));
        }
        int relief = c.Holes.Count(h => h.IsEmpty);
        if (relief > 0)
        {
            rows.Insert(0, ["Relief", N(relief), "-", "-", $"d_g = {Sig(c.In.EmptyHoleDiameter, 3)} mm, uncharged", F(c.Holes.Where(h => h.IsEmpty).Average(h => h.Length), 2), "-"]);
            colors.Insert(0, RoundCadPalette.ForGroup(HoleGroupType.Empty));
        }
        rows.Add(["Total", N(c.Holes.Count), "", "", "", "", ""]);
        colors.Add(null);
        return new CalcTable("Hole layout by group: burden B, spacing S (m), source relation and hole length l_h", ["Group", "Holes", "B m", "S m", "Relation", "l_h m", "Delay"],
            rows, [1, 2, 3, 5], [2.2, 0.8, 1.5, 0.9, 4, 0.9, 2], true, colors, 8);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // 7 Charging by hole group
    // ---------------------------------------------------------------------------------------------------------------

    private static List<CalcBlock> ChargingBlocks(Ctx c)
    {
        List<CalcBlock> b = [];
        List<ZoneStat> zs = Zones(c);
        if (zs.Count == 0) { b.Add(new CalcParagraph("No charged holes.", true)); return b; }

        b.Add(new CalcSubheading("", "Group charge concentrations"));
        Add(b, CutConcentrationStep(c));
        Add(b, ContourConcentrationStep(c));
        foreach (ZoneStat z in zs.Where(z => Math.Abs(Mult(c, z.Zone) - 1) > 1e-9 && z.Zone != Zone.Easer))
            b.Add(MultiplierStep(c, z.Zone));

        b.Add(new CalcSubheading("", "Charge per hole"));
        b.Add(RuleTable(c, zs));
        b.AddRange(WorkedChargeSteps(c, zs));
        b.AddRange(CutHoleChargeSteps(c));
        b.Add(ChargePerHoleTable(c, zs));
        AddFig(b, () => ChargingDiagram(c));
        return b;
    }

    private static CalcStep MultiplierStep(Ctx c, Zone z)
    {
        StructuralBlastAdjustment a = Structural(c);
        (string sym, string fsym, string insym, double f) = z switch
        {
            Zone.Cut => ("m_{cut}", "f_{cut}", "m_{cut,in}", GuardFactor(a.CutChargeFactor)),
            Zone.Lifter => ("m_{lift}", "", "m_{lift,in}", 1.0),
            Zone.Stoping => ("m_{stop}", "f_{stop}", "m_{stop,in}", GuardFactor(a.StopingChargeFactor)),
            _ => ("m_{cont}", "f_{cont}", "m_{cont,in}", GuardFactor(a.ContourChargeFactor))
        };
        double m = Mult(c, z);
        bool hasF = fsym.Length > 0 && Math.Abs(f - 1) > 1e-9;
        bool hasIn = Math.Abs(EnteredMult(c, z) - 1) > 1e-9;
        string expr = string.Join(" \\cdot ", new[] { hasIn ? insym : "", hasF ? fsym : "" }.Where(s => s.Length > 0));
        string subst = string.Join(" \\cdot ", new[] { hasIn ? Sig(EnteredMult(c, z), 3) : "", hasF ? Sig(f, 3) : "" }.Where(s => s.Length > 0));
        return St($"Charge multiplier, {ZoneName(c, z).ToLowerInvariant()}", sym, expr, subst, Sig(m, 3), "-", "Engine charging rule");
    }

    private static string MultSymbol(Zone z) => z switch { Zone.Cut => "m_{cut}", Zone.Lifter => "m_{lift}", Zone.Stoping or Zone.Easer => "m_{stop}", _ => "m_{cont}" };

    private static CalcStep? CutConcentrationStep(Ctx c)
    {
        if (c.T.Get("Cut charge concentration") is not { } qc) return null;
        double d = c.Dm;
        if (c.VCut)
        {
            double? cr = c.T.Val("Rock constant c");
            double s = c.P.RWS / 100.0;
            double qf = c.QfExact > 0 ? c.QfExact : c.Qf;
            bool repro = cr is > 0 && s > 0 && Close(1000 * cr.Value * d * d / s, qc.Value, 0.03);
            double val = repro ? 1000 * Shown(cr!.Value, 3) * d * d / s : qc.Value;
            bool above = qf > 0 && val > qf + 1e-6;
            return St("Cut charge concentration", "q_{cut}", "\\frac{1000 \\cdot c \\cdot d^{2}}{s}",
                repro ? $"\\frac{{1000 \\cdot {Sig(cr!.Value, 3)} \\cdot {Sig(d)}^{{2}}}}{{{Sig(s)}}}" : "", Sig(val, 3), "kg/m", Lee02 + ", Eq. 7",
                above ? "Exceeds the cartridge capacity q_f; applied as calculated." : "",
                qf > 0 ? new CalcCheck(above ? $"q_cut > q_f = {Sig(qf, 3)} kg/m" : $"q_cut ≤ q_f = {Sig(qf, 3)} kg/m", above ? CheckState.Warn : CheckState.Pass) : null);
        }
        double qfx = c.QfExact;
        return St("Cut charge concentration", "q_{cut}", "q_{f}", qfx > 0 ? Sig(qfx, 3) : "", Sig(qfx > 0 && Close(qfx, qc.Value, 0.03) ? qfx : qc.Value, 3), "kg/m",
            NtnuRef + ", Table 6.1", "Full cartridge column; freezing safety comes from the cut geometry.");
    }

    private static CalcStep? ContourConcentrationStep(Ctx c)
    {
        if (c.T.Get("Contour charging") is not { } cc) return null;
        double qf = c.QfExact, d = c.Dm;
        double m = Mult(c, Zone.Contour);
        double calc = Math.Max(90 * d * d, 0.35 * qf) * m;
        bool smooth = cc.Formula.Contains("90*d^2", StringComparison.Ordinal) && qf > 0 && Close(calc, cc.Value, 0.03);
        string mm = Math.Abs(m - 1) < 1e-9 ? "" : "m_{cont} \\cdot ";
        string ms = Math.Abs(m - 1) < 1e-9 ? "" : $"{Sig(m, 3)} \\cdot ";
        return St("Contour charge concentration", "q_{cont}", smooth ? mm + "\\max(90 \\cdot d^{2}, 0.35 \\cdot q_{f})" : "",
            smooth ? ms + $"\\max(90 \\cdot {Sig(d)}^{{2}}, 0.35 \\cdot {Sig(qf, 3)})" : "", Sig(smooth ? calc : cc.Value, 3), "kg/m", RcApprox,
            "Only 90 d² is from Persson, Holmberg & Lee (1994); 0.35 q_f is a TUNDRA rule.");
    }

    private static CalcTable RuleTable(Ctx c, List<ZoneStat> zs)
    {
        List<IReadOnlyList<string>> rows = [];
        List<string?> colors = [];
        foreach (ZoneStat z in zs)
        {
            string bottom = z.ShownLb > 0.02
                ? $"{ConcRule(c, z, z.QbConc, true)} over l_h/{Sig(z.Lh / z.ShownLb, 2)}"
                : "-";
            double m = Mult(c, z.Zone);
            rows.Add([ZoneName(c, z.Zone), UlRule(c, z), bottom, ConcRule(c, z, z.QcConc, false), Math.Abs(m - 1) < 1e-9 ? "1" : Sig(m, 3)]);
            colors.Add(RoundCadPalette.ForGroup(GroupOfZone(z.Zone)));
        }
        return new CalcTable("Charging rule applied by group (UL uncharged length, l_h hole length, d hole diameter, B burden, m charge multiplier)",
            ["Group", "UL", "Bottom charge", "Column charge", "m"], rows, [4], [2.2, 1.2, 2.6, 1.8, 0.7], false, colors, 8);
    }

    private static List<CalcBlock> WorkedChargeSteps(Ctx c, List<ZoneStat> zs)
    {
        List<CalcBlock> b = [];
        ZoneStat? e = zs.FirstOrDefault(z => z.Zone == Zone.Stoping) ?? zs.FirstOrDefault(z => z.Zone == Zone.Row) ?? zs.FirstOrDefault(z => z.Zone == Zone.Easer) ?? zs.FirstOrDefault(z => z.Zone == Zone.Lifter);
        if (e is null) return b;
        string nm = ZoneName(c, e.Zone).ToLowerInvariant();
        string src = c.VCut ? DoedPractice : NtnuRef + ", sec. 4.2";
        double lh = Shown(e.Lh, 3);
        double L = c.L;
        bool lIsL = L > 0 && Math.Abs(e.Lh - L) < 0.015;
        b.Add(St($"Hole length, {nm}", "l_{h}", lIsL ? "L" : "", lIsL ? Sig(L, 3) : $"\\text{{mean of {N(e.N)} holes}}", Sig(lh, 3), "m", "Pattern layout (TUNDRA)", ""));

        string rule = UlRule(c, e);
        double ul = Shown(e.UL, 3);
        double? be = Burden(c, e.Zone);
        (string ulExpr, string ulSub) = rule switch
        {
            "0.1 l_h" => ("0.1 \\cdot l_{h}", $"0.1 \\cdot {Sig(lh, 3)}"),
            "0.3 l_h" => ("0.3 \\cdot l_{h}", $"0.3 \\cdot {Sig(lh, 3)}"),
            "10 d" => ("10 \\cdot d", $"10 \\cdot {Sig(c.Dm)}"),
            "0.2 B" or "0.5 B" => ($"{rule[..3]} \\cdot {BurdenSymbol(c, e.Zone)}", $"{rule[..3]} \\cdot {Sig(be ?? 0, 3)}"),
            _ => ("", "")
        };
        b.Add(St($"Uncharged length, {nm}", "UL", ulExpr, ulSub, Sig(ul, 3), "m", src));
        b.Add(St($"Charged length, {nm}", "l_{ch}", "l_{h} - UL", $"{Sig(lh, 3)} - {Sig(ul, 3)}", Sig(lh - ul, 3), "m", src));

        double m = Mult(c, e.Zone);
        bool hasM = Math.Abs(m - 1) > 1e-9;
        double qf = Qf(c.In.ProductFor(ChargeZoneOf(e.Zone)));
        double kc = qf > 0 && m > 0 ? e.QcConc / (qf * m) : 0;
        string kcs = Times(kc).Trim();
        string mexpr = hasM ? MultSymbol(e.Zone) + " \\cdot " : "";
        string msub = hasM ? Sig(m, 3) + " \\cdot " : "";
        double qcCalc = Shown(qf, 3) * m * (kc > 0 ? Shown(kc, 3) : 1);
        b.Add(St($"Column charge concentration, {nm}", "q_{c}", mexpr + (kcs.Length > 0 ? kcs + " \\cdot " : "") + "q_{f}", msub + (kcs.Length > 0 ? kcs + " \\cdot " : "") + Sig(qf, 3),
            Sig(e.QcConc, 3), "kg/m", src));

        double lb = e.ShownLb;
        bool hasBottom = lb > 0.02;
        if (hasBottom)
        {
            double n = Math.Round(e.Lh / lb);
            bool nOk = n is 3 or 6 && Math.Abs(e.Lh / lb - n) < 0.1 * n;
            b.Add(St($"Bottom charge length, {nm}", "l_{b}", nOk ? $"\\frac{{l_{{h}}}}{{{Sig(n)}}}" : "", nOk ? $"\\frac{{{Sig(lh, 3)}}}{{{Sig(n)}}}" : "", Sig(lb, 3), "m", src));
        }
        double qb = e.QbConc;
        double lc = lh - ul - (hasBottom ? Shown(lb, 3) : 0);
        double calcQ = hasBottom ? Shown(qb, 3) * Shown(lb, 3) + Shown(e.QcConc, 3) * lc : Shown(e.QcConc, 3) * (lh - ul);
        bool repro = Close(calcQ, e.Qh, 0.05);
        string qbExpr = hasBottom ? (Close(qb, qf * m, 0.04) ? (hasM ? "m \\cdot q_{f}".Replace("m", MultSymbol(e.Zone)) : "q_{f}") : "q_{b}") : "";
        b.Add(St($"Charge per hole, {nm}", "Q_{h}",
            hasBottom ? $"{qbExpr} \\cdot l_{{b}} + q_{{c}} \\cdot (l_{{ch}} - l_{{b}})" : "q_{c} \\cdot l_{ch}",
            repro ? (hasBottom ? $"{Sig(qb, 3)} \\cdot {Sig(lb, 3)} + {Sig(e.QcConc, 3)} \\cdot ({Sig(lh - ul, 3)} - {Sig(lb, 3)})" : $"{Sig(e.QcConc, 3)} \\cdot {Sig(lh - ul, 3)}") : "",
            Sig(e.Qh, 3), "kg", src,
            repro ? "Other groups in the table below." : $"Applied mean {Sig(e.Qh, 3)} kg; other groups in the table below.",
            null, hasBottom ? ["l_{b}", "q_{c}", "l_{ch}"] : ["q_{c}", "l_{ch}"]));
        return b;
    }

    private static List<CalcStep> CutHoleChargeSteps(Ctx c)
    {
        List<CalcStep> res = [];
        List<BlastHole> cut = c.Holes.Where(h => h.Group == HoleGroupType.Cut && h.ChargeKg > 0).ToList();
        double? qcut = c.T.Val("Cut charge concentration");
        if (cut.Count == 0 || qcut is null) return res;
        double d = c.Dm;
        double q = Shown(c.VCut ? qcut.Value : (c.QfExact > 0 && Close(c.QfExact, qcut.Value, 0.03) ? c.QfExact : qcut.Value), 3);
        double lh = Shown(cut.Average(h => h.Length), 3), ul = Shown(cut.Average(h => h.StemLength), 3);
        double m = Mult(c, Zone.Cut);
        double calc = q * m * (lh - ul);
        double actual = cut.Average(h => h.ChargeKg);
        bool hasM = Math.Abs(m - 1) > 1e-9;
        bool ulRule = c.VCut ? Near(ul, 10 * d) : Near(ul, 0.1 * lh);
        res.Add(St("Uncharged length, cut", "UL_{cut}", ulRule ? (c.VCut ? "10 \\cdot d" : "0.1 \\cdot L") : "", ulRule ? (c.VCut ? $"10 \\cdot {Sig(d)}" : $"0.1 \\cdot {Sig(c.L, 4)}") : "",
            Sig(ul, 3), "m", c.VCut ? Phl94 : NtnuRef + ", sec. 4.2"));
        if (!Close(calc, actual, 0.05)) return res;
        res.Add(St("Charge per cut hole", "Q_{h,cut}", (hasM ? "m_{cut} \\cdot " : "") + "q_{cut} \\cdot (l_{h} - UL_{cut})", (hasM ? $"{Sig(m, 3)} \\cdot " : "") + $"{Sig(q, 3)} \\cdot ({Sig(lh, 3)} - {Sig(ul, 3)})", Sig(calc, 3), "kg",
            c.VCut ? Lee02 : NtnuRef + ", sec. 4.2", $"Mean of {N(cut.Count)} holes; applied {Sig(actual, 3)} kg."));
        return res;
    }

    private static CalcTable ChargePerHoleTable(Ctx c, List<ZoneStat> zs)
    {
        List<IReadOnlyList<string>> rows = [];
        List<string?> colors = [];
        foreach (ZoneStat z in zs)
        {
            double m = Mult(c, z.Zone);
            rows.Add([ZoneName(c, z.Zone), N(z.N), F(z.Lh, 2), F(z.UL, 2),
                z.ShownLb > 0.02 ? F(z.ShownLb, 2) : "-", z.ShownLb > 0.02 ? F(z.QbConc, 3) : "-",
                z.ShownLc > 0.02 ? F(z.ShownLc, 2) : "-", z.ShownLc > 0.02 ? F(z.QcConc, 3) : "-",
                F(z.Qh, 2), F(z.Cart, 1), F(z.CartIssued, 0), F(z.Total, 2)]);
            colors.Add(RoundCadPalette.ForGroup(GroupOfZone(z.Zone)));
        }
        double tot = zs.Sum(z => z.Total);
        rows.Add(["Total", N(zs.Sum(z => z.N)), "", "", "", "", "", "", "", "", F(zs.Sum(z => z.CartIssued), 0), F(tot, 2)]);
        colors.Add(null);
        return new CalcTable("Charging per hole by group: means over the holes of the group; cartridges issued are rounded up per hole",
            ["Group", "Holes", "l_h m", "UL m", "l_b m", "q_b kg/m", "l_c m", "q_c kg/m", "Q_h kg", "Cart. / hole", "Cart. issued", "Q total kg"],
            rows, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11], [2.4, 0.8, 0.9, 0.9, 0.9, 1.1, 0.9, 1.1, 0.9, 1, 1, 1], true, colors, 7.5);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // 9 Firing
    // ---------------------------------------------------------------------------------------------------------------

    private static List<CalcBlock> FiringBlocks(Ctx c)
    {
        List<CalcBlock> b = [];
        b.Add(new CalcSubheading("", "Delay plan"));
        b.Add(FiringPlanTable(c));
        string plan = c.T.Get("Detonator plan intervals")?.Formula ?? "";
        double? cutDt = c.T.Val("Cut interval spacing");
        if (cutDt is null && Regex.Match(plan, @"(\d+) ms separation") is { Success: true } mi) cutDt = double.Parse(mi.Groups[1].Value, Inv);
        if (cutDt is > 0)
            b.Add(St("Cut firing interval", "\\Delta t_{cut}", "", c.In.CutIntervalMs > 0 ? "\\text{entered}" : "\\text{method default}", Sig(cutDt.Value, 4), "ms",
                c.VCut ? RcApprox : NtnuRef + ", sec. 5.11", c.VCut ? "" : "Book range 50 to 100 ms."));
        if (Regex.Match(plan, @"LP series \((\d+) ms\)") is { Success: true } lp)
            b.Add(St("Production firing interval", "\\Delta t_{LP}", "", "\\text{LP series}", lp.Groups[1].Value, "ms", "Nepal practice (DoED Table 3-28), reference only"));
        double coop = c.T.Val("Cooperating-charge window") ?? 0;
        if (coop > 0)
            b.Add(St("Cooperating-charge window", "t_{coop}", "", "\\text{holes within this window act as one charge}", Sig(coop, 3), "ms", "USBM RI 8507"));
        List<double> times = c.Charged.Where(h => h.ChargeKg > 0).Select(h => h.DelayTimeMs).Where(t => t > 0).Distinct().OrderBy(t => t).ToList();
        if (times.Count >= 2 && coop > 0)
        {
            double dmin = times.Zip(times.Skip(1), (a, bb) => bb - a).Min();
            b.Add(St("Smallest interval between delays", "\\Delta t_{min}", "\\min(t_{k+1} - t_{k})", $"\\text{{{N(times.Count)} delay times}}", Sig(dmin, 4), "ms", "Pattern delays",
                "", new CalcCheck($"Minimum interval > t_coop = {Sig(coop, 3)} ms", dmin > coop ? CheckState.Pass : CheckState.Fail), ["t_{coop}"]));
        }

        b.Add(new CalcSubheading("", "Charge per delay"));
        int groups = c.Charged.Where(h => h.ChargeKg > 0).Select(h => h.DelayTimeMs > 0 ? Math.Round(h.DelayTimeMs, 3) : h.DelayNumber).Distinct().Count();
        b.Add(St("Maximum charge per delay", "Q_{max}", "\\max_{t}(\\Sigma Q_{h})", $"\\text{{heaviest of {N(groups)} delays}}",
            Sig(c.D.MaxChargePerDelayActual), "kg", "USBM RI 8507", "",
            c.In.MaxChargePerDelay > 0 ? new CalcCheck($"Q_max ≤ Q_lim = {Sig(c.In.MaxChargePerDelay)} kg", c.D.MaxChargePerDelayActual <= c.In.MaxChargePerDelay + 1e-9 ? CheckState.Pass : CheckState.Fail) : null));
        AddFig(b, () => ChargePerDelayChart(c));
        return b;
    }

    private static CalcTable FiringPlanTable(Ctx c)
    {
        IReadOnlyList<DelayReviewRow> src = DelayReviewCsvExporter.BuildRows(c.D);
        List<IReadOnlyList<string>> rows = [];
        List<string?> colors = [];
        foreach (DelayReviewRow r in src)
        {
            string[] gs = (r.Groups ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);
            List<BlastHole> hs = c.Holes.Where(h => !h.IsEmpty && Math.Abs((h.DelayTimeMs > 0 ? h.DelayTimeMs : DetonatorPlanEngine.NominalDelayTimeMs(h)) - r.TimeMs) < 1e-6).ToList();
            string names = string.Join(" / ", hs.Select(h => ZoneOf(h)).Where(z => z is not null).Select(z => z!.Value).Distinct().OrderBy(z => Array.IndexOf(ZoneOrder, z)).Select(z => ZoneName(c, z)));
            rows.Add([N(r.Sequence), names.Length > 0 ? names : string.Join(" / ", gs), r.DelayNumber > 0 ? DelayNames(r.DetonatorLabel) : "-", F(r.TimeMs, 0), F(r.IntervalMs, 0), N(r.HoleCount), F(r.ChargeKg, 2)]);
            colors.Add(hs.Count > 0 ? RoundCadPalette.ForGroup(hs[0].Group) : null);
        }
        if (rows.Count == 0) { rows.Add(["-", "No charged holes.", "", "", "", "0", "0"]); colors.Add(null); }
        return new CalcTable("Firing sequence: groups in firing order, delay, time, interval to the previous delay, holes and charge per delay",
            ["Seq", "Group", "Delay", "Time ms", "Interval ms", "Holes", "Charge kg"], rows, [0, 3, 4, 5, 6], [0.5, 4, 1, 0.9, 0.8, 0.8, 1], false, colors, 7.5);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Annotation pass: ids, Uses, and the traceability map
    // ---------------------------------------------------------------------------------------------------------------

    internal static string NormSym(string s) => Regex.Replace(s ?? "", @"[\s{}]", "");

    private static readonly Regex SymbolToken = new(@"\\bar\{[^{}]*\}|\\?[A-Za-z]+(?:_\{[^{}]*\}|_[A-Za-z0-9])?", RegexOptions.CultureInvariant);
    private static readonly Regex TextRun = new(@"\\text\{[^{}]*\}", RegexOptions.CultureInvariant);

    private static IEnumerable<CalcBlock> FlattenBlocks(IEnumerable<CalcBlock> blocks)
    {
        foreach (CalcBlock b in blocks)
        {
            yield return b;
            if (b is CalcRow r) foreach (CalcBlock x in FlattenBlocks(r.Items)) yield return x;
        }
    }

    private static string Slug(string s, int words = 5)
    {
        string t = Regex.Replace(s.ToLowerInvariant(), @"[^a-z0-9]+", " ").Trim();
        return string.Join("-", t.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(words));
    }

    private static readonly Dictionary<string, string> SectionKeys = new()
    {
        ["1"] = "summary", ["2"] = "input", ["3"] = "rock", ["4"] = "section", ["5"] = "cut", ["6"] = "layout", ["7"] = "charge",
        ["8"] = "totals", ["9"] = "firing", ["10"] = "frag", ["11"] = "sched", ["A"] = "trace"
    };

    private static List<CalcSection> Annotate(List<CalcSection> sections)
    {
        Dictionary<string, string> defined = [];                  // normalised symbol -> markup as written
        Dictionary<string, CalcStep> stepBySymbol = [];
        HashSet<string> ids = [];
        List<CalcSection> result = [];
        string Unique(string id) { string u = id; int k = 2; while (!ids.Add(u)) u = id + "-" + (k++).ToString(Inv); return u; }

        foreach (CalcSection sec in sections)
        {
            string key = SectionKeys.TryGetValue(sec.Number, out string? kk) ? kk : "x" + sec.Number;
            List<CalcBlock> blocks = [];
            foreach (CalcBlock blk in sec.Blocks)
                blocks.Add(AnnotateBlock(blk, key, defined, stepBySymbol, Unique));
            result.Add(sec with { Blocks = blocks });
        }
        return result;
    }

    private static CalcBlock AnnotateBlock(CalcBlock blk, string key, Dictionary<string, string> defined, Dictionary<string, CalcStep> stepBySymbol, Func<string, string> unique)
    {
        switch (blk)
        {
            case CalcInputGroup g:
                foreach (CalcInput inp in g.Inputs) defined.TryAdd(NormSym(inp.Symbol), inp.Symbol);
                return g with { Id = blk.Id.Length > 0 ? blk.Id : unique($"{key}.inputs.{Slug(g.Caption, 3)}") };
            case CalcStep s:
            {
                List<string> uses = [];
                void AddUse(string markup)
                {
                    if (!defined.TryGetValue(NormSym(markup), out string? written)) return;
                    if (NormSym(written) == NormSym(s.Symbol) || uses.Contains(written)) return;
                    uses.Add(written);
                }
                foreach (string u in s.Uses ?? []) AddUse(u);
                foreach (Match m in SymbolToken.Matches(TextRun.Replace(s.Expression, " ")))
                    AddUse(m.Value);
                CalcStep ns = s with { Uses = uses, Id = s.Id.Length > 0 ? s.Id : unique($"{key}.{Slug(s.Title)}") };
                defined[NormSym(s.Symbol)] = s.Symbol;
                stepBySymbol[NormSym(s.Symbol)] = ns;
                return ns;
            }
            case CalcTable t: return t with { Id = blk.Id.Length > 0 ? blk.Id : unique($"{key}.table.{Slug(t.Caption, 4)}") };
            case CalcChart ch: return ch with { Id = blk.Id.Length > 0 ? blk.Id : unique($"{key}.chart.{Slug(ch.Caption, 4)}") };
            case CalcDrawing d: return d with { Id = blk.Id.Length > 0 ? blk.Id : unique($"{key}.drawing.{Slug(d.Caption, 4)}") };
            case CalcFacePlot fp: return fp with { Id = blk.Id.Length > 0 ? blk.Id : unique($"{key}.face.{Slug(fp.Caption, 4)}") };
            case CalcRow r: return r with { Items = r.Items.Select(x => AnnotateBlock(x, key, defined, stepBySymbol, unique)).ToList(), Id = blk.Id.Length > 0 ? blk.Id : unique($"{key}.row") };
            case CalcTraceMap tm: return tm with { Id = blk.Id.Length > 0 ? blk.Id : unique($"{key}.tracemap") };
            default: return blk;
        }
    }

    /// <summary>Key outputs with the inputs and equations they depend on (transitive through the Uses links of the finished note).</summary>
    private static CalcTraceMap? BuildTraceMap(List<CalcSection> sections)
    {
        List<CalcBlock> all = sections.SelectMany(s => FlattenBlocks(s.Blocks)).ToList();
        Dictionary<string, CalcStep> steps = [];
        foreach (CalcStep s in all.OfType<CalcStep>()) steps[NormSym(s.Symbol)] = s;
        HashSet<string> inputs = all.OfType<CalcInputGroup>().SelectMany(g => g.Inputs).Select(i => NormSym(i.Symbol)).ToHashSet();
        Dictionary<string, string> inputMarkup = all.OfType<CalcInputGroup>().SelectMany(g => g.Inputs).GroupBy(i => NormSym(i.Symbol)).ToDictionary(g => g.Key, g => g.First().Symbol);

        (string Output, string Symbol)[] wanted =
        [
            ("Rock class", "C_{rock}"), ("Charge demand", "D_{ch}"), ("Rock constant", "c"),
            ("Drill depth", "L"), ("Advance", "I"), ("Relief holes", "n_{r}"), ("V pairs", "n_{V}"),
            ("Cut burden / stage 4 burden", "V_{4}"), ("Cut burden between V planes", "B_{cut}"),
            ("Stoping burden", "V_{stop}"), ("Stoping burden (Langefors)", "B"), ("Stoping spacing", "E_{stop}"), ("Stoping spacing (Langefors)", "S"),
            ("Lifter burden", "V_{lifter}"), ("Lifter burden (Langefors)", "B_{lifter}"), ("Contour spacing", "E_{cont}"), ("Contour spacing (Langefors)", "S_{cont}"),
            ("Column concentration", "q_{c}"), ("Charge per hole", "Q_{h}"), ("Charge per cut hole", "Q_{h,cut}"),
            ("Total holes", "N_{h}"), ("Total charge", "Q_{tot}"), ("Specific charge", "q"), ("Maximum charge per delay", "Q_{max}"),
            ("Peak particle velocity", "PPV"), ("Mean fragment size", "X_{m}")
        ];
        List<TraceRow> rows = [];
        foreach ((string output, string symbol) in wanted)
        {
            if (!steps.TryGetValue(NormSym(symbol), out CalcStep? s)) continue;
            HashSet<string> seen = [];
            List<string> stepSyms = [], inSyms = [];
            void Walk(CalcStep x)
            {
                foreach (string u in x.Uses ?? [])
                {
                    string n = NormSym(u);
                    if (!seen.Add(n)) continue;
                    if (steps.TryGetValue(n, out CalcStep? dep) && !ReferenceEquals(dep, x)) { stepSyms.Add(dep.Symbol); Walk(dep); }
                    else if (inputs.Contains(n)) inSyms.Add(inputMarkup[n]);
                }
            }
            Walk(s);
            rows.Add(new TraceRow(output, s.Symbol, s.ResultText, s.Unit, inSyms, stepSyms));
        }
        return rows.Count == 0 ? null : new CalcTraceMap("Traceability map: key outputs, the inputs and the equations they depend on", rows);
    }
}
