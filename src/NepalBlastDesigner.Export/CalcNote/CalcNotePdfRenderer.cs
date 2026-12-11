using System.Globalization;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Export.CalcNote;

/// <summary>Draws a <see cref="CalcNoteDocument"/> as an A4 PDF (hand-written PDF 1.4, standard 14 fonts, no packages).
/// Style: classical publication / Mathcad sheet - black ink on white, Times, thin ruled tables, no colour.</summary>
public static class CalcNotePdfRenderer
{
    /// <summary>Renders the note; <paramref name="theme"/> is the ggplot2 look of the charts (default theme_grey).</summary>
    public static byte[] Render(CalcNoteDocument doc, CalcChartTheme theme = CalcChartTheme.Bw)
    {
        ArgumentNullException.ThrowIfNull(doc);
        return new NoteLayout(doc, theme).Run();
    }

    private sealed class Piece
    {
        public double Height;
        public double Gap = 8;
        public bool KeepNext;
        public Action<PdfContent, double, double> Draw = static (_, _, _) => { };
        public Func<double, Piece?>? Squeeze;   // given the available height, a shrunk copy (charts), or null
        public object? Group;
        public bool GroupStart;
        public Piece? GroupHeader;
    }

    internal const string K = "#000000", Grey = "#4D4D4D", FootGrey = "#595959", GridGrey = "#999999", HeadFill = "#EBEBEB";

    /// <summary>Unit text in Times (italic like Mathcad, or upright): ^2 / ^{-1} become superscripts, _x subscripts.</summary>
    internal sealed class UnitBox : MathBox
    {
        private static string Prep(string u) => RichText.Normalize(u);
        private readonly List<(string T, int Pos)> _runs = [];
        private readonly PdfFont _font; private readonly double _size;
        public UnitBox(string unit, double size, bool italic)
        {
            unit = Prep(unit);
            _font = italic ? PdfFont.TimesItalic : PdfFont.TimesRoman; _size = size;
            int i = 0; string cur = "";
            void Flush() { if (cur.Length > 0) { _runs.Add((cur, 0)); cur = ""; } }
            while (i < unit.Length)
            {
                char ch = unit[i];
                if (ch is '^' or '_' && i + 1 < unit.Length)
                {
                    Flush();
                    int pos = ch == '^' ? 1 : -1; i++;
                    string t;
                    if (unit[i] == '{') { int e = unit.IndexOf('}', i); if (e < 0) e = unit.Length - 1; t = unit.Substring(i + 1, e - i - 1); i = e + 1; }
                    else { int s = i; while (i < unit.Length && (char.IsDigit(unit[i]) || unit[i] == '-' && i == s)) i++; if (i == s) i++; t = unit.Substring(s, i - s); }
                    _runs.Add((t, pos));
                }
                else { cur += ch; i++; }
            }
            Flush();
            foreach (var (t, p) in _runs) Width += PdfFontMetrics.Width(_font, t, p == 0 ? size : size * 0.7);
            Ascent = (_runs.Any(r => r.Pos > 0) ? 0.95 : 0.70) * size; Descent = 0.21 * size;
        }
        public override void Draw(PdfContent c, double x, double y)
        {
            foreach (var (t, p) in _runs)
            {
                double sz = p == 0 ? _size : _size * 0.7;
                c.TextRich(x, y, _font, sz, K, t, p > 0 ? _size * 0.38 : p < 0 ? -_size * 0.18 : 0);
                x += PdfFontMetrics.Width(_font, t, sz);
            }
        }
    }

    internal static MathBox Unit(string? unit, double size, bool italic)
    {
        if (string.IsNullOrWhiteSpace(unit) || unit.Trim() is "-" or "—" or "–") return MathLayout.Plain("", size, K);
        return unit.Contains('\\') ? MathLayout.Parse(unit, size, K, true) : new UnitBox(unit, size, italic);
    }

    private static MathBox ValueBox(string text, double size, bool bold = false)
        => MathLayout.LooksNumeric(text) ? MathLayout.Parse(text, size, K, true, bold) : MathLayout.Plain(text, size, K, bold);

    private static string Truncate(string s, PdfFont f, double size, double width)
    {
        if (PdfFontMetrics.Width(f, s, size) <= width) return s;
        while (s.Length > 1 && PdfFontMetrics.Width(f, s + "...", size) > width) s = s[..^1];
        return s + "...";
    }

    private static bool PlainMarkup(string s) => s.Length > 0 && !s.Any(ch => ch is '\\' or '{' or '}' or '^' or '_');

    private sealed class NoteLayout
    {
        private const double Margin = 51, PageW = PdfContent.PageW, PageH = PdfContent.PageH;
        private const double ContentW = PageW - 2 * Margin;
        private const double FootSize = 6.5, FootLead = 7.6, HeadBottom = 56;

        private readonly CalcNoteDocument _doc;
        private readonly List<PdfContent> _pages = [];
        private readonly double _bottom, _footRule;
        private readonly List<string> _refs = [];
        private readonly Dictionary<string, int> _refIdx = new(StringComparer.OrdinalIgnoreCase);
        private PdfContent _c = new();
        private double _y, _top;
        private int _table, _figure;
        private object? _lastGroup;
        private bool _freshPage;
        // equation numbering and the symbol table (symbol -> "(s.k)" or input)
        private readonly Dictionary<CalcStep, string> _eqNo = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<CalcStep, (List<string> Inputs, List<string> Eqs)> _uses = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<string, string> _symEq = new(StringComparer.Ordinal);      // normalised symbol -> last equation number
        private readonly HashSet<string> _inputSyms = new(StringComparer.Ordinal);

        internal static string NormSym(string? s) => new string((s ?? "").Where(ch => ch is not (' ' or '{' or '}')).ToArray());

        private static IEnumerable<CalcBlock> Flat(IEnumerable<CalcBlock> blocks)
        {
            foreach (CalcBlock b in blocks)
                if (b is CalcRow r) { foreach (CalcBlock i in Flat(r.Items)) yield return i; }
                else yield return b;
        }

        private void Number()
        {
            int si = 0;
            foreach (CalcSection sec in _doc.Sections ?? [])
            {
                si++;
                string sn = string.IsNullOrWhiteSpace(sec.Number) ? si.ToString(CultureInfo.InvariantCulture) : sec.Number.Trim();
                int k = 0;
                foreach (CalcBlock b in Flat(sec.Blocks ?? []))
                {
                    if (b is CalcInputGroup g) { foreach (CalcInput i in g.Inputs) _inputSyms.Add(NormSym(i.Symbol)); }
                    else if (b is CalcStep st)
                    {
                        string no = $"({sn}.{++k})";
                        _eqNo[st] = no;
                        List<string> ins = [], eqs = [];
                        foreach (string u in (st.Uses ?? []).Select(x => x?.Trim() ?? "").Where(x => x.Length > 0).Distinct())
                        {
                            string key = NormSym(u);
                            if (key == NormSym(st.Symbol)) continue;
                            if (_symEq.TryGetValue(key, out string? e)) { if (!eqs.Contains(e)) eqs.Add(e); }
                            else ins.Add(u);
                        }
                        _uses[st] = (ins, eqs);
                        if (!string.IsNullOrWhiteSpace(st.Symbol)) _symEq[NormSym(st.Symbol)] = no;
                    }
                }
            }
            // symbols used before their definition (rare) are resolved against the final table
            foreach (var (st, (ins, eqs)) in _uses.ToList())
                foreach (string u in ins.ToList())
                    if (_symEq.TryGetValue(NormSym(u), out string? e) && !_inputSyms.Contains(NormSym(u))) { ins.Remove(u); if (!eqs.Contains(e)) eqs.Add(e); }
        }

        private readonly CalcChartTheme _theme;

        public NoteLayout(CalcNoteDocument doc, CalcChartTheme theme)
        {
            _doc = doc;
            _theme = theme;
            _footRule = PageH - 46;
            _bottom = _footRule - 10;
        }

        // ---------------------------------------------------------------- numbered references
        private static List<string> SplitSources(string? src)
        {
            string t = System.Text.RegularExpressions.Regex.Replace((src ?? "").Trim(), @"\s+", " ");
            if (t.Length == 0 || t.Equals("Input", StringComparison.OrdinalIgnoreCase)) return [];
            string[] parts = t.Split("; ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return parts.Length > 1 && parts.All(x => x.Length >= 4) ? [.. parts] : [t];
        }

        /// <summary>"[3]" or "[3, 4]" for a source string; registers new sources in order of first appearance. "" for none / Input.</summary>
        private string Tag(string? src)
        {
            List<int> ids = [];
            foreach (string part in SplitSources(src))
            {
                string key = part.TrimEnd('.', ' ');
                if (!_refIdx.TryGetValue(key, out int n)) { _refs.Add(part); n = _refs.Count; _refIdx[key] = n; }
                ids.Add(n);
            }
            return ids.Count == 0 ? "" : "[" + string.Join(", ", ids.Distinct()) + "]";
        }

        private void Collect(CalcBlock b)
        {
            switch (b)
            {
                case CalcInputGroup g: foreach (CalcInput i in g.Inputs) Tag(i.Source); break;
                case CalcStep st: Tag(st.Source); break;
                case CalcChart ch: Tag(ch.Source); break;
                case CalcDrawing dr: Tag(dr.Source); break;
                case CalcRow r: foreach (CalcBlock it in r.Items) Collect(it); break;
            }
        }

        private List<Piece> ReferencePieces()
        {
            List<Piece> list = [HeadingPiece(new CalcSection("", "References", []))];
            const double fs = 8.5, lead = 10.4;
            double ind = PdfFontMetrics.Width(PdfFont.TimesRoman, "[" + _refs.Count.ToString(CultureInfo.InvariantCulture) + "]", fs) + 6;
            for (int i = 0; i < _refs.Count; i++)
            {
                string tag = "[" + (i + 1).ToString(CultureInfo.InvariantCulture) + "]";
                List<string> lines = PdfText.Wrap(_refs[i], PdfFont.TimesRoman, fs, ContentW - ind);
                list.Add(new Piece
                {
                    Height = lines.Count * lead, Gap = i == 0 ? 8 : 2.5, KeepNext = i == 0,
                    Draw = (c, x, y) =>
                    {
                        c.TextRich(x, y + fs, PdfFont.TimesRoman, fs, K, tag);
                        for (int l = 0; l < lines.Count; l++) c.TextRich(x + ind, y + fs + l * lead, PdfFont.TimesRoman, fs, K, lines[l]);
                    }
                });
            }
            return list;
        }

        private string Tb(string key, string fallback = "")
            => (_doc.TitleBlock ?? []).FirstOrDefault(k => string.Equals(k.Key, key, StringComparison.OrdinalIgnoreCase))?.Value is { Length: > 0 } v ? v : fallback;

        private bool AtTop => _y <= _top + 0.5;

        private void NewPage()
        {
            _c = new PdfContent();
            _pages.Add(_c);
            DrawWatermark(_c);
            _top = HeadBottom;
            _y = _top;
            _freshPage = true;
        }

        private void DrawWatermark(PdfContent c)
        {
            string wm = _doc.Watermark ?? "";
            if (wm.Length == 0) return;
            double size = wm.Length > 6 ? 84 : 130;
            double half = PdfFontMetrics.Width(PdfFont.HelveticaBold, wm, size) / 2, k = Math.Cos(Math.PI / 4);
            c.TextRich(PageW / 2 - half * k, PageH / 2 + half * k, PdfFont.HelveticaBold, size, "#EDEDED", wm, 0, 45);
        }

        public byte[] Run()
        {
            foreach (CalcSection cs in _doc.Sections ?? []) foreach (CalcBlock cb in cs.Blocks ?? []) Collect(cb);
            Number();
            NewPage();
            DrawTitlePage();
            foreach (CalcSection s in _doc.Sections ?? [])
            {
                if (s.StartOnNewPage && !AtTop) NewPage();
                List<Piece> all = [HeadingPiece(s)];
                foreach (CalcBlock b in s.Blocks ?? [])
                    all.AddRange(SafeBuild(b, ContentW));
                Place(all);
            }
            if (_refs.Count > 0) Place(ReferencePieces());
            Decorate();
            return PdfPageWriter.Assemble(_pages, _doc.Title ?? "Calculation note");
        }

        private void Place(List<Piece> pieces)
        {
            int i = 0;
            while (i < pieces.Count)
            {
                int k = i;
                while (k < pieces.Count - 1 && pieces[k].KeepNext) k++;
                double runH = 0;
                for (int j = i; j <= k; j++) runH += (j == i ? 0 : pieces[j].Gap) + pieces[j].Height;
                double gap = AtTop ? 0 : pieces[i].Gap;
                bool fits = _y + gap + runH <= _bottom;
                if (!fits && !AtTop && k == i && pieces[i].Squeeze is { } sq && _bottom - _y - gap >= 0.85 * pieces[i].Height && sq(_bottom - _y - gap) is { } shrunk)
                { pieces[i] = shrunk; runH = shrunk.Height; fits = true; }
                if (!fits && !AtTop && runH <= _bottom - 56) NewPage();
                if (fits || runH <= _bottom - 56)
                {
                    for (int j = i; j <= k; j++) PlaceOne(pieces[j]);
                    i = k + 1;
                }
                else { PlaceOne(pieces[i]); i++; }
            }
        }

        private void PlaceOne(Piece p)
        {
            double gap = AtTop ? 0 : p.Gap;
            if (_y + gap + p.Height > _bottom && !AtTop) { NewPage(); gap = 0; }
            if (_freshPage && p.Group is not null && !p.GroupStart && ReferenceEquals(p.Group, _lastGroup) && p.GroupHeader is { } h)
            {
                h.Draw(_c, Margin, _y);
                _y += h.Height;
            }
            _freshPage = false;
            p.Draw(_c, Margin, _y + gap);
            _y += gap + p.Height;
            _lastGroup = p.Group;
        }

        // ---------------------------------------------------------------- running header / footer
        private void Decorate()
        {
            int n = _pages.Count;
            string project = Tb("Project", "TUNDRA");
            string title = _doc.Title ?? "";
            string prep = Tb("Prepared by");
            string left = prep.Length > 0 ? "Prepared by " + prep : "TUNDRA";
            string right = Tb("Drawing / revision");
            IReadOnlyList<string> fl = _doc.FooterLines ?? [];
            string compact = string.Join(" \u00B7 ", fl.Take(Math.Max(0, fl.Count - 1)).Select(l => l.Trim()));
            string disclaimer = fl.Count > 0 ? fl[^1].Trim() : "";
            for (int i = 0; i < n; i++)
            {
                PdfContent c = _pages[i];
                c.TextRich(Margin, 34, PdfFont.TimesRoman, 9, K, Truncate(project, PdfFont.TimesRoman, 9, ContentW * 0.45));
                string r1 = Truncate(title, PdfFont.TimesRoman, 9, ContentW * 0.52);
                c.TextRich(PageW - Margin - PdfFontMetrics.Width(PdfFont.TimesRoman, r1, 9), 34, PdfFont.TimesRoman, 9, K, r1);
                c.Line(Margin, 40, PageW - Margin, 40, K, 0.5);
                c.Line(Margin, _footRule, PageW - Margin, _footRule, K, 0.5);
                double fy = _footRule + 11;
                c.TextRich(Margin, fy, PdfFont.TimesRoman, 8, K, Truncate(left, PdfFont.TimesRoman, 8, ContentW * 0.34));
                string pg = $"Page {i + 1} of {n}";
                c.TextRich((PageW - PdfFontMetrics.Width(PdfFont.TimesRoman, pg, 8)) / 2, fy, PdfFont.TimesRoman, 8, K, pg);
                if (right.Length > 0)
                {
                    string rr = Truncate(right, PdfFont.TimesRoman, 8, ContentW * 0.34);
                    c.TextRich(PageW - Margin - PdfFontMetrics.Width(PdfFont.TimesRoman, rr, 8), fy, PdfFont.TimesRoman, 8, K, rr);
                }
                if (i == 0) continue;   // page 1 carries the full stamp block under the title block
                double sy = fy + 9;
                foreach (string line in PdfText.Wrap(compact, PdfFont.TimesRoman, 6, ContentW).Take(2))
                { c.TextRich(Margin, sy, PdfFont.TimesRoman, 6, FootGrey, line); sy += 7; }
                foreach (string line in PdfText.Wrap(disclaimer, PdfFont.TimesRoman, 5.6, ContentW).Take(2))
                { c.TextRich(Margin, sy, PdfFont.TimesRoman, 5.6, FootGrey, line); sy += 6.6; }
            }
        }

        // ---------------------------------------------------------------- title page
        private void DrawTitlePage()
        {
            _y += 6;
            _c.TextRich(Margin, _y + 8, PdfFont.TimesRoman, 8, Grey, "CALCULATION NOTE");
            _y += 20;
            double size = 15;
            string title = _doc.Title ?? "";
            foreach (string line in PdfText.Wrap(title, PdfFont.TimesBold, size, ContentW).Take(2))
            { _c.TextRich(Margin, _y + size, PdfFont.TimesBold, size, K, line); _y += size * 1.2; }
            if (!string.IsNullOrWhiteSpace(_doc.Subtitle))
                foreach (string line in PdfText.Wrap(_doc.Subtitle, PdfFont.TimesItalic, 9.5, ContentW).Take(2))
                { _c.TextRich(Margin, _y + 12, PdfFont.TimesItalic, 9.5, Grey, line); _y += 12; }
            _y += 14;

            IReadOnlyList<CalcKeyValue> tb = _doc.TitleBlock ?? [];
            if (tb.Count == 0) return;
            double[] cw = [ContentW * 0.16, ContentW * 0.34, ContentW * 0.16, ContentW * 0.34];
            double[] cx = [0, cw[0], cw[0] + cw[1], cw[0] + cw[1] + cw[2], ContentW];
            const double fs = 8.5, lead = 10.2, padX = 4, padY = 2.8;
            double hh = fs + 2 * padY + 1;
            DrawHeaderRow(_c, Margin, _y, ContentW, hh, cx, ["Item", "Value", "Item", "Value"], fs, padX, padY, false);
            _y += hh;
            int rows = (tb.Count + 1) / 2;
            for (int r = 0; r < rows; r++)
            {
                List<(PdfFont F, List<string> L)> cells = [];
                for (int ci = 0; ci < 2; ci++)
                {
                    int idx = r * 2 + ci;
                    string k = idx < tb.Count ? tb[idx].Key : "", v = idx < tb.Count ? tb[idx].Value ?? "" : "";
                    cells.Add((PdfFont.TimesItalic, PdfText.Wrap(k, PdfFont.TimesItalic, fs, cw[ci * 2] - 2 * padX)));
                    cells.Add((PdfFont.TimesRoman, PdfText.Wrap(v, PdfFont.TimesRoman, fs, cw[ci * 2 + 1] - 2 * padX)));
                }
                double rh = cells.Max(x => x.L.Count) * lead + 2 * padY;
                for (int i = 0; i < 4; i++)
                    for (int l = 0; l < cells[i].L.Count; l++)
                        _c.TextRich(Margin + cx[i] + padX, _y + padY + fs * 0.85 + l * lead, cells[i].F, fs, K, cells[i].L[l]);
                DrawRowGrid(_c, Margin, _y, ContentW, rh, cx);
                _y += rh;
            }
            _y += 8;
            foreach (string fl in _doc.FooterLines ?? [])
                foreach (string line in PdfText.Wrap(fl, PdfFont.TimesRoman, 6.8, ContentW))
                { _c.TextRich(Margin, _y + 6.8, PdfFont.TimesRoman, 6.8, FootGrey, line); _y += 8.2; }
            _y += 2;
        }

        private static void DrawRowGrid(PdfContent c, double x, double y, double w, double h, double[] cx)
        {
            c.Line(x, y + h, x + w, y + h, GridGrey, 0.4);
            for (int i = 0; i < cx.Length; i++) c.Line(x + cx[i], y, x + cx[i], y + h, GridGrey, 0.4);
        }

        private static void DrawHeaderRow(PdfContent c, double x, double y, double w, double h, double[] cx, IReadOnlyList<string> names, double fs, double padX, double padY, bool rightAlignAll, ISet<int>? numeric = null)
        {
            c.Rect(x, y, w, h, HeadFill);
            c.Line(x, y, x + w, y, GridGrey, 0.4);
            for (int i = 0; i < names.Count && i + 1 < cx.Length; i++)
            {
                double tw = PdfFontMetrics.Width(PdfFont.TimesBold, names[i], fs);
                double tx = numeric is not null && numeric.Contains(i) ? x + cx[i + 1] - padX - tw : x + cx[i] + padX;
                c.TextRich(tx, y + padY + fs * 0.85, PdfFont.TimesBold, fs, K, names[i]);
            }
            DrawRowGrid(c, x, y, w, h, cx);
        }

        // ---------------------------------------------------------------- block builders
        private List<Piece> SafeBuild(CalcBlock b, double w)
        {
            try { return Build(b, w); }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IndexOutOfRangeException or FormatException or NullReferenceException or KeyNotFoundException)
            {
                return [new Piece { Height = 12, Draw = (c, x, y) => c.TextRich(x, y + 9, PdfFont.TimesItalic, 8, Grey, "[block could not be rendered]") }];
            }
        }

        private List<Piece> Build(CalcBlock b, double w) => b switch
        {
            CalcParagraph p => [ParagraphPiece(p, w)],
            CalcSubheading s => [SubheadingPiece(s)],
            CalcInputGroup g => InputGroupPieces(g, w),
            CalcStep s => [StepPiece(s, w)],
            CalcTable t => TablePieces(t, w),
            CalcSummaryTiles t => TablePieces(new CalcTable("", ["Result", "Value"],
                t.Tiles.Select(x => (IReadOnlyList<string>)[x.Label, (x.ValueText + " " + x.Unit).Trim()]).ToList(), [1], [3, 1.4], false, null, 8.5), w),
            CalcRow r => [RowPiece(r, w)],
            CalcChart ch => [ChartPiece(ch, w)],
            CalcDrawing dr => [DrawingPiece(dr, w)],
            CalcTraceMap tm => TraceMapPieces(tm, w),
            CalcFacePlot f => [FacePiece(f, w)],
            _ => []
        };

        private static Piece Collapse(List<Piece> ps)
        {
            double h = 0;
            for (int i = 0; i < ps.Count; i++) h += (i == 0 ? 0 : ps[i].Gap) + ps[i].Height;
            return new Piece
            {
                Height = h,
                Draw = (c, x, y) =>
                {
                    double yy = y;
                    for (int i = 0; i < ps.Count; i++) { if (i > 0) yy += ps[i].Gap; ps[i].Draw(c, x, yy); yy += ps[i].Height; }
                }
            };
        }

        private Piece RowPiece(CalcRow row, double w)
        {
            int n = Math.Max(1, row.Items.Count);
            const double gap = 14;
            double iw = (w - gap * (n - 1)) / n;
            List<Piece> items = row.Items.Select(it => Collapse(SafeBuild(it, iw))).ToList();
            return new Piece
            {
                Height = items.Count == 0 ? 0 : items.Max(p => p.Height),
                Draw = (c, x, y) => { for (int i = 0; i < items.Count; i++) items[i].Draw(c, x + i * (iw + gap), y); }
            };
        }

        private Piece HeadingPiece(CalcSection s) => new()
        {
            Height = 15, Gap = 16, KeepNext = true,
            Draw = (c, x, y) =>
            {
                string num = string.IsNullOrEmpty(s.Number) ? "" : s.Number + ".  ";
                double nw = PdfFontMetrics.Width(PdfFont.TimesBold, num, 11);
                c.TextRich(x, y + 11, PdfFont.TimesBold, 11, K, num);
                c.TextRich(x + nw, y + 11, PdfFont.TimesBold, 11, K, s.Title ?? "");
            }
        };

        private static Piece SubheadingPiece(CalcSubheading s) => new()
        {
            Height = 12, Gap = 11, KeepNext = true,
            Draw = (c, x, y) =>
            {
                string num = string.IsNullOrEmpty(s.Number) ? "" : s.Number + "  ";
                double nw = PdfFontMetrics.Width(PdfFont.TimesBold, num, 9.5);
                c.TextRich(x, y + 9, PdfFont.TimesBold, 9.5, K, num);
                c.TextRich(x + nw, y + 9, PdfFont.TimesBold, 9.5, K, s.Title ?? "");
            }
        };

        private static Piece ParagraphPiece(CalcParagraph p, double w)
        {
            PdfFont f = p.Italic ? PdfFont.TimesItalic : PdfFont.TimesRoman;
            double fs = p.Italic ? 8 : 9, lead = fs * 1.22;
            string col = p.Italic ? Grey : K;
            List<string> lines = PdfText.Wrap(p.Text, f, fs, w);
            return new Piece
            {
                Height = lines.Count * lead + 1, Gap = 4.5,
                Draw = (c, x, y) => { for (int i = 0; i < lines.Count; i++) c.TextRich(x, y + fs + i * lead, f, fs, col, lines[i]); }
            };
        }

        // ---------------------------------------------------------------- inputs: Parameter | Symbol | Value | Unit
        private List<Piece> InputGroupPieces(CalcInputGroup g, double w)
        {
            const double fs = 8.2, padX = 4, padY = 2.6, lead = 9.8;
            List<Piece> pieces = [];
            object group = new();
            if (!string.IsNullOrWhiteSpace(g.Caption))
                pieces.Add(new Piece
                {
                    Height = 11, Gap = 12, KeepNext = true, Group = group, GroupStart = true,
                    Draw = (c, x, y) => c.TextRich(x, y + 9, PdfFont.TimesBold, 9.5, K, g.Caption)
                });
            double[] cw = [w * 0.50, w * 0.14, w * 0.18, w * 0.18];
            double[] cx = [0, cw[0], cw[0] + cw[1], cw[0] + cw[1] + cw[2], w];
            double hh = fs + 2 * padY + 1.5;
            Piece header = new()
            {
                Height = hh, Gap = pieces.Count == 0 ? 8 : 6, KeepNext = true, Group = group, GroupStart = pieces.Count == 0,
                Draw = (c, x, y) => DrawHeaderRow(c, x, y, w, hh, cx, ["Parameter", "Symbol", "Value", "Unit"], fs, padX, padY, false)
            };
            pieces.Add(header);
            foreach (Piece p in pieces) p.GroupHeader = header;
            for (int idx = 0; idx < g.Inputs.Count; idx++)
            {
                CalcInput inp = g.Inputs[idx];
                string tag = Tag(inp.Source);
                string text = inp.Description + (tag.Length > 0 ? " " + tag : "");
                List<string> desc = PdfText.Wrap(text, PdfFont.TimesRoman, fs, cw[0] - 2 * padX);
                MathBox sym = MathLayout.Parse(inp.Symbol, fs + 0.8, K), val = ValueBox(inp.ValueText ?? "", fs + 0.3), unit = Unit(inp.Unit, fs + 0.2, false);
                double asc = Math.Max(fs * 0.8, Math.Max(sym.Ascent, Math.Max(val.Ascent, unit.Ascent)));
                double dsc = Math.Max(Math.Max(sym.Descent, val.Descent), unit.Descent);
                double rowH = Math.Max(padY + asc + dsc + padY, padY * 2 + desc.Count * lead + 1.5);
                bool last = idx == g.Inputs.Count - 1;
                pieces.Add(new Piece
                {
                    Height = rowH, Gap = 0, Group = group, GroupHeader = header,
                    KeepNext = (idx == 0 && g.Inputs.Count > 1) || (g.Inputs.Count - idx <= 2 && !last),
                    Draw = (c, x, y) =>
                    {
                        double by = y + padY + asc;
                        for (int i = 0; i < desc.Count; i++) c.TextRich(x + padX, by + i * lead, PdfFont.TimesRoman, fs, K, desc[i]);
                        sym.Draw(c, x + cx[1] + padX, by);
                        val.Draw(c, x + cx[2] + padX, by);
                        if (unit.Width > 0) unit.Draw(c, x + cx[3] + padX, by);
                        DrawRowGrid(c, x, y, w, rowH, cx);
                    }
                });
            }
            if (pieces.Count > 0) pieces[^1].KeepNext = false;
            return pieces;
        }

        // ---------------------------------------------------------------- step: one Mathcad region
        private Piece StepPiece(CalcStep s, double w)
        {
            bool hasSym = !string.IsNullOrWhiteSpace(s.Symbol), hasExpr = !string.IsNullOrWhiteSpace(s.Expression);
            bool hasSub = !string.IsNullOrWhiteSpace(s.Substituted);
            string desc = s.Title ?? "";
            string stag = Tag(s.Source);
            if (stag.Length > 0) desc += " " + stag;
            if (!hasExpr && hasSub && PlainMarkup(s.Substituted)) desc += $" ({s.Substituted})";
            bool normal = true;
            string eqNo = _eqNo.TryGetValue(s, out string? eqn) ? eqn : "";
            double eqW = eqNo.Length > 0 ? PdfFontMetrics.Width(PdfFont.TimesRoman, eqNo, 9) + 8 : 0;
            double descW = w * 0.38, mx = w * 0.40, mathW = w - mx - 2 - eqW;
            const double gap = 4;

            MathBox sym = null!, expr = null!, res = null!, unit = null!, chk = null!, sub = null!;
            MathBox eqD = null!, eq = null!;
            bool oneLine = false;
            string eqWordD = hasExpr ? ":=" : "=";

            void Make(double sz)
            {
                sym = hasSym ? MathLayout.Parse(s.Symbol, sz, K) : MathLayout.Plain("", sz, K);
                expr = hasExpr ? MathLayout.Parse(s.Expression, sz, K) : MathLayout.Plain("", sz, K);
                res = ValueBox(s.ResultText ?? "", sz);
                unit = Unit(s.Unit, sz * 0.95, false);
                eqD = MathLayout.Plain(eqWordD, sz, K);
                eq = MathLayout.Plain("=", sz, K);
                sub = hasSub && hasExpr ? MathLayout.Parse(s.Substituted, sz * 0.85, K) : MathLayout.Plain("", sz, K);
                chk = MathLayout.Plain("", sz, K);
                if (s.Check is { } ck)
                {
                    string q = ck.State switch { CheckState.Pass => "OK", CheckState.Warn => "CHECK", CheckState.Fail => "NOT OK", _ => "" };
                    double cs = sz * 0.9;
                    bool fail = ck.State == CheckState.Fail;
                    List<MathBox> parts = [];
                    if (q.Length > 0) parts.Add(MathLayout.Parse("\\to \\text{" + q + "}", cs, K, true, fail));
                    if (!string.IsNullOrWhiteSpace(ck.Text))
                        parts.Add(MathLayout.Plain((q.Length > 0 ? "   " : "") + "(" + ck.Text.Replace("\"", "") + ")", cs, K, false));
                    chk = MathLayout.Seq(cs, [.. parts]);
                }
            }
            double DefW() => (hasSym ? sym.Width + gap : 0) + (hasExpr ? eqD.Width + gap + expr.Width : 0);
            double ResW() => (hasExpr || hasSym ? eq.Width + gap : 0) + res.Width + (unit.Width > 0 ? 3 + unit.Width : 0);
            double ChkW() => chk.Width > 0 ? 12 + chk.Width : 0;

            double[] sizes = [10.5, 10, 9.5, 9, 8.6];
            bool found = false;
            foreach (double sz in sizes)
            {
                Make(sz);
                double head = hasExpr ? DefW() + gap : (hasSym ? sym.Width + gap : 0);
                if (!hasExpr) { if ((hasSym ? sym.Width + gap : 0) + ResW() - (hasSym ? 0 : 0) <= mathW) { oneLine = true; found = true; break; } }
                else if (DefW() + gap + ResW() <= mathW) { oneLine = true; found = true; break; }
            }
            if (!found)
                foreach (double sz in sizes)
                {
                    Make(sz);
                    if (DefW() <= mathW && ResW() + (hasSym ? 0 : 0) <= mathW) { found = true; break; }
                }
            if (!found)
            {
                normal = false; mx = 12; mathW = w - mx - 2 - eqW; descW = w;
                foreach (double sz in new[] { 10, 9.5, 9, 8.6, 8, 7.5, 7 })
                {
                    Make(sz);
                    if (DefW() <= mathW) { found = true; break; }
                }
            }
            // one-line layout: sym := expr = res unit ; wrapped: sym := expr / = res unit under ":="
            double symW = hasSym ? sym.Width + gap : 0;
            double eqX = symW;                       // x of ":=" (or "=" when no expression) relative to mx
            double exprX = symW + eqD.Width + gap;   // start of the expression
            if (!hasExpr) { eqX = symW; }
            bool subFits = hasSub && hasExpr && exprX + sub.Width + eq.Width + gap <= mathW;

            List<string> descLines = PdfText.Wrap(desc, PdfFont.TimesRoman, 8, descW);
            List<string> note = [];
            if (!string.IsNullOrWhiteSpace(s.Note))
            {
                note = PdfText.Wrap(s.Note, PdfFont.TimesItalic, 7.5, mathW);
                if (note.Count > 2) { note = note.Take(2).ToList(); note[1] = Truncate(note[1] + " ...", PdfFont.TimesItalic, 7.5, mathW - 6); if (!note[1].EndsWith("...")) note[1] += "..."; }
            }

            MathBox[] row1 = hasExpr ? [sym, eqD, expr] : [sym];
            double a1 = Math.Max(Math.Max(sym.Ascent, expr.Ascent), Math.Max(res.Ascent, unit.Ascent)), d1 = Math.Max(Math.Max(sym.Descent, expr.Descent), Math.Max(res.Descent, unit.Descent));
            double lineGap = 5;
            // lines of the math block: (ascent, descent, kind)
            int nLines = 1;
            bool resOnSecond = hasExpr && !oneLine;
            if (resOnSecond) nLines++;
            bool chkOnOwn = chk.Width > 0 && (oneLine ? (hasExpr ? DefW() + gap : symW) + ResW() + ChkW() > mathW : (ResW() + ChkW() > mathW - eqX));
            if (chkOnOwn) nLines++;
            double lineH = a1 + d1;
            double mathH = nLines * lineH + (nLines - 1) * lineGap;
            if (subFits) mathH += 3 + sub.Height;
            List<MathBox> usesLines = UsesLines(s, mathW);
            const double usesLead = 7.8;
            if (usesLines.Count > 0) mathH += 3 + usesLines.Count * usesLead;
            double noteH = note.Count * 9;
            double descH = descLines.Count * 9.6;
            double padT = 7, padB = 8;
            double topBlock = normal ? 0 : descH + 4;
            double body = normal ? Math.Max(mathH + (note.Count > 0 ? 3 + noteH : 0), descH) : topBlock + mathH + (note.Count > 0 ? 3 + noteH : 0);
            double height = Math.Max(24, padT + body + padB);

            return new Piece
            {
                Height = height, Gap = 0,
                Draw = (c, x, y) =>
                {
                    double yy = y + padT;
                    double by = yy + topBlock + a1;
                    for (int i = 0; i < descLines.Count; i++) c.TextRich(x, (normal ? by : yy + 8) + i * 9.6 - (normal ? 0 : 0), PdfFont.TimesRoman, 8, K, descLines[i]);
                    double ox = x + mx;
                    // line 1
                    if (hasSym) sym.Draw(c, ox, by);
                    double after;
                    if (hasExpr)
                    {
                        eqD.Draw(c, ox + symW, by);
                        expr.Draw(c, ox + exprX, by);
                        after = exprX + expr.Width;
                    }
                    else after = symW;
                    double lineBy = by;
                    double cur;
                    if (oneLine)
                    {
                        cur = after + gap;
                        if (hasExpr || hasSym) { eq.Draw(c, ox + cur, lineBy); cur += eq.Width + gap; }
                        res.Draw(c, ox + cur, lineBy); cur += res.Width;
                        if (unit.Width > 0) { unit.Draw(c, ox + cur + 3, lineBy); cur += 3 + unit.Width; }
                        if (chk.Width > 0 && !chkOnOwn) { chk.Draw(c, ox + cur + 12, lineBy); }
                    }
                    else
                    {
                        lineBy += lineH + lineGap;
                        cur = eqX;
                        eq.Draw(c, ox + cur, lineBy); cur += eq.Width + gap;
                        res.Draw(c, ox + cur, lineBy); cur += res.Width;
                        if (unit.Width > 0) { unit.Draw(c, ox + cur + 3, lineBy); cur += 3 + unit.Width; }
                        if (chk.Width > 0 && !chkOnOwn) chk.Draw(c, ox + cur + 12, lineBy);
                    }
                    if (chkOnOwn)
                    {
                        lineBy += lineH + lineGap;
                        chk.Draw(c, ox + (oneLine ? symW : eqX), lineBy);
                    }
                    if (subFits)
                    {
                        lineBy += d1 + 3 + sub.Ascent;
                        eq.Draw(c, ox + symW, lineBy);
                        sub.Draw(c, ox + exprX, lineBy);
                        lineBy += sub.Descent;
                    }
                    else lineBy += d1;
                    if (usesLines.Count > 0)
                    {
                        double uy = lineBy + 3;
                        for (int i = 0; i < usesLines.Count; i++) usesLines[i].Draw(c, ox, uy + 5.4 + i * usesLead);
                        lineBy = uy + usesLines.Count * usesLead;
                    }
                    if (eqNo.Length > 0) c.TextRich(x + w - (eqW - 8), by, PdfFont.TimesRoman, 9, K, eqNo);
                    double ny = lineBy + 3;
                    for (int i = 0; i < note.Count; i++) c.TextRich(ox, ny + 6.5 + i * 9, PdfFont.TimesItalic, 7.5, Grey, note[i]);
                }
            };
        }

        private const string UsesGrey = "#6B6B6B";

        /// <summary>"uses: d, rho, d_c [inputs]; (4.3), (4.5)" as at most two lines of small grey math.</summary>
        private List<MathBox> UsesLines(CalcStep st, double width)
        {
            if (!_uses.TryGetValue(st, out var u) || u.Inputs.Count + u.Eqs.Count == 0) return [];
            const double fs = 6.5;
            List<MathBox> tokens = [MathLayout.Plain("uses:", fs, UsesGrey, false, true)];
            for (int i = 0; i < u.Inputs.Count; i++)
            {
                bool last = i == u.Inputs.Count - 1;
                string tail = last ? (" [inputs]" + (u.Eqs.Count > 0 ? ";" : "")) : ",";
                tokens.Add(MathLayout.Seq(fs, MathLayout.Parse(u.Inputs[i], fs, UsesGrey), MathLayout.Plain(tail, fs, UsesGrey)));
            }
            for (int i = 0; i < u.Eqs.Count; i++)
                tokens.Add(MathLayout.Plain(u.Eqs[i] + (i < u.Eqs.Count - 1 ? "," : ""), fs, UsesGrey));
            return FlowBoxes(tokens, fs, width, 3.2, 2);
        }

        /// <summary>Greedy flow of boxes into lines of the given width (maxLines caps it; overflow ends in "...").</summary>
        private static List<MathBox> FlowBoxes(List<MathBox> tokens, double size, double width, double spaceIgnored, int maxLines)
        {
            double space = size * 0.5;
            List<List<MathBox>> lines = [[]];
            double cur = 0;
            foreach (MathBox t in tokens)
            {
                double add = (lines[^1].Count == 0 ? 0 : space) + t.Width;
                if (lines[^1].Count > 0 && cur + add > width) { lines.Add([]); cur = 0; add = t.Width; }
                lines[^1].Add(t); cur += add;
            }
            if (maxLines > 0 && lines.Count > maxLines)
            {
                lines = lines.Take(maxLines).ToList();
                lines[^1].Add(MathLayout.Plain("...", size, UsesGrey));
            }
            return lines.Select(l =>
            {
                List<MathBox> parts = [];
                for (int i = 0; i < l.Count; i++) { if (i > 0) parts.Add(MathLayout.Plain("  ", size, UsesGrey)); parts.Add(l[i]); }
                return MathLayout.Seq(size, [.. parts]);
            }).ToList();
        }

        // ---------------------------------------------------------------- traceability map
        private List<Piece> TraceMapPieces(CalcTraceMap tm, double w)
        {
            const double fs = 7.6, padX = 4, padY = 2.4, ml = 10.4;
            string[] names = ["Output", "Symbol", "Value", "Unit", "From inputs", "Via equations"];
            double[] wts = [3.1, 1.3, 1.2, 1.1, 3.4, 2.1];
            double sw = wts.Sum();
            double[] cw = wts.Select(v => w * v / sw).ToArray();
            double[] cx = new double[7];
            for (int i = 0; i < 6; i++) cx[i + 1] = cx[i] + cw[i];
            HashSet<int> numeric = [2];
            object group = new();
            List<Piece> pieces = [];
            bool hasCap = !string.IsNullOrWhiteSpace(tm.Caption);
            if (hasCap)
                pieces.Add(new Piece
                {
                    Height = PdfText.Wrap("Table 99: " + tm.Caption, PdfFont.TimesRoman, 9, w).Count * 11 + 2, Gap = 12, KeepNext = true, Group = group, GroupStart = true,
                    Draw = (c, x, y) =>
                    {
                        _table++;
                        foreach (var (line, i) in PdfText.Wrap($"Table {_table}: {tm.Caption}", PdfFont.TimesRoman, 9, w).Select((l, i) => (l, i)))
                            c.TextRich(x, y + 9 + i * 11, PdfFont.TimesRoman, 9, K, line);
                    }
                });
            double hh = fs + 2 * padY + 1.5;
            Piece header = new()
            {
                Height = hh, Gap = hasCap ? 4 : 8, KeepNext = true, Group = group, GroupStart = !hasCap,
                Draw = (c, x, y) => DrawHeaderRow(c, x, y, w, hh, cx, names, fs, padX, padY, false, numeric)
            };
            pieces.Add(header);
            foreach (Piece p in pieces) p.GroupHeader = header;
            int nr = tm.Rows.Count;
            for (int r = 0; r < nr; r++)
            {
                TraceRow row = tm.Rows[r];
                List<string> outL = PdfText.Wrap(row.Output, PdfFont.TimesRoman, fs, cw[0] - 2 * padX);
                MathBox sym = MathLayout.Parse(row.Symbol, fs + 0.8, K), val = ValueBox(row.ValueText ?? "", fs + 0.2), unit = Unit(row.Unit, fs, false);
                List<MathBox> inL = row.InputSymbols.Count == 0 ? [MathLayout.Plain("-", fs, K)]
                    : FlowBoxes(row.InputSymbols.Select((sy, i) => (MathBox)MathLayout.Seq(fs, MathLayout.Parse(sy, fs + 0.4, K), MathLayout.Plain(i < row.InputSymbols.Count - 1 ? "," : "", fs, K))).ToList(), fs, cw[4] - 2 * padX, 3, 0);
                List<string> eqs = row.StepSymbols.Select(sy => _symEq.TryGetValue(NormSym(sy), out string? e) ? e : "").Where(e => e.Length > 0).Distinct().ToList();
                List<string> eqL = PdfText.Wrap(eqs.Count == 0 ? "-" : string.Join(", ", eqs), PdfFont.TimesRoman, fs, cw[5] - 2 * padX);
                double asc = Math.Max(fs * 0.8, Math.Max(sym.Ascent, Math.Max(val.Ascent, unit.Ascent)));
                double dsc = Math.Max(sym.Descent, Math.Max(val.Descent, unit.Descent));
                double inH = inL.Count <= 1 ? asc + dsc : asc + dsc + (inL.Count - 1) * ml;
                double rh = Math.Max(Math.Max(inH, asc + dsc), Math.Max(outL.Count, eqL.Count) * (fs * 1.2) + 1) + 2 * padY + 1;
                bool lastRow = r == nr - 1;
                pieces.Add(new Piece
                {
                    Height = rh, Gap = 0, Group = group, GroupHeader = header,
                    KeepNext = !lastRow && (r < 2 || r >= nr - 2 || nr <= 6),
                    Draw = (c, x, y) =>
                    {
                        double by = y + padY + asc;
                        for (int i = 0; i < outL.Count; i++) c.TextRich(x + padX, by + i * fs * 1.2, PdfFont.TimesRoman, fs, K, outL[i]);
                        sym.Draw(c, x + cx[1] + padX, by);
                        val.Draw(c, x + cx[3] - padX - val.Width, by);
                        if (unit.Width > 0) unit.Draw(c, x + cx[3] + padX, by);
                        for (int i = 0; i < inL.Count; i++) inL[i].Draw(c, x + cx[4] + padX, by + i * ml);
                        for (int i = 0; i < eqL.Count; i++) c.TextRich(x + cx[5] + padX, by + i * fs * 1.2, PdfFont.TimesRoman, fs, K, eqL[i]);
                        DrawRowGrid(c, x, y, w, rh, cx);
                    }
                });
            }
            if (pieces.Count > 0) pieces[^1].KeepNext = false;
            return pieces;
        }

        private Piece DrawingPiece(CalcDrawing d, double w)
        {
            string src = Tag(d.Source);
            src = src.Length > 0 ? "Source: " + src : "";
            return new Piece
            {
                Height = DrawingRenderer.Height(d, w, 99, src), Gap = 14,
                Draw = (c, x, y) => DrawingRenderer.Draw(c, d, x, y, w, ++_figure, src)
            };
        }

        // ---------------------------------------------------------------- tables
        private List<Piece> TablePieces(CalcTable t, double w)
        {
            double fs = t.FontSize <= 0 ? 8 : t.FontSize, padX = 4.5, padY = 2.4, lead = fs * 1.2;
            int nc = Math.Max(t.Header.Count, t.Rows.Count == 0 ? 0 : t.Rows.Max(r => r.Count));
            if (nc == 0) return [];
            double swatch = 0;
            string Cell(IReadOnlyList<string> row, int i) => i < row.Count ? RichText.Normalize(row[i] ?? "") : "";
            double[] nat = new double[nc], min = new double[nc], cw = new double[nc];
            bool wts = t.ColumnWeights is { Count: > 0 } cw0 && cw0.Count >= nc && cw0.Take(nc).All(v => v > 0);

            // min-content (longest unbreakable word, header included) per column; shrink the font until the minima fit
            void Measure()
            {
                for (int i = 0; i < nc; i++)
                {
                    double n = PdfFontMetrics.Width(PdfFont.TimesBold, Cell(t.Header, i), fs), m = 0;
                    foreach (string word in Cell(t.Header, i).Split(' ', StringSplitOptions.RemoveEmptyEntries)) m = Math.Max(m, PdfFontMetrics.Width(PdfFont.TimesBold, word, fs));
                    for (int r = 0; r < t.Rows.Count; r++)
                    {
                        string cell = Cell(t.Rows[r], i);
                        PdfFont f = t.TotalRow && r == t.Rows.Count - 1 ? PdfFont.TimesBold : PdfFont.TimesRoman;
                        n = Math.Max(n, PdfFontMetrics.Width(f, cell, fs));
                        foreach (string word in cell.Split(' ', StringSplitOptions.RemoveEmptyEntries)) m = Math.Max(m, PdfFontMetrics.Width(f, word, fs));
                    }
                    double extra = 2 * padX + (i == 0 ? swatch : 0) + 0.8;
                    nat[i] = n + extra;
                    min[i] = Math.Min(m + extra, nat[i]);
                }
            }
            Measure();
            while (min.Sum() > w && fs > 6.01) { fs = Math.Max(6, fs - 0.25); Measure(); }
            lead = fs * 1.2;
            if (min.Sum() > w) { padX = 2.5; Measure(); }
            if (min.Sum() > w) { double k = w / min.Sum(); for (int i = 0; i < nc; i++) cw[i] = min[i] * k; }
            else
            {
                double[] target = new double[nc];
                if (wts) { double sw0 = t.ColumnWeights!.Take(nc).Sum(); for (int i = 0; i < nc; i++) target[i] = w * t.ColumnWeights![i] / sw0; }
                else
                {
                    double sumN = nat.Sum();
                    for (int i = 0; i < nc; i++) target[i] = sumN <= w ? nat[i] + (w - sumN) * nat[i] / sumN : min[i] + (w - min.Sum()) * (nat[i] - min[i]) / Math.Max(1e-9, sumN - min.Sum());
                }
                // columns whose target is below their minimum are pinned to the minimum; the rest share what is left
                bool[] pinned = new bool[nc];
                for (int iter = 0; iter < nc; iter++)
                {
                    double free = w - Enumerable.Range(0, nc).Where(i => pinned[i]).Sum(i => min[i]);
                    double tsum = Enumerable.Range(0, nc).Where(i => !pinned[i]).Sum(i => target[i]);
                    bool changed = false;
                    for (int i = 0; i < nc; i++)
                    {
                        if (pinned[i]) { cw[i] = min[i]; continue; }
                        cw[i] = tsum <= 0 ? min[i] : free * target[i] / tsum;
                        if (cw[i] < min[i]) { pinned[i] = true; cw[i] = min[i]; changed = true; }
                    }
                    if (!changed) break;
                }
            }
            double[] cx = new double[nc + 1];
            for (int i = 0; i < nc; i++) cx[i + 1] = cx[i] + cw[i];
            HashSet<int> numeric = t.NumericColumns?.ToHashSet() ?? [];

            List<string> WrapCell(string text, PdfFont f, int col)
                => PdfText.Wrap(text, f, fs, Math.Max(8, cw[col] - 2 * padX - (col == 0 ? swatch : 0) + 0.6));

            object group = new();
            List<Piece> pieces = [];
            if (!string.IsNullOrWhiteSpace(t.Caption))
            {
                List<string> capLines = PdfText.Wrap("Table 99: " + t.Caption, PdfFont.TimesRoman, 9, w);
                pieces.Add(new Piece
                {
                    Height = capLines.Count * 11 + 2, Gap = 12, KeepNext = true, Group = group, GroupStart = true,
                    Draw = (c, x, y) =>
                    {
                        _table++;
                        foreach (var (line, i) in PdfText.Wrap($"Table {_table}: {t.Caption}", PdfFont.TimesRoman, 9, w).Select((l, i) => (l, i)))
                            c.TextRich(x, y + 9 + i * 11, PdfFont.TimesRoman, 9, K, line);
                    }
                });
            }
            // header
            List<List<string>> hl = Enumerable.Range(0, nc).Select(i => WrapCell(Cell(t.Header, i), PdfFont.TimesBold, i)).ToList();
            double hh = Math.Max(1, hl.Max(l => l.Count)) * lead + 2 * padY + 1;
            Piece header = new()
            {
                Height = hh, Gap = string.IsNullOrWhiteSpace(t.Caption) ? 8 : 4, KeepNext = true, Group = group, GroupStart = string.IsNullOrWhiteSpace(t.Caption),
                Draw = (c, x, y) =>
                {
                    c.Rect(x, y, w, hh, HeadFill);
                    c.Line(x, y, x + w, y, GridGrey, 0.4);
                    for (int i = 0; i < nc; i++)
                        for (int li = 0; li < hl[i].Count; li++)
                        {
                            double tw = PdfFontMetrics.Width(PdfFont.TimesBold, hl[i][li], fs);
                            double tx = numeric.Contains(i) ? x + cx[i + 1] - padX - tw : x + cx[i] + padX;
                            c.TextRich(tx, y + padY + fs * 0.85 + li * lead, PdfFont.TimesBold, fs, K, hl[i][li]);
                        }
                    DrawRowGrid(c, x, y, w, hh, cx);
                }
            };
            pieces.Add(header);
            foreach (Piece p in pieces) p.GroupHeader = header;
            int nr = t.Rows.Count;
            for (int r = 0; r < nr; r++)
            {
                int row = r;
                bool total = t.TotalRow && r == nr - 1;
                PdfFont f = total ? PdfFont.TimesBold : PdfFont.TimesRoman;
                List<List<string>> cl = Enumerable.Range(0, nc).Select(i => WrapCell(Cell(t.Rows[row], i), f, i)).ToList();
                double rh = Math.Max(1, cl.Max(l => l.Count)) * lead + 2 * padY + 1;
                                bool lastRow = r == nr - 1;
                pieces.Add(new Piece
                {
                    Height = rh, Gap = 0, Group = group, GroupHeader = header,
                    KeepNext = !lastRow && (r < 2 || r >= nr - 2 || nr <= 6),
                    Draw = (c, x, y) =>
                    {
                        for (int i = 0; i < nc; i++)
                            for (int li = 0; li < cl[i].Count; li++)
                            {
                                double tw = PdfFontMetrics.Width(f, cl[i][li], fs);
                                double tx = numeric.Contains(i) ? x + cx[i + 1] - padX - tw : x + cx[i] + padX;
                                c.TextRich(tx, y + padY + fs * 0.85 + li * lead, f, fs, K, cl[i][li]);
                            }
                        DrawRowGrid(c, x, y, w, rh, cx);
                    }
                });
            }
            if (pieces.Count > 0) pieces[^1].KeepNext = false;
            return pieces;
        }


        private Piece ChartPiece(CalcChart ch, double w)
        {
            string src = Tag(ch.Source);
            src = src.Length > 0 ? "Source: " + src : "";
            Piece Make(CalcChart cc) => new()
            {
                Height = ChartRenderer.ChartHeight(cc, w, 99, src), Gap = 14,
                Draw = (c, x, y) => ChartRenderer.DrawChart(c, cc, x, y, w, ++_figure, src, _theme),
                Squeeze = avail =>
                {
                    double full = ChartRenderer.ChartHeight(cc, w, 99, src), cap = full - cc.HeightMm * 72.0 / 25.4;
                    double hmm = (avail - cap) * 25.4 / 72.0;
                    return hmm >= cc.HeightMm * 0.8 ? Make(cc with { HeightMm = Math.Min(cc.HeightMm, hmm - 0.2) }) : null;
                }
            };
            return Make(ch);
        }

        private Piece FacePiece(CalcFacePlot f, double w) => new()
        {
            Height = ChartRenderer.FaceHeight(f, w, 99), Gap = 14,
            Draw = (c, x, y) => ChartRenderer.DrawFace(c, f, x, y, w, ++_figure, _theme)
        };
    }
}
