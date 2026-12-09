using System.Globalization;
using System.Text;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

namespace NepalBlastDesigner.Export;

/// <summary>Text report on A4 pages. EXP-6: long lines are wrapped, the content continues on further pages (it used to run
/// off the first one), and every page carries the status, the version, the library version and the full disclaimer.</summary>
public static class PdfReportExporter
{
    private const double PageWidth = 595, PageHeight = 842, Margin = 50, Top = 800, Leading = 14, FontSize = 10, FootSize = 7, FootLeading = 9;
    private const double MmPerPoint = 25.4 / 72.0;

    public static void Write(string path, BlastDesign design) => File.WriteAllBytes(path, BuildBytes(design));

    public static byte[] BuildBytes(BlastDesign design)
    {
        List<string> footer = [.. OutputStamp.Lines(design).SelectMany(l => Wrap(l, FootSize))];
        double bottom = 30 + footer.Count * FootLeading + 16;
        int perPage = (int)((Top - bottom) / Leading) + 1;
        List<string[]> pages = [.. BuildLines(design).SelectMany(l => Wrap(l, FontSize)).Chunk(perPage)];

        List<string> objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{string.Join(' ', pages.Select((_, i) => $"{5 + i * 2} 0 R"))}] /Count {pages.Count} >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold >>"
        ];
        for (int i = 0; i < pages.Count; i++)
        {
            string content = PageContent(pages[i], footer, OutputStamp.Watermark(design), i + 1, pages.Count);
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PageWidth} {PageHeight}] /Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {6 + i * 2} 0 R >>");
            objects.Add($"<< /Length {Encoding.ASCII.GetByteCount(content)} >>\nstream\n{content}\nendstream");
        }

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
        Put($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return ms.ToArray();
    }

    private static List<string> BuildLines(BlastDesign design)
    {
        List<string> lines =
        [
            $"{Branding.ProductName} Blast Design Report",
            OutputStamp.StatusLine(design),
            $"Project: {design.Input.ProjectName}",
            $"Tunnel/Shaft: {design.Input.TunnelName}",
            $"Chainage: {design.Input.Chainage}",
            $"Drawing: {design.Input.DrawingNo} Rev. {design.Input.Revision}",
            $"Prepared: {design.Input.PreparedBy} / Checked: {design.Input.CheckedBy} / Approved: {DesignApproval.ApproverText(design)}",
            $"Geometry: {design.Input.GeometryType}",
            $"Blast design method: {design.Input.BlastDesignMethod}",
            $"Supported cuts by method: {BlastDesignMethodCatalog.SupportedCutsText(design.Input.BlastDesignMethod)}",
            $"Cut method: {BlastDesignMethodCatalog.DisplayCut(design.CutMethodUsed)}",
            $"Face centre XYZ: {F(design.Input.FaceCenterX())}, {F(design.Input.FaceCenterY())}, {F(design.Input.FaceCenterZ())}",
            $"Face area: {F(design.FaceArea, 2)} m2",
            $"Advance: {F(design.Input.Advance, 2)} m",
            $"Total holes: {design.TotalHoles}",
            $"Total explosive: {F(design.TotalExplosiveKg, 2)} kg",
            $"Specific charge: {F(design.SpecificCharge, 2)} kg/m3",
            $"Specific drilling: {F(design.SpecificDrilling, 2)} m/m3",
            $"Specific hole: {F(design.SpecificHole, 3)} hole/m3",
            $"Charge concentration: {F(design.ChargeConcentration, 3)} kg/m",
            $"Max charge per delay: {F(design.MaxChargePerDelayActual, 2)} kg",
            $"Estimated PPV: {F(design.PpvEstimate, 2)} mm/s (limit {F(design.PpvLimit, 1)} mm/s)",
            "",
            $"Warnings: {design.Warnings.Count}"
        ];
        lines.AddRange(design.Warnings.OrderByDescending(w => w.Severity).Select(w => $"{w.Code} [{w.Severity}] {w.Message} {w.Recommendation}"));
        lines.AddRange(["", "Zone output details:"]);
        lines.AddRange(DesignEngine.SummarizePatternZones(design).Select(z =>
            $"{z.Zone} - {z.Subsection}: holes={z.HoleCount}, B={F(z.BurdenM, 2)}m, S={F(z.SpacingM, 2)}m, charge/hole={F(z.AverageChargeKg, 2)}kg, total={F(z.TotalChargeKg, 2)}kg"));
        lines.AddRange(["", "Hole schedule:"]);
        lines.AddRange(design.Pattern.Holes.Select(h =>
            $"{h.HoleId} {h.Group} X={F(h.X)} Y={F(h.Y)} L={F(h.Length, 2)}m Charge={F(h.ChargeKg, 2)}kg {DelayReviewCsvExporter.FormatDetonatorLabel(h)} ({F(h.DelayTimeMs, 0)} ms)"));
        return lines;
    }

    private static string PageContent(IEnumerable<string> lines, IReadOnlyList<string> footer, string watermark, int page, int pages)
    {
        StringBuilder sb = new();
        if (watermark.Length > 0)
        {
            double size = watermark.Length > 6 ? 84 : 130;
            double half = HelveticaMetrics.WidthMm(watermark, true, size * 0.718 * MmPerPoint) / MmPerPoint / 2;
            double c = Math.Cos(Math.PI / 4);
            sb.Append(CultureInfo.InvariantCulture, $"q 1 0.85 0.85 rg BT /F2 {N(size)} Tf {N(c)} {N(c)} {N(-c)} {N(c)} {N(PageWidth / 2 - half * c)} {N(PageHeight / 2 - half * c)} Tm ({PdfEscape(watermark)}) Tj ET Q\n");
        }
        sb.Append($"BT\n/F1 {N(FontSize)} Tf\n{N(Margin)} {N(Top)} Td\n{N(Leading)} TL\n");
        foreach (string line in lines) sb.Append('(').Append(PdfEscape(Ascii(line))).Append(") Tj\nT*\n");
        sb.Append("ET\n");
        double y = 30 + (footer.Count - 1) * FootLeading;
        sb.Append($"0.6 G 0.5 w {N(Margin)} {N(y + 11)} m {N(PageWidth - Margin)} {N(y + 11)} l S\n");
        sb.Append($"BT\n/F1 {N(FootSize)} Tf\n{N(Margin)} {N(y)} Td\n{N(FootLeading)} TL\n");
        foreach (string line in footer) sb.Append('(').Append(PdfEscape(Ascii(line))).Append(") Tj\nT*\n");
        sb.Append($"ET\nBT\n/F1 {N(FootSize)} Tf\n{N(PageWidth - Margin - 50)} 18 Td\n(Page {page} of {pages}) Tj\nET");
        return sb.ToString();
    }

    private static List<string> Wrap(string text, double fontSize)
    {
        double capMm = fontSize * 0.718 * MmPerPoint, widthMm = (PageWidth - 2 * Margin) * MmPerPoint;
        if (string.IsNullOrWhiteSpace(text)) return [""];
        List<string> lines = [];
        string current = "";
        foreach (string word in Ascii(text).Split([' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            string trial = current.Length == 0 ? word : current + " " + word;
            if (current.Length > 0 && HelveticaMetrics.WidthMm(trial, false, capMm) > widthMm) { lines.Add(current); current = word; }
            else current = trial;
        }
        lines.Add(current);
        return lines;
    }

    private static string N(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    private static string PdfEscape(string value) => value.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
    private static string Ascii(string value) => new(value.Select(c => c is >= ' ' and <= '~' ? c : c is '\r' or '\n' or '\t' ? ' ' : '?').ToArray());
    private static string F(double value, int digits = 3) => value.ToString("F" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}
