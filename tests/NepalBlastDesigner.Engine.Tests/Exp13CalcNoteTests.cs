using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Export;
using NepalBlastDesigner.Export.CalcNote;

// EXP-13: the calculation note content. Builds the worksheet for both production methods and checks that nothing is lost
// (every hole, every trace entry), nothing is empty or non-finite, DoED figures are labelled, and key steps match the engine.
internal static class Exp13CalcNoteTests
{
    public static void All()
    {
        foreach ((string name, BlastDesign design) in Designs())
        {
            CalcNoteDocument doc = null!;
            Check.DoesNotThrow(() => doc = CalcNoteBuilder.Build(design), $"{name}: Build must not throw");
            HeaderAndStamp(name, design, doc);
            NoFailedBlocks(name, doc);
            EveryHoleInSchedule(name, design, doc);
            EveryTraceEntryInAppendix(name, design, doc);
            StepsHaveSources(name, doc);
            ChartsAreFinite(name, doc);
            DoedIsLabelled(name, design, doc);
            KeyStepsMatchEngine(name, design, doc);
            SectionsPresent(name, design, doc);
            DesignFigures(name, design, doc);
            CleanText(name, doc);
            Traceability(name, design, doc);
            Drawings(name, design, doc);
            ChainAndRock(name, design, doc);
        }
        FoliatedCase();
        ThemesAndGlyphs();
    }

    /// <summary>All three chart themes render, and no text run in a text font (Symbol runs excluded) prints "?" for a lost glyph.</summary>
    private static void ThemesAndGlyphs()
    {
        foreach ((string name, BlastDesign design) in Designs())
        {
            CalcNoteDocument doc = CalcNoteBuilder.Build(design);
            string allText = string.Join("\n", AllBlocks(doc).SelectMany(b => b switch
            {
                CalcStep st => new[] { st.Title, st.Note, st.Source, st.Expression, st.Substituted },
                CalcParagraph pg => new[] { pg.Text },
                CalcTable t => t.Rows.SelectMany(r => r).Concat(t.Header).Append(t.Caption),
                _ => []
            }));
            byte[]? first = null; byte[]? bw = null;
            foreach (CalcChartTheme theme in Enum.GetValues<CalcChartTheme>())
            {
                byte[] pdf = [];
                Check.DoesNotThrow(() => pdf = CalcNotePdfRenderer.Render(doc, theme), $"{name}: Render({theme}) must not throw");
                Check.That(pdf.Length > 5000 && pdf[0] == (byte)'%', $"{name}: {theme} produced no PDF");
                first ??= pdf;
                if (theme == CalcChartTheme.Bw) bw = pdf;
                if (theme != CalcChartTheme.Grey) Check.That(!pdf.AsSpan().SequenceEqual(first), $"{name}: {theme} looks identical to theme_grey");
            }
            Check.That(bw!.AsSpan().SequenceEqual(CalcNotePdfRenderer.Render(doc)), $"{name}: the default theme is theme_bw (TUNDRA charts spec)");
            // text runs: /F1../F6 are the WinAnsi text fonts, /F7 is Symbol (its bytes are glyph codes, not characters)
            string content = System.Text.Encoding.Latin1.GetString(first);
            int lost = 0;
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(content, @"/F([1-7]) [\d.]+ Tf [^(]*\(((?:\\.|[^\\)])*)\) Tj"))
                if (m.Groups[1].Value != "7" && m.Groups[2].Value.Contains('?')) lost++;
            Check.That(lost == 0 || allText.Contains('?'), $"{name}: {lost} text runs print '?' although no source text contains one");
        }
    }

    private static string Norm(string s) => System.Text.RegularExpressions.Regex.Replace(s ?? "", @"[\s{}]", "");

    private static void Traceability(string name, BlastDesign design, CalcNoteDocument doc)
    {
        HashSet<string> defined = [];
        HashSet<string> ids = [];
        HashSet<string> stepSyms = [];
        foreach (CalcBlock b in AllBlocks(doc))
        {
            if (b is CalcInputGroup g) foreach (CalcInput i in g.Inputs) defined.Add(Norm(i.Symbol));
            if (b is CalcStep or CalcTable or CalcChart or CalcDrawing or CalcFacePlot or CalcTraceMap)
            {
                if (b is CalcTable { Caption: "Drillhole schedule" } || !string.IsNullOrEmpty(b.Id))
                    Check.That(string.IsNullOrEmpty(b.Id) || ids.Add(b.Id), $"{name}: duplicate block id '{b.Id}'");
                if (b is CalcStep or CalcChart or CalcDrawing or CalcTraceMap)
                    Check.That(!string.IsNullOrEmpty(b.Id), $"{name}: block without id: {b.GetType().Name}");
            }
            if (b is CalcStep s)
            {
                foreach (string u in s.Uses ?? [])
                    Check.That(defined.Contains(Norm(u)), $"{name}: step '{s.Title}' uses '{u}' which is not an input or an earlier step");
                Check.That(stepSyms.Add(Norm(s.Symbol)) || Norm(s.Symbol).Length == 0, $"{name}: duplicate step symbol '{s.Symbol}' ('{s.Title}')");
                defined.Add(Norm(s.Symbol));
            }
        }
        CalcSection sum = doc.Sections[0];
        CalcTraceMap? tm = Flatten(sum.Blocks).OfType<CalcTraceMap>().FirstOrDefault();
        Check.That(tm is not null && tm.Rows.Count >= 10, $"{name}: trace map in the summary");
        if (tm is null) return;
        int iw = Flatten(sum.Blocks).ToList().IndexOf(tm);
        Check.That(Flatten(sum.Blocks).Skip(iw).OfType<CalcTable>().Any(t => t.Caption.StartsWith("Warnings", StringComparison.Ordinal)), $"{name}: warnings follow the trace map");
        foreach (TraceRow r in tm.Rows)
        {
            Check.That(stepSyms.Contains(Norm(r.Symbol)), $"{name}: trace map symbol '{r.Symbol}' is not a step");
            foreach (string x in r.InputSymbols.Concat(r.StepSymbols)) Check.That(defined.Contains(Norm(x)), $"{name}: trace map '{r.Symbol}' lists unknown '{x}'");
        }
    }

    private static void Drawings(string name, BlastDesign design, CalcNoteDocument doc)
    {
        bool vcut = design.MethodModel == MethodModel.SwedishLangefors;
        List<CalcDrawing> ds = AllBlocks(doc).OfType<CalcDrawing>().ToList();
        Check.That(ds.Count >= (vcut ? 4 : 3), $"{name}: detail drawings present, got {ds.Count}");
        foreach (CalcDrawing d in ds)
        {
            Check.That(d.Items.Count > 0 && !string.IsNullOrWhiteSpace(d.Caption), $"{name}: drawing '{d.Caption}' empty");
            foreach (DrawItem it in d.Items)
            {
                double[] v = it switch
                {
                    DrawPolyline p => p.Points.SelectMany(q => new[] { q.X, q.Y }).ToArray(),
                    DrawCircle c => [c.X, c.Y, c.DiameterM],
                    DrawDimension m => [m.From.X, m.From.Y, m.To.X, m.To.Y, m.OffsetM],
                    DrawAngle a => [a.Vertex.X, a.Vertex.Y, a.P1.X, a.P1.Y, a.P2.X, a.P2.Y, a.RadiusM],
                    DrawText t => [t.X, t.Y],
                    DrawRadius r => [r.Centre.X, r.Centre.Y, r.RadiusM, r.AngleDeg],
                    _ => [],
                };
                Check.That(v.All(double.IsFinite), $"{name}: drawing '{d.Caption}' has a non-finite coordinate");
            }
        }
        Check.That(ds.Any(d => d.Items.OfType<DrawDimension>().Any()), $"{name}: dimensioned drawing");
        if (vcut) Check.That(ds.Any(d => d.Items.OfType<DrawAngle>().Any()), $"{name}: V-cut plan drawing has the apex angle");
        else Check.That(ds.Any(d => d.Items.OfType<DrawCircle>().Any(c => !c.Filled)) && ds.Any(d => d.Items.OfType<DrawCircle>().Any(c => c.Filled)), $"{name}: cut detail shows relief (open) and charged (filled) holes");
    }

    private static void ChainAndRock(string name, BlastDesign design, CalcNoteDocument doc)
    {
        Check.That(doc.Sections.Any(s => s.Title.StartsWith("Rock mass", StringComparison.Ordinal)), $"{name}: rock section");
        CalcTable? re = AllBlocks(doc).OfType<CalcTable>().FirstOrDefault(t => t.Caption.StartsWith("Rock input", StringComparison.Ordinal));
        Check.That(re is not null && re.Rows.Count >= 6, $"{name}: rock input to design effect table");
        if (re is not null)
            Check.That(re.Rows.Any(r => string.Join(" ", r).Contains("not used", StringComparison.OrdinalIgnoreCase) || string.Join(" ", r).Contains("Not entered", StringComparison.OrdinalIgnoreCase)), $"{name}: rock table states unused inputs");
        Check.That(doc.Sections.Any(s => s.Title.StartsWith("Charging", StringComparison.Ordinal)), $"{name}: charging section");
        Check.That(doc.Sections.Any(s => s.Title.StartsWith("Firing", StringComparison.Ordinal)), $"{name}: firing section");
        Check.That(AllBlocks(doc).OfType<CalcTable>().Any(t => t.Caption.Contains("charge", StringComparison.OrdinalIgnoreCase) && t.Caption.Contains("hole", StringComparison.OrdinalIgnoreCase)), $"{name}: per-group charge table");
        Check.That(Steps(doc).All(s => s.Note.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 30), $"{name}: step notes stay short");
    }

    private static void FoliatedCase()
    {
        DesignInput inp = new() { BlastDesignMethod = BlastDesignMethod.NTNU, AzimuthDegrees = 90, DominantDipDirectionDeg = 100, DominantDipAngleDeg = 70 };
        BlastDesign d = DesignEngine.Calculate(inp);
        CalcNoteDocument doc = CalcNoteBuilder.Build(d);
        Check.That(Steps(doc).Any(s => Norm(s.Symbol) == "\\psi"), "foliated: strike step present");
        Check.That(Steps(doc).Any(s => Norm(s.Symbol) == "\\gamma"), "foliated: strike-to-drive angle step present");
        Traceability("foliated", d, doc);
    }

    private static CalcChart? Fig(CalcNoteDocument doc, string captionFragment, bool _ = false) =>
        AllBlocks(doc).OfType<CalcChart>().FirstOrDefault(c => c.Caption.Contains(captionFragment, StringComparison.OrdinalIgnoreCase));

    private static (double X0, double X1, double Y0, double Y1) Extent(CalcChart ch)
    {
        double[] xs = ch.Series.SelectMany(s => s.Points).Select(p => p.X).ToArray();
        double[] ys = ch.Series.SelectMany(s => s.Points).Select(p => p.Y).ToArray();
        return (xs.Min(), xs.Max(), ys.Min(), ys.Max());
    }

    /// <summary>The thesis-style design figures: each is present, sourced, and its design markers lie inside the plotted curve extent.</summary>
    private static void DesignFigures(string name, BlastDesign design, CalcNoteDocument doc)
    {
        bool vcut = design.MethodModel == MethodModel.SwedishLangefors;
        if (!vcut && name == "NTNU default")
        {
            foreach (string frag in new[] { "large-hole area", "Cut burden V against", "Necessary number of holes", "Drilling k_bl", "Necessary charging", "Charging k_bl,c" })
            {
                CalcChart? ch = Fig(doc, frag, true);
                Check.That(ch is not null, $"{name}: figure '{frag}' present");
                if (ch is null) continue;
                Check.That(!string.IsNullOrWhiteSpace(ch.Source) && ch.Source.StartsWith("NTNU 2A-05 (2006)", StringComparison.Ordinal), $"{name}: figure '{frag}' source: '{ch.Source}'");
                Check.That(ch.Series.Count >= 1 && (ch.Markers?.Count ?? 0) >= 1, $"{name}: figure '{frag}' has curves and a design marker");
                (double x0, double x1, double y0, double y1) = Extent(ch);
                foreach (ChartMarker m in ch.Markers!)
                {
                    Check.That(double.IsFinite(m.X) && double.IsFinite(m.Y), $"{name}: figure '{frag}' marker finite");
                    if (frag.Contains("Cut burden", StringComparison.Ordinal)) continue;
                    Check.That(m.X >= x0 - 1e-9 && m.X <= x1 + 1e-9, $"{name}: figure '{frag}' marker x {m.X} outside [{x0}, {x1}]");
                }
            }
            CalcChart f37 = Fig(doc, "large-hole area", true)!;
            double req = design.MethodTrace.First(t => t.Item.StartsWith("Required relief-hole area (Fig. 3.7)", StringComparison.Ordinal)).Value;
            Check.That(Math.Abs(f37.Markers![0].Y - req) < 1e-9, $"{name}: Fig. 3.7 marker is the traced A_req");
            Check.That(AllBlocks(doc).OfType<CalcTable>().Any(t => t.Caption.StartsWith("Zare & Bruland (2006) Table 2", StringComparison.Ordinal)), $"{name}: Table 3.2/3.3 reproduction");
            CalcSection cut = doc.Sections.First(s => s.Title.StartsWith("Cut design", StringComparison.Ordinal));
            Check.That(Flatten(cut.Blocks).Contains(f37), $"{name}: Fig. 3.7 is inline in the cut design section");
            Check.That(AllBlocks(doc).OfType<CalcFacePlot>().Count() >= 1, $"{name}: face plot present");
        }
        if (vcut && name == "Swedish default")
        {
            CalcChart? lang = Fig(doc, "Langefors burden B and spacing S", true);
            Check.That(lang is not null && !string.IsNullOrWhiteSpace(lang.Source) && (lang.Markers?.Count ?? 0) >= 1, $"{name}: Langefors figure with source and marker");
            if (lang is not null)
            {
                ChartMarker m = lang.Markers![0];
                ChartPoint[] pts = lang.Series[0].Points.ToArray();
                double y = pts.Zip(pts.Skip(1), (a, b) => (a, b)).Where(p => m.X >= p.a.X && m.X <= p.b.X).Select(p => p.a.Y + (m.X - p.a.X) / (p.b.X - p.a.X) * (p.b.Y - p.a.Y)).DefaultIfEmpty(double.NaN).First();
                Check.That(double.IsFinite(y) && Math.Abs(y - m.Y) <= 0.25 * m.Y, $"{name}: Langefors design point {m.Y} vs curve {y}");
            }
        }
        if (!vcut) Check.That(Fig(doc, "Langefors burden B and spacing S", true) is null, $"{name}: no V-cut figures in an NTNU note");
        if (vcut) Check.That(Fig(doc, "large-hole area", true) is null && Fig(doc, "Necessary charging", true) is null, $"{name}: no NTNU figures in a V-cut note");
    }

    /// <summary>Publication hygiene: no truncation marks, no internal identifiers, no sentinel values, units and symbols in markup form.</summary>
    private static void CleanText(string name, CalcNoteDocument doc)
    {
        System.Text.RegularExpressions.Regex internalId = new(@"ENG-\d|W\d{3}|FABLE|AGENTS|input\.|ChargeKg");
        List<(string Where, string Text)> texts = [];
        foreach (CalcBlock b in AllBlocks(doc))
        {
            switch (b)
            {
                case CalcStep s:
                    texts.Add((s.Title, s.Note)); texts.Add((s.Title, s.Source)); if (s.Check is { } ck) texts.Add((s.Title, ck.Text));
                    Check.That(!s.Unit.Contains("m2", StringComparison.Ordinal) && !s.Unit.Contains("kg/sm3", StringComparison.Ordinal), $"{name}: step '{s.Title}' unit in plain form: {s.Unit}");
                    Check.That(!s.Expression.Contains(">=", StringComparison.Ordinal) && !s.Substituted.Contains("+-", StringComparison.Ordinal), $"{name}: step '{s.Title}' plain operators in markup");
                    if (s.Symbol == "R_{1}" || s.Title.Contains("R1", StringComparison.Ordinal))
                        Check.That(s.ResultText != "99", $"{name}: sentinel 99 shown as a result");
                    break;
                case CalcParagraph p: texts.Add(("paragraph", p.Text)); break;
                case CalcChart ch: texts.Add((ch.Caption, ch.Caption)); texts.Add((ch.Caption, ch.Source)); break;
            }
        }
        foreach (CalcInput i in AllBlocks(doc).OfType<CalcInputGroup>().SelectMany(g => g.Inputs))
            texts.Add((i.Description, i.Source));
        foreach ((string where, string text) in texts)
        {
            Check.That(!text.Contains("...", StringComparison.Ordinal), $"{name}: truncation mark in '{where}': {text}");
            Check.That(!internalId.IsMatch(text), $"{name}: internal identifier in '{where}': {text}");
        }
        // the Warnings table legitimately prints warning codes; every other table must be free of internal identifiers
        foreach (CalcTable t in AllBlocks(doc).OfType<CalcTable>().Where(t => !t.Caption.StartsWith("Warnings", StringComparison.Ordinal)))
            foreach (IReadOnlyList<string> r in t.Rows)
                Check.That(!internalId.IsMatch(string.Join(" | ", r)) , $"{name}: internal identifier in table '{t.Caption}': {string.Join(" | ", r)}");
    }

    private static IEnumerable<(string, BlastDesign)> Designs()
    {
        DesignInput ntnu = new() { BlastDesignMethod = BlastDesignMethod.NTNU };
        yield return ("NTNU default", DesignEngine.Calculate(ntnu));
        DesignInput swedish = new() { BlastDesignMethod = BlastDesignMethod.LangeforsKihlstrom };
        yield return ("Swedish default", DesignEngine.Calculate(swedish));
        yield return ("Compact wedge", DesignEngine.Calculate(TestInputs.Compact(CutMethod.Wedge)));
        yield return ("Compact parallel", DesignEngine.Calculate(TestInputs.Compact(CutMethod.BurnParallel)));
    }

    // ---- model walkers -------------------------------------------------------------------------------------------

    private static IEnumerable<CalcBlock> Flatten(IEnumerable<CalcBlock> blocks)
    {
        foreach (CalcBlock b in blocks)
        {
            yield return b;
            if (b is CalcRow row)
                foreach (CalcBlock inner in Flatten(row.Items)) yield return inner;
        }
    }

    private static IEnumerable<CalcBlock> AllBlocks(CalcNoteDocument doc) => Flatten(doc.Sections.SelectMany(s => s.Blocks));
    private static IEnumerable<CalcStep> Steps(CalcNoteDocument doc) => AllBlocks(doc).OfType<CalcStep>();
    private static CalcTable? Table(CalcNoteDocument doc, string caption) => AllBlocks(doc).OfType<CalcTable>().FirstOrDefault(t => t.Caption == caption);

    // ---- checks --------------------------------------------------------------------------------------------------

    private static void HeaderAndStamp(string name, BlastDesign design, CalcNoteDocument doc)
    {
        Check.That(doc.Title == $"{Branding.ProductName} Blast Design Calculation Note", $"{name}: title");
        Check.That(!string.IsNullOrWhiteSpace(doc.Subtitle) && !doc.Subtitle.Contains("validity", StringComparison.OrdinalIgnoreCase), $"{name}: subtitle names the method");
        Check.That(doc.Watermark == OutputStamp.Watermark(design), $"{name}: watermark comes from OutputStamp");
        Check.That(doc.FooterLines.SequenceEqual(OutputStamp.Lines(design)), $"{name}: footer lines come from OutputStamp");
        Check.That(doc.TitleBlock.Any(k => k.Key == "Project" && k.Value == design.Input.ProjectName), $"{name}: title block has the project");
        Check.That(doc.TitleBlock.Any(k => k.Key.StartsWith("Design status", StringComparison.Ordinal)), $"{name}: title block has the status");
        Check.That(AllBlocks(doc).OfType<CalcTable>().Any(t => t.Caption.StartsWith("Summary results", StringComparison.Ordinal)), $"{name}: summary results table");
    }

    private static void NoFailedBlocks(string name, CalcNoteDocument doc)
    {
        foreach (CalcParagraph p in AllBlocks(doc).OfType<CalcParagraph>())
            Check.That(!p.Text.Contains(CalcNoteBuilder.FailureMarker, StringComparison.Ordinal), $"{name}: a block failed: {p.Text}");
    }

    private static void SectionsPresent(string name, BlastDesign design, CalcNoteDocument doc)
    {
        Check.That(doc.Sections.Count >= 9, $"{name}: sections");
        Check.That(Steps(doc).Count() >= 15, $"{name}: at least 15 worked steps, got {Steps(doc).Count()}");
        Check.That(AllBlocks(doc).OfType<CalcInputGroup>().Count() >= 5, $"{name}: five input groups");
        Check.That(AllBlocks(doc).OfType<CalcChart>().Count() >= 4, $"{name}: at least four charts, got {AllBlocks(doc).OfType<CalcChart>().Count()}");
        Check.That(AllBlocks(doc).OfType<CalcFacePlot>().Any(), $"{name}: face plot");
        foreach (string caption in new[] { "Engineering blast parameter schedule", "Hole group summary", "Charge combinations", "Firing delay review",
                     "Field material and approval record", "Drillhole schedule", "Warnings and checks", "Formula trace (design audit)" })
            Check.That(Table(doc, caption) is not null, $"{name}: table '{caption}'");
        CalcTable sched = Table(doc, "Engineering blast parameter schedule")!;
        Check.That(sched.TotalRow && sched.Rows[^1][1] == "TOTAL", $"{name}: schedule has a total row");
        bool vcut = design.MethodModel == MethodModel.SwedishLangefors;
        Check.That(Steps(doc).Any(s => s.Title.Contains(vcut ? "V hole length" : "Equivalent relief-hole diameter", StringComparison.Ordinal)), $"{name}: method-specific cut step");
    }

    private static void EveryHoleInSchedule(string name, BlastDesign design, CalcNoteDocument doc)
    {
        CalcTable t = Table(doc, "Drillhole schedule")!;
        Check.That(t.Rows.Count == design.Pattern.Holes.Count, $"{name}: schedule rows {t.Rows.Count} vs holes {design.Pattern.Holes.Count}");
        foreach (BlastHole h in design.Pattern.Holes)
        {
            bool found = t.Rows.Any(r => string.Join(" | ", r).Contains(h.HoleId, StringComparison.Ordinal));
            Check.That(found, $"{name}: hole {h.HoleId} {h.Group} missing from the drillhole schedule");
        }
        foreach (IReadOnlyList<string> r in t.Rows) Check.That(r.Count == t.Header.Count, $"{name}: drillhole row width");
    }

    private static void EveryTraceEntryInAppendix(string name, BlastDesign design, CalcNoteDocument doc)
    {
        CalcTable t = Table(doc, "Formula trace (design audit)")!;
        Check.That(t.Rows.Count == design.MethodTrace.Count, $"{name}: appendix rows {t.Rows.Count} vs trace {design.MethodTrace.Count}");
        for (int i = 0; i < design.MethodTrace.Count; i++)
        {
            DesignTraceEntry e = design.MethodTrace[i];
            IReadOnlyList<string> row = t.Rows[i];
            Check.That(row[1] == e.Item.Trim() && row[3] == e.Unit && row[4] == CalcNoteBuilder.AppendixFormula(e), $"{name}: appendix row {i + 1} does not carry '{e.Item}'");
            Check.That(double.Parse(row[2], CultureInfo.InvariantCulture) is var v && Math.Abs(v - e.Value) <= 5e-6 * Math.Max(1, Math.Abs(e.Value)), $"{name}: appendix value of '{e.Item}'");
        }
    }

    private static void StepsHaveSources(string name, CalcNoteDocument doc)
    {
        foreach (CalcStep s in Steps(doc))
        {
            Check.That(!string.IsNullOrWhiteSpace(s.Source), $"{name}: step '{s.Title}' has no source");
            Check.That(!string.IsNullOrWhiteSpace(s.ResultText) && s.ResultText != "-" && !s.ResultText.Contains("NaN", StringComparison.Ordinal), $"{name}: step '{s.Title}' has no result");
            Check.That(!string.IsNullOrWhiteSpace(s.Symbol), $"{name}: step '{s.Title}' has no symbol");
            Check.That(Balanced(s.Expression) && Balanced(s.Substituted) && Balanced(s.Symbol), $"{name}: step '{s.Title}' has unbalanced braces in its markup");
        }
        foreach (CalcInput i in AllBlocks(doc).OfType<CalcInputGroup>().SelectMany(g => g.Inputs))
        {
            Check.That(!string.IsNullOrWhiteSpace(i.Source) && !string.IsNullOrWhiteSpace(i.Symbol), $"{name}: input '{i.Description}' lacks source or symbol");
            Check.That(Balanced(i.Symbol) && Balanced(i.Unit), $"{name}: input '{i.Description}' has unbalanced markup");
        }
    }

    private static bool Balanced(string s)
    {
        int depth = 0;
        foreach (char ch in s)
        {
            if (ch == '{') depth++;
            else if (ch == '}' && --depth < 0) return false;
        }
        return depth == 0;
    }

    private static void ChartsAreFinite(string name, CalcNoteDocument doc)
    {
        foreach (CalcChart ch in AllBlocks(doc).OfType<CalcChart>())
        {
            Check.That(ch.Series.Count > 0, $"{name}: chart '{ch.Caption}' has no series");
            foreach (ChartSeries s in ch.Series)
            {
                Check.That(s.Points.Count > 0, $"{name}: chart '{ch.Caption}' series '{s.Name}' is empty");
                foreach (ChartPoint p in s.Points)
                {
                    Check.That(double.IsFinite(p.X) && double.IsFinite(p.Y), $"{name}: chart '{ch.Caption}' has a non-finite point");
                    if (ch.LogX) Check.That(p.X > 0, $"{name}: chart '{ch.Caption}' has x <= 0 on a log axis");
                    if (ch.LogY) Check.That(p.Y > 0, $"{name}: chart '{ch.Caption}' has y <= 0 on a log axis");
                }
                if (s.PointColors is not null) Check.That(s.PointColors.Count == s.Points.Count, $"{name}: chart '{ch.Caption}' colour count");
                if (ch.Categories is not null && s.Style == SeriesStyle.Bars)
                    Check.That(s.Points.Count == ch.Categories.Count, $"{name}: chart '{ch.Caption}' category count");
            }
            foreach (ChartRefLine r in ch.RefLines ?? []) Check.That(double.IsFinite(r.Value), $"{name}: chart '{ch.Caption}' ref line");
            foreach (ChartMarker m in ch.Markers ?? []) Check.That(double.IsFinite(m.X) && double.IsFinite(m.Y), $"{name}: chart '{ch.Caption}' marker");
        }
        foreach (CalcFacePlot fp in AllBlocks(doc).OfType<CalcFacePlot>())
        {
            Check.That(fp.Profile.Count >= 4 && fp.Holes.Count > 0, $"{name}: face plot content");
            Check.That(fp.Holes.All(h => double.IsFinite(h.X) && double.IsFinite(h.Y) && h.DiameterMm > 0), $"{name}: face plot holes");
        }
    }

    private static void DoedIsLabelled(string name, BlastDesign design, CalcNoteDocument doc)
    {
        const string Label = "reference only";
        CalcTable t = Table(doc, "Formula trace (design audit)")!;
        int doed = 0;
        for (int i = 0; i < design.MethodTrace.Count; i++)
        {
            DesignTraceEntry e = design.MethodTrace[i];
            if (e.Source.Contains("DoED", StringComparison.OrdinalIgnoreCase) || e.Item.Contains("DoED", StringComparison.OrdinalIgnoreCase))
            {
                doed++;
                Check.That(t.Rows[i][5].Contains(Label, StringComparison.OrdinalIgnoreCase), $"{name}: DoED trace row '{e.Item}' is not labelled reference only");
            }
        }
        Check.That(doed > 0, $"{name}: expected DoED-sourced trace rows to exist");
        foreach (CalcStep s in Steps(doc).Where(s => s.Source.Contains("DoED", StringComparison.OrdinalIgnoreCase)))
            Check.That(s.Source.Contains(Label, StringComparison.OrdinalIgnoreCase), $"{name}: step '{s.Title}' cites DoED without the reference-only label");
        foreach (CalcInput i in AllBlocks(doc).OfType<CalcInputGroup>().SelectMany(g => g.Inputs).Where(i => i.Source.Contains("DoED", StringComparison.OrdinalIgnoreCase)))
            Check.That(i.Source.Contains(Label, StringComparison.OrdinalIgnoreCase), $"{name}: input '{i.Description}' cites DoED without the label");
        foreach (CalcStep s in Steps(doc).Where(s => s.Title.Contains("DoED", StringComparison.OrdinalIgnoreCase)))
            Check.That(s.Title.Contains(Label, StringComparison.OrdinalIgnoreCase) && s.Note.Contains("not the design basis", StringComparison.OrdinalIgnoreCase), $"{name}: DoED step '{s.Title}' must say reference only and not the design basis");
    }

    private static double ResultOf(CalcNoteDocument doc, string titleFragment)
    {
        CalcStep? s = Steps(doc).FirstOrDefault(x => x.Title.Contains(titleFragment, StringComparison.OrdinalIgnoreCase));
        Check.That(s is not null, $"step '{titleFragment}' not found");
        return double.Parse(s!.ResultText, CultureInfo.InvariantCulture);
    }

    private static void KeyStepsMatchEngine(string name, BlastDesign design, CalcNoteDocument doc)
    {
        double q = ResultOf(doc, "Specific charge");
        Check.That(Math.Abs(q - design.SpecificCharge) <= 0.0005 * Math.Max(1, design.SpecificCharge), $"{name}: specific charge step {q} vs engine {design.SpecificCharge}");
        CalcStep qs = Steps(doc).First(x => x.Title == "Specific charge");
        Check.That(qs.Substituted.Length > 0 && qs.Expression.Contains("\\frac{Q_{tot}}{A", StringComparison.Ordinal), $"{name}: specific charge step shows its substitution");

        double qa = DesignEngine.MaxChargePerDelayForPpvLimit(design.Input);
        if (qa > 0)
        {
            double got = ResultOf(doc, "Allowable charge per delay");
            Check.That(Math.Abs(got - qa) <= 0.0005 * qa + 0.05, $"{name}: Q_allow step {got} vs engine {qa}");
            double hand = design.Input.VibrationDistance * design.Input.VibrationDistance * Math.Pow(design.Input.PpvLimit / design.Input.PpvSiteConstantK, 2.0 / design.Input.PpvAttenuationAlpha);
            Check.That(Math.Abs(got - hand) <= 0.001 * hand + 0.05, $"{name}: Q_allow substitution reproduces the result");
        }
        if (design.PpvEstimate > 0)
            Check.That(Math.Abs(ResultOf(doc, "Predicted peak particle velocity") - design.PpvEstimate) <= 0.006, $"{name}: PPV step");

        DesignTraceEntry? d2 = design.MethodTrace.FirstOrDefault(t => t.Item.StartsWith("Equivalent empty-hole diameter D2", StringComparison.Ordinal));
        if (d2 is not null && design.MethodModel != MethodModel.SwedishLangefors)
        {
            double got = ResultOf(doc, "Equivalent relief-hole diameter");
            Check.That(Math.Abs(got - d2.Value) <= 0.001, $"{name}: D2 step {got} vs trace {d2.Value}");
            int n = design.Pattern.Holes.Count(h => h.IsEmpty);
            double dg = design.Pattern.Holes.Where(h => h.IsEmpty).Average(h => h.Diameter) / 1000.0;
            Check.That(Math.Abs(dg * Math.Sqrt(n) - got) <= 0.002, $"{name}: D2 = d2 sqrt(n) reproduces ({dg * Math.Sqrt(n)} vs {got})");
        }
        DesignTraceEntry? adv = design.MethodTrace.FirstOrDefault(t => t.Item.StartsWith("Expected advance I (apex-limited)", StringComparison.Ordinal))
            ?? design.MethodTrace.FirstOrDefault(t => t.Item.StartsWith("Expected advance I", StringComparison.Ordinal) && !t.Item.Contains("cross-check", StringComparison.Ordinal));
        if (adv is not null)
            Check.That(Math.Abs(ResultOf(doc, "Expected advance (pull)") - adv.Value) <= 0.005, $"{name}: advance step");
    }
}
