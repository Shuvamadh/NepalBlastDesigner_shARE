using System.Globalization;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Export.CalcNote;

/// <summary>Text helpers shared by the chart and note renderers.</summary>
internal static class PdfText
{
    /// <summary>Greedy word wrap by real font metrics; over-long words are broken by character.</summary>
    public static List<string> Wrap(string? text, PdfFont font, double size, double width)
    {
        List<string> lines = [];
        if (string.IsNullOrWhiteSpace(text)) return [""];
        text = RichText.Normalize(text);
        foreach (string para in text.Replace("\r", "").Split('\n'))
        {
            string current = "";
            foreach (string raw in para.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string word = raw;
                while (PdfFontMetrics.Width(font, word, size) > width && word.Length > 1)
                {
                    int n = word.Length - 1;
                    while (n > 1 && PdfFontMetrics.Width(font, word[..n], size) > width) n--;
                    if (current.Length > 0) { lines.Add(current); current = ""; }
                    lines.Add(word[..n]); word = word[n..];
                }
                string trial = current.Length == 0 ? word : current + " " + word;
                if (current.Length > 0 && PdfFontMetrics.Width(font, trial, size) > width) { lines.Add(current); current = word; }
                else current = trial;
            }
            lines.Add(current);
        }
        return lines;
    }
}

internal static class ChartRenderer
{
    private const double MmToPt = 72.0 / 25.4;
    private const PdfFont Sans = PdfFont.Helvetica;
    private const double CapSize = 9, SrcSize = 7.5, Lead = 11;
    private const string K = "#000000", Grey20 = "#333333", Grey30 = "#4D4D4D";
    private const double TickLen = 2.75;           // ggplot2 axis.ticks.length (half the 5.5 pt base margin)
    private const double PointR = 2.95;            // ggplot2 size 3: about 2.1 mm across
    private const string DesignRed = "#F8766D";

    /// <summary>ggplot2 look of one chart: panel, grid and legend-key background.</summary>
    private sealed record Theme(string Panel, string? Frame, string? Major, double MajorW, string? Minor, double MinorW, bool AxisLines, string KeyBg, string TickCol)
    {
        public static Theme Of(CalcChartTheme t) => t switch
        {
            CalcChartTheme.Bw => new("#FFFFFF", Grey20, "#EBEBEB", 0.5, "#EBEBEB", 0.25, false, "#FFFFFF", Grey20),
            CalcChartTheme.Classic => new("#FFFFFF", null, null, 0, null, 0, true, "#FFFFFF", K),
            _ => new("#EBEBEB", null, "#FFFFFF", 0.5, "#FFFFFF", 0.25, false, "#F2F2F2", Grey20)
        };
    }

    /// <summary>ggplot2 scale_colour_hue palette; fixed-hue entries for the hole groups of the app palette.</summary>
    private static readonly string[] HueCycle = ["#F8766D", "#7CAE00", "#00BFC4", "#C77CFF", "#619CFF", "#E68613"];
    private static readonly Dictionary<string, string> HueMap = new(StringComparer.OrdinalIgnoreCase)
    {
        [RoundCadPalette.ForGroup(HoleGroupType.Cut)] = "#F8766D",          // also Error
        [RoundCadPalette.ForGroup(HoleGroupType.Stoping)] = "#7CAE00",      // also Accent
        [RoundCadPalette.ForGroup(HoleGroupType.Contour)] = "#00BFC4",      // also Ok
        [RoundCadPalette.ForGroup(HoleGroupType.Lifter)] = "#C77CFF",       // also Warning
        [RoundCadPalette.ForGroup(HoleGroupType.Auxiliary)] = "#E68613",    // row nearest the contour
        [RoundCadPalette.AccentDeep] = "#619CFF",
        [RoundCadPalette.ForGroup(HoleGroupType.Empty)] = "#7F7F7F",
        [RoundCadPalette.Muted] = "#7F7F7F"
    };

    /// <summary>App-palette colour to its ggplot2 hue (relief and other greys to grey50); unknown colours cycle through the hue palette.</summary>
    internal static string GgHue(string? hex, int idx = 0)
    {
        if (s_theme != CalcChartTheme.Grey)   // theme_bw / classic keep the app's hole-group colours (TUNDRA charts spec)
            return ValidHex(hex) ?? PaletteCycle[idx % PaletteCycle.Length];
        return ValidHex(hex) is { } h && HueMap.TryGetValue(h, out string? g) ? g : HueCycle[idx % HueCycle.Length];
    }

    [ThreadStatic] private static CalcChartTheme s_theme;
    private static readonly string[] PaletteCycle = [RoundCadPalette.Accent, RoundCadPalette.Warning, RoundCadPalette.InkSoft, RoundCadPalette.AccentSoft, RoundCadPalette.Ok];
    private static string DesignPoint => s_theme == CalcChartTheme.Grey ? DesignRed : RoundCadPalette.Error;

    private static string? ValidHex(string? c) => c is { Length: 7 } && c[0] == '#' && c.Skip(1).All(Uri.IsHexDigit) ? c : null;

    internal static double CaptionBlock(string caption, string source, double width, int fig)
    {
        double h = 5;
        h += PdfText.Wrap($"Figure {fig}: {caption}", PdfFont.TimesRoman, CapSize, width).Count * Lead;
        if (source.Length > 0) h += PdfText.Wrap(SourceText(source), PdfFont.TimesItalic, SrcSize, width).Count * 9.4;
        return h;
    }

    private static string SourceText(string s) => s.StartsWith("Source", StringComparison.OrdinalIgnoreCase) ? s : "Source: " + s;

    internal static void DrawCaption(PdfContent pc, string caption, string source, double x, double y, double width, int fig)
    {
        y += 5;
        foreach (string line in PdfText.Wrap($"Figure {fig}: {caption}", PdfFont.TimesRoman, CapSize, width)) { y += Lead; pc.TextRich(x, y - 2.5, PdfFont.TimesRoman, CapSize, K, line); }
        if (source.Length > 0)
            foreach (string line in PdfText.Wrap(SourceText(source), PdfFont.TimesItalic, SrcSize, width)) { y += 9.4; pc.Text(x, y - 2.4, PdfFont.TimesItalic, SrcSize, "#4D4D4D", line); }
    }

    // line type / marker shape per series (book figures: distinguished by dash pattern and marker shape, never colour)
    private static readonly string[] Dashes = ["", "4 2.6", "1 2.2", "5 2 1 2", "2.5 2.5"];
    private static int StyleIndex(ChartSeries s, int idx)
    {
        string n = s.Name.ToLowerInvariant();
        if (n.StartsWith("medium")) return 2;
        if (n.StartsWith("poor") || n.Contains("low skill")) return 0;
        if (n.StartsWith("good")) return 1;
        return s.Dashed && idx == 0 ? 1 : idx;
    }
    private static void SetDash(PdfContent pc, int style)
    {
        string d = Dashes[style % Dashes.Length];
        if (d.Length > 0) pc.Raw($"[{d}] 0 d");
    }
    private static void Marker(PdfContent pc, int shape, double x, double y, double r, string panel)
    {
        switch (shape % 4)
        {
            case 0: pc.Circle(x, y, r, panel, K, 0.6); break;
            case 1: pc.Rect(x - r, y - r, 2 * r, 2 * r, K, K, 0.4); break;
            case 2: pc.Polyline([(x, y - r * 1.2), (x + r * 1.1, y + r * 0.8), (x - r * 1.1, y + r * 0.8)], true, panel, K, 0.6); break;
            default: pc.Circle(x, y, r, K, K, 0.4); break;
        }
    }
    private static string BarGrey(Dictionary<string, string> map, string? key)
    {
        string[] levels = ["#8C8C8C", "#CFCFCF", "#595959", "#F2F2F2", "#333333"];
        key ??= "";
        if (!map.TryGetValue(key, out string? g)) { g = levels[map.Count % levels.Length]; map[key] = g; }
        return g;
    }

    // ------------------------------------------------------------------ axes
    private sealed class Axis
    {
        public double Min, Max, Step; public bool Log;
        public double Map(double v)
        {
            if (Log) { double lo = Math.Log10(Min), hi = Math.Log10(Max); return (Math.Log10(Math.Max(v, Min * 1e-3)) - lo) / (hi - lo); }
            return (v - Min) / (Max - Min);
        }
        /// <summary>Minor gridline positions: halfway between the majors (linear) or 2..9 times a decade (log).</summary>
        public List<double> Minors()
        {
            if (Log) return Ticks().Where(t => !t.Major).Select(t => t.V).ToList();
            List<double> m = [];
            for (int i = (int)Math.Floor(Min / Step - 1e-9) - 1; i <= (int)Math.Ceiling(Max / Step + 1e-9); i++)
            {
                double v = (i + 0.5) * Step;
                if (v > Min + Step * 1e-6 && v < Max - Step * 1e-6) m.Add(v);
            }
            return m;
        }
        public List<(double V, bool Major)> Ticks()
        {
            List<(double, bool)> t = [];
            if (Log)
            {
                int a = (int)Math.Round(Math.Log10(Min)), b = (int)Math.Round(Math.Log10(Max));
                for (int k = a; k <= b; k++)
                {
                    t.Add((Math.Pow(10, k), true));
                    if (k < b) for (int m = 2; m <= 9; m++) t.Add((m * Math.Pow(10, k), false));
                }
            }
            else
            {
                int i0 = (int)Math.Ceiling(Min / Step - 1e-9), i1 = (int)Math.Floor(Max / Step + 1e-9);
                for (int i = i0; i <= i1; i++) t.Add((Math.Abs(i * Step) < Step * 1e-9 ? 0 : i * Step, true));
            }
            return t;
        }
        public string Format(double v)
        {
            if (Log)
            {
                if (v >= 1e6 || v < 1e-4) return v.ToString("0.#E+0", CultureInfo.InvariantCulture);
                return v.ToString("0.######", CultureInfo.InvariantCulture);
            }
            int d = (int)Math.Max(0, Math.Min(6, Math.Ceiling(-Math.Log10(Step) - 1e-9)));
            string s = v.ToString("F" + d.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            return s == "-0" ? "0" : s;
        }
    }

    private static double NiceNum(double x, bool round)
    {
        double e = Math.Floor(Math.Log10(x)), f = x / Math.Pow(10, e), nf;
        if (round) nf = f < 1.5 ? 1 : f < 3 ? 2 : f < 7 ? 5 : 10;
        else nf = f <= 1 ? 1 : f <= 2 ? 2 : f <= 5 ? 5 : 10;
        return nf * Math.Pow(10, e);
    }

    private static Axis Fixed(double lo, double hi, int targetTicks)
        => new() { Min = lo, Max = hi, Step = NiceNum(NiceNum(hi - lo, false) / targetTicks, true) };

    private static Axis MakeAxis(double lo, double hi, bool log, int targetTicks)
    {
        if (!double.IsFinite(lo) || !double.IsFinite(hi)) { lo = 0; hi = 1; }
        if (log)
        {
            if (lo <= 0) lo = hi > 0 ? hi / 100 : 1;
            if (hi <= 0) hi = lo * 100;
            int a = (int)Math.Floor(Math.Log10(lo) + 1e-9), b = (int)Math.Ceiling(Math.Log10(hi) - 1e-9);
            if (b <= a) b = a + 1;
            return new Axis { Min = Math.Pow(10, a), Max = Math.Pow(10, b), Log = true, Step = 1 };
        }
        if (hi - lo < 1e-12) { double pad = Math.Abs(lo) > 1e-9 ? Math.Abs(lo) * 0.5 : 1; lo -= pad; hi += pad; }
        double step = NiceNum(NiceNum(hi - lo, false) / targetTicks, true);
        return new Axis { Min = Math.Floor(lo / step + 1e-9) * step, Max = Math.Ceiling(hi / step - 1e-9) * step, Step = step };
    }

    // ------------------------------------------------------------------ chart
    public static double ChartHeight(CalcChart ch, double width, int fig, string? source = null)
        => ch.HeightMm * MmToPt + CaptionBlock(ch.Caption, source ?? ch.Source, width, fig);

    public static void DrawChart(PdfContent pc, CalcChart ch, double x, double y, double width, int fig, string? source = null, CalcChartTheme theme = CalcChartTheme.Bw)
    {
        s_theme = theme;
        source ??= ch.Source;
        try { DrawChartCore(pc, ch, x, y, width, fig, source, Theme.Of(theme)); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IndexOutOfRangeException or FormatException)
        {
            double h = ch.HeightMm * MmToPt;
            pc.Rect(x, y, width, h, null, K, 0.5);
            pc.Text(x + 8, y + 16, Sans, 8, K, "Chart could not be drawn.");
            DrawCaption(pc, ch.Caption, source, x, y + h, width, fig);
        }
    }

    private static void DrawChartCore(PdfContent pc, CalcChart ch, double x, double y, double width, int fig, string source, Theme th)
    {
        double H = ch.HeightMm * MmToPt;
        bool hb = ch.HorizontalBars && ch.Categories is not null;
        bool cat = ch.Categories is not null;
        int nCat = ch.Categories?.Count ?? 0;
        bool anyBars = ch.Series.Any(s => s.Style == SeriesStyle.Bars);
        bool logX = ch.LogX && !cat, logY = ch.LogY && !anyBars;
        bool wide = width >= 400;
        double ts = wide ? 8 : 7.2, tt = wide ? 10 : 8.5, lsz = wide ? 8 : 7.2, note = wide ? 7.5 : 7;   // tick text, axis title, legend text, annotations

        // ---- data ranges
        double xLo = double.MaxValue, xHi = double.MinValue, yLo = double.MaxValue, yHi = double.MinValue;
        void Ext(double xv, double yv)
        {
            if (!double.IsFinite(xv) || !double.IsFinite(yv)) return;
            if (logX && xv <= 0) return;
            if (logY && yv <= 0) return;
            xLo = Math.Min(xLo, xv); xHi = Math.Max(xHi, xv); yLo = Math.Min(yLo, yv); yHi = Math.Max(yHi, yv);
        }
        foreach (ChartSeries s in ch.Series) foreach (ChartPoint p in s.Points) Ext(p.X, p.Y);
        if (ch.Markers is not null) foreach (ChartMarker m in ch.Markers) Ext(m.X, m.Y);
        if (ch.RefLines is not null)
            foreach (ChartRefLine r in ch.RefLines)
            {
                if (!double.IsFinite(r.Value) || (r.Horizontal ? logY : logX) && r.Value <= 0) continue;
                if (r.Horizontal) { yLo = Math.Min(yLo, r.Value); yHi = Math.Max(yHi, r.Value); }
                else { xLo = Math.Min(xLo, r.Value); xHi = Math.Max(xHi, r.Value); }
            }
        if (xLo > xHi) { xLo = 0; xHi = 1; }
        if (yLo > yHi) { yLo = 0; yHi = 1; }
        if (anyBars) { yLo = Math.Min(yLo, 0); yHi = Math.Max(yHi, 0); }
        bool fixX = false, fixY = false;
        if (!cat)
        {
            if (ch.XMin is { } a0 && double.IsFinite(a0)) { xLo = a0; fixX = true; }
            if (ch.XMax is { } a1 && double.IsFinite(a1)) { xHi = a1; fixX = true; }
            if (xHi <= xLo) fixX = false;
        }
        if (ch.YMin is { } b0 && double.IsFinite(b0)) { yLo = b0; fixY = true; }
        if (ch.YMax is { } b1 && double.IsFinite(b1)) { yHi = b1; fixY = true; }
        if (yHi <= yLo) fixY = false;
        bool book = ch.Caption.StartsWith("NTNU 2A-05", StringComparison.OrdinalIgnoreCase);
        bool single = ch.Series.Count == 1 && ch.Series[0].Style is SeriesStyle.Line or SeriesStyle.StepLine;
        string SerCol(ChartSeries se, int idx) => book || single ? K : GgHue(se.ColorHex, idx);

        Axis ay = MakeAxis(yLo, yHi, logY, 5);
        if (fixY && !logY) ay = Fixed(yLo, yHi, 5);
        Axis ax = cat ? new Axis { Min = -0.5, Max = nCat - 0.5, Step = 1 } : MakeAxis(xLo, xHi, logX, 6);
        if (fixX && !logX && !cat) ax = Fixed(xLo, xHi, 6);
        if (cat && nCat == 0) ax = new Axis { Min = -0.5, Max = 0.5, Step = 1 };

        // ---- plot rectangle
        bool legend = ch.Series.Count > 1;
        const double keyW = 15, keyH = 12.5, lPad = 4;
        double legTextW = legend ? ch.Series.Max(se => PdfFontMetrics.Width(Sans, se.Name, lsz)) : 0;
        double legW = legend ? keyW + 4 + legTextW : 0;
        bool legOutside = legend && width >= 300 && legW + 14 <= width * 0.34;
        string[] yTickLabels = hb ? (ch.Categories ?? []).ToArray() : ay.Ticks().Where(t => t.Major).Select(t => ay.Format(t.V)).ToArray();
        double tickW = yTickLabels.Length == 0 ? 10 : yTickLabels.Max(s => PdfFontMetrics.Width(Sans, s, ts));
        tickW = Math.Min(tickW, width * (hb ? 0.4 : 0.3));
        double leftM = (ch.YLabel.Length > 0 ? tt + 5 : 3) + tickW + TickLen + 2 + 2;
        double rightM = legOutside ? 11 + legW + 3 : 8;
        double bottomM = TickLen + 1.8 + ts * 0.95 + (ch.XLabel.Length > 0 ? tt + 3 : 3);
        // wrapped category labels need more room under the axis
        List<string>[]? catLines = null;
        if (cat && !hb && nCat > 0)
        {
            double slot = (width - leftM - rightM) / nCat;
            catLines = ch.Categories!.Select(c => PdfText.Wrap(c, Sans, ts, Math.Max(10, slot - 3))).ToArray();
            int maxLines = Math.Min(3, catLines.Max(l => l.Count));
            bottomM += (maxLines - 1) * (ts + 0.8);
        }
        double px = x + leftM, py = y + 6, pw = width - leftM - rightM, ph = H - 6 - bottomM;

        double PixX(double dx, double dy) => hb ? px + ay.Map(dy) * pw : px + ax.Map(dx) * pw;
        double PixY(double dx, double dy) => hb ? py + ax.Map(dx) * ph : py + ph - ay.Map(dy) * ph;

        // ---- panel and gridlines: minor under major, both white on the grey panel
        pc.Rect(px, py, pw, ph, th.Panel);
        if (th.Major is not null)
        {
            void VLine(double gx, string col, double w) => pc.Line(gx, py, gx, py + ph, col, w);
            void HLine(double gy, string col, double w) => pc.Line(px, gy, px + pw, gy, col, w);
            Axis valueAxis = ay, otherAxis = ax;
            void ValueLine(double v, string col, double w) { if (hb) VLine(px + valueAxis.Map(v) * pw, col, w); else HLine(py + ph - valueAxis.Map(v) * ph, col, w); }
            void OtherLine(double v, string col, double w) { if (hb) HLine(py + otherAxis.Map(v) * ph, col, w); else VLine(px + otherAxis.Map(v) * pw, col, w); }
            foreach (double v in valueAxis.Minors()) ValueLine(v, th.Minor!, th.MinorW);
            if (!cat) foreach (double v in otherAxis.Minors()) OtherLine(v, th.Minor!, th.MinorW);
            foreach (var (v, _) in valueAxis.Ticks().Where(t => t.Major)) ValueLine(v, th.Major, th.MajorW);
            if (cat) for (int i = 0; i < nCat; i++) OtherLine(i, th.Major, th.MajorW);
            else foreach (var (v, _) in otherAxis.Ticks().Where(t => t.Major)) OtherLine(v, th.Major, th.MajorW);
        }

        // ---- series (clipped)
        pc.ClipRect(px, py, pw, ph);
        int barSeries = ch.Series.Count(s => s.Style == SeriesStyle.Bars), barIdx = 0;
        Dictionary<string, string> greys = [];
        List<(double X, double Y)> allPix = [];
        int sIdx = -1;
        foreach (ChartSeries s in ch.Series)
        {
            sIdx++;
            int st = StyleIndex(s, sIdx);
            List<(double X, double Y)> pts = s.Points.Where(p => double.IsFinite(p.X) && double.IsFinite(p.Y) && (!logX || p.X > 0) && (!logY || p.Y > 0))
                .Select(p => (PixX(p.X, p.Y), PixY(p.X, p.Y))).ToList();
            if (s.Style == SeriesStyle.Bars)
            {
                double slot = (hb ? ph : pw) / Math.Max(1, nCat), group = slot * 0.7, bw = group / Math.Max(1, barSeries);
                double zero = hb ? px + ay.Map(Math.Max(ay.Min, 0)) * pw : py + ph - ay.Map(Math.Max(ay.Min, 0)) * ph;
                for (int i = 0; i < s.Points.Count; i++)
                {
                    ChartPoint p = s.Points[i];
                    if (!double.IsFinite(p.X) || !double.IsFinite(p.Y)) continue;
                    string? pkey = s.PointColors is not null && i < s.PointColors.Count ? s.PointColors[i] : null;
                    string col = book ? BarGrey(greys, pkey ?? (barSeries > 1 ? s.ColorHex : null)) : GgHue(ValidHex(pkey) ?? s.ColorHex, sIdx);
                    double c0 = (hb ? PixY(p.X, p.Y) : PixX(p.X, p.Y)) - group / 2 + barIdx * bw, v = hb ? PixX(p.X, p.Y) : PixY(p.X, p.Y);
                    string? edge = book ? K : null;
                    if (hb) pc.Rect(Math.Min(zero, v), c0, Math.Abs(v - zero), bw * 0.92, col, edge, 0.4);
                    else pc.Rect(c0, Math.Min(zero, v), bw * 0.92, Math.Abs(v - zero), col, edge, 0.4);
                }
                barIdx++;
                continue;
            }
            if (s.Style is SeriesStyle.Line or SeriesStyle.LineMarkers or SeriesStyle.StepLine && pts.Count > 1)
            {
                List<(double X, double Y)> path = pts;
                if (s.Style == SeriesStyle.StepLine)
                {
                    path = [pts[0]];
                    for (int i = 1; i < pts.Count; i++) { path.Add((pts[i].X, pts[i - 1].Y)); path.Add(pts[i]); }
                }
                pc.Save(); SetDash(pc, book ? st : (s.Dashed ? 1 : 0)); pc.Polyline(path, false, null, SerCol(s, sIdx), book ? 0.8 : 0.9); pc.Restore();
                allPix.AddRange(path);
            }
            if (s.Style is SeriesStyle.Markers or SeriesStyle.LineMarkers)
            {
                foreach (var (mx, my) in pts)
                    if (book) Marker(pc, sIdx, mx, my, 2.4, th.Panel);
                    else pc.Circle(mx, my, PointR, SerCol(s, sIdx), null);
                allPix.AddRange(pts);
            }
        }
        pc.Restore();

        // ---- reference lines
        if (ch.RefLines is not null)
            foreach (ChartRefLine r in ch.RefLines)
            {
                if (!double.IsFinite(r.Value) || (r.Horizontal ? logY : logX) && r.Value <= 0) continue;
                bool pixHoriz = r.Horizontal ^ hb;
                double pos = pixHoriz ? PixY(r.Horizontal ? 0 : r.Value, r.Horizontal ? r.Value : 0) : PixX(r.Horizontal ? 0 : r.Value, r.Horizontal ? r.Value : 0);
                if (pixHoriz && (pos < py - 0.5 || pos > py + ph + 0.5)) continue;
                if (!pixHoriz && (pos < px - 0.5 || pos > px + pw + 0.5)) continue;
                string rc = book ? Grey20 : r.ColorHex.Equals(RoundCadPalette.Error, StringComparison.OrdinalIgnoreCase) ? DesignPoint : Grey20;
                double lw = PdfFontMetrics.Width(Sans, r.Label, note);
                if (pixHoriz)
                {
                    pc.Line(px, pos, px + pw, pos, rc, 0.7, r.Dashed);
                    double ty = pos - py < 10 ? pos + note + 2 : pos - 2.6;
                    pc.Rect(px + pw - 4.5 - lw, ty - note * 0.9, lw + 3, note + 1.4, th.Panel);
                    pc.Text(px + pw - 3 - lw, ty, Sans, note, K, r.Label);
                }
                else
                {
                    pc.Line(pos, py, pos, py + ph, rc, 0.7, r.Dashed);
                    double tx = pos + 3 + lw > px + pw ? pos - 3 - lw : pos + 3;
                    pc.Rect(tx - 1.5, py + 2.2, lw + 3, note + 1.4, th.Panel);
                    pc.Text(tx, py + 2.2 + note * 0.9, Sans, note, K, r.Label);
                }
            }

        // ---- design points: filled point in ggplot red (series hue for the other marker colours), dotted guides to the axes
        if (ch.Markers is not null)
            foreach (ChartMarker m in ch.Markers)
            {
                if (!double.IsFinite(m.X) || !double.IsFinite(m.Y) || (logX && m.X <= 0) || (logY && m.Y <= 0)) continue;
                double mx = PixX(m.X, m.Y), my = PixY(m.X, m.Y);
                if (mx < px - 0.5 || mx > px + pw + 0.5 || my < py - 0.5 || my > py + ph + 0.5) continue;
                if (!hb)
                {
                    pc.Raw("q [1 2.2] 0 d");
                    pc.Line(mx, my, mx, py + ph, Grey20, 0.4);
                    pc.Line(px, my, mx, my, Grey20, 0.4);
                    pc.Raw("Q");
                }
                string mcol = book || m.ColorHex.Equals(RoundCadPalette.Warning, StringComparison.OrdinalIgnoreCase) ? DesignPoint : GgHue(m.ColorHex);
                pc.Circle(mx, my, PointR, mcol, null);
                string ml = RichText.Normalize(m.Label);
                double lw = PdfFontMetrics.Width(Sans, ml, note), lh = note + 1.6;
                double tx = mx + 5, ty = my - 5.5;                       // up-right of the point
                if (tx + lw + 1.5 > px + pw) tx = px + pw - lw - 1.5;    // nudge in from the right edge
                if (ty - note * 0.95 < py + 0.5) ty = my + 5.5 + note * 0.95;
                if (ty + 1.8 > py + ph - 0.5) ty = py + ph - 2.3;
                pc.Rect(tx - 1.5, ty - note * 0.95, lw + 3, lh, th.Panel);   // knock-out in the panel colour behind the label
                pc.Text(tx, ty, Sans, note, K, ml);
            }

        // ---- frame / axis lines, ticks, labels
        if (th.Frame is not null) pc.Rect(px, py, pw, ph, null, th.Frame, 0.5);
        if (th.AxisLines)
        {
            pc.Line(px, py, px, py + ph, K, 0.5);
            pc.Line(px, py + ph, px + pw, py + ph, K, 0.5);
        }
        double tickLabelDrop = TickLen + 1.8 + ts * 0.78;
        if (hb)
        {
            for (int i = 0; i < nCat; i++)
            {
                double cy = py + (i + 0.5) / nCat * ph;
                string lab = Fit(ch.Categories![i], tickW, ts);
                pc.Line(px - TickLen, cy, px, cy, th.TickCol, 0.5);
                pc.Text(px - TickLen - 2 - PdfFontMetrics.Width(Sans, lab, ts), cy + ts * 0.32, Sans, ts, Grey30, lab);
            }
            foreach (var (v, _) in ay.Ticks().Where(t => t.Major))
            {
                double gx = px + ay.Map(v) * pw; string lab = ay.Format(v);
                pc.Line(gx, py + ph, gx, py + ph + TickLen, th.TickCol, 0.5);
                pc.Text(gx - PdfFontMetrics.Width(Sans, lab, ts) / 2, py + ph + tickLabelDrop, Sans, ts, Grey30, lab);
            }
        }
        else
        {
            foreach (var (v, _) in ay.Ticks().Where(t => t.Major))
            {
                double gy = py + ph - ay.Map(v) * ph; string lab = ay.Format(v);
                pc.Line(px - TickLen, gy, px, gy, th.TickCol, 0.5);
                pc.Text(px - TickLen - 2 - PdfFontMetrics.Width(Sans, lab, ts), gy + ts * 0.32, Sans, ts, Grey30, lab);
            }
            if (cat)
            {
                int k = 1;
                double slot = pw / Math.Max(1, nCat);
                double maxW = catLines is null ? 0 : catLines.Max(l => l.Max(t => PdfFontMetrics.Width(Sans, t, ts)));
                if (maxW > slot - 1) k = (int)Math.Ceiling(maxW / Math.Max(1, slot - 1));
                for (int i = 0; i < nCat; i += k)
                {
                    double cx = px + (i + 0.5) * slot;
                    pc.Line(cx, py + ph, cx, py + ph + TickLen, th.TickCol, 0.5);
                    List<string> lines = catLines![i].Take(3).ToList();
                    for (int li = 0; li < lines.Count; li++)
                        pc.Text(cx - PdfFontMetrics.Width(Sans, lines[li], ts) / 2, py + ph + tickLabelDrop + li * (ts + 0.8), Sans, ts, Grey30, lines[li]);
                }
            }
            else
                foreach (var (v, _) in ax.Ticks().Where(t => t.Major))
                {
                    double gx = px + ax.Map(v) * pw; string lab = ax.Format(v);
                    pc.Line(gx, py + ph, gx, py + ph + TickLen, th.TickCol, 0.5);
                    pc.Text(gx - PdfFontMetrics.Width(Sans, lab, ts) / 2, py + ph + tickLabelDrop, Sans, ts, Grey30, lab);
                }
        }
        string bottomTitle = RichText.Normalize(ch.XLabel), sideTitle = RichText.Normalize(ch.YLabel);
        if (bottomTitle.Length > 0)
            pc.Text(px + (pw - PdfFontMetrics.Width(Sans, bottomTitle, tt)) / 2, y + H - 2.5, Sans, tt, K, bottomTitle);
        if (sideTitle.Length > 0)
        {
            double tw = PdfFontMetrics.Width(Sans, sideTitle, tt);
            pc.Text(x + tt * 0.82, py + (ph + tw) / 2, Sans, tt, K, sideTitle, 0, 90);
        }

        // ---- legend: ggplot2 default = outside right, vertically centred on the panel, keys on the key background
        if (legend)
        {
            double bh = ch.Series.Count * (keyH + 1) - 1;
            double lx, ly;
            if (legOutside) { lx = px + pw + 11; ly = py + (ph - bh) / 2; }
            else
            {
                double bw = legW + 2 * lPad;
                (double X, double Y)[] corners = [(px + pw - bw - 5, py + 5), (px + 5, py + 5), (px + pw - bw - 5, py + ph - bh - 2 * lPad - 5), (px + 5, py + ph - bh - 2 * lPad - 5)];
                int best = 0, bestN = int.MaxValue;
                for (int k = 0; k < corners.Length; k++)
                {
                    int n = allPix.Count(p => p.X >= corners[k].X - 4 && p.X <= corners[k].X + bw + 4 && p.Y >= corners[k].Y - 4 && p.Y <= corners[k].Y + bh + 2 * lPad + 4);
                    if (n < bestN) { bestN = n; best = k; }
                }
                pc.Rect(corners[best].X, corners[best].Y, bw, bh + 2 * lPad, "#FFFFFF");
                lx = corners[best].X + lPad; ly = corners[best].Y + lPad;
            }
            int si2 = -1;
            foreach (ChartSeries se in ch.Series)
            {
                si2++;
                double top = ly + si2 * (keyH + 1), cy = top + keyH / 2;
                pc.Rect(lx, top, keyW, keyH, th.KeyBg);
                if (se.Style == SeriesStyle.Bars)
                {
                    string fill = book ? BarGrey(greys, barSeries > 1 ? se.ColorHex : null) : GgHue(se.ColorHex, si2);
                    pc.Rect(lx + 2, top + 2, keyW - 4, keyH - 4, fill, book ? K : null, 0.4);
                }
                else
                {
                    string lc = SerCol(se, si2);
                    if (se.Style != SeriesStyle.Markers)
                    {
                        pc.Save(); SetDash(pc, book ? StyleIndex(se, si2) : (se.Dashed ? 1 : 0));
                        pc.Line(lx + 1.5, cy, lx + keyW - 1.5, cy, lc, book ? 0.8 : 0.9); pc.Restore();
                    }
                    if (se.Style is SeriesStyle.Markers or SeriesStyle.LineMarkers)
                    {
                        if (book) Marker(pc, si2, lx + keyW / 2, cy, 2.4, th.KeyBg);
                        else pc.Circle(lx + keyW / 2, cy, PointR, lc, null);
                    }
                }
                pc.Text(lx + keyW + 4, cy + lsz * 0.34, Sans, lsz, K, se.Name);
            }
        }
        DrawCaption(pc, ch.Caption, source, x, y + H, width, fig);
    }

    private static string Fit(string s, double width, double size)
    {
        if (PdfFontMetrics.Width(Sans, s, size) <= width) return s;
        while (s.Length > 1 && PdfFontMetrics.Width(Sans, s + "..", size) > width) s = s[..^1];
        return s + "..";
    }

    private static int ShapeOf(CalcFacePlot f, string color)
    {
        for (int i = 0; i < f.Legend.Count; i++)
            if (string.Equals(f.Legend[i].ColorHex, color, StringComparison.OrdinalIgnoreCase))
                return f.Legend[i].Label.Contains("contour", StringComparison.OrdinalIgnoreCase) ? 3 : new[] { 0, 1, 2, 4, 5, 6 }[i % 6];
        return 0;
    }

    /// <summary>-1 relief/empty = open circle; 0 filled circle; 1 filled square; 2 filled triangle; 3 ring with dot (contour); the filled shapes take the group hue.</summary>
    private static void FaceShape(PdfContent pc, int shape, double x, double y, double r, string hue, string panel)
    {
        switch (shape)
        {
            case -1: pc.Circle(x, y, r, panel, "#7F7F7F", 0.7); break;
            case 1: pc.Rect(x - r, y - r, 2 * r, 2 * r, hue, null); break;
            case 2: pc.Polyline([(x, y - r * 1.2), (x + r * 1.1, y + r * 0.8), (x - r * 1.1, y + r * 0.8)], true, hue, null); break;
            case 3: pc.Circle(x, y, r, panel, hue, 0.9); pc.Circle(x, y, Math.Max(0.6, r * 0.32), hue, null); break;
            case 4: pc.Polyline([(x, y - r * 1.3), (x + r * 1.1, y), (x, y + r * 1.3), (x - r * 1.1, y)], true, hue, null); break;
            case 5: pc.Rect(x - r, y - r, 2 * r, 2 * r, panel, hue, 0.9); break;
            case 6: pc.Polyline([(x, y - r * 1.2), (x + r * 1.1, y + r * 0.8), (x - r * 1.1, y + r * 0.8)], true, panel, hue, 0.9); break;
            default: pc.Circle(x, y, r, hue, null); break;
        }
    }

    // ------------------------------------------------------------------ face plot
    public static double FaceHeight(CalcFacePlot f, double width, int fig)
        => f.HeightMm * MmToPt + CaptionBlock(f.Caption, "", width, fig);

    public static void DrawFace(PdfContent pc, CalcFacePlot f, double x, double y, double width, int fig, CalcChartTheme theme = CalcChartTheme.Bw)
    {
        s_theme = theme;
        Theme th = Theme.Of(theme);
        double H = f.HeightMm * MmToPt;
        bool anyEmpty = f.Holes.Any(h => h.Empty);
        int legendRows = f.Legend.Count + (anyEmpty ? 1 : 0);
        double legendW = legendRows > 0 ? Math.Min(118, width * 0.3) : 0;
        double pw = width - legendW - (legendW > 0 ? 8 : 0), ph = H;
        pc.Rect(x, y, pw, ph, th.Panel, th.Frame, 0.5);
        if (th.AxisLines) { pc.Line(x, y, x, y + ph, K, 0.5); pc.Line(x, y + ph, x + pw, y + ph, K, 0.5); }

        List<(double X, double Y)> prof = f.Profile.Where(p => double.IsFinite(p.X) && double.IsFinite(p.Y)).Select(p => (p.X, p.Y)).ToList();
        double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
        void Grow(double gx, double gy, double r) { minX = Math.Min(minX, gx - r); maxX = Math.Max(maxX, gx + r); minY = Math.Min(minY, gy - r); maxY = Math.Max(maxY, gy + r); }
        foreach (var p in prof) Grow(p.X, p.Y, 0);
        foreach (FaceHole h in f.Holes) if (double.IsFinite(h.X) && double.IsFinite(h.Y)) Grow(h.X, h.Y, Math.Max(0, h.DiameterMm) / 2000.0);
        if (minX > maxX) { minX = -1; maxX = 1; minY = -1; maxY = 1; }
        double bw = Math.Max(maxX - minX, 1e-6), bh = Math.Max(maxY - minY, 1e-6), pad = 14;
        double s = Math.Min((pw - 2 * pad) / bw, (ph - 2 * pad - 8) / bh);
        double cx = x + pw / 2 - (minX + maxX) / 2 * s, cy = y + ph / 2 - 4 + (minY + maxY) / 2 * s;
        double PX(double mx) => cx + mx * s;
        double PY(double my) => cy - my * s;

        if (prof.Count > 2)
            pc.Polyline(prof.Select(p => (PX(p.X), PY(p.Y))).ToList(), true, null, K, 0.8);
        else if (prof.Count == 2)
            pc.Line(PX(prof[0].X), PY(prof[0].Y), PX(prof[1].X), PY(prof[1].Y), K, 0.8);

        // nearest-neighbour distance decides whether hole labels fit
        double nn = double.MaxValue;
        for (int i = 0; i < f.Holes.Count; i++)
            for (int j = i + 1; j < f.Holes.Count; j++)
                nn = Math.Min(nn, Math.Sqrt(Math.Pow(f.Holes[i].X - f.Holes[j].X, 2) + Math.Pow(f.Holes[i].Y - f.Holes[j].Y, 2)) * s);
        bool labels = nn >= 13;
        foreach (FaceHole h in f.Holes)
        {
            if (!double.IsFinite(h.X) || !double.IsFinite(h.Y)) continue;
            double r = Math.Max(1.8, Math.Max(0, h.DiameterMm) / 2000.0 * s);
            FaceShape(pc, h.Empty ? -1 : ShapeOf(f, h.ColorHex), PX(h.X), PY(h.Y), r, GgHue(h.ColorHex), th.Panel);
            if (labels && h.Label.Length > 0)
                pc.Text(PX(h.X) - PdfFontMetrics.Width(Sans, h.Label, 4.8) / 2, PY(h.Y) + r + 5.2, Sans, 4.8, K, h.Label);
        }

        // scale bar
        double[] nice = [0.1, 0.2, 0.5, 1, 2, 5];
        double bar = nice.OrderBy(n => Math.Abs(n * s - 56)).First();
        double bx = x + 10, by = y + ph - 10;
        pc.Line(bx, by, bx + bar * s, by, K, 0.8);
        pc.Line(bx, by - 2.5, bx, by + 2.5, K, 0.6);
        pc.Line(bx + bar * s, by - 2.5, bx + bar * s, by + 2.5, K, 0.6);
        string scale = bar.ToString("0.##", CultureInfo.InvariantCulture) + " m";
        pc.Text(bx + bar * s + 4, by + 2.4, Sans, 7, K, scale);

        // legend: keys on the key background
        if (legendRows > 0)
        {
            double lx = x + pw + 8, ly = y + 6;
            const double key = 12;
            foreach (var (label, color) in f.Legend)
            {
                pc.Rect(lx, ly, key, key, th.KeyBg);
                FaceShape(pc, ShapeOf(f, color), lx + key / 2, ly + key / 2, 3.2, GgHue(color), th.KeyBg);
                List<string> lines = PdfText.Wrap(label, Sans, 7.4, legendW - key - 6).Take(2).ToList();
                for (int li = 0; li < lines.Count; li++) pc.Text(lx + key + 4, ly + 4.6 + li * 8.4 + (lines.Count == 1 ? 1.8 : 0), Sans, 7.4, K, lines[li]);
                ly += Math.Max(key, lines.Count * 8.4 + 2) + 1;
            }
            if (anyEmpty)
            {
                pc.Rect(lx, ly, key, key, th.KeyBg);
                FaceShape(pc, -1, lx + key / 2, ly + key / 2, 3.2, "#7F7F7F", th.KeyBg);
                pc.Text(lx + key + 4, ly + 8.2, Sans, 7.4, K, "Empty / relief hole");
            }
        }
        DrawCaption(pc, f.Caption, "", x, y + H, width, fig);
    }
}
