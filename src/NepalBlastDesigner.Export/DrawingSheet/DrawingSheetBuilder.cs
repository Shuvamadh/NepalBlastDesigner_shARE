using System.Globalization;

namespace NepalBlastDesigner.Export;

/// <summary>Small drawing helpers shared by the sheet layout: lines, boxes, fitted text, dimensions, table cells.</summary>
internal sealed class SheetBuilder(DrawingSheet sheet)
{
    /// <summary>ISO 3098 height ramp (mm): note/dimension/cell text 2.5, table headers and subtitles 3.5, view titles 5, drawing title 7.
    /// HMicro is used only for hole labels that would otherwise collide (1.8 mm minimum).</summary>
    public const double HMicro = 1.8, HLabel = 2.5, HSmall = 2.5, HMed = 3.5, HLarge = 5.0, HTitle = 7.0, HMin = 1.8;
    private static readonly SheetStroke Thin = new(SheetWeights.Dimension, SheetColor.Black);
    private static readonly SheetStroke Rule = new(SheetWeights.TableRule, SheetColor.Black);

    public List<SheetPrimitive> Items => sheet.Items;

    public void Line(double x1, double y1, double x2, double y2, SheetStroke s, string tag = "") =>
        Items.Add(new SheetLine(x1, y1, x2, y2, s, tag));

    public void Rect(double x, double y, double w, double h, SheetStroke? s, SheetColor? fill = null, string tag = "") =>
        Items.Add(new SheetPolyline([new(x, y), new(x + w, y), new(x + w, y + h), new(x, y + h)], true, s, fill, tag));

    public void Poly(IReadOnlyList<SheetPoint> pts, bool closed, SheetStroke? s, SheetColor? fill, string tag = "") =>
        Items.Add(new SheetPolyline(pts, closed, s, fill, tag));

    public void Text(double x, double y, string text, double h, bool bold, SheetTextAnchor anchor,
        SheetColor? color = null, double rot = 0, string tag = "") =>
        Items.Add(new SheetText(x, y, Clean(text), h, bold, anchor, color ?? SheetColor.Black, rot, tag));

    /// <summary>Text that shrinks (down to 1.8 mm) until it fits the given width.</summary>
    public void TextFit(double x, double y, string text, double h, bool bold, SheetTextAnchor anchor, double maxW, SheetColor? color = null)
    {
        text = Clean(text);
        double hh = h;
        while (hh - 0.1 >= HMin - 1e-9 && StrokeFont.WidthMm(text, hh) > maxW) hh -= 0.1;
        Items.Add(new SheetText(x, y, text, hh, bold, anchor, color ?? SheetColor.Black));
    }

    public static string Clean(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return StrokeFont.Sanitize(s);
    }

    public List<string> Wrap(string text, double maxW, double h, bool bold)
    {
        List<string> lines = [];
        string cur = "";
        foreach (string word in Clean(text).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string trial = cur.Length == 0 ? word : cur + " " + word;
            if (cur.Length > 0 && StrokeFont.WidthMm(trial, bold, h) > maxW) { lines.Add(cur); cur = word; }
            else cur = trial;
        }
        if (cur.Length > 0) lines.Add(cur);
        return lines;
    }

    /// <summary>Underlined title line above a table or block (no filled bar). Returns nothing; occupies <paramref name="h"/> mm.</summary>
    public void BlockTitle(double x, double y, double w, double h, string title)
    {
        double ty = y + h - 1.9;
        Text(x + 0.5, ty, title.ToUpperInvariant(), HMed, false, SheetTextAnchor.Start, null, 0, "blocktitle");
        double uw = Math.Min(w, StrokeFont.WidthMm(StrokeFont.Sanitize(title.ToUpperInvariant()), HMed) + 1.0);
        Line(x, y + h - 0.6, x + uw, y + h - 0.6, new SheetStroke(SheetWeights.TableRule, SheetColor.Black), "blocktitle-rule");
    }

    /// <summary>A row of ruled cells with centred text. With <paramref name="header"/> the texts are 3.5 mm capitals
    /// (two-line wrap when too wide); with <paramref name="indentFirst"/> the first column is left aligned after a symbol gutter.</summary>
    public void Cells(double x, double y, double[] widths, double h, string[] texts, double textH, bool header, SheetStroke grid, bool indentFirst = false)
    {
        double cx = x;
        for (int i = 0; i < widths.Length; i++)
        {
            Rect(cx, y, widths[i], h, grid);
            string t = texts[i];
            if (t.Length > 0)
            {
                if (header && StrokeFont.WidthMm(Clean(t), textH) > widths[i] - 2 && t.Contains(' '))
                {
                    List<string> parts = Wrap(t, widths[i] - 2, textH, true);
                    double lead = textH + 1.3;
                    double ty = y + h / 2 - (parts.Count - 1) * lead / 2 + textH / 2;
                    foreach (string p in parts)
                    {
                        TextFit(cx + widths[i] / 2, ty, p, textH, false, SheetTextAnchor.Middle, widths[i] - 1.6);
                        ty += lead;
                    }
                }
                else if (indentFirst && i == 0)
                    TextFit(cx + 6.5, y + h / 2 + textH / 2, t, textH, false, SheetTextAnchor.Start, widths[i] - 7.5);
                else
                    TextFit(cx + widths[i] / 2, y + h / 2 + textH / 2, t, textH, false, SheetTextAnchor.Middle, widths[i] - 1.6);
            }
            cx += widths[i];
        }
    }

    /// <summary>Title-block field: small label top-left, value below.</summary>
    public void Field(double x, double y, double w, double h, string label, string value)
    {
        Rect(x, y, w, h, Rule);
        Text(x + 1.5, y + 3.6, label, HSmall, false, SheetTextAnchor.Start);
        TextFit(x + 2, y + h - 1.6, value, HMed, false, SheetTextAnchor.Start, w - 4);
    }

    /// <summary>Filled arrowhead whose tip is at (x, y) and whose body trails back opposite to (dx, dy).</summary>
    private void Arrow(double x, double y, double dx, double dy)
    {
        const double len = 2.6, half = 0.7;
        double bx = x - dx * len, by = y - dy * len;
        Poly([new(x, y), new(bx - dy * half, by + dx * half), new(bx + dy * half, by - dx * half)], true, Thin, SheetColor.Black, "arrow");
    }

    /// <summary>Horizontal dimension between x1 and x2 on line y; extension lines start at yFrom.</summary>
    public void HDim(double x1, double x2, double y, double yFrom, string text, double h, double? textRightOf = null)
    {
        double dir = y >= yFrom ? 1 : -1;
        Line(x1, yFrom + dir * 1, x1, y + dir * 1.5, Thin, "dim");
        Line(x2, yFrom + dir * 1, x2, y + dir * 1.5, Thin, "dim");
        Line(x1, y, x2, y, Thin, "dim");
        Arrow(x1, y, -1, 0);
        Arrow(x2, y, 1, 0);
        if (StrokeFont.WidthMm(text, false, h) > Math.Abs(x2 - x1) - 8)
            Text(Math.Max(Math.Max(x1, x2), textRightOf ?? 0) + 3.5, y + h / 2, text, h, false, SheetTextAnchor.Start, null, 0, "dimtext");
        else
            Text((x1 + x2) / 2, y - 1.2, text, h, false, SheetTextAnchor.Middle, null, 0, "dimtext");
    }

    /// <summary>Vertical dimension between y1 (top) and y2 on line x; extension lines start at xFrom; text reads upward.</summary>
    public void VDim(double y1, double y2, double x, double xFrom, string text, double h)
    {
        double dir = x >= xFrom ? 1 : -1;
        Line(xFrom + dir * 1, y1, x + dir * 1.5, y1, Thin, "dim");
        Line(xFrom + dir * 1, y2, x + dir * 1.5, y2, Thin, "dim");
        Line(x, y1, x, y2, Thin, "dim");
        Arrow(x, y1, 0, -1);
        Arrow(x, y2, 0, 1);
        Text(x + 1.2 + h, (y1 + y2) / 2, text, h, false, SheetTextAnchor.Middle, null, 90, "dimtext");
    }

    public static string F(double v, string fmt) => v.ToString(fmt, CultureInfo.InvariantCulture);
}
