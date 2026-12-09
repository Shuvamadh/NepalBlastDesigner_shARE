using NepalBlastDesigner.Core;
using NepalBlastDesigner.Data;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Export;

// ENG-21 remainder: a detonator series is added by CSV import (user library), with no code change.
internal static class Eng21SeriesImportTests
{
    private const string Header = "SeriesId,Kind,DisplayName,Number,NominalMs,Source\n";

    private static string Rows(string id, string kind, int count, int step, string source = "Maker datasheet 2026") =>
        string.Concat(Enumerable.Range(1, count).Select(n => $"{id},{kind},Site MS series,{n},{n * step},{source}\n"));

    public static void Run()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nbd_eng21_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            // Shipped file round-trips through the importer except that its ids are reserved.
            CsvImportResult<DetonatorSeriesDefinition> shipped = DetonatorSeriesCsv.ParseStringWithErrors(
                File.ReadAllText(Path.Combine(VerifyMatrix.FindRepoRoot(), "src", "NepalBlastDesigner.Core", "Library", "detonator_series.csv")));
            Check.That(!shipped.CanImport && shipped.Errors.Any(e => e.Contains("shipped, generic or custom")), "Shipped ids are reserved.");

            // Valid series -> user library -> resolvable by id and usable by the plan.
            CsvImportResult<DetonatorSeriesDefinition> ok = DetonatorSeriesCsv.ParseStringWithErrors(Header + Rows("acme-ms30", "ShortDelay", 20, 30));
            Check.That(ok.CanImport && ok.Rows.Count == 1 && ok.Rows[0].Steps.Count == 20, "A valid series reads.");
            string file = Path.Combine(dir, "user_library.json");
            UserLibrary library = UserLibrary.Load(file);
            Check.That(library.TryAddDetonatorSeries(ok.Rows, out List<string> problems), "Adding a valid series works: " + string.Join("; ", problems));
            library.Save(file);
            try
            {
                UserLibrary.PublishFromFile(file);
                Check.That(DetonatorSeriesCatalog.ShortDelaySeries().Any(s => s.Id == "acme-ms30"), "The series appears in the MS picker list.");
                Check.That(!DetonatorSeriesCatalog.LongPeriodSeries().Any(s => s.Id == "acme-ms30"), "It does not appear in the LP list.");
                DesignInput input = TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.2, 6.5, 3.5);
                input.MsDetonatorSeriesId = "acme-ms30";
                Check.That(DetonatorSeriesCatalog.ResolveShortDelay(input).Id == "acme-ms30", "The series resolves by id.");
                BlastDesign design = DesignEngine.Calculate(input);
                DetonatorSeriesDefinition series = DetonatorSeriesCatalog.ResolveShortDelay(input);
                List<BlastHole> cut = [.. design.Pattern.Holes.Where(h => !h.IsEmpty && h.DelayNumber > 0 && h.DetonatorSeries == DetonatorSeries.ShortDelayMs25)];
                Check.That(cut.Count > 0, "The plan has short-delay holes.");
                Check.That(cut.All(h => series.TimeOf(h.DetonatorIntervalNumber) is double t && Math.Abs(t - h.DelayTimeMs) < 1e-9), "Every short-delay time comes from the imported series.");
                Check.That(design.Input.DetonatorSeriesSnapshot.Any(s => s.Id == "acme-ms30"), "The project keeps a copy of the imported series.");
                // A project opened where the user library lacks the series still resolves it from its copy.
                DetonatorSeriesCatalog.UserSeries = [];
                Check.That(DetonatorSeriesCatalog.ResolveShortDelay(design.Input).Id == "acme-ms30", "The project copy governs without the library row.");
            }
            finally { DetonatorSeriesCatalog.UserSeries = []; }

            // Bad rows -> nothing imported.
            string[] bad =
            [
                Header + Rows("bad-a", "ShortDelay", 3, 25) + "bad-a,ShortDelay,Site MS series,4,abc,Maker\n",       // not a number
                Header + Rows("bad-b", "ShortDelay", 3, 25) + "bad-b,ShortDelay,Site MS series,2,500,Maker datasheet 2026\n", // repeated number
                Header + Rows("bad-c", "ShortDelay", 3, 25) + "bad-c,LongPeriod,Site MS series,4,100,Maker datasheet 2026\n", // kind changes
                Header + Rows("generic-ms25", "ShortDelay", 3, 25),                                                      // reserved id
                Header + "bad-e,ShortDelay,Name,1,25,\n",                                                                // no source
                Header + "bad-f,ShortDelay,Name,1,-5,Maker\n",                                                           // negative time
                "SeriesId,Kind,DisplayName,Number\nx,ShortDelay,n,1\n",                                                  // columns missing
            ];
            foreach (string csv in bad)
            {
                CsvImportResult<DetonatorSeriesDefinition> r = DetonatorSeriesCsv.ParseStringWithErrors(csv);
                Check.That(!r.CanImport, "A bad file must not be importable: " + csv.Split('\n')[1]);
                DetonatorSeriesCatalog.UserSeries = [];
                UserLibrary untouched = UserLibrary.Load(Path.Combine(dir, "none.json"));
                Check.That(!r.TryCommit(untouched.DetonatorSeries) && untouched.DetonatorSeries.Count == 0, "Nothing is committed from a bad file.");
            }
            // A good series next to a bad one still imports nothing.
            CsvImportResult<DetonatorSeriesDefinition> mixed = DetonatorSeriesCsv.ParseStringWithErrors(Header + Rows("good-1", "LongPeriod", 5, 100) + "bad-x,ShortDelay,N,1,zz,S\n");
            Check.That(!mixed.CanImport && mixed.Errors.Count > 0, "One bad row blocks the whole file.");
            // The library refuses reserved ids and empty sources even if called directly.
            UserLibrary direct = new();
            Check.That(!direct.TryAddDetonatorSeries([new DetonatorSeriesDefinition(DetonatorSeriesCatalog.NonelMsId, "x", DetonatorSeriesKind.ShortDelay, [new(1, 25)], "s")], out _) && direct.DetonatorSeries.Count == 0,
                "A shipped id cannot be taken.");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}
