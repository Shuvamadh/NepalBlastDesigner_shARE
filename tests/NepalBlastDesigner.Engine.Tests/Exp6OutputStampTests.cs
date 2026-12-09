using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Data;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Export;

// EXP-5 / EXP-6: the approval status is real, and every output carries status, build, library version and full disclaimer.
internal static class Exp6OutputStampTests
{
    private static BlastDesign Design()
    {
        DesignInput input = TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0);
        BlastDesign design = DesignEngine.Calculate(input);
        design.Input.ExplosiveSnapshot.VerificationStatus = VerificationStatus.DatasheetVerified;
        design.Warnings.RemoveAll(w => w.Severity == WarningSeverity.Error);
        return design;
    }

    private static BlastDesign With(ApprovalStatus status, bool error = false)
    {
        BlastDesign design = Design();
        if (status != ApprovalStatus.Draft) DesignApproval.Set(design, status, "A. Engineer", "checked", new DateTime(2026, 12, 5));
        if (error) design.Warnings.Add(new("W119", WarningSeverity.Error, "Test error.", "Fix it."));
        return design;
    }

    public static void All()
    {
        ApprovalRules();
        ApprovalSurvivesSaveAndOlderApprovalsDoNot();
        EveryOutputCarriesTheFourItemsAndTheRightStamp();
        LibraryExportsStillRoundTrip();
        EveryCsvFileOfTheSetCarriesTheItemsAndImportsBack();
        PdfReportHasNoLostLines();
    }

    private static bool Refused(Action action)
    {
        try { action(); return false; }
        catch (InvalidOperationException) { return true; }
    }

    private static void ApprovalRules()
    {
        BlastDesign design = With(ApprovalStatus.Approved);
        Check.That(DesignApproval.IsApproved(design) && DesignApproval.Stamp(design) == "", "A clean, named approval must hold and carry no stamp.");
        Check.That(DesignApproval.Stamp(With(ApprovalStatus.Draft)) == "DRAFT" && DesignApproval.Stamp(With(ApprovalStatus.PendingReview)) == "DRAFT", "An unapproved design must be stamped DRAFT.");
        Check.That(DesignApproval.Stamp(With(ApprovalStatus.Approved, error: true)) == "NOT READY", "An error must beat an approval.");
        BlastDesign free = With(ApprovalStatus.Draft);
        free.RequiresApproval = false;
        Check.That(DesignApproval.Stamp(free) == "", "A project that does not require approval has no DRAFT stamp.");
        free.Warnings.Add(new("W119", WarningSeverity.Error, "x", "y"));
        Check.That(DesignApproval.Stamp(free) == "NOT READY", "Errors are stamped whether or not the project requires approval.");

        Check.That(Refused(() => DesignApproval.Set(free, ApprovalStatus.Approved, "A", "", DateTime.Today)), "A design with errors must not be approved.");
        BlastDesign template = Design();
        template.Input.ExplosiveSnapshot.VerificationStatus = VerificationStatus.TemplateUnverified;
        Check.That(Refused(() => DesignApproval.Set(template, ApprovalStatus.Approved, "A", "", DateTime.Today)), "OD-22: a design with a template product must not be approved.");
        Check.That(Refused(() => DesignApproval.Set(Design(), ApprovalStatus.Approved, " ", "", DateTime.Today)), "An approval needs a name.");

        BlastDesign edited = DesignTotals.Recalculate(design);
        Check.That(edited.ApprovalStatus == ApprovalStatus.Draft && edited.ApprovalBy == "" && edited.ApprovalDate is null, "A hole edit must drop the approval with its name and date.");
    }

    private static void ApprovalSurvivesSaveAndOlderApprovalsDoNot()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nbd_exp5_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            BlastDesign design = With(ApprovalStatus.Approved);
            string path = Path.Combine(dir, "p.nbdproj");
            LocalProjectStore store = new();
            store.SaveProjectAsync(path, new ProjectDocument { Designs = [design] }).GetAwaiter().GetResult();
            BlastDesign back = store.LoadProjectAsync(path).GetAwaiter().GetResult().Designs[0];
            Check.That(DesignApproval.IsApproved(back) && back.ApprovalNote == "checked" && DesignApproval.StatusText(back) == DesignApproval.StatusText(design), "The approval must survive save and open.");

            JsonObject root = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            root["Version"] = "1.7";
            foreach (string name in new[] { "ApprovalBy", "ApprovalDate", "ApprovalNote", "RequiresApproval" }) root["Designs"]![0]!.AsObject().Remove(name);
            File.WriteAllText(path, root.ToJsonString());
            BlastDesign old = store.LoadProjectAsync(path).GetAwaiter().GetResult().Designs[0];
            Check.That(old.ApprovalStatus == ApprovalStatus.Approved && !DesignApproval.IsApproved(old) && DesignApproval.Stamp(old) == "DRAFT",
                "An approval without name and date (files up to 1.7) must count as a draft.");
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>Letters and digits only, so line breaks, PDF operators and markup between words do not matter.</summary>
    private static string Squash(string text) => Regex.Replace(text, "[^A-Za-z0-9]+", "");

    private static string PdfText(byte[] pdf) =>
        string.Concat(Regex.Matches(Encoding.Latin1.GetString(pdf), @"\(((?:\\.|[^\\)])*)\) Tj").Select(m => m.Groups[1].Value + " "));

    private static void EveryOutputCarriesTheFourItemsAndTheRightStamp()
    {
        foreach ((BlastDesign design, string stamp) in new[]
        {
            (With(ApprovalStatus.Draft), "DRAFT"), (With(ApprovalStatus.PendingReview), "DRAFT"),
            (With(ApprovalStatus.Approved), ""), (With(ApprovalStatus.Approved, error: true), "NOT READY")
        })
        {
            string dir = Path.Combine(Path.GetTempPath(), "nbd_exp6_" + Guid.NewGuid().ToString("N"));
            try
            {
                IReadOnlyList<string> files = ReportSetExporter.Write(Path.Combine(dir, "r"), design, [], SeedData.Explosives(), SeedData.NepalRockUnits(), []);
                Check.That(files.Count == 14, $"Expected 14 files in the report set, got {files.Count}.");
                Dictionary<string, string> outputs = files.ToDictionary(f => Path.GetFileName(f)!, f => f.EndsWith(".pdf") ? PdfText(File.ReadAllBytes(f)) : File.ReadAllText(f));
                DrawingSheet sheet = DrawingSheetLayout.Build(design);
                outputs["sheet.pdf"] = PdfText(DrawingSheetPdfWriter.BuildBytes(sheet));
                outputs["sheet.svg"] = string.Join(' ', Regex.Matches(DrawingSheetSvgWriter.Build(sheet), "<(?:text|title)[^>]*>([^<]*)</(?:text|title)>").Select(m => m.Groups[1].Value));

                foreach ((string name, string text) in outputs)
                {
                    string squashed = Squash(text);
                    foreach (string item in new[] { DesignApproval.StatusText(design), BuildInfo.Display, LibraryInfo.Version, Branding.DisclaimerText })
                        Check.That(squashed.Contains(Squash(item), StringComparison.Ordinal), $"{name} ({stamp}): missing '{item}'.");
                    if (name.EndsWith(".csv")) continue; // a table has no stamp across it; its status line says the same
                    string upper = name.EndsWith(".json") ? JsonDocument.Parse(text).RootElement.GetProperty("stamp").GetString()! : text;
                    if (stamp.Length > 0) Check.That(Regex.IsMatch(upper, $@"\b{stamp}\b"), $"{name}: the {stamp} stamp is missing.");
                    Check.That(stamp == "DRAFT" || !Regex.IsMatch(upper, @"\bDRAFT\b"), $"{name}: unexpected DRAFT stamp.");
                    Check.That(stamp == "NOT READY" || !Regex.IsMatch(upper, @"\bNOT READY\b"), $"{name}: unexpected NOT READY stamp.");
                }
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }
    }

    private static void LibraryExportsStillRoundTrip()
    {
        BlastDesign design = Design();
        CsvImportResult<ExplosiveProduct> products = ExplosiveCsvExporter.ParseStringWithErrors(OutputStamp.WithCsvTrailer(ExplosiveCsvExporter.BuildString(SeedData.Explosives()), design));
        Check.That(products.Errors.Count == 0 && products.Rows.Count == SeedData.Explosives().Count, $"The trailer must be skipped on import: {products.ErrorSummary()}");
        CsvImportResult<NepalRockUnit> rocks = NepalRockUnitCsvExporter.ParseStringWithErrors(OutputStamp.WithCsvTrailer(NepalRockUnitCsvExporter.BuildString(SeedData.NepalRockUnits()), null));
        Check.That(rocks.Errors.Count == 0 && rocks.Rows.Count == SeedData.NepalRockUnits().Count, $"Rock units: {rocks.ErrorSummary()}");
    }

    /// <summary>Real files written by the CSV exporters: the four items are in each, and the importers still read them.</summary>
    private static void EveryCsvFileOfTheSetCarriesTheItemsAndImportsBack()
    {
        BlastDesign design = With(ApprovalStatus.Approved);
        string dir = Path.Combine(Path.GetTempPath(), "nbd_exp6csv_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            IReadOnlyList<string> files = ReportSetExporter.WriteCsvSet(Path.Combine(dir, "r"), design, [], SeedData.Explosives(), SeedData.NepalRockUnits(), []);
            Check.That(files.Count >= 9, $"Expected the CSV set, got {files.Count} files.");
            foreach (string file in files)
            {
                string squashed = Squash(File.ReadAllText(file));
                foreach (string item in new[] { DesignApproval.StatusText(design), BuildInfo.Display, LibraryInfo.Version, Branding.DisclaimerText })
                    Check.That(squashed.Contains(Squash(item), StringComparison.Ordinal), $"{Path.GetFileName(file)}: missing '{item}'.");
            }
            string products = Path.Combine(dir, "r_explosive_library.csv"), rocks = Path.Combine(dir, "r_nepal_rock_units.csv");
            CsvImportResult<ExplosiveProduct> p = ExplosiveCsvExporter.ReadWithErrors(products);
            Check.That(p.Errors.Count == 0 && p.Rows.Count == SeedData.Explosives().Count, $"Exported explosive CSV did not import: {p.ErrorSummary()}");
            CsvImportResult<NepalRockUnit> r = NepalRockUnitCsvExporter.ReadWithErrors(rocks);
            Check.That(r.Errors.Count == 0 && r.Rows.Count == SeedData.NepalRockUnits().Count, $"Exported rock CSV did not import: {r.ErrorSummary()}");
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    private static void PdfReportHasNoLostLines()
    {
        BlastDesign design = Design();
        byte[] pdf = PdfReportExporter.BuildBytes(design);
        string text = PdfText(pdf), raw = Encoding.Latin1.GetString(pdf);
        foreach (BlastHole hole in design.Pattern.Holes)
            Check.That(text.Contains($"{hole.HoleId} {hole.Group} X=", StringComparison.Ordinal), $"The PDF report lost hole {hole.HoleId}.");
        int pages = Regex.Matches(raw, "/Type /Page ").Count;
        Check.That(pages > 1 && raw.Contains($"/Count {pages} ", StringComparison.Ordinal), $"Expected several pages, got {pages}.");
        foreach (Match m in Regex.Matches(raw, @"^(\d{10}) 00000 n ", RegexOptions.Multiline))
            Check.That(Regex.IsMatch(raw.AsSpan(int.Parse(m.Groups[1].Value), 12), @"^\d+ 0 obj"), "A cross-reference offset does not point to an object.");
    }
}
