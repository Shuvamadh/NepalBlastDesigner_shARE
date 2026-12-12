using System.Globalization;
using System.Text;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Export;

// EXP-4: the drawing-sheet model, its scale rule, hole placement, title block and the vector PDF/SVG writers.
internal static class Exp4DrawingSheetTests
{
    private static BlastDesign Design(double width = 6.4, double height = 6.15)
    {
        DesignInput input = TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, width, height, 3.0);
        input.ProjectName = "Test Hydro (Stage 1) \\ Lot 2";
        input.TunnelName = "Headrace Adit";
        input.Chainage = "CH 1+250";
        input.DrawingNo = "DB-777";
        input.Revision = "C";
        input.PreparedBy = "A. Preparer";
        input.CheckedBy = "B. Checker";
        input.ApprovedBy = "C. Approver";
        input.DesignDate = new DateTime(2026, 11, 30);
        return DesignEngine.Calculate(input);
    }

    public static void All()
    {
        ScaleIsStandardAndProfileIsDrawnAtIt();
        HoleLandsAtExpectedSheetMillimetres();
        TitleBlockTextIsPresent();
        BlocksDoNotOverlapAndStayInsideTheFrame();
        PdfIsValidVectorWithXref();
        SvgIsWellFormedAndEscaped();
        ArcsReachBothBackends();
        StrokeFontCoversEverySheetCharacter();
        NoFilledHeaderBarsAndHeadingsAreTitleLines();
        ViewTitlesSitBelowTheirFrames();
        LineWeightsFollowTheRoleTable();
        WriteDemoSheetIfRequested();
        ExplosiveIsKeyedOnceAndNamedUnderTheTable();
    }

    private static void ExplosiveIsKeyedOnceAndNamedUnderTheTable()
    {
        BlastDesign design = Design();
        DrawingSheet sheet = DrawingSheetLayout.Build(design);
        string full = ProductStatus.NameWithStatus(design.Input.ExplosiveSnapshot);
        Check.That(sheet.Texts.Any(t => t.Text == "E1 = " + full), $"Key line 'E1 = {full}' missing from the sheet.");
        SheetRegion table = sheet.Regions.Single(r => r.Name == "ChargingTable");
        List<SheetText> cells = sheet.Texts.Where(t => t.Text.StartsWith("E1", StringComparison.Ordinal) && !t.Text.Contains('=')
            && t.X >= table.X && t.X <= table.Right && t.Y >= table.Y && t.Y <= table.Bottom).ToList();
        Check.That(cells.Count > 0, "No EXPLOSIVE cell carries the key E1.");
        Check.That(cells.All(t => t.Text.Length <= 12), "An EXPLOSIVE cell is longer than a short key plus size.");
        Check.That(!sheet.Texts.Any(t => t.Text.Contains(design.Input.ExplosiveSnapshot.ProductName, StringComparison.Ordinal) && !t.Text.StartsWith("E1 =", StringComparison.Ordinal)
            && t.Y >= table.Y && t.Y <= table.Bottom), "The product name is repeated inside the charging table.");
    }

    private static (double Left, double Top, double Right, double Bottom) Bounds(DrawingSheet sheet, string tag)
    {
        List<SheetPoint> pts = [];
        foreach (SheetPrimitive p in sheet.Items.Where(p => p.Tag == tag && p is not SheetText))
        {
            switch (p)
            {
                case SheetCircle c: pts.Add(new(c.Cx - c.R, c.Cy - c.R)); pts.Add(new(c.Cx + c.R, c.Cy + c.R)); break;
                case SheetPolyline pl: pts.AddRange(pl.Points); break;
                case SheetLine l: pts.Add(new(l.X1, l.Y1)); pts.Add(new(l.X2, l.Y2)); break;
            }
        }
        Check.That(pts.Count > 0, $"No primitive carries tag '{tag}'.");
        return (pts.Min(q => q.X), pts.Min(q => q.Y), pts.Max(q => q.X), pts.Max(q => q.Y));
    }

    private static void ScaleIsStandardAndProfileIsDrawnAtIt()
    {
        DrawingSheet small = DrawingSheetLayout.Build(Design(4.3, 4.0));
        DrawingSheet large = DrawingSheetLayout.Build(Design(8.6, 7.76));
        Check.That(DrawingSheetLayout.FaceScales.Contains(small.Face.ScaleDenominator), $"Small face scale 1:{small.Face.ScaleDenominator} is not a standard scale.");
        Check.That(DrawingSheetLayout.FaceScales.Contains(large.Face.ScaleDenominator), $"Large face scale 1:{large.Face.ScaleDenominator} is not a standard scale.");
        Check.That(small.Face.ScaleDenominator < large.Face.ScaleDenominator, "A larger tunnel must not get a larger drawing scale than a smaller one.");

        foreach (DrawingSheet sheet in new[] { small, large })
        {
            (double l, double t, double r, double b) = Bounds(sheet, "profile");
            SheetRegion face = sheet.Regions.Single(x => x.Name == "FaceView");
            Check.That(l >= face.X && r <= face.Right && t >= face.Y && b <= face.Bottom, "Profile leaves the face-view frame.");
            // Drawn profile width equals the extents at the stated scale (mm = m * 1000 / scale).
            double widthM = (r - l) * sheet.Face.ScaleDenominator / 1000.0;
            Check.That(widthM > 3.0 && widthM < 12.0, $"Implausible drawn profile width {widthM:0.00} m.");
        }
        // The chosen scale is the FIRST standard one that fits: the next-larger standard scale must not fit the same face box.
        int idx = Array.IndexOf(DrawingSheetLayout.FaceScales, large.Face.ScaleDenominator);
        if (idx > 0)
        {
            int smaller = DrawingSheetLayout.FaceScales[idx - 1];
            (double l, double t, double r, double b) = Bounds(large, "profile");
            double factor = large.Face.ScaleDenominator / (double)smaller;
            SheetRegion face = large.Regions.Single(x => x.Name == "FaceView");
            Check.That((r - l) * factor > face.W - 28 || (b - t) * factor > face.H - 35, "A larger standard scale would still have fit, so the first-fit rule was not applied.");
        }
    }

    private static void HoleLandsAtExpectedSheetMillimetres()
    {
        BlastDesign design = Design();
        DrawingSheet sheet = DrawingSheetLayout.Build(design);
        int checkedHoles = 0;
        foreach (BlastHole h in design.Pattern.Holes.Take(40))
        {
            (double l, double t, double r, double b) = Bounds(sheet, "hole:" + h.HoleId);
            double cx = (l + r) / 2, cy = (t + b) / 2;
            double ex = sheet.Face.OriginX + h.X * 1000.0 / sheet.Face.ScaleDenominator;
            double ey = sheet.Face.OriginY - h.Y * 1000.0 / sheet.Face.ScaleDenominator;
            Check.That(Math.Abs(cx - ex) < 0.05 && Math.Abs(cy - ey) < 0.05, $"Hole {h.HoleId} drawn at ({cx:0.###},{cy:0.###}) mm, expected ({ex:0.###},{ey:0.###}).");
            Check.That(sheet.Texts.Any(x => x.Tag == "holeno:" + h.HoleId && x.Text == h.HoleId), $"Hole number text missing for {h.HoleId}.");
            checkedHoles++;
        }
        Check.That(checkedHoles > 10, "Too few holes to test placement.");
        // Relative hole spacing at the stated scale: Y up on the face is Y down on the sheet.
        BlastHole a = design.Pattern.Holes.First(h => h.Y > design.Pattern.Holes.Min(q => q.Y) + 1);
        BlastHole c = design.Pattern.Holes.OrderBy(h => h.Y).First();
        double dyMm = Bounds(sheet, "hole:" + c.HoleId).Top - Bounds(sheet, "hole:" + a.HoleId).Top;
        Check.That(dyMm > 0, "Higher holes must be drawn higher up the sheet.");
    }

    private static void TitleBlockTextIsPresent()
    {
        BlastDesign design = Design();
        DrawingSheet sheet = DrawingSheetLayout.Build(design);
        HashSet<string> texts = sheet.Texts.Select(t => t.Text).ToHashSet();
        foreach (string expected in new[]
                 {
                     design.Input.ProjectName, "Headrace Adit", "CH 1+250", "DB-777", "C", "A. Preparer", "B. Checker", "C. Approver",
                     "2026-11-30", "1 of 1", $"FACE 1:{sheet.Face.ScaleDenominator} / LONG. 1:{sheet.SectionScaleDenominator}",
                     "BLAST ROUND - DRILLING AND CHARGING PLAN", "PROJECT", "REV.", "SHEET"
                 })
            Check.That(texts.Contains(expected), $"Title block text '{expected}' is missing.");
        Check.That(texts.Any(t => t.StartsWith("m / kg / ms", StringComparison.Ordinal)), "Units text missing.");
        Check.That(texts.Contains(design.TotalHoles.ToString(CultureInfo.InvariantCulture)), "Total holes not shown.");
        Check.That(texts.Contains(design.TotalExplosiveKg.ToString("0.00", CultureInfo.InvariantCulture) + " kg"), "Stored explosive total not shown.");
        Check.That(texts.Contains(design.SpecificCharge.ToString("0.00", CultureInfo.InvariantCulture) + " kg/m³"), "Stored specific charge not shown.");
        Check.That(sheet.Items.Any(i => i.Tag == "titleblock"), "Title block frame missing.");
        Check.That(texts.Any(t => t.StartsWith("Decision-support only.", StringComparison.Ordinal)), "The disclaimer note (engineer review) is missing from the sheet.");
        Check.That(texts.Any(t => t.StartsWith("Status:", StringComparison.Ordinal)), "The status note is missing from the sheet.");
        // The notes must stay above the signature row (they used to run into it on a full sheet).
        SheetRegion notes = sheet.Regions.First(r => r.Name == "Notes");
        foreach (SheetText t in sheet.Texts.Where(t => t.X > notes.X && t.X < notes.X + notes.W && t.Y > notes.Y))
        {
            bool inSignatureRow = sheet.Regions.First(r => r.Name == "Signatures") is { } sig && t.Y > sig.Y && t.Y < sig.Y + sig.H;
            if (t.Y <= notes.Y + notes.H || !inSignatureRow) continue;
            Check.That(t.Text is "PREPARED BY" or "CHECKED BY" or "APPROVED BY" or "SIGNATURE / DATE" or "A. Preparer" or "B. Checker" or "C. Approver",
                $"Note text '{t.Text}' runs into the signature row.");
        }
        TextInsideSheet(sheet);
    }

    private static void TextInsideSheet(DrawingSheet sheet)
    {
        foreach (SheetText t in sheet.Texts)
        {
            double w = StrokeFont.WidthMm(t.Text, t.HeightMm);
            double start = t.Anchor == SheetTextAnchor.Middle ? -w / 2 : t.Anchor == SheetTextAnchor.End ? -w : 0;
            double rad = t.RotationDeg * Math.PI / 180; // counter-clockwise as seen on the sheet
            foreach (double along in new[] { start, start + w })
            {
                double x = t.X + along * Math.Cos(rad), y = t.Y - along * Math.Sin(rad);
                Check.That(x >= 0 && x <= DrawingSheet.WidthMm && y >= 0 && y <= DrawingSheet.HeightMm, $"Text '{t.Text}' runs off the sheet.");
            }
        }
    }

    private static void BlocksDoNotOverlapAndStayInsideTheFrame()
    {
        foreach (DrawingSheet sheet in new[] { DrawingSheetLayout.Build(Design()), DrawingSheetLayout.Build(Design(8.6, 7.76)), DrawingSheetLayout.Build(DesignEngine.Calculate(TestInputs.Compact(CutMethod.Wedge))) })
        {
            IReadOnlyList<SheetRegion> r = sheet.Regions;
            Check.That(r.Count >= 9, "Expected face, longitudinal, charging, totals, legend, notes, signatures, revisions and title block regions.");
            for (int i = 0; i < r.Count; i++)
            {
                Check.That(r[i].X >= 25 && r[i].Y >= 12 && r[i].Right <= 408 && r[i].Bottom <= 285, $"Region {r[i].Name} leaves the inner frame.");
                for (int j = i + 1; j < r.Count; j++)
                    Check.That(!r[i].Overlaps(r[j]), $"Regions {r[i].Name} and {r[j].Name} overlap.");
            }
            TextInsideSheet(sheet);
        }
    }

    private static void PdfIsValidVectorWithXref()
    {
        DrawingSheet sheet = DrawingSheetLayout.Build(Design());
        byte[] pdf = DrawingSheetPdfWriter.BuildBytes(sheet);
        string s = Encoding.Latin1.GetString(pdf);
        Check.That(s.StartsWith("%PDF-", StringComparison.Ordinal), "PDF must start with %PDF-.");
        Check.That(s.TrimEnd().EndsWith("%%EOF", StringComparison.Ordinal), "PDF must end with %%EOF.");
        int sx = s.LastIndexOf("startxref", StringComparison.Ordinal);
        long xrefPos = long.Parse(s[(sx + 9)..].Split('\n', StringSplitOptions.RemoveEmptyEntries)[0].Trim(), CultureInfo.InvariantCulture);
        Check.That(string.CompareOrdinal(s, (int)xrefPos, "xref", 0, 4) == 0, "startxref does not point at the xref table.");
        string[] lines = s[(int)xrefPos..].Split('\n');
        string[] head = lines[1].Split(' ');
        int count = int.Parse(head[1], CultureInfo.InvariantCulture);
        Check.That(count >= 6, "Unexpected object count.");
        for (int i = 1; i < count; i++)
        {
            long off = long.Parse(lines[2 + i][..10], CultureInfo.InvariantCulture);
            Check.That(string.CompareOrdinal(s, (int)off, $"{i} 0 obj", 0, $"{i} 0 obj".Length) == 0, $"xref entry {i} does not point at '{i} 0 obj'.");
        }
        // EXP-7 + EXP-6: lettering is stroked; the only font is the standard Helvetica of the invisible text layer (render mode 3).
        Check.That(!s.Contains("/FontFile", StringComparison.Ordinal) && s.Split("/BaseFont").Length == 2, "EXP-7: the PDF must not embed or need any font beyond the invisible text layer.");
        Check.That(s.Contains("/MediaBox [0 0 1190.551 841.89", StringComparison.Ordinal), "A3 landscape media box missing.");
        // Vector content: paths, curves, dashes, text; parentheses and backslash in the project name are escaped.
        foreach (string op in new[] { " m\n", " l S\n", " c\n", "] 0 d\n", " l\nS\n", "1 J 1 j\n" })
            Check.That(s.Contains(op, StringComparison.Ordinal), $"PDF content stream lacks operator '{op.Trim()}'.");
        int shown = System.Text.RegularExpressions.Regex.Matches(s, @"BT /F1 [^\n]* Tj 0 Tr ET").Count;
        Check.That(shown > 0 && shown == s.Split(" Tj").Length - 1 && shown == s.Split(" 3 Tr ").Length - 1, "EXP-7: every text operator must be invisible (3 Tr); the visible lettering is stroked line work.");
        Check.That(!s.Contains("/Subtype /Image", StringComparison.Ordinal), "The sheet must be vector, not a raster image.");
    }

    private static void SvgIsWellFormedAndEscaped()
    {
        DrawingSheet sheet = DrawingSheetLayout.Build(Design());
        string svg = DrawingSheetSvgWriter.Build(sheet);
        System.Xml.Linq.XDocument doc = System.Xml.Linq.XDocument.Parse(svg);
        Check.That(doc.Root!.Name.LocalName == "svg" && doc.Root.Attribute("viewBox")!.Value == "0 0 420 297", "SVG root or viewBox is wrong.");
        Check.That(svg.Contains("Test Hydro (Stage 1) \\ Lot 2", StringComparison.Ordinal), "SVG lacks the project name.");
        Check.That(!svg.Contains("<text", StringComparison.Ordinal) && !svg.Contains("font-family", StringComparison.Ordinal), "EXP-7: SVG lettering must be stroked paths, not <text>.");
        Check.That(doc.Descendants().Count(e => e.Name.LocalName == "circle") > 50, "SVG should contain the hole symbols as circles.");
    }

    private static void ArcsReachBothBackends()
    {
        DrawingSheet sheet = new();
        sheet.Items.Add(new SheetArc(100, 100, 20, 0, 270, new SheetStroke(0.35, SheetColor.Black)));
        string pdf = Encoding.Latin1.GetString(DrawingSheetPdfWriter.BuildBytes(sheet));
        Check.That(pdf.Split(" c\n").Length - 1 == 3, "A 270 degree arc should be three Bezier segments.");
        Check.That(DrawingSheetSvgWriter.Build(sheet).Contains("<path d=\"M120 100 A20 20 0 1 0", StringComparison.Ordinal), "SVG arc path is wrong.");
    }

    private static IEnumerable<DrawingSheet> DemoSheets() =>
        [DrawingSheetLayout.Build(Design()), DrawingSheetLayout.Build(Design(8.6, 7.76)), DrawingSheetLayout.Build(DesignEngine.Calculate(TestInputs.Compact(CutMethod.Wedge)))];

    private static void StrokeFontCoversEverySheetCharacter()
    {
        foreach (DrawingSheet sheet in DemoSheets())
            foreach (SheetText t in sheet.Texts)
                foreach (char c in t.Text)
                    Check.That(StrokeFont.Covers(c), $"Sheet text '{t.Text}' uses '{c}' (U+{(int)c:X4}) which StrokeFont cannot draw.");
        foreach (char c in "\u00B2\u00B3\u00B0\u00D8\u00F8\u00B1\u00D7\u00B5\u2013\u00B7")
        {
            Check.That(StrokeFont.Covers(c), $"Composed glyph U+{(int)c:X4} missing.");
            Check.That(StrokeFont.Layout(c.ToString(), 0, 0, 2.5, SheetTextAnchor.Start).Count > 0, $"Composed glyph U+{(int)c:X4} draws nothing.");
        }
        Check.That(StrokeFont.Sanitize("a\u4E2Db") == "a?b", "Unknown characters must draw as '?'.");
        // Cap height maps to the requested millimetres; rotation 90 reads upward.
        List<StrokePath> h = StrokeFont.Layout("H", 10, 50, 5, SheetTextAnchor.Start);
        double top = h.SelectMany(p => p.Points).Min(q => q.Y), bottom = h.SelectMany(p => p.Points).Max(q => q.Y);
        Check.That(Math.Abs((bottom - top) - 5) < 1e-6 && Math.Abs(bottom - 50) < 1e-6, "Cap height of 'H' must equal the requested height on the baseline.");
        List<StrokePath> up = StrokeFont.Layout("H", 10, 50, 5, SheetTextAnchor.Start, 90);
        Check.That(up.SelectMany(p => p.Points).Min(q => q.X) < 10 - 4.9, "Rotated lettering must rise upward with its caps to the left.");
        double wMid = StrokeFont.WidthMm("MM", 5);
        List<StrokePath> mid = StrokeFont.Layout("MM", 100, 50, 5, SheetTextAnchor.Middle);
        Check.That(Math.Abs(mid.SelectMany(p => p.Points).Min(q => q.X) - (100 - wMid / 2)) < 1.0, "Centre anchoring is off.");
    }

    private static void NoFilledHeaderBarsAndHeadingsAreTitleLines()
    {
        foreach (DrawingSheet sheet in DemoSheets())
        {
            foreach (SheetPolyline pl in sheet.Items.OfType<SheetPolyline>().Where(p => p.Fill is not null && p.Tag != "scalebar" && !p.Tag.StartsWith("arrow", StringComparison.Ordinal)
                                                 && !p.Tag.StartsWith("hole:", StringComparison.Ordinal) && !p.Tag.StartsWith("legend:", StringComparison.Ordinal) && p.Tag != "groupglyph"))
            {
                double minX = pl.Points.Min(q => q.X), maxX = pl.Points.Max(q => q.X), minY = pl.Points.Min(q => q.Y), maxY = pl.Points.Max(q => q.Y);
                foreach (SheetText t in sheet.Texts)
                    Check.That(!(t.X >= minX && t.X <= maxX && t.Y >= minY && t.Y <= maxY && pl.Fill != SheetColor.White),
                        $"Text '{t.Text}' sits on a filled rectangle: tables use ruled lines, not filled bars.");
            }
            Check.That(!sheet.Items.OfType<SheetPolyline>().Any(p => p.Fill is { } f && (f == SheetColor.LightGrey || f == SheetColor.DarkGrey)), "No grey filled header bars allowed.");
            // Each block heading is a capitals title line with an underline directly beneath it.
            foreach (string h in new[] { "CHARGING TABLE BY HOLE GROUP", "ROUND TOTALS", "LEGEND", "NOTES", "LENGTH AND TOE DEPTH BY GROUP" })
            {
                SheetText? t = sheet.Texts.FirstOrDefault(x => x.Text == h);
                Check.That(t is not null, $"Block heading '{h}' missing.");
                Check.That(Math.Abs(t!.HeightMm - 3.5) < 1e-9, $"Heading '{h}' must be 3.5 mm.");
                Check.That(sheet.Items.OfType<SheetLine>().Any(l => l.Tag == "blocktitle-rule" && l.Y1 > t.Y && l.Y1 < t.Y + 2.5 && Math.Abs(l.X1 - (t.X - 0.5)) < 0.01), $"Heading '{h}' is not underlined.");
            }
            // Units keep their case.
            Check.That(sheet.Texts.Any(t => t.Text.EndsWith(" kg", StringComparison.Ordinal)) && !sheet.Texts.Any(t => t.Text.Contains(" KG", StringComparison.Ordinal)), "Units must never be upper-cased.");
        }
    }

    private static void ViewTitlesSitBelowTheirFrames()
    {
        foreach (DrawingSheet sheet in DemoSheets())
        {
            foreach ((string region, string title) in new[] { ("FaceView", "FACE VIEW - LOOKING IN DIRECTION OF ADVANCE"), ("LongitudinalView", "LONGITUDINAL VIEW") })
            {
                SheetRegion r = sheet.Regions.Single(x => x.Name == region);
                SheetText t = sheet.Texts.First(x => x.Tag == "viewtitle" && x.Text.StartsWith(title, StringComparison.Ordinal));
                Check.That(t.Y - t.HeightMm > r.Bottom, $"{region} title must sit entirely below the view frame.");
                Check.That(t.Anchor == SheetTextAnchor.Middle && Math.Abs(t.X - (r.X + r.W / 2)) < 1e-6, $"{region} title must be centred under its view.");
                Check.That(t.HeightMm >= 3.5 && t.HeightMm <= 5.0, $"{region} title height {t.HeightMm} outside 3.5-5 mm.");
                Check.That(sheet.Items.OfType<SheetLine>().Any(l => l.Tag == "viewtitle-rule" && l.Y1 > t.Y && Math.Abs((l.X1 + l.X2) / 2 - t.X) < 1e-6), $"{region} title is not underlined.");
                SheetText sub = sheet.Texts.First(x => x.Tag == "viewsub" && Math.Abs(x.X - t.X) < 1e-6 && x.Y > t.Y && x.Y < t.Y + 12);
                Check.That(sub.Text.StartsWith("SCALE 1:", StringComparison.Ordinal) && Math.Abs(sub.HeightMm - 2.5) < 1e-9, $"{region} needs a 2.5 mm 'SCALE 1:n' line.");
            }
        }
    }

    private static void LineWeightsFollowTheRoleTable()
    {
        DrawingSheet sheet = DrawingSheetLayout.Build(Design());
        Check.That(sheet.Items.OfType<SheetPolyline>().Any(p => p.Tag == "border-inner" && p.Stroke!.WidthMm == 0.7), "Sheet border must be 0.7 mm.");
        Check.That(sheet.Items.OfType<SheetPolyline>().Any(p => p.Tag == "titleblock-frame" && p.Stroke!.WidthMm == 0.7), "Title block outer must be 0.7 mm.");
        Check.That(sheet.Items.OfType<SheetPolyline>().Any(p => p.Tag == "profile" && p.Stroke!.WidthMm == 0.5), "Profile outline must be 0.5 mm.");
        Check.That(sheet.Items.OfType<SheetPolyline>().Any(p => p.Tag == "face-frame" && p.Stroke!.WidthMm == 0.35), "View frames must be 0.35 mm.");
        SheetLine cl = sheet.Items.OfType<SheetLine>().First(l => l.Tag == "centre-line");
        Check.That(cl.Stroke.WidthMm == 0.18 && cl.Stroke.DashMm is { Length: 4 } && cl.Stroke.Color == SheetColor.Blue, "Centre-line must be a blue 0.18 mm chain line.");
        Check.That(sheet.Texts.Where(t => t.Tag.StartsWith("holeno:", StringComparison.Ordinal)).All(t => t.HeightMm >= 1.8 - 1e-6), "Hole labels must be at least 1.8 mm.");
        Check.That(sheet.Texts.All(t => t.HeightMm >= 1.8 - 1e-6), "No sheet text may be smaller than 1.8 mm.");
    }

    /// <summary>Set EXP7_OUT to a directory to get the demo sheet as SVG and PDF for visual review.</summary>
    private static void WriteDemoSheetIfRequested()
    {
        string? dir = Environment.GetEnvironmentVariable("EXP7_OUT");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        DrawingSheet sheet = DrawingSheetLayout.Build(Design());
        DrawingSheetSvgWriter.Write(Path.Combine(dir, "sheet.svg"), sheet);
        DrawingSheetPdfWriter.Write(Path.Combine(dir, "sheet.pdf"), sheet);
    }
}
