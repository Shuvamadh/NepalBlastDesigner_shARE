using System.Reflection;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Data;
using NepalBlastDesigner.Export;

// DAT-5: the shipped library is data. The CSV files embedded in Core match the manifest (count and hash),
// load without errors, equal the rows the C# seed code held before the move (apart from the makers' names
// removed from templates), and the manifest version is what every sheet and About print.
internal static class Dat5LibraryTests
{
    private static readonly string[] Makers = ["Orica", "Dyno Nobel", "MAXAM", "AEL", "Enaex", "Powergel", "Emulite", "Nonel", "Exel"];

    public static void ManifestMatchesEmbeddedFiles()
    {
        LibraryManifest manifest = LibraryData.Verify(); // throws LibraryIntegrityException on any mismatch
        Check.That(manifest.Files.Count == 6, "Six library files expected.");
        foreach (LibraryFileEntry entry in manifest.Files)
        {
            string text = LibraryManifest.ReadEmbeddedText(entry.Name) ?? throw new InvalidOperationException(entry.Name + " not embedded");
            Check.That(LibraryManifest.HashText(text) == entry.Sha256, $"{entry.Name}: hash differs from the manifest.");
            Check.That(LibraryManifest.HashText(text.Replace("\r\n", "\n").Replace("\n", "\r\n")) == entry.Sha256, $"{entry.Name}: a CRLF checkout must hash the same.");
            Check.That(LibraryManifest.HashText(text + " ") != entry.Sha256, $"{entry.Name}: an edited file must change the hash.");
        }
        Check.That(LibraryManifest.EmbeddedFileNames().SequenceEqual(manifest.Files.Select(f => f.Name).OrderBy(n => n, StringComparer.Ordinal)),
            "Every embedded data file must be listed in the manifest.");
        Check.That(LibraryInfo.Version == manifest.Version && LibraryInfo.Version.Length > 0, "LibraryInfo.Version must come from the manifest.");
        Check.That(OutputStamp.LibraryLine.EndsWith(manifest.Version, StringComparison.Ordinal), "Sheets must print the manifest version.");
        Check.That(System.Text.RegularExpressions.Regex.IsMatch(LibraryInfo.Date, @"^\d{4}-\d{2}-\d{2}$"), "Manifest date must be ISO 8601.");
    }

    public static void LibrariesLoadAndKeepTheirRows()
    {
        List<ExplosiveProduct> products = SeedData.Explosives();
        Check.That(products.Count == 14 && products.Select(p => p.Id).SequenceEqual(Enumerable.Range(1, 14)), "14 seeded explosives with ids 1-14.");
        Check.That(products[0].ProductName == "Cartridge emulsion - verify datasheet" && products[0].Density == 1150 && products[0].SpecificEnergy == 3.2 && products[0].VOD == 4500,
            "Explosive 1 values changed.");
        Check.That(products[10].IsUserDefined && products[10].VerificationStatus == VerificationStatus.UserDefined, "Explosive 11 is the user-defined row.");
        ExplosiveProduct sp = products[13];
        Check.That(sp.ProductName == "Superpower 80 40 x 300 mm" && sp.CartridgeMass == 0.39 && sp.RWS == 100 && sp.RBS == 140 && sp.VOD == 3500
                   && sp.VerificationStatus == VerificationStatus.DatasheetVerified && sp.DatasheetReference.Contains("EX-1866") && sp.SpecificEnergy == 0,
            "Datasheet row 14 changed.");
        Check.That(ExplosiveCatalog.DatasheetProducts(12).Select(p => p.Id).SequenceEqual([12, 13, 14]), "DatasheetProducts must stay ids 12-14.");

        IReadOnlyList<ExplosiveProduct> presets = NepalStandardsCatalog.ExplosivePresets();
        Check.That(presets.Count == 4 && presets[1].CartridgeDiameter == 32 && presets[1].Density == 1185 && presets[1].VOD == 4450 && presets[1].RWS == 117
                   && presets[3].ExplosiveType == ExplosiveType.ANFO && !presets[3].WetHoleSuitable && presets.All(p => p.Manufacturer == "Template"),
            "Preset rows changed.");

        List<NepalRockUnit> units = SeedData.NepalRockUnits();
        Check.That(units.Count == 4 && units[1].RockType == RockType.Phyllite && units[1].UCS == 35 && units[1].QValue == 1.5 && units[1].SqueezingRisk && units[2].JointSpacing == 0.8,
            "Nepal rock unit rows changed.");

        Check.That(RockCatalog.All.Count == 13 && RockCatalog.Find("np-quartzite-robang") is { UcsMpa: 190, Mi: 20 } q && Math.Abs(q.DensityGcm3!.Value - 2.785) < 1e-9
                   && RockCatalog.Find("generic-granite") is { UcsMpa: null, Mi: 32 } && RockCatalog.Find("np-augen-gneiss-higher-himalaya")!.UcsMpa == 233.5,
            "Rock catalogue rows changed.");
        Check.That(RockCatalog.All.All(r => r.Source.Length > 0), "Every rock row names its source.");

        Check.That(DrillRigCatalog.All.Count == 11 && DrillRigCatalog.Find("sandvik-dd311") is { Booms: 1, MaxHoleDepthM: 4.66, MaxCoverageM2: 40 }
                   && DrillRigCatalog.Find("atlascopco-bbc16w") is { Equipment: DrillingEquipment.Jackhammer, Booms: 0, MaxCoverageM2: null }
                   && DrillRigCatalog.Find("epiroc-boomer-s1")!.MinHoleDiameterMm is null, "Drill rig rows changed.");

        DetonatorSeriesDefinition ms = DetonatorSeriesCatalog.ShortDelaySeries().Single(s => s.Id == DetonatorSeriesCatalog.NonelMsId);
        DetonatorSeriesDefinition lp = DetonatorSeriesCatalog.LongPeriodSeries().Single(s => s.Id == DetonatorSeriesCatalog.NonelLpId);
        Check.That(ms.Steps.Count == 20 && ms.TimeOf(20) == 500 && lp.Steps.Count == 13 && lp.TimeOf(0) == 25 && lp.TimeOf(12) == 1200 && lp.Source.Contains("2A-05"),
            "Shipped detonator series changed.");
        Check.That(DetonatorSeriesCatalog.ShortDelaySeries().Select(s => s.Id).SequenceEqual([DetonatorSeriesCatalog.GenericMsId, DetonatorSeriesCatalog.NonelMsId, DetonatorSeriesCatalog.CustomMsId]),
            "MS list order: generic, shipped, custom.");
        Check.That(DetonatorSeriesCatalog.LongPeriodSeries().Select(s => s.Id).SequenceEqual([DetonatorSeriesCatalog.GenericLpId, DetonatorSeriesCatalog.NonelLpId, DetonatorSeriesCatalog.CustomLpId]),
            "LP list order: generic, shipped, custom.");

        // Callers edit and renumber the lists: every call must hand out fresh rows.
        SeedData.Explosives()[0].Density = 1;
        Check.That(SeedData.Explosives()[0].Density == 1150, "Seed rows must be fresh on each call.");
    }

    public static void ShippedCsvReadsWithTheUserImportReaders()
    {
        // The explosive and rock-unit files use the user import/export columns, so the app's own importer must accept them.
        foreach (string file in new[] { LibraryData.ExplosiveProductsFile, LibraryData.ExplosivePresetsFile })
        {
            CsvImportResult<ExplosiveProduct> r = ExplosiveCsvExporter.ParseStringWithErrors(LibraryManifest.ReadEmbeddedText(file)!);
            List<ExplosiveProduct> own = file == LibraryData.ExplosiveProductsFile ? SeedData.Explosives() : [.. NepalStandardsCatalog.ExplosivePresets()];
            Check.That(!r.Refused && r.Errors.Count == 0 && r.Rows.Count == own.Count, $"{file}: user importer reported {r.ErrorSummary()}");
            for (int i = 0; i < own.Count; i++)
                Check.That(r.Rows[i].ProductName == own[i].ProductName && r.Rows[i].Density == own[i].Density && r.Rows[i].CartridgeMass == own[i].CartridgeMass
                           && r.Rows[i].SpecificEnergy == own[i].SpecificEnergy && r.Rows[i].VerificationStatus == own[i].VerificationStatus && r.Rows[i].Notes == own[i].Notes,
                    $"{file} row {i + 1}: importer and library loader disagree.");
        }
        CsvImportResult<NepalRockUnit> rocks = NepalRockUnitCsvExporter.ParseStringWithErrors(LibraryManifest.ReadEmbeddedText(LibraryData.NepalRockUnitsFile)!);
        Check.That(!rocks.Refused && rocks.Errors.Count == 0 && rocks.Rows.Count == SeedData.NepalRockUnits().Count, "Rock-unit file: " + rocks.ErrorSummary());

        // Export then import returns the same rows (round trip).
        List<ExplosiveProduct> again = ExplosiveCsvExporter.ParseString(ExplosiveCsvExporter.BuildString(SeedData.Explosives()));
        Check.That(again.Count == 14 && again.Select(p => p.ProductName).SequenceEqual(SeedData.Explosives().Select(p => p.ProductName)), "Export/import round trip lost rows.");
    }

    public static void NoProductOrRockValuesLiveInCode()
    {
        // Templates and the library carry no maker's name (datasheet-verified rows and rig makers are cited data, not templates).
        foreach (ExplosiveProduct p in SeedData.Explosives().Concat(NepalStandardsCatalog.ExplosivePresets()).Where(p => p.VerificationStatus == VerificationStatus.TemplateUnverified))
            Check.That(!Makers.Any(m => (p.Manufacturer + " " + p.ProductName).Contains(m, StringComparison.OrdinalIgnoreCase)), $"Template '{p}' names a maker.");
        foreach (DetonatorSeriesDefinition s in DetonatorSeriesCatalog.ShortDelaySeries().Concat(DetonatorSeriesCatalog.LongPeriodSeries()))
            Check.That(!Makers.Any(m => (s.DisplayName + " " + s.Source).Contains(m, StringComparison.OrdinalIgnoreCase)), $"Series '{s.Id}' names a maker.");
        foreach (NepalDesignTemplate t in NepalDesignTemplateCatalog.Templates)
            Check.That(!Makers.Any(m => (t.Name + " " + t.Description + " " + t.Citation).Contains(m, StringComparison.OrdinalIgnoreCase)), $"Design template '{t.Name}' names a maker.");

        // The catalogue classes hold no row data: none declares a static field or method that builds a product or rock row inline.
        string root = FindRepoRoot();
        foreach (string file in new[] { "Core/RockCatalog.cs", "Core/DrillRigCatalog.cs", "Core/ExplosiveCatalog.cs", "Core/NepalStandardsCatalog.cs", "Data/LocalProjectStore.cs", "Core/DetonatorSeriesCatalog.cs" })
        {
            string text = File.ReadAllText(Path.Combine(root, "src", "NepalBlastDesigner." + file));
            Check.That(!text.Contains("new ExplosiveProduct\r\n") && !text.Contains("new ExplosiveProduct {") && !text.Contains("new NepalRockUnit") && !text.Contains("new(\"np-") && !text.Contains("new(\"epiroc") && !text.Contains("Solar Industries"),
                $"{file}: product/rock rows are defined in code.");
        }
    }

    private static string FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "NepalBlastDesigner.sln"))) dir = Path.GetDirectoryName(dir);
        return dir ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
