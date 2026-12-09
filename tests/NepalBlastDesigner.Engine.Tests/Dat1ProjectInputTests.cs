using System.Text.Json;
using Microsoft.Data.Sqlite;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Data;
using NepalBlastDesigner.Engine;

// DAT-1: the project file stores the engineer's input (Version 1.5), refuses newer or non-project
// files without touching them, and the .nbddb round trip carries the same fields.
internal static class Dat1ProjectInputTests
{
    private static readonly JsonSerializerOptions Json = new()
    {
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    /// <summary>Single registration point in Program.cs.</summary>
    public static void Run()
    {
        SaveBeforeAnyDesignReloadsInput();
        InputEditedAfterComputeSurvivesAndDiffersFromDesignInput();
        NewerVersionAndMissingFormatAreRefusedUnchanged();
        V13FileLoadsWithNullInput();
        SqliteRoundTripCarriesInputAndStaleFlag();
        SqliteOldDatabaseUpgradesAndPinsLegacyContourMode();
    }

    private static string Ser(DesignInput input) => JsonSerializer.Serialize(input, Json);

    private static string TempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nbd_dat1_" + Guid.NewGuid().ToString("N"));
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

    private static DesignInput EditedInput()
    {
        DesignInput input = Base();
        input.ProjectName = "Dat1 Project";
        input.Advance = 3.4; // differs from the 3.0 the design is computed with
        input.RMR = 61;
        return input;
    }

    private static void SaveBeforeAnyDesignReloadsInput()
    {
        string dir = TempDir();
        try
        {
            string path = Path.Combine(dir, "p.nbdproj");
            DesignInput input = EditedInput();
            LocalProjectStore store = new();
            store.SaveProjectAsync(path, new ProjectDocument { Input = input }).GetAwaiter().GetResult();
            ProjectDocument back = store.LoadProjectAsync(path).GetAwaiter().GetResult();
            Check.That(back.Version == "1.8", $"Expected Version 1.8, got {back.Version}.");
            Check.That(back.Designs.Count == 0, "Expected no design.");
            Check.That(back.Input is not null && Ser(back.Input) == Ser(input), "Expected the stored input to equal the saved input by JSON.");
        }
        finally { Cleanup(dir); }
    }

    private static void InputEditedAfterComputeSurvivesAndDiffersFromDesignInput()
    {
        string dir = TempDir();
        try
        {
            string path = Path.Combine(dir, "p.nbdproj");
            BlastDesign design = DesignEngine.Calculate(Base());
            DesignInput edited = EditedInput();
            LocalProjectStore store = new();
            store.SaveProjectAsync(path, new ProjectDocument { Designs = [design], Input = edited, DesignIsStale = true }).GetAwaiter().GetResult();
            ProjectDocument back = store.LoadProjectAsync(path).GetAwaiter().GetResult();
            Check.That(back.Input is not null && Ser(back.Input) == Ser(edited), "Expected the edited input to survive.");
            Check.That(back.Input!.Advance == 3.4 && back.Designs[0].Input.Advance == 3.0, "Expected the stored input to differ from design.Input.");
            Check.That(back.DesignIsStale, "Expected the stale flag to round-trip as true.");
            store.SaveProjectAsync(path, new ProjectDocument { Designs = [design], Input = design.Input }).GetAwaiter().GetResult();
            Check.That(!store.LoadProjectAsync(path).GetAwaiter().GetResult().DesignIsStale, "Expected the stale flag to round-trip as false.");
        }
        finally { Cleanup(dir); }
    }

    private static void NewerVersionAndMissingFormatAreRefusedUnchanged()
    {
        string dir = TempDir();
        try
        {
            LocalProjectStore store = new();
            string newer = Path.Combine(dir, "newer.nbdproj");
            const string newerJson = "{ \"Format\": \"nbdproj\", \"Version\": \"9.0\", \"Project\": { \"ProjectName\": \"X\" }, \"FutureField\": 1 }";
            File.WriteAllText(newer, newerJson);
            string noFormat = Path.Combine(dir, "noformat.nbdproj");
            const string noFormatJson = "{ \"Version\": \"1.3\", \"Project\": { \"ProjectName\": \"X\" } }";
            File.WriteAllText(noFormat, noFormatJson);

            string message = "";
            try { store.LoadProjectAsync(newer).GetAwaiter().GetResult(); }
            catch (InvalidDataException ex) { message = ex.Message; }
            Check.That(message.Contains("9.0") && message.Contains(ProjectDocument.CurrentVersion) && message.Contains("not changed"),
                $"Expected a refusal naming both versions and saying the file was not changed, got '{message}'.");
            bool refused = false;
            try { store.LoadProjectAsync(noFormat).GetAwaiter().GetResult(); }
            catch (InvalidDataException) { refused = true; }
            Check.That(refused, "Expected a JSON object without Format to be refused.");
            Check.That(File.ReadAllText(newer) == newerJson && File.ReadAllText(noFormat) == noFormatJson, "Expected both files to be unchanged on disk.");
            Check.That(Directory.GetFiles(dir).Length == 2, "Expected no stray files (.tmp/.bak) next to the refused files.");
        }
        finally { Cleanup(dir); }
    }

    private static void V13FileLoadsWithNullInput()
    {
        string dir = TempDir();
        try
        {
            string path = Path.Combine(dir, "old.nbdproj");
            File.WriteAllText(path, """
            { "Format": "nbdproj", "Version": "1.3", "Project": { "ProjectName": "Old", "TunnelName": "T" },
              "Designs": [ { "Input": { "ProjectName": "Old", "Advance": 3.0 }, "TotalHoles": 10 } ] }
            """);
            ProjectDocument back = new LocalProjectStore().LoadProjectAsync(path).GetAwaiter().GetResult();
            Check.That(back.Input is null, "Expected Input == null for a 1.3 file.");
            Check.That(!back.DesignIsStale, "Expected DesignIsStale == false for a 1.3 file.");
            Check.That(back.Designs.Count == 1 && back.Designs[0].Input.ContourChargingMode == ContourChargingMode.DoedPractice,
                "Expected the legacy contour-mode pin to still apply to the 1.3 file.");
        }
        finally { Cleanup(dir); }
    }

    private static void SqliteRoundTripCarriesInputAndStaleFlag()
    {
        string dir = TempDir();
        try
        {
            string path = Path.Combine(dir, "p.nbddb");
            BlastDesign design = DesignEngine.Calculate(Base());
            DesignInput edited = EditedInput();
            SqliteProjectDatabase db = new(path);
            db.SaveDocumentAsync(new ProjectDocument { Designs = [design], Input = edited, DesignIsStale = true }).GetAwaiter().GetResult();
            ProjectDocument back = new SqliteProjectDatabase(path).LoadDocumentAsync().GetAwaiter().GetResult();
            Check.That(back.Input is not null && Ser(back.Input) == Ser(edited), "Expected the input to round-trip through SQLite.");
            Check.That(back.DesignIsStale, "Expected the stale flag to round-trip through SQLite.");
            db.SaveDocumentAsync(new ProjectDocument { Designs = [design] }).GetAwaiter().GetResult();
            back = db.LoadDocumentAsync().GetAwaiter().GetResult();
            Check.That(back.Input is null && !back.DesignIsStale, "Expected null input and a clear stale flag when none was saved.");
        }
        finally { Cleanup(dir); }
    }

    private static void SqliteOldDatabaseUpgradesAndPinsLegacyContourMode()
    {
        string dir = TempDir();
        try
        {
            string path = Path.Combine(dir, "old.nbddb");
            // A database as written before DAT-1: Projects has no InputJson / DesignIsStale columns.
            using (SqliteConnection c = new($"Data Source={path}"))
            {
                c.Open();
                using SqliteCommand cmd = c.CreateCommand();
                cmd.CommandText = """
                    CREATE TABLE Projects (Id INTEGER PRIMARY KEY AUTOINCREMENT, ProjectName TEXT NOT NULL, TunnelName TEXT NOT NULL, CreatedAt TEXT NOT NULL, ModifiedAt TEXT NOT NULL, SettingsJson TEXT);
                    CREATE TABLE Designs (Id INTEGER PRIMARY KEY AUTOINCREMENT, DesignJson TEXT NOT NULL);
                    INSERT INTO Projects(ProjectName,TunnelName,CreatedAt,ModifiedAt) VALUES('Old','T','2026-01-01T00:00:00','2026-01-01T00:00:00');
                    INSERT INTO Designs(DesignJson) VALUES('{"Input":{"ProjectName":"Old","Advance":3.0},"TotalHoles":10}');
                    """;
                cmd.ExecuteNonQuery();
            }
            ProjectDocument back = new SqliteProjectDatabase(path).LoadDocumentAsync().GetAwaiter().GetResult();
            Check.That(back.Project.ProjectName == "Old" && back.Input is null && !back.DesignIsStale, "Expected an old database to load with no input and not stale.");
            Check.That(back.Designs.Count == 1 && back.Designs[0].Input.ContourChargingMode == ContourChargingMode.DoedPractice,
                "Expected the .nbddb loader to pin a legacy design's contour mode to DoedPractice.");
        }
        finally { Cleanup(dir); }
    }
}
