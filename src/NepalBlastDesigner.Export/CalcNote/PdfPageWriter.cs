using System.Globalization;
using System.Text;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Export.CalcNote;

/// <summary>Content stream of one A4 page. Coordinates are in points with the origin at the TOP-LEFT and y growing downwards
/// (converted to PDF space on output). Every text run is a single "(escaped) Tj".</summary>
internal sealed class PdfContent
{
    public const double PageW = 595, PageH = 842;
    private readonly StringBuilder _sb = new();

    public static string N(double v) => (Math.Abs(v) < 0.0005 ? 0 : v).ToString("0.###", CultureInfo.InvariantCulture);
    private static string Y(double y) => N(PageH - y);

    public static string Rgb(string? hex)
    {
        try
        {
            if (string.IsNullOrEmpty(hex) || hex.TrimStart('#').Length != 6) hex = RoundCadPalette.Ink;
            var (r, g, b) = RoundCadPalette.Rgb(hex);
            return $"{N(Math.Round(r / 255.0, 3))} {N(Math.Round(g / 255.0, 3))} {N(Math.Round(b / 255.0, 3))}";
        }
        catch (FormatException) { return Rgb(RoundCadPalette.Ink); }
    }

    public static string Escape(byte[] bytes)
    {
        StringBuilder sb = new(bytes.Length + 8);
        foreach (byte b in bytes)
        {
            if (b is (byte)'(' or (byte)')' or (byte)'\\') sb.Append('\\').Append((char)b);
            else if (b < 32 || b > 126) sb.Append('\\').Append(Convert.ToString(b, 8).PadLeft(3, '0'));
            else sb.Append((char)b);
        }
        return sb.ToString();
    }

    public void Raw(string s) => _sb.Append(s).Append('\n');
    public void Save() => Raw("q");
    public void Restore() => Raw("Q");
    public void SetFill(string? hex) => Raw($"{Rgb(hex)} rg");
    public void SetStroke(string? hex) => Raw($"{Rgb(hex)} RG");
    public void LineWidth(double w) => Raw($"{N(w)} w");
    public void Dash(double on, double off) => Raw($"[{N(on)} {N(off)}] 0 d");
    public void NoDash() => Raw("[] 0 d");

    /// <summary>Text run with its baseline at y. rise raises the run (script text); angleDeg rotates anticlockwise about (x, y).
    /// Glyphs the text font lacks (Greek, root, infinity, relation signs) are drawn with the Symbol font as their own run.</summary>
    public void Text(double x, double y, PdfFont font, double size, string? colorHex, string text, double rise = 0, double angleDeg = 0)
    {
        if (text.Length == 0) return;
        if (font != PdfFont.Symbol && text.Any(PdfFontMetrics.NeedsSymbol))
        {
            double a = angleDeg * Math.PI / 180, cx = Math.Cos(a), sx = Math.Sin(a);
            int i = 0;
            while (i < text.Length)
            {
                bool sym = PdfFontMetrics.NeedsSymbol(text[i]);
                int j = i;
                while (j < text.Length && PdfFontMetrics.NeedsSymbol(text[j]) == sym) j++;
                string seg = text[i..j];
                PdfFont f = sym ? PdfFont.Symbol : font;
                Run(x, y, f, size, colorHex, seg, rise, angleDeg);
                double w = PdfFontMetrics.Width(f, seg, size);
                x += w * cx; y -= w * sx;
                i = j;
            }
            return;
        }
        Run(x, y, font, size, colorHex, text, rise, angleDeg);
    }

    private void Run(double x, double y, PdfFont font, double size, string? colorHex, string text, double rise, double angleDeg)
    {
        string tm;
        if (Math.Abs(angleDeg) < 0.001) tm = $"1 0 0 1 {N(x)} {Y(y - rise)}";
        else
        {
            double a = angleDeg * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
            tm = $"{N(Math.Round(c, 5))} {N(Math.Round(s, 5))} {N(Math.Round(-s, 5))} {N(Math.Round(c, 5))} {N(x - s * rise)} {Y(y - c * rise)}";
        }
        Raw($"q {Rgb(colorHex)} rg BT /{PdfFontMetrics.ResourceName(font)} {N(size)} Tf {tm} Tm ({Escape(PdfFontMetrics.Encode(font, text))}) Tj ET Q");
    }

    /// <summary>Kept for call sites that predate the automatic Symbol fallback in <see cref="Text"/>.</summary>
    public void TextRich(double x, double y, PdfFont font, double size, string? colorHex, string text, double rise = 0, double angleDeg = 0)
        => Text(x, y, font, size, colorHex, text, rise, angleDeg);

    public double TextWidth(PdfFont font, double size, string text) => PdfFontMetrics.Width(font, text, size);

    public void Line(double x1, double y1, double x2, double y2, string? hex, double w = 0.5, bool dashed = false)
    {
        Raw($"q {Rgb(hex)} RG {N(w)} w{(dashed ? $" [{N(Math.Max(2, w * 3))} {N(Math.Max(1.6, w * 2.2))}] 0 d" : "")} {N(x1)} {Y(y1)} m {N(x2)} {Y(y2)} l S Q");
    }

    public void Polyline(IReadOnlyList<(double X, double Y)> pts, bool close, string? fill, string? stroke, double w = 0.8, bool dashed = false)
    {
        if (pts.Count < 2) return;
        MoveTo(pts[0].X, pts[0].Y);
        for (int i = 1; i < pts.Count; i++) LineTo(pts[i].X, pts[i].Y);
        if (close) Raw("h");
        Paint(fill, stroke, w, dashed);
    }

    // Path API: build, then Paint (colours/width are applied inside a q/Q pair that Paint closes).
    private bool _pathOpen;
    private void OpenPath() { if (!_pathOpen) { Raw("q"); _pathOpen = true; } }
    public void MoveTo(double x, double y) { OpenPath(); Raw($"{N(x)} {Y(y)} m"); }
    public void LineTo(double x, double y) { OpenPath(); Raw($"{N(x)} {Y(y)} l"); }
    public void CurveTo(double x1, double y1, double x2, double y2, double x3, double y3) { OpenPath(); Raw($"{N(x1)} {Y(y1)} {N(x2)} {Y(y2)} {N(x3)} {Y(y3)} c"); }
    public void ClosePath() => Raw("h");

    public void Paint(string? fill, string? stroke, double w = 0.8, bool dashed = false)
    {
        OpenPath();
        if (fill is not null) Raw($"{Rgb(fill)} rg");
        if (stroke is not null)
        {
            Raw($"{Rgb(stroke)} RG {N(w)} w");
            if (dashed) Raw($"[{N(Math.Max(2, w * 3))} {N(Math.Max(1.6, w * 2.2))}] 0 d");
        }
        Raw(fill is not null && stroke is not null ? "B" : fill is not null ? "f" : stroke is not null ? "S" : "n");
        Raw("Q");
        _pathOpen = false;
    }

    public void Rect(double x, double y, double w, double h, string? fill, string? stroke = null, double lw = 0.5)
    {
        Raw("q");
        if (fill is not null) Raw($"{Rgb(fill)} rg");
        if (stroke is not null) Raw($"{Rgb(stroke)} RG {N(lw)} w");
        Raw($"{N(x)} {Y(y + h)} {N(w)} {N(h)} re {(fill is not null && stroke is not null ? "B" : fill is not null ? "f" : stroke is not null ? "S" : "n")}");
        Raw("Q");
    }

    private void RoundPath(double x, double y, double w, double h, double r)
    {
        r = Math.Max(0, Math.Min(r, Math.Min(w, h) / 2));
        const double k = 0.5523;
        double q = r * k;
        MoveTo(x + r, y);
        LineTo(x + w - r, y);
        CurveTo(x + w - r + q, y, x + w, y + r - q, x + w, y + r);
        LineTo(x + w, y + h - r);
        CurveTo(x + w, y + h - r + q, x + w - r + q, y + h, x + w - r, y + h);
        LineTo(x + r, y + h);
        CurveTo(x + r - q, y + h, x, y + h - r + q, x, y + h - r);
        LineTo(x, y + r);
        CurveTo(x, y + r - q, x + r - q, y, x + r, y);
        ClosePath();
    }

    public void RoundRect(double x, double y, double w, double h, double r, string? fill, string? stroke = null, double lw = 0.5)
    {
        RoundPath(x, y, w, h, r);
        Paint(fill, stroke, lw);
    }

    public void Circle(double cx, double cy, double r, string? fill, string? stroke = null, double lw = 0.5)
    {
        const double k = 0.5523;
        double q = r * k;
        MoveTo(cx + r, cy);
        CurveTo(cx + r, cy + q, cx + q, cy + r, cx, cy + r);
        CurveTo(cx - q, cy + r, cx - r, cy + q, cx - r, cy);
        CurveTo(cx - r, cy - q, cx - q, cy - r, cx, cy - r);
        CurveTo(cx + q, cy - r, cx + r, cy - q, cx + r, cy);
        ClosePath();
        Paint(fill, stroke, lw);
    }

    /// <summary>Begins a clipped region (q ... W n); close it with Restore().</summary>
    public void ClipRect(double x, double y, double w, double h)
    {
        Raw("q");
        Raw($"{N(x)} {Y(y + h)} {N(w)} {N(h)} re W n");
    }

    public override string ToString() => _sb.ToString();
}

/// <summary>Assembles pages into a PDF 1.4 file (standard 14 fonts, no embedding, no external packages).</summary>
internal static class PdfPageWriter
{
    private static readonly PdfFont[] Fonts = Enum.GetValues<PdfFont>();

    public static byte[] Assemble(IReadOnlyList<PdfContent> pages, string title)
    {
        int firstPage = 3 + Fonts.Length;  // objects 1 catalog, 2 pages, 3..9 fonts
        List<string> objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{string.Join(' ', pages.Select((_, i) => $"{firstPage + i * 2} 0 R"))}] /Count {pages.Count} >>"
        ];
        foreach (PdfFont f in Fonts)
            objects.Add($"<< /Type /Font /Subtype /Type1 /BaseFont /{PdfFontMetrics.BaseName(f)}{(f == PdfFont.Symbol ? "" : " /Encoding /WinAnsiEncoding")} >>");
        string fontRes = string.Join(' ', Fonts.Select((f, i) => $"/{PdfFontMetrics.ResourceName(f)} {3 + i} 0 R"));
        for (int i = 0; i < pages.Count; i++)
        {
            string content = pages[i].ToString();
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PdfContent.N(PdfContent.PageW)} {PdfContent.N(PdfContent.PageH)}] /Resources << /Font << {fontRes} >> /ExtGState << /GS1 << /ca 0.13 /CA 0.13 >> >> >> /Contents {firstPage + i * 2 + 1} 0 R >>");
            objects.Add($"<< /Length {Encoding.ASCII.GetByteCount(content)} >>\nstream\n{content}\nendstream");
        }
        string safeTitle = PdfContent.Escape(PdfFontMetrics.Encode(PdfFont.Helvetica, title));
        objects.Add($"<< /Title ({safeTitle}) /Producer (TUNDRA) >>");

        using MemoryStream ms = new();
        void Put(string s) => ms.Write(Encoding.ASCII.GetBytes(s));
        Put("%PDF-1.4\n");
        List<long> offsets = [];
        for (int i = 0; i < objects.Count; i++)
        {
            offsets.Add(ms.Position);
            Put($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        long xref = ms.Position;
        Put($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (long offset in offsets) Put($"{offset:0000000000} 00000 n \n");
        Put($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R /Info {objects.Count} 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return ms.ToArray();
    }
}
