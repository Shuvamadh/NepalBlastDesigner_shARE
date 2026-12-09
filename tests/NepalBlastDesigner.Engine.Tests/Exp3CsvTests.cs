using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Export;

// EXP-3: the three CSV importers read back what the exporters wrote, refuse files without their
// required columns, report a bad cell as a row error instead of inventing a value, and still read
// files written with the old (unit-less) header names.
internal static class Exp3CsvTests
{
    private const string Nasty = "He said \"hi\", then\r\nleft\nnow";

    public static void All()
    {
        FieldResultsRoundTrip();
        ExplosivesRoundTrip();
        RockUnitsRoundTrip();
        MissingRequiredColumnRefusesFile();
        BadCellIsRowErrorNotDefault();
        OldHeaderNamesStillImport();
        HoleCsvKeepsNegativeNumbersAndHasUnits();
    }

    public static void FieldResultsRoundTrip()
    {
        FieldResult a = new()
        {
            BlastRoundId = 7, BlastDate = new DateTime(2026, 3, 15), FaceId = "=SUM(A1)", Chainage = "-5+000, \"north\" drive",
            ContractorCrew = Nasty, Shift = "+Night", DrillJumboType = "'=quoted apostrophe", FieldRemarks = "\tleading tab",
            PlannedAdvance = 3.5, ActualAdvance = 3.25, MeasuredOverbreak = 0.12, PPVMeasured = 8.25,
            DrillingTimeHours = 3.2, VerifiedBy = "@eng", VerificationDate = new DateTime(2026, 3, 16),
            UnderbreakObserved = true, ContourQualityRating = PerimeterQuality.Good, FragmentationRating = FragmentationQuality.Medium,
            IssuedExplosiveKg = 120.5, UsedDetonatorsElectric = 4, TunnelDriveAzimuthDeg = 123.4,
            DominantDipDirectionDeg = double.NaN
        };
        FieldResult b = new() { BlastRoundId = 8, BlastDate = new DateTime(2026, 3, 17), FaceId = null!, ActualAdvance = 2.5, PlannedAdvance = 3 };

        string csv = FieldResultCsvExporter.BuildString([a, b]);
        CsvImportResult<FieldResult> result = FieldResultCsvExporter.ParseStringWithErrors(csv);
        Check.That(!result.Refused && result.Errors.Count == 0, "Field results: round trip reported errors: " + result.ErrorSummary());
        Check.That(result.Rows.Count == 2, $"Field results: expected 2 rows, got {result.Rows.Count} (embedded newline must not split a row).");
        FieldResult r = result.Rows[0];
        Check.That(r.BlastRoundId == 7 && r.BlastDate == a.BlastDate && r.VerificationDate == a.VerificationDate, "Field results: id or dates changed.");
        Check.That(r.FaceId == a.FaceId, $"Field results: formula-like text changed: '{r.FaceId}'.");
        Check.That(r.Chainage == a.Chainage, $"Field results: comma/quote text changed: '{r.Chainage}'.");
        Check.That(r.ContractorCrew == Nasty, "Field results: quote + CRLF + LF text changed.");
        Check.That(r.Shift == a.Shift && r.DrillJumboType == a.DrillJumboType && r.FieldRemarks == a.FieldRemarks && r.VerifiedBy == a.VerifiedBy, "Field results: defused text changed.");
        Check.That(Math.Abs(r.ActualAdvance - 3.25) < 1e-9 && Math.Abs(r.PPVMeasured - 8.25) < 1e-9 && Math.Abs(r.IssuedExplosiveKg - 120.5) < 1e-9
            && Math.Abs(r.DrillingTimeHours - 3.2) < 1e-9 && r.UsedDetonatorsElectric == 4 && Math.Abs(r.TunnelDriveAzimuthDeg - 123.4) < 1e-9, "Field results: a number changed.");
        Check.That(r.UnderbreakObserved && r.ContourQualityRating == PerimeterQuality.Good && double.IsNaN(r.DominantDipDirectionDeg), "Field results: flag, enum or NaN changed.");
        Check.That(result.Rows[1].FaceId == "", "Field results: a null FaceId must export as an empty cell.");
        Check.That(csv.Contains("DrillingTime_h") && csv.Contains("PlannedAdvance_m") && csv.Contains("PPVMeasured_mm_s"), "Field results: header lacks units.");
    }

    public static void ExplosivesRoundTrip()
    {
        ExplosiveProduct a = new()
        {
            Id = 3, Manufacturer = "Acme, \"Ltd\"", ProductName = "=Emulsion\nline two", ExplosiveType = ExplosiveType.CartridgeEmulsion,
            Density = 1180, CartridgeDiameter = 32, CartridgeLength = 300, CartridgeMass = 0.3125, VOD = 4600, SpecificEnergy = 3.4,
            GasVolume = 880, RWS = 95, RBS = 110, WaterResistance = WaterResistance.Excellent, FumesClass = "-1", WetHoleSuitable = true,
            UndergroundSuitable = false, DatasheetReference = "@ref", DatasheetDate = "2026-01-02", VerificationStatus = VerificationStatus.UserDefined,
            IsUserDefined = true, Notes = Nasty
        };
        CsvImportResult<ExplosiveProduct> result = ExplosiveCsvExporter.ParseStringWithErrors(ExplosiveCsvExporter.BuildString([a]));
        Check.That(!result.Refused && result.Errors.Count == 0 && result.Rows.Count == 1, "Explosives: round trip failed: " + result.ErrorSummary());
        ExplosiveProduct r = result.Rows[0];
        Check.That(r.Manufacturer == a.Manufacturer && r.ProductName == a.ProductName && r.Notes == a.Notes && r.FumesClass == "-1" && r.DatasheetReference == "@ref", "Explosives: text changed.");
        Check.That(r.Density == 1180 && r.CartridgeDiameter == 32 && r.CartridgeLength == 300 && r.CartridgeMass == 0.3125 && r.VOD == 4600
            && r.SpecificEnergy == 3.4 && r.GasVolume == 880 && r.RWS == 95 && r.RBS == 110, "Explosives: a number changed.");
        Check.That(r.WaterResistance == a.WaterResistance && r.WetHoleSuitable && !r.UndergroundSuitable && r.IsUserDefined && r.Id == 3, "Explosives: enum, flag or id changed.");
        string header = ExplosiveCsvExporter.BuildString([a]).Split('\n')[0];
        Check.That(header.Contains("Density_kg_m3") && header.Contains("VOD_m_s") && header.Contains("SpecificEnergy_MJ_kg"), "Explosives: header lacks units.");
    }

    public static void RockUnitsRoundTrip()
    {
        NepalRockUnit a = new()
        {
            Id = 5, GeologicalUnit = "-FR-06 \"schist\", unit\nB", RockType = RockType.Schist, WeatheringGrade = WeatheringGrade.ModeratelyWeathered,
            UCS = 42, RMR = 44, QValue = 2.1, RQD = 52, JointSpacing = 0.45, Groundwater = GroundwaterCondition.Wet, IsFoliated = false,
            SqueezingRisk = true, SourceReference = "+ref", Notes = Nasty
        };
        CsvImportResult<NepalRockUnit> result = NepalRockUnitCsvExporter.ParseStringWithErrors(NepalRockUnitCsvExporter.BuildString([a]));
        Check.That(!result.Refused && result.Errors.Count == 0 && result.Rows.Count == 1, "Rock units: round trip failed: " + result.ErrorSummary());
        NepalRockUnit r = result.Rows[0];
        Check.That(r.GeologicalUnit == a.GeologicalUnit && r.SourceReference == a.SourceReference && r.Notes == a.Notes, "Rock units: text changed.");
        Check.That(r.UCS == 42 && r.RMR == 44 && r.QValue == 2.1 && r.RQD == 52 && r.JointSpacing == 0.45, "Rock units: a number changed.");
        Check.That(r.RockType == a.RockType && r.WeatheringGrade == a.WeatheringGrade && r.Groundwater == a.Groundwater && !r.IsFoliated && r.SqueezingRisk, "Rock units: enum or flag changed.");
        Check.That(NepalRockUnitCsvExporter.BuildString([a]).Contains("UCS_MPa"), "Rock units: header lacks units.");
    }

    public static void MissingRequiredColumnRefusesFile()
    {
        CsvImportResult<ExplosiveProduct> e = ExplosiveCsvExporter.ParseStringWithErrors("Id,ProductName,ExplosiveType,Density_kg_m3,CartridgeDiameter_mm,SpecificEnergy_MJ_kg,RWS_pct\n1,X,CartridgeEmulsion,1150,32,3.2,80\n");
        Check.That(e.Refused && e.Rows.Count == 0 && e.Errors.Count == 1 && e.Errors[0].Contains("VOD_m_s"), "Explosives: a file without VOD must be refused naming VOD_m_s: " + e.ErrorSummary());
        CsvImportResult<NepalRockUnit> u = NepalRockUnitCsvExporter.ParseStringWithErrors("GeologicalUnit,RockType,WeatheringGrade,RMR,QValue\nA,Schist,Fresh,50,2\n");
        Check.That(u.Refused && u.Rows.Count == 0 && u.Errors[0].Contains("UCS_MPa"), "Rock units: a file without UCS must be refused naming UCS_MPa: " + u.ErrorSummary());
        CsvImportResult<FieldResult> f = FieldResultCsvExporter.ParseStringWithErrors("BlastRoundId,BlastDate\n1,2026-03-01\n");
        Check.That(f.Refused && f.Rows.Count == 0 && f.Errors[0].Contains("ActualAdvance_m"), "Field results: a file without ActualAdvance must be refused naming ActualAdvance_m: " + f.ErrorSummary());
        bool threw = false;
        try { FieldResultCsvExporter.ParseString("BlastRoundId,BlastDate\n1,2026-03-01\n"); } catch (InvalidDataException) { threw = true; }
        Check.That(threw, "The List-returning ParseString must not return an empty list for a refused file.");
        Check.That(FieldResultCsvExporter.ParseStringWithErrors("BlastDate,ActualAdvance_m\n\"2026-03-01,3\n").Refused, "An unterminated quote must refuse the file.");
    }

    public static void BadCellIsRowErrorNotDefault()
    {
        const string head = "ProductName,ExplosiveType,Density_kg_m3,CartridgeDiameter_mm,VOD_m_s,SpecificEnergy_MJ_kg,RWS_pct\n";
        CsvImportResult<ExplosiveProduct> e = ExplosiveCsvExporter.ParseStringWithErrors(head
            + "Good,CartridgeEmulsion,1150,32,4500,3.2,80\n"
            + "BadDensity,CartridgeEmulsion,abc,32,4500,3.2,80\n"
            + "BadEnum,99,1150,32,4500,3.2,80\n"
            + "EmptyVod,CartridgeEmulsion,1150,32,,3.2,80\n"
            + "Good2,CartridgeEmulsion,1200,32,4600,3.3,85\n");
        Check.That(!e.Refused && e.Rows.Count == 2 && e.Errors.Count == 3, $"Explosives: expected 2 rows and 3 errors, got {e.Rows.Count} and {e.Errors.Count}.");
        Check.That(e.Rows.All(p => p.ProductName.StartsWith("Good")) && e.Rows[1].Density == 1200, "Explosives: the good rows must be imported unchanged.");
        Check.That(e.Errors[0].Contains("Line 3") && e.Errors[0].Contains("Density_kg_m3"), "Explosives: the error must name line and column: " + e.Errors[0]);
        Check.That(e.Errors[1].Contains("ExplosiveType") && e.Errors[2].Contains("VOD_m_s"), "Explosives: enum / empty required errors missing.");

        CsvImportResult<NepalRockUnit> u = NepalRockUnitCsvExporter.ParseStringWithErrors(
            "GeologicalUnit,RockType,WeatheringGrade,UCS_MPa,RMR,QValue\nA,Schist,Fresh,x,50,2\nB,Gneiss,Fresh,80,60,4\n");
        Check.That(u.Rows.Count == 1 && u.Rows[0].GeologicalUnit == "B" && u.Errors.Count == 1, "Rock units: bad UCS row must be skipped.");

        CsvImportResult<FieldResult> f = FieldResultCsvExporter.ParseStringWithErrors(
            "BlastDate,ActualAdvance_m,PPVMeasured_mm_s\nnot-a-date,3,1\n2026-03-01,3,oops\n2026-03-02,3.1,4.5\n");
        Check.That(f.Rows.Count == 1 && f.Errors.Count == 2 && f.Rows[0].BlastDate == new DateTime(2026, 3, 2), "Field results: bad date and bad number rows must be skipped, never Today/0.");
    }

    public static void OldHeaderNamesStillImport()
    {
        CsvImportResult<ExplosiveProduct> e = ExplosiveCsvExporter.ParseStringWithErrors(
            "Id,Manufacturer,ProductName,ExplosiveType,Density,CartridgeDiameter,VOD,SpecificEnergy,RWS,GasVolume\n1,M,Old explosive,Anfo,900,40,3300,3.7,100,970\n");
        Check.That(e.Errors.Count == 0 && e.Rows.Count == 1 && e.Rows[0].Density == 900 && e.Rows[0].VOD == 3300 && e.Rows[0].SpecificEnergy == 3.7 && e.Rows[0].GasVolume == 970,
            "Explosives: old header names must still import: " + e.ErrorSummary());
        CsvImportResult<NepalRockUnit> u = NepalRockUnitCsvExporter.ParseStringWithErrors(
            "Id,GeologicalUnit,RockType,WeatheringGrade,UCS,RMR,QValue,RQD,JointSpacing\n1,Old unit,Schist,Fresh,60,55,3.5,70,0.6\n");
        Check.That(u.Errors.Count == 0 && u.Rows.Count == 1 && u.Rows[0].UCS == 60 && u.Rows[0].RQD == 70 && u.Rows[0].JointSpacing == 0.6, "Rock units: old header names must still import: " + u.ErrorSummary());
        CsvImportResult<FieldResult> f = FieldResultCsvExporter.ParseStringWithErrors(
            "BlastRoundId,BlastDate,DrillingTimeHours,PlannedAdvance,ActualAdvance,MeasuredOverbreak,PPVMeasured,TunnelDriveAzimuthDeg,IssuedExplosiveKg,ActualDetonatingCordLengthM\n"
            + "4,2026-02-01,3.5,3.0,2.8,0.2,6.5,45,90,12\n");
        Check.That(f.Errors.Count == 0 && f.Rows.Count == 1, "Field results: old header names must still import: " + f.ErrorSummary());
        FieldResult r = f.Rows[0];
        Check.That(r.DrillingTimeHours == 3.5 && r.PlannedAdvance == 3.0 && r.ActualAdvance == 2.8 && r.PPVMeasured == 6.5 && r.TunnelDriveAzimuthDeg == 45
            && r.IssuedExplosiveKg == 90 && r.ActualDetonatingCordLengthM == 12 && Math.Abs(r.PullEfficiency - 2.8 / 3.0) < 1e-9, "Field results: old-header values read wrongly.");
    }

    public static void HoleCsvKeepsNegativeNumbersAndHasUnits()
    {
        BlastDesign design = DesignEngine.Calculate(TestInputs.Compact(CutMethod.BurnParallel));
        design.Pattern.Holes[0].Remarks = "=1+1";
        string csv = CsvExporter.BuildString(design);
        string[] lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(l => !l.StartsWith('#')).ToArray();
        Check.That(lines[0].Contains("CollarRealX_m") && lines[0].Contains("BottomRealZ_m") && lines[0].Contains("CollarX_m"), "Hole CSV: header lacks units.");
        Check.That(design.Pattern.Holes.Any(h => h.X < 0) && lines.Skip(1).Any(l => l.Split(',').Any(c => c.StartsWith('-') && double.TryParse(c, System.Globalization.CultureInfo.InvariantCulture, out _))),
            "Hole CSV: negative coordinates must be written unchanged.");
        Check.That(!csv.Contains(",'-") && csv.Contains("'=1+1"), "Hole CSV: numbers must not be defused, formula text must be.");
    }
}
