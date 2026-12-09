using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Data;
using NepalBlastDesigner.Intelligence;

// DAT-3: durable .nbdproj saves, enums stored as names (numeric files still load), one JSON clone,
// unique explosive-product ids in SQLite, and PRAGMA user_version schema migrations.
internal static class Dat3DurableSaveTests
{
    /// <summary>Single registration point in Program.cs.</summary>
    public static void Run()
    {
        FailedSwapLeavesOriginalAndNoTempFile();
        SaveUsesUniqueTempNameAndLeavesNoTempFile();
        EnumsAreWrittenAsNamesAndNumericFilesStillLoad();
        CloneKeepsEveryValueAndNaNDoesNotThrow();
        TwoProductsWithIdZeroSurviveTheSqliteRoundTrip();
        OldDatabaseUpgradesToTheCurrentSchemaVersion();
        NewerDatabaseIsRefusedAndNotModified();
    }

    private static string TempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nbd_dat3_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void Cleanup(string dir)
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(dir, true);
    }

    private static DesignInput Base() =>
        TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0);

    private static string Ser(DesignInput input) => JsonSerializer.Serialize(input, ProjectJson.Options);

    private static int UserVersion(string path)
    {
        using SqliteConnection c = new($"Data Source={path}");
        c.Open();
        using SqliteCommand cmd = c.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private static void FailedSwapLeavesOriginalAndNoTempFile()
    {
        string dir = TempDir();
        try
        {
            string path = Path.Combine(dir, "p.nbdproj");
            LocalProjectStore store = new();
            store.SaveProjectAsync(path, new ProjectDocument { Input = Base() }).GetAwaiter().GetResult();
            byte[] before = File.ReadAllBytes(path);
            string[] filesBefore = Directory.GetFiles(dir);

            // VAL-12: only Windows enforces FileShare.None against another writer, so only Windows can make the
            // swap fail this way. The app ships for Windows and the Windows CI job runs this case; on Linux the
            // rest of the DAT-3 checks still run.
            if (!OperatingSystem.IsWindows()) return;

            bool failed = false;
            // An exclusive lock on the original makes the final swap fail after the temp file was written.
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                try
                {
                    ProjectDocument changed = new() { Input = Base() };
                    changed.Project.ProjectName = "Changed";
                    store.SaveProjectAsync(path, changed).GetAwaiter().GetResult();
                }
                catch (IOException) { failed = true; }
            }
            Check.That(failed, "Expected the swap onto a locked file to fail.");
            Check.That(File.ReadAllBytes(path).SequenceEqual(before), "Expected the original file to be byte-identical after a failed save.");
            Check.That(Directory.GetFiles(dir).OrderBy(f => f).SequenceEqual(filesBefore.OrderBy(f => f)),
                "Expected no temp file left behind after a failed save.");
        }
        finally { Cleanup(dir); }
    }

    private static void SaveUsesUniqueTempNameAndLeavesNoTempFile()
    {
        string dir = TempDir();
        try
        {
            string path = Path.Combine(dir, "p.nbdproj");
            // A stale fixed-name temp from an older build must neither be used nor removed by a save.
            string stale = path + ".tmp";
            File.WriteAllText(stale, "stale");
            LocalProjectStore store = new();
            store.SaveProjectAsync(path, new ProjectDocument { Input = Base() }).GetAwaiter().GetResult();
            store.SaveProjectAsync(path, new ProjectDocument { Input = Base() }).GetAwaiter().GetResult();
            Check.That(File.ReadAllText(stale) == "stale", "Expected the save not to touch a fixed-name .tmp file.");
            Check.That(Directory.GetFiles(dir).All(f => f == stale || f == path || f == path + ".bak"),
                "Expected only the project, its .bak and the untouched stale file after saving.");
            Check.That(store.LoadProjectAsync(path).GetAwaiter().GetResult().Input is not null, "Expected the saved file to load.");
        }
        finally { Cleanup(dir); }
    }

    private static void EnumsAreWrittenAsNamesAndNumericFilesStillLoad()
    {
        string dir = TempDir();
        try
        {
            string path = Path.Combine(dir, "p.nbdproj");
            DesignInput input = Base();
            LocalProjectStore store = new();
            store.SaveProjectAsync(path, new ProjectDocument { Input = input }).GetAwaiter().GetResult();
            JsonNode root = JsonNode.Parse(File.ReadAllText(path))!;
            Check.That(root["Version"]!.GetValue<string>() == "1.8", "Expected a 1.8 file.");
            JsonNode inputNode = root["Input"]!;
            Check.That(inputNode["CutMethod"]!.GetValue<string>() == nameof(CutMethod.BurnParallel), "Expected CutMethod as a name.");
            Check.That(inputNode["GeometryType"]!.GetValue<string>() == nameof(GeometryType.HorseshoeTunnel), "Expected GeometryType as a name.");

            // The same file as a 1.5 build wrote it: every enum as its integer.
            root["Version"] = "1.5";
            int converted = 0;
            foreach (System.Reflection.PropertyInfo p in typeof(DesignInput).GetProperties().Where(p => p.PropertyType.IsEnum))
            {
                if (inputNode[p.Name] is null) continue;
                inputNode[p.Name] = (int)p.GetValue(input)!;
                converted++;
            }
            Check.That(converted >= 3, $"Expected several enum properties to convert, got {converted}.");
            string numeric = Path.Combine(dir, "numeric.nbdproj");
            File.WriteAllText(numeric, root.ToJsonString());
            ProjectDocument back = store.LoadProjectAsync(numeric).GetAwaiter().GetResult();
            Check.That(back.Version == "1.5", "Expected the older file to keep its own version until it is saved again.");
            Check.That(back.Input is not null && Ser(back.Input) == Ser(input), "Expected a file with numeric enums to load with exactly the same values.");
        }
        finally { Cleanup(dir); }
    }

    private static void CloneKeepsEveryValueAndNaNDoesNotThrow()
    {
        DesignInput input = Base();
        input.DominantDipDirectionDeg = double.NaN;
        input.RMR = 61.5;
        DesignInput copy = input.Clone();
        Check.That(!ReferenceEquals(copy, input), "Expected a new object.");
        Check.That(Ser(copy) == Ser(input), "Expected the clone to equal the source by JSON.");
        Check.That(double.IsNaN(copy.DominantDipDirectionDeg) && copy.CutMethod == input.CutMethod && copy.RMR == 61.5,
            "Expected NaN and enums to survive the clone.");
        copy.Advance += 1;
        Check.That(copy.Advance != input.Advance, "Expected the clone to be independent of the source.");

        LearningContributionPackage package = new() { Records = [new AnonymizedRoundRecord { PullEfficiency = double.NaN }] };
        string json = "";
        Check.DoesNotThrow(() => json = LearningContributionExporter.ToJson(package), "exporting a package that holds NaN");
        Check.That(json.Contains("NaN"), "Expected NaN to be written as a named literal.");
    }

    private static void TwoProductsWithIdZeroSurviveTheSqliteRoundTrip()
    {
        string dir = TempDir();
        try
        {
            string path = Path.Combine(dir, "p.nbddb");
            ProjectDocument doc = new() { ExplosiveProducts = SeedData.Explosives() };
            doc.ExplosiveProducts.Add(new ExplosiveProduct { Id = 0, Manufacturer = "A", ProductName = "User one" });
            doc.ExplosiveProducts.Add(new ExplosiveProduct { Id = 0, Manufacturer = "B", ProductName = "User two" });
            doc.ExplosiveProducts.Add(new ExplosiveProduct { Id = 3, Manufacturer = "C", ProductName = "Repeats a seeded id" });
            int expected = doc.ExplosiveProducts.Count;
            SqliteProjectDatabase db = new(path);
            db.SaveDocumentAsync(doc).GetAwaiter().GetResult();
            ProjectDocument back = db.LoadDocumentAsync().GetAwaiter().GetResult();
            Check.That(back.ExplosiveProducts.Count == expected, $"Expected {expected} products after the round trip, got {back.ExplosiveProducts.Count}.");
            Check.That(back.ExplosiveProducts.Select(p => p.Id).Distinct().Count() == expected && back.ExplosiveProducts.All(p => p.Id > 0),
                "Expected every product to have a unique positive id.");
            Check.That(new[] { "User one", "User two", "Repeats a seeded id" }.All(n => back.ExplosiveProducts.Any(p => p.ProductName == n)),
                "Expected all three user products to survive.");
            db.SaveDocumentAsync(back).GetAwaiter().GetResult();
            Check.That(db.LoadDocumentAsync().GetAwaiter().GetResult().ExplosiveProducts.Count == expected, "Expected a stable second save.");
        }
        finally { Cleanup(dir); }
    }

    private static void OldDatabaseUpgradesToTheCurrentSchemaVersion()
    {
        string dir = TempDir();
        try
        {
            string path = Path.Combine(dir, "old.nbddb");
            using (SqliteConnection c = new($"Data Source={path}"))
            {
                c.Open();
                using SqliteCommand cmd = c.CreateCommand();
                cmd.CommandText = """
                    CREATE TABLE Projects (Id INTEGER PRIMARY KEY AUTOINCREMENT, ProjectName TEXT NOT NULL, TunnelName TEXT NOT NULL, CreatedAt TEXT NOT NULL, ModifiedAt TEXT NOT NULL);
                    CREATE TABLE NepalRockUnits (Id INTEGER PRIMARY KEY AUTOINCREMENT, Description TEXT NOT NULL);
                    INSERT INTO Projects(ProjectName,TunnelName,CreatedAt,ModifiedAt) VALUES('Old','T','2026-01-01T00:00:00','2026-01-01T00:00:00');
                    """;
                cmd.ExecuteNonQuery();
            }
            Check.That(UserVersion(path) == 0, "Expected an unversioned database to report user_version 0.");
            SqliteProjectDatabase db = new(path);
            ProjectDocument back = db.LoadDocumentAsync().GetAwaiter().GetResult();
            Check.That(back.Project.ProjectName == "Old", "Expected the old project row to survive the upgrade.");
            Check.That(UserVersion(path) == SqliteProjectDatabase.CurrentSchemaVersion, "Expected user_version to be stamped to the current schema version.");
            db.SaveDocumentAsync(back).GetAwaiter().GetResult();
            Check.That(db.LoadDocumentAsync().GetAwaiter().GetResult().Project.ProjectName == "Old", "Expected the upgraded database to save and load.");
        }
        finally { Cleanup(dir); }
    }

    private static void NewerDatabaseIsRefusedAndNotModified()
    {
        string dir = TempDir();
        try
        {
            string path = Path.Combine(dir, "new.nbddb");
            SqliteProjectDatabase db = new(path);
            db.SaveDocumentAsync(new ProjectDocument()).GetAwaiter().GetResult();
            int newer = SqliteProjectDatabase.CurrentSchemaVersion + 5;
            using (SqliteConnection c = new($"Data Source={path}"))
            {
                c.Open();
                using SqliteCommand cmd = c.CreateCommand();
                cmd.CommandText = $"PRAGMA user_version = {newer};";
                cmd.ExecuteNonQuery();
            }
            SqliteConnection.ClearAllPools();
            byte[] before = File.ReadAllBytes(path);
            foreach (Func<Task> op in new Func<Task>[] { () => db.LoadDocumentAsync(), () => db.SaveDocumentAsync(new ProjectDocument()) })
            {
                string message = "";
                try { op().GetAwaiter().GetResult(); }
                catch (InvalidDataException ex) { message = ex.Message; }
                Check.That(message.Contains(newer.ToString()) && message.Contains("not changed"), $"Expected a clear refusal, got '{message}'.");
            }
            SqliteConnection.ClearAllPools();
            Check.That(File.ReadAllBytes(path).SequenceEqual(before), "Expected the newer database to be byte-identical after the refused calls.");
            Check.That(UserVersion(path) == newer, "Expected user_version to be untouched.");
        }
        finally { Cleanup(dir); }
    }
}
