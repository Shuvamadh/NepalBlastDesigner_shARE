using NepalBlastDesigner.Core;
using NepalBlastDesigner.Data;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Export;

// DAT-6: the user library is shared by every project (a product entered once is available in a new project), a project
// keeps a snapshot of the rows it uses, and a design reopened after a library update gives the same numbers.
// DAT-9: the product record carries the fields of EXPLOSIVE_DATABASE_STANDARD.md, the status rules of plan sec. 7.2 are
// enforced, and the status shows on the sheet and in the reports.
internal static class Dat6Dat9Tests
{
    public static void Run()
    {
        ProductEnteredOnceIsAvailableInANewSession();
        EditedShippedRowMakesAUserCopyAndShippedIdsStayReserved();
        UnreadableUserLibraryIsRefusedAndNotChanged();
        DesignReopenedAfterLibraryUpdateGivesTheSameNumbers();
        DetonatorSeriesSnapshotGovernsAfterLibraryChange();
        StatusRulesAreEnforced();
        RetiredProductDoesNotCalculate();
        StatusShowsOnSheetAndReports();
        NewProductFieldsRoundTripThroughCsv();
    }

    private static string Temp()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nbd_dat6_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static ExplosiveProduct SiteProduct(string name = "Site cartridge, 32 mm", double density = 1180) => new()
    {
        Manufacturer = "Local supplier", ProductName = name, ExplosiveType = ExplosiveType.CartridgeEmulsion,
        Density = density, CartridgeDiameter = 32, CartridgeLength = 250, CartridgeMass = 0.25, VOD = 4600, SpecificEnergy = 3.1, RWS = 85,
        VerificationStatus = VerificationStatus.UserDefined, IsUserDefined = true
    };

    private static DesignInput Input(ExplosiveProduct product)
    {
        DesignInput input = TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.2, 6.5, 3.5);
        input.ExplosiveSnapshot = product;
        return input;
    }

    private static void ProductEnteredOnceIsAvailableInANewSession()
    {
        string dir = Temp();
        try
        {
            string file = Path.Combine(dir, "user_library.json");
            Check.That(UserLibrary.DefaultPath.StartsWith(AppPaths.DataRoot, StringComparison.Ordinal), "The user library lives in the user data folder.");
            int shippedMax = SeedData.Explosives().Max(p => p.Id);

            // Session 1: a project enters a product and a rock unit.
            UserLibrary first = UserLibrary.Load(file);
            ExplosiveProduct stored = first.Upsert(SiteProduct(), new DateTime(2026, 12, 8), "A. Engineer");
            first.Upsert(new NepalRockUnit { GeologicalUnit = "Site phyllite", RockType = RockType.Phyllite, UCS = 40, RMR = 55 });
            first.Save(file);
            Check.That(stored.Id > shippedMax, "A user row takes an id above every shipped id.");
            Check.That(stored.EnteredBy == "A. Engineer" && stored.EnteredOn == "2026-12-08", "Who entered the row, and when, is recorded.");

            // Session 2: a new project (a new object read from the file) sees it, with the shipped rows.
            UserLibrary second = UserLibrary.Load(file);
            List<ExplosiveProduct> merged = second.MergedProducts();
            ExplosiveProduct? seen = merged.FirstOrDefault(p => p.ProductName == "Site cartridge, 32 mm");
            Check.That(seen is not null && seen.Density == 1180 && seen.Id == stored.Id && seen.VerificationStatus == VerificationStatus.UserDefined, "The product entered once is available in a new session.");
            Check.That(merged.Count == SeedData.Explosives().Count + 1, "Shipped rows stay and the user row is added.");
            Check.That(second.MergedRockUnits().Any(r => r.GeologicalUnit == "Site phyllite" && r.Id > SeedData.NepalRockUnits().Max(s => s.Id)), "The rock unit entered once is available too.");
            Check.That(UserLibrary.Load(Path.Combine(dir, "none.json")).MergedProducts().Count == SeedData.Explosives().Count, "No file = the shipped library only.");
        }
        finally { Directory.Delete(dir, true); }
    }

    private static void EditedShippedRowMakesAUserCopyAndShippedIdsStayReserved()
    {
        List<ExplosiveProduct> shipped = SeedData.Explosives();
        ExplosiveProduct original = shipped.First(p => p.VerificationStatus == VerificationStatus.DatasheetVerified);
        UserLibrary library = new();

        ExplosiveProduct unchanged = library.Upsert(original);
        Check.That(library.ExplosiveProducts.Count == 0 && unchanged.Id == original.Id, "A row identical to the shipped one is not stored.");

        ExplosiveProduct edit = SeedData.Explosives().First(p => p.Id == original.Id);
        edit.Density += 25;
        ExplosiveProduct copy = library.Upsert(edit);
        Check.That(copy.Id == original.Id && copy.VerificationStatus == VerificationStatus.UserDefined && copy.IsUserDefined,
            "Editing a shipped row makes a user copy, marked user defined, that keeps the shipped id.");
        List<ExplosiveProduct> merged = library.MergedProducts();
        Check.That(merged.Count == shipped.Count && merged.Single(p => p.Id == original.Id).Density == original.Density + 25, "The user copy wins by name; the shipped list does not grow.");
        Check.That(SeedData.Explosives().Single(p => p.Id == original.Id).Density == original.Density, "The shipped row itself is never edited.");
        Check.That(library.Remove(copy) && library.MergedProducts().Single(p => p.Id == original.Id).Density == original.Density, "Removing the copy brings the shipped row back.");

        // A user file that reuses a shipped id for another product gets a new id: shipped ids stay reserved.
        List<ExplosiveProduct> hostile = [SiteProduct("Hostile id")];
        hostile[0].Id = shipped[0].Id;
        List<ExplosiveProduct> result = UserLibrary.Merge(SeedData.Explosives(), hostile);
        Check.That(result.Count(p => p.Id == shipped[0].Id) == 1 && result.Single(p => p.ProductName == "Hostile id").Id > shipped.Max(p => p.Id), "A user row cannot take a shipped id.");
        Check.That(result.Select(p => p.Id).Distinct().Count() == result.Count, "Ids stay unique.");
    }

    private static void UnreadableUserLibraryIsRefusedAndNotChanged()
    {
        string dir = Temp();
        try
        {
            string file = Path.Combine(dir, "user_library.json");
            File.WriteAllText(file, "{ not json");
            bool refused = false;
            try { UserLibrary.Load(file); } catch (InvalidDataException ex) { refused = ex.Message.Contains("cannot be read") && ex.Message.Contains("not changed"); }
            Check.That(refused, "A damaged user library is refused with a message, not read as empty.");
            Check.That(File.ReadAllText(file) == "{ not json", "The damaged file is left as it was.");
            File.WriteAllText(file, "{\"Format\":\"nbdproj\"}");
            bool wrong = false;
            try { UserLibrary.Load(file); } catch (InvalidDataException) { wrong = true; }
            Check.That(wrong, "A file of another format is refused.");
        }
        finally { Directory.Delete(dir, true); }
    }

    private static void DesignReopenedAfterLibraryUpdateGivesTheSameNumbers()
    {
        string dir = Temp();
        try
        {
            string libraryFile = Path.Combine(dir, "user_library.json");
            UserLibrary library = new();
            ExplosiveProduct v1 = library.Upsert(SiteProduct());
            ExplosiveProduct bottom = library.Upsert(SiteProduct("Site bottom cartridge", 1250));
            library.Save(libraryFile);

            // Project session: pick the library product (a copy lands in the design), add a zone product, compute, save.
            DesignInput input = Input(ProjectJsonClone(v1));
            input.ZoneChargingPlan = [new ZoneCharging { Zone = ChargeZone.Contour, Product = ProjectJsonClone(bottom) }];
            BlastDesign before = DesignEngine.Calculate(input);
            string project = Path.Combine(dir, "p.nbdproj");
            new LocalProjectStore().SaveProjectAsync(project, new ProjectDocument { Designs = [before], Input = input, ExplosiveProducts = input.ProductsInUse().ToList() }).GetAwaiter().GetResult();

            // Library update between sessions: both rows change (density, status).
            UserLibrary update = UserLibrary.Load(libraryFile);
            ExplosiveProduct changed = SiteProduct(density: 1010);
            changed.VerificationStatus = VerificationStatus.DatasheetVerified;
            update.Upsert(changed);
            ExplosiveProduct changedBottom = SiteProduct("Site bottom cartridge", 900);
            update.Upsert(changedBottom);
            update.Save(libraryFile);
            List<ExplosiveProduct> currentLibrary = UserLibrary.Load(libraryFile).MergedProducts();
            Check.That(currentLibrary.Single(p => p.ProductName == v1.ProductName).Density == 1010, "The library row did change.");

            // Reopen: the snapshot governs; a note says what changed and nothing is applied.
            ProjectDocument reopened = new LocalProjectStore().LoadProjectAsync(project).GetAwaiter().GetResult();
            Check.That(reopened.Input!.ExplosiveSnapshot.Density == 1180 && reopened.Input.ProductFor(ChargeZone.Contour).Density == 1250, "The reopened project keeps the saved product rows.");
            BlastDesign after = DesignEngine.Calculate(reopened.Input);
            Check.That(after.TotalExplosiveKg == before.TotalExplosiveKg && after.TotalHoles == before.TotalHoles && after.SpecificCharge == before.SpecificCharge &&
                       after.Pattern.Holes.Select(h => h.ChargeKg).SequenceEqual(before.Pattern.Holes.Select(h => h.ChargeKg)),
                "A design reopened after a library update gives the same numbers.");
            IReadOnlyList<string> notes = LibraryDrift.Notes(reopened.Input, currentLibrary);
            Check.That(notes.Count == 2 && notes[0].Contains("density 1180 -> 1010") && notes[0].Contains("Datasheet verified") && notes[0].Contains("keeps its saved values"),
                "A note shows the changed rows: " + string.Join(" | ", notes));
            Check.That(reopened.Input.ExplosiveSnapshot.Density == 1180 && reopened.Input.ExplosiveSnapshot.VerificationStatus == VerificationStatus.UserDefined, "The note is shown, not applied.");
            Check.That(LibraryDrift.Notes(reopened.Input, library.MergedProducts()).Count == 0, "No change, no note.");
        }
        finally { Directory.Delete(dir, true); }
    }

    private static ExplosiveProduct ProjectJsonClone(ExplosiveProduct p) => ProjectJson.DeepClone(p);

    private static void DetonatorSeriesSnapshotGovernsAfterLibraryChange()
    {
        DesignInput input = Input(SiteProduct());
        input.MsDetonatorSeriesId = DetonatorSeriesCatalog.NonelMsId;
        input.LpDetonatorSeriesId = DetonatorSeriesCatalog.NonelLpId;
        BlastDesign design = DesignEngine.Calculate(input);
        Check.That(input.DetonatorSeriesSnapshot.Count == 0, "Calculate never writes to the caller's input.");
        Check.That(design.Input.DetonatorSeriesSnapshot.Select(s => s.Id).OrderBy(s => s).SequenceEqual(new[] { DetonatorSeriesCatalog.NonelLpId, DetonatorSeriesCatalog.NonelMsId }),
            "The computed design carries a copy of both selected series.");
        Check.That(DesignEngine.Calculate(Input(SiteProduct())).Input.DetonatorSeriesSnapshot.Count == 0, "The generic default needs no copy.");

        // The project saved its input with the pinned series; the library row then changes (simulated by editing the saved copy
        // the other way round: the saved times are the ones that govern, whatever the catalog says now).
        DesignInput saved = design.Input.Clone();
        DetonatorSeriesDefinition ms = saved.DetonatorSeriesSnapshot.First(s => s.Id == DetonatorSeriesCatalog.NonelMsId);
        saved.DetonatorSeriesSnapshot = [.. saved.DetonatorSeriesSnapshot.Where(s => s != ms), ms with { Steps = ms.Steps.Select(st => st with { NominalMs = st.NominalMs + 1000 }).ToList() }];
        DetonatorDelayStepCheck(saved, ms);
        Check.That(LibraryDrift.Notes(saved, SeedData.Explosives()).Any(n => n.Contains("Detonator series") && n.Contains("saved times")), "A changed series produces a note.");
        Check.That(LibraryDrift.Notes(design.Input, SeedData.Explosives()).Any(n => n.Contains("Detonator series")) == false, "An unchanged series produces no note.");
        // Changing the selected series drops the copy of the old one and takes the new one from the library.
        saved.MsDetonatorSeriesId = DetonatorSeriesCatalog.GenericMsId;
        DetonatorSeriesCatalog.Pin(saved);
        Check.That(saved.DetonatorSeriesSnapshot.Select(s => s.Id).SequenceEqual(new[] { DetonatorSeriesCatalog.NonelLpId }), "Pin keeps only the selected shipped series.");
    }

    private static void DetonatorDelayStepCheck(DesignInput saved, DetonatorSeriesDefinition original)
    {
        DetonatorSeriesDefinition resolved = DetonatorSeriesCatalog.ResolveShortDelay(saved);
        Check.That(resolved.TimeOf(1) == original.TimeOf(1) + 1000, "The saved copy governs the resolved series, not the library row.");
        BlastDesign a = DesignEngine.Calculate(saved);
        DesignInput library = saved.Clone();
        library.DetonatorSeriesSnapshot = [];
        BlastDesign b = DesignEngine.Calculate(library);
        Check.That(!a.Pattern.Holes.Select(h => h.DelayTimeMs).SequenceEqual(b.Pattern.Holes.Select(h => h.DelayTimeMs)),
            "The saved series times reach the firing plan.");
    }

    // ---- DAT-9 -------------------------------------------------------------------------------

    private static ExplosiveProduct WithStatus(VerificationStatus status, string name = "Product")
    {
        ExplosiveProduct p = SiteProduct(name);
        p.VerificationStatus = status;
        return p;
    }

    private static void StatusRulesAreEnforced()
    {
        Check.That(ProductStatus.Label(VerificationStatus.DatasheetVerified) == "Datasheet verified" &&
                   ProductStatus.Label(VerificationStatus.SupplierConfirmed) == "Supplier confirmed" &&
                   ProductStatus.Label(VerificationStatus.UserDefined) == "User defined" &&
                   ProductStatus.Label(VerificationStatus.TemplateUnverified) == "Template - verify before use" &&
                   ProductStatus.Label(VerificationStatus.Retired) == "Retired / not for use", "Status wording follows EXPLOSIVE_DATABASE_STANDARD.md.");

        foreach (VerificationStatus ok in new[] { VerificationStatus.DatasheetVerified, VerificationStatus.SupplierConfirmed })
        {
            BlastDesign d = DesignEngine.Calculate(Input(WithStatus(ok)));
            Check.That(!d.Warnings.Any(w => w.Code == "W008"), $"{ok}: no warning.");
            Check.That(DesignApproval.Blockers(d).Count == 0, $"{ok}: nothing blocks approval.");
        }
        foreach (VerificationStatus warned in new[] { VerificationStatus.UserDefined, VerificationStatus.TemplateUnverified })
        {
            BlastDesign d = DesignEngine.Calculate(Input(WithStatus(warned, "Named product")));
            DesignWarning? w = d.Warnings.FirstOrDefault(x => x.Code == "W008");
            Check.That(w is not null && w.Message.Contains("Named product") && w.Message.Contains(ProductStatus.Label(warned)), $"{warned}: a warning that names the product and its status.");
        }
        // User defined may be approved (with the warning); a template may not.
        BlastDesign user = DesignEngine.Calculate(Input(WithStatus(VerificationStatus.UserDefined)));
        Check.That(DesignApproval.Blockers(user).Count == 0, "A user defined product does not block approval.");
        DesignApproval.Set(user, ApprovalStatus.Approved, "E. Engineer", "", new DateTime(2026, 12, 8));
        Check.That(DesignApproval.IsApproved(user), "A design with a user defined product can be approved.");

        BlastDesign template = DesignEngine.Calculate(Input(WithStatus(VerificationStatus.TemplateUnverified, "Tmpl")));
        Check.That(DesignApproval.Blockers(template).Any(b => b.Contains("Tmpl")), "A template product blocks approval.");
        bool threw = false;
        try { DesignApproval.Set(template, ApprovalStatus.Approved, "E. Engineer", "", DateTime.Now); } catch (InvalidOperationException) { threw = true; }
        Check.That(threw && !DesignApproval.IsApproved(template), "A design with a template product cannot be set to Approved.");

        // Every product in use counts, not only the main one: a template in a zone or as a bottom product blocks too.
        DesignInput zoned = Input(WithStatus(VerificationStatus.DatasheetVerified, "Main"));
        zoned.ZoneChargingPlan = [new ZoneCharging { Zone = ChargeZone.Contour, Product = WithStatus(VerificationStatus.DatasheetVerified, "Zone"), BottomProduct = WithStatus(VerificationStatus.TemplateUnverified, "Bottom tmpl") }];
        BlastDesign zonedDesign = DesignEngine.Calculate(zoned);
        Check.That(DesignApproval.Blockers(zonedDesign).Any(b => b.Contains("Bottom tmpl")), "A template bottom product blocks approval.");
        Check.That(zonedDesign.Warnings.First(w => w.Code == "W008").Message.Contains("Bottom tmpl"), "The warning names the zone product.");
    }

    private static void RetiredProductDoesNotCalculate()
    {
        DesignInput input = Input(WithStatus(VerificationStatus.Retired, "Old stuff"));
        ValidationResult validation = DesignEngine.Validate(input);
        Check.That(validation.Errors.Any(e => e.Contains("Old stuff") && e.Contains("retired")), "Validation names the retired product.");
        bool threw = false;
        try { DesignEngine.Calculate(input); } catch (InvalidOperationException ex) { threw = ex.Message.Contains("Old stuff"); }
        Check.That(threw, "A design with a retired product does not calculate.");
        DesignInput zone = Input(WithStatus(VerificationStatus.DatasheetVerified));
        zone.ZoneChargingPlan = [new ZoneCharging { Zone = ChargeZone.Lifter, Product = WithStatus(VerificationStatus.Retired, "Old zone") }];
        Check.That(DesignEngine.Validate(zone).Errors.Any(e => e.Contains("Old zone")), "A retired zone product stops the design too.");
    }

    private static void StatusShowsOnSheetAndReports()
    {
        DesignInput input = Input(WithStatus(VerificationStatus.TemplateUnverified, "Sheet product"));
        input.ZoneChargingPlan = [new ZoneCharging { Zone = ChargeZone.Contour, Product = WithStatus(VerificationStatus.SupplierConfirmed, "Contour product") }];
        BlastDesign design = DesignEngine.Calculate(input);
        DrawingSheet sheet = DrawingSheetLayout.Build(design);
        string text = string.Join("\n", sheet.Texts.Select(t => t.Text));
        Check.That(sheet.Texts.Any(t => t.Text.StartsWith("E1 = Sheet product (Template - verify before use)", StringComparison.Ordinal)), "The key under the charging table names the product with its status.");
        Check.That(text.Contains("Template - verify before use") && text.Contains("Supplier confirmed") && text.Contains("Contour product"), "The sheet notes list every product with its status.");

        string html = HtmlReportExporter.BuildString(design);
        Check.That(html.Contains("Sheet product (Template - verify before use)"), "The HTML report shows the status beside the product.");
        Check.That(ProductStatus.WithStatus(WithStatus(VerificationStatus.UserDefined, "P")).EndsWith("[User defined]", StringComparison.Ordinal), "Pickers show the status in brackets.");
    }

    private static void NewProductFieldsRoundTripThroughCsv()
    {
        ExplosiveProduct p = SiteProduct("Full record");
        p.CriticalDiameterMm = 18; p.MinHoleDiameterMm = 38; p.ShelfLifeAndStorage = "12 months, dry magazine"; p.Supplier = "Importer Ltd";
        p.CountryOfManufacture = "India"; p.DatasheetRevision = "Rev 3"; p.EnteredBy = "A"; p.EnteredOn = "2026-12-08"; p.CheckedBy = "B";
        ExplosiveProduct back = ExplosiveCsvExporter.ParseString(ExplosiveCsvExporter.BuildString([p])).Single();
        Check.That(back.CriticalDiameterMm == 18 && back.MinHoleDiameterMm == 38 && back.ShelfLifeAndStorage == p.ShelfLifeAndStorage && back.Supplier == "Importer Ltd" &&
                   back.CountryOfManufacture == "India" && back.DatasheetRevision == "Rev 3" && back.EnteredBy == "A" && back.EnteredOn == "2026-12-08" && back.CheckedBy == "B",
            "The added record fields survive export and import.");
    }
}
