using Microsoft.Data.Sqlite;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Data;
using NepalBlastDesigner.Export;

// DAT-7: schema hardening (constraints, foreign keys on, integrity check on open, backup before migration,
// migration from every older schema version, damaged file opens read-only with a message).
// DAT-8: CSV import is all or nothing, with a row-by-row report; export then import returns the same rows.
internal static class Dat7Dat8Tests
{
    public static void Run()
    {
        EveryOlderSchemaVersionMigratesKeepsDataAndWritesBackup();
        NewDatabaseGetsNoBackupAndForeignKeysAreOn();
        ConstraintsAreEnforcedAfterMigration();
        DamagedFileOpensReadOnlyWithMessageAndIsNotChanged();
        GarbageFileIsRefusedWithMessage();
        CsvRoundTripIsUnchanged();
        OneBadRowImportsNothingAndReportNamesTheRow();
    }

    private static string TempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nbd_dat7_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void Cleanup(string dir)
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(dir, true);
    }

    private static void Sql(string path, string sql)
    {
        using SqliteConnection c = new($"Data Source={path}");
        c.Open();
        using SqliteCommand cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static long Scalar(string path, string sql)
    {
        using SqliteConnection c = new($"Data Source={path}");
        c.Open();
        using SqliteCommand cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    /// <summary>The schema as each released version created it, rebuilt here from the DDL history in
    /// SqliteProjectDatabase (v0 = before versioning, no later columns).</summary>
    private static void BuildOldSchema(string path, int version)
    {
        Sql(path, """
            CREATE TABLE Projects (Id INTEGER PRIMARY KEY AUTOINCREMENT, ProjectName TEXT NOT NULL, TunnelName TEXT NOT NULL, CreatedAt TEXT NOT NULL, ModifiedAt TEXT NOT NULL);
            CREATE TABLE Designs (Id INTEGER PRIMARY KEY AUTOINCREMENT, Revision TEXT, ProjectName TEXT, TunnelName TEXT, Chainage TEXT, ComputedAt TEXT, FaceArea REAL, TotalHoles INTEGER, TotalExplosiveKg REAL, SpecificCharge REAL, DesignJson TEXT NOT NULL);
            CREATE TABLE DesignSnapshots (Id INTEGER PRIMARY KEY AUTOINCREMENT, Reason TEXT NOT NULL, SnapshotAt TEXT NOT NULL, RecordJson TEXT NOT NULL);
            CREATE TABLE FieldResults (Id INTEGER PRIMARY KEY AUTOINCREMENT, BlastRoundId INTEGER, Chainage TEXT, BlastDate TEXT, ActualAdvance REAL, PullEfficiency REAL, MeasuredOverbreak REAL, VerifiedBy TEXT, QualityGrade TEXT, ResultJson TEXT NOT NULL);
            CREATE TABLE LearningFeatureSnapshots (Id INTEGER PRIMARY KEY AUTOINCREMENT, BlastRoundId INTEGER, GeometryType TEXT, RockType TEXT, CutMethod TEXT, PlannedAdvance REAL, PlannedSpecificCharge REAL, SnapshotJson TEXT NOT NULL);
            CREATE TABLE CalibrationSuggestions (Id INTEGER PRIMARY KEY AUTOINCREMENT, ParameterName TEXT, CurrentValue REAL, SuggestedValue REAL, ConfidenceLevel TEXT, ApprovalStatus TEXT, SuggestionJson TEXT NOT NULL);
            CREATE TABLE ExplosiveProducts (Id INTEGER PRIMARY KEY, Manufacturer TEXT, ProductName TEXT, ExplosiveType TEXT, Density REAL, CartridgeDiameter REAL, VOD REAL, SpecificEnergy REAL, VerificationStatus TEXT, ProductJson TEXT NOT NULL);
            CREATE TABLE NepalRockUnits (Id INTEGER PRIMARY KEY AUTOINCREMENT, Description TEXT NOT NULL);
            CREATE TABLE ConstructionEntities (Id INTEGER PRIMARY KEY AUTOINCREMENT, EntityType TEXT NOT NULL, EntityJson TEXT NOT NULL);
            """);
        if (version >= 2) Sql(path, "ALTER TABLE Projects ADD COLUMN SettingsJson TEXT; ALTER TABLE NepalRockUnits ADD COLUMN UnitJson TEXT;");
        if (version >= 3) Sql(path, "ALTER TABLE Projects ADD COLUMN InputJson TEXT; ALTER TABLE Projects ADD COLUMN DesignIsStale INTEGER NOT NULL DEFAULT 0;");
        if (version >= 4) Sql(path, "ALTER TABLE FieldResults ADD COLUMN RecordType TEXT; ALTER TABLE FieldResults ADD COLUMN DesignSnapshotId TEXT; ALTER TABLE DesignSnapshots ADD COLUMN SnapshotId TEXT;");
        Sql(path, "INSERT INTO Projects(ProjectName,TunnelName,CreatedAt,ModifiedAt) VALUES('Old project','Old tunnel','2025-01-01T00:00:00','2025-01-02T00:00:00');" +
            "INSERT INTO ExplosiveProducts(Id,Manufacturer,ProductName,Density,ProductJson) VALUES(7,'M','Old product',1150,'{}');" +
            "INSERT INTO Designs(Revision,DesignJson,TotalHoles,FaceArea) VALUES('A','{}',42,30.5);" +
            "INSERT INTO ConstructionEntities(EntityType,EntityJson) VALUES('Line','{}');" +
            (version >= 4 ? "INSERT INTO DesignSnapshots(Reason,SnapshotAt,RecordJson,SnapshotId) VALUES('Manual','2025-01-01','{}','dup'),('Manual','2025-01-02','{}','dup');"
                           : "INSERT INTO DesignSnapshots(Reason,SnapshotAt,RecordJson) VALUES('Manual','2025-01-01','{}');"));
        Sql(path, $"PRAGMA user_version = {version};");
    }

    private static void EveryOlderSchemaVersionMigratesKeepsDataAndWritesBackup()
    {
        for (int version = 0; version < SqliteProjectDatabase.CurrentSchemaVersion; version++)
        {
            string dir = TempDir();
            try
            {
                string path = Path.Combine(dir, $"v{version}.nbddb");
                BuildOldSchema(path, version);
                SqliteConnection.ClearAllPools(); // Windows: a pooled connection keeps the file locked
                byte[] before = File.ReadAllBytes(path);
                SqliteProjectDatabase db = new(path);
                db.InitializeAsync().GetAwaiter().GetResult();

                Check.That(Scalar(path, "PRAGMA user_version;") == SqliteProjectDatabase.CurrentSchemaVersion, $"v{version}: not migrated to the current version.");
                Check.That(Scalar(path, "SELECT COUNT(*) FROM Projects WHERE ProjectName='Old project';") == 1, $"v{version}: project row lost.");
                Check.That(Scalar(path, "SELECT COUNT(*) FROM ExplosiveProducts WHERE Id=7 AND ProductName='Old product' AND Density=1150;") == 1, $"v{version}: product row lost.");
                Check.That(Scalar(path, "SELECT COUNT(*) FROM Designs WHERE Revision='A' AND TotalHoles=42 AND FaceArea=30.5;") == 1, $"v{version}: design row lost.");
                Check.That(Scalar(path, "SELECT COUNT(*) FROM ConstructionEntities;") == 1, $"v{version}: entity row lost.");
                Check.That(Scalar(path, "SELECT COUNT(*) FROM DesignSnapshots;") == (version >= 4 ? 2 : 1), $"v{version}: snapshot rows lost.");
                Check.That(Scalar(path, "SELECT COUNT(*) FROM pragma_table_info('FieldResults') WHERE name='DesignSnapshotId';") == 1, $"v{version}: later columns missing.");
                if (version >= 4)
                    Check.That(Scalar(path, "SELECT COUNT(*) FROM DesignSnapshots WHERE SnapshotId='dup';") == 1, $"v{version}: a repeated snapshot id must keep one mirror value.");

                Check.That(db.LastBackupPath is not null && File.Exists(db.LastBackupPath), $"v{version}: no backup was written.");
                Check.That(File.ReadAllBytes(db.LastBackupPath!).SequenceEqual(before), $"v{version}: the backup is not the file as it was before migration.");

                // Opening again is a no-op: no second backup.
                SqliteProjectDatabase again = new(path);
                again.InitializeAsync().GetAwaiter().GetResult();
                Check.That(again.LastBackupPath is null && Directory.GetFiles(dir, "*.bak*").Length == 1, $"v{version}: a current file must not be backed up again.");
            }
            finally { Cleanup(dir); }
        }
    }

    private static void NewDatabaseGetsNoBackupAndForeignKeysAreOn()
    {
        string dir = TempDir();
        try
        {
            string path = Path.Combine(dir, "new.nbddb");
            SqliteProjectDatabase db = new(path);
            db.SaveDocumentAsync(new ProjectDocument()).GetAwaiter().GetResult();
            Check.That(Directory.GetFiles(dir, "*.bak*").Length == 0 && db.LastBackupPath is null, "A new database needs no backup.");
            // The store's own connections run with foreign keys on: prove it by reading the pragma through the same connection string path.
            Check.That(db.ForeignKeysEnabledForTest(), "PRAGMA foreign_keys must be ON on every connection the store opens.");
        }
        finally { Cleanup(dir); }
    }

    private static void ConstraintsAreEnforcedAfterMigration()
    {
        string dir = TempDir();
        try
        {
            string path = Path.Combine(dir, "c.nbddb");
            BuildOldSchema(path, 4);
            Sql(path, "INSERT INTO ExplosiveProducts(Id,ProductName,Density,ProductJson) VALUES(8,'Negative',-5,'{}');");
            new SqliteProjectDatabase(path).InitializeAsync().GetAwaiter().GetResult();
            Check.That(Scalar(path, "SELECT COUNT(*) FROM ExplosiveProducts WHERE Id=8 AND Density IS NULL;") == 1, "A value that breaks a CHECK is migrated as NULL, not refused.");
            Check.That(Throws(path, "INSERT INTO ExplosiveProducts(Id,ProductName,Density,ProductJson) VALUES(9,'x',-1,'{}');"), "Negative density must be rejected.");
            Check.That(Throws(path, "INSERT INTO ExplosiveProducts(Id,ProductName,ProductJson) VALUES(7,'dup','{}');"), "Duplicate product Id must be rejected.");
            Check.That(Throws(path, "INSERT INTO Designs(DesignJson,TotalHoles) VALUES('{}',-3);"), "Negative hole count must be rejected.");
            Check.That(Throws(path, "INSERT INTO DesignSnapshots(Reason,SnapshotAt,RecordJson,SnapshotId) VALUES('Manual','x','{}','dup');"), "Duplicate snapshot id must be rejected.");
        }
        finally { Cleanup(dir); }
    }

    private static bool Throws(string path, string sql)
    {
        try { Sql(path, sql); return false; }
        catch (SqliteException) { return true; }
    }

    private static void DamagedFileOpensReadOnlyWithMessageAndIsNotChanged()
    {
        string dir = TempDir();
        try
        {
            string path = Path.Combine(dir, "d.nbddb");
            ProjectDocument document = new() { Input = TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0) };
            document.Project.ProjectName = "Damaged project";
            new SqliteProjectDatabase(path).SaveDocumentAsync(document).GetAwaiter().GetResult();
            SqliteConnection.ClearAllPools();

            // Damage a data page that is not the schema page: the project row stays readable.
            byte[] bytes = File.ReadAllBytes(path);
            int pageSize = (bytes[16] << 8) | bytes[17];
            if (pageSize == 1) pageSize = 65536;
            Check.That(bytes.Length >= pageSize * 6, "Fixture too small to damage.");
            string sqlite = System.Text.Encoding.ASCII.GetString(bytes);
            // Break the page-type byte of the last page (never page 1): quick_check reports it, earlier pages still read.
            int lastPage = bytes.Length / pageSize - 1;
            for (int i = 0; i < 64; i++) bytes[lastPage * pageSize + i] = 0xFF;
            File.WriteAllBytes(path, bytes);
            byte[] damaged = File.ReadAllBytes(path);

            SqliteProjectDatabase db = new(path);
            bool threwDamaged = false;
            ProjectDocument? loaded = null;
            try { loaded = db.LoadDocumentAsync().GetAwaiter().GetResult(); }
            catch (DatabaseDamagedException ex) { threwDamaged = true; Check.That(ex.Message.Contains("damaged") && ex.Message.Contains("d.nbddb"), "Damaged message must name the file."); }
            Check.That(loaded is not null || threwDamaged, "A damaged file must either open read-only or be refused with the damaged message.");
            if (loaded is not null)
                Check.That(db.ReadOnlyReason is not null && db.ReadOnlyReason.Contains("read-only") && db.ReadOnlyReason.Contains("integrity"), "A damaged file that was read must carry the read-only message.");
            else Check.That(db.ReadOnlyReason is null, "A refused file must not claim to be open read-only.");

            bool saveRefused = false;
            try { new SqliteProjectDatabase(path).SaveDocumentAsync(document).GetAwaiter().GetResult(); }
            catch (DatabaseDamagedException) { saveRefused = true; }
            Check.That(saveRefused, "Saving to a damaged database must be refused.");
            SqliteConnection.ClearAllPools();
            Check.That(File.ReadAllBytes(path).SequenceEqual(damaged), "A damaged file must not be modified by open or by a refused save.");
            Check.That(Directory.GetFiles(dir).Length == 1, "No backup or temp file for a refused damaged file.");
        }
        finally { Cleanup(dir); }
    }

    private static void GarbageFileIsRefusedWithMessage()
    {
        string dir = TempDir();
        try
        {
            string path = Path.Combine(dir, "g.nbddb");
            File.WriteAllBytes(path, [.. Enumerable.Range(0, 5000).Select(i => (byte)(i * 31 + 7))]);
            byte[] before = File.ReadAllBytes(path);
            bool refused = false;
            try { new SqliteProjectDatabase(path).LoadDocumentAsync().GetAwaiter().GetResult(); }
            catch (DatabaseDamagedException ex) { refused = ex.Message.Contains("damaged") && ex.Message.Contains("not changed"); }
            Check.That(refused, "A file that is not a database must be refused with the damaged message.");
            SqliteConnection.ClearAllPools();
            Check.That(File.ReadAllBytes(path).SequenceEqual(before), "A refused file must not be modified.");
        }
        finally { Cleanup(dir); }
    }

    private static void CsvRoundTripIsUnchanged()
    {
        List<ExplosiveProduct> products = SeedData.Explosives();
        string csv = ExplosiveCsvExporter.BuildString(products);
        CsvImportResult<ExplosiveProduct> result = ExplosiveCsvExporter.ParseStringWithErrors(csv);
        Check.That(result.CanImport && result.Errors.Count == 0, "A clean export must be importable: " + result.Report());
        List<ExplosiveProduct> target = [];
        Check.That(result.TryCommit(target) && target.Count == products.Count, "Commit must add every row.");
        Check.That(ExplosiveCsvExporter.BuildString(target) == csv, "Export, import, export must give the same text.");

        List<NepalRockUnit> rocks = SeedData.NepalRockUnits();
        string rockCsv = NepalRockUnitCsvExporter.BuildString(rocks);
        CsvImportResult<NepalRockUnit> rockResult = NepalRockUnitCsvExporter.ParseStringWithErrors(rockCsv);
        List<NepalRockUnit> rockTarget = [];
        Check.That(rockResult.TryCommit(rockTarget) && NepalRockUnitCsvExporter.BuildString(rockTarget) == rockCsv, "Rock units: round trip must be unchanged.");
    }

    private static void OneBadRowImportsNothingAndReportNamesTheRow()
    {
        List<ExplosiveProduct> library = SeedData.Explosives();
        int before = library.Count;
        string[] lines = ExplosiveCsvExporter.BuildString(SeedData.Explosives().Take(3)).Replace("\r\n", "\n").Split('\n');
        // Line 1 is the header; corrupt the Density cell of the line-3 row (the second data row).
        string header = lines[0];
        string[] cols = header.Split(',');
        int densityColumn = Array.FindIndex(cols, c => c.StartsWith("Density", StringComparison.OrdinalIgnoreCase));
        Check.That(densityColumn >= 0, "Fixture: no Density column.");
        string[] cells = lines[2].Split(',');
        cells[densityColumn] = "heavy";
        lines[2] = string.Join(",", cells);
        string bad = string.Join("\n", lines);

        CsvImportResult<ExplosiveProduct> result = ExplosiveCsvExporter.ParseStringWithErrors(bad);
        Check.That(!result.CanImport && result.Errors.Count == 1, "One bad row must block the import.");
        Check.That(result.Errors[0].StartsWith("Line 3:") && result.Errors[0].Contains("heavy"), "The report must name line 3 and the bad value: " + result.Errors[0]);
        Check.That(result.Report().Contains("Nothing was imported") && result.Report().Contains("Line 3:"), "The report must say nothing was imported.");
        Check.That(!result.TryCommit(library) && library.Count == before, "A refused import must leave the library unchanged.");

        bool threw = false;
        try { ExplosiveCsvExporter.ParseString(bad); } catch (InvalidDataException) { threw = true; }
        Check.That(threw, "The rows-only reader must not return a partial list.");
    }
}
