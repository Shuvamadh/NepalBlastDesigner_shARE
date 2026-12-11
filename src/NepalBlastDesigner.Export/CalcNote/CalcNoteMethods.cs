using System.Globalization;
using System.Text.RegularExpressions;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

namespace NepalBlastDesigner.Export.CalcNote;

// Method-specific sections of the calculation note: NTNU parallel cut (sections 4, 5) and Swedish wedge / V-cut (4, 5),
// and the specific-charge target steps of section 6.
public static partial class CalcNoteBuilder
{
    /// <summary>Source of the 5 m burden/spacing table values for the design hole diameter.</summary>
    private static string TableSource(Ctx c)
    {
        double d = c.In.HoleDiameter;
        if (Math.Abs(d - 45) < 0.01) return Zb06 + ", Table 2";
        if (Math.Abs(d - 48) < 0.01) return NtnuRef + ", Table 3.2";
        if (Math.Abs(d - 64) < 0.01) return NtnuRef + ", Table 3.3";
        return NtnuRef + ", Tables 3.2 and 3.3";
    }

    private static string TableName(Ctx c)
    {
        double d = c.In.HoleDiameter;
        if (Math.Abs(d - 45) < 0.01) return "Zare & Bruland (2006) Table 2 (45 mm)";
        if (Math.Abs(d - 48) < 0.01) return "NTNU 2A-05 (2006) Table 3.2 (48 mm)";
        if (Math.Abs(d - 64) < 0.01) return "NTNU 2A-05 (2006) Table 3.3 (64 mm)";
        return "NTNU 2A-05 (2006) Tables 3.2 and 3.3, linear in hole diameter";
    }

    // ---------------------------------------------------------------------------------------------------------------
    // 4 NTNU cut
    // ---------------------------------------------------------------------------------------------------------------

    private static List<CalcBlock> NtnuCutBlocks(Ctx c)
    {
        List<CalcBlock> b = [];
        List<BlastHole> relief = c.Holes.Where(h => h.IsEmpty).ToList();
        int n = relief.Count;
        double dgMm = relief.Count > 0 ? relief.Average(h => h.Diameter > 0 ? h.Diameter : c.In.EmptyHoleDiameter) : c.In.EmptyHoleDiameter;
        double dg = dgMm / 1000.0;
        double d2Trace = c.T.Val("Equivalent empty-hole diameter D2") ?? 0;
        double lTrace = c.T.Val("Four-section cut drill depth L") ?? 0;
        double ireq = c.T.Val("Requested advance") ?? c.In.Advance;
        double fpull = c.T.Val("NTNU pull factor") ?? 0;

        // Values as printed: every later line is computed from what the reader sees.
        double d2 = d2Trace > 0 && n > 0 && Close(dg * Math.Sqrt(n), d2Trace, 0.02) ? Shown(dg * Math.Sqrt(n)) : d2Trace;
        double lcap = d2 > 0 ? Shown(0.15 + 34.1 * d2 - 39.4 * d2 * d2) : 0;
        double lcalc = fpull > 0 && lcap > 0 ? Math.Min(Math.Min(lcap, c.In.MaxPracticalDepth), ireq / fpull) : 0;
        bool lRepro = lcalc > 0 && lTrace > 0 && Close(lcalc, lTrace, 0.02);
        double L = lRepro ? Shown(lcalc) : Shown(lTrace, 3);
        if (L > 0) c.LShown = L;

        b.Add(new CalcSubheading("4.1", "Relief holes and drill depth"));
        if (c.T.Get("Required relief-hole area (Fig. 3.7)") is { } req)
        {
            b.Add(St("Required relief-hole area", "A_{req}", "", $"\\text{{Fig. 3.7 at L = {Sig(L, 4)} m, {Txt(c.In.SprClass.ToString())} blastability, {(NtnuReliefAreaCatalog.Uses64mmCurves(c.In.HoleDiameter) ? 64 : 48)} mm curves}}",
                Sig(req.Value), "cm^{2}", NtnuRef + ", Fig. 3.7", "", null, ["D_{ch}"]));
            AddFig(b, () => FigNtnuReliefArea(c));
        }
        if (n > 0 && dg > 0)
        {
            double a1 = Math.PI * dgMm * dgMm / 400.0;
            double reqV = c.T.Val("Required relief-hole area (Fig. 3.7)") ?? 0;
            b.Add(St("Area of one relief hole", "A_{1}", "\\frac{\\pi}{4} \\cdot d_{g}^{2}", $"\\frac{{\\pi}}{{4}} \\cdot {Sig(dgMm / 10.0, 4)}^{{2}}", Sig(a1, 4), "cm^{2}", NtnuRef + ", sec. 3.22", "d_g in cm."));
            {
                bool auto = c.In.EmptyHoleCount <= 0 && reqV > 0 && Close(Math.Ceiling(reqV / a1), n, 0.0001);
                b.Add(St("Number of relief holes", "n_{r}", auto ? "ceil(\\frac{A_{req}}{A_{1}})" : "",
                    auto ? $"ceil(\\frac{{{Sig(reqV)}}}{{{Sig(a1, 4)}}})" : "\\text{as entered, limited to the engine cluster range}",
                    N(n), "-", NtnuRef + ", sec. 3.22", c.In.EmptyHoleCount > 0 ? "Entered count, limited to the cluster range 1 to 4." : ""));
            }
            if (c.T.Get("Supplied relief-hole area") is { } sup && Close(n * a1, sup.Value, 0.03))
                b.Add(St("Supplied relief-hole area", "A_{s}", "n_{r} \\cdot \\frac{\\pi}{4} \\cdot d_{g}^{2}",
                    $"{N(n)} \\cdot \\frac{{\\pi}}{{4}} \\cdot {Sig(dgMm / 10.0, 4)}^{{2}}", Sig(n * a1, 4), "cm^{2}", NtnuRef + ", sec. 3.22",
                    "", Req0Check(c, n * a1)));
        }
        if (d2 > 0 && n > 0)
        {
            b.Add(St("Equivalent relief-hole diameter", "D_{2}", "d_{g} \\cdot \\sqrt{n_{r}}",
                Close(dg * Math.Sqrt(n), d2Trace, 0.02) ? $"{Sig(dg, 4)} \\cdot \\sqrt{{{N(n)}}}" : "", Sig(d2, 4), "m", Jim95, "Relief holes act as one opening."));
            if (lcap > 0 && c.T.Get("Theoretical pull from empty-hole diameter") is { } pull && pull.Formula.Contains("34.1", StringComparison.Ordinal))
                b.Add(St("Drill depth capability of the relief opening", "L_{cap}", "0.15 + 34.1 \\cdot D_{2} - 39.4 \\cdot D_{2}^{2}",
                    $"0.15 + 34.1 \\cdot {Sig(d2, 4)} - 39.4 \\cdot {Sig(d2, 4)}^{{2}}", Sig(lcap, 4), "m", Holm82 + ", via " + Jim95,
                    "Valid for D_2 of 0.05 to 0.25 m."));
        }
        if (c.T.Get("NTNU pull factor") is { } pf0)
            b.Add(St("Pull factor", "f_{pull}", "", $"\\text{{{Sig(c.In.HoleDiameter, 3)} mm holes}}", Sig(pf0.Value, 3), "-", NtnuRef + ", sec. 3.33",
                "90 % at 48 mm, 96 % at 64 mm; linear between, clamped outside (TUNDRA).", null, ["d"]));
        string ireqSym = Math.Abs(GuardFactor(Structural(c).RoundLengthFactor) - 1) > 1e-9 ? "I_{eff}" : "I_{req}";
        if (L > 0)
        {
            string expr = $"\\min(L_{{cap}}, L_{{max}}, \\frac{{{ireqSym}}}{{f_{{pull}}}})";
            string subst = lRepro ? $"\\min({Sig(lcap, 4)}, {Sig(c.In.MaxPracticalDepth)}, \\frac{{{Sig(ireq)}}}{{{Sig(fpull)}}})" : "";
            b.Add(St("Drill depth of the cut", "L", expr, subst, Sig(L, 4), "m", NtnuRef + ", sec. 3.33", "Shortest of capability, maximum depth and depth for the requested advance."));
        }
        if (c.T.Get("NTNU pull factor") is { } pf && L > 0)
            b.Add(St("Expected advance (pull)", "I", "f_{pull} \\cdot L", $"{Sig(pf.Value)} \\cdot {Sig(L, 4)}", Sig(pf.Value * L, 4), "m", NtnuRef + ", sec. 3.33"));

        b.Add(new CalcSubheading("4.2", "Cut geometry"));
        double ep = c.T.Val("Cut: design drilling deviation E_p") ?? 0;
        if (ep > 0 && L > 0)
        {
            double calcEp = c.In.AngularDeviationMPerM * L + c.In.CollaringErrorM;
            b.Add(St("Drilling deviation at the hole bottom", "E_{p}", "e_{a} \\cdot L + e_{c}",
                Close(calcEp, ep, 0.03) ? $"{Sig(c.In.AngularDeviationMPerM)} \\cdot {Sig(L, 4)} + {Sig(c.In.CollaringErrorM)}" : "",
                Sig(Close(calcEp, ep, 0.03) ? calcEp : ep, 3), "m", NtnuRef + ", sec. 3.47"));
        }
        if (c.T.Get("Cut: required charged-to-relief distance") is { } a)
        {
            double epShown = Shown(ep, 3);
            double d = c.Dm;
            double first = 1.75 * dg;
            double floor = epShown + dg / 2 + d / 2;
            double calc = Math.Max(first, floor);
            bool withEp = ep > 0 && a.Formula.Contains("E_p", StringComparison.Ordinal);
            bool repro = Close(withEp ? calc : first, a.Value, 0.03);
            b.Add(St("Charged-to-relief hole distance", "a", withEp ? "\\max(1.75 \\cdot d_{g}, E_{p} + \\frac{d_{g}}{2} + \\frac{d}{2})" : "1.75 \\cdot d_{g}",
                repro ? (withEp ? $"\\max(1.75 \\cdot {Sig(dg)}, {Sig(epShown, 3)} + \\frac{{{Sig(dg)}}}{{2}} + \\frac{{{Sig(d)}}}{{2}})" : $"1.75 \\cdot {Sig(dg)}") : "",
                Sig(repro ? (withEp ? calc : first) : a.Value, 4), "m", NtnuRef + ", Table 3.1",
                "Second term is a TUNDRA deviation floor, not in the book."));
        }

        b.Add(new CalcParagraph("Stage 1 stands at a; later stages at V from Fig. 3.8 at W_b. V of stages 1 and 2 is cut in 0.05 m steps until R_e ≥ 1.8 (sec. 6.12, TUNDRA procedure).", true));

        List<CalcBlock> stageBlocks = StageBlocks(c);
        bool anyStage = stageBlocks.Count > 0;
        b.AddRange(stageBlocks);
        if (anyStage) AddFig(b, () => FigNtnuBurdenWidth(c));
        if (anyStage && c.T.Get("Cut: opening width x height built") is { } open)
        {
            Match m = Regex.Match(open.Formula, @"opening ([\d.]+) x ([\d.]+) m");
            string res = m.Success ? $"{m.Groups[1].Value} × {m.Groups[2].Value}" : Sig(open.Value);
            b.Add(St("Cut opening built (width × height)", "W_{o} \\times H_{o}", "", "", res, "m", NtnuRef + ", sec. 6.12",
                "TUNDRA stop rule: next W_b above 1.30 m (Fig. 3.8 range)."));
        }
        AddFig(b, () => NtnuCutDrawing(c));
        if (CutStageTable(c) is { } cst) b.Add(cst);

        return b;
    }

    private static CalcCheck? Req0Check(Ctx c, double supplied)
    {
        double? req = c.T.Val("Required relief-hole area (Fig. 3.7)");
        return req is null ? null : new CalcCheck($"A_s ≥ A_req ({Sig(req.Value)} cm²)", supplied + 1e-9 >= req.Value ? CheckState.Pass : CheckState.Warn);
    }

    /// <summary>Stages of the incremental cut: holes, basic width, burden, expansion ratio and delay.</summary>
    private static CalcTable? CutStageTable(Ctx c)
    {
        List<BlastHole> cut = c.Holes.Where(h => h.Group == HoleGroupType.Cut).ToList();
        List<IReadOnlyList<string>> rows = [];
        double a = c.T.Val("Cut: required charged-to-relief distance") ?? 0;
        for (int k = 1; k <= 9; k++)
        {
            List<BlastHole> hs = cut.Where(h => Regex.IsMatch(h.Remarks ?? "", $@"cut stage {k}\b", RegexOptions.IgnoreCase)).OrderBy(h => h.HoleId, StringComparer.Ordinal).ToList();
            if (hs.Count == 0) continue;
            double? wb = c.T.Items.FirstOrDefault(t => Regex.IsMatch(t.Item.Trim(), $@"^Cut stage {k} basic width Wb") && IsFinite(t.Value))?.Value;
            double? v = c.T.Items.FirstOrDefault(t => Regex.IsMatch(t.Item.Trim(), $@"^Cut stage {k} burden V") && IsFinite(t.Value))?.Value;
            string re = "-";
            if (k == 1 && c.T.Items.FirstOrDefault(t => t.Item.StartsWith("Cut stage 1 hole 0", StringComparison.Ordinal)) is { } s1 && Regex.Match(s1.Formula, @"ratio ([\d.]+)") is { Success: true } m1) re = m1.Groups[1].Value;
            else if (c.T.Items.FirstOrDefault(t => Regex.IsMatch(t.Item.Trim(), $@"^Cut stage {k} expansion control") && IsFinite(t.Value))?.Value is { } rx) re = Sig(rx, 3);
            string delays = string.Join(", ", hs.Select(HoleDelay).Distinct());
            rows.Add([N(k), string.Join(" ", hs.Select(h => h.HoleId)), wb is not null ? F(wb.Value, 3) : "-", k == 1 ? (a > 0 ? $"a {F(a, 3)}" : "-") : v is not null ? F(v.Value, 3) : "-", re, delays]);
        }
        if (rows.Count == 0) return null;
        return new CalcTable("Cut stages: holes, basic width W_b, burden V (stage 1: distance a), expansion ratio R_e and delay", ["Stage", "Holes", "W_b m", "V m", "R_e", "Delay"],
            rows, [0, 2, 3, 4], [0.6, 3, 0.9, 1.1, 0.8, 1.6], false, null, 8);
    }

    /// <summary>Stage steps of the incremental cut: basic width, burden V and the expansion ratio of the sec. 6.12 check.</summary>
    private static List<CalcBlock> StageBlocks(Ctx c)
    {
        List<CalcBlock> b = [];
        double? a = c.T.Val("Cut: required charged-to-relief distance");
        double aShown = a is null ? 0 : Shown(c.T.Val("Cut: required charged-to-relief distance") ?? 0, 4);
        double dg = c.In.EmptyHoleDiameter / 1000.0;
        // refine a as printed in step "Charged-to-relief hole distance" when it reproduces
        if (a is not null)
        {
            double ep = Shown(c.T.Val("Cut: design drilling deviation E_p") ?? 0, 3);
            double calc = Math.Max(1.75 * dg, ep + dg / 2 + c.Dm / 2);
            if (Close(calc, a.Value, 0.03)) aShown = Shown(calc, 4);
        }

        // stage 1
        DesignTraceEntry? s1 = c.T.Items.FirstOrDefault(t => t.Item.StartsWith("Cut stage 1 hole 0", StringComparison.Ordinal));
        if (s1 is not null)
        {
            Match m = Regex.Match(s1.Formula, @"= (\d+) x1000 mm2, available = .*?= (\d+) x1000 mm2, ratio ([\d.]+)");
            string subst = m.Success ? $"\\frac{{{Sig(double.Parse(m.Groups[2].Value, Inv) / 1000, 3)} \\cdot 10^{{3}}}}{{{Sig(double.Parse(m.Groups[1].Value, Inv) / 1000, 3)} \\cdot 10^{{3}}}}" : "";
            double ratio = m.Success ? double.Parse(m.Groups[3].Value, Inv) : s1.Value;
            b.Add(St("Stage 1: expansion ratio", "R_{e,1}", "\\frac{A_{available}}{A_{blasted}}", subst, Sig(ratio, 3), "-", NtnuRef + ", sec. 6.12",
                "Areas in mm².", new CalcCheck("R_e ≥ 1.8", ratio >= 1.8 ? CheckState.Pass : CheckState.Warn), ["a"]));
        }

        double prevV = 0;
        for (int k = 2; k <= 9; k++)
        {
            DesignTraceEntry? wb = c.T.Items.FirstOrDefault(t => Regex.IsMatch(t.Item.Trim(), $@"^Cut stage {k} basic width Wb") && IsFinite(t.Value));
            DesignTraceEntry? v = c.T.Items.FirstOrDefault(t => Regex.IsMatch(t.Item.Trim(), $@"^Cut stage {k} burden V") && IsFinite(t.Value));
            DesignTraceEntry? rx = c.T.Items.FirstOrDefault(t => Regex.IsMatch(t.Item.Trim(), $@"^Cut stage {k} expansion control") && IsFinite(t.Value));
            if (wb is null && v is null) break;
            if (wb is not null)
            {
                string expr = "", sub = "";
                if (k == 2 && aShown > 0 && Close(2 * aShown + dg, wb.Value, 0.02)) { expr = "2 \\cdot a + d_{g}"; sub = $"2 \\cdot {Sig(aShown, 4)} + {Sig(dg)}"; }
                else if (k == 3 && prevV > 0 && Close(Math.Sqrt(2) * prevV, wb.Value, 0.02)) { expr = "\\sqrt{2} \\cdot V_{2}"; sub = $"\\sqrt{{2}} \\cdot {Sig(prevV)}"; }
                double res = expr.Length > 0 ? (k == 2 ? 2 * aShown + dg : Math.Sqrt(2) * prevV) : wb.Value;
                b.Add(St($"Stage {k}: basic width", $"W_{{b,{k}}}", expr, sub, Sig(res, 3), "m", NtnuRef + ", sec. 6.12",
                    k == 3 ? "Side of the diamond through the first pair and the relief opening." : ""));
            }
            if (v is not null)
            {
                Match m = Regex.Match(v.Formula, @"at Wb ([\d.]+) m = ([\d.]+) m, read ([\d.]+) m(?:, reduced to ([\d.]+) m by the expansion control)?");
                string subst = m.Success ? $"\\text{{Fig. 3.8 at W_b = {m.Groups[1].Value} m gives {m.Groups[2].Value} m, read {m.Groups[3].Value} m}}" : "\\text{Fig. 3.8 at W_b}";
                bool reduced = m.Success && m.Groups[4].Success;
                b.Add(St($"Stage {k}: burden", $"V_{{{k}}}", "", subst, Sig(v.Value, 3), "m", NtnuRef + ", Fig. 3.8",
                    reduced ? $"Reduced from {m.Groups[3].Value} m by the expansion check (TUNDRA)." : "", null, [$"W_{{b,{k}}}", "D_{ch}"]));
                prevV = v.Value;
            }
            if (rx is not null)
            {
                MatchCollection ms = Regex.Matches(rx.Formula, @"V ([\d.]+) m: blasted (\d+) / available (\d+)\s*\(x1000 mm2\) = ([\d.]+)");
                string subst = "";
                double ratio = rx.Value;
                if (ms.Count > 0)
                {
                    Match last = ms[^1];
                    subst = $"\\frac{{{Sig(double.Parse(last.Groups[3].Value, Inv) / 1000, 3)} \\cdot 10^{{3}}}}{{{Sig(double.Parse(last.Groups[2].Value, Inv) / 1000, 3)} \\cdot 10^{{3}}}}";
                }
                else
                {
                    Match m3 = Regex.Match(rx.Formula, @"blasted (\d+) / available (\d+)");
                    if (m3.Success) subst = $"\\frac{{{Sig(double.Parse(m3.Groups[2].Value, Inv) / 1000, 3)} \\cdot 10^{{3}}}}{{{Sig(double.Parse(m3.Groups[1].Value, Inv) / 1000, 3)} \\cdot 10^{{3}}}}";
                }
                bool checkedStage = k == 2;
                b.Add(St($"Stage {k}: expansion ratio", $"R_{{e,{k}}}", "\\frac{A_{available}}{A_{blasted}}", subst, Sig(ratio, 3), "-", NtnuRef + ", sec. 6.12",
                    checkedStage ? "Areas in mm²." : "Areas in mm²; not iterated.",
                    checkedStage || ratio < 1.8 ? new CalcCheck("R_e ≥ 1.8", ratio >= 1.8 ? CheckState.Pass : CheckState.Warn) : null, [$"V_{{{k}}}", $"W_{{b,{k}}}"]));
            }
        }
        return b;
    }

    /// <summary>qf = rho pi d^2 / 4 from the explosive; shared by both methods.</summary>
    private static void AddChargeConcentration(Ctx c, List<CalcBlock> b)
    {
        double calc = c.QfExact;
        if (calc <= 0) return;
        ExplosiveProduct p = c.P;
        double qf = c.Qf;
        bool ok = qf <= 0 || Close(calc, qf, 0.03);
        string subst = ok ? $"\\frac{{{Sig(p.Density)} \\cdot \\pi \\cdot {Sig(p.CartridgeDiameter / 1000.0)}^{{2}}}}{{4}}" : "";
        b.Add(St("Charge concentration of the fully coupled cartridge", "q_{f}", "\\frac{\\rho \\cdot \\pi \\cdot d_{c}^{2}}{4}", subst, Sig(ok ? calc : qf, 3), "kg/m",
            "Cartridge geometry"));
    }

    // ---------------------------------------------------------------------------------------------------------------
    // 5 NTNU zones
    // ---------------------------------------------------------------------------------------------------------------

    private static List<CalcBlock> NtnuZoneBlocks(Ctx c)
    {
        List<CalcBlock> b = [];
        double? kbl = c.T.Val("Kbl length-correction factor");
        double? fe = c.T.Val("NTNU energy correction fE");
        double kblShown = kbl is > 0 ? Shown(kbl.Value, 3) : 0;
        double fL = kblShown > 0 ? 1.0 / Math.Sqrt(kblShown) : 0;
        double L = c.L;
        bool f311 = NtnuDrillHoleCountCatalog.UsesFig311(c.In.HoleDiameter);
        double feCalc = 0, fq = 0;

        b.Add(new CalcSubheading("5.1", "Length and energy corrections"));
        if (kbl is not null)
        {
            b.Add(St("Drilled-length correction factor", "k_{bl}", "", $"\\text{{Fig. {(f311 ? "3.11" : "3.10")} inset at L = {Sig(L, 4)} m, {Txt(c.In.SkillLevel.ToString())} skill}}", Sig(kbl.Value, 3), "-",
                NtnuRef + $", Fig. {(f311 ? "3.11" : "3.10")}", "Skill as entered; the charging k_bl,c uses the Low curve.", null, ["L", "D_{ch}", "\\text{skill}"]));
            if (fL > 0)
                b.Add(St("Burden and spacing length factor", "f_{L}", "\\frac{1}{\\sqrt{k_{bl}}}", $"\\frac{{1}}{{\\sqrt{{{Sig(kblShown, 3)}}}}}", Sig(fL, 4), "-", NtnuRef + ", sec. 3.46"));
        }
        if (fe is not null)
        {
            double qAct = c.QfExact > 0 ? Shown(c.QfExact, 3) : 0;
            double sAct = c.P.RWS > 0 ? c.P.RWS / 100.0 : 0;
            Match mb = Regex.Match(c.T.Get("NTNU energy correction fE")!.Formula, @"\(([\d.]+) kg/m x ([\d.]+)\)\s*/\s*\(([\d.]+) kg/m x ([\d.]+)\)");
            double sBasis = mb.Success ? double.Parse(mb.Groups[4].Value, Inv) : 0.94;
            double qBasis = Shown(3.85 / 3.0, 4);
            b.Add(St("Basis charge concentration of the reference round", "q_{b}", "\\frac{3.85}{3.0}", "\\frac{3.85}{3.0}", Sig(qBasis, 4), "kg/m", NtnuRef + ", Table 6.1",
                "Book example easers: 3.85 kg over 3.0 m."));
            if (qAct > 0 && sAct > 0 && sBasis > 0)
            {
                feCalc = qAct * sAct / (qBasis * sBasis);
                bool repro = Close(feCalc, fe.Value, 0.02);
                string subst = repro ? $"\\frac{{{Sig(qAct, 3)} \\cdot {Sig(sAct, 3)}}}{{{Sig(qBasis, 4)} \\cdot {Sig(sBasis, 3)}}}" : "";
                b.Add(St("Energy correction factor", "f_{E}", "\\frac{q_{f} \\cdot s}{q_{b} \\cdot s_{b}}", subst, Sig(repro ? feCalc : fe.Value, 3), "-",
                    "TUNDRA engineering approximation (after Langefors & Kihlström 1963)",
                    $"TUNDRA rule, not in the book. s_b = {Sig(sBasis, 3)}, book explosive (manufacturer data)."));
                fq = Math.Sqrt(Shown(repro ? feCalc : fe.Value, 3));
                b.Add(St("Burden and spacing energy factor", "f_{q}", "\\sqrt{f_{E}}", $"\\sqrt{{{Sig(repro ? feCalc : fe.Value, 3)}}}", Sig(fq, 3), "-", RcApprox + " (after Langefors & Kihlström 1963)",
                    "Applies to lifters, easers and row nearest contour; not the contour."));
            }
            else
            {
                fq = Math.Sqrt(fe.Value);
                b.Add(St("Energy correction factor", "f_{E}", "\\frac{q_{f} \\cdot s}{q_{b} \\cdot s_{b}}", "", Sig(fe.Value, 3), "-", "TUNDRA engineering approximation (after Langefors & Kihlström 1963)"));
                b.Add(St("Burden and spacing energy factor", "f_{q}", "\\sqrt{f_{E}}", $"\\sqrt{{{Sig(fe.Value, 3)}}}", Sig(fq, 3), "-", RcApprox + " (after Langefors & Kihlström 1963)"));
            }
        }
        AddFig(b, () => FigNtnuKbl(c));

        b.Add(new CalcSubheading("5.2", $"Burden V and spacing E by zone ({TableName(c)})"));
        double dmm = c.In.HoleDiameter;
        double area = c.A;
        SprBlastability spr = c.In.SprClass;
        string tsrc = TableSource(c);
        void Zone(string title, string bName, string sName, string symB, string symS, HoleGroupType[] groups, bool useFe, bool stoping = false)
        {
            DesignTraceEntry? be = c.T.Get(bName);
            DesignTraceEntry? se = c.T.Get(sName);
            double corr = fL * (useFe ? fq : 1.0);
            if (be is not null)
            {
                string expr = stoping ? "\\sqrt{\\frac{F_{s}}{1.2}} \\cdot f_{L} \\cdot f_{q}" : $"V_{{5m}} \\cdot f_{{L}}{(useFe ? " \\cdot f_{q}" : "")}";
                string subst = "";
                double? t5 = Table5m(groups, dmm, spr, area, burden: true, stoping, be.Value, corr, out double tb);
                if (t5 is not null && corr > 0)
                    subst = stoping ? $"\\sqrt{{\\frac{{{Sig(tb * tb * 1.2, 4)}}}{{1.2}}}} \\cdot {Sig(fL)} \\cdot {Sig(fq, 3)}" : $"{Sig(tb)} \\cdot {Sig(fL)}{(useFe ? $" \\cdot {Sig(fq, 3)}" : "")}";
                b.Add(St(title + ": burden", symB, expr, subst, Sig(be.Value, 3), "m", tsrc,
                    stoping ? "F_s = table area per hole at 5 m. TUNDRA cap min(1.25 m, 0.6 L)."
                    : title.StartsWith("Contour", StringComparison.Ordinal) ? "Interpolated by face area, 20 to 120 m²." : "", null, ["D_{ch}", "A", "d"]));
            }
            if (se is not null)
            {
                if (stoping && be is not null && Close(1.2 * be.Value, se.Value, 0.03))
                    b.Add(St(title + ": spacing", symS, $"1.2 \\cdot {symB}", $"1.2 \\cdot {Sig(be.Value, 3)}", Sig(se.Value, 3), "m", NtnuRef + ", sec. 6.13", "S/B = 1.2 (worked example)."));
                else
                {
                    string subst = "";
                    double? t5 = Table5m(groups, dmm, spr, area, burden: false, false, se.Value, corr, out double ts);
                    if (t5 is not null && corr > 0)
                        subst = $"{Sig(ts)} \\cdot {Sig(fL)}{(useFe ? $" \\cdot {Sig(fq, 3)}" : "")}";
                    b.Add(St(title + ": spacing", symS, $"E_{{5m}} \\cdot f_{{L}}{(useFe ? " \\cdot f_{q}" : "")}", subst, Sig(se.Value, 3), "m", tsrc, "", null, ["D_{ch}", "A", "d"]));
                }
            }
        }
        Zone("Lifter", "Lifter burden B", "Lifter spacing S", "V_{lifter}", "E_{lifter}", [HoleGroupType.Lifter], true);
        Zone("Stoping", "Stoping burden B", "Stoping spacing S", "V_{stop}", "E_{stop}", [HoleGroupType.Stoping], true, stoping: true);
        Zone("Row nearest the contour", "Row-nearest-contour burden B", "Row-nearest-contour spacing S", "V_{row}", "E_{row}", [HoleGroupType.Auxiliary, HoleGroupType.Stoping, HoleGroupType.Contour], true);
        Zone("Contour", "Contour burden B", "Contour spacing S", "V_{cont}", "E_{cont}", [HoleGroupType.Contour], false);
        if (c.T.Get("Stoping area check Fs") is { } fs)
            b.Add(St("Stoping area per hole (check)", "F_{s}", "V_{stop} \\cdot E_{stop}", c.T.Val("Stoping burden B") is { } sb && c.T.Val("Stoping spacing S") is { } ss ? $"{Sig(sb, 3)} \\cdot {Sig(ss, 3)}" : "",
                Sig(fs.Value, 3), "m^{2}", tsrc, "Differs from table × f_E / k_bl only if the depth cap engaged."));
        if (c.T.Get("Contour built spacing") is { } cb)
            b.Add(St("Contour spacing on the pattern (mean)", "E_{built}", "", "", Sig(cb.Value, 3), "m", "Measured on the generated collars (TUNDRA)",
                "Mean of adjacent contour holes."));

        AddFig(b, () => TableNtnuBurdenSpacing(c));

        b.Add(LayoutTable(c));

        b.Add(new CalcSubheading("5.4", "NTNU closure check (necessary vs actual holes)"));
        double nnShown = 0;
        if (c.T.Get("NTNU closure: necessary holes N_necessary") is { } nn)
        {
            string subst = "";
            double calcN = nn.Value;
            Match m = Regex.Match(nn.Formula, @"=\s*([\d.]+) x ([\d.]+) x ([\d.]+)");
            if (m.Success)
            {
                calcN = double.Parse(m.Groups[1].Value, Inv) * double.Parse(m.Groups[2].Value, Inv) * double.Parse(m.Groups[3].Value, Inv);
                subst = $"{m.Groups[1].Value} \\cdot {m.Groups[2].Value} \\cdot {m.Groups[3].Value}";
            }
            if (!Close(calcN, nn.Value, 0.02)) { calcN = nn.Value; subst = ""; }
            nnShown = Shown(calcN, 4);
            b.Add(St("Necessary number of holes", "N_{nec}", "N_{chart} \\cdot k_{bl} \\cdot f_{cq}", subst, Sig(calcN, 4), "-", NtnuRef + ", sec. 3.32",
                $"N_chart from Fig. {(f311 ? "3.11" : "3.10")}; f_cq = contour-quality factor.", null, ["A", "D_{ch}", "k_{bl}"]));
        }
        AddFig(b, () => FigNtnuHoleCount(c));
        if (c.T.Get("NTNU closure: actual holes N_actual") is { } na)
            b.Add(St("Actual number of charged holes", "N_{act}", "", "\\text{charged holes of the pattern, relief holes excluded}", Sig(na.Value), "-", NtnuRef + ", sec. 3.32"));
        if (c.T.Get("NTNU closure: deviation") is { } dev)
        {
            double? nav = c.T.Val("NTNU closure: actual holes N_actual");
            string subst = nnShown > 0 && nav is not null && Close((nav.Value - nnShown) / nnShown * 100, dev.Value, 0.05)
                ? $"\\frac{{{Sig(nav.Value)} - {Sig(nnShown, 4)}}}{{{Sig(nnShown, 4)}}} \\cdot 100" : "";
            double ad = Math.Abs(dev.Value);
            b.Add(St("Closure deviation", "\\Delta_{N}", "\\frac{N_{act} - N_{nec}}{N_{nec}} \\cdot 100", subst, Sig(dev.Value, 2), "%", NtnuRef + ", sec. 3.47", "N_nec has no energy term; V and E are reduced by f_q.",
                new CalcCheck(ad <= 5 ? "|deviation| ≤ 5 % (book)" : ad <= 10 ? "above the 5 % book limit; within TUNDRA ±10 %" : "outside TUNDRA ±10 % and the 5 % book limit", ad <= 5 ? CheckState.Pass : ad <= 10 ? CheckState.Warn : CheckState.Fail)));
        }
        return b;
    }

    /// <summary>Looks the 5 m table value up in the catalogue the engine uses and keeps it only if it reproduces the traced value.</summary>
    private static double? Table5m(HoleGroupType[] groups, double dmm, SprBlastability spr, double area, bool burden, bool stoping, double traced, double corr, out double table)
    {
        table = 0;
        if (corr <= 0) return null;
        foreach (HoleGroupType g in groups)
        {
            try
            {
                double t = stoping
                    ? Math.Sqrt(NtnuBurdenSpacingCatalog.StopingAreaAt5m(dmm, spr) / NtnuBurdenSpacingCatalog.StopingSpacingToBurden)
                    : burden ? NtnuBurdenSpacingCatalog.BurdenAt5m(g, dmm, spr, area) : NtnuBurdenSpacingCatalog.SpacingAt5m(g, dmm, spr, area);
                if (t > 0 && Close(t * corr, traced, 0.03)) { table = t; return t; }
            }
            catch (Exception) { /* catalogue does not hold this group: try the next */ }
        }
        return null;
    }

    private static string RowLabel(Ctx c, HoleGroupType g) => g switch
    {
        HoleGroupType.Auxiliary => c.VCut ? "Auxiliary" : "Row nearest the contour",
        _ => GroupName(g)
    };

    // ---------------------------------------------------------------------------------------------------------------
    // 4/5 V-cut
    // ---------------------------------------------------------------------------------------------------------------

    private static List<CalcBlock> VCutBlocks(Ctx c)
    {
        List<CalcBlock> b = [];
        DesignInput inp = c.In;
        b.Add(new CalcSubheading("4.1", "Advance and drill depth"));
        if (c.T.Get("V-cut style") is { } style)
        {
            string name = Regex.Match(style.Formula, @"^(\w+)").Groups[1].Value;
            string why = Regex.Match(style.Formula, @"\(input (\w+), face ([\d.]+) m2\)").Success ? $"input {Words(inp.VCutStyle.ToString()).ToLowerInvariant()}, face {Sig(c.A, 3)} m²" : "";
            b.Add(St("V-cut style", "\\text{style}", "", why.Length > 0 ? $"\\text{{{Txt(why)}}}" : "", Words(name), "", Holm82,
                "Apex ≥ 60°, advance ≤ W/2."));
        }
        if (c.T.Get("Max advance for V-cut") is { } imax)
            b.Add(St("Maximum advance of a V-cut", "I_{max}", "0.5 \\cdot W", Close(0.5 * inp.Width, imax.Value) ? $"0.5 \\cdot {Sig(inp.Width)}" : "", Sig(imax.Value, 3), "m", Holm82,
                ""));
        double? ireq = c.T.Val("Requested advance");
        if (c.T.Get("Drill depth (axial)") is { } ld)
        {
            bool repro = ireq is not null && Close(Math.Min(ireq.Value / 0.95, inp.MaxPracticalDepth), ld.Value, 0.02);
            b.Add(St("Drill depth (axial)", "L", "\\min(\\frac{I_{req}}{0.95}, L_{max})",
                repro ? $"\\min(\\frac{{{Sig(ireq!.Value)}}}{{0.95}}, {Sig(inp.MaxPracticalDepth)})" : "", Sig(ld.Value, 3), "m",
                Phl94, "Pull taken as 95 % of L."));
        }
        if (c.T.Get("V-cut target half-angle from axis") is { } ha)
        {
            bool overridden = ha.Formula.Contains("overridden", StringComparison.OrdinalIgnoreCase);
            b.Add(St("V-cut target half-angle", "\\theta_{h}", "", "", Sig(ha.Value, 3), "\\deg", Holm82 + "",
                overridden ? $"Entered {Sig(inp.VCutAngleAxisDeg, 3)}° gives apex {Sig(2 * inp.VCutAngleAxisDeg, 3)}° < 60°; TUNDRA default used."
                    : "Apex ≥ 60° (half-angle ≥ 30°).", null, ["\\theta_{V}"]));
        }
        double lUsed = c.T.Val("Drill depth reduced for V-cut apex limit") ?? c.T.Val("Drill depth (axial)") ?? 0;
        c.LShown = lUsed;
        if (c.T.Get("Drill depth reduced for V-cut apex limit") is { } red)
        {
            b.Add(St("Drill depth reduced for the apex limit", "L_{V}", "", "\\text{apex} \\ge 60^{\\circ}", Sig(red.Value, 3), "m", Holm82, "Compact half-opening cannot carry a 60° apex at L.", null, ["L", "\\theta_{h}"]));
        }
        DesignTraceEntry? advE = c.T.Get("Expected advance I (apex-limited)") ?? c.T.Get("Expected advance I");
        if (advE is not null)
        {
            bool repro = lUsed > 0 && Close(0.95 * lUsed, advE.Value, 0.02);
            bool short_ = ireq is not null && advE.Value < ireq.Value - 0.005;
            b.Add(St("Expected advance (pull)", "I", "0.95 \\cdot L", repro ? $"0.95 \\cdot {Sig(lUsed, 3)}" : "", Sig(repro ? 0.95 * lUsed : advE.Value, 3), "m", Phl94,
                short_ ? $"Requested {Sig(ireq!.Value, 3)} m; apex limit shortens the round." : "",
                short_ ? new CalcCheck($"I ≥ I_req ({Sig(ireq!.Value, 3)} m)", CheckState.Warn) : null));
        }

        b.Add(new CalcSubheading("4.2", "V-cut geometry"));
        double? cRock = c.T.Val("Rock constant c");
        DesignTraceEntry? x = c.T.Get("V collar half-spread");
        if (x is not null)
        {
            Match m = Regex.Match(c.T.Get("V-cut collar half-spread limited by section width")?.Formula ?? "", @"would be ([\d.]+) m; clamped to compact cut half-opening ([\d.]+) m");
            b.Add(St("V collar half-spread", "x", "\\min(L \\cdot \\tan\\theta_{h}, x_{clear}, x_{cap})", "", Sig(x.Value, 3), "m", Olof90,
                m.Success ? $"Target {m.Groups[1].Value} m limited to {m.Groups[2].Value} m, compact half-opening (TUNDRA)." : "Limited by clear half-width and compact wedge (TUNDRA)."));
        }
        if (c.T.Get("V-plane cut burden") is { } bc)
        {
            double d = c.Dm;
            bool repro = cRock is > 0 && Close(21.5 * d * 0.35 / cRock.Value, bc.Value, 0.03);
            b.Add(St("Burden between V planes", "B_{cut}", "21.5 \\cdot d \\cdot \\frac{0.35}{c}",
                repro ? $"21.5 \\cdot {Sig(d)} \\cdot \\frac{{0.35}}{{{Sig(cRock!.Value, 3)}}}" : "", Sig(bc.Value, 3), "m", Lee02 + ", Eq. 6",
                "Vertical spacing of stacked V pairs."));
        }
        if (c.T.Get("V hole length") is { } vl && x is not null && lUsed > 0)
        {
            double calc = Math.Sqrt(lUsed * lUsed + x.Value * x.Value);
            b.Add(St("V hole length", "l_{V}", "\\sqrt{L^{2} + x^{2}}", Close(calc, vl.Value, 0.03) ? $"\\sqrt{{{Sig(lUsed, 3)}^{{2}} + {Sig(x.Value, 3)}^{{2}}}}" : "", Sig(vl.Value, 3), "m", Holm82));
        }
        if (c.T.Get("V-cut apex angle") is { } apex)
        {
            double calc = x is not null && lUsed > 0 ? 2 * Math.Atan(x.Value / lUsed) * 180 / Math.PI : 0;
            b.Add(St("Apex angle of the outermost V pair", "\\theta", "2 \\cdot \\arctan(\\frac{x}{L})",
                Close(calc, apex.Value, 0.02) ? $"2 \\cdot \\arctan(\\frac{{{Sig(x!.Value, 3)}}}{{{Sig(lUsed, 3)}}})" : "", Sig(apex.Value, 3), "\\deg", Holm82,
                "", new CalcCheck("apex ≥ 60°", apex.Value >= 60 - 1e-6 ? CheckState.Pass : CheckState.Warn)));
        }
        if (c.T.Get("Number of V pairs") is { } np)
            b.Add(St("Number of V pairs", "n_{V}", "", "", Sig(np.Value, 3), "-", Olof90, "Plus one helper V; depth grows outward."));
        AddFig(b, () => VCutFaceDrawing(c));
        AddFig(b, () => VCutPlanDrawing(c));

        return b;
    }

    private static List<CalcBlock> VCutZoneBlocks(Ctx c)
    {
        List<CalcBlock> b = [];
        double dm = c.Dm;
        b.Add(new CalcSubheading("5.1", "Burden and spacing (Langefors; Persson, Holmberg & Lee)"));
        DesignTraceEntry? sb = c.T.Get("Stoping burden B");
        DesignTraceEntry? rc = c.T.Get("Rock constant c");
        if (sb is not null && rc is not null)
        {
            ExplosiveProduct stope = c.In.ProductFor(ChargeZone.Stoping);
            double q = stope.Density * Math.PI * Math.Pow(stope.CartridgeDiameter / 1000.0, 2) / 4.0;
            double s = stope.RWS > 0 ? stope.RWS / 100.0 : 1.0;
            double cr = Shown(rc.Value, 3);
            double bShown = Shown(sb.Value, 3);
            double cbar = bShown >= 1.4 ? cr + 0.05 : cr + 0.07 / Math.Max(0.3, bShown);
            double bFree = LangeforsBurdenCurve(q, s, cr, 1.45, 1.25);
            bool reproC = Close(0.9 * Math.Sqrt(q * s / (Shown(cbar, 4) * 1.45 * 1.25)), sb.Value, 0.04);
            b.Add(St("Corrected rock constant", "\\bar{c}", "c + \\frac{0.07}{B}", $"{Sig(cr, 3)} + \\frac{{0.07}}{{{Sig(bShown, 3)}}}", Sig(cbar, 4), "kg/m^{3}", Holm82,
                "c + 0.05 for B ≥ 1.4 m; solved with B by iteration (TUNDRA).", null, ["c"]));
            b.Add(St("Stoping burden (Langefors)", "B", "0.9 \\cdot \\sqrt{\\frac{q_{f} \\cdot s}{\\bar{c} \\cdot f \\cdot (S/B)}}",
                reproC ? $"0.9 \\cdot \\sqrt{{\\frac{{{Sig(q, 3)} \\cdot {Sig(s, 3)}}}{{{Sig(cbar, 4)} \\cdot 1.45 \\cdot 1.25}}}}" : "", Sig(sb.Value, 3), "m", Holm82,
                "f = 1.45 fixation, S/B = 1.25 (Jimeno et al. 1995)." +
                (bFree > 0 && sb.Value < bFree * 0.97 ? " TUNDRA cap min(1.25 m, 0.6 L)." : "")));
            AddFig(b, () => FigVCutLangefors(c));
        }
        else if (sb is not null)
            b.Add(St("Stoping burden (Langefors)", "B", "", "", Sig(sb.Value, 3), "m", Holm82));
        if (c.T.Get("Stoping spacing S") is { } ss)
            b.Add(St("Stoping spacing", "S", "1.25 \\cdot B", sb is not null && Close(1.25 * sb.Value, ss.Value, 0.03) ? $"1.25 \\cdot {Sig(sb.Value, 3)}" : "", Sig(ss.Value, 3), "m", Holm82));
        DesignTraceEntry? lb = c.T.Get("Lifter burden B");
        if (lb is not null)
            b.Add(St("Lifter burden", "B_{lifter}", "B", sb is not null ? Sig(sb.Value, 3) : "", Sig(lb.Value, 3), "m", RcApprox, "Equal to the stoping burden."));
        if (c.T.Get("Lifter spacing S") is { } ls)
            b.Add(St("Lifter spacing", "S_{lifter}", "B_{lifter}", Sig(lb?.Value ?? ls.Value, 3), Sig(ls.Value, 3), "m", RcApprox, "Equal to the lifter burden."));
        DesignTraceEntry? rb = c.T.Get("Row-nearest-contour burden B");
        if (rb is not null)
            b.Add(St("Row nearest the contour: burden", "B_{row}", "B", sb is not null ? Sig(sb.Value, 3) : "", Sig(rb.Value, 3), "m", RcApprox, "Equal to the stoping burden."));
        if (c.T.Get("Row-nearest-contour spacing S") is { } rs)
            b.Add(St("Row nearest the contour: spacing", "S_{row}", "1.10 \\cdot B_{row}", rb is not null && Close(1.1 * rb.Value, rs.Value, 0.03) ? $"1.10 \\cdot {Sig(rb.Value, 3)}" : "", Sig(rs.Value, 3), "m", RcApprox));
        DesignTraceEntry? cs = c.T.Get("Contour spacing S");
        if (cs is not null)
            b.Add(St("Contour spacing (smooth blasting)", "S_{cont}", "15 \\cdot d", Close(15 * dm, cs.Value, 0.03) ? $"15 \\cdot {Sig(dm)}" : "", Sig(15 * dm, 3), "m", Phl94));
        if (c.T.Get("Contour burden B") is { } cb)
            b.Add(St("Contour burden", "B_{cont}", "\\frac{S_{cont}}{0.8}", cs is not null && Close(15 * dm / 0.8, cb.Value, 0.03) ? $"\\frac{{{Sig(15 * dm, 3)}}}{{0.8}}" : "", Sig(cb.Value, 3), "m", Phl94));
        if (c.T.Get("Contour linear charge") is { } cl)
            b.Add(St("Minimum contour linear charge", "q_{min}", "90 \\cdot d^{2}", $"90 \\cdot {Sig(dm)}^{{2}}", Sig(90 * dm * dm, 3), "kg/m", Phl94));
        if (c.T.Get("Contour built spacing") is { } cbs)
            b.Add(St("Contour spacing on the pattern (mean)", "S_{built}", "", "", Sig(cbs.Value, 3), "m", "Measured on the generated collars (TUNDRA)"));
        if (c.T.Get("Cut spreader holes added") is { } sp)
            b.Add(St("Cut spreader holes", "n_{sp}", "", "", Sig(sp.Value, 3), "holes", RcApprox,
                "Shallower ring around the V collar."));

        b.Add(LayoutTable(c));
        return b;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // 6 Specific-charge target
    // ---------------------------------------------------------------------------------------------------------------

    private static List<CalcBlock> VCutTargetBlocks(Ctx c)
    {
        List<CalcBlock> b = [];
        DesignTraceEntry? t = c.T.Get("Specific charge target");
        if (t is null) return b;
        b.Add(St("Specific-charge review target", "q_{ref}", "", $"\\text{{interpolated by face area {Sig(c.A, 3)} m²}}", Sig(t.Value, 3), "kg/m^{3}", "V-cut field records FR-01 and FR-02",
            "By face area between FR-02 (23.2 m²) and FR-01 (45.7 m²); ±30 % is a TUNDRA band.", null, ["A", "D_{ch}"]));
        return b;
    }

    private static List<CalcBlock> NtnuTargetBlocks(Ctx c)
    {
        List<CalcBlock> b = [];
        DesignTraceEntry? t = c.T.Get("Specific charge target");
        if (t is null || c.A <= 0 || c.L <= 0) return b;
        double dmm = c.In.HoleDiameter;
        (bool anfo, bool f43, string fig, string cite) = ChargingFigure(c);
        double chart = NtnuNecessaryChargingCatalog.NecessaryChargeKgPerSm3(c.A, c.In.SprClass, anfo, dmm);
        double kblc = NtnuNecessaryChargingCatalog.KblCharging(c.L, dmm, anfo);
        double qShown = Shown(chart, 3), kShown = Shown(kblc, 3);
        double calc = qShown * kShown;
        bool repro = Close(calc, t.Value, 0.02);
        double dev = (c.D.SpecificCharge / t.Value - 1) * 100;
        string shortfall = Math.Abs(dev) > 25 ? $" {Sig(Math.Abs(dev), 2)} % {(dev < 0 ? "below" : "above")} target; chart has no strength correction." : "";
        b.Add(St("Necessary specific charge (review target)", "q_{nec}", $"q_{{Fig.{fig}}} \\cdot k_{{bl,c}}",
            repro ? $"{Sig(qShown, 3)} \\cdot {Sig(kShown, 3)}" : "", Sig(repro ? calc : t.Value, 3), "kg/m^{3}", NtnuRef + ", Fig. " + fig,
            "k_bl,c on the Low curve; ±25 % is a TUNDRA band." + shortfall, null, ["A", "D_{ch}", "L"]));
        AddFig(b, () =>
        {
            List<CalcBlock> figs = [];
            if (FigNtnuCharging(c) is { } f1) figs.Add(f1);
            if (FigNtnuKblCharging(c) is { } f2) figs.Add(f2);
            return figs.Count == 0 ? null : figs.Count == 1 ? figs[0] : new CalcRow(figs);
        });
        return b;
    }
}
