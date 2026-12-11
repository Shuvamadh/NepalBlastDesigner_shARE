using System.Text.RegularExpressions;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Export.CalcNote;

/// <summary>
/// Design figures of the calculation note, redrawn in the app theme with THIS design's point plotted on them, the way
/// Zare 2007 / NTNU 2A-05 present them. NTNU figures sample the digitized catalogue curves through the catalogues' public
/// evaluators (the very functions the engine calls, with the engine's hole diameter, blastability, skill and explosive type),
/// so the plotted curves are the ones the engine read. The only V-cut figure plots the Langefors relation the engine evaluates.
/// Each figure returns null when its trace values are missing: nothing is invented.
/// </summary>
public static partial class CalcNoteBuilder
{
    private const int CurveSamples = 70;

    // Series colours (palette only): worse class dark, better class light, Medium (mean) dashed.
    private const string PoorColor = RoundCadPalette.AccentDeep;
    private const string GoodColor = RoundCadPalette.AccentSoft;
    private const string MediumColor = RoundCadPalette.Accent;

    /// <summary>Adds a figure; a failing figure is dropped, it never takes the surrounding section down.</summary>
    private static void AddFig(List<CalcBlock> b, Func<CalcBlock?> make)
    {
        try { if (make() is { } blk) b.Add(blk); }
        catch (Exception) { /* a figure is an illustration of a step already printed */ }
    }

    private static List<ChartPoint> Sample(Func<double, double> f, double x0, double x1, int n = CurveSamples)
    {
        List<ChartPoint> pts = [];
        if (!(x1 > x0)) return pts;
        for (int k = 0; k <= n; k++)
        {
            double x = x0 + (x1 - x0) * k / n;
            double y = f(x);
            if (IsFinite(x) && IsFinite(y)) pts.Add(new ChartPoint(x, y));
        }
        return pts;
    }

    /// <summary>The two plotted curves of a figure (each over its own plotted range) and, when the design reads the mean, the dashed Medium curve.</summary>
    private static List<ChartSeries> Family(string nameA, string nameB, (double Min, double Max) rangeA, (double Min, double Max) rangeB,
        Func<double, double> fA, Func<double, double> fB, bool medium, string mediumName)
    {
        List<ChartSeries> s =
        [
            new(nameA, PoorColor, Sample(fA, rangeA.Min, rangeA.Max), SeriesStyle.Line),
            new(nameB, GoodColor, Sample(fB, rangeB.Min, rangeB.Max), SeriesStyle.Line)
        ];
        if (medium)
        {
            double lo = Math.Max(rangeA.Min, rangeB.Min), hi = Math.Min(rangeA.Max, rangeB.Max);
            s.Add(new ChartSeries(mediumName, MediumColor, Sample(x => 0.5 * (fA(x) + fB(x)), lo, hi), SeriesStyle.Line, true));
        }
        return s;
    }

    /// <summary>Fixes the axes to the book figure's ranges, but only when every plotted value lies inside them (else the chart stays automatic).</summary>
    private static CalcChart Ranged(CalcChart ch, double? x0, double? x1, double? y0, double? y1)
    {
        List<ChartPoint> pts = ch.Series.SelectMany(s => s.Points).ToList();
        pts.AddRange((ch.Markers ?? []).Select(m => new ChartPoint(m.X, m.Y)));
        foreach (ChartRefLine r in ch.RefLines ?? []) pts.Add(r.Horizontal ? new ChartPoint(double.NaN, r.Value) : new ChartPoint(r.Value, double.NaN));
        bool xOk = x0 is not null && x1 is not null && pts.Where(p => IsFinite(p.X)).All(p => p.X >= x0 - 1e-9 && p.X <= x1 + 1e-9);
        bool yOk = y0 is not null && y1 is not null && pts.Where(p => IsFinite(p.Y)).All(p => p.Y >= y0 - 1e-9 && p.Y <= y1 + 1e-9);
        return ch with { XMin = xOk ? x0 : null, XMax = xOk ? x1 : null, YMin = yOk ? y0 : null, YMax = yOk ? y1 : null };
    }

    private static string ClampNote(bool inRange) => inRange ? "" : " (outside the plotted range, curve end value used)";

    // ---------------------------------------------------------------------------------------------------------------
    // NTNU 2A-05 figures
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>Fig. 3.7: necessary large-hole area vs drilled length, with the required and supplied relief-hole area and the hole-count scale.</summary>
    private static CalcBlock? FigNtnuReliefArea(Ctx c)
    {
        double? req = c.T.Val("Required relief-hole area (Fig. 3.7)");
        double L = c.L;
        if (req is null || L <= 0) return null;
        double dmm = c.In.HoleDiameter;
        SprBlastability spr = c.In.SprClass;
        bool is64 = NtnuReliefAreaCatalog.Uses64mmCurves(dmm);
        List<ChartSeries> series = Family("Poor blastability", "Good blastability",
            NtnuReliefAreaCatalog.PlottedLengthRangeM(SprBlastability.Poor, dmm), NtnuReliefAreaCatalog.PlottedLengthRangeM(SprBlastability.Good, dmm),
            x => NtnuReliefAreaCatalog.NecessaryLargeHoleAreaCm2(x, SprBlastability.Poor, dmm),
            x => NtnuReliefAreaCatalog.NecessaryLargeHoleAreaCm2(x, SprBlastability.Good, dmm),
            spr == SprBlastability.Medium, "Medium (mean of Poor and Good)");
        List<ChartMarker> marks = [new(L, req.Value, $"A_req {Sig(req.Value, 3)} cm²", RoundCadPalette.Warning)];
        if (c.T.Val("Supplied relief-hole area") is { } sup)
            marks.Add(new ChartMarker(L, sup, $"supplied {Sig(sup, 3)}", RoundCadPalette.Ok));
        // large-hole count scale of the book figure: the area of 1, 2, 3 holes of the design's relief-hole diameter
        double dg = c.In.EmptyHoleDiameter;
        double ymaxData = series.SelectMany(s => s.Points).Select(p => p.Y).DefaultIfEmpty(0).Max();
        List<ChartRefLine> counts = [];
        for (int k = 1; k <= 4; k++)
        {
            double a = k * NtnuReliefAreaCatalog.LargeHoleAreaCm2(dg);
            if (a <= ymaxData && a >= 40) counts.Add(new ChartRefLine(true, a, $"{k} × {Sig(dg, 3)} mm", RoundCadPalette.Muted));
        }
        bool inR = NtnuReliefAreaCatalog.IsInPlottedRange(L, spr, dmm);
        CalcChart ch = new($"Necessary large-hole area against drilled length, {(is64 ? 64 : 48)} mm charged holes; dotted lines are the area of 1 to {counts.Count} relief holes{ClampNote(inR)}",
            "Drilled length L, m", "Necessary large-hole area, cm²", series, null, false, false, counts, marks, 66, false, NtnuRef + ", Fig. 3.7");
        return is64 ? Ranged(ch, 2, 9, 40, 480) : Ranged(ch, 2, 6, 40, 300);
    }

    /// <summary>Fig. 3.8: cut burden V vs basic width Wb, one marker per built cut stage.</summary>
    private static CalcBlock? FigNtnuBurdenWidth(Ctx c)
    {
        List<ChartMarker> marks = [];
        foreach (DesignTraceEntry w in c.T.Items.Where(t => Regex.IsMatch(t.Item.Trim(), @"^Cut stage \d+ basic width Wb") && IsFinite(t.Value)))
        {
            string k = Regex.Match(w.Item, @"stage (\d+)").Groups[1].Value;
            DesignTraceEntry? v = c.T.Items.FirstOrDefault(t => Regex.IsMatch(t.Item.Trim(), $@"^Cut stage {k} burden V") && IsFinite(t.Value));
            if (v is null) continue;
            marks.Add(new ChartMarker(w.Value, v.Value, $"S{k}", RoundCadPalette.Warning));
        }
        if (marks.Count == 0) return null;
        SprBlastability spr = c.In.SprClass;
        (double lo, double hi) = (NtnuBurdenWidthCatalog.PlottedMinWidthM, NtnuBurdenWidthCatalog.PlottedMaxWidthM);
        List<ChartSeries> series = Family("Poor blastability", "Good blastability", (lo, hi), (lo, hi),
            x => NtnuBurdenWidthCatalog.BurdenM(x, SprBlastability.Poor), x => NtnuBurdenWidthCatalog.BurdenM(x, SprBlastability.Good),
            spr == SprBlastability.Medium, "Medium (mean of Poor and Good)");
        CalcChart ch = new("Cut burden V against the basic width W_b of the opening; markers S2 to S4 are the built cut stages (a marker below the curve was reduced by the expansion check R_e ≥ 1.8)",
            "Basic width W_b, m", "Burden V, m", series, null, false, false, null, marks, 66, false, NtnuRef + ", Fig. 3.8");
        return Ranged(ch, 0, 1.4, 0, 0.8);
    }

    /// <summary>Figs. 3.10/3.11 main: necessary number of holes vs cross-section, with N_chart and the actual hole count.</summary>
    private static CalcBlock? FigNtnuHoleCount(Ctx c)
    {
        double area = c.A;
        if (area <= 0) return null;
        double dmm = c.In.HoleDiameter;
        SprBlastability spr = c.In.SprClass;
        bool f311 = NtnuDrillHoleCountCatalog.UsesFig311(dmm);
        double chart = NtnuDrillHoleCountCatalog.ChartHoleCount(area, spr, dmm);
        List<ChartSeries> series = Family("Poor blastability", "Good blastability",
            NtnuDrillHoleCountCatalog.PlottedAreaRangeM2(SprBlastability.Poor, dmm), NtnuDrillHoleCountCatalog.PlottedAreaRangeM2(SprBlastability.Good, dmm),
            x => NtnuDrillHoleCountCatalog.ChartHoleCount(x, SprBlastability.Poor, dmm), x => NtnuDrillHoleCountCatalog.ChartHoleCount(x, SprBlastability.Good, dmm),
            spr == SprBlastability.Medium, "Medium (mean of Poor and Good)");
        List<ChartMarker> marks = [new(area, chart, $"N_chart {Sig(chart, 3)}", RoundCadPalette.Warning)];
        if (c.T.Val("NTNU closure: actual holes N_actual") is { } act)
            marks.Add(new ChartMarker(area, act, $"actual {Sig(act, 3)}", RoundCadPalette.Ok));
        bool inR = NtnuDrillHoleCountCatalog.IsAreaInPlottedRange(area, spr, dmm);
        CalcChart ch = new($"Necessary number of holes against tunnel cross-section, 5 m round, Fig. {(f311 ? "3.11 (64 mm" : "3.10 (48 mm")} holes); N_nec = N_chart × k_bl × f_cq; the actual count excludes relief holes{ClampNote(inR)}",
            "Tunnel cross-section A, m²", "Necessary number of holes N_chart", series, null, false, false, null, marks, 66, false,
            NtnuRef + $", Fig. {(f311 ? "3.11" : "3.10")}");
        return Ranged(ch, 0, 130, f311 ? null : 30, f311 ? null : 180);
    }

    /// <summary>Figs. 3.10/3.11 inset: kbl vs drilled length by drilling skill; Low and High curves, the design point on the curve used.</summary>
    private static CalcChart? FigNtnuKbl(Ctx c)
    {
        double L = c.L;
        if (L <= 0) return null;
        double dmm = c.In.HoleDiameter;
        DrillingSkillLevel skill = c.In.SkillLevel;
        bool f311 = NtnuDrillHoleCountCatalog.UsesFig311(dmm);
        List<ChartSeries> series = Family("Low skill", "High skill",
            NtnuDrillHoleCountCatalog.PlottedDrilledLengthRangeM(DrillingSkillLevel.Low, dmm), NtnuDrillHoleCountCatalog.PlottedDrilledLengthRangeM(DrillingSkillLevel.High, dmm),
            x => NtnuDrillHoleCountCatalog.Kbl(x, DrillingSkillLevel.Low, dmm), x => NtnuDrillHoleCountCatalog.Kbl(x, DrillingSkillLevel.High, dmm),
            skill == DrillingSkillLevel.Medium, "Medium (mean)");
        double kbl = NtnuDrillHoleCountCatalog.Kbl(L, skill, dmm);
        bool inR = NtnuDrillHoleCountCatalog.IsDrilledLengthInPlottedRange(L, skill, dmm);
        return new CalcChart($"Drilling k_bl against drilled length ({skill} skill: the design point lies on the {(skill == DrillingSkillLevel.Medium ? "dashed mean" : skill + "-skill")} curve){ClampNote(inR)}",
            "Drilled length L, m", "k_bl", series, null, false, false, null,
            [new ChartMarker(L, kbl, $"k_bl {Sig(kbl, 3)}", RoundCadPalette.Warning)], 56, false, NtnuRef + $", Fig. {(f311 ? "3.11" : "3.10")}");
    }

    private static (bool Anfo, bool Fig43, string Name, string Citation) ChargingFigure(Ctx c)
    {
        bool anfo = c.In.ExplosiveSnapshot.ExplosiveType == ExplosiveType.ANFO;
        bool f43 = NtnuNecessaryChargingCatalog.UsesFig43(c.In.HoleDiameter, anfo);
        return (anfo, f43, f43 ? "4.3" : anfo ? "4.2" : "4.1", NtnuRef + ", Fig. " + (f43 ? "4.3" : anfo ? "4.2" : "4.1"));
    }

    /// <summary>Figs. 4.1-4.3: necessary charging vs cross-section: chart reading, review target (chart x k_bl) and the actual specific charge.</summary>
    private static CalcBlock? FigNtnuCharging(Ctx c)
    {
        double area = c.A;
        if (area <= 0) return null;
        double dmm = c.In.HoleDiameter;
        SprBlastability spr = c.In.SprClass;
        (bool anfo, bool f43, string fig, string cite) = ChargingFigure(c);
        double chart = NtnuNecessaryChargingCatalog.NecessaryChargeKgPerSm3(area, spr, anfo, dmm);
        List<ChartSeries> series = Family("Poor blastability", "Good blastability",
            NtnuNecessaryChargingCatalog.PlottedAreaRangeM2(SprBlastability.Poor, anfo, dmm), NtnuNecessaryChargingCatalog.PlottedAreaRangeM2(SprBlastability.Good, anfo, dmm),
            x => NtnuNecessaryChargingCatalog.NecessaryChargeKgPerSm3(x, SprBlastability.Poor, anfo, dmm),
            x => NtnuNecessaryChargingCatalog.NecessaryChargeKgPerSm3(x, SprBlastability.Good, anfo, dmm),
            spr == SprBlastability.Medium, "Medium (mean of Poor and Good)");
        List<ChartMarker> marks = [new(area, chart, $"q_chart {Sig(chart, 3)}", RoundCadPalette.Warning)];
        if (c.T.Val("Specific charge target") is { } tgt) marks.Add(new ChartMarker(area, tgt, $"q_nec {Sig(tgt, 3)}", RoundCadPalette.AccentDeep));
        if (c.D.SpecificCharge > 0) marks.Add(new ChartMarker(area, c.D.SpecificCharge, $"actual {Sig(c.D.SpecificCharge, 3)}", RoundCadPalette.Ok));
        bool inR = NtnuNecessaryChargingCatalog.IsInPlottedRange(area, spr, anfo, dmm);
        string what = f43 ? "64 mm holes, ANFO" : anfo ? "ANFO" : "cartridged explosive";
        CalcChart ch = new($"Necessary charging against tunnel cross-section, {what}, digitized from NTNU 2A-05 Fig. {fig}; q_nec = q_chart × k_bl,c{ClampNote(inR)}",
            "Tunnel cross-section A, m²", "Necessary charging, kg/m³", series, null, false, false, null, marks, 66, false, cite);
        return Ranged(ch, 0, 130, 1.0, 3.8);
    }

    /// <summary>Figs. 4.1-4.3 inset: kbl for the charging target vs drilled length. The engine reads the Low-skill curve (fixed in the catalogue).</summary>
    private static CalcChart? FigNtnuKblCharging(Ctx c)
    {
        double L = c.L;
        if (L <= 0) return null;
        double dmm = c.In.HoleDiameter;
        (bool anfo, _, string fig, string cite) = ChargingFigure(c);
        (double lo, double hi) = NtnuNecessaryChargingCatalog.KblChargingPlottedRangeM(dmm, anfo);
        double kbl = NtnuNecessaryChargingCatalog.KblCharging(L, dmm, anfo);
        return new CalcChart($"Charging k_bl,c against drilled length, Fig. {fig} inset: the engine reads the Low-skill curve, so the design point lies on it (the High-skill curve is not available in the catalogue){ClampNote(L >= lo && L <= hi)}",
            "Drilled length L, m", "k_bl,c",
            [new ChartSeries("Low skill (read by the engine)", PoorColor, Sample(x => NtnuNecessaryChargingCatalog.KblCharging(x, dmm, anfo), lo, hi), SeriesStyle.Line)],
            null, false, false, null,
            [new ChartMarker(L, kbl, $"k_bl,c {Sig(kbl, 3)}", RoundCadPalette.Warning)], 56, false, cite);
    }

    /// <summary>Guiding burden V and spacing E (Table 3.2/3.3 or Zare & Bruland Table 2) at a 5 m round, with the applied values.</summary>
    private static CalcTable? TableNtnuBurdenSpacing(Ctx c)
    {
        double dmm = c.In.HoleDiameter;
        SprBlastability spr = c.In.SprClass;
        double area = c.A;
        (string Name, HoleGroupType Group, string BItem, string SItem)[] zones =
        [
            ("Lifter (invert)", HoleGroupType.Lifter, "Lifter burden B", "Lifter spacing S"),
            ("Stoping (easers)", HoleGroupType.Stoping, "Stoping burden B", "Stoping spacing S"),
            ("Row nearest the contour", HoleGroupType.Auxiliary, "Row-nearest-contour burden B", "Row-nearest-contour spacing S"),
            ("Contour", HoleGroupType.Contour, "Contour burden B", "Contour spacing S")
        ];
        List<IReadOnlyList<string>> rows = [];
        List<string?> colors = [];
        foreach ((string name, HoleGroupType g, string bi, string si) in zones)
        {
            double bg = NtnuBurdenSpacingCatalog.BurdenAt5m(g, dmm, SprBlastability.Good, area), bp = NtnuBurdenSpacingCatalog.BurdenAt5m(g, dmm, SprBlastability.Poor, area);
            double sg = NtnuBurdenSpacingCatalog.SpacingAt5m(g, dmm, SprBlastability.Good, area), sp = NtnuBurdenSpacingCatalog.SpacingAt5m(g, dmm, SprBlastability.Poor, area);
            double bu = NtnuBurdenSpacingCatalog.BurdenAt5m(g, dmm, spr, area), su = NtnuBurdenSpacingCatalog.SpacingAt5m(g, dmm, spr, area);
            if (!IsFinite(bu) || !IsFinite(su)) continue;
            rows.Add([name, F(bg, 2), F(bp, 2), F(bu, 2), F(sg, 2), F(sp, 2), F(su, 2),
                c.T.Val(bi) is { } ab ? F(ab, 2) : "-", c.T.Val(si) is { } asp ? F(asp, 2) : "-"]);
            colors.Add(RoundCadPalette.ForGroup(g));
        }
        if (rows.Count == 0) return null;
        return new CalcTable($"{TableName(c)}: guiding burden V and spacing E at a 5 m round, read at {Sig(dmm, 3)} mm for {spr} blastability (used); applied = after the k_bl and energy corrections",
            ["Zone", "V good", "V poor", "V used", "E good", "E poor", "E used", "V applied", "E applied"],
            rows, [1, 2, 3, 4, 5, 6, 7, 8], [3, 1, 1, 1, 1, 1, 1, 1.2, 1.2], false, colors, 8);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Charge per delay, PPV and fragmentation charts
    // ---------------------------------------------------------------------------------------------------------------

    private static CalcBlock? ChargePerDelayChart(Ctx c)
    {
        var delays = c.Charged.Where(h => h.ChargeKg > 0)
            .GroupBy(h => h.DelayTimeMs > 0 ? Math.Round(h.DelayTimeMs, 3) : h.DelayNumber)
            .OrderBy(g => g.Key)
            .Select(g => new
            {
                Charge = g.Sum(h => h.ChargeKg),
                Label = HoleDelay(g.OrderBy(h => h.HoleId, StringComparer.OrdinalIgnoreCase).First()),
                Group = g.GroupBy(h => h.Group).OrderByDescending(x => x.Sum(h => h.ChargeKg)).First().Key
            }).ToList();
        if (delays.Count == 0) return null;
        double lim = c.In.MaxChargePerDelay;
        double top = Math.Max(delays.Max(d => d.Charge), lim > 0 ? lim : 0) * 1.15;
        List<ChartRefLine> refs = [];
        if (lim > 0) refs.Add(new ChartRefLine(true, lim, $"Input limit {Sig(lim, 3)} kg", RoundCadPalette.Warning));
        string allow = c.QAllow > 0 ? $" The PPV-allowable charge Q_allow = {Sig(c.QAllow, 3)} kg" + (c.QAllow > top ? " lies above the scale and is not drawn." : ".") : "";
        if (c.QAllow > 0 && c.QAllow <= top) refs.Add(new ChartRefLine(true, c.QAllow, $"Q_allow {Sig(c.QAllow, 3)} kg", RoundCadPalette.Error));
        CalcChart ch = new("Charge per delay in firing order; bars coloured by the dominant hole group of the delay." + allow,
            "Delay (MS = millisecond series, LP = long-period series)", "Charge per delay, kg",
            [new ChartSeries("Charge per delay", RoundCadPalette.Accent, Pts(delays.Select((x, k) => ((double)k, x.Charge))), SeriesStyle.Bars, false,
                delays.Select(x => RoundCadPalette.ForGroup(x.Group)).ToList())],
            delays.Select(x => x.Label).ToList(), false, false, refs, null, 62, false, "USBM RI 8507", 0, null, 0, top);
        return ch;
    }

    private static List<ChartPoint> Pts(IEnumerable<(double x, double y)> p) =>
        p.Where(t => IsFinite(t.x) && IsFinite(t.y)).Select(t => new ChartPoint(t.x, t.y)).ToList();

    private static CalcBlock? PpvChart(Ctx c)
    {
        DesignInput inp = c.In;
        BlastDesign d = c.D;
        if (!(inp.PpvSiteConstantK > 0 && inp.PpvAttenuationAlpha > 0 && d.MaxChargePerDelayActual > 0 && inp.VibrationDistance > 0)) return null;
        double q = d.MaxChargePerDelayActual;
        double r0 = Math.Max(5, inp.VibrationDistance / 10), r1 = inp.VibrationDistance * 10;
        List<(double, double)> curve = [];
        for (int k = 0; k <= 40; k++)
        {
            double r = r0 * Math.Pow(r1 / r0, k / 40.0);
            curve.Add((r, inp.PpvSiteConstantK * Math.Pow(r / Math.Sqrt(q), -inp.PpvAttenuationAlpha)));
        }
        List<ChartRefLine>? refs = inp.PpvLimit > 0 ? [new ChartRefLine(true, inp.PpvLimit, $"PPV limit {Sig(inp.PpvLimit, 3)} mm/s", RoundCadPalette.Error)] : null;
        List<ChartMarker>? marks = d.PpvEstimate > 0 ? [new ChartMarker(inp.VibrationDistance, d.PpvEstimate, $"R = {Sig(inp.VibrationDistance, 3)} m, {Sig(d.PpvEstimate, 3)} mm/s", RoundCadPalette.Accent)] : null;
        return new CalcChart("PPV against distance (log-log) for the maximum charge per delay; site constants K and α from the input",
            "Distance R, m", "PPV, mm/s",
            [new ChartSeries($"PPV = K (R/√Q_max)^−α, Q_max = {Sig(q, 3)} kg", RoundCadPalette.Accent, Pts(curve), SeriesStyle.Line)],
            null, true, true, refs, marks, 62, false, "Siskind et al. (1980), USBM RI 8507");
    }

    private static CalcBlock? FragmentationChart(Ctx c)
    {
        FragmentationPrediction f = c.D.PredictedOutcomes.Fragmentation;
        DesignInput inp = c.In;
        if (!(f.CharacteristicSizeXcM > 0 && f.UniformityIndexN > 0)) return null;
        double xmin = Math.Max(0.005, f.CharacteristicSizeXcM / 20), xmax = Math.Max(f.CharacteristicSizeXcM * 6, inp.MuckingOversizeLimitM * 1.5);
        List<(double, double)> rr = [];
        for (int k = 0; k <= 40; k++)
        {
            double x = xmin * Math.Pow(xmax / xmin, k / 40.0);
            rr.Add((x, 100.0 * (1 - Math.Exp(-Math.Pow(x / f.CharacteristicSizeXcM, f.UniformityIndexN)))));
        }
        List<ChartMarker> marks = [];
        if (f.P50M > 0) marks.Add(new ChartMarker(f.P50M, 50, $"P50 {Sig(f.P50M, 3)} m", RoundCadPalette.Accent));
        if (f.P80M > 0) marks.Add(new ChartMarker(f.P80M, 80, $"P80 {Sig(f.P80M, 3)} m", RoundCadPalette.Warning));
        List<ChartRefLine>? refs = inp.MuckingOversizeLimitM > 0
            ? [new ChartRefLine(false, inp.MuckingOversizeLimitM, $"Oversize limit {Sig(inp.MuckingOversizeLimitM, 3)} m", RoundCadPalette.Error)] : null;
        return new CalcChart("Predicted fragmentation, Rosin-Rammler passing curve (indicative only for a tunnel round)", "Size, m", "Passing, %",
            [new ChartSeries($"X_c = {Sig(f.CharacteristicSizeXcM, 3)} m, n_u = {Sig(f.UniformityIndexN, 3)}", RoundCadPalette.Accent, Pts(rr), SeriesStyle.Line)],
            null, true, false, refs, marks, 62, false, KuzRamSrc);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Swedish wedge / V-cut figure
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>The engine's Langefors iteration (VCutMethodEngine.LangeforsBurden), unclamped: B = 0.9 sqrt(q s / (c_hat f S/B)).</summary>
    private static double LangeforsBurdenCurve(double q, double s, double c, double f, double sOverB)
    {
        double b = 1.0;
        for (int i = 0; i < 4; i++)
        {
            double cHat = b >= 1.4 ? c + 0.05 : c + 0.07 / Math.Max(0.3, b);
            b = 0.9 * Math.Sqrt(q * s / (cHat * f * sOverB));
        }
        return b;
    }

    /// <summary>Langefors burden B (and S = 1.25 B) against the charge concentration q_b, for the design's c, f and S/B.</summary>
    private static CalcBlock? FigVCutLangefors(Ctx c)
    {
        double? cRock = c.T.Val("Rock constant c");
        double? bTrace = c.T.Val("Stoping burden B");
        if (cRock is not { } cr || bTrace is not { } bt) return null;
        ExplosiveProduct stope = c.In.ProductFor(ChargeZone.Stoping);
        double dc = stope.CartridgeDiameter / 1000.0;
        double q = stope.Density * Math.PI * dc * dc / 4.0;
        double s = stope.RWS > 0 ? stope.RWS / 100.0 : 1.0;
        if (q <= 0) return null;
        double x1 = Math.Max(2.5, q * 1.6);
        List<ChartPoint> bCurve = Sample(x => LangeforsBurdenCurve(x, s, cr, 1.45, 1.25), 0.2, x1);
        List<ChartPoint> sCurve = bCurve.Select(p => new ChartPoint(p.X, 1.25 * p.Y)).ToList();
        List<ChartMarker> marks = [new(q, bt, $"B {Sig(bt, 3)} m", RoundCadPalette.Warning)];
        if (c.T.Val("Stoping spacing S") is { } st) marks.Add(new ChartMarker(q, st, $"S {Sig(st, 3)} m", RoundCadPalette.Ok));
        return new CalcChart($"Langefors burden B and spacing S against charge concentration q_b (c = {Sig(cr, 3)} kg/m³, f = 1.45, S/B = 1.25, s = {Sig(s, 3)}); the design point is the traced value after the 0.6 L and 0.5 to 1.2 m limits",
            "Charge concentration q_b, kg/m", "Burden B / spacing S, m",
            [new ChartSeries("Burden B", PoorColor, bCurve, SeriesStyle.Line), new ChartSeries("Spacing S = 1.25 B", GoodColor, sCurve, SeriesStyle.Line)],
            null, false, false, null, marks, 66, false, Lk63);
    }
}
