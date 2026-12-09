using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Data;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Intelligence;

// DAT-2: a field result belongs to the design it was fired under, ids are unique, only Production
// results calibrate, the learning settings are read, one quality scorer, a verifiable package checksum.
internal static class Dat2FieldResultTests
{
    /// <summary>Single registration point in Program.cs.</summary>
    public static void Run()
    {
        ResultIsEvaluatedAgainstItsOwnDesign();
        SameDesignIsStoredOnceAndSurvivesReload();
        UnboundResultIsExcludedCountedAndNeverFallsBack();
        IdsStayUniqueAfterADeleteAndAreRepairedOnLoad();
        SnapshotRoundIdsAreNotAllZeroAndAMissDoesNotFallBack();
        RecordTypeDefaultsToProductionAndOnlyProductionCalibrates();
        LearningSettingsAreRead();
        OneScorerGradesTheSqliteRowAndTheLearningCode();
        OldProjectFilesLoadAsProductionAndUnbound();
        OldSqliteDatabasesUpgradeToVersion4();
        PackageChecksumVerifiesAndRecordIdsAreUnique();
    }

    private static string TempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nbd_dat2_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void Cleanup(string dir)
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(dir, true);
    }

    private static BlastDesign Design(double rmr, double advance)
    {
        DesignInput input = TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, advance);
        input.RMR = rmr;
        return DesignEngine.Calculate(input);
    }

    /// <summary>A complete, verified result: grades A against a design that has a rock class and holes.</summary>
    private static FieldResult Result(BlastDesign design, double pull = 0.9) => new()
    {
        Chainage = "CH 0+030",
        Shift = "Day",
        DrillJumboType = "Two-boom jumbo",
        HoleMarkingMethod = "Total station",
        DrillingAccuracyRating = 4,
        AverageHoleDeviation = 0.06,
        PlannedAdvance = design.Input.Advance,
        ActualAdvance = design.Input.Advance * pull,
        PullEfficiency = pull,
        MeasuredOverbreak = 0.25,
        DrillingTimeHours = 3,
        ChargingTimeHours = 1,
        VentilationTimeHours = 0.5,
        MuckingTimeHours = 2,
        SupportTimeHours = 1,
        VerifiedBy = "Test",
        VerificationDate = DateTime.Today
    };

    private static void ResultIsEvaluatedAgainstItsOwnDesign()
    {
        BlastDesign a = Design(35, 2.5);
        BlastDesign b = Design(72, 3.5);
        List<DesignSnapshotRecord> snapshots = [];
        FieldResult r1 = Result(a);
        FieldResult r2 = Result(b);
        DesignSnapshotService.BindResult(r1, snapshots, a, DesignSnapshotReason.Computed);
        DesignSnapshotService.BindResult(r2, snapshots, b, DesignSnapshotReason.Computed); // the design changed afterwards
        Check.That(snapshots.Count == 2 && r1.DesignSnapshotId != r2.DesignSnapshotId && r1.DesignSnapshotId.Length > 0,
            "Expected one snapshot per distinct design, each with its own id.");

        // Today's design is B. The pairing must still read A's rock class and planned advance for r1.
        LearningPairing pairing = LearningPairer.Pair([r1, r2], r => DesignSnapshotService.FeaturesFor(r, snapshots));
        Check.That(pairing.UnboundCount == 0 && pairing.Records.Count == 2, "Expected both results to pair.");
        LearningFeatureSnapshot f1 = pairing.Records[0].Features;
        LearningFeatureSnapshot f2 = pairing.Records[1].Features;
        Check.That(f1.RMR == a.Input.RMR && f2.RMR == b.Input.RMR && f1.RMR != f2.RMR,
            $"Expected each result to carry its own rock class, got {f1.RMR} and {f2.RMR}.");
        Check.That(f1.PlannedAdvance == 2.5 && f2.PlannedAdvance == 3.5, "Expected each result to carry its own planned advance.");
        Check.That(f1.BlastRoundId == r1.BlastRoundId, "Expected the paired features to carry the result's round id.");
    }

    private static void SameDesignIsStoredOnceAndSurvivesReload()
    {
        string dir = TempDir();
        try
        {
            BlastDesign a = Design(50, 3.0);
            List<DesignSnapshotRecord> snapshots = [];
            List<FieldResult> results = [];
            for (int i = 0; i < 3; i++)
            {
                FieldResult r = Result(a);
                r.FieldResultId = FieldResultIds.NextResultId(results);
                r.BlastRoundId = FieldResultIds.NextRoundId(results);
                DesignSnapshotService.BindResult(r, snapshots, a, DesignSnapshotReason.Computed);
                results.Add(r);
            }
            Check.That(snapshots.Count == 1 && results.All(r => r.DesignSnapshotId == snapshots[0].SnapshotId),
                "Expected three results fired under one design to share one stored snapshot.");

            ProjectDocument doc = new() { Designs = [a], DesignSnapshots = snapshots, FieldResults = results };
            string json = Path.Combine(dir, "p.nbdproj");
            string db = Path.Combine(dir, "p.nbddb");
            LocalProjectStore store = new();
            store.SaveProjectAsync(json, doc).GetAwaiter().GetResult();
            new SqliteProjectDatabase(db).SaveDocumentAsync(doc).GetAwaiter().GetResult();
            foreach (ProjectDocument back in new[] { store.LoadProjectAsync(json).GetAwaiter().GetResult(), new SqliteProjectDatabase(db).LoadDocumentAsync().GetAwaiter().GetResult() })
            {
                Check.That(back.Version == "1.8" || back.Version.Length > 0, "Expected a version.");
                Check.That(back.DesignSnapshots.Count == 1 && back.DesignSnapshots[0].SnapshotId == snapshots[0].SnapshotId, "Expected the snapshot id to round-trip.");
                Check.That(back.FieldResults.All(r => r.DesignSnapshotId == snapshots[0].SnapshotId), "Expected the result binding to round-trip.");
                // Recording another result after a reload finds the stored copy by content: no second copy.
                List<DesignSnapshotRecord> loaded = back.DesignSnapshots.ToList();
                string id = DesignSnapshotService.FindOrAppendSnapshot(loaded, a, DesignSnapshotReason.Computed);
                Check.That(loaded.Count == 1 && id == snapshots[0].SnapshotId, "Expected the reloaded snapshot to be found again, not appended.");
            }
            // A different design is appended, never merged.
            List<DesignSnapshotRecord> two = snapshots.ToList();
            DesignSnapshotService.FindOrAppendSnapshot(two, Design(50, 3.5), DesignSnapshotReason.Computed);
            Check.That(two.Count == 2, "Expected a different design to get its own snapshot.");
            Check.That(File.Exists(json) && new FileInfo(json).Length > 0, "Expected a project file.");
        }
        finally { Cleanup(dir); }
    }

    private static void UnboundResultIsExcludedCountedAndNeverFallsBack()
    {
        BlastDesign a = Design(35, 2.5);
        List<DesignSnapshotRecord> snapshots = [];
        FieldResult bound = Result(a);
        DesignSnapshotService.BindResult(bound, snapshots, a, DesignSnapshotReason.Computed);
        FieldResult oldFile = Result(a); // no snapshot id: a file written before 1.7
        FieldResult gone = Result(a);
        gone.DesignSnapshotId = "does-not-exist"; // a snapshot id that matches nothing must not pick the first snapshot
        LearningPairing pairing = LearningPairer.Pair([bound, oldFile, gone], r => DesignSnapshotService.FeaturesFor(r, snapshots));
        Check.That(pairing.Records.Count == 1 && pairing.UnboundCount == 2, $"Expected 1 paired and 2 unbound, got {pairing.Records.Count} and {pairing.UnboundCount}.");
        Check.That(ReferenceEquals(pairing.Records[0].Result, bound), "Expected only the bound result to be paired.");
        Check.That(DesignSnapshotService.FeaturesFor(gone, snapshots) is null, "Expected a missing snapshot to give no features, not the first snapshot.");
    }

    private static void IdsStayUniqueAfterADeleteAndAreRepairedOnLoad()
    {
        List<FieldResult> list = [];
        for (int i = 0; i < 3; i++)
            list.Add(new FieldResult { FieldResultId = FieldResultIds.NextResultId(list), BlastRoundId = FieldResultIds.NextRoundId(list) });
        list.RemoveAt(0); // ids 2 and 3 remain; Count + 1 would hand out 3 again
        int round = FieldResultIds.NextRoundId(list);
        int id = FieldResultIds.NextResultId(list);
        Check.That(list.All(r => r.BlastRoundId != round && r.FieldResultId != id) && round == 4 && id == 4,
            $"Expected 4 and 4 after deleting the first of three, got {round} and {id}.");
        list.Add(new FieldResult { FieldResultId = id, BlastRoundId = round });
        list.RemoveAt(list.Count - 1); // delete the highest, add again: unique among the live results
        Check.That(FieldResultIds.NextRoundId(list) == 4, "Expected max + 1 over the live results.");

        // Files written by the Count + 1 code: zeros and repeats.
        List<FieldResult> old = [new() { BlastRoundId = 1 }, new() { BlastRoundId = 1 }, new() { BlastRoundId = 0 }, new() { BlastRoundId = 2, FieldResultId = 5 }];
        FieldResultIds.Normalize(old);
        Check.That(old.Select(r => r.BlastRoundId).Distinct().Count() == 4 && old.All(r => r.BlastRoundId > 0), "Expected unique positive round ids after Normalize.");
        Check.That(old.Select(r => r.FieldResultId).Distinct().Count() == 4 && old.All(r => r.FieldResultId > 0), "Expected unique positive result ids after Normalize.");
        Check.That(old[0].BlastRoundId == 1 && old[3].BlastRoundId == 2 && old[3].FieldResultId == 5, "Expected the first holder of an id to keep it.");
    }

    private static void SnapshotRoundIdsAreNotAllZeroAndAMissDoesNotFallBack()
    {
        string dir = TempDir();
        try
        {
            BlastDesign a = Design(35, 2.5);
            BlastDesign b = Design(72, 3.5);
            List<DesignSnapshotRecord> snapshots = [];
            FieldResult r1 = Result(a); r1.FieldResultId = 1; r1.BlastRoundId = 1;
            FieldResult r2 = Result(b); r2.FieldResultId = 2; r2.BlastRoundId = 2;
            DesignSnapshotService.BindResult(r1, snapshots, a, DesignSnapshotReason.Computed);
            DesignSnapshotService.BindResult(r2, snapshots, b, DesignSnapshotReason.Computed);
            FieldResult miss = Result(a); miss.FieldResultId = 3; miss.BlastRoundId = 3; miss.DesignSnapshotId = "nope";
            ProjectDocument doc = new() { Designs = [b], DesignSnapshots = snapshots, FieldResults = [r1, r2, miss] };
            SqliteProjectDatabase db = new(Path.Combine(dir, "p.nbddb"));
            db.SaveDocumentAsync(doc).GetAwaiter().GetResult();
            ProjectDocument back = db.LoadDocumentAsync().GetAwaiter().GetResult();
            List<int> rounds = back.LearningFeatureSnapshots.Select(s => s.BlastRoundId).OrderBy(x => x).ToList();
            Check.That(rounds.SequenceEqual([1, 2]), $"Expected feature rows for rounds 1 and 2 only, got [{string.Join(",", rounds)}].");
            LearningFeatureSnapshot row1 = back.LearningFeatureSnapshots.Single(s => s.BlastRoundId == 1);
            Check.That(row1.RMR == a.Input.RMR && row1.PlannedAdvance == 2.5, "Expected round 1's row to hold round 1's design, not the first or the current one.");
            // The miss is graded on its own fields (no rock class, no hole count): C, not the A it would get from a borrowed snapshot.
            List<string> grades = db.ReadFieldResultQualityGradesAsync().GetAwaiter().GetResult();
            Check.That(grades.SequenceEqual(["A", "A", "C"]), $"Expected grades A, A, C, got {string.Join(",", grades)}.");
        }
        finally { Cleanup(dir); }
    }

    private static List<LearningRecord> Records(int count, Action<int, FieldResult>? tweak = null)
    {
        BlastDesign a = Design(35, 3.0);
        LearningFeatureSnapshot features = LearningFeatures.FromDesign(a);
        List<LearningRecord> list = [];
        for (int i = 1; i <= count; i++)
        {
            FieldResult r = Result(a, 0.8);
            r.FieldResultId = i;
            r.BlastRoundId = i;
            tweak?.Invoke(i, r);
            list.Add(new LearningRecord(features, r));
        }
        return list;
    }

    private static void RecordTypeDefaultsToProductionAndOnlyProductionCalibrates()
    {
        Check.That(new FieldResult().RecordType == RecordType.Production, "Expected the default to be Production.");
        FieldResult fromOld = JsonSerializer.Deserialize<FieldResult>("{\"BlastRoundId\":1,\"ActualAdvance\":2.5}", ProjectJson.Options)!;
        Check.That(fromOld.RecordType == RecordType.Production && fromOld.DesignSnapshotId == "", "Expected an old result to read as Production with no binding.");
        string written = JsonSerializer.Serialize(new FieldResult { RecordType = RecordType.Trial }, ProjectJson.Options);
        Check.That(written.Contains("\"RecordType\":\"Trial\""), "Expected the record type to be written by name.");

        List<LearningRecord> all = Records(8, (i, r) => { if (i == 7) r.RecordType = RecordType.Trial; if (i == 8) r.RecordType = RecordType.Excluded; });
        PullEfficiencySummary group = FieldResultAnalyzer.PullEfficiencyByRockClass(all).Single();
        Check.That(group.Count == 6, $"Expected only the 6 Production results in the group, got {group.Count}.");
        Check.That(FieldResultAnalyzer.OverbreakByGeology(all).Single().Count == 6 && FieldResultAnalyzer.CutMethodPerformance(all).Single().Count == 6
            && FieldResultAnalyzer.CycleTimeByEquipment(all).Single().Count == 6, "Expected every analyser to count Production results only.");
        Check.That(FieldResultAnalyzer.WarningAccuracy(all).Sum(s => s.Count) == 6, "Expected the warning-accuracy summary to count Production results only.");
        Check.That(!DataQualityChecker.IsCalibrationEligible(all[6].Result, all[6].Features) && DataQualityChecker.Explain(all[6].Result, all[6].Features).Contains("Trial"),
            "Expected a trial result to be ineligible and explained as such.");

        // Trials alone make no suggestion even though they would be six poor rounds.
        List<LearningRecord> trials = Records(6, (_, r) => r.RecordType = RecordType.Trial);
        Check.That(CalibrationSuggestionEngine.Suggest(trials).Count == 0, "Expected trial results to produce no suggestion.");
        Check.That(CalibrationSuggestionEngine.Suggest(Records(6)).Count > 0, "Expected six poor Production rounds to produce a suggestion.");
        Check.That(LearningContributionExporter.BuildPackage(all).Records.Count == 6, "Expected the contribution package to hold Production records only.");
    }

    private static void LearningSettingsAreRead()
    {
        List<LearningRecord> three = Records(3);
        List<LearningRecord> six = Records(6);
        Check.That(CalibrationSuggestionEngine.Suggest(three, new ProjectSettings { MinimumCalibrationRounds = 5 }).Count == 0, "Expected no suggestion from 3 rounds with a minimum of 5.");
        Check.That(CalibrationSuggestionEngine.Suggest(three, new ProjectSettings { MinimumCalibrationRounds = 3 }).Count > 0, "Expected a suggestion from 3 rounds with a minimum of 3.");
        Check.That(CalibrationSuggestionEngine.Suggest(six, new ProjectSettings { MinimumCalibrationRounds = 8 }).Count == 0, "Expected no suggestion from 6 rounds with a minimum of 8.");
        Check.That(CalibrationSuggestionEngine.Suggest(six, new ProjectSettings { EnableLocalLearning = false }).Count == 0, "Expected no suggestion when local learning is off.");
        Check.That(CalibrationSuggestionEngine.Suggest(six, new ProjectSettings()).Count == CalibrationSuggestionEngine.Suggest(six).Count, "Expected default settings to behave as before.");

        bool refused = !LearningContributionExporter.TryBuildPackage(six, new ProjectSettings { AllowAnonymizedExport = false }, out LearningContributionPackage? none, out string message);
        Check.That(refused && none is null && message.Contains("Allow anonymized export"), "Expected the export to be refused with a message when it is not allowed.");
        bool allowed = LearningContributionExporter.TryBuildPackage(six, new ProjectSettings { AllowAnonymizedExport = true }, out LearningContributionPackage? package, out _);
        Check.That(allowed && package is not null && package.Records.Count > 0, "Expected the export to build when it is allowed.");
    }

    private static void OneScorerGradesTheSqliteRowAndTheLearningCode()
    {
        string dir = TempDir();
        try
        {
            BlastDesign a = Design(35, 2.5);
            List<DesignSnapshotRecord> snapshots = [];
            FieldResult bound = Result(a); bound.FieldResultId = 1; bound.BlastRoundId = 1;
            DesignSnapshotService.BindResult(bound, snapshots, a, DesignSnapshotReason.Computed);
            FieldResult partial = Result(a); partial.FieldResultId = 2; partial.BlastRoundId = 2; partial.Shift = ""; partial.DrillJumboType = "";
            DesignSnapshotService.BindResult(partial, snapshots, a, DesignSnapshotReason.Computed);
            FieldResult abnormal = Result(a); abnormal.FieldResultId = 3; abnormal.BlastRoundId = 3; abnormal.AbnormalEvent = true;
            DesignSnapshotService.BindResult(abnormal, snapshots, a, DesignSnapshotReason.Computed);
            SqliteProjectDatabase db = new(Path.Combine(dir, "p.nbddb"));
            db.SaveDocumentAsync(new ProjectDocument { Designs = [a], DesignSnapshots = snapshots, FieldResults = [bound, partial, abnormal] }).GetAwaiter().GetResult();
            List<string> stored = db.ReadFieldResultQualityGradesAsync().GetAwaiter().GetResult();
            string[] expected = new[] { bound, partial, abnormal }
                .Select(r => DataQualityChecker.Score(r, DesignSnapshotService.FeaturesFor(r, snapshots)!).ToString()).ToArray();
            Check.That(stored.SequenceEqual(expected) && expected.SequenceEqual(["A", "C", "X"]),
                $"Expected the stored grades to equal the shared scorer (A, C, X), got {string.Join(",", stored)} vs {string.Join(",", expected)}.");
        }
        finally { Cleanup(dir); }
    }

    private static void OldProjectFilesLoadAsProductionAndUnbound()
    {
        string dir = TempDir();
        try
        {
            LocalProjectStore store = new();
            // 1.3: numeric enums, repeated round ids, no FieldResultId, no RecordType, no DesignSnapshotId.
            string v13 = Path.Combine(dir, "v13.nbdproj");
            File.WriteAllText(v13, "{ \"Format\": \"nbdproj\", \"Version\": \"1.3\", \"Project\": { \"ProjectName\": \"Old\" }, \"FieldResults\": [" +
                "{ \"BlastRoundId\": 2, \"ActualAdvance\": 2.5, \"ContourQualityRating\": 2 }, { \"BlastRoundId\": 2, \"ActualAdvance\": 2.4 }, { \"ActualAdvance\": 2.3 } ] }");
            ProjectDocument old13 = store.LoadProjectAsync(v13).GetAwaiter().GetResult();
            Check.That(old13.Version == "1.3" && old13.FieldResults.Count == 3, "Expected the 1.3 file to load.");
            Check.That(old13.FieldResults.All(r => r.RecordType == RecordType.Production && r.DesignSnapshotId == ""), "Expected old results to be Production and unbound.");
            Check.That(old13.FieldResults.Select(r => r.BlastRoundId).Distinct().Count() == 3 && old13.FieldResults.Select(r => r.FieldResultId).Distinct().Count() == 3,
                "Expected the repeated and missing ids to be made unique at load.");
            LearningPairing pairing = LearningPairer.Pair(old13.FieldResults, r => DesignSnapshotService.FeaturesFor(r, old13.DesignSnapshots));
            Check.That(pairing.Records.Count == 0 && pairing.UnboundCount == 3, "Expected old results to be counted as unbound, none used for calibration.");

            // 1.5 and 1.6 shapes: a current save with the new properties removed and the version set back.
            BlastDesign a = Design(35, 2.5);
            foreach (string version in new[] { "1.5", "1.6" })
            {
                string path = Path.Combine(dir, $"v{version}.nbdproj");
                store.SaveProjectAsync(path, new ProjectDocument { Designs = [a], FieldResults = [Result(a)] }).GetAwaiter().GetResult();
                JsonNode root = JsonNode.Parse(File.ReadAllText(path))!;
                root["Version"] = version;
                JsonObject fr = root["FieldResults"]![0]!.AsObject();
                fr.Remove("RecordType"); fr.Remove("DesignSnapshotId"); fr.Remove("FieldResultId");
                File.WriteAllText(path, root.ToJsonString());
                ProjectDocument back = store.LoadProjectAsync(path).GetAwaiter().GetResult();
                Check.That(back.Version == version && back.FieldResults[0].RecordType == RecordType.Production && back.FieldResults[0].DesignSnapshotId == "" && back.FieldResults[0].FieldResultId > 0,
                    $"Expected the {version} file to load as Production, unbound, with an id.");
            }
        }
        finally { Cleanup(dir); }
    }

    private static void OldSqliteDatabasesUpgradeToVersion4()
    {
        Check.That(SqliteProjectDatabase.CurrentSchemaVersion >= 4, "Expected schema version 4 or later.");
        string dir = TempDir();
        try
        {
            // user_version 0: the first-release tables, a result with no new properties.
            string v0 = Path.Combine(dir, "v0.nbddb");
            using (SqliteConnection c = new($"Data Source={v0}"))
            {
                c.Open();
                using SqliteCommand cmd = c.CreateCommand();
                cmd.CommandText = """
                    CREATE TABLE Projects (Id INTEGER PRIMARY KEY AUTOINCREMENT, ProjectName TEXT NOT NULL, TunnelName TEXT NOT NULL, CreatedAt TEXT NOT NULL, ModifiedAt TEXT NOT NULL, SettingsJson TEXT);
                    CREATE TABLE FieldResults (Id INTEGER PRIMARY KEY AUTOINCREMENT, BlastRoundId INTEGER, Chainage TEXT, BlastDate TEXT, ActualAdvance REAL, PullEfficiency REAL, MeasuredOverbreak REAL, VerifiedBy TEXT, QualityGrade TEXT, ResultJson TEXT NOT NULL);
                    INSERT INTO Projects(ProjectName,TunnelName,CreatedAt,ModifiedAt) VALUES('Old','T','2026-01-01T00:00:00','2026-01-01T00:00:00');
                    INSERT INTO FieldResults(BlastRoundId,ResultJson) VALUES(1,'{"BlastRoundId":1,"ActualAdvance":2.5}');
                    INSERT INTO FieldResults(BlastRoundId,ResultJson) VALUES(1,'{"BlastRoundId":1,"ActualAdvance":2.4}');
                    """;
                cmd.ExecuteNonQuery();
            }
            ProjectDocument back0 = new SqliteProjectDatabase(v0).LoadDocumentAsync().GetAwaiter().GetResult();
            Check.That(back0.FieldResults.Count == 2 && back0.FieldResults.All(r => r.RecordType == RecordType.Production && r.DesignSnapshotId == ""), "Expected user_version 0 results to load as Production, unbound.");
            Check.That(back0.FieldResults.Select(r => r.BlastRoundId).Distinct().Count() == 2, "Expected repeated round ids to be repaired.");

            // user_version 3: a database written by the previous build (no migration-4 columns).
            string v3 = Path.Combine(dir, "v3.nbddb");
            BlastDesign a = Design(35, 2.5);
            FieldResult r = Result(a); r.FieldResultId = 1; r.BlastRoundId = 1;
            new SqliteProjectDatabase(v3).SaveDocumentAsync(new ProjectDocument { Designs = [a], FieldResults = [r] }).GetAwaiter().GetResult();
            SqliteConnection.ClearAllPools();
            using (SqliteConnection c = new($"Data Source={v3}"))
            {
                c.Open();
                using SqliteCommand cmd = c.CreateCommand();
                cmd.CommandText = """
                    ALTER TABLE FieldResults DROP COLUMN RecordType;
                    ALTER TABLE FieldResults DROP COLUMN DesignSnapshotId;
                    DROP INDEX IF EXISTS UX_DesignSnapshots_SnapshotId;
                    ALTER TABLE DesignSnapshots DROP COLUMN SnapshotId;
                    UPDATE FieldResults SET ResultJson = json_remove(ResultJson, '$.RecordType', '$.DesignSnapshotId');
                    PRAGMA user_version = 3;
                    """;
                cmd.ExecuteNonQuery();
            }
            SqliteConnection.ClearAllPools();
            SqliteProjectDatabase db3 = new(v3);
            ProjectDocument back3 = db3.LoadDocumentAsync().GetAwaiter().GetResult();
            Check.That(back3.FieldResults.Count == 1 && back3.FieldResults[0].RecordType == RecordType.Production && back3.FieldResults[0].DesignSnapshotId == "",
                "Expected a version-3 database to load as Production, unbound.");
            db3.SaveDocumentAsync(back3).GetAwaiter().GetResult();
            SqliteConnection.ClearAllPools();
            using SqliteConnection check = new($"Data Source={v3}");
            check.Open();
            using SqliteCommand version = check.CreateCommand();
            version.CommandText = "PRAGMA user_version;";
            Check.That(Convert.ToInt32(version.ExecuteScalar(), CultureInfo.InvariantCulture) == SqliteProjectDatabase.CurrentSchemaVersion, "Expected the database to be stamped with the current version.");
        }
        finally { Cleanup(dir); }
    }

    private static void PackageChecksumVerifiesAndRecordIdsAreUnique()
    {
        List<LearningRecord> records = Records(6, (i, r) => r.ActualAdvance = 2.4); // same advance, same round features: only the ids differ
        LearningContributionPackage package = LearningContributionExporter.BuildPackage(records);
        Check.That(package.Records.Count == 6 && package.Records.Select(r => r.RecordId).Distinct().Count() == 6, "Expected six unique record ids when only the result ids differ.");

        string json = LearningContributionExporter.ToJson(package);
        Check.That(LearningContributionExporter.Verify(json), "Expected the written package to verify.");
        Check.That(LearningContributionExporter.Verify(json.Replace("\r\n", "\n")) && LearningContributionExporter.Verify(json.Replace("\r\n", "\n").Replace("\n", "\r\n")),
            "Expected the checksum not to depend on the line ending.");
        int at = json.IndexOf("\"ActualAdvance\": 2.4", StringComparison.Ordinal);
        Check.That(at > 0, "Expected an advance value to change.");
        string tampered = json.Remove(at + "\"ActualAdvance\": 2.".Length, 1).Insert(at + "\"ActualAdvance\": 2.".Length, "5");
        Check.That(!LearningContributionExporter.Verify(tampered), "Expected a changed byte to fail verification.");

        // NaN in a record no longer breaks the checksum.
        List<LearningRecord> withNaN = Records(6, (i, r) => { if (i == 1) r.PullEfficiency = double.NaN; });
        string nanJson = "";
        Check.DoesNotThrow(() => nanJson = LearningContributionExporter.ToJson(LearningContributionExporter.BuildPackage(withNaN)), "building and writing a package that holds NaN");
        Check.That(LearningContributionExporter.Verify(nanJson), "Expected a package holding NaN to verify.");

        // The ids and the checksum do not depend on the machine's culture.
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            comma.NumberFormat.NumberDecimalSeparator = ",";
            comma.NumberFormat.NegativeSign = "~";
            CultureInfo.CurrentCulture = comma;
            LearningContributionPackage underComma = LearningContributionExporter.BuildPackage(records);
            Check.That(underComma.Records.Select(r => r.RecordId).SequenceEqual(package.Records.Select(r => r.RecordId)), "Expected record ids to be the same under a comma-decimal culture.");
            Check.That(LearningContributionExporter.Verify(json), "Expected verification to be the same under a comma-decimal culture.");
        }
        finally { CultureInfo.CurrentCulture = before; }

        // Two results identical in every keyed field still get different ids.
        List<LearningRecord> twins = Records(2);
        twins[1].Result.FieldResultId = twins[0].Result.FieldResultId;
        twins[1].Result.BlastRoundId = twins[0].Result.BlastRoundId;
        Check.That(LearningContributionExporter.BuildPackage(twins).Records.Select(r => r.RecordId).Distinct().Count() == 2, "Expected identical results to get distinct ids.");
    }
}
