using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Data;

public sealed class SqliteProjectDatabase
{
    private static readonly JsonSerializerOptions JsonOptions = ProjectJson.Options;

    public string DatabasePath { get; }

    /// <summary>DAT-7: set by <see cref="LoadDocumentAsync"/> when the file failed its integrity check and the
    /// document was read straight from the damaged file without changing it. The file is never written
    /// (Initialize and Save refuse it); the caller shows this text and treats the project as a copy.</summary>
    public string? ReadOnlyReason { get; private set; }

    public SqliteProjectDatabase(string databasePath)
    {
        DatabasePath = databasePath;
    }

    /// <summary>Ordered schema migrations (DAT-3). The database's PRAGMA user_version is the number of
    /// the last migration applied; a fresh or pre-versioning database reports 0. Only ever append
    /// to this list - never edit or reorder an entry that has shipped.</summary>
    private static readonly (int Version, Func<SqliteConnection, CancellationToken, Task> Apply)[] Migrations =
    [
        (1, CreateBaselineTablesAsync),
        (2, (c, ct) => AddSettingsColumnsAsync(c, ct)),
        (3, (c, ct) => AddInputColumnsAsync(c, ct)),
        (4, (c, ct) => AddRecordBindingColumnsAsync(c, ct)),
        (5, HardenSchemaAsync),
    ];

    /// <summary>The schema version this build writes and understands.</summary>
    public static int CurrentSchemaVersion => Migrations[^1].Version;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath) ?? ".");
        await CheckIntegrityAsync(cancellationToken).ConfigureAwait(false);
        await using SqliteConnection connection = OpenConnection();
        await MigrateAsync(connection, cancellationToken).ConfigureAwait(false);
        await SeedReferenceDataAsync(connection, cancellationToken).ConfigureAwait(false);
    }

    private async Task MigrateAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        int found = await ReadUserVersionAsync(connection, cancellationToken).ConfigureAwait(false);
        RefuseNewerSchema(found);
        if (found == CurrentSchemaVersion) return;
        BackupBeforeMigration(connection, found);
        // All pending steps and the version stamp commit together or not at all (DDL is transactional in SQLite).
        await ExecuteAsync(connection, "BEGIN IMMEDIATE;", cancellationToken).ConfigureAwait(false);
        try
        {
            found = await ReadUserVersionAsync(connection, cancellationToken).ConfigureAwait(false); // another process may have migrated
            RefuseNewerSchema(found);
            foreach ((int version, Func<SqliteConnection, CancellationToken, Task> apply) in Migrations)
            {
                if (version <= found) continue;
                await apply(connection, cancellationToken).ConfigureAwait(false);
                await ExecuteAsync(connection, $"PRAGMA user_version = {version};", cancellationToken).ConfigureAwait(false);
            }
            await ExecuteAsync(connection, "COMMIT;", CancellationToken.None).ConfigureAwait(false);
        }
        catch
        {
            await ExecuteAsync(connection, "ROLLBACK;", CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>DAT-7: PRAGMA quick_check on an existing, non-empty file before anything is written. Any result
    /// other than "ok", or an engine error such as "malformed", means the file is damaged.</summary>
    private async Task CheckIntegrityAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(DatabasePath) || new FileInfo(DatabasePath).Length == 0) return;
        string? problem = null;
        try
        {
            await using SqliteConnection connection = OpenConnection();
            await using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "PRAGMA quick_check;";
            await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            List<string> lines = [];
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false) && lines.Count < 3) lines.Add(reader.GetString(0));
            if (lines.Count != 1 || lines[0] != "ok") problem = string.Join("; ", lines);
        }
        catch (SqliteException ex)
        {
            problem = ex.Message;
        }
        if (problem is not null) throw new DatabaseDamagedException(DatabasePath, problem);
    }

    /// <summary>DAT-7: a copy of the file next to it before any schema step runs, so a failed or unwanted
    /// migration can be undone by hand. Not made for a new, empty database. Never overwrites an older backup.</summary>
    private void BackupBeforeMigration(SqliteConnection connection, int foundVersion)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table';";
        if (Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 0) return;
        string baseName = $"{DatabasePath}.v{foundVersion}.bak";
        string target = baseName;
        for (int i = 2; File.Exists(target); i++) target = $"{baseName}{i}";
        // The open connection holds the file for writing; on Windows File.Copy/ReadAllBytes would be refused, so read
        // it with FileShare.ReadWrite (nothing has been written yet - the migration runs after this copy).
        using (FileStream source = new(DatabasePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (FileStream copy = new(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            source.CopyTo(copy);
        LastBackupPath = target;
    }

    /// <summary>The backup written by the last migration of this instance, or null.</summary>
    public string? LastBackupPath { get; private set; }

    private void RefuseNewerSchema(int found)
    {
        if (found > CurrentSchemaVersion)
            throw new InvalidDataException(
                $"'{Path.GetFileName(DatabasePath)}' has database schema version {found}, which is newer than the version {CurrentSchemaVersion} this build supports. " +
                $"The file was not changed. Open it with a newer build of {Branding.ProductName}.");
    }

    private static async Task<int> ReadUserVersionAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) ?? 0, CultureInfo.InvariantCulture);
    }

    /// <summary>Migration 2: columns added after the first release (the old EnsureColumn steps).</summary>
    private static async Task AddSettingsColumnsAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await EnsureColumnAsync(connection, "Projects", "SettingsJson", "TEXT", cancellationToken).ConfigureAwait(false);
        await EnsureColumnAsync(connection, "NepalRockUnits", "UnitJson", "TEXT", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Migration 3 (DAT-1): the engineer's input and the stale flag live next to the project row.</summary>
    private static async Task AddInputColumnsAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await EnsureColumnAsync(connection, "Projects", "InputJson", "TEXT", cancellationToken).ConfigureAwait(false);
        await EnsureColumnAsync(connection, "Projects", "DesignIsStale", "INTEGER NOT NULL DEFAULT 0", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Migration 4 (DAT-2): a field result's record type and the snapshot it was fired under, and the
    /// snapshot's own id, are columns next to the JSON they are also stored in.</summary>
    private static async Task AddRecordBindingColumnsAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await EnsureColumnAsync(connection, "FieldResults", "RecordType", "TEXT", cancellationToken).ConfigureAwait(false);
        await EnsureColumnAsync(connection, "FieldResults", "DesignSnapshotId", "TEXT", cancellationToken).ConfigureAwait(false);
        await EnsureColumnAsync(connection, "DesignSnapshots", "SnapshotId", "TEXT", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Migration 5 (DAT-7): NOT NULL / CHECK constraints on the mirror columns and a unique key on the
    /// snapshot id. Tables are rebuilt by copy; a value that would break a CHECK is copied as NULL (the JSON
    /// column, which is what loading reads, keeps the original), so no existing file is refused.</summary>
    private static async Task HardenSchemaAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        // Old files may hold a partial table (an early build wrote fewer columns), so the copy reads only the
        // columns that exist and leaves the rest NULL / empty.
        HashSet<string> products = await ColumnsAsync(connection, "ExplosiveProducts", cancellationToken).ConfigureAwait(false);
        string NonNeg(HashSet<string> have, string c) => have.Contains(c) ? $"CASE WHEN {c} < 0 THEN NULL ELSE {c} END" : "NULL";
        string Plain(HashSet<string> have, string c) => have.Contains(c) ? c : "NULL";
        await ExecuteAsync(connection, $"""
            CREATE TABLE ExplosiveProducts_v5 (
                Id INTEGER PRIMARY KEY,
                Manufacturer TEXT,
                ProductName TEXT NOT NULL,
                ExplosiveType TEXT,
                Density REAL CHECK (Density IS NULL OR Density >= 0),
                CartridgeDiameter REAL CHECK (CartridgeDiameter IS NULL OR CartridgeDiameter >= 0),
                VOD REAL CHECK (VOD IS NULL OR VOD >= 0),
                SpecificEnergy REAL CHECK (SpecificEnergy IS NULL OR SpecificEnergy >= 0),
                VerificationStatus TEXT,
                ProductJson TEXT NOT NULL
            );
            INSERT INTO ExplosiveProducts_v5(Id,Manufacturer,ProductName,ExplosiveType,Density,CartridgeDiameter,VOD,SpecificEnergy,VerificationStatus,ProductJson)
            SELECT Id,{Plain(products, "Manufacturer")},{(products.Contains("ProductName") ? "COALESCE(ProductName,'')" : "''")},{Plain(products, "ExplosiveType")},
                   {NonNeg(products, "Density")},{NonNeg(products, "CartridgeDiameter")},{NonNeg(products, "VOD")},{NonNeg(products, "SpecificEnergy")},
                   {Plain(products, "VerificationStatus")},{(products.Contains("ProductJson") ? "COALESCE(ProductJson,'')" : "''")}
            FROM ExplosiveProducts;
            DROP TABLE ExplosiveProducts;
            ALTER TABLE ExplosiveProducts_v5 RENAME TO ExplosiveProducts;
            """, cancellationToken).ConfigureAwait(false);

        HashSet<string> designs = await ColumnsAsync(connection, "Designs", cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, $"""
            CREATE TABLE Designs_v5 (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Revision TEXT,
                ProjectName TEXT,
                TunnelName TEXT,
                Chainage TEXT,
                ComputedAt TEXT,
                FaceArea REAL CHECK (FaceArea IS NULL OR FaceArea >= 0),
                TotalHoles INTEGER CHECK (TotalHoles IS NULL OR TotalHoles >= 0),
                TotalExplosiveKg REAL CHECK (TotalExplosiveKg IS NULL OR TotalExplosiveKg >= 0),
                SpecificCharge REAL CHECK (SpecificCharge IS NULL OR SpecificCharge >= 0),
                DesignJson TEXT NOT NULL
            );
            INSERT INTO Designs_v5(Id,Revision,ProjectName,TunnelName,Chainage,ComputedAt,FaceArea,TotalHoles,TotalExplosiveKg,SpecificCharge,DesignJson)
            SELECT Id,{Plain(designs, "Revision")},{Plain(designs, "ProjectName")},{Plain(designs, "TunnelName")},{Plain(designs, "Chainage")},{Plain(designs, "ComputedAt")},
                   {NonNeg(designs, "FaceArea")},{NonNeg(designs, "TotalHoles")},{NonNeg(designs, "TotalExplosiveKg")},{NonNeg(designs, "SpecificCharge")},
                   {(designs.Contains("DesignJson") ? "COALESCE(DesignJson,'')" : "''")}
            FROM Designs;
            DROP TABLE Designs;
            ALTER TABLE Designs_v5 RENAME TO Designs;
            """, cancellationToken).ConfigureAwait(false);

        // A repeated snapshot id keeps its first row; later duplicates lose the mirror column only.
        await ExecuteAsync(connection, """
            UPDATE DesignSnapshots SET SnapshotId = NULL
            WHERE SnapshotId = '' OR Id NOT IN (SELECT MIN(Id) FROM DesignSnapshots WHERE SnapshotId IS NOT NULL GROUP BY SnapshotId);
            CREATE UNIQUE INDEX IF NOT EXISTS UX_DesignSnapshots_SnapshotId ON DesignSnapshots(SnapshotId) WHERE SnapshotId IS NOT NULL;
            """, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<HashSet<string>> ColumnsAsync(SqliteConnection connection, string table, CancellationToken cancellationToken)
    {
        HashSet<string> columns = new(StringComparer.OrdinalIgnoreCase);
        await using SqliteCommand info = connection.CreateCommand();
        info.CommandText = $"PRAGMA table_info({table});";
        await using SqliteDataReader reader = await info.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) columns.Add(reader.GetString(1));
        return columns;
    }

    /// <summary>Migration 1: the original tables, created only where missing.</summary>
    private static async Task CreateBaselineTablesAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await ExecuteAsync(connection, """
            CREATE TABLE IF NOT EXISTS Projects (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                ProjectName TEXT NOT NULL,
                TunnelName TEXT NOT NULL,
                CreatedAt TEXT NOT NULL,
                ModifiedAt TEXT NOT NULL,
                SettingsJson TEXT
            );
            """, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, """
            CREATE TABLE IF NOT EXISTS Designs (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Revision TEXT,
                ProjectName TEXT,
                TunnelName TEXT,
                Chainage TEXT,
                ComputedAt TEXT,
                FaceArea REAL,
                TotalHoles INTEGER,
                TotalExplosiveKg REAL,
                SpecificCharge REAL,
                DesignJson TEXT NOT NULL
            );
            """, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, """
            CREATE TABLE IF NOT EXISTS DesignSnapshots (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Reason TEXT NOT NULL,
                SnapshotAt TEXT NOT NULL,
                RecordJson TEXT NOT NULL
            );
            """, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, """
            CREATE TABLE IF NOT EXISTS FieldResults (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                BlastRoundId INTEGER,
                Chainage TEXT,
                BlastDate TEXT,
                ActualAdvance REAL,
                PullEfficiency REAL,
                MeasuredOverbreak REAL,
                VerifiedBy TEXT,
                QualityGrade TEXT,
                ResultJson TEXT NOT NULL
            );
            """, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, """
            CREATE TABLE IF NOT EXISTS LearningFeatureSnapshots (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                BlastRoundId INTEGER,
                GeometryType TEXT,
                RockType TEXT,
                CutMethod TEXT,
                PlannedAdvance REAL,
                PlannedSpecificCharge REAL,
                SnapshotJson TEXT NOT NULL
            );
            """, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, """
            CREATE TABLE IF NOT EXISTS CalibrationSuggestions (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                ParameterName TEXT,
                CurrentValue REAL,
                SuggestedValue REAL,
                ConfidenceLevel TEXT,
                ApprovalStatus TEXT,
                SuggestionJson TEXT NOT NULL
            );
            """, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, """
            CREATE TABLE IF NOT EXISTS ExplosiveProducts (
                Id INTEGER PRIMARY KEY,
                Manufacturer TEXT,
                ProductName TEXT,
                ExplosiveType TEXT,
                Density REAL,
                CartridgeDiameter REAL,
                VOD REAL,
                SpecificEnergy REAL,
                VerificationStatus TEXT,
                ProductJson TEXT NOT NULL
            );
            """, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, """
            CREATE TABLE IF NOT EXISTS NepalRockUnits (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Description TEXT NOT NULL,
                UnitJson TEXT
            );
            """, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, """
            CREATE TABLE IF NOT EXISTS ConstructionEntities (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                EntityType TEXT NOT NULL,
                EntityJson TEXT NOT NULL
            );
            """, cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveDocumentAsync(ProjectDocument document, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false);
        await using SqliteConnection connection = OpenConnection();
        // Delete + reinsert must be all-or-nothing, or a mid-save failure empties the database.
        await ExecuteAsync(connection, "BEGIN IMMEDIATE;", cancellationToken).ConfigureAwait(false);
        try
        {
            await WriteDocumentAsync(connection, document, cancellationToken).ConfigureAwait(false);
            await ExecuteAsync(connection, "COMMIT;", CancellationToken.None).ConfigureAwait(false);
        }
        catch
        {
            await ExecuteAsync(connection, "ROLLBACK;", CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }

    private async Task WriteDocumentAsync(SqliteConnection connection, ProjectDocument document, CancellationToken cancellationToken)
    {
        await ExecuteAsync(connection, "DELETE FROM Projects; DELETE FROM Designs; DELETE FROM DesignSnapshots; DELETE FROM FieldResults; DELETE FROM LearningFeatureSnapshots; DELETE FROM CalibrationSuggestions; DELETE FROM ExplosiveProducts; DELETE FROM NepalRockUnits; DELETE FROM ConstructionEntities;", cancellationToken).ConfigureAwait(false);

        await using (SqliteCommand command = connection.CreateCommand())
        {
            command.CommandText = "INSERT INTO Projects(ProjectName,TunnelName,CreatedAt,ModifiedAt,SettingsJson,InputJson,DesignIsStale) VALUES($project,$tunnel,$created,$modified,$settings,$input,$stale);";
            command.Parameters.AddWithValue("$project", document.Project.ProjectName);
            command.Parameters.AddWithValue("$tunnel", document.Project.TunnelName);
            command.Parameters.AddWithValue("$created", document.Project.CreatedAt.ToString("O"));
            command.Parameters.AddWithValue("$modified", DateTime.Now.ToString("O"));
            command.Parameters.AddWithValue("$settings", JsonSerializer.Serialize(document.Project.Settings, JsonOptions));
            command.Parameters.AddWithValue("$input", document.Input is null ? DBNull.Value : JsonSerializer.Serialize(document.Input, JsonOptions));
            command.Parameters.AddWithValue("$stale", document.DesignIsStale ? 1 : 0);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        foreach (BlastDesign design in document.Designs)
        {
            await InsertDesignAsync(connection, design, cancellationToken).ConfigureAwait(false);
        }

        foreach (DesignSnapshotRecord snapshot in document.DesignSnapshots)
        {
            await InsertDesignSnapshotAsync(connection, snapshot, cancellationToken).ConfigureAwait(false);
        }

        // A result is graded against the design it was fired under (its own DesignSnapshotId), never
        // against another round's snapshot or the first one. An unbound result (a file written before
        // 1.7) is graded on its own fields only: it has no rock mass class, so it cannot grade above C.
        List<LearningFeatureSnapshot> featureRows = [.. document.LearningFeatureSnapshots];
        HashSet<int> coveredRounds = [.. featureRows.Where(s => s.BlastRoundId > 0).Select(s => s.BlastRoundId)];
        List<(FieldResult Result, LearningFeatureSnapshot Features)> graded = [];
        foreach (FieldResult result in document.FieldResults)
        {
            LearningFeatureSnapshot? bound = DesignSnapshotService.FeaturesFor(result, document.DesignSnapshots);
            if (bound is not null && result.BlastRoundId > 0 && coveredRounds.Add(result.BlastRoundId)) featureRows.Add(bound);
            graded.Add((result, bound ?? LearningFeatures.FromResultOnly(result)));
        }
        // A design that has no round yet is stored once, with BlastRoundId 0 meaning "no round".
        if (featureRows.Count == 0) featureRows.AddRange(document.Designs.Select(d => LearningFeatures.FromDesign(d)));
        foreach (LearningFeatureSnapshot snapshot in featureRows)
        {
            await InsertLearningSnapshotAsync(connection, snapshot, cancellationToken).ConfigureAwait(false);
        }

        foreach ((FieldResult result, LearningFeatureSnapshot features) in graded)
        {
            await InsertFieldResultAsync(connection, result, features, cancellationToken).ConfigureAwait(false);
        }

        foreach (CalibrationSuggestion suggestion in document.CalibrationSuggestions)
        {
            await InsertCalibrationSuggestionAsync(connection, suggestion, cancellationToken).ConfigureAwait(false);
        }

        List<ExplosiveProduct> products = document.ExplosiveProducts.Count > 0 ? document.ExplosiveProducts : SeedData.Explosives();
        AssignProductIds(products);
        foreach (ExplosiveProduct product in products)
        {
            await InsertExplosiveProductAsync(connection, product, cancellationToken).ConfigureAwait(false);
        }

        foreach (NepalRockUnit unit in document.NepalRockUnits.Count > 0 ? document.NepalRockUnits : SeedData.NepalRockUnits())
        {
            await InsertNepalRockUnitAsync(connection, unit, cancellationToken).ConfigureAwait(false);
        }

        foreach (ConstructionEntity entity in document.ConstructionEntities)
        {
            await InsertConstructionEntityAsync(connection, entity, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<ProjectDocument> LoadDocumentAsync(CancellationToken cancellationToken = default)
    {
        // DAT-4: SQLite would create an empty database here and the user would see an empty project.
        if (!File.Exists(DatabasePath)) throw new FileNotFoundException($"The database '{DatabasePath}' does not exist.", DatabasePath);
        ReadOnlyReason = null;
        SqliteConnection connection;
        try
        {
            await InitializeAsync(cancellationToken).ConfigureAwait(false);
            connection = OpenConnection();
        }
        catch (DatabaseDamagedException damaged)
        {
            // DAT-7: a damaged file is read as it is (no migration, no write) and handed back with a message.
            ReadOnlyReason = $"'{Path.GetFileName(DatabasePath)}' failed its integrity check ({damaged.Detail}). It was opened read-only from whatever could be read; the file was not changed. Save asks for a new file name, so check the data before relying on it.";
            try
            {
                connection = OpenConnection(readOnly: true);
                return await ReadDocumentAsync(connection, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is SqliteException or InvalidDataException or System.Text.Json.JsonException)
            {
                ReadOnlyReason = null;
                throw new DatabaseDamagedException(DatabasePath, damaged.Detail + " Nothing could be read from it.");
            }
        }
        return await ReadDocumentAsync(connection, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ProjectDocument> ReadDocumentAsync(SqliteConnection owned, CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = owned;
        ProjectDocument document = new();

        await using (SqliteCommand command = connection.CreateCommand())
        {
            command.CommandText = "SELECT ProjectName,TunnelName,CreatedAt,ModifiedAt,SettingsJson,InputJson,DesignIsStale FROM Projects ORDER BY Id LIMIT 1;";
            await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                document.Project.ProjectName = reader.GetString(0);
                document.Project.TunnelName = reader.GetString(1);
                document.Project.CreatedAt = DateTime.TryParse(reader.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime created) ? created : DateTime.Now;
                document.Project.ModifiedAt = DateTime.TryParse(reader.GetString(3), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime modified) ? modified : DateTime.Now;
                if (!reader.IsDBNull(4))
                {
                    document.Project.Settings = JsonSerializer.Deserialize<ProjectSettings>(reader.GetString(4), JsonOptions) ?? new ProjectSettings();
                }
                if (!reader.IsDBNull(5))
                {
                    document.Input = JsonSerializer.Deserialize<DesignInput>(reader.GetString(5), JsonOptions);
                }
                document.DesignIsStale = !reader.IsDBNull(6) && reader.GetInt64(6) != 0;
            }
            else
            {
                throw new InvalidDataException($"'{Path.GetFileName(DatabasePath)}' holds no project.");
            }
        }

        // The same legacy contour-mode pin as the .nbdproj loader (LegacyProjectMigrations).
        await LoadJsonRowsAsync<BlastDesign>(connection, "SELECT DesignJson FROM Designs ORDER BY Id;", document.Designs,
            (raw, design) => LegacyProjectMigrations.PinDesign(raw, design), cancellationToken).ConfigureAwait(false);
        await LoadJsonRowsAsync<DesignSnapshotRecord>(connection, "SELECT RecordJson FROM DesignSnapshots ORDER BY Id;", document.DesignSnapshots,
            (raw, snapshot) => LegacyProjectMigrations.PinSnapshot(raw, snapshot), cancellationToken).ConfigureAwait(false);
        await LoadJsonRowsAsync(connection, "SELECT SnapshotJson FROM LearningFeatureSnapshots ORDER BY Id;", document.LearningFeatureSnapshots, cancellationToken).ConfigureAwait(false);
        await LoadJsonRowsAsync(connection, "SELECT ResultJson FROM FieldResults ORDER BY Id;", document.FieldResults, cancellationToken).ConfigureAwait(false);
        await LoadJsonRowsAsync(connection, "SELECT SuggestionJson FROM CalibrationSuggestions ORDER BY Id;", document.CalibrationSuggestions, cancellationToken).ConfigureAwait(false);
        await LoadJsonRowsAsync(connection, "SELECT ProductJson FROM ExplosiveProducts WHERE ProductJson IS NOT NULL AND ProductJson <> '' ORDER BY Id;", document.ExplosiveProducts, cancellationToken).ConfigureAwait(false);
        await LoadJsonRowsAsync(connection, "SELECT UnitJson FROM NepalRockUnits WHERE UnitJson IS NOT NULL AND UnitJson <> '' ORDER BY Id;", document.NepalRockUnits, cancellationToken).ConfigureAwait(false);
        await LoadJsonRowsAsync(connection, "SELECT EntityJson FROM ConstructionEntities ORDER BY Id;", document.ConstructionEntities, cancellationToken).ConfigureAwait(false);
        if (document.ExplosiveProducts.Count == 0) document.ExplosiveProducts = SeedData.Explosives();
        if (document.NepalRockUnits.Count == 0) document.NepalRockUnits = SeedData.NepalRockUnits();
        FieldResultIds.Normalize(document.FieldResults);
        return document;
    }

    public async Task<List<string>> ReadFieldResultQualityGradesAsync(CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false);
        await using SqliteConnection connection = OpenConnection();
        List<string> grades = [];
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT QualityGrade FROM FieldResults ORDER BY Id;";
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            grades.Add(reader.IsDBNull(0) ? "" : reader.GetString(0));
        }

        return grades;
    }

    /// <summary>For tests: opens a store connection and reads PRAGMA foreign_keys.</summary>
    public bool ForeignKeysEnabledForTest()
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys;";
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 1;
    }

    private SqliteConnection OpenConnection(bool readOnly = false)
    {
        SqliteConnection connection = new(new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate,
        }.ToString());
        connection.Open();
        // DAT-7: per connection, SQLite's default is off.
        using SqliteCommand pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys = ON;";
        pragma.ExecuteNonQuery();
        return connection;
    }

    private static async Task ExecuteAsync(SqliteConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>User-defined products are created with Id 0, and two of them (or one that repeats a seeded
    /// Id) used to overwrite each other in the Id-keyed table (DAT-3). Any product whose Id is not a
    /// unique positive number gets the next free one before the rows are written; the id is also
    /// stored inside ProductJson, so it survives the round trip.</summary>
    private static void AssignProductIds(List<ExplosiveProduct> products)
    {
        HashSet<int> used = [];
        int next = products.Count == 0 ? 1 : Math.Max(1, products.Max(p => p.Id) + 1);
        foreach (ExplosiveProduct product in products)
        {
            if (product.Id <= 0 || !used.Add(product.Id))
            {
                product.Id = next++;
                used.Add(product.Id);
            }
        }
    }

    /// <summary>Adds a column to an existing table only when PRAGMA table_info says it is missing.
    /// Any error from the ALTER is a real error (locked, read-only, corrupt) and propagates.</summary>
    private static async Task EnsureColumnAsync(SqliteConnection connection, string table, string column, string definition, CancellationToken cancellationToken)
    {
        bool exists = false;
        await using (SqliteCommand info = connection.CreateCommand())
        {
            info.CommandText = $"PRAGMA table_info({table});";
            await using SqliteDataReader reader = await info.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
            }
        }
        if (!exists)
            await ExecuteAsync(connection, $"ALTER TABLE {table} ADD COLUMN {column} {definition};", cancellationToken).ConfigureAwait(false);
    }

    private static async Task InsertDesignAsync(SqliteConnection connection, BlastDesign design, CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO Designs(Revision,ProjectName,TunnelName,Chainage,ComputedAt,FaceArea,TotalHoles,TotalExplosiveKg,SpecificCharge,DesignJson)
            VALUES($revision,$project,$tunnel,$chainage,$computed,$area,$holes,$explosive,$specific,$json);
            """;
        command.Parameters.AddWithValue("$revision", design.Input.Revision);
        command.Parameters.AddWithValue("$project", design.Input.ProjectName);
        command.Parameters.AddWithValue("$tunnel", design.Input.TunnelName);
        command.Parameters.AddWithValue("$chainage", design.Input.Chainage);
        command.Parameters.AddWithValue("$computed", design.ComputedAt.ToString("O"));
        command.Parameters.AddWithValue("$area", design.FaceArea);
        command.Parameters.AddWithValue("$holes", design.TotalHoles);
        command.Parameters.AddWithValue("$explosive", design.TotalExplosiveKg);
        command.Parameters.AddWithValue("$specific", design.SpecificCharge);
        command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(design, JsonOptions));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task InsertDesignSnapshotAsync(SqliteConnection connection, DesignSnapshotRecord snapshot, CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO DesignSnapshots(Reason,SnapshotAt,RecordJson,SnapshotId)
            VALUES($reason,$at,$json,$snapshotId);
            """;
        command.Parameters.AddWithValue("$snapshotId", snapshot.SnapshotId);
        command.Parameters.AddWithValue("$reason", snapshot.Reason.ToString());
        command.Parameters.AddWithValue("$at", snapshot.SnapshotAt.ToString("O"));
        command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(snapshot, JsonOptions));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task InsertLearningSnapshotAsync(SqliteConnection connection, LearningFeatureSnapshot snapshot, CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO LearningFeatureSnapshots(BlastRoundId,GeometryType,RockType,CutMethod,PlannedAdvance,PlannedSpecificCharge,SnapshotJson)
            VALUES($round,$geometry,$rock,$cut,$advance,$charge,$json);
            """;
        command.Parameters.AddWithValue("$round", snapshot.BlastRoundId);
        command.Parameters.AddWithValue("$geometry", snapshot.GeometryType.ToString());
        command.Parameters.AddWithValue("$rock", snapshot.RockType.ToString());
        command.Parameters.AddWithValue("$cut", snapshot.CutMethod.ToString());
        command.Parameters.AddWithValue("$advance", snapshot.PlannedAdvance);
        command.Parameters.AddWithValue("$charge", snapshot.PlannedSpecificCharge);
        command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(snapshot, JsonOptions));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task InsertFieldResultAsync(SqliteConnection connection, FieldResult result, LearningFeatureSnapshot features, CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO FieldResults(BlastRoundId,Chainage,BlastDate,ActualAdvance,PullEfficiency,MeasuredOverbreak,VerifiedBy,QualityGrade,ResultJson,RecordType,DesignSnapshotId)
            VALUES($round,$chainage,$date,$advance,$pull,$overbreak,$verified,$quality,$json,$recordType,$snapshotId);
            """;
        command.Parameters.AddWithValue("$recordType", result.RecordType.ToString());
        command.Parameters.AddWithValue("$snapshotId", result.DesignSnapshotId);
        command.Parameters.AddWithValue("$round", result.BlastRoundId);
        command.Parameters.AddWithValue("$chainage", result.Chainage);
        command.Parameters.AddWithValue("$date", result.BlastDate.ToString("O"));
        command.Parameters.AddWithValue("$advance", result.ActualAdvance);
        command.Parameters.AddWithValue("$pull", result.PullEfficiency);
        command.Parameters.AddWithValue("$overbreak", result.MeasuredOverbreak);
        command.Parameters.AddWithValue("$verified", result.VerifiedBy);
        command.Parameters.AddWithValue("$quality", DataQualityChecker.Score(result, features).ToString());
        command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(result, JsonOptions));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task InsertCalibrationSuggestionAsync(SqliteConnection connection, CalibrationSuggestion suggestion, CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO CalibrationSuggestions(ParameterName,CurrentValue,SuggestedValue,ConfidenceLevel,ApprovalStatus,SuggestionJson)
            VALUES($name,$current,$suggested,$confidence,$status,$json);
            """;
        command.Parameters.AddWithValue("$name", suggestion.ParameterName);
        command.Parameters.AddWithValue("$current", suggestion.CurrentValue);
        command.Parameters.AddWithValue("$suggested", suggestion.SuggestedValue);
        command.Parameters.AddWithValue("$confidence", suggestion.ConfidenceLevel);
        command.Parameters.AddWithValue("$status", suggestion.ApprovalStatus.ToString());
        command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(suggestion, JsonOptions));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task InsertExplosiveProductAsync(SqliteConnection connection, ExplosiveProduct product, CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO ExplosiveProducts(Id,Manufacturer,ProductName,ExplosiveType,Density,CartridgeDiameter,VOD,SpecificEnergy,VerificationStatus,ProductJson)
            VALUES($id,$manufacturer,$name,$type,$density,$diameter,$vod,$energy,$status,$json);
            """;
        command.Parameters.AddWithValue("$id", product.Id);
        command.Parameters.AddWithValue("$manufacturer", product.Manufacturer);
        command.Parameters.AddWithValue("$name", product.ProductName);
        command.Parameters.AddWithValue("$type", product.ExplosiveType.ToString());
        command.Parameters.AddWithValue("$density", product.Density);
        command.Parameters.AddWithValue("$diameter", product.CartridgeDiameter);
        command.Parameters.AddWithValue("$vod", product.VOD);
        command.Parameters.AddWithValue("$energy", product.SpecificEnergy);
        command.Parameters.AddWithValue("$status", product.VerificationStatus.ToString());
        command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(product, JsonOptions));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task InsertNepalRockUnitAsync(SqliteConnection connection, NepalRockUnit unit, CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "INSERT INTO NepalRockUnits(Description,UnitJson) VALUES($description,$json);";
        command.Parameters.AddWithValue("$description", unit.ToString());
        command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(unit, JsonOptions));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task InsertConstructionEntityAsync(SqliteConnection connection, ConstructionEntity entity, CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "INSERT INTO ConstructionEntities(EntityType,EntityJson) VALUES($type,$json);";
        command.Parameters.AddWithValue("$type", entity.Type.ToString());
        command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(entity, JsonOptions));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static Task LoadJsonRowsAsync<T>(SqliteConnection connection, string sql, List<T> target, CancellationToken cancellationToken) =>
        LoadJsonRowsAsync<T>(connection, sql, target, null, cancellationToken);

    private static async Task LoadJsonRowsAsync<T>(SqliteConnection connection, string sql, List<T> target, Action<JsonElement, T>? migrate, CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            string json = reader.GetString(0);
            T? item = JsonSerializer.Deserialize<T>(json, JsonOptions);
            if (item is null) continue;
            if (migrate is not null)
            {
                using JsonDocument raw = JsonDocument.Parse(json);
                migrate(raw.RootElement, item);
            }
            target.Add(item);
        }
    }

    private static async Task SeedReferenceDataAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using (SqliteCommand countCommand = connection.CreateCommand())
        {
            countCommand.CommandText = "SELECT COUNT(*) FROM ExplosiveProducts;";
            long count = (long)(await countCommand.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) ?? 0L);
            if (count == 0)
            {
                foreach (ExplosiveProduct product in SeedData.Explosives())
                {
                    await InsertExplosiveProductAsync(connection, product, cancellationToken).ConfigureAwait(false);
                }
            }
        }

        await using (SqliteCommand countCommand = connection.CreateCommand())
        {
            countCommand.CommandText = "SELECT COUNT(*) FROM NepalRockUnits;";
            long count = (long)(await countCommand.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) ?? 0L);
            if (count == 0)
            {
                foreach (NepalRockUnit rockUnit in SeedData.NepalRockUnits())
                {
                    await using SqliteCommand command = connection.CreateCommand();
                    command.CommandText = "INSERT INTO NepalRockUnits(Description,UnitJson) VALUES($description,$json);";
                    command.Parameters.AddWithValue("$description", rockUnit.ToString());
                    command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(rockUnit, JsonOptions));
                    await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }
            }
        }
    }
}

/// <summary>DAT-7: the database file failed PRAGMA quick_check (or could not be parsed). The file was not changed.</summary>
public sealed class DatabaseDamagedException : IOException
{
    public string Detail { get; }

    public DatabaseDamagedException(string path, string detail)
        : base($"'{Path.GetFileName(path)}' is damaged (SQLite integrity check: {detail}). It was not changed and cannot be saved to. " +
               $"Restore a copy from backup, or open the matching .nbdproj project file, which rebuilds the database on save.")
    {
        Detail = detail;
    }
}
