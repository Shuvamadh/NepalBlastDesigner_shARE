using System.Globalization;
using System.Security;
using System.Text;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Export;

/// <summary>EXP-4: vector SVG writer for <see cref="DrawingSheet"/> (units are millimetres).</summary>
public static class DrawingSheetSvgWriter
{
    private static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    public static void Write(string path, DrawingSheet sheet) => File.WriteAllText(path, Build(sheet), new UTF8Encoding(false));

    public static string Build(DrawingSheet sheet)
    {
        StringBuilder sb = new();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{N(DrawingSheet.WidthMm)}mm\" height=\"{N(DrawingSheet.HeightMm)}mm\" viewBox=\"0 0 {N(DrawingSheet.WidthMm)} {N(DrawingSheet.HeightMm)}\">\n");
        sb.Append("<title>Blast round drawing sheet</title>\n");
        sb.Append($"<rect x=\"0\" y=\"0\" width=\"{N(DrawingSheet.WidthMm)}\" height=\"{N(DrawingSheet.HeightMm)}\" fill=\"#ffffff\"/>\n");
        sb.Append("<g stroke-linecap=\"round\" stroke-linejoin=\"round\">\n");
        foreach (SheetPrimitive p in sheet.Items)
        {
            switch (p)
            {
                case SheetLine l:
                    sb.Append($"<line x1=\"{N(l.X1)}\" y1=\"{N(l.Y1)}\" x2=\"{N(l.X2)}\" y2=\"{N(l.Y2)}\"{Stroke(l.Stroke)}/>\n");
                    break;
                case SheetPolyline pl:
                    sb.Append(pl.Closed ? "<polygon" : "<polyline");
                    sb.Append(" points=\"").Append(string.Join(' ', pl.Points.Select(q => N(q.X) + "," + N(q.Y)))).Append('"');
                    sb.Append(Fill(pl.Fill)).Append(Stroke(pl.Stroke)).Append("/>\n");
                    break;
                case SheetCircle c:
                    sb.Append($"<circle cx=\"{N(c.Cx)}\" cy=\"{N(c.Cy)}\" r=\"{N(c.R)}\"{Fill(c.Fill)}{Stroke(c.Stroke)}/>\n");
                    break;
                case SheetArc a:
                    {
                        double s0 = a.StartDeg * Math.PI / 180, s1 = (a.StartDeg + a.SweepDeg) * Math.PI / 180;
                        double x0 = a.Cx + a.R * Math.Cos(s0), y0 = a.Cy - a.R * Math.Sin(s0);
                        double x1 = a.Cx + a.R * Math.Cos(s1), y1 = a.Cy - a.R * Math.Sin(s1);
                        int large = Math.Abs(a.SweepDeg) > 180 ? 1 : 0;
                        int sweep = a.SweepDeg > 0 ? 0 : 1; // sheet Y is down, so CCW on the sheet is sweep-flag 0
                        sb.Append($"<path d=\"M{N(x0)} {N(y0)} A{N(a.R)} {N(a.R)} 0 {large} {sweep} {N(x1)} {N(y1)}\" fill=\"none\"{Stroke(a.Stroke)}/>\n");
                        break;
                    }
                case SheetText t when t.Text.Length > 0:
                    {
                        // EXP-7: single-stroke lettering as round-capped polylines; stroke width = cap height / 10 (ISO 3098 B).
                        List<StrokePath> paths = StrokeFont.Layout(t.Text, t.X, t.Y, t.HeightMm, t.Anchor, t.RotationDeg);
                        StringBuilder d = new();
                        foreach (StrokePath sp in paths)
                        {
                            for (int i = 0; i < sp.Points.Count; i++)
                                d.Append(i == 0 ? 'M' : 'L').Append(N(sp.Points[i].X)).Append(' ').Append(N(sp.Points[i].Y)).Append(' ');
                        }
                        sb.Append($"<path d=\"{d.ToString().TrimEnd()}\" fill=\"none\" stroke=\"{t.Color.Hex}\" stroke-width=\"{N(StrokeFont.StrokeWidthMm(t.HeightMm))}\"><title>{SecurityElement.Escape(t.Text)}</title></path>\n");
                        break;
                    }
            }
        }
        sb.Append("</g>\n</svg>\n");
        return sb.ToString();
    }

    private static string Fill(SheetColor? c) => c is { } v ? $" fill=\"{v.Hex}\"" : " fill=\"none\"";

    private static string Stroke(SheetStroke? s)
    {
        if (s is null) return "";
        string dash = s.DashMm is { Length: > 0 } ? $" stroke-dasharray=\"{string.Join(' ', s.DashMm.Select(N))}\"" : "";
        return $" stroke=\"{s.Color.Hex}\" stroke-width=\"{N(s.WidthMm)}\"{dash}";
    }
}

/// <summary>
/// EXP-4: one-page vector PDF writer for <see cref="DrawingSheet"/>: paths (m/l/c/re/S/f), line widths, dashes,
/// gray/RGB colours. Text is drawn as stroked single-line lettering, plus an invisible Helvetica text layer so the PDF is searchable. No compression, no packages.
/// </summary>
public static class DrawingSheetPdfWriter
{
    private const double Pt = 72.0 / 25.4;
    private static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    private static double X(double mm) => mm * Pt;
    private static double Y(double mm) => (DrawingSheet.HeightMm - mm) * Pt;

    public static void Write(string path, DrawingSheet sheet) => File.WriteAllBytes(path, BuildBytes(sheet));

    public static byte[] BuildBytes(DrawingSheet sheet)
    {
        string content = BuildContent(sheet);
        Encoding latin1 = Encoding.Latin1;
        List<byte[]> objects =
        [
            latin1.GetBytes("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n"),
            latin1.GetBytes("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n"),
            latin1.GetBytes($"3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {N(DrawingSheet.WidthMm * Pt)} {N(DrawingSheet.HeightMm * Pt)}] /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>\nendobj\n"),
            latin1.GetBytes($"4 0 obj\n<< /Length {latin1.GetByteCount(content)} >>\nstream\n{content}\nendstream\nendobj\n"),
            latin1.GetBytes("5 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>\nendobj\n"),
            latin1.GetBytes($"6 0 obj\n<< /Title (Blast round drawing sheet) /Producer ({BuildInfo.Display.Replace("(", "\\(").Replace(")", "\\)")}) >>\nendobj\n")
        ];

        using MemoryStream ms = new();
        void Put(string s) { byte[] bytes = latin1.GetBytes(s); ms.Write(bytes, 0, bytes.Length); }
        Put("%PDF-1.4\n%âãÏÓ\n");
        List<long> offsets = [];
        foreach (byte[] obj in objects)
        {
            offsets.Add(ms.Position);
            ms.Write(obj, 0, obj.Length);
        }
        long xref = ms.Position;
        Put($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (long o in offsets) Put($"{o:0000000000} 00000 n \n");
        Put($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R /Info 6 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return ms.ToArray();
    }

    internal static string BuildContent(DrawingSheet sheet)
    {
        StringBuilder sb = new();
        sb.Append("1 J 1 j\n");
        foreach (SheetPrimitive p in sheet.Items)
        {
            switch (p)
            {
                case SheetLine l:
                    SetStroke(sb, l.Stroke);
                    sb.Append($"{N(X(l.X1))} {N(Y(l.Y1))} m {N(X(l.X2))} {N(Y(l.Y2))} l S\n");
                    break;
                case SheetPolyline pl when pl.Points.Count >= 2:
                    {
                        string op = Paint(sb, pl.Stroke, pl.Fill);
                        sb.Append($"{N(X(pl.Points[0].X))} {N(Y(pl.Points[0].Y))} m\n");
                        for (int i = 1; i < pl.Points.Count; i++) sb.Append($"{N(X(pl.Points[i].X))} {N(Y(pl.Points[i].Y))} l\n");
                        if (pl.Closed && op == "S") op = "s";
                        else if (pl.Closed && op == "B") op = "b";
                        sb.Append(op + "\n");
                        break;
                    }
                case SheetCircle c:
                    {
                        string op = Paint(sb, c.Stroke, c.Fill);
                        Ellipse(sb, c.Cx, c.Cy, c.R);
                        sb.Append(op + "\n");
                        break;
                    }
                case SheetArc a:
                    SetStroke(sb, a.Stroke);
                    Arc(sb, a);
                    sb.Append("S\n");
                    break;
                case SheetText t when t.Text.Length > 0:
                    Text(sb, t);
                    HiddenText(sb, t);
                    break;
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// The lettering is drawn as strokes, so the same string is also written as invisible text (render mode 3): the PDF stays
    /// searchable and copyable and a reader or checker still finds the status, stamp and disclaimer on the sheet.
    /// </summary>
    private static void HiddenText(StringBuilder sb, SheetText t)
    {
        double w = StrokeFont.WidthMm(t.Text, t.HeightMm);
        double start = t.Anchor == SheetTextAnchor.Middle ? -w / 2 : t.Anchor == SheetTextAnchor.End ? -w : 0;
        double rad = t.RotationDeg * Math.PI / 180; // counter-clockwise as seen on the sheet
        double c = Math.Cos(rad), sn = Math.Sin(rad);
        double x = t.X + start * c, y = t.Y - start * sn;
        StringBuilder escaped = new();
        foreach (char ch in t.Text)
        {
            char o = ch > 255 || ch < 32 ? '?' : ch;
            if (o is '\\' or '(' or ')') escaped.Append('\\');
            escaped.Append(o);
        }
        sb.Append($"BT /F1 {N(t.HeightMm / 0.718 * Pt)} Tf 3 Tr {N(c)} {N(sn)} {N(-sn)} {N(c)} {N(X(x))} {N(Y(y))} Tm ({escaped}) Tj 0 Tr ET\n");
    }

    private static string Paint(StringBuilder sb, SheetStroke? stroke, SheetColor? fill)
    {
        if (fill is { } f) sb.Append(Color(f, false));
        if (stroke is not null) SetStroke(sb, stroke);
        return stroke is not null && fill is not null ? "B" : stroke is not null ? "S" : fill is not null ? "f" : "n";
    }

    private static string Color(SheetColor c, bool stroke)
    {
        if (c.IsGrey) return $"{N(c.R / 255.0)} {(stroke ? "G" : "g")}\n";
        return $"{N(c.R / 255.0)} {N(c.G / 255.0)} {N(c.B / 255.0)} {(stroke ? "RG" : "rg")}\n";
    }

    private static void SetStroke(StringBuilder sb, SheetStroke s)
    {
        sb.Append(Color(s.Color, true));
        sb.Append($"{N(s.WidthMm * Pt)} w\n");
        sb.Append(s.DashMm is { Length: > 0 } ? $"[{string.Join(' ', s.DashMm.Select(d => N(d * Pt)))}] 0 d\n" : "[] 0 d\n");
    }

    private static void Ellipse(StringBuilder sb, double cx, double cy, double r)
    {
        const double k = 0.5522847498;
        double x = X(cx), y = Y(cy), rr = r * Pt, o = rr * k;
        sb.Append($"{N(x + rr)} {N(y)} m\n");
        sb.Append($"{N(x + rr)} {N(y + o)} {N(x + o)} {N(y + rr)} {N(x)} {N(y + rr)} c\n");
        sb.Append($"{N(x - o)} {N(y + rr)} {N(x - rr)} {N(y + o)} {N(x - rr)} {N(y)} c\n");
        sb.Append($"{N(x - rr)} {N(y - o)} {N(x - o)} {N(y - rr)} {N(x)} {N(y - rr)} c\n");
        sb.Append($"{N(x + o)} {N(y - rr)} {N(x + rr)} {N(y - o)} {N(x + rr)} {N(y)} c\n");
    }

    private static void Arc(StringBuilder sb, SheetArc a)
    {
        int segs = Math.Max(1, (int)Math.Ceiling(Math.Abs(a.SweepDeg) / 90.0));
        double step = a.SweepDeg / segs * Math.PI / 180, start = a.StartDeg * Math.PI / 180;
        double rr = a.R * Pt, cx = X(a.Cx), cy = Y(a.Cy); // PDF space has Y up, so angles are CCW as drawn
        double kk = 4.0 / 3.0 * Math.Tan(step / 4);
        for (int i = 0; i < segs; i++)
        {
            double t0 = start + i * step, t1 = t0 + step;
            double x0 = cx + rr * Math.Cos(t0), y0 = cy + rr * Math.Sin(t0), x3 = cx + rr * Math.Cos(t1), y3 = cy + rr * Math.Sin(t1);
            double x1 = x0 - kk * rr * Math.Sin(t0), y1 = y0 + kk * rr * Math.Cos(t0);
            double x2 = x3 + kk * rr * Math.Sin(t1), y2 = y3 - kk * rr * Math.Cos(t1);
            if (i == 0) sb.Append($"{N(x0)} {N(y0)} m\n");
            sb.Append($"{N(x1)} {N(y1)} {N(x2)} {N(y2)} {N(x3)} {N(y3)} c\n");
        }
    }

    private static void Text(StringBuilder sb, SheetText t)
    {
        SetStroke(sb, new SheetStroke(StrokeFont.StrokeWidthMm(t.HeightMm), t.Color));
        foreach (StrokePath sp in StrokeFont.Layout(t.Text, t.X, t.Y, t.HeightMm, t.Anchor, t.RotationDeg))
        {
            if (sp.Points.Count == 0) continue;
            for (int i = 0; i < sp.Points.Count; i++)
                sb.Append($"{N(X(sp.Points[i].X))} {N(Y(sp.Points[i].Y))} {(i == 0 ? "m" : "l")}\n");
            sb.Append("S\n");
        }
    }
}
